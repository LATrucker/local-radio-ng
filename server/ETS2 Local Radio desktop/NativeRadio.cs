using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Resources;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ETS2_Local_Radio_server
{
    internal static class RadioDeviceLabels
    {
        internal static string Name(ControllerDevice device,ControllerConfiguration configuration,string unassigned)
        {
            string name=String.IsNullOrWhiteSpace(device.Name)?unassigned:device.Name;
            var others=configuration.Selected.Where(id=>id!=device.Id && configuration.Devices.ContainsKey(id)).Select(id=>configuration.Devices[id]).ToArray();
            string[] words=name.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);int common=words.Length;
            if(others.Length>0)
            {
                foreach(var other in others)
                {
                    string[] compare=(other.Name??"").Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);int prefix=0;
                    while(prefix<words.Length && prefix<compare.Length && String.Equals(words[prefix],compare[prefix],StringComparison.OrdinalIgnoreCase))prefix++;
                    common=Math.Min(common,prefix);
                }
                if(common>0 && common<words.Length)name=String.Join(" ",words.Skip(common));
            }
            if(configuration.Devices.Values.Any(d=>d.Id!=device.Id && String.Equals(d.Name,device.Name,StringComparison.OrdinalIgnoreCase)))
            {
                using(var sha=System.Security.Cryptography.SHA256.Create())name+=" ["+BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(device.Id))).Replace("-","").Substring(0,6)+"]";
            }
            return name;
        
        }
    }
    internal static class RadioKeyBinding
    {
        internal static bool IsModifier(Keys key)
        {
            return key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey ||
                key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey ||
                key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu;
        }

        internal static bool CanBind(Keys binding)
        {
            Keys key = binding & Keys.KeyCode;
            Keys modifiers = binding & Keys.Modifiers;
            return key > Keys.None && (int)key < 256 && Enum.IsDefined(typeof(Keys), key) &&
                (modifiers & ~(Keys.Control | Keys.Shift)) == Keys.None &&
                (modifiers == Keys.None || !IsModifier(key));
        }

        internal static bool TryParse(string text, out Keys binding)
        {
            binding = Keys.None;
            if (String.IsNullOrWhiteSpace(text)) return false;
            string[] parts = text.Split('+');
            Keys modifiers = Keys.None;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                string part = parts[i].Trim();
                Keys modifier;
                if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) modifier = Keys.Control;
                else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) modifier = Keys.Shift;
                else return false;
                if ((modifiers & modifier) != Keys.None) return false;
                modifiers |= modifier;
            }
            string keyName = parts[parts.Length - 1].Trim();
            if (keyName.Contains(",") || !Enum.TryParse(keyName, true, out Keys key) ||
                (key & Keys.KeyCode) != key || !CanBind(key | modifiers)) return false;
            binding = key | modifiers;
            return true;
        }

        internal static bool Matches(string text, Keys binding)
        {
            return TryParse(text, out Keys saved) && saved == binding;
        }

        internal static string Format(Keys binding)
        {
            return ((binding & Keys.Control) == Keys.Control ? "Ctrl+" : "") +
                ((binding & Keys.Shift) == Keys.Shift ? "Shift+" : "") + (binding & Keys.KeyCode);
        }
    }

    internal sealed class RadioKeyPresses
    {
        private readonly Dictionary<Keys, Keys> pressed = new Dictionary<Keys, Keys>();
        private Keys tappedModifier;

        internal Keys Down(Keys key, Keys modifiers, out bool first)
        {
            // Repeat events keep the chord from the initial press until the main key is released.
            first = !pressed.TryGetValue(key, out Keys binding);
            if (!first) return binding;

            bool modifier = RadioKeyBinding.IsModifier(key);
            // A standalone modifier can only be distinguished from a chord when released.
            tappedModifier = modifier && pressed.Count == 0 && modifiers == Keys.None ? key : Keys.None;
            binding = modifier ? key : key | modifiers;
            pressed.Add(key, binding);
            return binding;
        }

        internal bool Up(Keys key)
        {
            pressed.Remove(key);
            if (tappedModifier != key) return false;
            tappedModifier = Keys.None;
            return true;
        }

        internal void Clear()
        {
            pressed.Clear();
            tappedModifier = Keys.None;
        }
    }

    internal sealed class RadioKeyCapture
    {
        private readonly HashSet<int> held = new HashSet<int>();

        internal void Begin(IEnumerable<int> alreadyHeld)
        {
            held.Clear();
            held.UnionWith(alreadyHeld);
        }

        internal bool WasHeld(Keys key) { return held.Contains((int)key); }
        internal void Release(Keys key) { held.Remove((int)key); }
        internal void Clear() { held.Clear(); }
    }
    // One authoritative, acknowledged playback lease, shared by native/browser controls.
    internal sealed class RadioSession
    {
        private readonly object gate=new object();
        private string desired="native",owner="",epoch="";
        private DateTime until=DateTime.MinValue,targetUntil=DateTime.MinValue;
        private JObject state=new JObject();
        private readonly List<JObject> commands=new List<JObject>();

        // Caller holds gate. A selected browser must acquire within six seconds,
        // then maintain its generation-bound four-second lease. Polling state
        // alone never renews a playback lease or keeps a vanished browser active.
        private void ExpireBrowser(DateTime now)
        {
            if(desired=="native")return;
            if(owner==desired ? now<until : now<targetUntil)return;
            desired="native";targetUntil=DateTime.MinValue;commands.Clear();
            if(owner!="native")
            {owner="";epoch="";until=DateTime.MinValue;state=new JObject();}
        }
        internal string Acquire(string client,DateTime now)
        {
            lock(gate)
            {
                ExpireBrowser(now);
                if(client!=desired || owner.Length>0 && now<until)return null;
                owner=client;epoch=Guid.NewGuid().ToString("N");until=now.AddSeconds(4);state=new JObject();return epoch;
            }
        }
        internal JObject Snapshot(DateTime now,bool includeRows=true)
        {
            lock(gate)
            {
                ExpireBrowser(now);
                var copy=new JObject();
                foreach(var property in state.Properties())if(includeRows || property.Name!="rows")copy[property.Name]=property.Value.DeepClone();
                return new JObject { ["target"]=desired,["owner"]=owner,["connected"]=owner.Length>0 && owner==desired && now<until,["state"]=copy };
            }
        }
        internal bool IsOwner(string client, string generation)
        {
            lock (gate) return !String.IsNullOrEmpty(client) && owner == client && owner == desired &&
                epoch == generation && DateTime.UtcNow < until;
        }
        internal void Target(string target){Target(target,DateTime.UtcNow);}
        internal void Target(string target,DateTime now)
        {
            lock(gate)
            {
                if(desired==target)return;
                desired=target;targetUntil=target=="native"?DateTime.MinValue:now.AddSeconds(6);commands.Clear();
            }
        }
        internal JObject Beat(string client,string generation,JObject next,JArray ack,bool release,DateTime now)
        {
            lock(gate)
            {
                ExpireBrowser(now);
                bool valid=owner==client && epoch==generation && now<until;
                if(!valid)return new JObject {["revoke"]=true};
                if(release)
                {
                    // An old owner handing over to a different browser must not
                    // revoke that newer request. Epoch validation precedes this.
                    if(client==desired && client!="native")
                    {desired="native";targetUntil=DateTime.MinValue;commands.Clear();}
                    owner="";epoch="";until=DateTime.MinValue;state=new JObject();
                    return new JObject {["revoke"]=true};
                }
                if(client!=desired)return new JObject {["revoke"]=true};
                until=now.AddSeconds(4);
                if(next!=null)
                {
                    var copy=(JObject)next.DeepClone();
                    // A compact heartbeat preserves the last roster inside the
                    // current lease only. Never clone that large array needlessly.
                    if(next.Property("rows")==null && state["rows"]!=null)
                    {var rows=state["rows"];state.Remove("rows");copy["rows"]=rows;}
                    state=copy;
                }
                var ids=new HashSet<string>((ack??new JArray()).Values<string>());
                commands.RemoveAll(c=>ids.Contains((string)c["id"]));
                return new JObject {["revoke"]=false,["commands"]=new JArray(commands.Select(c=>c.DeepClone()))};
            }
        }
        internal bool Command(JObject command)
        {
            lock(gate)
            {
                if(commands.Count>=256)return false;
                var copy=(JObject)command.DeepClone();copy["id"]=Guid.NewGuid().ToString("N");commands.Add(copy);return true;
            }
        }

        // The map sees only station keys from the current local playback lease.
        private bool HasMapPlayback(string game, DateTime now)
        {
            ExpireBrowser(now);
            return owner.Length > 0 && owner == desired && now < until &&
                (string)state["game"] == game && (bool?)state["worldReady"] == true && (bool?)state["remote"] != true;
        }

        private IEnumerable<string> MapStationKeys()
        {
            return (state["rows"] as JArray ?? new JArray()).OfType<JObject>()
                .Where(row => row["key"]?.Type == JTokenType.String && (bool?)row["separator"] != true)
                .Select(row => (string)row["key"]);
        }

        internal JObject MapPlayback(string game, DateTime now)
        {
            lock (gate)
            {
                var connected = HasMapPlayback(game, now);
                var current = connected && (string)state["status"] == "playing" ? state["current"] as JObject : null;
                var currentKey = current?["key"]?.Type == JTokenType.String && (bool?)current["separator"] != true
                    ? (string)current["key"] : null;
                return new JObject {
                    ["keys"] = connected ? new JArray(MapStationKeys()) : new JArray(),
                    ["currentKey"] = currentKey
                };
            }
        }

        internal int TuneFromMap(string game, string key, DateTime now)
        {
            lock (gate)
            {
                if (!HasMapPlayback(game, now) || !MapStationKeys().Contains(key, StringComparer.Ordinal)) return 409;
                return Command(new JObject { ["action"] = "choose", ["game"] = game, ["key"] = key }) ? 202 : 503;
            }
        }
    }
    internal static class NativeRadio
    {
        private static readonly string Token=Guid.NewGuid().ToString("N");
        private static readonly ResourceManager Resources=new ResourceManager("ETS2_Local_Radio_server.NativeRadio",typeof(NativeRadio).Assembly);
        private static readonly RadioSession Session=new RadioSession();
        private static readonly object Gate=new object();
        private static JObject options=new JObject();
        private static readonly Dictionary<string, LogEvent> StreamEvents = new Dictionary<string, LogEvent>
        {
            ["reception-level"] = LogEvent.ReceptionLevel,
            ["signal-lost"] = LogEvent.SignalLost, ["gap-band"] = LogEvent.GapBand,
            ["signal-found"] = LogEvent.SignalFound, ["static-error"] = LogEvent.StaticError,
            ["catalogue-error"] = LogEvent.CatalogueError, ["catalogue-ready"] = LogEvent.CatalogueReady,
            ["script-error"] = LogEvent.ScriptError,
            ["selected"] = LogEvent.StreamSelected, ["playing"] = LogEvent.StreamPlaying,
            ["audible-eligible"] = LogEvent.StreamAudible, ["paused"] = LogEvent.StreamPaused,
            ["title-changed"] = LogEvent.TitleChanged, ["waiting"] = LogEvent.StreamBuffering,
            ["stalled"] = LogEvent.StreamStalled, ["resumed"] = LogEvent.StreamResumed,
            ["network-retry"] = LogEvent.StreamRetry, ["media-recovery"] = LogEvent.StreamRetry,
            ["hls-fallback"] = LogEvent.StreamRetry, ["loading-timeout"] = LogEvent.StreamTimeout,
            ["load-giveup"] = LogEvent.StreamTimeout, ["play-blocked"] = LogEvent.StreamPlayRejected,
            ["play-rejected"] = LogEvent.StreamPlayRejected, ["error"] = LogEvent.StreamError
        };
        private static readonly string[] PlaybackActions = { "next", "previous", "toggle", "volume", "choose", "favourite", "refresh" };
        private static string surface="#f0f0f0";
        private static string root;
        private const bool Legacy=false;
        internal static bool IsPlaybackOwner(string client, string generation) => Session.IsOwner(client, generation);
        internal static void RecordLocalPlaybackAction(string action, string game)
        {
            // Legacy controller commands use different names from the web API.
            int actionIndex = action == "goToFavourite" ? 7 : action == "bestReception" ? 8 : action == "preferFavourite" ? 9 : action == "switchBand" ? 10 :
                Array.IndexOf(PlaybackActions, action == "stop" ? "toggle" : action);
            if (actionIndex >= 0) Log.Record(LogEvent.PlaybackAction, code: actionIndex+1, game: game);
        }
        internal static string NativeUrl {get{return "http://127.0.0.1:"+Settings.Port+"/native-radio/v1/ui?native="+Token;}}
        internal static string Asset(string name){return (string)Resources.GetObject(name);}
        internal static void SetWebRoot(string path){root=Path.GetFullPath(path);}
        internal static void ReadOptions(JToken token){lock(Gate)options=token as JObject!=null?(JObject)token.DeepClone():new JObject();}
        internal static JObject Options(){lock(Gate)return (JObject)options.DeepClone();}
        internal static void RememberWindow(JObject value)
        {
            lock(Gate){var saved=options["window"] as JObject??new JObject();saved.Merge(value);options["window"]=saved;}
        }
        internal static void Draft(JObject value)
        {
            lock(Gate)foreach(string key in new[]{"detailsOpen","listOpen","bindingsOpen","pluginsOpen"})
                if(value[key]!=null && value[key].Type==JTokenType.Boolean)options[key]=value[key].DeepClone();
        }
        internal static void SetSurface(string value)
        {if(value!=null && System.Text.RegularExpressions.Regex.IsMatch(value,@"^#[0-9a-fA-F]{6}$"))lock(Gate)surface=value;}
        private static string Surface(){lock(Gate)return surface;}
        private static readonly Lazy<Dictionary<string,Dictionary<string,string>>> CachedTexts=new Lazy<Dictionary<string,Dictionary<string,string>>>(()=>JsonConvert.DeserializeObject<Dictionary<string,Dictionary<string,string>>>(Asset("Languages")));
        private static JObject Texts()
        {
            var all=CachedTexts.Value;
            Dictionary<string,string> row;if(!all.TryGetValue(Settings.Language,out row))row=all["en-GB"];
            var texts=JObject.FromObject(row);
            foreach(var item in all["en-GB"])
                if(texts[item.Key]==null)texts[item.Key]=item.Value;
            return texts;
        }
        private static bool IsLoopbackPeer(IPAddress address)
        {return address!=null && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6?address.MapToIPv4():address);}
        private static string Ui(bool native,bool classic=false)
        {
            return Asset("Ui").Replace("__BOOT__",JsonConvert.SerializeObject(new {token=Token,native=native,classic=classic,language=Settings.Language,texts=Texts(),options=Options(),surface=Surface()}).Replace("<","\\u003c"));
        }
        private static void ValidateClassicAssets(string html)
        {
            var pending=new Queue<Tuple<string,string>>();var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(html,@"(?:src|href)\s*=\s*[""']([^""']+)[""']",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                pending.Enqueue(Tuple.Create(root,match.Groups[1].Value));
            while(pending.Count>0 && visited.Count<512)
            {
                var item=pending.Dequeue();string reference=WebUtility.HtmlDecode(item.Item2);
                if(String.IsNullOrWhiteSpace(reference) || reference.StartsWith("#") || reference.StartsWith("//") || reference.IndexOf(':')>=0)continue;
                reference=reference.Split('?', '#')[0];if(reference.Length==0)continue;
                string path=Path.GetFullPath(Path.Combine(item.Item1,Uri.UnescapeDataString(reference.TrimStart('/')).Replace('/',Path.DirectorySeparatorChar)));
                if(!path.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Web resource escapes configured directory.");
                if(!visited.Add(path))continue;
                if(!File.Exists(path))
                {
                    // @font-face lists alternate encodings. One available source
                    // is sufficient; a missing font family is still an error.
                    string folder=Path.GetDirectoryName(path),stem=Path.GetFileNameWithoutExtension(path);
                    bool fallback=Path.GetFileName(folder).Equals("fonts",StringComparison.OrdinalIgnoreCase) && Directory.Exists(folder) &&
                        new[]{".woff2",".woff",".ttf",".eot",".svg"}.Any(ext=>File.Exists(Path.Combine(folder,stem+ext)));
                    if(fallback || HasEmbeddedGlyphicons(path))continue;
                    throw new FileNotFoundException("Required original Local Radio web resource is missing.",path);
                }
                if(Path.GetExtension(path).Equals(".css",StringComparison.OrdinalIgnoreCase))
                    foreach(System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path),@"url\(\s*['"" ]?([^)'""\s]+)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                        pending.Enqueue(Tuple.Create(Path.GetDirectoryName(path),match.Groups[1].Value));
            }
        }
        // Serve the missing legacy symbol font from the assembly without installing
        // or changing any independently maintained web resources.
        private const string GlyphiconsUrl="/lib/fonts/glyphicons-halflings-regular.woff2";
        private static readonly Lazy<byte[]> GlyphiconsBytes=new Lazy<byte[]>(()=>Convert.FromBase64String(Asset("GlyphiconsWoff2Base64")));
        private static bool HasEmbeddedGlyphicons(string path)
        {
            string folder=Path.GetFullPath(Path.Combine(root,"lib","fonts"));
            return String.Equals(Path.GetDirectoryName(path),folder,StringComparison.OrdinalIgnoreCase) &&
                String.Equals(Path.GetFileNameWithoutExtension(path),"glyphicons-halflings-regular",StringComparison.OrdinalIgnoreCase) &&
                new[]{".woff2",".woff",".ttf",".eot",".svg"}.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase) && GlyphiconsBytes.Value.Length>0;
        }
        private static string Engine(string client,string generation)
        {
            string html=File.ReadAllText(Path.Combine(root,"index.html"),Encoding.UTF8);
            ValidateClassicAssets(html);
            // The original selection routines explicitly start the chosen stream.
            // Suppress only initial markup autoplay (notably the tuning-noise audio)
            // so embedding never emits sound while game/world readiness is unknown.
            html=System.Text.RegularExpressions.Regex.Replace(html,@"(<audio\b[^>]*?)\s+autoplay(?:\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+))?","$1",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var local=new JObject();
            foreach(string game in new[]{"ats","ets2"})
            {
                string stations=game=="ats"?"stations-america.js":"stations-europe.js",cities="cities-"+game+".js";
                if(File.Exists(Path.Combine(root,"stations",stations)))local[game+"Stations"]="/stations/"+stations;
                if(File.Exists(Path.Combine(root,"cities",cities)))local[game+"Map"]="/cities/"+cities;
            }
            string mp3Hosts = client=="native" ? RadioLiveMp3.ProviderPattern : null;
            string boot="<base href='/'> <script>window.__LR_ENGINE="+JsonConvert.SerializeObject(new {token=Token,client=client,epoch=generation,local=local,legacy=Legacy,language=Settings.Language,mp3Hosts=mp3Hosts,noReception=OverlayLanguages.Get(Settings.Language,"no-signal","No station in range")})+";</script><script src='/native-radio/v1/engine.js'></script>";
            if(mp3Hosts != null) boot += "<script src='" + RadioLiveMp3.ScriptPath + "'></script>";
            int index=html.IndexOf('>',html.IndexOf("<head",StringComparison.OrdinalIgnoreCase));
            if(index<0)throw new InvalidDataException("index.html has no head");
            html=html.Insert(index+1,boot);
            return Favourites.Inject(OverlayDesign.Inject(html));
        }
        private static void ReplyBrowserHome(HttpListenerContext context)
        {
            // Keep the public address at /. The short-lived handover cookie only
            // correlates retries while the previous player releases its lease.
            // It is removed as soon as the original local page can be served.
            const string cookieName="lr-browser-start";
            string browser=context.Request.Cookies[cookieName]?.Value;
            Guid browserId;
            if(browser==null || !browser.StartsWith("browser-",StringComparison.Ordinal) ||
                !Guid.TryParseExact(browser.Substring(8),"N",out browserId))
                browser="browser-"+Guid.NewGuid().ToString("N");
            Session.Target(browser);
            string generation=Session.Acquire(browser,DateTime.UtcNow);
            context.Response.SetCookie(new Cookie(cookieName,generation==null?browser:"","/")
            {HttpOnly=true,Secure=context.Request.IsSecureConnection,Expires=generation==null?DateTime.UtcNow.AddSeconds(10):DateTime.UtcNow.AddDays(-1)});
            if(generation==null)
                Reply(context,200,"<!doctype html><script>setTimeout(function(){location.replace('/')},250)</script>","text/html; charset=utf-8");
            else Reply(context,200,Engine(browser,generation),"text/html; charset=utf-8");
        }
        internal static async Task HandleMp3Async(HttpListenerContext context)
        {
            var request = context.Request;
            var origin = request.Url.GetLeftPart(UriPartial.Authority);
            if (request.HttpMethod != "POST" || request.Url.Host != "127.0.0.1" ||
                !IsLoopbackPeer(request.RemoteEndPoint.Address) || request.Headers["Origin"] != origin ||
                request.Headers["X-LocalRadio-Native"] != Token)
            {
                context.Response.StatusCode = 403;
                return;
            }
            if (request.ContentLength64 <= 0 || request.ContentLength64 > 4096)
            {
                context.Response.StatusCode = 400;
                return;
            }
            var body = Read(context);
            string epoch = (string)body["epoch"];
            if (!Session.IsOwner("native", epoch))
            {
                context.Response.StatusCode = 409;
                return;
            }
            await RadioLiveMp3.SendAsync(context, (string)body["url"], () => Session.IsOwner("native", epoch))
                .ConfigureAwait(false);
        }

        internal static bool Handle(HttpListenerContext context)
        {
            string path=context.Request.Url.AbsolutePath;
            bool home=path=="/" || path.Equals("/index.html",StringComparison.OrdinalIgnoreCase);
            bool embeddedFont=path==GlyphiconsUrl && !File.Exists(Path.Combine(root,"lib","fonts","glyphicons-halflings-regular.woff2"));
            if(!home && !embeddedFont && !path.StartsWith("/native-radio/v1/",StringComparison.Ordinal))return false;
            try
            {
                if(embeddedFont)
                {
                    if(context.Request.HttpMethod!="GET"){Reply(context,405,"","text/plain");return true;}
                    byte[] font=GlyphiconsBytes.Value;
                    context.Response.ContentType="font/woff2";context.Response.ContentLength64=font.Length;
                    context.Response.OutputStream.Write(font,0,font.Length);return true;
                }
                if(home)
                {
                    if(context.Request.HttpMethod!="GET"){Reply(context,405,"","text/plain");return true;}
                    ReplyBrowserHome(context);return true;
                }
                if (path == "/native-radio/v1/map-tune")
                {
                    HandleMapTune(context);
                    return true;
                }
                // Diagnostic messages from the map use a separate endpoint.
                if (path == "/native-radio/v1/map-event")
                {
                    var request=context.Request;
                    if (!LocalRadioSettingsApi.Local(request) || request.HttpMethod!="POST" ||
                        !String.Equals(request.Headers["Origin"],request.Url.GetLeftPart(UriPartial.Authority),StringComparison.OrdinalIgnoreCase) ||
                        request.Headers["X-LocalRadio-Map"]!="1")
                    { context.Response.StatusCode=403; return true; }
                    if (request.ContentLength64<=0 || request.ContentLength64>2048)
                    { context.Response.StatusCode=400; return true; }
                    var message=Read(context);
                    string phase=message["phase"]?.Type==JTokenType.String ? (string)message["phase"] : "";
                    switch (phase)
                    {
                        case "selected": case "playing": case "waiting": case "paused":
                        case "error": case "play-rejected": case "static-error": case "reception-level":
                            RecordStreamEvent(message,LogPlayer.Map);
                            context.Response.StatusCode=204;
                            return true;
                        default: context.Response.StatusCode=400; return true;
                    }
                }
                if(path=="/native-radio/v1/ui")
                {
                    Reply(context,200,Ui(IsLoopbackPeer(context.Request.RemoteEndPoint.Address) && context.Request.QueryString["native"]==Token),"text/html; charset=utf-8");return true;
                }
                if(path=="/native-radio/v1/logo" && context.Request.HttpMethod=="GET")
                {
                    string value=context.Request.QueryString["source"];Uri uri;
                    if(!Uri.TryCreate(value,UriKind.Absolute,out uri) || (uri.Scheme!="http" && uri.Scheme!="https")){Reply(context,404,"","text/plain");return true;}
                    bool warm=context.Request.QueryString["warm"]=="1";
                    if(warm && (!IsLoopbackPeer(context.Request.RemoteEndPoint.Address) ||
                        context.Request.Headers["Sec-Fetch-Site"]=="cross-site" || value.Length>2048 || !String.IsNullOrEmpty(uri.UserInfo)))
                    {Reply(context,403,"","text/plain");return true;}
                    byte[] image;if(OverlayDesign.CachedLogo(value,out image))
                    {context.Response.Headers["Cache-Control"]="private, max-age=86400";context.Response.ContentType="image/png";context.Response.ContentLength64=image.Length;context.Response.OutputStream.Write(image,0,image.Length);}
                    else if(warm)
                    {
                        OverlayDesign.WarmSettingsLogo(value);
                        // A queued logo is pending, not a missing file. The settings page retries it briefly.
                        context.Response.Headers["Retry-After"]="1";
                        context.Response.Headers["Cache-Control"]="no-store";
                        Reply(context,202,"","text/plain");
                    }
                    else {context.Response.StatusCode=307;context.Response.RedirectLocation=uri.IsLoopback && uri.Port==Settings.Port?context.Request.Url.GetLeftPart(UriPartial.Authority)+uri.PathAndQuery:value;}return true;
                }
                if(path=="/native-radio/v1/engine.js"){Reply(context,200,Asset("Engine"),"application/javascript");return true;}
                if(path==RadioLiveMp3.ScriptPath){Reply(context,200,RadioLiveMp3.Script,"application/javascript");return true;}
                if(path=="/native-radio/v1/ui.js"){Reply(context,200,Asset("Client"),"application/javascript");return true;}
                if(path=="/native-radio/v1/state" && context.Request.HttpMethod=="GET")
                {
                    var snapshot=Session.Snapshot(DateTime.UtcNow,context.Request.QueryString["rows"]!="0");snapshot["token"]=Token;snapshot["language"]=Settings.Language;snapshot["texts"]=Texts();Json(context,200,snapshot);return true;
                }
                if(path=="/native-radio/v1/engine" && context.Request.HttpMethod=="GET")
                {
                    // Old browser bookmarks also return to the clean root URL.
                    // Internal native-player frames never use this marker.
                    if(context.Request.QueryString["original"]=="1")
                    {context.Response.StatusCode=302;context.Response.RedirectLocation="/";return true;}
                    if(context.Request.QueryString["token"]!=Token){Reply(context,403,"","text/plain");return true;}
                    string client=context.Request.QueryString["client"];
                    if(!ValidClient(client)){Reply(context,400,"","text/plain");return true;}
                    string generation=Session.Acquire(client,DateTime.UtcNow);
                    if(generation==null)Reply(context,200,"<!doctype html><script>setTimeout(function(){location.reload()},500)</script>","text/html");
                    else
                    {
                        Log.Record(LogEvent.PlaybackOwnerChanged, player: client == "native" ? LogPlayer.WebView2 : LogPlayer.Browser);
                        Reply(context,200,Engine(client,generation),"text/html; charset=utf-8");
                    }
                    return true;
                }
                string origin=context.Request.Headers["Origin"];
                if(context.Request.HttpMethod!="POST" || context.Request.Headers["X-LocalRadio-Native"]!=Token || origin!=null && origin!=context.Request.Url.GetLeftPart(UriPartial.Authority))
                {Reply(context,403,"","text/plain");return true;}
                var body=Read(context);string sender=(string)body["client"];
                if(!ValidClient(sender)){Reply(context,400,"","text/plain");return true;}
                if(path=="/native-radio/v1/beat")
                {
                    var result=Session.Beat(sender,(string)body["epoch"],body["state"] as JObject,body["ack"] as JArray,(bool?)body["release"]==true,DateTime.UtcNow);
                    if((bool?)result["revoke"]!=true)
                    {
                        foreach (var item in (body["streamTiming"] as JArray ?? new JArray()).Take(16).OfType<JObject>())
                            RecordStreamEvent(item, sender == "native" ? LogPlayer.WebView2 : LogPlayer.Browser);
                    }
                    Json(context,200,result);return true;
                }
                if(path=="/native-radio/v1/target")
                {
                    string target=(string)body["target"];if(target!="native" && target!=sender){Reply(context,400,"","text/plain");return true;}
                    Session.Target(target);
                    Log.Record(LogEvent.PlaybackHandoffRequested, player: target == "native" ? LogPlayer.WebView2 : LogPlayer.Browser);
                    Json(context,200,new JObject {["accepted"]=true});return true;
                }
                if(path=="/native-radio/v1/command")
                {
                    string action=(string)body["action"];
                    int actionIndex = Array.IndexOf(PlaybackActions, action);
                    if(actionIndex < 0){Reply(context,400,"","text/plain");return true;}
                    var ready=Session.Snapshot(DateTime.UtcNow,false);
                    if((bool?)ready["connected"]!=true || (bool?)ready["state"]["worldReady"]!=true){Reply(context,409,"","text/plain");return true;}
                    bool queued = Session.Command(body);
                    if (queued) Log.Record(LogEvent.PlaybackAction, status: 202, code: actionIndex+1,
                        player: sender == "native" ? LogPlayer.WebView2 : LogPlayer.Browser);
                    Json(context,queued?202:503,new JObject {["queued"]=true});return true;
                }
                Reply(context,404,"","text/plain");return true;
            }
            catch(Exception ex){Log.Error(LogEvent.PlaybackBridgeError, ex);Reply(context,400,"","text/plain");return true;}
        }

        private static void HandleMapTune(HttpListenerContext context)
        {
            var request = context.Request;
            var origin = request.Headers["Origin"];
            bool sameOrigin = String.Equals(origin, request.Url.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
            bool write = request.HttpMethod == "POST";
            if (!LocalRadioSettingsApi.Local(request) || request.Headers["X-LocalRadio-Map"] != "1" ||
                request.Headers["Sec-Fetch-Site"] == "cross-site" || ((origin != null || write) && !sameOrigin))
            { context.Response.StatusCode = 403; return; }
            if (!write && request.HttpMethod != "GET")
            { context.Response.StatusCode = 405; return; }

            string game = request.QueryString["game"];
            if ((game != "ats" && game != "ets2") ||
                (write && (request.ContentLength64 <= 0 || request.ContentLength64 > 8192)))
            { context.Response.StatusCode = 400; return; }

            if (!write)
            {
                Json(context, 200, Session.MapPlayback(game, DateTime.UtcNow));
                return;
            }

            // Only a station key already published by the player can be queued.
            var selection = Read(context)["key"];
            if (selection?.Type != JTokenType.String || String.IsNullOrEmpty((string)selection))
            { context.Response.StatusCode = 400; return; }
            int status = Session.TuneFromMap(game, (string)selection, DateTime.UtcNow);
            if (status == 202) Log.Record(LogEvent.PlaybackAction, status: 202, code: Array.IndexOf(PlaybackActions, "choose") + 1,
                game: game, player: LogPlayer.Map);
            context.Response.StatusCode = status;
        }

        private static void RecordStreamEvent(JObject item, LogPlayer player)
        {
            // Treat the player message as untrusted. Never log the supplied strings or payload.
            if (item["phase"]?.Type != JTokenType.String ||
                !StreamEvents.TryGetValue((string)item["phase"], out var entry)) return;
            string game = item["game"]?.Type == JTokenType.String ? (string)item["game"] : null;
            int? elapsed = LogNumber(item["elapsedMs"], 0, Int32.MaxValue);
            int? code = LogNumber(item["code"], 0, entry==LogEvent.SignalFound?5:4);
            int? status = LogNumber(item["http"], 100, 599);
            int? operation = LogNumber(item["requestId"], 1, Int32.MaxValue);
            var level = entry == LogEvent.StreamTimeout || entry == LogEvent.StreamPlayRejected || entry == LogEvent.StreamError
                || entry==LogEvent.StaticError || entry==LogEvent.CatalogueError || entry==LogEvent.ScriptError || status>=400
                ? LogLevel.Warning : LogLevel.Info;
            uint? key = item["stationRef"]?.Type==JTokenType.Integer && UInt32.TryParse((string)item["stationRef"],out var parsed)
                ? parsed : (uint?)null;
            StreamDiagnostic detail=null;
            if(entry==LogEvent.CatalogueError || entry==LogEvent.CatalogueReady || entry==LogEvent.ScriptError)
                detail=StreamDiagnostic.Source(LogNumber(item["file"],1,18), LogNumber(item["line"],1,10000000),
                    LogNumber(item["column"],1,10000000), LogNumber(item["count"],0,1000000));
            else if(entry==LogEvent.StaticError) detail=StreamDiagnostic.Source(code==2?16:15);
            else if(key.HasValue || player==LogPlayer.Map || entry==LogEvent.StreamError || entry==LogEvent.StreamTimeout)
                detail=StreamDiagnostic.ForPlayer(key,game,LogNumber(item["index"],0,1000000),
                    LogNumber(item["ready"],0,4),LogNumber(item["network"],0,3));
            if (player==LogPlayer.Map && detail!=null && entry==LogEvent.ReceptionLevel)
            {
                detail.Bars=LogNumber(item["bars"],0,5);
                detail.QualityEnabled=LogNumber(item["simulation"],0,1);
                detail.ProgramPermille=LogNumber(item["program"],0,1000);
                detail.NoisePermille=LogNumber(item["noise"],0,1000);
            }
            Log.Record(entry, level, status, code, elapsed, game, player, operation, detail:detail);
        }

        private static int? LogNumber(JToken value, int minimum, int maximum)
        {
            if (!(value is JValue) || !Int32.TryParse((string)value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int number) || number < minimum || number > maximum) return null;
            return number;
        }
        private static bool ValidClient(string value){return value=="native" || value!=null && value.Length>=8 && value.Length<=80 && value.All(c=>Char.IsLetterOrDigit(c) || c=='-');}
        private static JObject Read(HttpListenerContext context)
        {
            if(context.Request.ContentLength64>16*1024*1024)throw new InvalidDataException("Radio request too large");
            using(var reader=new StreamReader(context.Request.InputStream,Encoding.UTF8))
            {
                var text=new StringBuilder();char[] chars=new char[8192];int count;
                while((count=reader.Read(chars,0,chars.Length))>0){text.Append(chars,0,count);if(text.Length>16*1024*1024)throw new InvalidDataException("Radio request too large");}
                return JObject.Parse(text.ToString());
            }
        }
        private static void Json(HttpListenerContext c,int code,JObject value){Reply(c,code,value.ToString(Formatting.None),"application/json; charset=utf-8");}
        private static void Reply(HttpListenerContext c,int code,string value,string type)
        {
            byte[] bytes=Encoding.UTF8.GetBytes(value);c.Response.StatusCode=code;c.Response.ContentType=type;c.Response.ContentLength64=bytes.Length;c.Response.Headers["Cache-Control"]="no-store";c.Response.OutputStream.Write(bytes,0,bytes.Length);
        }
    }
}
