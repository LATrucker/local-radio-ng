using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;

namespace ETS2_Local_Radio_server
{
    internal interface IControllerHandle:IDisposable {ControllerSample Read();}
    internal interface IControllerProvider:IDisposable
    {
        IList<ControllerDevice> Enumerate();
        IControllerHandle Open(ControllerDevice device);
    }
    // One owning background thread for all native DirectInput objects. The UI only
    // exchanges detached configuration/inventory snapshots and drains logical events.
    internal sealed class ControllerHub:IDisposable
    {
        private readonly object gate=new object();
        private readonly ManualResetEvent stop=new ManualResetEvent(false);
        private readonly Thread worker;
        private readonly Func<IControllerProvider> factory;
        private ControllerConfiguration active,draft;
        private long version,draftVersion,captureVersion;private bool captureWanted;
        private ControllerDevice[] inventory=new ControllerDevice[0];
        private readonly ConcurrentQueue<ControllerEvent> events=new ConcurrentQueue<ControllerEvent>();
        private bool disposed;
        internal ControllerHub(Func<IControllerProvider> provider,ControllerConfiguration initial)
        {
            factory=provider;active=initial.Copy();draft=initial.Copy();
            worker=new Thread(Run) {IsBackground=true,Name="Local Radio controllers"};worker.Start();
        }
        internal void Apply(ControllerConfiguration config){lock(gate){active=config.Copy();draft=config.Copy();version++;draftVersion++;captureWanted=false;captureVersion++;}Drain();}
        internal void SetDraft(ControllerConfiguration config){lock(gate){draft=config.Copy();draftVersion++;}}
        internal long BeginCapture(){lock(gate){captureWanted=true;return ++captureVersion;}}
        internal void EndCapture(){lock(gate){captureWanted=false;captureVersion++;}}
        internal long Revision {get{lock(gate)return version;}}
        internal ControllerDevice[] Inventory(){lock(gate)return inventory.Select(d=>d.Copy()).ToArray();}
        internal List<ControllerEvent> Drain(){var result=new List<ControllerEvent>();ControllerEvent e;while(events.TryDequeue(out e))result.Add(e);return result;}
        private void Publish(IEnumerable<ControllerDevice> current){lock(gate)inventory=current.Select(d=>d.Copy()).ToArray();}
        private void Run()
        {
            var handles=new Dictionary<string,IControllerHandle>();var retry=new Dictionary<string,DateTime>();
            var processor=new ControllerProcessor();var devices=new List<ControllerDevice>();
            long applied=-1,captureApplied=-1;string activeKey="";
            IControllerProvider provider=null;DateTime discover=DateTime.MinValue;
            ControllerConfiguration selected=null,pending=null;long seenActive=-1,seenDraft=-1;
            try
            {
                while(!stop.WaitOne(10))
                {
                    try
                    {
                        bool discovered=false;
                        if(provider==null)provider=factory();
                        if(DateTime.UtcNow>=discover)
                        {
                            discover=DateTime.UtcNow.AddSeconds(2);
                            try {devices=provider.Enumerate().GroupBy(d=>d.Id).Select(g=>{var d=g.First().Copy();if(g.Count()>1){d.Connected=false;d.Available=false;}return d;}).ToList();Publish(devices);discovered=true;}
                            catch(Exception ex){Log.Error(LogEvent.ControllerDiscoveryError, ex);}
                        }
                        long revision,captureRevision;bool capturing,activeChanged=false,pendingChanged=false;
                        lock(gate)
                        {
                            revision=version;captureRevision=captureVersion;capturing=captureWanted;
                            if(selected==null || seenActive!=version || discovered){selected=active.Copy();seenActive=version;activeChanged=true;}
                            if(pending==null || seenDraft!=draftVersion || discovered){pending=draft.Copy();seenDraft=draftVersion;pendingChanged=true;}
                        }
                        if(activeChanged)
                        {
                            selected.ResolveLegacy(devices);string key=selected.ToJson().ToString(Formatting.None);
                            if(applied!=revision || key!=activeKey){processor.Configure(selected);applied=revision;activeKey=key;}
                        }
                        if(pendingChanged)pending.ResolveLegacy(devices);
                        if(captureApplied!=captureRevision)
                        {captureApplied=captureRevision;if(capturing)processor.BeginCapture(captureRevision,pending.Selected);else processor.EndCapture();}
                        var wanted=new HashSet<string>(selected.Selected);wanted.UnionWith(pending.Selected);
                        foreach(string id in handles.Keys.Where(id=>!wanted.Contains(id) || !devices.Any(d=>d.Id==id && d.Connected)).ToArray())
                        {try{handles[id].Dispose();}catch(Exception ex){Log.Error(LogEvent.ControllerCloseError, ex);}handles.Remove(id);processor.Forget(id);}
                        var samples=new List<ControllerSample>();bool statusChanged=false;
                        foreach(var device in devices.Where(d=>d.Connected && wanted.Contains(d.Id)))
                        {
                            try
                            {
                                DateTime when;if(!handles.ContainsKey(device.Id))
                                {
                                    if(retry.TryGetValue(device.Id,out when) && DateTime.UtcNow<when)continue;
                                    handles[device.Id]=provider.Open(device);
                                }
                                var sample=handles[device.Id].Read();samples.Add(sample);
                                if(device.ButtonCount!=sample.ButtonCount || !device.Available){device.ButtonCount=sample.ButtonCount;device.Available=true;statusChanged=true;}
                            }
                            catch(Exception ex)
                            {
                                if(device.Available){device.Available=false;statusChanged=true;Log.Error(LogEvent.ControllerReadError, ex);}
                                IControllerHandle handle;if(handles.TryGetValue(device.Id,out handle)){try{handle.Dispose();}catch{}handles.Remove(device.Id);}processor.Forget(device.Id);
                                retry[device.Id]=DateTime.UtcNow.AddSeconds(1);
                            }
                        }
                        if(statusChanged)Publish(devices);
                        foreach(var e in processor.Process(samples)){e.Revision=revision;events.Enqueue(e);}
                    }
                    catch(Exception ex){Log.Error(LogEvent.ControllerWorkerError, ex);stop.WaitOne(1000);}
                }
            }
            finally
            {
                foreach(var handle in handles.Values)try{handle.Dispose();}catch{}
                if(provider!=null)try{provider.Dispose();}catch{}
            }
        }
        public void Dispose()
        {
            lock(gate){if(disposed)return;disposed=true;}stop.Set();
            // A slow driver must not freeze the UI. Only the owning worker releases
            // native objects. The wait handle remains valid until that worker stops.
            if(worker.Join(1500))stop.Dispose();
        }
    }
}
