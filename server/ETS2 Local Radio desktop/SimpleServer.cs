// MIT License - Copyright (c) 2016 Can Güney Aksakalli

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Net.Sockets;
using System.Net;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

namespace ETS2_Local_Radio_server
{
    public class SimpleHTTPServer
    {
        private readonly string[] _indexFiles = {
        "index.html",
        "index.htm",
        "default.html",
        "default.htm"
    };

        private static IDictionary<string, string> _mimeTypeMappings = new Dictionary<string, string>(StringComparer.InvariantCultureIgnoreCase) {
        #region extension to MIME type list
        {".asf", "video/x-ms-asf"},
        {".asx", "video/x-ms-asf"},
        {".avi", "video/x-msvideo"},
        {".bin", "application/octet-stream"},
        {".cco", "application/x-cocoa"},
        {".crt", "application/x-x509-ca-cert"},
        {".css", "text/css"},
        {".deb", "application/octet-stream"},
        {".der", "application/x-x509-ca-cert"},
        {".dll", "application/octet-stream"},
        {".dmg", "application/octet-stream"},
        {".ear", "application/java-archive"},
        {".eot", "application/octet-stream"},
        {".exe", "application/octet-stream"},
        {".flv", "video/x-flv"},
        {".gif", "image/gif"},
        {".hqx", "application/mac-binhex40"},
        {".htc", "text/x-component"},
        {".htm", "text/html"},
        {".html", "text/html"},
        {".ico", "image/x-icon"},
        {".img", "application/octet-stream"},
        {".iso", "application/octet-stream"},
        {".jar", "application/java-archive"},
        {".jardiff", "application/x-java-archive-diff"},
        {".jng", "image/x-jng"},
        {".jnlp", "application/x-java-jnlp-file"},
        {".jpeg", "image/jpeg"},
        {".jpg", "image/jpeg"},
        {".js", "application/javascript; charset=utf-8"},
        {".json", "application/json"},
        {".mml", "text/mathml"},
        {".mng", "video/x-mng"},
        {".mov", "video/quicktime"},
        {".mp3", "audio/mpeg"},
        {".mpeg", "video/mpeg"},
        {".mpg", "video/mpeg"},
        {".msi", "application/octet-stream"},
        {".msm", "application/octet-stream"},
        {".msp", "application/octet-stream"},
        {".pdb", "application/x-pilot"},
        {".pdf", "application/pdf"},
        {".pem", "application/x-x509-ca-cert"},
        {".pl", "application/x-perl"},
        {".pm", "application/x-perl"},
        {".png", "image/png"},
        {".prc", "application/x-pilot"},
        {".ra", "audio/x-realaudio"},
        {".rar", "application/x-rar-compressed"},
        {".rpm", "application/x-redhat-package-manager"},
        {".rss", "text/xml"},
        {".run", "application/x-makeself"},
        {".sea", "application/x-sea"},
        {".shtml", "text/html"},
        {".sit", "application/x-stuffit"},
        {".svg", "image/svg+xml"},
        {".swf", "application/x-shockwave-flash"},
        {".tcl", "application/x-tcl"},
        {".tk", "application/x-tcl"},
        {".txt", "text/plain"},
        {".war", "application/java-archive"},
        {".wbmp", "image/vnd.wap.wbmp"},
        {".wmv", "video/x-ms-wmv"},
        {".xml", "text/xml"},
        {".xpi", "application/x-xpinstall"},
        {".zip", "application/zip"},
        #endregion
    };
        private Thread _serverThread;
        private string _rootDirectory;
        private HttpListener _listener;
        private volatile bool _stopping;
        private int _port;

        public int Port
        {
            get { return _port; }
        }

        /// <summary>
        /// Construct server with given port.
        /// </summary>
        /// <param name="path">Directory path to serve.</param>
        /// <param name="port">Port of the server.</param>
        public SimpleHTTPServer(string path, int port)
        {
            this.Initialize(path, port);
        }

