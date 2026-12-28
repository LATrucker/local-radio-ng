using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ETS2_Local_Radio_server
{
    // The settings API owns personalization only. The NG player, overlay, controllers
    // and favourites keep their respective stores. No player defaults are emitted.
    internal static class LocalRadioSettingsApi
    {
        private const string Prefix = "/api/settings-manager/";
        private const int MaxBody = 32 * 1024 * 1024;
        private static readonly object Gate = new object();
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly string FileName = NgData.ProgramFilePath("local-radio-user-settings.json");
        private static readonly string[] Games = { "ats", "ets2" };
        private static readonly string[] Lists = { "excludedIds", "blockedCategories", "blockedGenres" };
        private static readonly Regex ProfileKey = new Regex(@"\A[a-zA-Z0-9_-]{1,40}\z");
        private static readonly Dictionary<string, byte[]> Stations = new Dictionary<string, byte[]>();
        private static readonly Dictionary<string, string> Inventory = new Dictionary<string, string>();
        private static DateTime seen;
        private static string activeGame;
        private static JObject cachedDocument;
        private static string cachedRevision;
        private static byte[] previousBytes;

        private static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        internal static bool Local(HttpListenerRequest req)
        {
            var ip = req.RemoteEndPoint.Address;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            string host = req.Url.Host.ToLowerInvariant();
            return IPAddress.IsLoopback(ip) && (host == "127.0.0.1" || host == "localhost" || host == "[::1]");
        }

        private static JObject Parse(byte[] bytes)
        {
            using (var reader = new JsonTextReader(new StringReader(Utf8.GetString(bytes).TrimStart('\uFEFF')))
                { DateParseHandling = DateParseHandling.None, MaxDepth = 48 })
            {
                var obj = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new JsonException("extra_data");
                return obj;
            }
        }

        private static void Send(HttpListenerContext c, int status, object payload)
        {
            byte[] data = payload as byte[] ?? Utf8.GetBytes(JsonConvert.SerializeObject(payload));
            c.Response.StatusCode = status;
            c.Response.ContentType = "application/json; charset=utf-8";
            c.Response.ContentLength64 = data.Length;
            c.Response.OutputStream.Write(data, 0, data.Length);
        }

        private static JObject DefaultGame()
        {
            return new JObject { ["excludedIds"] = new JArray(), ["blockedCategories"] = new JArray(),
                ["blockedGenres"] = new JArray(), ["legacyUnmappedGenres"] = new JObject() };
        }

        private static JObject Defaults()
        {
            // Start new stores in dark mode and keep the profile schema used by earlier releases.
            return new JObject {
                ["schemaVersion"] = 3, ["theme"] = "dark", ["languagePreference"] = "app",
                ["game"] = "ats", ["activeProfileId"] = "default", ["showFavouriteListInPlayer"] = true, ["automaticUpdates"] = true,
                ["profiles"] = new JArray(new JObject { ["id"] = "default", ["name"] = "Standard",
                    ["games"] = new JObject { ["ats"] = DefaultGame(), ["ets2"] = DefaultGame() } })
            };
        }

        private static void Require(bool ok)
        {
            if (!ok) throw new ArgumentException("invalid_settings");
        }

        private static string Text(JToken token, int max)
        {
            Require(token?.Type == JTokenType.String);
            string value = (string)token;
            Require(!String.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(Char.IsControl));
            return value;
        }

        // Whitelist the browser-owned projection. Unknown fields in an existing
        // document are merged back only from disk, never from a client payload.
        private static JObject Project(JObject src)
        {
            Require(src != null && src["schemaVersion"]?.Type == JTokenType.Integer && (int)src["schemaVersion"] == 3);
            var profiles = src["profiles"] as JArray;
            Require(profiles != null && profiles.Count > 0 && profiles.Count <= 30);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var result = new JArray();
            foreach (var token in profiles)
            {
                var p = token as JObject;
                Require(p != null && p["games"] is JObject);
                string id = Text(p["id"], 40);
                Require(ProfileKey.IsMatch(id) && ids.Add(id));
                var games = new JObject();
                foreach (string key in Games)
                {
                    var game = p["games"][key] as JObject;
                    Require(game != null);
                    var next = DefaultGame();
                    foreach (string field in Lists)
                    {
                        if (game[field] == null) continue;
                        var arr = game[field] as JArray;
                        Require(arr != null && arr.Count <= (field == "excludedIds" ? 50000 : 4000));
                        next[field] = new JArray(arr.Select(x => Text(x, 2048)).Distinct(StringComparer.Ordinal));
                    }
                    if (key == "ats")
                    {
                        // Missing fields in older stores mean that all ATS bands remain enabled.
                        var bands = game["blockedBands"] == null ? new JArray() : game["blockedBands"] as JArray;
                        var supported = new[] { "FM", "HD", "WX", "AM" };
                        Require(bands != null && bands.Count <= supported.Length &&
                            bands.All(band => band.Type == JTokenType.String && supported.Contains((string)band)));
                        next["blockedBands"] = new JArray(bands.Values<string>().Distinct(StringComparer.Ordinal));
                    }
                    if (game["legacyUnmappedGenres"] != null)
                    {
                        var old = game["legacyUnmappedGenres"] as JObject;
                        Require(old != null && old.Count <= 4000);
                        foreach (var item in old.Properties()) {
                            Require(item.Value.Type == JTokenType.Boolean);
                            Text(new JValue(item.Name), 2048);
                        }
                        next["legacyUnmappedGenres"] = old.DeepClone();
                    }
                    games[key] = next;
                }
                result.Add(new JObject { ["id"] = id, ["name"] = Text(p["name"], 70).Trim(), ["games"] = games });
            }
            string active = Text(src["activeProfileId"], 40);
            string lang = Text(src["languagePreference"], 12);
            string gameName = Text(src["game"], 4);
            string theme = Text(src["theme"], 5);
            var automaticUpdates = src["automaticUpdates"];
            Require(automaticUpdates == null || automaticUpdates.Type == JTokenType.Boolean);
            var showFavouriteList = src["showFavouriteListInPlayer"];
            Require(showFavouriteList == null || showFavouriteList.Type == JTokenType.Boolean);
            Require(ids.Contains(active) && Games.Contains(gameName) && (theme == "dark" || theme == "light"));
            Require(new[] { "app", "system", "en", "en-GB", "en-US", "de", "fr", "es", "it", "pl" }.Contains(lang));
            // Older settings omit this field. An empty list leaves every reception level enabled.
            var levels = src["blockedReceptionLevels"] == null ? new JArray() : src["blockedReceptionLevels"] as JArray;
            Require(levels != null && levels.Count <= 6 && levels.All(level =>
                level.Type == JTokenType.Integer && int.TryParse(level.ToString(Formatting.None), out var value) &&
                value >= 0 && value <= 5));
            return new JObject { ["schemaVersion"] = 3, ["activeProfileId"] = active, ["languagePreference"] = lang,
                ["game"] = gameName, ["theme"] = theme, ["profiles"] = result,
                ["showFavouriteListInPlayer"] = showFavouriteList == null || (bool)showFavouriteList,
                ["automaticUpdates"] = automaticUpdates == null || (bool)automaticUpdates,
                ["blockedReceptionLevels"] = new JArray(levels.Values<int>().Distinct().OrderBy(level => level)) };
        }

        // A delta is applied only after checking If-Match, on an independent
        // projection. The same field and size checks apply to both write forms.
        private static JObject ApplyChanges(JObject source, JObject body)
        {
            if (body["deltaVersion"] == null) return Project(body);
            Require(body["deltaVersion"].Type == JTokenType.Integer && (int)body["deltaVersion"] == 1);
            var next = Project(source);
            var set = body["set"] as JObject;
            var removed = body["removed"] as JArray;
            var updates = body["profiles"] as JArray;
            Require(set != null && removed != null && updates != null && removed.Count <= 30 && updates.Count <= 30);
            foreach (var item in set.Properties()) {
                Require(new[] { "theme", "game", "languagePreference", "activeProfileId", "blockedReceptionLevels", "showFavouriteListInPlayer", "automaticUpdates" }.Contains(item.Name));
                next[item.Name] = item.Value.DeepClone();
            }
            var profiles = (JArray)next["profiles"];
            var touched = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in removed) {
                var id = Text(item, 40);
                var old = profiles.FirstOrDefault(p => (string)p["id"] == id);
                Require(old != null && touched.Add(id));
                old.Remove();
            }
            foreach (var item in updates) {
                Require(item is JObject && item["games"] is JObject);
                var id = Text(item["id"], 40);
                Require(touched.Add(id));
                var old = profiles.FirstOrDefault(p => (string)p["id"] == id);
                if (old == null) { profiles.Add(item.DeepClone()); continue; }
                if (item["name"] != null) old["name"] = item["name"].DeepClone();
                foreach (var game in ((JObject)item["games"]).Properties()) {
                    Require(Games.Contains(game.Name) && game.Value is JObject);
                    var target = old["games"][game.Name];
                    foreach (var field in ((JObject)game.Value).Properties()) {
                        if (field.Name == "exclusions") {
                            Require(field.Value is JObject && game.Value["excludedIds"] == null);
                            var add = field.Value["add"] as JArray;
                            var remove = field.Value["remove"] as JArray;
                            Require(add != null && remove != null && add.Count <= 50000 && remove.Count <= 50000);
                            target["excludedIds"] = new JArray(target["excludedIds"].Values<string>()
                                .Except(remove.Select(x => Text(x, 2048)), StringComparer.Ordinal)
                                .Union(add.Select(x => Text(x, 2048)), StringComparer.Ordinal));
                        } else {
                            Require(Lists.Contains(field.Name) || field.Name == "legacyUnmappedGenres" ||
                                game.Name == "ats" && field.Name == "blockedBands");
                            target[field.Name] = field.Value.DeepClone();
                        }
                    }
                }
            }
            return Project(next);
        }

        internal static bool AutomaticUpdatesEnabled
        {
            get
            {
                lock (Gate)
                    return (bool?)Read(out _)["personalization"]["automaticUpdates"] != false;
            }
        }

        private static JObject Read(out string revision)
        {
            // Compare the stored bytes before reusing a revision so external edits are picked up.
            if (File.Exists(FileName) && new FileInfo(FileName).Length > MaxBody)
                throw new InvalidDataException("settings_too_large");
            byte[] bytes = File.Exists(FileName) ? File.ReadAllBytes(FileName) : null;
            if (cachedDocument != null && (bytes == null ? previousBytes == null :
                previousBytes != null && bytes.SequenceEqual(previousBytes))) {
                revision = cachedRevision;
                return cachedDocument;
            }
            var doc = bytes == null ? new JObject() : Parse(bytes);
            // Accept both a standalone schema-3 export and the 2.3 server envelope.
            if (doc["personalization"] == null && doc["schemaVersion"] != null)
                doc = new JObject { ["personalization"] = doc };
            if (doc["personalization"] == null) doc["personalization"] = Defaults();
            Project(doc["personalization"] as JObject);
            revision = bytes == null ? "new" : Digest(bytes);
            cachedRevision = revision;
            previousBytes = bytes;
            cachedDocument = doc;
            return doc;
        }

        private static string Commit(JObject document, JObject next)
        {
            // Merge the edited fields into the original document to preserve additional data across upgrades.
            var doc = (JObject)document.DeepClone();
            var existing = (JObject)doc["personalization"];
            var byId = existing["profiles"].OfType<JObject>().ToDictionary(p => (string)p["id"]);
            var merged = new JArray();
            foreach (var profile in next["profiles"].OfType<JObject>()) {
                JObject previous;
                if (byId.TryGetValue((string)profile["id"], out previous)) {
                    previous.Merge(profile, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
                    foreach (var game in Games)
                        previous["games"][game]["legacyUnmappedGenres"] = profile["games"][game]["legacyUnmappedGenres"].DeepClone();
                    merged.Add(previous);
                } else merged.Add(profile.DeepClone());
            }
            foreach (var field in next.Properties())
                if (field.Name != "profiles") existing[field.Name] = field.Value.DeepClone();
            existing["profiles"] = merged;
            byte[] bytes = Utf8.GetBytes(doc.ToString(Formatting.None));
            Require(bytes.Length <= MaxBody);
            string temp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    output.Write(bytes, 0, bytes.Length);
                    output.Flush(true);
                }
                if (File.Exists(FileName)) File.Replace(temp, FileName, FileName + ".bak", true);
                else File.Move(temp, FileName);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
            cachedDocument = null;
            return Digest(bytes);
        }

        private static JObject ReadCatalog(string known, out string revision)
        {
            string file = Path.Combine(NgData.WebDirectory, "lib", "js", "radio-formats.json");
            if (!File.Exists(file)) { revision = "missing"; return null; }
            try {
                // Both the content and its revision refer to one read.
                var bytes = File.ReadAllBytes(file);
                revision = Digest(bytes);
                if (revision == known) return null;
                var result = Parse(bytes);
                Require(result["categories"] is JArray && result["genres"] is JArray);
                return result; // RadioFormats.setCatalog performs domain validation on both clients.
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
                revision = "unreadable";
                return null;
            } catch (Exception ex) when (ex is JsonException || ex is ArgumentException) {
                revision = "invalid";
                return null;
            }
        }

        private static object Route(string op, HttpListenerRequest req, JObject body, out int status)
        {
            status = 200;
            var query = req.QueryString;
            string game = query["game"];
            if (op == "inventory") {
                Require(Games.Contains(game));
                if (body != null) {
                    var rows = body["rows"] as JArray;
                    Require(rows != null && rows.Count > 0 && rows.Count <= 50000);
                    foreach (var row in rows) {
                        Require(row is JObject);
                        Text(row["id"], 2048);
                        Text(row["name"], 1024);
                        Text(row["area"], 1000);
                    }
                    var bytes = Utf8.GetBytes(rows.ToString(Formatting.None));
                    Stations[game] = bytes;
                    Favourites.RecordInventory(game, rows);
                    Inventory[game] = Digest(bytes);
                    return new { revision = Inventory[game] };
                }
                byte[] data;
                if (Stations.TryGetValue(game, out data)) return data;
                status = 404;
                return new { error = "no_inventory" };
            }
            if (body != null) {
                // Reject edits based on an inventory that changed while the settings page was open.
                foreach (var key in Games) {
                    var requested = req.Headers["X-LR-Inventory-" + key];
                    if (requested != null && (!Inventory.ContainsKey(key) || requested != Inventory[key])) {
                        status = 412;
                        return new { error = "inventory_changed" };
                    }
                }
            }
            if (op == "favourites") return body == null ? Favourites.PairSnapshot() : Favourites.SavePair(body);
            if (op == "favourite-files") return body == null ? Favourites.ListFiles() : Favourites.ChangeFile(body);
            string revision;
            var document = Read(out revision);
            // The map only needs the reception mask, never the active profile or station inventory.
            if (op=="reception") return new { blockedReceptionLevels=document["personalization"]["blockedReceptionLevels"]??new JArray() };
            if (op == "player-favourites") {
                var personal = (JObject)document["personalization"];
                bool show = (bool?)personal["showFavouriteListInPlayer"] != false;
                return new { show, simulator = Main.currentGame, library = show ? Favourites.ListFiles() : null };
            }
            if (op == "personalization") {
                if (req.Headers["If-Match"] != "\"" + revision + "\"") {
                    status = 412;
                    return new { error = "revision_conflict" };
                }
                return new { revision = Commit(document, ApplyChanges((JObject)document["personalization"], body)) };
            }
            string catalogRevision;
            var catalog = ReadCatalog(query["catalog"], out catalogRevision);
            bool changed = revision != query["revision"];
            if (op == "runtime") {
                Require(Games.Contains(game));
                activeGame = game;
                seen = DateTime.UtcNow;
                JObject policy = null;
                if (changed) {
                    var personal = Project((JObject)document["personalization"]);
                    var profile = personal["profiles"].First(x => (string)x["id"] == (string)personal["activeProfileId"]);
                    policy = (JObject)profile["games"][game];
                    policy["blockedReceptionLevels"] = personal["blockedReceptionLevels"].DeepClone();
                }
                return new { revision, policy, catalogRevision, catalog, inventory = Inventory.ContainsKey(game) ? Inventory[game] : null };
            }
            var update = NgUpdater.Available;
            bool connected = (DateTime.UtcNow - seen).TotalSeconds < 15;
            return new { version = "2.4", revision, settings = changed ? Project((JObject)document["personalization"]) : null,
                language = Settings.Language, simulator = Main.currentGame, connected,
                update = update == null ? null : new { tag = update.Tag, version = NgUpdater.FormatDisplayVersion(update.Version), url = update.PageUrl },
                player = connected ? activeGame : null, catalogRevision, catalog,
                inventory = new Dictionary<string, string>(Inventory), favourites = Favourites.PollRevision(),
                local = Games.Where(g => File.Exists(Path.Combine(NgData.WebDirectory, "stations",
                    g == "ats" ? "stations-america.js" : "stations-europe.js"))).ToArray() };
        }

        internal static bool Handle(HttpListenerContext c)
        {
            var req = c.Request;
            var path = req.Url.AbsolutePath;
            if (!path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return false;
            string op = path.Substring(Prefix.Length).TrimEnd('/');
            bool engine = op == "runtime" || op == "inventory" && req.HttpMethod == "POST";
            string origin = req.Headers["Origin"];
            bool write = req.HttpMethod == "POST";
            bool same = String.Equals(origin, req.Url.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
            // Only the active playback client may use the engine endpoints from outside loopback.
            bool peer = engine && NativeRadio.IsPlaybackOwner(req.Headers["X-LR-Client"], req.Headers["X-LR-Epoch"]);
            if ((!Local(req) && !peer) || (!String.IsNullOrEmpty(origin) && !same) ||
                req.Headers["Sec-Fetch-Site"] == "cross-site" ||
                (write && (!same || req.Headers["X-LocalRadio-Settings"] != "2.4"))) {
                Send(c, 403, new { error = "local_only" }); return true;
            }
            if (!(write && (op == "personalization" || op == "inventory" || op == "favourites" || op == "favourite-files" || op == "favourite-export" || op == "open-favourites" || op == "open-logs")) &&
                !(req.HttpMethod == "GET" && (op == "bootstrap" || op == "runtime" || op == "inventory" || op == "favourites" || op == "favourite-files" || op == "player-favourites" || op == "reception" || op == "logs-export" || op == "logs"))) {
                Send(c, 405, new { error = "method" }); return true;
            }
            int status;
            object result;
            try {
                NgData.MigrateProgramData();
                JObject body = null;
                if (write) {
                    if (req.ContentLength64 < 0 || req.ContentLength64 > MaxBody) {
                        Send(c, 413, new { error = "too_large" }); return true;
                    }
                    if (!String.Equals((req.ContentType ?? "").Split(';')[0].Trim(), "application/json", StringComparison.OrdinalIgnoreCase)) {
                        Send(c, 415, new { error = "json" }); return true;
                    }
                    using (var buffer = new MemoryStream()) {
                        req.InputStream.CopyTo(buffer);
                        body = Parse(buffer.ToArray());
                    }
                }
                if (op=="logs-export") {
                    var archive=Log.ExportZip();
                    c.Response.ContentType="application/zip";
                    c.Response.Headers["Cache-Control"]="no-store";
                    c.Response.Headers["Content-Disposition"]="attachment; filename=LocalRadioNG-Logs-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".zip";
                    c.Response.ContentLength64=archive.Length;
                    c.Response.OutputStream.Write(archive,0,archive.Length);
                    return true;
                }
                if (op=="logs") {
                    status=200;
                    result=new { text=Log.ReadRecent() };
                }
                else if (op=="open-logs" || op=="open-favourites") {
                    if (op=="open-logs") Log.OpenDirectory(); else Favourites.OpenDirectory();
                    status=200;
                    result=new { opened=true };
                }
                else if (op=="favourite-export") {
                    // The browser downloads the JSON. This process only commits the local library copies.
                    result=Favourites.SaveGenerated(body);
                    status=200;
                }
                else lock (Gate) {
                    if (op != "personalization") result = Route(op, req, body, out status);
                    else {
                        // Other NG instances in the same Windows session may use the same file.
                        using (var mutex = new Mutex(false, @"Local\LocalRadioNG-Settings-" +
                                Digest(Utf8.GetBytes(FileName.ToUpperInvariant())))) {
                            bool acquired = false;
                            try {
                                try { acquired = mutex.WaitOne(5000); }
                                catch (AbandonedMutexException) { acquired = true; }
                                if (!acquired) throw new IOException("settings_busy");
                                result = Route(op, req, body, out status);
                            } finally { if (acquired) mutex.ReleaseMutex(); }
                        }
                    }
                }
            } catch (InvalidOperationException ex) when (ex.Message == "revision_conflict") {
                status = 412; result = new { error = "revision_conflict" };
            } catch (InvalidOperationException ex) when ((op == "favourite-files" || op == "favourite-export") && ex.Message == "file_exists") {
                status = 409; result = new { error = "file_exists" };
            } catch (Exception ex) when (op == "favourite-export" &&
                (ex is UnauthorizedAccessException || ex is IOException && !(ex is InvalidDataException))) {
                Log.Error(LogEvent.SettingsRequestError, ex);
                status = 507; result = new { error = "export_write_failed" };
            } catch (Exception ex) {
                Log.Error(LogEvent.SettingsRequestError, ex);
                status = write && (ex is ArgumentException || ex is JsonException || ex is OverflowException ||
                    (op == "favourite-files" || op == "favourite-export") && ex is InvalidDataException) ? 400 : 503;
                result = new { error = status == 400 ? "invalid_data" : "store_unavailable" };
            }
            Send(c, status, result);
            return true;
        }
    }
}
