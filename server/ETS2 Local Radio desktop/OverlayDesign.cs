// Local Radio overlay v1.0.0. Display data and rendering shared by both target versions.
// The original HD Radio symbol is bundled below; it is never approximated with a font.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Resources;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Capture.Hook.Common;

namespace ETS2_Local_Radio_server
{
    internal sealed class OverlayState
    {
        public string game, mode, stationId, primaryName, englishName, localizedName, frequency, bandLabel, songTitle, playbackSession;
        public string sourceId,engineClient,engineEpoch;
        public long playbackStartedAt;
        public string formatPrimary, formatEnglish, locationPrimary, locationEnglish, locationLocalized, callsign;
        public string countryPrimary, countryEnglish, signalKind, logo, status, statusText;
        public int hdNumber;
        public int? signalLevel;
        public long sequence,stationSelection;
        public bool worldReady;
        public bool isFavourite;
        public string noticeText,noticeId;
        public string worldEpoch;
        public bool preloadOnly;
        public string[] logoHints;
    }

    internal static class OverlayDesign
    {
        internal static bool OriginalAppearance {get{return false;}}
        private static readonly Lazy<string> BridgeScript = new Lazy<string>(() =>
        {
            using (var stream = typeof(OverlayDesign).Assembly.GetManifestResourceStream("LocalRadioNG.OverlayBridge.js"))
            using (var reader = new StreamReader(stream))
                return reader.ReadToEnd();
        });
        private const string HdOriginalBase64 = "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";
        private static readonly string Token = Guid.NewGuid().ToString("N");
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Bitmap> Logos = new Dictionary<string, Bitmap>();
        private static readonly Dictionary<string, long> Used = new Dictionary<string, long>();
        private static readonly HashSet<string> Loading = new HashSet<string>();
        private static readonly Dictionary<string, DateTime> Failures = new Dictionary<string, DateTime>();
        private static readonly LinkedList<string> Waiting = new LinkedList<string>();
        private static long useClock;
        private static string WebRoot=NgData.WebDirectory;
        internal static void SetWebRoot(string path) { WebRoot=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar); }
        private static OverlayState current;
        private static OverlayOptions options=new OverlayOptions();
        private static readonly OverlayVisibility visibility=new OverlayVisibility();
        private static bool presentedVisible;
        private static string expiredNoticeId="";
        private static DateTime noticeUntil=DateTime.MinValue;
        private static int surfaceWidth,surfaceHeight;
        private static DateTime surfaceReceived=DateTime.MinValue;
        private static float surfaceDpi=1;
        private static Action<int,int> surfaceHandler;
        private static string optionsGame="";
        private static string pendingWorldEntryGame;
        private static bool Ready(){return current!=null && current.worldReady && current.status!="hidden" && DateTime.UtcNow-received<TimeSpan.FromSeconds(4);}

        internal static void SimulatorChanged(string game)
        {
            lock(Gate)pendingWorldEntryGame=Settings.IsOverlayGame(game)?game:null;
        }

        internal static void Toggle()
        {
            lock(Gate)
            {
                if(options.Mode=="off")return;
                bool show=visibility.Toggle(options,visibleWanted || presentedVisible && !displayExpired && Ready());
                displayExpired=!show;displayStarted=false;showUntil=DateTime.MinValue;
                visibleWanted=show && Ready();NewCommand();
                Log.Record(LogEvent.OverlayToggle, code: visibleWanted ? 1 : 0, game: current == null ? Main.currentGame : current.game);
            }
            ScheduleWork();
        }
        internal static void ApplySettings()
        {
            lock(Gate)
            {
                string game = Main.currentGame;
                if (!Settings.IsOverlayGame(game)) game = current?.game ?? game;
                var next=Settings.OptionsForGame(game);next.Validate();
                if (optionsGame == game && options.ConfigurationKey == next.ConfigurationKey) return;
                bool modeChanged=options.Mode!=next.Mode || optionsGame!=game;
                bool durationChanged=options.DurationSeconds!=next.DurationSeconds;
                optionsGame=game;
                options=next;if(modeChanged)visibility.EndTemporary();
                if(!modeChanged && durationChanged && displayStarted)
                    showUntil=firstPresentedAt.AddSeconds(options.DurationSeconds);
                if(modeChanged){displayExpired=false;displayStarted=false;showUntil=DateTime.MinValue;}
                if(current!=null)desiredSignature=ImageSignature(current,options);
                visibleWanted=visibility.Allowed(options,Ready() && current.game==game) &&
                    (options.Mode=="permanent" || !modeChanged && visibleWanted && !displayExpired);
                NewCommand();
            }
            ScheduleWork();
        }
        internal static object ControlStatus()
        {
            lock(Gate)return new {mode=options.Mode,temporary=visibility.Temporary,manuallyHidden=options.Mode=="permanent" && visibility.Suppressed,requestedVisible=visibleWanted,visible=presentedVisible,confirmed=commandAcknowledged,worldReady=Ready(),revision=commandSequence};
        }
        [DllImport("user32.dll")]private static extern uint GetDpiForWindow(IntPtr window);
        private static void RefreshSurfaceDpi()
        {
            try
            {
                var p=Station.CaptureProcess;if(p==null || p.Process.HasExited)return;
                float next=GetDpiForWindow(p.Process.MainWindowHandle)/96f;if(next<.5f || next>4f)return;
                lock(Gate){if(Math.Abs(next-surfaceDpi)<.01f)return;surfaceDpi=next;NewCommand();}
            }
            catch(EntryPointNotFoundException){}catch(DllNotFoundException){}catch(InvalidOperationException){}
        }
        private static string LayoutSignature(int width,int height)
        {return "|layout:"+width+"x"+height+"|"+options.Key+"|dpi:"+surfaceDpi.ToString(CultureInfo.InvariantCulture);}
        private static void OnOverlaySurface(int width,int height)
        {
            if(width<1 || height<1 || width>32768 || height>32768)return;
            lock(Gate)
            {
                surfaceReceived=DateTime.UtcNow;
                if(surfaceWidth==width && surfaceHeight==height)return;
                surfaceWidth=width;surfaceHeight=height;NewCommand();
            }
            ScheduleWork();
        }

        private static DateTime received = DateTime.MinValue, showUntil = DateTime.MinValue,firstPresentedAt=DateTime.MinValue;
        private static readonly TimeSpan SourceTimeout=TimeSpan.FromSeconds(4);
        private static string lastNoticeId = "";
        private static bool displayStarted;
        private static DateTime nextPaintAttempt = DateTime.MinValue;
        private static readonly System.Threading.Timer Watchdog = new System.Threading.Timer(CheckExpiry, null, 250, 250);

        // Only same-origin, loopback player pages receive the session token.
        internal static string Inject(string html)
        {
            if (html.IndexOf("data-localradio-overlay-design", StringComparison.Ordinal) >= 0) return html;
            string script = "<script data-localradio-overlay-design>window.__localRadioOverlayToken='" + Token + "';</script>" +
                "<script src='/overlay-design-v1/bridge.js'></script>";
            int index = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            return index < 0 ? html + script : html.Insert(index, script);
        }

        internal static bool Handle(HttpListenerContext context)
        {
            string path = context.Request.Url.AbsolutePath;
            if (!path.StartsWith("/overlay-design-v1/", StringComparison.Ordinal)) return false;
            try
            {
                if (!IPAddress.IsLoopback(context.Request.RemoteEndPoint.Address)) { Reply(context, 403, "", "text/plain"); return true; }
                if (path == "/overlay-design-v1/bridge.js" && context.Request.HttpMethod == "GET")
                {
                    context.Response.Headers["Cache-Control"]="no-cache";
                    Reply(context, 200, BridgeScript.Value, "application/javascript; charset=utf-8");
                    return true;
                }
                if(path=="/overlay-design-v1/session" && context.Request.HttpMethod=="GET")
                {
                    string requestOrigin=context.Request.Headers["Origin"];
                    bool same=String.IsNullOrEmpty(requestOrigin) || String.Equals(requestOrigin,context.Request.Url.GetLeftPart(UriPartial.Authority),StringComparison.OrdinalIgnoreCase);
                    if(!same || context.Request.Headers["X-LocalRadio-Overlay-Handshake"]!="1")
                    {Reply(context,403,"","text/plain");return true;}
                    Reply(context,200,JsonConvert.SerializeObject(new {token=Token}),"application/json");return true;
                }
                if(path=="/overlay-design-v1/control" && context.Request.HttpMethod=="GET")
                {Reply(context,200,JsonConvert.SerializeObject(ControlStatus()),"application/json");return true;}
                if (path != "/overlay-design-v1/state" && path!="/overlay-design-v1/toggle" || context.Request.HttpMethod != "POST") { Reply(context, 404, "", "text/plain"); return true; }
                string origin = context.Request.Headers["Origin"];
                if (context.Request.Headers["X-LocalRadio-Overlay"] != Token ||
                    (!String.IsNullOrEmpty(origin) && !String.Equals(origin, context.Request.Url.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)))
                { Reply(context, 403, "", "text/plain"); return true; }
                if(path=="/overlay-design-v1/toggle")
                {Toggle();Reply(context,200,JsonConvert.SerializeObject(ControlStatus()),"application/json");return true;}
                string json;
                using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                {
                    char[] buffer = new char[16385]; int count = 0, n;
                    while (count < buffer.Length && (n = reader.Read(buffer, count, buffer.Length - count)) > 0) count += n;
                    if (count > 16384) { Reply(context, 413, "", "text/plain"); return true; }
                    json = new string(buffer, 0, count);
                }
                var state = JsonConvert.DeserializeObject<OverlayState>(json, new JsonSerializerSettings {MaxDepth = 8, TypeNameHandling = TypeNameHandling.None});
                if (state == null || (state.game != "ats" && state.game != "ets2") || (state.mode != "station" && state.mode != "frequency"))
                { Reply(context, 400, "", "text/plain"); return true; }
                if(state.preloadOnly) {
                    lock(Gate) {
                        foreach(var value in (state.logoHints ?? new string[0]).Take(32)) QueueLogo(Clean(value,2048),false);
                    }
                } else Accept(state);
                Reply(context, 200, "{\"Success\":true,\"overlayVersion\":\"1.0.0\"}", "application/json");
            }
            catch (Exception ex) { Log.Error(LogEvent.OverlayRequestError, ex); Reply(context, 400, "", "text/plain"); }
            return true;
        }