        /// <summary>
        /// Construct server with suitable port.
        /// </summary>
        /// <param name="path">Directory path to serve.</param>
        public SimpleHTTPServer(string path)
        {
            //get an empty port
            TcpListener l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            this.Initialize(path, port);
        }

        /// <summary>
        /// Stop accepting requests and close active responses.
        /// </summary>
        public void Stop()
        {
            _stopping = true;
            _listener.Close();
            Log.Record(LogEvent.HttpListenerStopped);
        }

        // Check the minimum page files before opening settings. English is the fallback language.
        private static readonly string[] SettingsPageFiles =
        {
            "settings/index.html", "settings/app.js", "settings/favourites.js", "settings/pickers.js", "settings/settings.css",
            "settings/source.html", "settings/source.js", "settings/i18n/en.json",
            "config.js", "lib/js/settings-core.js", "lib/js/radio-formats.js"
        };

        internal bool IsListening => !_stopping && _listener.IsListening;

        internal bool HasSettingsPageFiles =>
            SettingsPageFiles.All(file => File.Exists(Path.Combine(_rootDirectory, file)));

        internal static string SettingsFilesMissingMessage => OverlayLanguages.Get(Settings.Language,
            "radio-settingsMissing", "Local Radio NG is missing the radio settings files. Reinstall it or extract the complete ZIP again.");

        private void Listen()
        {
            try
            {
                _listener.Start();
                Log.Record(LogEvent.HttpListenerStarted);
                while (!_stopping)
                {
                    HttpListenerContext context = _listener.GetContext();
                    _ = Task.Run(() => ProcessSafely(context));
                }
            }
            catch (Exception ex) when (ex is HttpListenerException || ex is ObjectDisposedException)
            {
                if (!_stopping)
                    Log.Error(LogEvent.HttpListenerError, ex);
            }
        }

