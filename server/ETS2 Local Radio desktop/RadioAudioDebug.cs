using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json.Linq;

namespace ETS2_Local_Radio_server
{
    internal sealed class RadioAudioDebug
    {
        // Retain the original catalogue identity across redirects, never signed URLs.
        private sealed class MediaRequest
        {
            internal int Status;
            internal readonly StreamDiagnostic Detail;
            internal MediaRequest(string url)
            {
                // For local media only fixed resource names are eligible for logging.
                Detail=Uri.TryCreate(url,UriKind.Absolute,out var address) && address.IsLoopback
                    ? StreamDiagnostic.FileRequest(address.AbsolutePath) : StreamDiagnostic.ForUrl(url);
            }
        }
        private readonly Dictionary<string, MediaRequest> activeRequests = new Dictionary<string, MediaRequest>();
        private static readonly Dictionary<string, int> NetworkCodes = new Dictionary<string, int>
        {
            ["net::ERR_FAILED"] = -2, ["net::ERR_ABORTED"] = -3, ["net::ERR_TIMED_OUT"] = -7,
            ["net::ERR_BLOCKED_BY_CLIENT"] = -20, ["net::ERR_BLOCKED_BY_RESPONSE"] = -27,
            ["net::ERR_INVALID_URL"] = -300, ["net::ERR_UNKNOWN_URL_SCHEME"] = -302,
            ["net::ERR_CERT_DATE_INVALID"] = -201, ["net::ERR_CERT_AUTHORITY_INVALID"] = -202,
            ["net::ERR_CONNECTION_CLOSED"] = -100, ["net::ERR_CONNECTION_RESET"] = -101,
            ["net::ERR_CONNECTION_REFUSED"] = -102, ["net::ERR_CONNECTION_ABORTED"] = -103,
            ["net::ERR_CONNECTION_FAILED"] = -104, ["net::ERR_NAME_NOT_RESOLVED"] = -105,
            ["net::ERR_INTERNET_DISCONNECTED"] = -106, ["net::ERR_SSL_PROTOCOL_ERROR"] = -107
        };

        internal static bool IsDebugExecutable => Path.GetFileNameWithoutExtension(Application.ExecutablePath)
            .Equals("LocalRadioNG-Audio-Debug", StringComparison.OrdinalIgnoreCase);

        internal async Task AttachAsync(CoreWebView2 core)
        {
            core.NavigationCompleted += (o, e) => Log.Record(LogEvent.WebViewNavigation,
                e.IsSuccess ? LogLevel.Info : LogLevel.Error, status: ValidStatus(e.HttpStatusCode),
                code: e.IsSuccess ? (int?)null : (int)e.WebErrorStatus, player: LogPlayer.WebView2);
            core.ProcessFailed += (o, e) => Log.Record(LogEvent.WebViewProcessError, LogLevel.Error,
                code: (int)e.ProcessFailedKind, player: LogPlayer.WebView2);
            try
            {
                Subscribe(core, "Network.requestWillBeSent", OnRequest);
                Subscribe(core, "Network.responseReceived", OnResponse);
                Subscribe(core, "Network.responseReceivedExtraInfo", data => RecordResponse((string)data["requestId"], (int?)data["statusCode"]));
                Subscribe(core, "Network.loadingFailed", OnFailure);
                Subscribe(core, "Network.loadingFinished", data => activeRequests.Remove((string)data["requestId"] ?? ""));
                await core.CallDevToolsProtocolMethodAsync("Network.enable", "{}");

                if (!IsDebugExecutable) return;
                // Only the explicit diagnostics executable runs synthetic decoder checks.
                core.FrameCreated += (o, e) => e.Frame.WebMessageReceived += OnCodecResult;
                await core.AddScriptToExecuteOnDocumentCreatedAsync(ObserverScript
                    .Replace("__LR_SAMPLE_MP3__", AudioCodecSamples.Mp3)
                    .Replace("__LR_SAMPLE_AAC__", AudioCodecSamples.Aac));
            }
            catch (Exception ex) { Log.Error(LogEvent.WebViewDiagnosticsError, ex); }
        }

        private static void Subscribe(CoreWebView2 core, string name, Action<JObject> record)
        {
            core.GetDevToolsProtocolEventReceiver(name).DevToolsProtocolEventReceived += (o, e) =>
            {
                try { record(JObject.Parse(e.ParameterObjectAsJson)); }
                catch (Exception ex) { Log.Error(LogEvent.WebViewDiagnosticsError, ex); }
            };
        }

        private static bool IsEngine(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var address) && address.IsLoopback &&
                address.Port == Settings.Port && address.AbsolutePath == "/native-radio/v1/engine";
        }

