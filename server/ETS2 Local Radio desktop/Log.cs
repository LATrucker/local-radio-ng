using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ETS2_Local_Radio_server
{
    // The catalog is the only source of human-readable text in the operational log.
    internal enum LogEvent
    {
        [Description("Local Radio NG started.")] ApplicationStarted,
        [Description("Local Radio NG stopped.")] ApplicationStopped,
        [Description("An unhandled application error occurred.")] ApplicationError,
        [Description("The application could not initialise the main window.")] StartupError,
        [Description("The main window layout is ready.")] WindowLayoutReady,
        [Description("The main window handle is ready.")] WindowHandleReady,
        [Description("The main window is visible.")] WindowVisible,
        [Description("An application resource failed to close.")] ShutdownError,
        [Description("Application data directories were checked and migrated where applicable.")] DataReady,
        [Description("Application data could not be moved into the installation folder.")] DataMigrationError,
        [Description("Import from Local Radio 4.1.0 completed.")] LegacyImportCompleted,
        [Description("Import from Local Radio 4.1.0 failed.")] LegacyImportError,
        [Description("Application settings were loaded.")] SettingsLoaded,
        [Description("Application settings could not be loaded.")] SettingsLoadError,
        [Description("Application settings were saved.")] SettingsSaved,
        [Description("Application settings could not be saved.")] SettingsSaveError,
        [Description("The settings page opened in the default browser.")] SettingsBrowserOpened,
        [Description("The settings page could not open in the default browser.")] SettingsBrowserError,
        [Description("A settings read request completed.")] SettingsRead,
        [Description("A settings write request completed.")] SettingsWrite,
        [Description("The settings service encountered an internal error.")] SettingsRequestError,
        [Description("A favourites read request completed.")] FavouritesRead,
        [Description("A favourites write request completed.")] FavouritesWrite,
        [Description("Favourites could not be imported.")] FavouritesImportError,
        [Description("Favourites could not be read or backed up.")] FavouritesLoadError,
        [Description("The favourites service encountered an internal error.")] FavouritesRequestError,
        [Description("The HTTP listener started.")] HttpListenerStarted,
        [Description("The HTTP listener stopped.")] HttpListenerStopped,
        [Description("The HTTP listener failed.")] HttpListenerError,
        [Description("An HTTP response could not be completed.")] HttpResponseError,
        [Description("The local HTTP server returned an error response.")] HttpRequestError,
        [Description("The simulator process changed.")] SimulatorChanged,
        [Description("The telemetry source changed availability.")] TelemetryChanged,
        [Description("A simulator telemetry update could not be processed.")] TelemetryError,
        [Description("Steam could not be queried for its installation.")] SteamDiscoveryError,
        [Description("A Steam library manifest could not be read.")] SteamLibraryError,
        [Description("Local address discovery failed.")] AddressDiscoveryError,
        [Description("A simulator plugin check failed.")] PluginCheckError,
        [Description("The simulator plugin is available.")] PluginReady,
        [Description("The simulator plugin could not be installed.")] PluginInstallError,
        [Description("The shared simulator plugin was removed.")] PluginRemoved,
        [Description("The simulator plugin could not be removed.")] PluginRemoveError,
        [Description("A keyboard input hook could not be installed.")] KeyboardHookError,
        [Description("A keyboard shortcut could not be processed.")] KeyboardActionError,
        [Description("Controller discovery failed.")] ControllerDiscoveryError,
        [Description("A controller became unavailable while reading input.")] ControllerReadError,
        [Description("A controller could not be released.")] ControllerCloseError,
        [Description("The controller worker encountered an error.")] ControllerWorkerError,
        [Description("A playback action was accepted.")] PlaybackAction,
        [Description("Playback was requested on another player.")] PlaybackHandoffRequested,
        [Description("A player became the active playback owner.")] PlaybackOwnerChanged,
        [Description("A station was selected for playback.")] StreamSelected,
        [Description("The selected stream started playing.")] StreamPlaying,
        [Description("The stream became eligible for audible playback.")] StreamAudible,
        [Description("Playback was paused.")] StreamPaused,
        [Description("Playback is waiting for stream data.")] StreamBuffering,
        [Description("The stream reported stalled delivery.")] StreamStalled,
        [Description("The stream resumed playback.")] StreamResumed,
        [Description("The player is retrying or switching the transport.")] StreamRetry,
        [Description("The stream did not start before the deadline.")] StreamTimeout,
        [Description("The browser rejected the media play request.")] StreamPlayRejected,
        [Description("No eligible station is in range. Band code 1 is FM and 2 is AM.")] SignalLost,
        [Description("The receiver changed bands while out of range. Band code 1 is FM and 2 is AM.")] GapBand,
        [Description("An eligible station entered range. The code is the signal level.")] SignalFound,
        [Description("The receiver noise track could not be played.")] StaticError,
        [Description("The station data source could not be loaded.")] CatalogueError,
        [Description("The station catalogue is ready.")] CatalogueReady,
        [Description("A player script failed.")] ScriptError,
        [Description("The selected stream encountered a media error.")] StreamError,
        [Description("The embedded browser received a media response.")] WebViewMediaResponse,
        [Description("The embedded browser cancelled a media request.")] WebViewMediaCancelled,
        [Description("A media request failed in the embedded browser.")] WebViewMediaError,
        [Description("The embedded browser blocked access to a cross-origin media response.")] WebViewMediaCors,
        [Description("The embedded browser checked support for the MP3 decoder.")] WebViewMp3CodecCheck,
        [Description("The embedded browser checked support for the AAC decoder.")] WebViewAacCodecCheck,
        [Description("The playback bridge encountered an error.")] PlaybackBridgeError,
        [Description("The MP3 recovery relay received an upstream HTTP response.")] RelayUpstreamResponse,
        [Description("The MP3 recovery relay could not read or forward the stream.")] RelayError,
        [Description("The stream supplied current title metadata.")] TitleAvailable,
        [Description("The stream supplied no usable title metadata.")] TitleUnavailable,
        [Description("A live title became visible or was cleared in the player.")] TitleChanged,
        [Description("The live title HTTP provider returned an error.")] TitleHttpError,
        [Description("Map preview gains in thousandths of full volume.")] ReceptionLevel,
        [Description("A secure connection failed. Retrying once with TLS 1.2.")] TlsRetry,
        [Description("The live title probe could not finish.")] TitleProbeError,
        [Description("The embedded browser is ready.")] WebViewReady,
        [Description("The first embedded player layout was received.")] WebViewLayoutReady,
        [Description("Initialisation of the embedded browser failed.")] WebViewStartupError,
        [Description("Embedded browser navigation completed.")] WebViewNavigation,
        [Description("An embedded browser process failed.")] WebViewProcessError,
        [Description("An embedded browser message could not be handled.")] WebViewMessageError,
        [Description("Embedded browser network diagnostics are unavailable.")] WebViewDiagnosticsError,
        [Description("A newer Evergreen runtime will be used at the next start.")] WebViewRuntimeUpdated,
        [Description("An explicit WebView2 runtime configuration was retained.")] WebViewRuntimeConfigured,
        [Description("WebView2 runtime detection or maintenance failed.")] WebViewMaintenanceError,
        [Description("The WebView2 installer continues independently.")] WebViewInstallerDeferred,
        [Description("The WebView2 installer exited.")] WebViewInstallerExited,
        [Description("The WebView2 download or setup was cancelled or timed out.")] WebViewInstallerCancelled,
        [Description("The overlay was toggled.")] OverlayToggle,
        [Description("The overlay visibility changed on the game surface.")] OverlayPresented,
        [Description("Overlay settings were saved.")] OverlaySettingsSaved,
        [Description("Overlay settings could not be loaded or saved.")] OverlaySettingsError,
        [Description("An overlay request could not be processed.")] OverlayRequestError,
        [Description("An overlay preview could not be prepared.")] OverlayPreviewError,
        [Description("An in-game overlay frame could not be prepared.")] OverlayRenderError,
        [Description("The overlay will retry the graphics hook.")] OverlayHookRetry,
        [Description("The overlay graphics hook was attached.")] OverlayHookReady,
        [Description("The overlay graphics hook could not be attached.")] OverlayHookError,
        [Description("The previous graphics hook has not finished shutting down.")] OverlayHookBusy,
        [Description("The overlay could not load an image for a station.")] OverlayLogoError,
        [Description("The overlay is displaying its card while the logo is unavailable.")] OverlayLogoPending,
        [Description("An overlay cache operation failed.")] OverlayCacheError,
        [Description("The overlay selected a font for details.")] OverlayFontReady,
        [Description("A font for the overlay could not be loaded.")] OverlayFontError,
        [Description("The overlay's HD radio icon is unavailable.")] OverlayHdIconError,
        [Description("An application update check started.")] UpdateCheckStarted,
        [Description("The update check found no newer release.")] UpdateNotFound,
        [Description("The update check found a newer release.")] UpdateAvailable,
        [Description("The update runner is ready to install after shutdown.")] UpdateStarted,
        [Description("An update check or download failed.")] UpdateError,
        [Description("The update service returned an HTTP response.")] UpdateHttpResponse,
        [Description("Local Radio NG did not exit in time for the update.")] UpdateShutdownTimeout,
        [Description("The update was installed and the program version was verified.")] UpdateInstalled,
        [Description("The downloaded update could not be installed.")] UpdateInstallError,
        [Description("Local Radio NG could not be restarted after the update.")] UpdateRestartError,
        [Description("The audio diagnostics mode was opened.")] DiagnosticsStarted,
        [Description("The audio diagnostics mode was blocked by its startup requirements.")] DiagnosticsBlocked,
        [Description("Some entries could not be written while the log was busy or unavailable.")] LogEntriesSkipped
    }

    internal enum LogLevel { Info, Warning, Error }
    internal enum LogPlayer { None, WebView2, Browser, Map }

    // Request data is untrusted. Keep only booleans, bounded numeric fields and
    // references to reviewed public catalogue entries, never a caller's strings.
    internal sealed class StreamDiagnostic
    {
        private sealed class Catalogue
        {
            internal readonly Dictionary<string,string[]> ByKey = new Dictionary<string,string[]>();
            internal readonly Dictionary<string,string[]> ByUrl = new Dictionary<string,string[]>(StringComparer.Ordinal);
            internal Catalogue()
            {
                try
                {
                    var rm = new System.Resources.ResourceManager("ETS2_Local_Radio_server.NativeRadio",typeof(Log).Assembly);
                    using(var input = new MemoryStream(Convert.FromBase64String(rm.GetString("PublicStationsGzip",CultureInfo.InvariantCulture))))
                    using(var gzip = new GZipStream(input, CompressionMode.Decompress))
                    using(var reader = new StreamReader(gzip,Encoding.UTF8))
                    {
                        var rows = Newtonsoft.Json.JsonConvert.DeserializeObject<string[][]>(reader.ReadToEnd());
                        foreach (var row in rows)
                        {
                            ByKey.Add(row[0], row);
                            if (row[6].Length == 0 || row[6].Contains("[redacted]")) continue;
                            // One URL may serve multiple stations. Never assign a network
                            // request to an arbitrary city in that case.
                            ByUrl[row[6]] = ByUrl.ContainsKey(row[6]) ? new[]{"","","","","","",row[6]} : row;
                        }
                    }
                }
                catch (Exception)
                {
                    // Logging a damaged resource must not interrupt playback.
                    ByKey.Clear(); ByUrl.Clear();
                }
            }
        }

        private static readonly Lazy<Catalogue> Public = new Lazy<Catalogue>(()=>new Catalogue());
        private static readonly string[] Files = { "", "main.js", "config.js", "reception-model.js",
            "settings-player.js", "stations-america.js", "stations-europe.js", "cities-ats.js", "cities-ets2.js",
            "custom.js", "settings-core.js", "map.html", "index.html", "app.js", "engine.js", "whitestatic.mp3",
            "am_whitestatic.mp3", "no-reception.svg", "OverlayBridge.js" };
        private readonly string[] row;
        private readonly bool stream;
        internal int? Bars, ProgramPermille, NoisePermille, QualityEnabled;
        private readonly int? index,ready,network,file,line,column,count;
        private StreamDiagnostic(string[] match, bool isStream, int? sourceIndex=null, int? mediaReady=null,
            int? mediaNetwork=null, int? fileCode=null, int? lineNo=null, int? columnNo=null, int? total=null)
        {
            row=match; stream=isStream; index=sourceIndex; ready=mediaReady; network=mediaNetwork;
            file=fileCode; line=lineNo; column=columnNo; count=total;
        }
        internal static StreamDiagnostic ForPlayer(uint? key, string game, int? index, int? ready, int? network)
        {
            string[] match=null;
            if(key.HasValue) Public.Value.ByKey.TryGetValue(key.Value.ToString(CultureInfo.InvariantCulture),out match);
            if(match!=null && match[1]!=game) match=null;
            int? file=game=="ats"?5:game=="ets2"?6:(int?)null;
            return new StreamDiagnostic(match,true,index,ready,network,file);
        }
        internal static StreamDiagnostic ForUrl(string value)
        {
            string[] match=null;
            if(Uri.TryCreate(value,UriKind.Absolute,out var uri) && (uri.Scheme=="http" || uri.Scheme=="https")
                && uri.UserInfo.Length==0)
                Public.Value.ByUrl.TryGetValue(uri.GetLeftPart(UriPartial.Path),out match);
            return new StreamDiagnostic(match,true);
        }
        internal static StreamDiagnostic Source(int? file, int? line=null, int? column=null, int? count=null)
            => new StreamDiagnostic(null,false,fileCode:file,lineNo:line,columnNo:column,total:count);
        internal static StreamDiagnostic FileRequest(string path)
        {
            int id=Array.FindIndex(Files,1,f=>path!=null && path.EndsWith("/"+f,StringComparison.OrdinalIgnoreCase));
            return id>0?Source(id):null;
        }
        private static void Number(StringBuilder text,string label,int? value)
        {
            if(value.HasValue) text.Append(' ').Append(label).Append('=').Append(value.Value.ToString(CultureInfo.InvariantCulture));
        }
        // Only append names and URLs from the public station table. Values
        // from custom lists or stream query strings must stay out of the log.
        internal void Append(StringBuilder text, LogLevel level)
        {
            if(row!=null && row[1].Length>0)
            {
                text.Append(" station=\"").Append(row[4]).Append("\" place=\"").Append(row[5])
                    .Append("\" area=\"").Append(row[2]).Append('"');
                if(!file.HasValue) text.Append(" file=").Append(Files[row[1]=="ats"?5:6]);
            }
            else if(stream) text.Append(row==null?" station=unverified":" station=shared-endpoint");
            if(file>0 && file<Files.Length) text.Append(" file=").Append(Files[file.Value]);
            Number(text,"index",index); Number(text,"ready",ready); Number(text,"network",network);
            Number(text,"simulation",QualityEnabled); Number(text,"bars",Bars);
            Number(text,"program_permille",ProgramPermille); Number(text,"static_permille",NoisePermille);
            Number(text,"line",line); Number(text,"column",column); Number(text,"entries",count);
            if(stream && level!=LogLevel.Info)
                text.Append(" url=").Append(row!=null && row[6].Length>0 ? row[6] : "[redacted]");
        }
    }

    internal static class Log
    {
        private const string LegacyFileName = "LocalRadioNG.log";
        private const string LogPrefix = "LocalRadioNG-";
        private const string LogTime = "yyyyMMdd-HHmmssfff";
        internal const long MaximumFileBytes = 1024 * 1024;
        internal const int RetainedFiles = 10;
        private const int MaximumPending = 4096;
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private static readonly object BufferGate = new object(), WriteGate = new object();
        private static readonly Queue<string> Buffer = new Queue<string>();
        private static string DirectoryPath = Path.Combine(NgData.ApplicationDirectory, "logs");
        private static readonly Regex DatedLog = new Regex(@"^LocalRadioNG-\d{8}-\d{9}\.log$", RegexOptions.CultureInvariant);
        private static string logPath;
        internal static string ReportPath => logPath??DirectoryPath;
        private static bool legacyMigrated;
        private static readonly Dictionary<LogEvent, string> Descriptions = typeof(LogEvent).GetFields(BindingFlags.Public | BindingFlags.Static)
            .ToDictionary(field => (LogEvent)field.GetValue(null), field => field.GetCustomAttribute<DescriptionAttribute>().Description);
        private static readonly Lazy<Mutex> FileGate = new Lazy<Mutex>(CreateFileGate);
        private static readonly Timer PendingWrites = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        private static bool scheduled;
        private static int skipped;

        // The temporary runner shares the installed app's log and file lock.
        internal static void SetUpdateInstallationDirectory(string installationDirectory)
        {
            DirectoryPath = Path.Combine(installationDirectory, "logs");
        }

        private static Mutex CreateFileGate()
        {
            // Separate installations own separate files. The import helper and UI share the same lock.
            using (var hash = SHA256.Create())
                return new Mutex(false, "LocalRadioNgLog_" + BitConverter.ToString(hash.ComputeHash(
                    Utf8.GetBytes(Path.Combine(Path.GetDirectoryName(DirectoryPath), LegacyFileName).ToUpperInvariant()))).Replace("-", ""));
        }

        internal static void Record(LogEvent entry, LogLevel level = LogLevel.Info, int? status = null,
            int? code = null, long? elapsedMs = null, string game = null, LogPlayer player = LogPlayer.None,
            int? operation = null, Exception error = null, StreamDiagnostic detail = null)
        {
            if (!Descriptions.TryGetValue(entry, out string description)) return;
            // Details can only resolve text from a compiled, public catalogue.
            var line = new StringBuilder(160)
                .Append(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture))
                .Append(" [").Append(level.ToString().ToUpperInvariant()).Append("] ")
                .Append(entry).Append(" ").Append(description);
            AppendNumber(line, "http", status);
            if (status.HasValue && Enum.IsDefined(typeof(System.Net.HttpStatusCode), status.Value))
                line.Append(" http_status=").Append((System.Net.HttpStatusCode)status.Value);
            AppendNumber(line, "code", code);
            AppendNumber(line, "elapsed_ms", elapsedMs);
            AppendNumber(line, "operation", operation);
            if (game == "ats" || game == "ets2" || game == "none") line.Append(" game=").Append(game);
            if (player == LogPlayer.WebView2 || player == LogPlayer.Browser || player == LogPlayer.Map) line.Append(" player=").Append(player);
            detail?.Append(line,level);
            if (entry==LogEvent.StreamError && code>=1 && code<=4)
                line.Append(" media=").Append(new[]{"","aborted","network","decode","unsupported"}[code.Value]);
            if (error != null)
            {
                // Record only fixed status names. Nested exceptions may contain
                // private paths, query strings and request headers in their messages.
                var cause = NetworkCause(error);
                if (cause != null) line.Append(" network_status=").Append(cause.Status);
                else if (error is OperationCanceledException) line.Append(" network_status=CancelledOrTimedOut");
                else if (error is System.Net.Http.HttpRequestException) line.Append(" network_status=HttpRequestFailed");
                if (error.GetBaseException() is System.Net.Sockets.SocketException socket)
                    line.Append(" socket_status=").Append(socket.SocketErrorCode);
                line.Append(" hresult=0x").Append(error.HResult.ToString("X8", CultureInfo.InvariantCulture));
                // Restrict call sites to our own compiled methods. No source paths,
                // exception messages, stack arguments or foreign assembly names.
                try
                {
                    int remaining=3;
                    foreach(var frame in new System.Diagnostics.StackTrace(error,false).GetFrames() ?? new System.Diagnostics.StackFrame[0])
                    {
                        var method=frame.GetMethod();
                        if(method?.DeclaringType?.Assembly!=typeof(Log).Assembly)continue;
                        line.Append(" at=").Append(method.DeclaringType.Name).Append('.').Append(method.Name)
                            .Append('+').Append(frame.GetILOffset().ToString(CultureInfo.InvariantCulture));
                        if(--remaining==0)break;
                    }
                }
                catch(Exception) { /* Call sites are optional on trimmed runtimes. */ }
                if (error is Win32Exception win32) AppendNumber(line, "native_code", win32.NativeErrorCode);
            }
            lock (BufferGate)
            {
                if (Buffer.Count == MaximumPending)
                {
                    Buffer.Dequeue();
                    Interlocked.Increment(ref skipped);
                }
                Buffer.Enqueue(line.ToString());
                if (scheduled) return;
                scheduled = true;
                PendingWrites.Change(250, Timeout.Infinite);
            }
        }

        internal static System.Net.WebException NetworkCause(Exception error)
        {
            for (var current=error; current!=null; current=current.InnerException)
                if (current is System.Net.WebException cause) return cause;
            return null;
        }

        internal static void Error(LogEvent entry, Exception error)
            => Record(entry, LogLevel.Error, error: error);

        private static void AppendNumber(StringBuilder line, string name, long? value)
        {
            if (value.HasValue) line.Append(" ").Append(name).Append("=").Append(value.Value.ToString(CultureInfo.InvariantCulture));
        }

        internal static void Flush()
        {
            lock (WriteGate)
            {
                string[] entries;
                lock (BufferGate)
                {
                    scheduled = false;
                    if (Buffer.Count == 0) return;
                    entries = Buffer.ToArray();
                    Buffer.Clear();
                }
                int written = 0;
                bool acquired = false;
                try
                {
                    try { acquired = FileGate.Value.WaitOne(350); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired) return;
                    AppendBatch(entries, ref written);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is WaitHandleCannotBeOpenedException)
                {
                    // A locked, full or read-only installation must never interrupt playback.
                }
                finally
                {
                    Interlocked.Add(ref skipped, entries.Length - written);
                    if (acquired) FileGate.Value.ReleaseMutex();
                }
            }
        }

        private static void AppendBatch(string[] entries, ref int written)
        {
            FileStream file = null;
            try
            {
                int lost = Interlocked.Exchange(ref skipped, 0);
                if (lost > 0)
                {
                    try
                    {
                        AppendLine(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) +
                            " [WARNING] LogEntriesSkipped " + Descriptions[LogEvent.LogEntriesSkipped] +
                            " count=" + lost.ToString(CultureInfo.InvariantCulture), ref file);
                    }
                    catch { Interlocked.Add(ref skipped, lost); throw; }
                }
                foreach (string entry in entries) { AppendLine(entry, ref file); written++; }
            }
            finally { file?.Dispose(); }
        }

        private static void AppendLine(string line, ref FileStream file)
        {
            byte[] data = Utf8.GetBytes(line + Environment.NewLine);
            if (file == null) file = OpenLog();
            if (file.Length + data.Length > MaximumFileBytes)
            {
                file.Dispose();
                file = null;
                logPath = null;
                file = OpenLog();
            }
            file.Write(data, 0, data.Length);
        }

        private static FileStream OpenLog()
        {
            string directory = PrepareDirectory();
            if (!legacyMigrated)
            {
                MigrateLegacyLogs(directory);
                legacyMigrated = true;
            }
            if (logPath != null && File.Exists(logPath))
            {
                CheckLocalFile(logPath);
                return new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
            }
            logPath = AvailableLogPath(directory, DateTime.UtcNow);
            var file = new FileStream(logPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read | FileShare.Delete);
            try
            {
                foreach (string older in LogFiles(directory).Where(path => path != logPath).Skip(RetainedFiles-1))
                {
                    try { CheckLocalFile(older); File.Delete(older); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                }
                return file;
            }
            catch { file.Dispose(); throw; }
        }

        private static string AvailableLogPath(string directory, DateTime time)
        {
            string path;
            do
            {
                path=Path.Combine(directory,LogPrefix+time.ToString(LogTime,CultureInfo.InvariantCulture)+".log");
                time=time.AddMilliseconds(1);
            } while (File.Exists(path) || Directory.Exists(path));
            return path;
        }

        private static IEnumerable<string> LogFiles(string directory) => new DirectoryInfo(directory).EnumerateFiles(LogPrefix+"*.log")
            .Where(file => DatedLog.IsMatch(file.Name) && (file.Attributes&FileAttributes.ReparsePoint)==0)
            .OrderByDescending(file=>file.Name,StringComparer.Ordinal).Select(file=>file.FullName);

        private static void MigrateLegacyLogs(string directory)
        {
            // Older versions kept four structured logs either beside the EXE or in logs.
            foreach (string folder in new[] { NgData.ApplicationDirectory, directory })
                for (int i=0;i<=3;i++)
                {
                    string suffix=i==0?"":"."+i.ToString(CultureInfo.InvariantCulture);
                    string old=Path.Combine(folder,LegacyFileName+suffix);
                    if (!File.Exists(old)) continue;
                    try
                    {
                        CheckLocalFile(old);
                        File.Move(old,AvailableLogPath(directory,File.GetLastWriteTimeUtc(old)));
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        // A locked legacy file must not prevent the current log from starting.
                    }
                }
        }

        private static string PrepareDirectory()
        {
            Directory.CreateDirectory(DirectoryPath);
            CheckLocalFile(DirectoryPath);
            return DirectoryPath;
        }

        internal static void OpenDirectory()
        {
            using (var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PrepareDirectory())
                { UseShellExecute = true })) { }
        }

        // Export the same bounded set as the event viewer. Never include unrelated files or paths.
        internal static byte[] ExportZip()
        {
            Flush();
            using (var buffer = new MemoryStream())
            {
                using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
                {
                    foreach (var path in LogFiles(PrepareDirectory()).Take(RetainedFiles))
                    {
                        try
                        {
                            CheckLocalFile(path);
                            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            {
                                if (input.Length > MaximumFileBytes + 65536) continue;
                                using (var entry = zip.CreateEntry(Path.GetFileName(path)).Open()) input.CopyTo(entry);
                            }
                        }
                        catch (FileNotFoundException) { /* Another process rotated this log. */ }
                    }
                }
                return buffer.ToArray();
            }
        }

        internal static string ReadRecent()
        {
            const int limit = 64 * 1024;
            var chunks = new List<string>();
            int remaining = limit;
            // Read newest first, then display in chronological order across a rotation.
            foreach (string path in LogFiles(PrepareDirectory()).Take(RetainedFiles))
            {
                if (remaining <= 0) break;
                string text=ReadTail(path,remaining);
                chunks.Add(text);
                remaining-=Utf8.GetByteCount(text);
            }
            chunks.Reverse();
            return String.Concat(chunks);
        }

        private static string ReadTail(string path, int bytes)
        {
            CheckLocalFile(path);
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(file, Utf8))
                {
                    if (file.Length > bytes)
                    {
                        file.Seek(-bytes, SeekOrigin.End);
                        reader.ReadLine(); // Skip a partial first record after seeking.
                    }
                    return reader.ReadToEnd();
                }
            }
            catch (FileNotFoundException) { return ""; } // Rotation may briefly leave no file at this name.
        }

        private static void CheckLocalFile(string path)
        {
            if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Log files must stay in the local logs folder.");
        }
    }
}