        private async Task ProcessSafely(HttpListenerContext context)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                await Process(context).ConfigureAwait(false);
                RecordHttpResult(context, start);
            }
            catch (Exception ex) when (ex is IOException || ex is HttpListenerException || ex is ObjectDisposedException)
            {
                // Browsers close long-lived event streams and cancel map reads during navigation.
                context.Response.Abort();
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.HttpResponseError, ex);
                context.Response.Abort();
            }
            finally
            {
                try { context.Response.Close(); }
                catch (ObjectDisposedException) { }
                catch (HttpListenerException) { }
            }
        }

        private static void RecordHttpResult(HttpListenerContext context, long start)
        {
            var request = context.Request;
            string path = request.Url.AbsolutePath;
            int status = context.Response.StatusCode;
            bool write = request.HttpMethod == "POST";
            LogEvent entry;
            if (path.Equals("/settings/", StringComparison.OrdinalIgnoreCase) || path.Equals("/settings", StringComparison.OrdinalIgnoreCase))
                entry = LogEvent.SettingsRead;
            else if (path.StartsWith("/api/settings-manager/favourite", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/favourite/", StringComparison.OrdinalIgnoreCase))
            {
                if (!write && status < 400) return; // Normal favourites polling is handled without log traffic.
                entry = write ? LogEvent.FavouritesWrite : LogEvent.FavouritesRead;
            }
            else if (path.StartsWith("/api/settings-manager/", StringComparison.OrdinalIgnoreCase))
            {
                if (status < 400 && (!write || path.Equals("/api/settings-manager/inventory", StringComparison.OrdinalIgnoreCase))) return;
                entry = write ? LogEvent.SettingsWrite : LogEvent.SettingsRead;
            }
            else if (status >= 400) entry = LogEvent.HttpRequestError;
            else return;
            long elapsed = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000 / System.Diagnostics.Stopwatch.Frequency;
            Log.Record(entry, status >= 500 ? LogLevel.Error : status >= 400 ? LogLevel.Warning : LogLevel.Info,
                status: status, elapsedMs: elapsed, detail: StreamDiagnostic.FileRequest(path));
        }

        private async Task Process(HttpListenerContext context)
        {
            string path = context.Request.Url.AbsolutePath;
            context.Response.AddHeader("Cache-Control", "no-store, must-revalidate");
            if (LocalRadioSettingsApi.Handle(context)) return;
            // Route the entry point here so direct visits get the same missing-files message as the desktop link.
            if (path.Equals("/settings", StringComparison.OrdinalIgnoreCase) ||
                path.Equals("/settings/", StringComparison.OrdinalIgnoreCase) ||
                path.Equals("/settings/index.html", StringComparison.OrdinalIgnoreCase))
            {
                if (!LocalRadioSettingsApi.Local(context.Request)) { context.Response.StatusCode = 403; return; }
                bool head = context.Request.HttpMethod == "HEAD";
                if (!head && context.Request.HttpMethod != "GET")
                {
                    context.Response.StatusCode = 405;
                    context.Response.AddHeader("Allow", "GET, HEAD");
                    return;
                }
                if (!HasSettingsPageFiles)
                {
                    byte[] message = Encoding.UTF8.GetBytes(SettingsFilesMissingMessage);
                    context.Response.StatusCode = 503;
                    context.Response.ContentType = "text/plain; charset=utf-8";
                    context.Response.ContentLength64 = message.Length;
                    if (!head)
                        await context.Response.OutputStream.WriteAsync(message, 0, message.Length).ConfigureAwait(false);
                    return;
                }
                if (path.Equals("/settings", StringComparison.OrdinalIgnoreCase))
                    context.Response.Redirect("/settings/");
                else
                    await ServeStaticFile(context, "/settings/index.html").ConfigureAwait(false);
                return;
            }
            // Keep the upstream browser bridge and the local or LAN player compatible.
            string origin = context.Request.Headers["Origin"];
            string ownOrigin = context.Request.Url.GetLeftPart(UriPartial.Authority);
            bool trustedBrowser = String.Equals(origin, "https://localradio.koenvh.nl", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(origin, "http://localradio.koenvh.nl", StringComparison.OrdinalIgnoreCase);
            bool sameOrigin = String.Equals(origin, ownOrigin, StringComparison.OrdinalIgnoreCase);
            bool foreignPage = (!String.IsNullOrEmpty(origin) && !sameOrigin) ||
                String.Equals(context.Request.Headers["Sec-Fetch-Site"], "cross-site", StringComparison.OrdinalIgnoreCase);
            bool browserBridge = path == "/api/" || path == "/commands/" ||
                path.StartsWith("/station/", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/favourite/", StringComparison.OrdinalIgnoreCase);
            bool trustedRequest = trustedBrowser && browserBridge;
            if (trustedRequest)
            {
                context.Response.AddHeader("Access-Control-Allow-Origin", origin);
                context.Response.AddHeader("Vary", "Origin");
            }
            else if (foreignPage && browserBridge)
            {
                context.Response.StatusCode = 403;
                return;
            }

            if (path == RadioNowPlaying.Path)
            {
                await RadioNowPlaying.HandleAsync(context).ConfigureAwait(false);
                return;
            }
            if (path == RadioLiveMp3.Path)
            {
                await NativeRadio.HandleMp3Async(context).ConfigureAwait(false);
                return;
            }
            if (NativeRadio.Handle(context) || OverlayDesign.Handle(context) || Favourites.Handle(context))
                return;

            if (path.StartsWith("/station/", StringComparison.Ordinal))
            {
                // Accept the named logo/city fields and the older raw logo query.
                var parts = context.Request.Url.AbsolutePath.Split(
                    new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                string stationName = parts.Length > 1 ? WebUtility.UrlDecode(parts[1]) : "";
                string signal = parts.Length > 2 ? WebUtility.UrlDecode(parts[2]) : "0";
                string rawQuery = context.Request.Url.Query.TrimStart('?');
                string logoPath = "";
                string city = "";
                if (rawQuery.StartsWith("logo=", StringComparison.OrdinalIgnoreCase))
                {
                    var query = System.Web.HttpUtility.ParseQueryString(context.Request.Url.Query);
                    logoPath = query["logo"] ?? "";
                    city = query["city"] ?? "";
                }
                else
                {
                    logoPath = WebUtility.UrlDecode(rawQuery);
                }
                Station.SetStation(stationName, signal,
                    String.IsNullOrEmpty(logoPath) ? null : logoPath, city);

                string text = "{\"Success\": true}";

                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = Encoding.UTF8.GetBytes(text).Length;
                context.Response.StatusCode = (int)HttpStatusCode.OK;
                context.Response.OutputStream.Write(Encoding.UTF8.GetBytes(text), 0, Encoding.UTF8.GetBytes(text).Length);
                context.Response.OutputStream.Flush();
            }
            else if (context.Request.Url.AbsolutePath == "/api/")
            {
                // Keep the telemetry JSON compatible with existing players.
                // The map and new playback owners use the current game and last usable world fix.
                string simulator = Main.currentGame;
                var position = Main.LastMapTruckPosition;
                context.Response.AddHeader("X-LocalRadio-Simulator", simulator);
                context.Response.AddHeader("X-LocalRadio-Truck-Position",
                    position != null && position.Game == simulator
                        ? FormattableString.Invariant($"{position.X:R},{position.Z:R}") : "none");
                if (trustedRequest)
                    context.Response.AddHeader("Access-Control-Expose-Headers",
                        "X-LocalRadio-Simulator, X-LocalRadio-Truck-Position");

                string text = Newtonsoft.Json.JsonConvert.SerializeObject(Main.ets2data);

                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = Encoding.UTF8.GetBytes(text).Length;
                context.Response.StatusCode = (int)HttpStatusCode.OK;
                context.Response.OutputStream.Write(Encoding.UTF8.GetBytes(text), 0, Encoding.UTF8.GetBytes(text).Length);
                context.Response.OutputStream.Flush();
            }
            else if (context.Request.Url.AbsolutePath == "/commands/")
            {
                context.Response.ContentType = "text/event-stream";
                context.Response.SendChunked = true;
                context.Response.Headers["Cache-Control"] = "no-cache";
                string previousId = null, previousFavourites = null;
                DateTime nextKeepAlive = DateTime.UtcNow;
                while (!_stopping)
                {
                    var command = Main.commandsData;
                    if (command != null && command.id != previousId)
                    {
                        previousId = command.id;
                        await SendCommand(context.Response, command).ConfigureAwait(false);
                    }
                    string revision = Favourites.PollRevision();
                    if (revision != previousFavourites)
                    {
                        previousFavourites = revision;
                        await SendCommand(context.Response, new Commands("favourites-" + Guid.NewGuid().ToString("N"),
                            "favouritesChanged", "", command == null ? "en-GB" : command.language)).ConfigureAwait(false);
                    }
                    if (DateTime.UtcNow >= nextKeepAlive)
                    {
                        byte[] ping = Encoding.UTF8.GetBytes(": keep-alive\n\n");
                        await context.Response.OutputStream.WriteAsync(ping, 0, ping.Length).ConfigureAwait(false);
                        await context.Response.OutputStream.FlushAsync().ConfigureAwait(false);
                        nextKeepAlive = DateTime.UtcNow.AddSeconds(5);
                    }
                    await Task.Delay(50).ConfigureAwait(false);
                }
            }
            else if (context.Request.Url.AbsolutePath.StartsWith("/eskago/"))
            {
                string station = context.Request.Url.AbsoluteUri;
                station = WebUtility.UrlDecode(station);
                station = station.Split(new string[] { "/eskago/" }, StringSplitOptions.None)[1];

                HttpWebRequest request = (HttpWebRequest)WebRequest.Create("https://www.eskago.pl/radio/" + station);
                request.AutomaticDecompression = DecompressionMethods.GZip;
                request.Timeout = 5000;
                request.ReadWriteTimeout = 5000;

                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream))
                {
                    // Bound the external HTML read even if the response has no length header.
                    const int maxPageCharacters = 512 * 1024;
                    var buffer = new char[4096];
                    var html = new StringBuilder();
                    int count;
                    while ((count = reader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (html.Length > maxPageCharacters - count)
                        {
                            context.Response.StatusCode = 502;
                            return;
                        }
                        html.Append(buffer, 0, count);
                    }
                    string data = html.ToString();

                    Regex streamRegex = new Regex(@".*streamUrl\s=\s'(.+)';.*", RegexOptions.None, TimeSpan.FromSeconds(1));
                    string baseUrl = streamRegex.Match(data).Groups[1].Value;

                    Regex icsuRegex = new Regex(".*icsu\"\\svalue=\"(.+)\"\\s.*", RegexOptions.None, TimeSpan.FromSeconds(1));
                    string append = icsuRegex.Match(data).Groups[1].Value;

                    Uri streamUrl;
                    if (!Uri.TryCreate(baseUrl + append, UriKind.Absolute, out streamUrl) ||
                        (streamUrl.Scheme != Uri.UriSchemeHttps && streamUrl.Scheme != Uri.UriSchemeHttp))
                    {
                        context.Response.StatusCode = 502;
                        return;
                    }
                    context.Response.RedirectLocation = streamUrl.AbsoluteUri;
                    context.Response.StatusCode = 302;
                    context.Response.OutputStream.Flush();
                }
            }
            else
            {
                await ServeStaticFile(context, path).ConfigureAwait(false);
            }
        }

        private static async Task SendCommand(HttpListenerResponse response, object command)
        {
            byte[] data = Encoding.UTF8.GetBytes("event: commands\ndata: " +
                Newtonsoft.Json.JsonConvert.SerializeObject(command) + "\n\n");
            await response.OutputStream.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
            await response.OutputStream.FlushAsync().ConfigureAwait(false);
        }

        private string ResolveStaticFile(string path)
        {
            string relative = Uri.UnescapeDataString(path.Substring(1)).Replace('/', Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(relative) || relative.IndexOf(':') >= 0 ||
                relative.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                return null;

            if (relative.Length == 0)
            {
                foreach (string index in _indexFiles)
                {
                    if (File.Exists(Path.Combine(_rootDirectory, index)))
                    {
                        relative = index;
                        break;
                    }
                }
            }

            string filename = Path.GetFullPath(Path.Combine(_rootDirectory, relative));
            if (!filename.StartsWith(_rootDirectory, StringComparison.OrdinalIgnoreCase) || !File.Exists(filename))
                return null;

            // A link under the web root could otherwise resolve to a file outside it.
            for (string entry = filename; entry.StartsWith(_rootDirectory, StringComparison.OrdinalIgnoreCase) &&
                 entry.Length > _rootDirectory.Length; entry = Path.GetDirectoryName(entry))
            {
                if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                    return null;
            }
            return filename;
        }

        private async Task ServeStaticFile(HttpListenerContext context, string path)
        {
            var response = context.Response;
            bool head = context.Request.HttpMethod == "HEAD";
            if (!head && context.Request.HttpMethod != "GET")
            {
                response.StatusCode = 405;
                response.AddHeader("Allow", "GET, HEAD");
                return;
            }

            string filename;
            try
            {
                filename = ResolveStaticFile(path);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException ||
                ex is NotSupportedException || ex is UnauthorizedAccessException)
            {
                filename = null;
            }
            if (filename == null)
            {
                // Both players load the optional user extension. Preserve real
                // custom scripts and normal 404s for missing application assets.
                if (path == "/custom.js" && !File.Exists(Path.Combine(_rootDirectory,"custom.js")))
                {
                    response.ContentType = "application/javascript; charset=utf-8";
                    response.AddHeader("Cache-Control","no-store");
                    response.ContentLength64 = 0;
                    return;
                }
                response.StatusCode = 404;
                return;
            }

            string extension = Path.GetExtension(filename);
            bool isMap = extension.Equals(".pmtiles", StringComparison.OrdinalIgnoreCase);
            // Check the resolved file as well as the friendly route. The Settings
            // page is independent of the playback lease and overlay injections.
            bool settingsPage = filename.StartsWith(Path.Combine(_rootDirectory, "settings") +
                Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            if (settingsPage)
            {
                if (!LocalRadioSettingsApi.Local(context.Request)) { response.StatusCode = 403; return; }
                response.AddHeader("X-Content-Type-Options", "nosniff");
                response.AddHeader("Referrer-Policy", "no-referrer");
                response.AddHeader("Content-Security-Policy",
                    Path.GetFileName(filename).Equals("source.html", StringComparison.OrdinalIgnoreCase)
                    ? "default-src 'none'; script-src 'self' https:; frame-ancestors 'self'; base-uri 'none'; sandbox allow-scripts"
                    : "default-src 'self'; img-src 'self' https:; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'");
            }
            bool inject = !settingsPage && (extension.Equals(".html", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".htm", StringComparison.OrdinalIgnoreCase)) &&
                IPAddress.IsLoopback(context.Request.RemoteEndPoint.Address);
            using (Stream input = inject
                ? (Stream)new MemoryStream(Encoding.UTF8.GetBytes(Favourites.Inject(
                    OverlayDesign.Inject(File.ReadAllText(filename, Encoding.UTF8)))))
                : new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true))
            {
                string mime;
                response.ContentType = _mimeTypeMappings.TryGetValue(extension, out mime)
                    ? mime : "application/octet-stream";
                long length = input.Length;
                long start = 0, end = length - 1;
                if (isMap)
                {
                    response.AddHeader("Accept-Ranges", "bytes");
                    string range = context.Request.Headers["Range"];
                    if (!head && range != null && context.Request.Headers["If-Range"] == null &&
                        range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!TryReadRange(range.Substring(6), length, out start, out end))
                        {
                            response.StatusCode = 416;
                            response.AddHeader("Content-Range", "bytes */" + length.ToString(CultureInfo.InvariantCulture));
                            response.ContentLength64 = 0;
                            return;
                        }
                        response.StatusCode = 206;
                        response.AddHeader("Content-Range",
                            String.Format(CultureInfo.InvariantCulture, "bytes {0}-{1}/{2}", start, end, length));
                    }
                }

                long remaining = end - start + 1;
                response.ContentLength64 = remaining;
                if (head || remaining == 0)
                    return;

                input.Position = start;
                byte[] buffer = new byte[65536];
                while (remaining > 0)
                {
                    int count = await input.ReadAsync(buffer, 0, (int)Math.Min(buffer.Length, remaining)).ConfigureAwait(false);
                    if (count == 0)
                        throw new EndOfStreamException();
                    await response.OutputStream.WriteAsync(buffer, 0, count).ConfigureAwait(false);
                    remaining -= count;
                }
            }
        }

        private static bool TryReadRange(string range, long length, out long start, out long end)
        {
            start = 0;
            end = length - 1;
            int dash = range.IndexOf('-');
            if (length == 0 || dash < 0)
                return false;
            if (dash == 0)
            {
                long suffix;
                if (!Int64.TryParse(range.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out suffix) || suffix == 0)
                    return false;
                start = Math.Max(0, length - suffix);
                return true;
            }
            if (!Int64.TryParse(range.Substring(0, dash), NumberStyles.None, CultureInfo.InvariantCulture, out start) || start >= length)
                return false;
            if (dash == range.Length - 1)
                return true;
            if (!Int64.TryParse(range.Substring(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out end) || end < start)
                return false;
            end = Math.Min(end, length - 1);
            return true;
        }

        public SimpleHTTPServer(string path, int port, bool loopbackOnly)
        {
            Initialize(path, port, loopbackOnly);
        }

        private void Initialize(string path, int port, bool loopbackOnly = false)
        {
            _rootDirectory = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            OverlayDesign.SetWebRoot(path);
            NativeRadio.SetWebRoot(path);
            Favourites.SetWebRoot(path);
            _port = port;
            _listener = new HttpListener();
            _listener.Prefixes.Add((loopbackOnly ? "http://127.0.0.1:" : "http://+:") +
                _port.ToString(CultureInfo.InvariantCulture) + "/");
            _serverThread = new Thread(Listen) { IsBackground = true };
            _serverThread.Start();
        }
    }
}
