using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Newtonsoft.Json;

namespace ETS2_Local_Radio_server
{
    internal static class RadioNowPlaying
    {
        internal const string Path = "/native-radio/v1/now-playing";
        private const int MaxInterval = 256 * 1024;
        private const int MaxOggHeaderBytes = 128 * 1024;
        private static readonly byte[] OpusTags = Encoding.ASCII.GetBytes("OpusTags");
        private static readonly byte[] VorbisComment = { 3, 118, 111, 114, 98, 105, 115 };
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(12);
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(12);
        private static readonly TimeSpan UnavailableCacheDuration = TimeSpan.FromSeconds(4);
        private static readonly SemaphoreSlim Connections = new SemaphoreSlim(4);
        private static readonly Dictionary<string, CacheEntry> Cache = new Dictionary<string, CacheEntry>();
        private static readonly HttpClient Client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
        // Some endpoints fail the default TLS negotiation. Isolate the retry
        // from the player, keep certificate validation and the original deadline.
        private static readonly Lazy<HttpClient> Tls12 = new Lazy<HttpClient>(() => new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            SslProtocols = System.Security.Authentication.SslProtocols.Tls12
        }));
        private static readonly Regex StreamTitle = new Regex(@"(?:^|;)\s*StreamTitle\s*=\s*(?<quote>['""])(?<title>.*?)\k<quote>\s*(?=;|\x00|$)",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
        private static readonly Regex TritonMount = new Regex(@"\A[A-Za-z0-9_-]{1,80}\z", RegexOptions.CultureInvariant);

        private sealed class CacheEntry
        {
            internal Task<string> Title;
            internal DateTime Expires = DateTime.MaxValue;
        }

        internal static async Task HandleAsync(HttpListenerContext context)
        {
            var request = context.Request;
            if (request.HttpMethod != "POST")
            {
                context.Response.StatusCode = 405;
                context.Response.AddHeader("Allow", "POST");
                return;
            }

            // Only a local player page on the NG origin can make an outbound lookup.
            if (!LocalRadioSettingsApi.Local(request) ||
                !String.Equals(request.Headers["Origin"], request.Url.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase) ||
                request.Headers["X-LocalRadio-Now-Playing"] != "1")
            {
                context.Response.StatusCode = 403;
                return;
            }

            if (request.ContentLength64 <= 0 || request.ContentLength64 > 4096)
            {
                context.Response.StatusCode = 400;
                return;
            }

            var body = new byte[(int)request.ContentLength64];
            using (var deadline = new CancellationTokenSource(Timeout))
            {
                try
                {
                    if (!await ReadExactlyAsync(request.InputStream, body, body.Length, deadline.Token).ConfigureAwait(false))
                    {
                        context.Response.StatusCode = 400;
                        return;
                    }
                }
                catch (OperationCanceledException)
                {
                    context.Response.StatusCode = 408;
                    return;
                }
            }

            string title = null;
            if (Uri.TryCreate(Encoding.UTF8.GetString(body), UriKind.Absolute, out var stream) && CanRequest(stream))
                title = await GetTitleAsync(stream).ConfigureAwait(false);

            var reply = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new { title }));
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.ContentLength64 = reply.Length;
            await context.Response.OutputStream.WriteAsync(reply, 0, reply.Length).ConfigureAwait(false);
        }

        private static bool CanRequest(Uri uri)
        {
            return (uri.Scheme == "http" || uri.Scheme == "https") &&
                uri.UserInfo.Length == 0 && !uri.IsLoopback &&
                (uri.IsDefaultPort || (uri.Scheme == "http" && uri.IdnHost == "gemini.shoutca.st" && uri.Port == 8036)) &&
                !uri.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPublicAddress(IPAddress address)
        {
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            var bytes = address.GetAddressBytes();
            if (bytes.Length == 16)
                return (bytes[0] & 0xE0) == 0x20 &&
                    !(bytes[0] == 0x20 && bytes[1] == 0x02) &&
                    !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] <= 0x01);
            return bytes[0] != 0 && bytes[0] != 10 && bytes[0] != 127 && bytes[0] < 224 &&
                !(bytes[0] == 100 && (bytes[1] & 0xC0) == 0x40) &&
                !(bytes[0] == 169 && bytes[1] == 254) &&
                !(bytes[0] == 172 && (bytes[1] & 0xF0) == 16) &&
                !(bytes[0] == 192 && bytes[1] == 168) &&
                !(bytes[0] == 198 && (bytes[1] == 18 || bytes[1] == 19));
        }

        private static Task<string> GetTitleAsync(Uri stream)
        {
            string key = stream.GetLeftPart(UriPartial.Query);
            lock (Cache)
            {
                var now = DateTime.UtcNow;
                if (Cache.TryGetValue(key, out var cached) && now < cached.Expires) return cached.Title;
                foreach (var expired in Cache.Where(pair => now >= pair.Value.Expires).Select(pair => pair.Key).ToArray())
                    Cache.Remove(expired);
                if (Cache.Count >= 128 || !Connections.Wait(0)) return Task.FromResult<string>(null);

                var entry = new CacheEntry();
                Cache.Add(key, entry);
                entry.Title = FetchAndCacheAsync(stream, entry);
                return entry.Title;
            }
        }

        private static async Task<string> FetchAndCacheAsync(Uri stream, CacheEntry entry)
        {
            bool receivedTitle = false, channelFailed = false;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            try
            {
                using (var deadline = new CancellationTokenSource(Timeout))
                {
                    string mount = StreamTheWorldMount(stream);
                    string title = mount == null ? null : await FetchTritonTitleAsync(mount, deadline.Token).ConfigureAwait(false);
                    if (title == null) title = await FetchAsync(stream, deadline.Token).ConfigureAwait(false);
                    receivedTitle = title != null;
                    Log.Record(title == null ? LogEvent.TitleUnavailable : LogEvent.TitleAvailable, detail:StreamDiagnostic.ForUrl(stream.AbsoluteUri));
                    return title;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is IOException ||
                ex is OperationCanceledException || ex is System.Net.Sockets.SocketException ||
                ex is InvalidOperationException || ex is FormatException)
            {
                var failure = Log.NetworkCause(ex);
                channelFailed = failure?.Status == WebExceptionStatus.SecureChannelFailure || failure?.Status == WebExceptionStatus.TrustFailure;
                Log.Record(LogEvent.TitleProbeError, LogLevel.Warning,
                    code: (int?)failure?.Status, error: ex, elapsedMs: timer.ElapsedMilliseconds, detail:StreamDiagnostic.ForUrl(stream.AbsoluteUri));
                return null;
            }
            finally
            {
                lock (Cache) entry.Expires = DateTime.UtcNow +
                    (channelFailed ? TimeSpan.FromMinutes(1) : receivedTitle ? CacheDuration : UnavailableCacheDuration);
                Connections.Release();
            }
        }

        internal static string StreamTheWorldMount(Uri stream)
        {
            // Some catalogues wrap the provider's redirect URL in a relay's u parameter.
            if (stream.AbsolutePath.Equals("/index.php", StringComparison.OrdinalIgnoreCase))
            {
                var target = System.Web.HttpUtility.ParseQueryString(stream.Query)["u"];
                if (!Uri.TryCreate(target, UriKind.Absolute, out stream)) return null;
            }
            if (!CanRequest(stream)) return null;

            const string redirectPath = "/api/livestream-redirect/";
            string mount;
            if (stream.IdnHost.Equals("playerservices.streamtheworld.com", StringComparison.OrdinalIgnoreCase) &&
                stream.AbsolutePath.StartsWith(redirectPath, StringComparison.OrdinalIgnoreCase))
                mount = stream.AbsolutePath.Substring(redirectPath.Length);
            else if (stream.IdnHost.EndsWith(".live.streamtheworld.com", StringComparison.OrdinalIgnoreCase))
                mount = stream.AbsolutePath.Substring(1);
            else return null;

            // _SC is the streaming mount alias. The title feed uses the base mount name.
            if (mount.EndsWith("_SC", StringComparison.OrdinalIgnoreCase)) mount = mount.Substring(0, mount.Length - 3);
            return TritonMount.IsMatch(mount) ? mount.ToUpperInvariant() : null;
        }

        private static async Task<string> FetchTritonTitleAsync(string mount, CancellationToken token)
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                // Allow time for the normal ICY probe when the separate title feed is unavailable.
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    var uri = new Uri("https://np.tritondigital.com/public/nowplaying?eventType=track&numberToFetch=1&mountName=" + mount);
                    using (var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode) return null;
                        string mime = response.Content.Headers.ContentType?.MediaType;
                        if (mime != "text/xml" && mime != "application/xml") return null;
                        using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (deadline.Token.Register(input.Dispose))
                            return ReadTritonTitle(input, mount, DateTimeOffset.UtcNow);
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is IOException ||
                    ex is OperationCanceledException || ex is XmlException || ex is ObjectDisposedException)
                {
                    return null;
                }
            }
        }

        internal static string ReadTritonTitle(Stream input, string mount, DateTimeOffset now)
        {
            using (var reader = XmlReader.Create(input, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16 * 1024 }))
            {
                var root = XDocument.Load(reader).Root;
                if (root?.Name != "nowplaying-info-list") return null;
                var track = root.Elements("nowplaying-info").FirstOrDefault(item =>
                    String.Equals((string)item.Attribute("mountName"), mount, StringComparison.OrdinalIgnoreCase) &&
                    (string)item.Attribute("type") == "track");
                if (track == null) return null;
                string Field(string name) => (string)track.Elements("property").FirstOrDefault(value =>
                    (string)value.Attribute("name") == name);

                // The service can return an old track even while an unrelated programme is on air.
                if (!Int64.TryParse(Field("cue_time_start"), NumberStyles.None, CultureInfo.InvariantCulture, out var start) || start == 0)
                {
                    if (!Int64.TryParse((string)track.Attribute("timestamp"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ||
                        seconds == 0 || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds()) return null;
                    start = seconds * 1000;
                }
                if (!Int64.TryParse(Field("cue_time_duration"), NumberStyles.None, CultureInfo.InvariantCulture, out var duration) || duration == 0)
                    duration = 5 * 60 * 1000;
                long age = now.ToUnixTimeMilliseconds() - start;
                if (age < 0 || age >= duration) return null;

                string title = CleanTitle(Field("cue_title"));
                string artist = CleanTitle(Field("track_artist_name"));
                return title != null && artist != null && !title.Equals(artist, StringComparison.OrdinalIgnoreCase)
                    ? CleanTitle(artist + " – " + title) : title;
            }
        }

        private static async Task<HttpResponseMessage> SendProbeAsync(Uri stream, StreamDiagnostic diagnostic, CancellationToken token)
        {
            for (int attempt=0; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                using (var request = new HttpRequestMessage(HttpMethod.Get, stream))
                {
                    request.Headers.TryAddWithoutValidation("Icy-MetaData", "1");
                    request.Headers.ConnectionClose = true;
                    try
                    {
                        var client = attempt == 0 ? Client : Tls12.Value;
                        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                    }
                    catch (HttpRequestException ex) when (attempt==0 && stream.Scheme=="https" &&
                        Log.NetworkCause(ex)?.Status==WebExceptionStatus.SecureChannelFailure && !token.IsCancellationRequested)
                    {
                        Log.Record(LogEvent.TlsRetry, detail:diagnostic);
                    }
                }
            }
        }

        private static async Task<string> FetchAsync(Uri stream, CancellationToken token)
        {
            var diagnostic=StreamDiagnostic.ForUrl(stream.AbsoluteUri);
            for (int redirects = 0; redirects <= 4 && CanRequest(stream); redirects++)
            {
                var lookup = Dns.GetHostAddressesAsync(stream.IdnHost);
                if (await Task.WhenAny(lookup, Task.Delay(Timeout, token)).ConfigureAwait(false) != lookup)
                {
                    _ = lookup.ContinueWith(faulted => { var ignored = faulted.Exception; },
                        CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                    return null;
                }
                var addresses = await lookup.ConfigureAwait(false);
                if (addresses.Length == 0 || addresses.Any(address => !IsPublicAddress(address))) return null;

                using (var reply = await SendProbeAsync(stream, diagnostic, token).ConfigureAwait(false))
                {
                    int status = (int)reply.StatusCode;
                    if (status >= 300 && status < 400 && reply.Headers.Location != null)
                    {
                        var next = new Uri(stream, reply.Headers.Location);
                        if (stream.Scheme == "https" && next.Scheme != "https") return null;
                        stream = next;
                        continue;
                    }
                    if (!reply.IsSuccessStatusCode)
                    {
                        Log.Record(LogEvent.TitleHttpError, LogLevel.Warning, status: status, detail:diagnostic);
                        return null;
                    }
                    bool icy = reply.Headers.TryGetValues("icy-metaint", out var values) ||
                        reply.Content.Headers.TryGetValues("icy-metaint", out values);
                    int interval = 0;
                    if (icy && (!Int32.TryParse(values.FirstOrDefault(), out interval) || interval <= 0 || interval > MaxInterval)) return null;
                    string mime = reply.Content.Headers.ContentType?.MediaType;
                    bool ogg = String.Equals(mime, "audio/ogg", StringComparison.OrdinalIgnoreCase) ||
                        String.Equals(mime, "application/ogg", StringComparison.OrdinalIgnoreCase);
                    if (!icy && !ogg) return null;
                    using (var input = await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (token.Register(input.Dispose))
                        return icy ? await ReadTitleAsync(input, interval, token).ConfigureAwait(false) :
                            await ReadOggTitleAsync(input, token).ConfigureAwait(false);
                }
            }
            return null;
        }

        internal static async Task<string> ReadTitleAsync(Stream input, int interval, CancellationToken token)
        {
            var buffer = new byte[8192];
            for (int block = 0; block < 3; block++)
            {
                for (int remaining = interval; remaining > 0;)
                {
                    int count = Math.Min(remaining, buffer.Length);
                    if (!await ReadExactlyAsync(input, buffer, count, token).ConfigureAwait(false)) return null;
                    remaining -= count;
                }
                if (!await ReadExactlyAsync(input, buffer, 1, token).ConfigureAwait(false)) return null;
                int length = buffer[0] * 16;
                if (length == 0) continue;
                if (!await ReadExactlyAsync(input, buffer, length, token).ConfigureAwait(false)) return null;

                string metadata;
                try { metadata = StrictUtf8.GetString(buffer, 0, length); }
                catch (DecoderFallbackException) { metadata = Encoding.GetEncoding(1252).GetString(buffer, 0, length); }
                var match = StreamTitle.Match(metadata);
                if (!match.Success) continue;
                // Preserve broadcaster casing and apostrophes, including across multi-line titles.
                var title = CleanTitle(WebUtility.HtmlDecode(match.Groups["title"].Value));
                if (title != null) return title;
            }
            return null;
        }

        private static string CleanTitle(string value)
        {
            if (String.IsNullOrEmpty(value)) return null;
            var text = new string(value.Select(c => Char.IsWhiteSpace(c) ? ' ' : c)
                .Where(c => !Char.IsControl(c)).ToArray());
            var title = String.Join(" ",text.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries));
            if (title.Length == 0 || title == "-") return null;
            return title.Length <= 300 ? title : title.Substring(0, Char.IsHighSurrogate(title[299]) ? 299 : 300);
        }

        internal static async Task<string> ReadOggTitleAsync(Stream input, CancellationToken token)
        {
            var header = new byte[27];
            var lacing = new byte[255];
            var payload = new byte[MaxOggHeaderBytes];
            int packetSize = 0, remaining = MaxOggHeaderBytes;
            // Read only the initial comment packet, including packets split across Ogg pages.
            // Each lookup leaves decoding and programme playback to the actual media player.
            for (int page = 0; page < 24 && remaining >= header.Length; page++)
            {
                if (!await ReadExactlyAsync(input, header, header.Length, token).ConfigureAwait(false) ||
                    header[0] != 'O' || header[1] != 'g' || header[2] != 'g' || header[3] != 'S' || header[4] != 0) return null;
                int segments = header[26];
                remaining -= header.Length + segments;
                if (remaining < 0 || !await ReadExactlyAsync(input, lacing, segments, token).ConfigureAwait(false)) return null;
                for (int index = 0; index < segments; index++)
                {
                    int count = lacing[index];
                    remaining -= count;
                    if (remaining < 0 || !await ReadExactlyAsync(input, payload, count, token, packetSize).ConfigureAwait(false)) return null;
                    packetSize += count;
                    if (count == 255) continue;
                    int commentOffset = StartsWith(payload, packetSize, OpusTags) ? OpusTags.Length :
                        StartsWith(payload, packetSize, VorbisComment) ? VorbisComment.Length : 0;
                    if (commentOffset > 0) return ReadOggComments(payload, packetSize, commentOffset);
                    packetSize = 0;
                }
            }
            return null;
        }

        private static bool StartsWith(byte[] packet, int length, byte[] prefix)
        {
            if (length < prefix.Length) return false;
            for (int index = 0; index < prefix.Length; index++) if (packet[index] != prefix[index]) return false;
            return true;
        }

        private static uint ReadOggLength(byte[] packet, int length, ref int offset)
        {
            if (length - offset < 4) return UInt32.MaxValue;
            uint value = (uint)(packet[offset] | packet[offset+1]<<8 | packet[offset+2]<<16 | packet[offset+3]<<24);
            offset += 4;
            return value;
        }

        private static string ReadOggComments(byte[] packet, int length, int offset)
        {
            uint vendor = ReadOggLength(packet, length, ref offset);
            if (vendor > length-offset) return null;
            offset += (int)vendor;
            uint comments = ReadOggLength(packet, length, ref offset);
            if (comments > (length-offset)/4) return null;
            string artist = null, title = null;
            for (int index = 0; index < comments; index++)
            {
                uint size = ReadOggLength(packet, length, ref offset);
                if (size > length-offset) return null;
                string text = Encoding.UTF8.GetString(packet, offset, (int)size);
                if (text.StartsWith("ARTIST=", StringComparison.OrdinalIgnoreCase)) artist = CleanTitle(text.Substring(7));
                if (text.StartsWith("TITLE=", StringComparison.OrdinalIgnoreCase)) title = CleanTitle(text.Substring(6));
                offset += (int)size;
            }
            return title == null ? null : CleanTitle(artist == null ? title : artist+" – "+title);
        }

        private static async Task<bool> ReadExactlyAsync(Stream input, byte[] buffer, int count, CancellationToken token, int offset = 0)
        {
            int remaining = count;
            while (remaining > 0)
            {
                int read = await input.ReadAsync(buffer, offset, remaining, token).ConfigureAwait(false);
                if (read == 0) return false;
                offset += read;
                remaining -= read;
            }
            return true;
        }
    }
}