        private static void Reply(HttpListenerContext context, int status, string text, string type)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            context.Response.StatusCode = status; context.Response.ContentType = type; context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length); context.Response.OutputStream.Flush();
        }

        internal static bool CachedLogo(string path,out byte[] bytes)
        {
            bytes=null;Bitmap copy;
            lock(Gate){Bitmap cached;if(!Logos.TryGetValue(path,out cached))return false;copy=(Bitmap)cached.Clone();Used[path]=++useClock;}
            using(copy)using(var stream=new MemoryStream()){copy.Save(stream,ImageFormat.Png);bytes=stream.ToArray();return true;}
        }

        // Settings use the same bounded download queue and validated image cache as the overlay.
        internal static void WarmSettingsLogo(string source)
        {
            lock(Gate)QueueLogo(source,false);
        }
        internal static bool Active { get { lock (Gate) return current != null && DateTime.UtcNow - received < TimeSpan.FromSeconds(4); } }
        internal static void Legacy(string name, string signal, string logo, string city)
        {
            if (Active || (Main.currentGame!="ats" && Main.currentGame!="ets2")) return;
            int bars;
            Accept(new OverlayState {game=Main.currentGame,mode="station",status="playing",stationId=Clean(name),
                primaryName=name,logo=logo,locationPrimary=city,
                signalLevel=Int32.TryParse(signal,out bars) ? (int?)bars : null});
        }
        private static string Clean(string s, int limit = 512)
        {
            if (s == null) return "";
            string result = new string(s.Where(c => !Char.IsControl(c)).Take(limit).ToArray()).Trim();
            return result.Length > 0 && Char.IsHighSurrogate(result[result.Length - 1]) ? result.Substring(0, result.Length - 1) : result;
        }

        // Validate game-specific fields again at the trust boundary, independently of JavaScript.
        internal static void Normalize(OverlayState s)
        {
            s.primaryName=s.primaryName??""; s.englishName="";
            s.localizedName=Clean(s.localizedName,350);
            s.frequency=Clean(s.frequency,Int32.MaxValue); s.bandLabel=Clean(s.bandLabel,4); s.stationId=Clean(s.stationId);
            s.formatPrimary=Clean(s.formatPrimary); s.formatEnglish=Clean(s.formatEnglish);
            s.locationPrimary=Clean(s.locationPrimary); s.locationEnglish=Clean(s.locationEnglish); s.locationLocalized=Clean(s.locationLocalized); s.callsign=Clean(s.callsign,40);
            s.countryPrimary=Clean(s.countryPrimary); s.countryEnglish=Clean(s.countryEnglish); s.logo=Clean(s.logo,2048);
            s.signalKind=Clean(s.signalKind,4); s.statusText=Clean(s.statusText,40);
            if (s.status != "playing" && s.status != "no-signal" && s.status != "hidden") s.status="hidden";
            if (s.hdNumber < 2 || s.hdNumber > 4) s.hdNumber=0;
            if (s.signalLevel.HasValue && (s.signalLevel < 0 || s.signalLevel > 5)) s.signalLevel=null;
            if (s.game == "ets2")
            {
                s.mode="station"; s.hdNumber=0;
            }
            if (s.bandLabel != "FM" && s.bandLabel != "AM" && s.bandLabel != "WX") s.bandLabel="";
            s.worldEpoch=Clean(s.worldEpoch,160);
            s.noticeText=Clean(s.noticeText,1024);s.noticeId=Clean(s.noticeId,120);
            if(!s.worldReady)s.status="hidden";
            s.songTitle=s.status=="playing"?Clean(s.songTitle,300):"";
            s.playbackSession=Clean(s.playbackSession,160);
            s.sourceId=Clean(s.sourceId,80);
            s.engineClient=Clean(s.engineClient,80);s.engineEpoch=Clean(s.engineEpoch,64);
            if(s.status!="playing" || String.IsNullOrEmpty(s.sourceId) || String.IsNullOrEmpty(s.playbackSession))s.playbackStartedAt=0;
            if (s.status == "no-signal")
            {
                // Keep the band identity for timed overlays. Never retain a previous station's artwork.
                bool gap = s.game=="ats" ? s.stationId=="gap:AM" || s.stationId=="gap:FM" : s.stationId=="gap:ets2";
                string band = gap && s.game=="ats" ? s.stationId.Substring(4) : "";
                s.statusText=(band.Length==0 ? "" : band+" · ")+OverlayLanguages.Get(Settings.Language,"no-signal","No station in range");
                s.primaryName=""; s.englishName=""; s.localizedName=""; s.isFavourite=false;
                s.stationId=gap ? s.stationId : "";
                s.logo=gap ? "lib/img/no-reception.svg" : "";
                s.callsign=""; s.locationPrimary=""; s.locationEnglish=""; s.locationLocalized=""; s.countryPrimary=""; s.countryEnglish="";
                s.formatPrimary=""; s.formatEnglish=""; s.signalLevel=null;
                if (s.mode != "frequency") { s.frequency=""; s.bandLabel=band; s.hdNumber=0; }
            }
        }

        private static long commandSequence;
        private static string commandId="", eventKey="", desiredSignature="", preparedSignature="", preparedKey="";
        private static byte[] preparedPng;
        private static SongTitleLayer preparedSongTitle;
        private static string rejectedLayoutSignature="";
        private static int preparedHeight, preparedWidth, preparedWindowWidth, preparedWindowHeight;
        private static bool workerBusy, attachBusy, commandAcknowledged, visibleWanted, displayExpired;
        private static string boundGame="";
        private static Capture.Interface.CaptureInterface boundInterface;
        private static DateTime nextAttach=DateTime.MinValue;

        private static void NewCommand()
        {
            commandSequence++;
            commandId=Guid.NewGuid().ToString("N");
            commandAcknowledged=false;
            nextPaintAttempt=DateTime.MinValue;
        }

        private static string VisibleSongTitle(OverlayState s,OverlayOptions value)
        {
            return s.status=="playing" && value.Shows(OverlayInformation.SongTitle) ? s.songTitle??"" : "";
        }

        private static string SongTitleKey(OverlayState s,string title)
        {
            return title.Length==0?"":JsonConvert.SerializeObject(new[]{s.game,s.playbackSession,s.stationId,title});
        }

        private static string ImageSignature(OverlayState s,OverlayOptions value)
        {
            // Metadata updates do not invalidate artwork while the title row is disabled.
            return JsonConvert.SerializeObject(new {s.game,name=StationDisplayName(s,value),s.frequency,s.bandLabel,
                song=SongTitleKey(s,VisibleSongTitle(s,value)),
                s.hdNumber,s.formatPrimary,s.formatEnglish,s.locationPrimary,s.locationEnglish,s.locationLocalized,s.callsign,
                s.countryPrimary,s.countryEnglish,s.signalLevel,s.signalKind,s.logo,s.statusText,s.isFavourite,s.noticeText,s.noticeId,
                cardStatus=s.status=="hidden"?"playing":s.status,vr=Settings.VR});
        }

        internal static bool ShouldAcceptSource(OverlayState previous,OverlayState state,bool recent)
        {
            if(!recent || previous==null || previous.game!=state.game || previous.sourceId==state.sourceId)return true;
            // Embedded and browser players can publish simultaneously. Only a newer playing session
            // can replace the active source while its heartbeats keep arriving.
            if(state.playbackStartedAt>0)return state.playbackStartedAt>previous.playbackStartedAt;
            return String.IsNullOrEmpty(previous.sourceId) && previous.playbackStartedAt==0;
        }

        private static void Accept(OverlayState state)
        {
            Normalize(state);
            bool managed=!String.IsNullOrEmpty(state.engineClient);
            if(managed && !NativeRadio.IsPlaybackOwner(state.engineClient,state.engineEpoch))return;
            lock(Gate)
            {
                // A verified running game wins over stale browser tabs.
                if ((Main.currentGame=="ats" || Main.currentGame=="ets2") && Main.currentGame!=state.game) return;
                if(!managed)
                {
                    bool recent=DateTime.UtcNow-received<SourceTimeout;
                    if(recent && current!=null && NativeRadio.IsPlaybackOwner(current.engineClient,current.engineEpoch))return;
                    if(!ShouldAcceptSource(current,state,recent))return;
                }
                if(optionsGame!=state.game)
                {
                    options=Settings.OptionsForGame(state.game);optionsGame=state.game;
                    visibility.EndTemporary();
                }
                state.sequence=0;
                var previous=current;
                bool ready=state.worldReady && state.status!="hidden" && (!String.IsNullOrEmpty(state.stationId) ||
                    options.Mode=="permanent" && state.status=="no-signal");
                // A new playback owner has its own world epoch and cannot by itself trigger a world entry.
                if(state.worldReady && state.game==Main.currentGame && previous!=null && previous.game==state.game &&
                    !String.IsNullOrEmpty(state.sourceId) && previous.sourceId==state.sourceId &&
                    !String.IsNullOrEmpty(state.worldEpoch) && !String.IsNullOrEmpty(previous.worldEpoch) &&
                    previous.worldEpoch!=state.worldEpoch)pendingWorldEntryGame=state.game;
                bool worldEntry=ready && state.game==pendingWorldEntryGame;
                if(worldEntry)pendingWorldEntryGame=null;
                bool selected=visibility.TakeStationSelection(state.sourceId,state.stationSelection);
                string nextEvent=state.game+"|"+state.worldEpoch+"|"+state.worldReady+"|"+state.mode+"|"+state.stationId+"|"+state.status+"|"+state.primaryName+"|"+state.frequency+"|"+state.hdNumber+"|"+options.Mode;
                bool incomingNotice=!String.IsNullOrEmpty(state.noticeId) && state.noticeId!=lastNoticeId;
                if(incomingNotice){lastNoticeId=state.noticeId;noticeUntil=DateTime.UtcNow.AddSeconds(3);}
                if(previous!=null && nextEvent==eventKey && String.IsNullOrEmpty(state.noticeId) &&
                    !String.IsNullOrEmpty(previous.noticeId) && previous.noticeId!=expiredNoticeId)
                {state.noticeId=previous.noticeId;state.noticeText=previous.noticeText;}
                if(state.noticeId==expiredNoticeId){state.noticeId="";state.noticeText="";}
                string nextImage=ImageSignature(state,options);bool newImage=nextImage!=desiredSignature;
                current=state;received=DateTime.UtcNow;eventKey=nextEvent;desiredSignature=nextImage;

                // Signal, stream and metadata updates can refresh a visible card without arming its timer.
                bool wasVisible=visibleWanted;
                visibility.StationChanged(options,selected || worldEntry,ready);
                bool start=visibility.Allowed(options,ready) &&
                    (selected || worldEntry || options.Mode=="permanent" && !wasVisible);
                if(start)
                {
                    displayStarted=false;displayExpired=false;showUntil=DateTime.MinValue;
                    visibleWanted=true;
                }
                if(!ready)
                {
                    visibility.EndTemporary();
                    if(wasVisible){visibleWanted=false;displayExpired=true;}
                }
                if(start || visibleWanted!=wasVisible || newImage && visibleWanted)NewCommand();
                if(state.status=="hidden" && String.IsNullOrEmpty(state.stationId))
                {preparedPng=null;preparedSongTitle=null;preparedSignature="";preparedKey="";preparedHeight=0;}

                QueueLogo(state.logo,true);
            }
            ScheduleWork();
        }

        private static void CheckExpiry(object unused)
        {
            lock(Gate)
            {
                if(current!=null)
                {
                    bool wrongGame=(Main.currentGame=="ats" || Main.currentGame=="ets2") && Main.currentGame!=current.game;
                    bool timedOut=DateTime.UtcNow-received>SourceTimeout;
                    bool elapsed=displayStarted && visibility.Timed(options) && DateTime.UtcNow>=showUntil;
                    if(!String.IsNullOrEmpty(current.noticeId) && DateTime.UtcNow>=noticeUntil)
                    {
                        expiredNoticeId=current.noticeId;current.noticeId="";current.noticeText="";
                        desiredSignature=ImageSignature(current,options);if(visibleWanted)NewCommand();
                    }
                    if(visibleWanted && (!visibility.Allowed(options,true) || wrongGame || timedOut || elapsed))
                    {
                        visibleWanted=false;displayExpired=elapsed || options.Mode!="permanent" && displayStarted || options.Mode=="off";
                        if(elapsed || wrongGame || timedOut)visibility.EndTemporary();
                        NewCommand();
                    }
                }
            }
            RefreshSurfaceDpi();
            ScheduleDiskCacheMaintenance();
            // Process discovery, injection, card rendering and IPC never run on the HTTP path.
            ScheduleWork();
        }

        internal static void Hide()
        {
            lock(Gate)
            {
                if(visibleWanted){visibleWanted=false;displayExpired=true;NewCommand();}
            }
            ScheduleWork();
        }

        private static void ScheduleWork()
        {
            lock(Gate){if(workerBusy)return;workerBusy=true;}
            Task.Run(() => {
                try { PrepareCapture(); PrepareAndPublish(); }
                catch(Exception ex){Log.Error(LogEvent.OverlayRenderError, ex);}
                finally {lock(Gate)workerBusy=false;}
            });
        }

        private static bool Running(string game)
        {
            var processes=System.Diagnostics.Process.GetProcessesByName(game=="ats"?"amtrucks":"eurotrucks2");
            bool any=processes.Length>0;
            foreach(var process in processes)process.Dispose();
            return any;
        }

        [DllImport("user32.dll")]private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]private static extern bool IsIconic(IntPtr window);
        private static DateTime unpresentedSince=DateTime.MinValue,lastHookRecovery=DateTime.MinValue;
        private static void PrepareCapture()
        {
            string candidate;
            lock(Gate)
            {
                if(options.Mode=="off" || attachBusy || DateTime.UtcNow<nextAttach)return;
                nextAttach=DateTime.UtcNow.AddSeconds(1);
                candidate=Main.currentGame;
                if(candidate!="ats" && candidate!="ets2")candidate=current==null?"":current.game;
                attachBusy=true;
            }
            // Injection can wait for the game without blocking requests or card preparation.
            Task.Run(() => {
                try
                {
                    if((candidate!="ats" && candidate!="ets2") || !Running(candidate))
                    {
                        bool ats=Running("ats"),ets2=Running("ets2");
                        candidate=ats==ets2?"":ats?"ats":"ets2";
                    }
                    if(String.IsNullOrEmpty(candidate) || !Running(candidate))return;
                    var capture=Station.CaptureProcess;
                    if(capture==null || capture.Process.HasExited || capture.Process.ProcessName!=(candidate=="ats"?"amtrucks":"eurotrucks2") || capture.CaptureInterface.GetHookStatus().State=="stopped")
                    {
                        Station.AttachProcess(candidate=="ats"?"amtrucks":"eurotrucks2",true);
                        capture=Station.CaptureProcess;
                    }
                    if(capture==null)return;
                    var health=capture.CaptureInterface.GetHookStatus();
                    bool active=false;
                    try{active=!IsIconic(capture.Process.MainWindowHandle) && GetForegroundWindow()==capture.Process.MainWindowHandle;}catch{}
                    lock(Gate)
                    {
                        bool pending=active && Ready() && visibleWanted && !commandAcknowledged && CurrentFrameKey().Length>0 && health.State=="hooked";
                        if(!pending)unpresentedSince=DateTime.MinValue;
                        else if(unpresentedSince==DateTime.MinValue)unpresentedSince=DateTime.UtcNow;
                        else if(DateTime.UtcNow-unpresentedSince>TimeSpan.FromSeconds(12) && DateTime.UtcNow-lastHookRecovery>TimeSpan.FromSeconds(15))
                        {
                            lastHookRecovery=DateTime.UtcNow;unpresentedSince=DateTime.UtcNow;
                            capture.CaptureInterface.RequestHookRefresh();NewCommand();
                            Log.Record(LogEvent.OverlayHookRetry, LogLevel.Warning);
                        }
                    }
                    var channel=capture.CaptureInterface;
                    lock(Gate)
                    {
                        if(boundInterface!=channel)
                        {
                            if(boundInterface!=null){boundInterface.OverlayPresented-=OnOverlayPresented;if(surfaceHandler!=null)boundInterface.OverlaySurface-=surfaceHandler;}
                            boundInterface=channel;boundGame=candidate;
                            boundInterface.OverlayPresented+=OnOverlayPresented;
                            surfaceHandler=(width,height)=>{lock(Gate){if(boundInterface==channel)OnOverlaySurface(width,height);}};
                            boundInterface.OverlaySurface+=surfaceHandler;
                            surfaceWidth=surfaceHeight=0;surfaceReceived=DateTime.MinValue;presentedVisible=false;
                            // A callback queued by the old process must not start the new process's timer.
                            NewCommand();
                        }
                    }
                }
                catch(Exception ex){Log.Error(LogEvent.OverlayHookError, ex);}
                finally {lock(Gate)attachBusy=false;}
            });
        }

        private static void OnOverlayPresented(string requestId,long sequence,string frameKey,bool visible)
        {
            lock(Gate)
            {
                if(current==null || requestId!=commandId || sequence!=commandSequence || visible!=visibleWanted ||
                    frameKey!=(visible?CurrentFrameKey():""))return;
                if(visible && (!current.worldReady || current.status=="hidden" || displayExpired ||
                    DateTime.UtcNow-received>TimeSpan.FromSeconds(4) || boundGame!=current.game ||
                    ((Main.currentGame=="ats" || Main.currentGame=="ets2") && Main.currentGame!=current.game)))return;
                if(presentedVisible!=visible) Log.Record(LogEvent.OverlayPresented, code: visible ? 1 : 0, game: current.game);
                commandAcknowledged=true;presentedVisible=visible;
                if(visible && !displayStarted)
                {
                    displayStarted=true;firstPresentedAt=DateTime.UtcNow;showUntil=firstPresentedAt.AddSeconds(options.DurationSeconds);
                }
            }
        }

        private static string CurrentFrameKey()
        {
            string signature=FrameSignature(LayoutWindowWidth(),LayoutWindowHeight(),includeLogo:false);
            return preparedPng!=null && (preparedSignature==signature || preparedSignature==signature+"|logo-ready")?preparedKey:"";
        }

        // A missing image must not hold back the station name or reception indicators.
        // Include cache readiness so the renderer refreshes the same card when its own logo arrives.
        private static string FrameSignature(int width,int height,bool includeLogo=true)
        {
            bool logoReady=includeLogo && options.Shows(OverlayInformation.Logo) && !String.IsNullOrEmpty(current?.logo) && Logos.ContainsKey(current.logo);
            return desiredSignature+LayoutSignature(width,height)+(logoReady?"|logo-ready":"");
        }

        private static void PrepareAndPublish()
        {
            int windowWidth=LayoutWindowWidth(),windowHeight=LayoutWindowHeight();
            OverlayState snapshot;OverlayOptions layoutOptions;float dpi;
            string imageSignature;
            Bitmap logoCopy=null;
            SongTitleLayer previousSongTitle;
            bool needImage;
            lock(Gate)
            {
                if(current==null)return;
                snapshot=JsonConvert.DeserializeObject<OverlayState>(JsonConvert.SerializeObject(current));layoutOptions=options.Copy();dpi=surfaceDpi;
                previousSongTitle=preparedSongTitle;
                imageSignature=FrameSignature(windowWidth,windowHeight);
                bool known=!String.IsNullOrEmpty(snapshot.stationId) || snapshot.status=="no-signal";
                needImage=imageSignature!=rejectedLayoutSignature && known && (!displayExpired && visibility.Allowed(options,true) || snapshot.status=="hidden" && options.Mode!="off") &&
                    (preparedPng==null || preparedSignature!=imageSignature);
                if(needImage && layoutOptions.Shows(OverlayInformation.Logo) && !String.IsNullOrEmpty(snapshot.logo))
                {
                    Bitmap cached;
                    if(!Logos.TryGetValue(snapshot.logo,out cached))QueueLogo(snapshot.logo,true);
                    else {logoCopy=(Bitmap)cached.Clone();Used[snapshot.logo]=++useClock;}
                }
            }
            if(needImage)
            {
                try
                {
                    if(snapshot.status=="hidden")snapshot.status="playing";
                    byte[] png;int height,width;
                    bool flip=Settings.VR;
                    SongTitleLayer title;
                    using(var bitmap=RenderForSurface(snapshot,logoCopy,windowWidth,windowHeight,dpi,layoutOptions,true,flip,previousSongTitle,out title))
                    using(var stream=new MemoryStream())
                    {
                        height=bitmap.Height;width=bitmap.Width;
                        if(flip)bitmap.RotateFlip(RotateFlipType.RotateNoneFlipY);
                        bitmap.Save(stream,ImageFormat.Png);png=stream.ToArray();
                    }
                    string key;
                    using(var sha=System.Security.Cryptography.SHA256.Create())key=BitConverter.ToString(sha.ComputeHash(png)).Replace("-","");
                    // Legacy hooks reposition only the first image when reusing a frame. A title frame
                    // therefore gets a new identity on placement changes so both images move together.
                    if(title!=null)key+="|"+title.FrameKey+"|"+layoutOptions.Key+"|"+windowWidth+"x"+windowHeight+"|"+dpi.ToString("R",CultureInfo.InvariantCulture);
                    lock(Gate)
                    {
                        if(imageSignature==FrameSignature(LayoutWindowWidth(),LayoutWindowHeight()))
                        {
                            preparedPng=png;preparedSongTitle=title;preparedKey=key;preparedHeight=height;preparedWidth=width;preparedWindowWidth=windowWidth;preparedWindowHeight=windowHeight;preparedSignature=imageSignature;
                            NewCommand();
                        }
                    }
                }
                catch(TitleLayoutException ex)
                {
                    lock(Gate){rejectedLayoutSignature=imageSignature;}
                    Log.Error(LogEvent.OverlayRenderError, ex);
                }
                finally {if(logoCopy!=null)logoCopy.Dispose();}
            }
            Capture.Interface.CaptureInterface target;
            Overlay packet;
            string keyToSend;
            long serial; int packetWidth,packetHeight;OverlayOptions packetOptions;float packetDpi;
            lock(Gate)
            {
                if(current==null || boundInterface==null || boundGame!=current.game || commandAcknowledged || DateTime.UtcNow<nextPaintAttempt)return;
                if((Main.currentGame=="ats" || Main.currentGame=="ets2") && Main.currentGame!=current.game)return;
                keyToSend=CurrentFrameKey();
                // Keep the current card visible until its replacement frame is ready.
                if(visibleWanted && presentedVisible && keyToSend.Length==0)return;
                bool visible=visibleWanted && keyToSend.Length>0;
                // Never send a frame belonging to an earlier station or layout.
                if(!visible)keyToSend="";
                packet=new Overlay {Hidden=!visible,RequestId=commandId,CommandSequence=commandSequence,FrameKey=keyToSend,
                    SongTitleScrollPixelsPerSecond=options.SongTitleScrollPixelsPerSecond,
                    SongTitleScrollSpeedPercent=(int)Math.Round(options.SongTitleScrollPixelsPerSecond*100/Overlay.LegacySongTitlePixelsPerSecond),
                    Elements=new List<IOverlayElement>()};
                if(visible)
                {
                    packet.Elements.Add(new ImageElement {Image=preparedPng,Scale=1.0f});
                    if(preparedSongTitle!=null)packet.Elements.Add(preparedSongTitle.ToElement());
                }
                if(visibility.Timed(options))
                {
                    packet.SongTitleDurationMilliseconds=options.DurationSeconds*1000;
                    if(displayStarted)packet.SongTitleDeadlineUtcTicks=showUntil.Ticks;
                }
                target=boundInterface;serial=commandSequence;packetWidth=preparedWidth;packetHeight=preparedHeight;packetOptions=options.Copy();packetDpi=surfaceDpi;
                nextPaintAttempt=DateTime.UtcNow.AddMilliseconds(750);
            }
            var process=Station.CaptureProcess;
            if(process==null || process.Process.HasExited || process.CaptureInterface!=target)return;
            int surfaceSizeW=LayoutWindowWidth(),surfaceSizeH=LayoutWindowHeight();
            var position=PlacementForImage(packetOptions,surfaceSizeW,surfaceSizeH,packetDpi,packetWidth,packetHeight);
            foreach(var image in packet.Elements.OfType<ImageElement>())
                image.Location=new Point(position.X+image.Location.X,position.Y+image.Location.Y);
            // A hide command has no image and must also work after a resize or before any card was rendered.
            lock(Gate){if(serial!=commandSequence || !packet.Hidden &&
                (surfaceSizeW!=preparedWindowWidth || surfaceSizeH!=preparedWindowHeight))return;}
            // IPC success is deliberately not a display acknowledgement. The renderer confirms later.
            target.TryDrawOverlayInGame(packet);
        }


        // Gate protects the queue, decoded cache, and drawing. Two background workers
        // leave a third slot available for the selected station. No task per catalogue entry.
        private static void QueueLogo(string value, bool urgent)
        {
            if(String.IsNullOrEmpty(value))return;
            if(Logos.ContainsKey(value)){Used[value]=++useClock;return;}
            if(Loading.Contains(value))return;
            DateTime retry;
            if(Failures.TryGetValue(value,out retry) && DateTime.UtcNow<retry)return;
            var node=Waiting.Find(value);
            if(node!=null) {if(!urgent)return;Waiting.Remove(node);}
            if(urgent)Waiting.AddFirst(value);else if(Waiting.Count<256)Waiting.AddLast(value);
            PumpLogos();
        }

        private static void PumpLogos()
        {
            while(Waiting.Count>0 && Loading.Count<3)
            {
                string value=Waiting.First.Value;
                bool urgent=current!=null && current.logo==value;
                if(!urgent && Loading.Count>=2)return;
                Waiting.RemoveFirst();
                if(Logos.ContainsKey(value) || Loading.Contains(value))continue;
                Loading.Add(value);
                Task.Run(() => {
                    Bitmap bmp=null;
                    try {bmp=LoadLogo(value);} catch(Exception ex){Log.Error(LogEvent.OverlayLogoError, ex);}
                    lock(Gate)
                    {
                        Loading.Remove(value);
                        if(bmp!=null)
                        {
                            while(Logos.Count>=MaxMemoryLogos)
                            {
                                string victim=Used.Where(p=>current==null || p.Key!=current.logo).OrderBy(p=>p.Value).Select(p=>p.Key).FirstOrDefault();
                                if(victim==null)break;
                                Logos[victim].Dispose();Logos.Remove(victim);Used.Remove(victim);
                            }
                            Logos[value]=bmp;Used[value]=++useClock;Failures.Remove(value);
                        }
                        else {
                            Failures[value]=DateTime.UtcNow.AddSeconds(5);
                            Log.Record(LogEvent.OverlayLogoPending, LogLevel.Warning);
                            if(Failures.Count>512)foreach(var key in Failures.Where(p=>p.Value<DateTime.UtcNow).Select(p=>p.Key).ToArray())Failures.Remove(key);
                        }
                        // Cached logo completion only schedules preparation, never draws synchronously.
                        ScheduleWork();
                        PumpLogos();
                    }
                });
            }
        }

        // Always sample the entire original pixel rectangle. Mirrored edge sampling
        // avoids blending with implicit transparent pixels beyond the image border.
        private static void DrawWholeLogo(Graphics g,Image source,RectangleF destination)
        {
            var saved=g.Save();
            try
            {
                g.PageUnit=GraphicsUnit.Pixel;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                using(var attributes=new ImageAttributes())
                {
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    var points=new[]{new PointF(destination.Left,destination.Top),
                        new PointF(destination.Right,destination.Top),new PointF(destination.Left,destination.Bottom)};
                    // Explicit device-pixel vertices avoid platform-dependent handling
                    // of the parallelogram DrawImage overload under a world transform.
                    using(var transform=g.Transform)transform.TransformPoints(points);
                    g.ResetTransform();
                    g.DrawImage(source,points,new RectangleF(0,0,source.Width,source.Height),GraphicsUnit.Pixel,attributes);
                }
            }
            finally {g.Restore(saved);}
        }

        private static Bitmap FitLogo(Image source)
        {
            // Preserve transparency and aspect ratio; original assets are never modified.
            float ratio=Math.Min(1f,400f/Math.Max(source.Width,source.Height));
            var result=new Bitmap(Math.Max(1,(int)Math.Round(source.Width*ratio)),Math.Max(1,(int)Math.Round(source.Height*ratio)),PixelFormat.Format32bppArgb);
            using(var graphics=Graphics.FromImage(result)) {
                graphics.CompositingMode=CompositingMode.SourceCopy;
                graphics.Clear(Color.Transparent);
                DrawWholeLogo(graphics,source,new RectangleF(0,0,result.Width,result.Height));
            }
            return result;
        }

        private static Bitmap Decode(byte[] bytes, string extension)
        {
            string head=Encoding.UTF8.GetString(bytes,0,Math.Min(bytes.Length,1024)).TrimStart('\uFEFF',' ','\r','\n','\t');
            if(head.IndexOf("<svg",StringComparison.OrdinalIgnoreCase)>=0)extension=".svg";
            using (var stream=new MemoryStream(bytes))
            {
                if (extension==".svg")
                {
                    using (var reader=new StreamReader(stream))
                    {
                        string xml=reader.ReadToEnd();
                        // Only self-contained SVGs; no file/network entity or image references.
                        if (xml.IndexOf("<!",StringComparison.Ordinal)>=0 || xml.IndexOf("href",StringComparison.OrdinalIgnoreCase)>=0 ||
                            xml.IndexOf("url(",StringComparison.OrdinalIgnoreCase)>=0) return null;
                        var svg=Svg.SvgDocument.FromSvg<Svg.SvgDocument>(xml);
                        using (var drawn=svg.Draw()) return FitLogo(drawn);
                    }
                }
                using (var img=Image.FromStream(stream))
                {
                    if (img.Width>8192 || img.Height>8192 || (long)img.Width*img.Height>24000000) return null;
                    return FitLogo(img);
                }
            }
        }

        private static Bitmap LoadLogo(string value)
        {
            Uri uri;
            if(Uri.TryCreate(value,UriKind.Absolute,out uri))
            {
                if(uri.Scheme!="https" && uri.Scheme!="http")return null;
                if(uri.IsLoopback && uri.Port==Settings.Port)
                    return LoadLocal(WebRoot,uri.AbsolutePath.TrimStart('/'));
                return LoadRemoteLogo(uri);
            }
            return LoadLocal(WebRoot,value.TrimStart('/'));
        }

        private static string DiskLogoPath(Uri uri)
        {
            using(var hash=System.Security.Cryptography.SHA256.Create())
            {
                string key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes("logo-fit-v3|"+uri.AbsoluteUri))).Replace("-","").ToLowerInvariant();
                return Path.Combine(DiskLogoDirectory(),key+".png");
            }
        }
        private const int MaxMemoryLogos=128, MaxDiskLogos=256;
        private const long MaxDiskLogoBytes=64L*1024*1024;
        private static readonly TimeSpan DiskLogoIdleAge=TimeSpan.FromDays(7);
        private static DateTime nextDiskMaintenance=DateTime.MinValue;
        private static bool diskMaintenanceBusy;

        private static string DiskLogoDirectory()
        {
            return Path.Combine(NgData.WebDirectory,"lib","cache");
        }

        private static bool IsLinkedDirectory(string path)
        {
            return Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;
        }

        private static bool SafeDiskCache()
        {
            return !IsLinkedDirectory(NgData.WebDirectory) && !IsLinkedDirectory(Path.Combine(NgData.WebDirectory,"lib")) &&
                !IsLinkedDirectory(DiskLogoDirectory());
        }

        internal static void MigrateDiskLogoCache()
        {
            string old=NgData.ProgramFilePath("OverlayLogoCache-v2");
            lock(DiskGate)
            {
                try
                {
                    if(!Directory.Exists(old) || IsLinkedDirectory(old) || !SafeDiskCache())return;
                    string destination=Directory.CreateDirectory(DiskLogoDirectory()).FullName;
                    foreach(var file in new DirectoryInfo(old).GetFiles())
                    {
                        if((file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                        if(IsOwnedDiskLogo(file.Name))
                        {
                            string target=Path.Combine(destination,file.Name);
                            if(File.Exists(target))file.Delete();else file.MoveTo(target);
                        }
                        else if(IsOwnedDiskTemp(file.Name) && DateTime.UtcNow-file.LastWriteTimeUtc>TimeSpan.FromHours(1))file.Delete();
                    }
                    if(!Directory.EnumerateFileSystemEntries(old).Any())Directory.Delete(old);
                    PruneDiskLogos(destination,DateTime.UtcNow);
                }
                catch(Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { Log.Error(LogEvent.OverlayCacheError,ex); }
            }
        }

        private static bool IsOwnedDiskLogo(string name)
        {
            if(name.Length!=68 || !name.EndsWith(".png",StringComparison.OrdinalIgnoreCase))return false;
            for(int i=0;i<64;i++)if(!Uri.IsHexDigit(name[i]))return false;
            return true;
        }

        private static bool IsOwnedDiskTemp(string name)
        {
            if(name.Length!=105 || !name.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase) || name[68]!='.')return false;
            if(!IsOwnedDiskLogo(name.Substring(0,68)))return false;
            for(int i=69;i<101;i++)if(!Uri.IsHexDigit(name[i]))return false;
            return true;
        }

        private static void ScheduleDiskCacheMaintenance()
        {
            lock(DiskGate)
            {
                if(diskMaintenanceBusy || DateTime.UtcNow<nextDiskMaintenance)return;
                diskMaintenanceBusy=true;nextDiskMaintenance=DateTime.UtcNow.AddMinutes(10);
            }
            // Disk scans never run on the HTTP, UI, or capture drawing thread.
            Task.Run(()=> {
                try
                {
                    string[] resident;
                    lock(Gate)resident=Logos.Keys.ToArray();
                    lock(DiskGate)
                    {
                        if(!SafeDiskCache())return;
                        // Keep logos currently served from decoded memory marked as in use.
                        foreach(string value in resident)
                        {
                            Uri uri;
                            if(Uri.TryCreate(value,UriKind.Absolute,out uri) && (uri.Scheme=="http" || uri.Scheme=="https"))
                                TouchDiskLogo(DiskLogoPath(uri));
                        }
                        PruneDiskLogos(DiskLogoDirectory(),DateTime.UtcNow);
                    }
                }
                catch(Exception ex){Log.Error(LogEvent.OverlayCacheError, ex);}
                finally {lock(DiskGate)diskMaintenanceBusy=false;}
            });
        }

        private static void TouchDiskLogo(string path)
        {
            try {if(File.Exists(path))File.SetLastAccessTimeUtc(path,DateTime.UtcNow);}
            catch(Exception ex){Log.Error(LogEvent.OverlayCacheError, ex);}
        }

        // Caller owns DiskGate. Only hashed cache files are eligible for deletion.
        private static void PruneDiskLogos(string directory,DateTime now)
        {
            if(!Directory.Exists(directory))return;
            var retained=new List<FileInfo>();
            foreach(var file in new DirectoryInfo(directory).GetFiles())
            {
                try
                {
                    // Do not follow or delete links, unrelated user files or subdirectories.
                    if((file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                    if(IsOwnedDiskTemp(file.Name))
                    {
                        if(now-file.LastWriteTimeUtc>TimeSpan.FromHours(1))file.Delete();
                        continue;
                    }
                    if(!IsOwnedDiskLogo(file.Name))continue;
                    DateTime used=file.LastAccessTimeUtc>file.LastWriteTimeUtc?file.LastAccessTimeUtc:file.LastWriteTimeUtc;
                    if(file.Length==0 || now-used>DiskLogoIdleAge){file.Delete();continue;}
                    retained.Add(file);
                }
                catch(Exception ex){Log.Error(LogEvent.OverlayCacheError, ex);}
            }
            long size=0;int count=0;
            foreach(var file in retained.OrderByDescending(f=>f.LastAccessTimeUtc>f.LastWriteTimeUtc?f.LastAccessTimeUtc:f.LastWriteTimeUtc))
            {
                try
                {
                    long length=file.Length;
                    if(count>=MaxDiskLogos || length>MaxDiskLogoBytes-size){file.Delete();continue;}
                    size+=length;count++;
                }
                catch(Exception ex){Log.Error(LogEvent.OverlayCacheError, ex);}
            }
        }

        private static readonly object DiskGate=new object();
        private static bool refreshing;
        private static Bitmap LoadRemoteLogo(Uri uri)
        {
            string path=DiskLogoPath(uri);
            Bitmap cached=null;
            lock(DiskGate)
            {
                try
                {
                    if(SafeDiskCache() && File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)
                    {
                        if(new FileInfo(path).Length<=6000000)cached=Decode(File.ReadAllBytes(path),".png");
                        if(cached!=null)TouchDiskLogo(path);else File.Delete(path);
                    }
                }
                catch(Exception ex){Log.Error(LogEvent.OverlayCacheError, ex);}
            }
            if(cached!=null)
            {
                // Stale-while-revalidate: an existing decoded image never waits for HTTP.
                lock(DiskGate)if(!refreshing && DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromDays(7))
                {
                    refreshing=true;
                    Task.Run(()=> {
                        try {using(var updated=FetchRemoteLogo(uri))if(updated!=null)SaveDiskLogo(path,updated);}
                        catch(Exception ex){Log.Error(LogEvent.OverlayCacheError, ex);}
                        finally {lock(DiskGate)refreshing=false;}
                    });
                }
                return cached;
            }
            Bitmap loaded=null;
            try {loaded=FetchRemoteLogo(uri);}
            catch(Exception ex){Log.Error(LogEvent.OverlayLogoError, ex);}
            if(loaded==null && uri.AbsolutePath.TrimStart('/').StartsWith("stations/images-",StringComparison.OrdinalIgnoreCase))
                loaded=LoadLocal(WebRoot,uri.AbsolutePath.TrimStart('/'));
            if(loaded!=null)SaveDiskLogo(path,loaded);
            return loaded;
        }

        private static void SaveDiskLogo(string path,Bitmap bitmap)
        {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            lock(DiskGate)
            {
                try
                {
                    if(!SafeDiskCache() || File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    bitmap.Save(temp,ImageFormat.Png);
                    if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
                    TouchDiskLogo(path);
                    PruneDiskLogos(Path.GetDirectoryName(path),DateTime.UtcNow);
                }
                catch(Exception ex){Log.Error(LogEvent.OverlayCacheError, ex);}
                finally {try{if(File.Exists(temp))File.Delete(temp);}catch{}}
            }
        }

        // Follow only a few public image redirects. Every hop is checked independently
        // so redirects cannot reach localhost, private networks, or downgrade HTTPS.
        private static Bitmap FetchRemoteLogo(Uri uri)
        {
            // Logo loading must not change process-wide TLS policy for other services.
            bool requireHttps=uri.Scheme.Equals("https",StringComparison.OrdinalIgnoreCase);
            var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for(int hop=0;hop<4;hop++)
            {
                if((uri.Scheme!="https" && uri.Scheme!="http") || uri.UserInfo.Length>0 ||
                    (requireHttps && uri.Scheme!="https") || !visited.Add(uri.AbsoluteUri)) return null;
                IPAddress[] addresses=Dns.GetHostAddresses(uri.DnsSafeHost);
                if(addresses.Length==0 || addresses.Any(IsPrivate)) return null;
                var request=(HttpWebRequest)WebRequest.Create(uri);
                request.AllowAutoRedirect=false; request.Timeout=8000; request.ReadWriteTimeout=8000;
                request.ServicePoint.ConnectionLimit=Math.Max(4,request.ServicePoint.ConnectionLimit);
                request.AutomaticDecompression=DecompressionMethods.GZip | DecompressionMethods.Deflate;
                request.UserAgent="LocalRadioOverlay/1.0";
                using(var response=(HttpWebResponse)request.GetResponse())
                {
                    int status=(int)response.StatusCode;
                    if(status>=300 && status<400)
                    {
                        if(hop==3)return null;
                        string location=response.Headers[HttpResponseHeader.Location];
                        Uri next;
                        if(String.IsNullOrWhiteSpace(location) || !Uri.TryCreate(uri,location,out next) ||
                            next.UserInfo.Length>0 || (next.Scheme!="https" && next.Scheme!="http") ||
                            (requireHttps && next.Scheme!="https")) return null;
                        uri=next;
                        continue;
                    }
                    if(status!=200 || response.ContentLength>6000000)return null;
                    using(Stream input=response.GetResponseStream())
                    using(var output=new MemoryStream())
                    {
                        byte[] buffer=new byte[8192]; int n;
                        while((n=input.Read(buffer,0,buffer.Length))>0)
                        {
                            if(output.Length+n>6000000)return null;
                            output.Write(buffer,0,n);
                        }
                        return Decode(output.ToArray(),response.ContentType!=null && response.ContentType.IndexOf("svg",StringComparison.OrdinalIgnoreCase)>=0 ? ".svg" : Path.GetExtension(uri.AbsolutePath).ToLowerInvariant());
                    }
                }
            }
            return null;
        }

        private static bool IsPrivate(IPAddress address)
        {
            if (IPAddress.IsLoopback(address)) return true;
            if (address.IsIPv4MappedToIPv6) address=address.MapToIPv4();
            if (address.AddressFamily==AddressFamily.InterNetworkV6) { byte[] v=address.GetAddressBytes();return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || v[0]==0xfc || v[0]==0xfd || v.All(b=>b==0); }
            byte[] a=address.GetAddressBytes();
            return a[0]==0 || a[0]==10 || a[0]==127 || a[0]>=224 || (a[0]==169 && a[1]==254) ||
                (a[0]==172 && a[1]>=16 && a[1]<=31) || (a[0]==192 && a[1]==168) || (a[0]==100 && a[1]>=64 && a[1]<=127);
        }

        internal static Bitmap LoadPreviewLogo()
        {
            return LoadLocal(WebRoot, "lib/img/icon.png");
        }

        private static Bitmap LoadLocal(string root,string path)
        {
            string full=Path.GetFullPath(Path.Combine(root,Uri.UnescapeDataString(path).Replace('/',Path.DirectorySeparatorChar)));
            if (!full.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) return null;
            FileInfo f=new FileInfo(full);
            if(f.Length>6000000 || (f.Attributes&FileAttributes.ReparsePoint)!=0) return null;
            for(var d=f.Directory;d!=null && d.FullName.Length>=root.Length;d=d.Parent) if((d.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            return Decode(File.ReadAllBytes(full),f.Extension.ToLowerInvariant());
        }

        private static readonly Color Orange=Color.FromArgb(255,174,54), InformationInk=Color.FromArgb(219,228,240);
        private static readonly object FontGate=new object();
        private static readonly List<PrivateFontCollection> FontCollections=new List<PrivateFontCollection>();
        private static readonly List<IntPtr> FontBuffers=new List<IntPtr>();
        private static readonly Dictionary<string,FontFamily> FontFamilies=new Dictionary<string,FontFamily>();
        private static string FontScript(string text)
        {
            string script="";
            foreach(char c in text ?? "")
            {
                if((c>=0x2e80 && c<=0x9fff)||(c>=0xac00 && c<=0xd7af)||(c>=0xf900 && c<=0xfaff)){script="CJK";break;}
                if(c>=0x0e00 && c<=0x0e7f)script="Thai";
                else if(c>=0x0530 && c<=0x058f)script="Armenian";
                else if(c>=0x10a0 && c<=0x10ff)script="Georgian";
                else if(c>=0x0590 && c<=0x05ff)script="Hebrew";
                else if(c>=0x0600 && c<=0x08ff)script="Arabic";
                else if(c>=0x0900 && c<=0x097f)script="Devanagari";
                else if(c>=0x0980 && c<=0x09ff)script="Bengali";
                else if(c>=0x0d80 && c<=0x0dff)script="Sinhala";
                else if(c>=0x1780 && c<=0x17ff)script="Khmer";
                else if(c>=0x1000 && c<=0x109f)script="Myanmar";
            }
            return script;
        }
        private static FontFamily InformationFamily;
        private static FontStyle InformationStyle;
        private static bool InformationFontReady;
        private static Font InformationFont(string text,float size)
        {
            // Keep existing script-specific glyph coverage. Use a real bold face
            // where that family provides one; never draw duplicate offset text.
            if(FontScript(text)!="")return FontFor(text,size,true);
            lock(FontGate)
            {
                if(!InformationFontReady)
                {
                    InformationFontReady=true;
                    try
                    {
                        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),"seguisb.ttf");
                        if(File.Exists(path))
                        {
                            byte[] bytes=File.ReadAllBytes(path);
                            var collection=new PrivateFontCollection();
                            IntPtr memory=Marshal.AllocCoTaskMem(bytes.Length);
                            try
                            {
                                Marshal.Copy(bytes,0,memory,bytes.Length);collection.AddMemoryFont(memory,bytes.Length);
                                var family=collection.Families[0];
                                FontStyle style=family.IsStyleAvailable(FontStyle.Regular)?FontStyle.Regular:FontStyle.Bold;
                                if(!family.IsStyleAvailable(style))throw new InvalidOperationException("No usable semibold face");
                                using(var probeFont=new Font(family,22,style,GraphicsUnit.Pixel))
                                    if(probeFont.GetHeight()<=0)throw new InvalidOperationException("Unusable semibold font metrics");
                                InformationFamily=family;InformationStyle=style;
                                FontCollections.Add(collection);FontBuffers.Add(memory);
                                Log.Record(LogEvent.OverlayFontReady);
                            }
                            catch {collection.Dispose();Marshal.FreeCoTaskMem(memory);throw;}
                        }
                    }
                    catch(Exception ex){Log.Error(LogEvent.OverlayFontError, ex);}
                    if(InformationFamily==null)
                    {
                        foreach(string name in new[]{"Segoe UI Semibold","Segoe UI","Arial","DejaVu Sans"})
                        {
                            FontFamily family=null;
                            try
                            {
                                family=new FontFamily(name);
                                if(name=="Segoe UI Semibold" && !String.Equals(family.Name,name,StringComparison.OrdinalIgnoreCase)){family.Dispose();continue;}
                                FontStyle style=name=="Segoe UI Semibold"?FontStyle.Regular:FontStyle.Bold;
                                if(!family.IsStyleAvailable(style)){family.Dispose();continue;}
                                InformationFamily=family;InformationStyle=style;
                                Log.Record(LogEvent.OverlayFontReady);break;
                            }
                            catch {if(family!=null)family.Dispose();}
                        }
                    }
                    if(InformationFamily==null)
                    {
                        InformationFamily=FontFamily.GenericSansSerif;
                        InformationStyle=InformationFamily.IsStyleAvailable(FontStyle.Bold)?FontStyle.Bold:FontStyle.Regular;
                    }
                }
                return new Font(InformationFamily,size,InformationStyle,GraphicsUnit.Pixel);
            }
        }

        private static Font FontFor(string text,float size,bool bold)
        {
            string script=FontScript(text);
            if(script!="")
            {
                // libgdiplus resolves private fonts through Fontconfig; Windows uses the embedded memory fonts below.
                if(Environment.OSVersion.Platform!=PlatformID.Win32NT)
                    return new Font(script=="CJK"?"WenQuanYi Micro Hei":"Noto Sans "+script,size,FontStyle.Regular,GraphicsUnit.Pixel);
                lock(FontGate)
                {
                    FontFamily family;
                    if(!FontFamilies.TryGetValue(script,out family))
                    {
                        try
                        {
                            var rm=new ResourceManager("ETS2_Local_Radio_server.OverlayFonts",typeof(OverlayDesign).Assembly);
                            byte[] compressed=(byte[])rm.GetObject(script);
                            using(var input=new MemoryStream(compressed))using(var zip=new GZipStream(input,CompressionMode.Decompress))using(var output=new MemoryStream())
                            {
                                zip.CopyTo(output);byte[] bytes=output.ToArray();
                                IntPtr memory=Marshal.AllocCoTaskMem(bytes.Length);Marshal.Copy(bytes,0,memory,bytes.Length);
                                var collection=new PrivateFontCollection();collection.AddMemoryFont(memory,bytes.Length);
                                family=collection.Families[0];FontCollections.Add(collection);FontBuffers.Add(memory);FontFamilies[script]=family;
                            }
                        }
                        catch(Exception ex){Log.Error(LogEvent.OverlayFontError, ex);}
                    }
                    if(family!=null)return new Font(family,size,bold && family.IsStyleAvailable(FontStyle.Bold)?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
                }
            }
            return new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        }
        private static Bitmap hd;
        private static MemoryStream hdAssetStream;
        private const string HdAssetBase64 = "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";
        private static Bitmap HdSymbol()
        {
            if(hd!=null)return hd;
            string path=Path.Combine(WebRoot,"lib","img","hd-radio-logo-hd-only.png");
            if(File.Exists(path))
            {
                try { hd=new Bitmap(path); return hd; }
                catch(Exception ex) { Log.Error(LogEvent.OverlayHdIconError, ex); }
            }
            try
            {
                hdAssetStream=new MemoryStream(Convert.FromBase64String(HdAssetBase64));
                hd=new Bitmap(hdAssetStream);
                return hd;
            }
            catch(Exception ex) { Log.Error(LogEvent.OverlayHdIconError, ex); return null; }
        }

        private const int CardWidth=860;
        private const int BlockMinimumWidth=600,BlockMaximumWidth=1500;
        private const float TitleSize=28f, LogoBoxWidth=260f, LogoBoxHeight=116f;
        // Prefer the active render surface. Before the first frame, use the simulator client size.
        private static int LayoutWindowWidth()
        {
            lock(Gate)if(surfaceWidth>0 && DateTime.UtcNow-surfaceReceived<TimeSpan.FromSeconds(3))return surfaceWidth;
            var p=Station.CaptureProcess;ClientRectangle rect=new ClientRectangle();
            return p!=null && !p.Process.HasExited && GetClientRect(p.Process.MainWindowHandle,ref rect) && rect.Right>0?rect.Right:1920;
        }
        private static int LayoutWindowHeight()
        {
            var p=Station.CaptureProcess;ClientRectangle rect=new ClientRectangle();
            lock(Gate)if(surfaceHeight>0 && DateTime.UtcNow-surfaceReceived<TimeSpan.FromSeconds(3))return surfaceHeight;
            return p!=null && !p.Process.HasExited && GetClientRect(p.Process.MainWindowHandle,ref rect) && rect.Bottom>0?rect.Bottom:1080;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct ClientRectangle { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr window,ref ClientRectangle rect);
        private sealed class TitleLayoutException:Exception { internal TitleLayoutException(string text):base(text){} }
        internal sealed class TextPlan
        {
            internal readonly List<string> Lines=new List<string>();
            internal float Size,Height,Advance,TopPadding,RowHeight;
            internal bool Information;
        }
        private static StringFormat PlanFormat(string value)
        {
            var sf=(StringFormat)StringFormat.GenericTypographic.Clone();
            sf.Trimming=StringTrimming.None;
            sf.FormatFlags|=StringFormatFlags.NoWrap|StringFormatFlags.MeasureTrailingSpaces;
            sf.FormatFlags&=~StringFormatFlags.NoClip;
            if(IsRtl(value)){sf.FormatFlags|=StringFormatFlags.DirectionRightToLeft;sf.Alignment=StringAlignment.Far;}
            return sf;
        }
        // Tokens are never split. The same complete-value font and format measure and paint every row.
        private static TextPlan PlanText(Graphics g,string value,float width,float size,float minimum,bool bold,float slot,bool information=false)
        {
            value=value??"";
            while(size>minimum && MeasureText(g,value,size,bold,information)>width)size-=.5f;
            var plan=new TextPlan {Size=size,Information=information};
            using(var font=information?InformationFont(value,size):FontFor(value,size,bold))using(var sf=PlanFormat(value))
            {
                plan.Advance=(float)Math.Ceiling(font.GetHeight(g));
                float availableWidth=information?width-3f:width;
                Func<string,float> measure=t=>g.MeasureString(t,font,Int32.MaxValue,sf).Width;
                foreach(string paragraph in value.Replace("\r\n","\n").Replace('\r','\n').Split('\n'))
                {
                    var rows=new List<List<string>>();var row=new List<string>();
                    foreach(System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(paragraph,@"\S+\s*|\s+"))
                    {
                        string token=match.Value;
                        if(measure(token.TrimEnd())>availableWidth)
                            throw new TitleLayoutException("Overlay layout conflict: an indivisible token exceeds "+width+" px at "+size+" px: "+token.TrimEnd());
                        string candidate=String.Concat(row.ToArray())+token;
                        if(row.Count>0 && measure(candidate.TrimEnd())>availableWidth){rows.Add(row);row=new List<string>();}
                        row.Add(token);
                    }
                    rows.Add(row);
                    // Avoid a solitary last token when moving a complete preceding word still fits.
                    if(rows.Count>1)
                    {
                        var last=rows[rows.Count-1];var previous=rows[rows.Count-2];
                        if(last.Count==1 && previous.Count>1)
                        {
                            string moved=previous[previous.Count-1];
                            if(measure((moved+String.Concat(last.ToArray())).TrimEnd())<=availableWidth)
                            {previous.RemoveAt(previous.Count-1);last.Insert(0,moved);}
                        }
                    }
                    foreach(var words in rows)plan.Lines.Add(String.Concat(words.ToArray()));
                }
                // A single title retains its original slot; every extra row adds its actual font line height.
                plan.Height=(bold && size==TitleSize?Math.Max(slot,plan.Advance+2):slot)+(plan.Lines.Count-1)*plan.Advance;
                plan.RowHeight=plan.Advance+2;
                if(information)
                {
                    // DrawString uses this exact face, format and pixel size too.
                    float em=font.FontFamily.GetEmHeight(font.Style);
                    float cells=font.Size*(font.FontFamily.GetCellAscent(font.Style)+font.FontFamily.GetCellDescent(font.Style))/em;
                    float measured=g.MeasureString("Agjpqy ÄÖÜ éèñ",font,Int32.MaxValue,sf).Height;
                    float inkBottom=0,inkTop=0;
                    foreach(string line in plan.Lines)
                    {
                        measured=Math.Max(measured,g.MeasureString(line,font,Int32.MaxValue,sf).Height);
                        if(String.IsNullOrEmpty(line))continue;
                        using(var glyphs=new GraphicsPath())
                        {
                            glyphs.AddString(line,font.FontFamily,(int)font.Style,font.Size,PointF.Empty,sf);
                            var bounds=glyphs.GetBounds();inkTop=Math.Min(inkTop,bounds.Top);inkBottom=Math.Max(inkBottom,bounds.Bottom);
                        }
                    }
                    plan.TopPadding=(float)Math.Ceiling(2f-inkTop);
                    plan.RowHeight=(float)Math.Ceiling(Math.Max(Math.Max(cells,measured),Math.Max(font.GetHeight(g),inkBottom)));
                    plan.Advance=Math.Max(plan.Advance,plan.RowHeight);
                    plan.Height=Math.Max(slot,plan.TopPadding+plan.RowHeight+3f+(plan.Lines.Count-1)*plan.Advance);
                }
            }
            return plan;
        }
        private static void PaintPlan(Graphics g,string value,TextPlan p,float x,float y,float width,Color color,bool bold)
        {
            using(var font=p.Information?InformationFont(value??"",p.Size):FontFor(value??"",p.Size,bold))using(var brush=new SolidBrush(color))using(var sf=PlanFormat(value))
            {
                var saved=g.Save();
                try
                {
                    if(p.Information)
                    {
                        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                        sf.FormatFlags|=StringFormatFlags.NoClip;
                        // Allow left glyph overhang; the three-pixel right reserve
                        // was already included during wrapping. Keep x unchanged.
                        g.SetClip(new RectangleF(x-2,y,width+2,p.Height),CombineMode.Intersect);
                    }
                    else g.SetClip(new RectangleF(x,y,width,p.Height),CombineMode.Intersect);
                    for(int i=0;i<p.Lines.Count;i++)
                        g.DrawString(p.Lines[i],font,brush,new RectangleF(x,y+p.TopPadding+i*p.Advance,p.Information?width-3f:width,p.RowHeight+(p.Information?3f:0f)),sf);
                }
                finally {g.Restore(saved);}
            }
        }
        // Preview images and the in-game overlay share this renderer.
        internal static Bitmap Render(OverlayState s,Bitmap logo){return Render(s,logo,CardWidth);}
        internal static Bitmap Render(OverlayState s,Bitmap logo,int windowWidth)
        {return RenderForSurface(s,logo,windowWidth,1080,1,new OverlayOptions());}
        internal static OverlayPlacement PlacementForImage(OverlayOptions value,int width,int height,float dpi,int imageWidth,int imageHeight)
        {
            return OverlayPlacement.FromImage(value,width,height,dpi,imageWidth,imageHeight);
        }
        internal sealed class CardItem
        {
            internal OverlayInformation Field;
            internal string Text;
            internal TextPlan Plan;
            internal float X,Y,Width,Height,Baseline,Size;
        }
        internal sealed class CardLayout
        {
            internal int Width,Height;
            internal float TextX,TextWidth,NoticeY;
            internal bool Slim;
            internal RectangleF LogoBounds;
            internal TextPlan NoticePlan;
            internal readonly List<CardItem> Items=new List<CardItem>();
            internal readonly List<CardItem> Indicators=new List<CardItem>();
            internal CardItem Song;
        }

        internal static CardLayout MeasureCard(Graphics g,OverlayState state,OverlayOptions value,Bitmap logo)
        {
            bool compact=value.Layout=="compact",slim=value.Layout=="slim";
            var card=new CardLayout {Slim=slim,Width=compact?BlockMinimumWidth:slim?600:CardWidth,TextX=slim?20:30};
            float y=slim?10:14,gap=slim?4:6,logoGap=slim?28:42;
            var logoPlacement=value.PlacementFor(OverlayInformation.Logo);
            float scale=logoPlacement.Scale/100f;
            bool side=logoPlacement.Row==0;
            bool showLogo=value.Shows(OverlayInformation.Logo);
            MeasureLogoIndicators(card,state,value);
            float indicatorWidth=card.Indicators.Sum(item=>item.Width)+gap*Math.Max(0,card.Indicators.Count-1);
            float logoWidth=showLogo?(side?Math.Min((compact?BlockMaximumWidth:card.Width)*.35f,(slim?140:compact?130:LogoBoxWidth)*scale):100*scale):0;
            float logoHeight=showLogo?(side?(slim?72:compact?96:LogoBoxHeight)*scale:58*scale):0;
            float groupWidth=indicatorWidth+logoWidth+(indicatorWidth>0 && showLogo?logoGap:0);
            float indicatorHeight=card.Indicators.Select(item=>item.Height).DefaultIfEmpty().Max();
            float groupHeight=Math.Max(logoHeight,indicatorHeight);
            var logoGroup=new CardItem {Field=OverlayInformation.Logo,Width=groupWidth,Height=groupHeight,Baseline=groupHeight};
            var rows=value.Information.Where(item=>item.Row>0 && !OverlayOptions.IsLogoIndicator(item.Field) &&
                (item.Field==OverlayInformation.Logo?groupWidth>0:value.Shows(item.Field))).OrderBy(item=>item.Row).GroupBy(item=>item.Row).ToArray();
            if(compact)
            {
                // Fit each configured row before wrapping. Keep a bound so long names do not dominate the game view.
                float reserved=2*card.TextX+(side && groupWidth>0?groupWidth+gap*2:0);
                float available=BlockMaximumWidth-reserved;
                float required=rows.Select(row=>MeasureBlockRow(g,state,value,row,logoGroup,available,gap)).DefaultIfEmpty(0).Max();
                card.Width=Math.Max(BlockMinimumWidth,Math.Min(BlockMaximumWidth,(int)Math.Ceiling(required+reserved)));
            }
            float end=card.Width-card.TextX;
            if(side && groupWidth>0)
            {
                logoGroup.X=end-groupWidth;
                end=logoGroup.X-gap*2;
            }
            card.TextWidth=end-card.TextX;

            // Rows have a common left margin. Each run contributes shaped text metrics, so mixed sizes
            // share a baseline and long values wrap before touching another run or the logo group.
            foreach(var row in rows)
            {
                var line=new List<CardItem>();
                float x=card.TextX;
                bool sharedRow=row.Skip(1).Any();
                foreach(var field in row)
                {
                    float fieldWidth=CardFieldWidth(field,card.TextWidth,slim,sharedRow);
                    var item=field.Field==OverlayInformation.Logo?logoGroup:MeasureCardItem(g,state,value,field,fieldWidth,slim);
                    if(item==null)continue;
                    // Retain the row's height even when a selected metadata value is empty.
                    if(item.Width==0){item.X=x;line.Add(item);continue;}
                    CardItem previous=line.LastOrDefault(placed=>placed.Width>0);
                    var separator=MeasureCardSeparator(g,previous,item,card.TextWidth);
                    float spacing=CardItemSpacing(previous,separator,gap);
                    if(previous!=null && x+spacing+item.Width>end)
                    {
                        y=PlaceCardLine(card,line,y,side?indicatorHeight:0)+gap;
                        line.Clear();x=card.TextX;spacing=0;separator=null;
                    }
                    if(separator!=null){separator.X=x+gap;line.Add(separator);}
                    item.X=x+spacing;x=item.X+item.Width;
                    line.Add(item);
                }
                if(line.Count>0)y=PlaceCardLine(card,line,y,side?indicatorHeight:0)+gap;
            }
            if(!String.IsNullOrEmpty(state.noticeText))
            {
                card.NoticePlan=PlanText(g,state.noticeText,card.TextWidth,14,12,false,19);
                card.NoticeY=y;y+=card.NoticePlan.Height;
            }
            card.Height=(int)Math.Ceiling(Math.Max(Math.Max(slim?100:compact?124:150,y+(slim?8:12)),side?groupHeight+24:0));
            if(side)logoGroup.Y=(card.Height-groupHeight)/2f;
            // Side indicators share the place-name baseline. A custom logo row keeps its icons attached.
            var detail=side?card.Items.FirstOrDefault(item=>item.Field==OverlayInformation.Location)??
                card.Items.LastOrDefault(item=>item.Field==OverlayInformation.Frequency || item.Field==OverlayInformation.Callsign):null;
            PlaceLogoGroup(card,logoGroup,logo,state.status=="playing" || state.status=="no-signal",logoWidth,logoHeight,gap,logoGap,detail);
            return card;
        }

        private static float MeasureBlockRow(Graphics g,OverlayState state,OverlayOptions value,IEnumerable<OverlayOptions.InfoPlacement> row,
            CardItem logo,float available,float gap)
        {
            CardItem previous=null;
            float width=0;
            bool sharedRow=row.Skip(1).Any();
            foreach(var field in row)
            {
                // A title with its own row uses the final card width. It never sets that width.
                if(field.Field==OverlayInformation.SongTitle && !sharedRow)continue;
                float fieldWidth=CardFieldWidth(field,available,false,sharedRow);
                var item=field.Field==OverlayInformation.Logo?logo:MeasureCardItem(g,state,value,field,fieldWidth,false);
                if(item==null || item.Width==0)continue;
                width+=CardItemSpacing(previous,MeasureCardSeparator(g,previous,item,available),gap)+item.Width;
                previous=item;
            }
            return width;
        }

        private static CardItem MeasureCardSeparator(Graphics g,CardItem previous,CardItem current,float width)
        {
            return previous?.Field!=OverlayInformation.SongTitle && current.Field!=OverlayInformation.SongTitle &&
                !String.IsNullOrEmpty(previous?.Text) && !String.IsNullOrEmpty(current.Text)
                ? MeasureCardText(g,0,"–",Math.Min(previous.Size,current.Size),width) : null;
        }

        private static float CardFieldWidth(OverlayOptions.InfoPlacement field,float available,bool slim,bool sharedRow)
        {
            // Reserve a fixed column when the title shares a row. Its contents scroll inside that column.
            return field.Field==OverlayInformation.SongTitle && sharedRow
                ?Math.Min(available,(slim?180:240)*field.Scale/100f):available;
        }

        private static float CardItemSpacing(CardItem previous,CardItem separator,float gap)
        {return previous==null?0:gap+(separator==null?0:separator.Width+gap);}

        private static void MeasureLogoIndicators(CardLayout card,OverlayState state,OverlayOptions value)
        {
            int height=card.Slim?10:14;
            void Add(OverlayInformation field,int width,int iconHeight)
            {
                if(value.Shows(field))card.Indicators.Add(MeasureCardIcon(field,width,iconHeight,value.PlacementFor(field).Scale/100f));
            }
            // Legacy row assignments are ignored. Visibility and individual scales still apply.
            if(state.isFavourite)Add(OverlayInformation.Favourite,14,12);
            if(state.signalLevel.HasValue)Add(OverlayInformation.Reception,card.Slim?18:23,height);
            if(state.game=="ats" && state.hdNumber>=2 && state.hdNumber<=4)Add(OverlayInformation.Hd,30,Math.Max(14,height));
        }

        private static void PlaceLogoGroup(CardLayout card,CardItem group,Bitmap logo,bool playing,float logoWidth,float logoHeight,float gap,float logoGap,CardItem detail)
        {
            float centerY=group.Y+group.Height/2f;
            float logoLeft=group.X+group.Width-logoWidth;
            if(playing && logo!=null && logoWidth>0)
            {
                float scale=Math.Min(logoWidth/logo.Width,logoHeight/logo.Height);
                float width=logo.Width*scale,height=logo.Height*scale;
                card.LogoBounds=new RectangleF(logoLeft+(logoWidth-width)/2f,centerY-height/2f,width,height);
                logoLeft=card.LogoBounds.Left;
            }
            // Keep the gap measured from the fitted image, including narrow or transparent logos.
            float right=logoLeft-(logoWidth>0?logoGap:0);
            for(int i=card.Indicators.Count-1;i>=0;i--)
            {
                var item=card.Indicators[i];
                item.X=right-item.Width;
                item.Y=detail==null?centerY-item.Height/2f:Math.Max(0,detail.Y+detail.Baseline-item.Baseline);
                right=item.X-gap;
            }
        }

        private static float PlaceCardLine(CardLayout card,List<CardItem> line,float y,float indicatorHeight)
        {
            float baseline=line.Max(item=>item.Baseline),descent=line.Max(item=>item.Height-item.Baseline);
            if(line.Any(item=>item.Field==OverlayInformation.Location))baseline=Math.Max(baseline,indicatorHeight);
            foreach(var item in line)
            {
                item.Y=y+baseline-item.Baseline;
                card.Items.Add(item);
                if(item.Field==OverlayInformation.SongTitle)card.Song=item;
            }
            return y+baseline+descent;
        }

        private static CardItem MeasureCardItem(Graphics g,OverlayState s,OverlayOptions value,OverlayOptions.InfoPlacement item,float width,bool slim)
        {
            float scale=item.Scale/100f;
            string text;
            switch(item.Field)
            {
                case OverlayInformation.Name:
                    return MeasureCardText(g,item.Field,s.status=="playing"?StationDisplayName(s,value):s.statusText,(slim?24:TitleSize)*scale,width);
                case OverlayInformation.Format:
                    return MeasureCardText(g,item.Field,String.IsNullOrEmpty(s.formatPrimary)?s.formatEnglish:s.formatPrimary,(slim?16:22)*scale,width);
                case OverlayInformation.Location:
                    text=s.game=="ets2" && value.LocalizeEts2Locations && !String.IsNullOrEmpty(s.locationLocalized)?s.locationLocalized:s.locationPrimary;
                    break;
                case OverlayInformation.Frequency: text=FrequencyText(s);break;
                case OverlayInformation.Callsign: text=s.callsign;break;
                case OverlayInformation.SongTitle:
                    text=VisibleSongTitle(s,value);
                    float fontSize=(slim?13:17)*scale;
                    // Measure a stable reference font before a station has returned any ICY metadata.
                    using(var font=InformationFont("",fontSize))
                    {
                        float height=(float)Math.Ceiling(Math.Max(font.GetHeight(g)+2,(slim?21:27)*scale));
                        return new CardItem {Field=item.Field,Text=text,Size=fontSize,Width=width,Height=height,
                            Baseline=(height-font.GetHeight(g))/2f+FontAscent(font)};
                    }
                default: return null;
            }
            return MeasureCardText(g,item.Field,text,(slim?13:17)*scale,width);
        }

        private static string StationDisplayName(OverlayState state,OverlayOptions options)
        {return options.LocalizeStationNames && !String.IsNullOrEmpty(state.localizedName)?state.localizedName:state.primaryName;}

        private static CardItem MeasureCardIcon(OverlayInformation field,int width,int height,float scale)
        {return new CardItem {Field=field,Width=width*scale,Height=height*scale,Baseline=height*scale,Size=scale};}

        private static float FontAscent(Font font)
        {return font.Size*font.FontFamily.GetCellAscent(font.Style)/font.FontFamily.GetEmHeight(font.Style);}

        private static CardItem MeasureCardText(Graphics g,OverlayInformation field,string value,float size,float maximumWidth)
        {
            string text=(value??"").Trim();
            bool bold=field==OverlayInformation.Name;
            using(var font=bold?FontFor(text,size,true):InformationFont(text,size))
            using(var format=PlanFormat(text))
            {
                float width=Math.Min(maximumWidth,(float)Math.Ceiling(g.MeasureString(text,font,Int32.MaxValue,format).Width)+4);
                var plan=PlanText(g,text,width,size,size,bold,font.GetHeight(g)+2,!bold);
                return new CardItem {Field=field,Text=text,Size=size,Plan=plan,Width=text.Length==0?0:width,
                    Height=plan.Height,Baseline=plan.TopPadding+FontAscent(font)};
            }
        }

        private static void PaintCardItem(Graphics g,CardItem item,bool separateSongTitle)
        {
            if(item.Field==OverlayInformation.SongTitle)
            {
                if(!separateSongTitle && item.Text.Length>0)PaintSongTitle(g,item.Text,item.Size,new RectangleF(item.X,item.Y,item.Width,item.Height),true);
                return;
            }
            if(item.Plan!=null)
            {
                bool name=item.Field==OverlayInformation.Name;
                if(item.Text.Length>0)PaintPlan(g,item.Text,item.Plan,item.X,item.Y,item.Width,name?Orange:InformationInk,name);
                return;
            }
        }

        private static void PaintLogoIndicator(Graphics g,OverlayState state,CardItem item,bool slim)
        {
            var transform=g.Save();
            try
            {
                int height=slim?10:14;
                float centerY=item.Y+item.Height/2f;
                g.TranslateTransform(item.X,centerY);
                g.ScaleTransform(item.Size,item.Size);
                if(item.Field==OverlayInformation.Reception)Signal(g,state.signalLevel.Value,state.signalKind,height/2,0,height);
                if(item.Field==OverlayInformation.Hd)DrawHdChannel(g,state,0,height/2,height);
                if(item.Field==OverlayInformation.Favourite)DrawFavouriteStar(g,7,0);
            }
            finally {g.Restore(transform);}
        }
        internal static Bitmap RenderForSurface(OverlayState s,Bitmap logo,int windowWidth,int windowHeight,float dpi,OverlayOptions value)
        {
            return RenderForSurface(s,logo,windowWidth,windowHeight,dpi,value,false,false,null,out _);
        }

        internal static Bitmap RenderSongTitlePreview(OverlayState state,Bitmap logo,int width,int height,float dpi,
            OverlayOptions options,out Bitmap strip,out Rectangle viewport)
        {
            strip=null;viewport=Rectangle.Empty;
            var card=RenderForSurface(state,logo,width,height,dpi,options,true,false,null,out var song);
            try
            {
                if(song?.ScrollPng!=null)
                {
                    using(var stream=new MemoryStream(song.ScrollPng))
                    using(var image=Image.FromStream(stream))strip=new Bitmap(image);
                    viewport=song.Bounds;
                }
                return card;
            }
            catch {card.Dispose();throw;}
        }

        private static Bitmap RenderForSurface(OverlayState s,Bitmap logo,int windowWidth,int windowHeight,float dpi,
            OverlayOptions value,bool separateSongTitle,bool flip,SongTitleLayer previousTitle,out SongTitleLayer songTitle)
        {
            CardLayout m;
            using(var probe=new Bitmap(1,1))using(var g=Graphics.FromImage(probe))
            {g.PageUnit=GraphicsUnit.Pixel;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;m=MeasureCard(g,s,value,logo);}
            var placement=OverlayPlacement.Calculate(value,windowWidth,windowHeight,dpi,m.Height,m.Width);
            songTitle=separateSongTitle && m.Song!=null && m.Song.Text.Length>0?PrepareSongTitle(s,m.Song,placement,flip,previousTitle):null;
            var bmp=new Bitmap(placement.Width,placement.Height,PixelFormat.Format32bppArgb);
            using(var g=Graphics.FromImage(bmp))
            {
                g.PageUnit=GraphicsUnit.Pixel;g.ScaleTransform(placement.Scale,placement.Scale);g.SmoothingMode=SmoothingMode.AntiAlias;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                using(var path=new GraphicsPath())using(var brush=new SolidBrush(Color.FromArgb(234,12,14,18)))
                {
                    path.AddArc(0,0,28,28,180,90);path.AddArc(m.Width-28,0,28,28,270,90);
                    path.AddArc(m.Width-28,m.Height-28,28,28,0,90);path.AddArc(0,m.Height-28,28,28,90,90);path.CloseFigure();g.FillPath(brush,path);
                }
                foreach(var item in m.Items)PaintCardItem(g,item,separateSongTitle);
                if(m.NoticePlan!=null)PaintPlan(g,s.noticeText,m.NoticePlan,m.TextX,m.NoticeY,m.TextWidth,InformationInk,false);
                foreach(var indicator in m.Indicators)PaintLogoIndicator(g,s,indicator,m.Slim);
                if(!m.LogoBounds.IsEmpty)DrawWholeLogo(g,logo,m.LogoBounds);
            }
            return bmp;
        }

        private sealed class SongTitleLayer
        {
            internal string Key,ArtKey;
            internal Rectangle Bounds;
            internal byte[] StaticPng,ScrollPng;
            internal int Travel;
            internal string FrameKey {get{return ArtKey+"|"+Bounds.X+"|"+Bounds.Y;}}
            internal ImageElement ToElement()
            {
                return new ImageElement { Image=StaticPng,Location=Bounds.Location,SongTitleKey=Key,
                    SongTitleStripPng=ScrollPng,SongTitleTravel=Travel,
                    SongTitleViewportWidth=Bounds.Width,SongTitleViewportHeight=Bounds.Height };
            }
        }

        private static SongTitleLayer PrepareSongTitle(OverlayState s,CardItem song,OverlayPlacement placement,
            bool flip,SongTitleLayer previousTitle)
        {
            float scale=placement.Scale;
            int x=(int)Math.Ceiling(song.X*scale),y=(int)Math.Ceiling(song.Y*scale);
            int width=Math.Max(1,(int)Math.Floor((song.X+song.Width)*scale)-x);
            int height=Math.Max(1,(int)Math.Ceiling(song.Height*scale));
            float size=song.Size*scale;
            var title=new SongTitleLayer {Key=SongTitleKey(s,song.Text),
                Bounds=new Rectangle(x,flip?placement.Height-y-height:y,width,height)};
            title.ArtKey=title.Key+"|"+width+"|"+height+"|"+size.ToString("R",CultureInfo.InvariantCulture)+"|"+flip;
            // Receiver movement uses GPU texture coordinates. Encode the line only when its text or raster changes.
            if (previousTitle!=null && previousTitle.ArtKey==title.ArtKey)
            {
                title.StaticPng=previousTitle.StaticPng;title.ScrollPng=previousTitle.ScrollPng;title.Travel=previousTitle.Travel;
                return title;
            }
            int textWidth;
            using (var probe=new Bitmap(1,1))
            using (var g=Graphics.FromImage(probe))
            using (var font=InformationFont(song.Text,size))
            using (var format=SongStringFormat(false))
            {
                g.PageUnit=GraphicsUnit.Pixel;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                textWidth=(int)Math.Ceiling(g.MeasureString(song.Text,font,Int32.MaxValue,format).Width);
            }
            title.Travel=Math.Max(0,textWidth-width);
            title.StaticPng=RenderSongPng(song.Text,size,width,height,title.Travel>0,flip);
            if(title.Travel>0)title.ScrollPng=RenderSongPng(song.Text,size,textWidth,height,false,flip);
            return title;
        }

        private static StringFormat SongStringFormat(bool ellipsis)
        {
            return new StringFormat {FormatFlags=StringFormatFlags.NoWrap,
                Trimming=ellipsis?StringTrimming.EllipsisCharacter:StringTrimming.None,
                LineAlignment=StringAlignment.Center};
        }

        private static void PaintSongTitle(Graphics g,string song,float size,RectangleF row,bool ellipsis)
        {
            using(var font=InformationFont(song,size))
            using(var brush=new SolidBrush(InformationInk))
            using(var format=SongStringFormat(ellipsis))
            {
                var previous=g.Save();
                try {g.SetClip(row,CombineMode.Intersect);g.DrawString(song,font,brush,row,format);}
                finally {g.Restore(previous);}
            }
        }

        private static byte[] RenderSongPng(string song,float size,int width,int height,bool ellipsis,bool flip)
        {
            using(var image=new Bitmap(width,height,PixelFormat.Format32bppArgb))
            using(var data=new MemoryStream())
            {
                using(var g=Graphics.FromImage(image))
                {
                    g.PageUnit=GraphicsUnit.Pixel;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    PaintSongTitle(g,song,size,new RectangleF(0,0,width,height),ellipsis);
                }
                if(flip)image.RotateFlip(RotateFlipType.RotateNoneFlipY);
                image.Save(data,ImageFormat.Png);
                return data.ToArray();
            }
        }

        internal static void PreviewSurface(string game,out int width,out int height,out float dpi)
        {
            lock(Gate)
            {
                // Read the existing renderer's surface only. Preview must never
                // attach a hook or alter a game's display/visibility lifecycle.
                bool known=boundGame==game && surfaceWidth>0 && surfaceHeight>0;
                width=known?surfaceWidth:1920;height=known?surfaceHeight:1080;dpi=known?surfaceDpi:1;
            }
        }
        // Read-only UI snapshot. The preview never calls Accept(), schedules a load or changes playback.
        internal static string PreviewSnapshot(string game,string fallbackTitle,string fallbackFormat,string fallbackLocation,
            string fallbackSong,OverlayOptions previewOptions,out OverlayState state,out Bitmap logo)
        {
            lock(Gate)
            {
                bool available=current!=null && current.game==game && !String.IsNullOrWhiteSpace(current.primaryName);
                state=available?JsonConvert.DeserializeObject<OverlayState>(JsonConvert.SerializeObject(current)):
                    new OverlayState {game=game,mode="station",status="playing",primaryName=fallbackTitle,formatPrimary=fallbackFormat,locationPrimary=fallbackLocation,frequency="94.9",callsign="CALL",hdNumber=2,isFavourite=true,signalKind="fm",signalLevel=4};
                if(!available)state.songTitle=fallbackSong;
                if(!available && game=="ets2"){state.frequency="";state.callsign="";state.hdNumber=0;state.signalLevel=null;state.locationPrimary=(fallbackLocation??"").Split(',')[0];}
                state.status="playing";state.noticeId="";state.noticeText="";
                Bitmap cached;logo=available && state.logo!=null && Logos.TryGetValue(state.logo,out cached)?(Bitmap)cached.Clone():null;
                return (available?"live|":"example|")+ImageSignature(state,previewOptions)+(logo==null?"|pending":"|logo");
            }
        }

        private static string FrequencyText(OverlayState s)
        {
            // The bridge supplies only a required, canonical, data-backed frequency number.
            return s.frequency??"";
        }

        private static float MeasureText(Graphics g,string text,float size,bool bold,bool information=false)
        {
            if(String.IsNullOrEmpty(text))return 0;
            using(var font=information?InformationFont(text,size):FontFor(text,size,bold))
            using(var sf=(StringFormat)StringFormat.GenericTypographic.Clone())
                return g.MeasureString(text,font,4000,sf).Width;
        }

        private static bool IsRtl(string text)
        {
            if (String.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                int c = Char.ConvertToUtf32(text, i);
                if (Char.IsHighSurrogate(text[i])) i++;
                if ((c >= 0x0590 && c <= 0x08FF) ||
                    (c >= 0xFB1D && c <= 0xFDFF) ||
                    (c >= 0xFE70 && c <= 0xFEFF) ||
                    (c >= 0x10800 && c <= 0x10FFF) ||
                    (c >= 0x1E800 && c <= 0x1EEFF)) return true;
            }
            return false;
        }

        private static void DrawFavouriteStar(Graphics g,float cx,float cy)
        {
            var points=new PointF[10];
            for(int i=0;i<10;i++)
            {double angle=-Math.PI/2+i*Math.PI/5;float radius=i%2==0?6f:2.6f;points[i]=new PointF(cx+(float)Math.Cos(angle)*radius,cy+(float)Math.Sin(angle)*radius);}
            using(var brush=new SolidBrush(Orange))g.FillPolygon(brush,points);
        }

        private static Color ReceptionColor(int level)
        {
            return level<=1?Color.FromArgb(232,74,74):level<=3?Color.FromArgb(239,173,58):Color.FromArgb(90,203,128);
        }

        internal static RectangleF HdSymbolBounds(float x,float baseline,float height,int originalWidth,int originalHeight)
        {
            if(height<=0 || originalWidth<=0 || originalHeight<=0)return RectangleF.Empty;
            return new RectangleF(x,baseline-height,height*originalWidth/originalHeight,height);
        }
        private static readonly object HdRenderGate=new object();
        private static Rectangle hdInkBounds=Rectangle.Empty;
        private static Color hdInkColor=Orange;
        internal static RectangleF HdArtworkBounds(float x,float baseline,float inkHeight,int width,int height,Rectangle ink)
        {
            if(width<=0 || height<=0 || ink.Height<=0 || inkHeight<=0)return RectangleF.Empty;
            float scale=inkHeight/ink.Height;
            return new RectangleF(x,baseline-ink.Bottom*scale,width*scale,height*scale);
        }
        private static void DrawHdChannel(Graphics g,OverlayState s,float x,float baseline,float symbolHeight)
        {
            RectangleF bounds;
            lock(HdRenderGate)
            {
                Bitmap symbol=HdSymbol();if(symbol==null)return;
                if(hdInkBounds.IsEmpty)
                {
                    int left=symbol.Width,top=symbol.Height,right=-1,bottom=-1;
                    var colors=new Dictionary<int,int>();
                    for(int y=0;y<symbol.Height;y++)for(int column=0;column<symbol.Width;column++)
                    {
                        Color pixel=symbol.GetPixel(column,y);
                        if(pixel.A>0){left=Math.Min(left,column);top=Math.Min(top,y);right=Math.Max(right,column);bottom=Math.Max(bottom,y);}
                        if(pixel.A>=200){int rgb=Color.FromArgb(255,pixel.R,pixel.G,pixel.B).ToArgb(),count;colors.TryGetValue(rgb,out count);colors[rgb]=count+1;}
                    }
                    if(colors.Count>0)hdInkColor=Color.FromArgb(colors.OrderByDescending(pair=>pair.Value).First().Key);
                    hdInkBounds=right>=left?Rectangle.FromLTRB(left,top,right+1,bottom+1):new Rectangle(0,0,symbol.Width,symbol.Height);
                }
                // Measure transparent padding only to match the visible HD mark
                // to the bar height. Draw the complete, unchanged original PNG.
                bounds=HdArtworkBounds(x,baseline,symbolHeight,symbol.Width,symbol.Height,hdInkBounds);
                g.DrawImage(symbol,bounds);
            }
            string channel=s.hdNumber.ToString();
            using(var font=FontFor(channel,12,true))using(var brush=new SolidBrush(hdInkColor))
            using(var sf=(StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.Trimming=StringTrimming.None;sf.FormatFlags|=StringFormatFlags.NoWrap|StringFormatFlags.NoClip;
                var size=g.MeasureString(channel,font,new SizeF(1000,1000),sf);
                g.DrawString(channel,font,brush,new PointF(bounds.Right+2,baseline-symbolHeight+(symbolHeight-size.Height)/2f),sf);
            }
        }

        private static void Signal(Graphics g,int level,string kind,int baseline,int left=520,int maxBarHeight=14)
        {
            Color color=kind=="WX"?Color.FromArgb(42,101,160):ReceptionColor(level);
            // Wide and Block use a clearer 14 px scale; Slim keeps its original 10 px bars.
            int barWidth=maxBarHeight==10?2:3,pitch=maxBarHeight==10?4:5;
            using(var on=new SolidBrush(color))using(var off=new SolidBrush(Color.FromArgb(42,51,61)))
            {
                for(int i=0;i<5;i++){int h=maxBarHeight==10?10-2*(4-i):(int)Math.Round(maxBarHeight*(i+1)/5f);g.FillRectangle(i<level?on:off,left+i*pitch,baseline-h,barWidth,h);}
            }
        }
    }
}
