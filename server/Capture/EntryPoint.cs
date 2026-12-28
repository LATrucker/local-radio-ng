using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Runtime.Remoting.Channels;
using System.Runtime.Remoting.Channels.Ipc;
using Capture.Hook;
using Capture.Interface;

namespace Capture
{
    public class EntryPoint:EasyHook.IEntryPoint
    {
        private readonly CaptureInterface channel;
        private readonly ManualResetEvent stop=new ManualResetEvent(false);
        private readonly ClientCaptureInterfaceEventProxy proxy=new ClientCaptureInterfaceEventProxy();
        private readonly Dictionary<Direct3DVersion,IDXHook> hooks=new Dictionary<Direct3DVersion,IDXHook>();
        private readonly Dictionary<Direct3DVersion,DateTime> retryAt=new Dictionary<Direct3DVersion,DateTime>();
        private readonly Dictionary<Direct3DVersion,int> failures=new Dictionary<Direct3DVersion,int>();
        private IpcServerChannel callbackChannel;
        private string lastError="";
        public EntryPoint(EasyHook.RemoteHooking.IContext context,string channelName,CaptureConfig config)
        {
            channel=EasyHook.RemoteHooking.IpcConnectClient<CaptureInterface>(channelName);channel.Ping();
            var properties=new System.Collections.Hashtable {{"name",channelName+"-callback"},{"portName",channelName+Guid.NewGuid().ToString("N")}};
            var formatter=new BinaryServerFormatterSinkProvider {TypeFilterLevel=System.Runtime.Serialization.Formatters.TypeFilterLevel.Full};
            callbackChannel=new IpcServerChannel(properties,formatter);ChannelServices.RegisterChannel(callbackChannel,false);
        }
        public void Run(EasyHook.RemoteHooking.IContext context,string channelName,CaptureConfig config)
        {
            bool leaseHeld=false,clean=true;
            Mutex lease=null;
            ResolveEventHandler resolver=(sender,args)=>GetType().Assembly.FullName==args.Name?GetType().Assembly:null;
            AppDomain.CurrentDomain.AssemblyResolve+=resolver;
            proxy.Disconnected+=OnDisconnected;
            try
            {
                channel.Disconnected+=proxy.DisconnectedProxyHandler;
                lease=new Mutex(false,"Local\\LocalRadio.OverlayCapture."+EasyHook.RemoteHooking.GetCurrentProcessId());
                // A restarted host waits for the previous capture session to remove
                // its detours. Never inject another live set merely because no card was drawn.
                while(!stop.WaitOne(0) && !leaseHeld)
                {
                    channel.Ping();
                    try {leaseHeld=lease.WaitOne(0);}catch(AbandonedMutexException){leaseHeld=true;}
                    if(!leaseHeld){channel.ReportHookState("waiting-session","","");stop.WaitOne(500);}
                }
                long refresh=0;
                while(leaseHeld && !stop.WaitOne(0))
                {
                    channel.Ping();
                    long requested=channel.GetHookStatus().RefreshVersion;
                    if(requested!=refresh)
                    {
                        refresh=requested;
                        if(!DisposeHooks())throw new InvalidOperationException("Previous hooks could not be removed safely");
                        retryAt.Clear();failures.Clear();
                    }
                    EnsureHooks(config,DateTime.UtcNow);
                    channel.ReportHookState(hooks.Count>0?"hooked":"waiting",String.Join(",",hooks.Keys.Select(v=>v.ToString())),lastError);
                    stop.WaitOne(1000);
                }
            }
            catch(Exception ex){lastError=ex.Message;try{channel.Message(MessageType.Error,"Overlay hook session: {0}",ex);}catch{}}
            finally
            {
                clean=DisposeHooks();
                try{channel.ReportHookState(clean?"stopped":"cleanup-failed","",lastError);}catch{}
                try{channel.Disconnected-=proxy.DisconnectedProxyHandler;}catch{}
                proxy.Disconnected-=OnDisconnected;
                if(leaseHeld && lease!=null)lease.ReleaseMutex();
                if(lease!=null)lease.Dispose();
                AppDomain.CurrentDomain.AssemblyResolve-=resolver;
                if(callbackChannel!=null){try{ChannelServices.UnregisterChannel(callbackChannel);}catch{}callbackChannel=null;}
                stop.Dispose();
            }
        }
        private void OnDisconnected(){stop.Set();}
        internal static Direct3DVersion[] SelectVersions(Direct3DVersion configured,bool dx9,bool dx10,bool dx101,bool dx11)
        {
            if(configured==Direct3DVersion.Direct3D11_1)return new[]{Direct3DVersion.Direct3D11};
            if(configured!=Direct3DVersion.AutoDetect && configured!=Direct3DVersion.Unknown)return new[]{configured};
            var result=new List<Direct3DVersion>();
            // Only one DXGI backend: DX10/10.1/11 can share Present addresses.
            if(dx11)result.Add(Direct3DVersion.Direct3D11);
            else if(dx101)result.Add(Direct3DVersion.Direct3D10_1);
            else if(dx10)result.Add(Direct3DVersion.Direct3D10);
            if(dx9)result.Add(Direct3DVersion.Direct3D9);
            return result.ToArray();
        }
        internal static int RetrySeconds(int failures){return Math.Min(30,1<<Math.Min(5,Math.Max(0,failures)));}
        private void EnsureHooks(CaptureConfig config,DateTime now)
        {
            var desired=SelectVersions(config.Direct3DVersion,
                NativeMethods.GetModuleHandle("d3d9.dll")!=IntPtr.Zero,NativeMethods.GetModuleHandle("d3d10.dll")!=IntPtr.Zero,
                NativeMethods.GetModuleHandle("d3d10_1.dll")!=IntPtr.Zero,
                NativeMethods.GetModuleHandle("d3d11.dll")!=IntPtr.Zero || NativeMethods.GetModuleHandle("d3d11_1.dll")!=IntPtr.Zero);
            foreach(var version in hooks.Keys.Except(desired).ToArray())
            {hooks[version].Dispose();hooks.Remove(version);}
            foreach(var version in desired)
            {
                DateTime next;
                if(hooks.ContainsKey(version) || retryAt.TryGetValue(version,out next) && now<next)continue;
                IDXHook hook=null;
                try
                {
                    channel.ReportHookState("initializing",version.ToString(),"");
                    switch(version)
                    {
                        case Direct3DVersion.Direct3D11:hook=new DXHookD3D11(channel);break;
                        case Direct3DVersion.Direct3D9:hook=new DXHookD3D9(channel);break;
                        case Direct3DVersion.Direct3D10_1:hook=new DXHookD3D10_1(channel);break;
                        case Direct3DVersion.Direct3D10:hook=new DXHookD3D10(channel);break;
                        default:throw new NotSupportedException("Unsupported renderer: "+version);
                    }
                    hook.Config=config;hooks.Add(version,hook);hook.Hook();failures.Remove(version);retryAt.Remove(version);lastError="";
                }
                catch(Exception ex)
                {
                    // A failed optional backend does not invalidate a working backend.
                    if(hook!=null){hook.Dispose();hooks.Remove(version);}
                    int count;failures.TryGetValue(version,out count);count++;failures[version]=count;retryAt[version]=now.AddSeconds(RetrySeconds(count));
                    lastError=version+": "+ex.Message;
                    channel.Message(MessageType.Error,"Overlay backend will retry: {0}",lastError);
                }
            }
        }
        private bool DisposeHooks()
        {
            bool clean=true;
            foreach(var pair in hooks.ToArray())try{pair.Value.Dispose();hooks.Remove(pair.Key);}catch(Exception ex){clean=false;lastError=ex.Message;}
            return clean;
        }
    }
}
