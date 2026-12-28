using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Authentication;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ETS2_Local_Radio_server
{
    internal static class RadioLiveMp3
    {
        internal const string Path = "/native-radio/v1/live-mp3";
        internal const string ScriptPath = Path + ".js";
        private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);
        private static readonly SemaphoreSlim Connections = new SemaphoreSlim(2);
        internal const string ProviderPattern = @"^(?:christmas-high\.rautemusik\.fm|rautemusik\.stream[0-9]{1,3}\.radiohost\.de|ice[0-9]{1,2}\.somafm\.com|(?:fm|wr)[0-9]{2}-ice\.stream\.khz\.se|(?:live1|edge[0-9]{1,2})\.sr\.se|christmasfm\.cdnstream1\.com|relay\.julradio\.se|streams\.weihnachtsmusik\.fm|regiocast\.streamabc\.net|gemini\.shoutca\.st)$";
        private static readonly Regex Providers = new Regex(ProviderPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Lazy<HttpClient> Client = new Lazy<HttpClient>(() => new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            SslProtocols = SslProtocols.Tls12
        }));

        private static readonly Lazy<string> PlayerScript = new Lazy<string>(() =>
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LocalRadioNG.RadioLiveMp3.js"))
            using (var reader = new StreamReader(stream))
                return reader.ReadToEnd();
        });

        internal static string Script => PlayerScript.Value;

        private static bool CanRelay(Uri uri)
        {
            if (uri == null || !uri.IsAbsoluteUri || (uri.Scheme != "http" && uri.Scheme != "https") ||
                uri.HostNameType != UriHostNameType.Dns || uri.UserInfo.Length != 0 || !Providers.IsMatch(uri.IdnHost))
                return false;
            return uri.IsDefaultPort || (uri.Scheme == "http" && uri.IdnHost == "gemini.shoutca.st" && uri.Port == 8036);
        }

        internal static async Task SendAsync(HttpListenerContext context, string url, Func<bool> ownsPlayback)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var current) || !CanRelay(current))
            {
                context.Response.StatusCode = 403;
                return;
            }
            if (!await Connections.WaitAsync(1000).ConfigureAwait(false))
            {
                context.Response.StatusCode = 503;
                return;
            }

            var diagnostic=StreamDiagnostic.ForUrl(url);
            try
            {
                for (int redirect = 0; redirect <= 5 && ownsPlayback(); redirect++)
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Get, current))
                    using (var headers = new CancellationTokenSource(ReadTimeout))
                    {
                        request.Headers.Accept.ParseAdd("audio/mpeg, */*;q=0.1");
                        request.Headers.TryAddWithoutValidation("Icy-MetaData", "0");
                        using (var upstream = await Client.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                            headers.Token).ConfigureAwait(false))
                        {
                            headers.CancelAfter(Timeout.InfiniteTimeSpan);
                            int status = (int)upstream.StatusCode;
                            Log.Record(LogEvent.RelayUpstreamResponse, status >= 400 ? LogLevel.Warning : LogLevel.Info,
                                status: status, player: LogPlayer.WebView2, detail: diagnostic);
                            if (status >= 300 && status < 400 && upstream.Headers.Location != null)
                            {
                                current = new Uri(current, upstream.Headers.Location);
                                if (CanRelay(current)) continue;
                                context.Response.StatusCode = 403;
                                return;
                            }
                            if (!upstream.IsSuccessStatusCode)
                            {
                                context.Response.StatusCode = 502;
                                return;
                            }
                            string mime = upstream.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
                            if (mime != "audio/mpeg" && mime != "audio/mp3" && mime != "audio/x-mpeg" && mime != "audio/mpeg3")
                            {
                                context.Response.StatusCode = 415;
                                return;
                            }
                            if (upstream.Headers.TryGetValues("icy-metaint", out var intervals) &&
                                System.Linq.Enumerable.Any(intervals, value => value.Trim() != "0"))
                            {
                                context.Response.StatusCode = 415;
                                return;
                            }
                            await PipeAsync(context.Response, upstream, ownsPlayback).ConfigureAwait(false);
                            return;
                        }
                    }
                }
                context.Response.StatusCode = 502;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException)
            {
                var failure = ex.GetBaseException();
                Log.Record(LogEvent.RelayError, LogLevel.Warning,
                    code: failure is WebException web ? (int?)web.Status : null, error: failure, detail: diagnostic);
                if (context.Response.ContentType == null) context.Response.StatusCode = 502;
                else context.Response.Abort();
            }
            finally
            {
                Connections.Release();
            }
        }

        private static async Task PipeAsync(HttpListenerResponse response, HttpResponseMessage upstream, Func<bool> ownsPlayback)
        {
            var bytes = new byte[8192];
            long sent = 0;
            using (var input = await upstream.Content.ReadAsStreamAsync().ConfigureAwait(false))
            {
                while (ownsPlayback())
                {
                    using (var timeout = new CancellationTokenSource())
                    {
                        var read = input.ReadAsync(bytes, 0, bytes.Length);
                        if (await Task.WhenAny(read, Task.Delay(ReadTimeout, timeout.Token)).ConfigureAwait(false) != read)
                        {
                            input.Dispose();
                            try { await read.ConfigureAwait(false); }
                            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is OperationCanceledException) { }
                            break;
                        }
                        timeout.Cancel();
                        int count = await read.ConfigureAwait(false);
                        if (count == 0 || !ownsPlayback()) break;
                        if (sent == 0)
                        {
                            response.StatusCode = 200;
                            response.ContentType = "audio/mpeg";
                            response.SendChunked = true;
                        }
                        await response.OutputStream.WriteAsync(bytes, 0, count).ConfigureAwait(false);
                        sent += count;
                    }
                }
            }
            if (sent == 0) response.StatusCode = 502;
        }
    }
}