        private static bool IsExternal(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var address) && !address.IsLoopback &&
                (address.Scheme == "https" || address.Scheme == "http");
        }

        private static int? ValidStatus(int? status) => status >= 100 && status <= 599 ? status : null;

        private void OnRequest(JObject data)
        {
            string id = (string)data["requestId"] ?? "";
            string kind = (string)data["type"];
            // DevTools IDs and request addresses are used only for in-memory matching.
            string url=(string)data["request"]?["url"];
            bool knownAudio=kind=="Media" && Uri.TryCreate(url,UriKind.Absolute,out var address) &&
                address.IsLoopback && address.Port==Settings.Port && StreamDiagnostic.FileRequest(address.AbsolutePath)!=null;
            if (id.Length == 0 || (!knownAudio && !IsExternal(url)) ||
                !(kind == "Media" || (kind == "XHR" || kind == "Fetch" || kind == "Preflight") && IsEngine((string)data["documentURL"]))) return;
            if (activeRequests.Count >= 2048) activeRequests.Clear();
            if (!activeRequests.ContainsKey(id)) activeRequests.Add(id, new MediaRequest((string)data["request"]?["url"]));
            if (data["redirectResponse"] is JObject redirect)
            {
                RecordResponse(id, (int?)redirect["status"]);
                activeRequests[id].Status = 0;
            }
        }

        private void OnResponse(JObject data)
        {
            string id = (string)data["requestId"] ?? "";
            var response = data["response"];
            string mime = (string)response?["mimeType"] ?? "";
            if (id.Length == 0) return;
            if (!activeRequests.ContainsKey(id) && IsExternal((string)response?["url"]) &&
                ((string)data["type"] == "Media" || mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ||
                mime.IndexOf("mpegurl", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                if (activeRequests.Count >= 2048) activeRequests.Clear();
                activeRequests.Add(id, new MediaRequest((string)response?["url"]));
            }
            RecordResponse(id, (int?)response?["status"]);
        }

        private void RecordResponse(string id, int? status)
        {
            status = ValidStatus(status);
            if (id == null || !status.HasValue || !activeRequests.TryGetValue(id, out var request) || request.Status == status.Value) return;
            request.Status = status.Value;
            Log.Record(LogEvent.WebViewMediaResponse, status >= 400 ? LogLevel.Warning : LogLevel.Info,
                status: status, player: LogPlayer.WebView2, detail: request.Detail);
        }

        private void OnFailure(JObject data)
        {
            string id = (string)data["requestId"] ?? "";
            activeRequests.TryGetValue(id,out var request);
            if (!activeRequests.Remove(id) && (string)data["type"] != "Media") return;
            bool cancelled = (bool?)data["canceled"] == true;
            bool cors = data["corsErrorStatus"] is JObject;
            int? code = NetworkCodes.TryGetValue((string)data["errorText"] ?? "", out int known) ? known : (int?)null;
            Log.Record(cancelled ? LogEvent.WebViewMediaCancelled : cors ? LogEvent.WebViewMediaCors : LogEvent.WebViewMediaError,
                cancelled ? LogLevel.Info : LogLevel.Warning, code: code, player: LogPlayer.WebView2, detail: request?.Detail);
        }

        private static void OnCodecResult(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!IsEngine(e.Source)) return;
            try
            {
                string message = e.WebMessageAsJson;
                if (message.Length > 8192) return;
                var data = JObject.Parse(message);
                if ((string)data["type"] != "lr-audio-debug" || (string)data["step"] != "codec-test") return;
                string format = (string)data["format"];
                if (format != "MP3" && format != "AAC") return;
                bool success = (string)data["result"] == "playing";
                int? code = Int32.TryParse((string)data["mediaError"], out int mediaError) && mediaError >= 1 && mediaError <= 4
                    ? mediaError : (int?)null;
                Log.Record(format == "MP3" ? LogEvent.WebViewMp3CodecCheck : LogEvent.WebViewAacCodecCheck,
                    success ? LogLevel.Info : LogLevel.Warning, code: code, player: LogPlayer.WebView2);
            }
            catch (Exception ex) { Log.Error(LogEvent.WebViewDiagnosticsError, ex); }
        }

        internal const string ObserverScript = @"(() => {
    if (location.pathname !== '/native-radio/v1/engine' || window === window.top || !window.chrome?.webview) return;
    const nativePlay = HTMLMediaElement.prototype.play;
    const runCodecCheck = async (format, mimeType, sample) => {
        const player = new Audio();
        player.muted = true;
        player.src = 'data:' + mimeType + ';base64,' + sample;
        let result;
        let timeout;
        let observe;
        try {
            result = await Promise.race([
                nativePlay.call(player).then(() => new Promise(resolve => {
                    observe = setInterval(() => {
                        if (player.currentTime > 0) resolve('playing');
                    }, 100);
                })).catch(error => error.name),
                new Promise(resolve => { timeout = setTimeout(() => resolve('timeout'), 5000); })
            ]);
        } finally {
            clearInterval(observe);
            clearTimeout(timeout);
        }
        const report = {
            type: 'lr-audio-debug', step: 'codec-test', format, result,
            support: player.canPlayType(mimeType), ready: String(player.readyState),
            mediaError: String(player.error?.code ?? ''), time: String(player.currentTime),
            decoded: String(player.webkitAudioDecodedByteCount ?? '')
        };
        player.pause();
        player.removeAttribute('src');
        player.load();

        let context;
        try {
            context = new AudioContext();
            const bytes = Uint8Array.from(atob(sample), byte => byte.charCodeAt(0));
            const decoded = await context.decodeAudioData(bytes.buffer);
            report.webAudio = decoded.length > 0 ? 'decoded' : 'empty';
        } catch (error) {
            report.webAudio = error.name;
        } finally {
            if (context) context.close().catch(() => {});
        }
        window.chrome.webview.postMessage(report);
    };
    addEventListener('DOMContentLoaded', async () => {
        await runCodecCheck('MP3', 'audio/mpeg', '__LR_SAMPLE_MP3__');
        await runCodecCheck('AAC', 'audio/aac', '__LR_SAMPLE_AAC__');
    }, {once: true});
})();";
    }
}
