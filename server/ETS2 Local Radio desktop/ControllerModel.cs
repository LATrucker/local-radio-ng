using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ETS2_Local_Radio_server
{
    internal sealed class ControllerDevice
    {
        internal string Id,Name,Product,LegacyName;
        internal bool Connected,Available;
        internal int ButtonCount=-1;
        internal ControllerDevice Copy(){return (ControllerDevice)MemberwiseClone();}
    }
    internal sealed class ControllerBinding
    {
        internal string DeviceId,Type;
        internal int Identifier,Direction;
        internal ControllerBinding Copy(){return (ControllerBinding)MemberwiseClone();}
        internal string ControlKey {get{return Type+":"+Identifier+":"+Direction;}}
        internal bool Matches(ControllerSample sample,string control)
        {
            if(DeviceId!=sample.DeviceId)return false;
            if(Type!="legacy")return ControlKey==control;
            var mapped=ResolveLegacy(sample.ButtonCount);return mapped!=null && mapped.ControlKey==control;
        }
        internal ControllerBinding ResolveLegacy(int buttons)
        {
            if(Type!="legacy")return Copy();if(buttons<0)return null;
            if(Identifier>=0 && Identifier<buttons)return new ControllerBinding {DeviceId=DeviceId,Type="button",Identifier=Identifier};
            int hat=Identifier-buttons;if(hat>=0 && hat<4)return new ControllerBinding {DeviceId=DeviceId,Type="pov",Identifier=0,Direction=hat*9000};
            return null;
        }
        internal static ControllerBinding FromControl(string device,string key)
        {
            var p=key.Split(':');int index,direction;
            if(p.Length!=3 || !Int32.TryParse(p[1],out index) || !Int32.TryParse(p[2],out direction))return null;
            return new ControllerBinding {DeviceId=device,Type=p[0],Identifier=index,Direction=direction};
        }
    }
    internal sealed class ControllerConfiguration
    {
        internal static readonly string[] Actions={"next","previous","stop","volumeUp","volumeDown","makeFavourite","preferFavourite","goToFavourite","bestReception","overlay","switchBand"};
        internal readonly Dictionary<string,ControllerDevice> Devices=new Dictionary<string,ControllerDevice>(StringComparer.Ordinal);
        internal readonly HashSet<string> Selected=new HashSet<string>(StringComparer.Ordinal);
        internal readonly Dictionary<string,ControllerBinding> Bindings=new Dictionary<string,ControllerBinding>(StringComparer.Ordinal);
        private JObject original=new JObject();
        internal ControllerConfiguration Copy()
        {
            var c=new ControllerConfiguration {original=(JObject)original.DeepClone()};
            foreach(var d in Devices)c.Devices[d.Key]=d.Value.Copy();c.Selected.UnionWith(Selected);
            foreach(var b in Bindings)c.Bindings[b.Key]=b.Value.Copy();return c;
        }
        internal static ControllerConfiguration Read(JToken token,string legacyName,IDictionary<string,string> legacyButtons)
        {
            var c=new ControllerConfiguration();var obj=token as JObject;
            if(obj!=null)
            {
                c.original=(JObject)obj.DeepClone();
                foreach(var entry in (obj["devices"] as JArray??new JArray()).OfType<JObject>())
                {
                    string id=StringValue(entry["id"]);if(String.IsNullOrEmpty(id))continue;
                    c.Devices[id]=new ControllerDevice {Id=id,Name=StringValue(entry["name"]),Product=StringValue(entry["productGuid"]),LegacyName=StringValue(entry["legacyName"])};
                }
                foreach(var value in obj["selected"] as JArray??new JArray())
                {
                    string id=StringValue(value);if(String.IsNullOrEmpty(id))continue;c.Selected.Add(id);
                    if(!c.Devices.ContainsKey(id))c.Devices[id]=new ControllerDevice {Id=id,Name=id};
                }
                var bindings=obj["bindings"] as JObject??new JObject();
                foreach(string action in Actions)
                {
                    var b=bindings[action] as JObject;if(b==null)continue;
                    string device=StringValue(b["deviceId"]),type=StringValue(b["type"]);int index,direction=0;
                    if(String.IsNullOrEmpty(device) || (type!="button" && type!="pov" && type!="legacy") || !Integer(b["identifier"],out index) || index<0)continue;
                    if(type=="pov" && (!Integer(b["direction"],out direction) || direction<0 || direction>=36000 || direction%4500!=0))continue;
                    c.Bindings[action]=new ControllerBinding {DeviceId=device,Type=type,Identifier=index,Direction=direction};
                    if(!c.Devices.ContainsKey(device))c.Devices[device]=new ControllerDevice {Id=device,Name=device};
                }
                return c;
            }
            // No write on load. An unresolved old name is retained until a unique exact match
            // exists, or the user explicitly remaps it. Never guess by enumeration order.
            bool hasBindings=legacyButtons.Values.Any(v=>!String.IsNullOrWhiteSpace(v));
            if(legacyName==null && !hasBindings)return c;
            string key="legacy:"+Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(legacyName??""));
            c.Devices[key]=new ControllerDevice {Id=key,Name=legacyName??"",LegacyName=legacyName??""};c.Selected.Add(key);
            foreach(string action in Actions)
            {
                string value;int id;if(legacyButtons.TryGetValue(action,out value) && Int32.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out id) && id>=0)
                    c.Bindings[action]=new ControllerBinding {DeviceId=key,Type="legacy",Identifier=id};
            }
            return c;
        }
        private static string StringValue(JToken token){return token!=null && token.Type==JTokenType.String?(string)token:null;}
        private static bool Integer(JToken value,out int parsed){parsed=0;return value!=null && value.Type==JTokenType.Integer && Int32.TryParse(value.ToString(),NumberStyles.Integer,CultureInfo.InvariantCulture,out parsed);}
        internal void ResolveLegacy(IEnumerable<ControllerDevice> inventory)
        {
            var attached=inventory.Where(d=>d.Connected).ToArray();
            foreach(var old in Devices.Values.Where(d=>d.Id.StartsWith("legacy:",StringComparison.Ordinal)).ToArray())
            {
                if(String.IsNullOrEmpty(old.LegacyName))continue;
                var matches=attached.Where(d=>String.Equals(d.Name,old.LegacyName,StringComparison.Ordinal)).ToArray();
                if(matches.Length==1 && !Devices.ContainsKey(matches[0].Id))Remap(old.Id,matches[0]);
            }
        }
        internal void Remap(string oldId,ControllerDevice replacement)
        {
            if(oldId==replacement.Id)return;
            if(Devices.ContainsKey(replacement.Id))throw new InvalidOperationException("Controller identity already assigned");
            var stored=original["devices"] as JArray;
            if(stored!=null)
            {
                var old=stored.OfType<JObject>().FirstOrDefault(d=>(string)d["id"]==oldId);
                var target=stored.OfType<JObject>().FirstOrDefault(d=>(string)d["id"]==replacement.Id);
                if(old!=null)
                {
                    var moved=(JObject)old.DeepClone();
                    if(target!=null)foreach(var property in target.Properties())if(moved[property.Name]==null)moved[property.Name]=property.Value.DeepClone();
                    old.Remove();if(target!=null)target.Remove();moved["id"]=replacement.Id;stored.Add(moved);
                }
            }
            Devices.Remove(oldId);Devices[replacement.Id]=replacement.Copy();
            if(Selected.Remove(oldId))Selected.Add(replacement.Id);
            foreach(var b in Bindings.Values)if(b.DeviceId==oldId)b.DeviceId=replacement.Id;
        }
        internal void ResolveButtons(ControllerDevice device)
        {
            foreach(var b in Bindings.ToArray())if(b.Value.DeviceId==device.Id && b.Value.Type=="legacy")
            {var resolved=b.Value.ResolveLegacy(device.ButtonCount);if(resolved!=null)Bindings[b.Key]=resolved;}
        }
        internal string Conflict(string action,ControllerBinding binding)
        {
            return Bindings.Where(p=>p.Key!=action && p.Value.DeviceId==binding.DeviceId && p.Value.ControlKey==binding.ControlKey).Select(p=>p.Key).FirstOrDefault();
        }
        internal JObject ToJson()
        {
            var result=(JObject)original.DeepClone();result["version"]=1;
            var old=(result["devices"] as JArray??new JArray()).OfType<JObject>().Where(d=>d["id"]!=null).GroupBy(d=>(string)d["id"]).ToDictionary(g=>g.Key,g=>g.First());
            var devices=new JArray();foreach(var d in Devices.Values.OrderBy(d=>d.Id,StringComparer.Ordinal))
            {
                JObject token;token=old.TryGetValue(d.Id,out token)?(JObject)token.DeepClone():new JObject();
                token["id"]=d.Id;token["name"]=d.Name;token["productGuid"]=d.Product;
                if(d.LegacyName!=null)token["legacyName"]=d.LegacyName;else token.Remove("legacyName");devices.Add(token);
            }
            result["devices"]=devices;result["selected"]=new JArray(Selected.OrderBy(s=>s,StringComparer.Ordinal));
            var bindings=result["bindings"] as JObject??new JObject();
            foreach(string action in Actions)
            {
                ControllerBinding b;if(!Bindings.TryGetValue(action,out b)){bindings[action]=null;continue;}
                var token=bindings[action] as JObject??new JObject();token["deviceId"]=b.DeviceId;token["type"]=b.Type;token["identifier"]=b.Identifier;
                if(b.Type=="pov")token["direction"]=b.Direction;else token.Remove("direction");bindings[action]=token;
            }
            result["bindings"]=bindings;return result;
        }
    }
    internal sealed class ControllerSample
    {
        internal string DeviceId;
        internal int ButtonCount;
        internal readonly HashSet<string> Down=new HashSet<string>(StringComparer.Ordinal);
        internal static ControllerSample Create(string id,bool[] buttons,int[] pov)
        {
            var s=new ControllerSample {DeviceId=id,ButtonCount=buttons.Length};
            for(int i=0;i<buttons.Length;i++)if(buttons[i])s.Down.Add("button:"+i+":0");
            for(int i=0;i<pov.Length;i++)if(pov[i]>=0 && pov[i]<36000 && pov[i]%4500==0)s.Down.Add("pov:"+i+":"+pov[i]);
            return s;
        }
    }
    internal sealed class ControllerEvent
    {
        internal string Action;
        internal ControllerBinding Candidate;
        internal long Capture,Revision;
    }
    internal sealed class ControllerProcessor
    {
        private ControllerConfiguration active=new ControllerConfiguration();
        private readonly Dictionary<string,HashSet<string>> previous=new Dictionary<string,HashSet<string>>();
        private readonly HashSet<string> captureSeen=new HashSet<string>();
        private HashSet<string> captureDevices=new HashSet<string>();
        private long capture;private bool candidatePending;
        internal void Configure(ControllerConfiguration config){active=config.Copy();previous.Clear();}
        internal void BeginCapture(long generation,IEnumerable<string> devices){capture=generation;captureDevices=new HashSet<string>(devices);captureSeen.Clear();candidatePending=false;}
        internal void EndCapture(){capture=0;candidatePending=false;}
        internal void Forget(string id){previous.Remove(id);captureSeen.Remove(id);}
        internal List<ControllerEvent> Process(IEnumerable<ControllerSample> samples)
        {
            var events=new List<ControllerEvent>();bool capturing=capture!=0;
            foreach(var sample in samples)
            {
                HashSet<string> before;bool primed=previous.TryGetValue(sample.DeviceId,out before);
                var edges=primed?sample.Down.Where(k=>!before.Contains(k)).OrderBy(k=>k,StringComparer.Ordinal).ToArray():new string[0];
                previous[sample.DeviceId]=new HashSet<string>(sample.Down);
                if(capturing)
                {
                    if(!captureDevices.Contains(sample.DeviceId))continue;
                    if(!captureSeen.Add(sample.DeviceId) && !candidatePending && edges.Length>0)
                    {candidatePending=true;events.Add(new ControllerEvent {Capture=capture,Candidate=ControllerBinding.FromControl(sample.DeviceId,edges[0])});}
                    continue;
                }
                if(!active.Selected.Contains(sample.DeviceId))continue;
                foreach(string edge in edges)
                    foreach(string action in ControllerConfiguration.Actions)
                    {
                        ControllerBinding b;if(active.Bindings.TryGetValue(action,out b) && b.Matches(sample,edge))
                        {events.Add(new ControllerEvent {Action=action});break;}
                    }
            }
            return events;
        }
    }
    internal static class ControllerUiPolicy
    {
        internal static ControllerDevice[] Search(IEnumerable<ControllerDevice> devices,string query)
        {
            query=(query??"").Trim();
            return devices.Where(d=>query.Length==0 || (d.Name??"").IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0)
                .OrderBy(d=>d.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(d=>d.Id,StringComparer.Ordinal).ToArray();
        }
        internal static int[] Popup(int workX,int workY,int workW,int workH,int x,int top,int bottom,int anchorWidth,float dpi)
        {
            int w=Math.Max(1,Math.Min(workW-8,Math.Max(anchorWidth,(int)Math.Ceiling(540*dpi))));
            int below=Math.Max(0,workY+workH-bottom-4),above=Math.Max(0,top-workY-4);
            int h=Math.Max(1,Math.Min(Math.Max(1,workH-8),Math.Min((int)Math.Ceiling(360*dpi),Math.Max(below,above))));
            x=Math.Max(workX+4,Math.Min(x,workX+workW-w-4));
            int y=below>=h?bottom:top-h;y=Math.Max(workY+4,Math.Min(y,workY+workH-h-4));
            return new[]{x,y,w,h};
        }
    }

}
