using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ETS2_Local_Radio_server
{
    // One library per simulator. Only the legacy export flattens the game dimension.
    public static partial class Favourites
    {
        private static readonly string[] Games = { "ats", "ets2" };
        private const string Legacy410BackupStem = "favourites_4.1.0";
        private static string Game(string value)
        {
            if (!Games.Contains(value)) throw new ArgumentException("invalid_game");
            return value;
        }
        private static string PlaybackGame => Main.currentGame == "ets2" ? "ets2" : "ats";
        private static string Original(string game) => "favourites_" + Game(game) + ".json";
        private static string Pointer(string game, bool startup = false) =>
            Path.Combine(ListsDirectory, "favourites-" + (startup ? "default-" : "active-") + Game(game) + ".txt");
        private static string FileGame(string name) => Games.FirstOrDefault(g =>
            name != null && name.EndsWith("_" + g + ".json", StringComparison.OrdinalIgnoreCase));
        private static string Selected(string game, bool startup = false)
        {
            string name = ReadSelection(Pointer(game, startup));
            return FileGame(name) == game ? name : Original(game);
        }
        private static string ScopedName(string name, string game, int number = 1, bool fromTitle = false)
        {
            if (!NamedList(name)) throw new ArgumentException("invalid_name");
            string stem = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            string previous = fromTitle ? null : FileGame(name);
            if (previous != null) stem = stem.Substring(0, stem.Length - previous.Length - 1);
            if (stem.Length > 100) stem = stem.Substring(0, 100);
            if (stem.Length > 0 && Char.IsHighSurrogate(stem[stem.Length - 1])) stem = stem.Substring(0, stem.Length - 1);
            string result = stem + (number > 1 ? "_" + number : "") + "_" + Game(game) + ".json";
            if (!NamedList(result) || result == Original(game)) throw new ArgumentException("reserved_filename");
            return result;
        }

        // Setup must also work offline. The bundled index contains area IDs and only
        // the names needed for areas shared by both games. Runtime inventories can
        // add new regions and locally configured stations without changing the index.
        private static readonly Lazy<JObject> AreaIndex = new Lazy<JObject>(() =>
            ParseObject(File.ReadAllText(Path.Combine(NgData.WebDirectory, "lib", "js", "favourite-areas.json"))));
        private static readonly Dictionary<string, ILookup<string, string>> LiveAreas =
            new Dictionary<string, ILookup<string, string>>();
        internal static void RecordInventory(string game, JArray rows)
        {
            var index = rows.ToLookup(row => (string)row["area"], row => (string)row["name"]);
            lock (Gate) LiveAreas[Game(game)] = index;
        }

        private static JObject Split(JObject source, string fallback, string knownGame = null, JObject hints = null)
        {
            var parts = new JObject();
            foreach (string game in Games)
            {
                var part = new JObject();
                foreach (var p in source.Properties().Where(p => p.Name.StartsWith("_") && p.Name != PreferredProperty))
                    part[p.Name] = p.Value.DeepClone();
                if (part[TitleProperty] == null && ListTitle(source["listName"]) != null)
                    ApplyListTitle(part, source["listName"]);
                parts[game] = part;
            }
            foreach (var area in source.Properties())
            {
                string key = area.Name;
                if (key.StartsWith("_") || key.Equals("listName", StringComparison.OrdinalIgnoreCase)) continue;
                var names = Names(area.Value);
                var byGame = Games.ToDictionary(g => g, g => new List<string>());
                foreach (string name in names)
                {
                    // A legacy key may describe stations in both games. Exact membership
                    // wins, followed by area membership. Preserve unknown names for review.
                    string[] matches = Games.Where(g =>
                        LiveAreas.ContainsKey(g) && LiveAreas[g][key].Contains(name) ||
                        (AreaIndex.Value[g][key] as JArray)?.Values<string>().Contains(name) == true).ToArray();
                    if (matches.Length == 0) matches = Games.Where(g =>
                        LiveAreas.ContainsKey(g) && LiveAreas[g].Contains(key) || AreaIndex.Value[g][key] != null).ToArray();
                    var hint = hints?[key]?[name] as JArray;
                    if (hint != null && hint.HasValues) matches = hint.Values<string>().Select(Game).Distinct().ToArray();
                    if (knownGame != null) matches = new[] { Game(knownGame) };
                    if (matches.Length == 0) matches = new[] { Game(fallback) };
                    foreach (string g in matches) byGame[g].Add(name);
                }
                foreach (var group in byGame.Where(p => p.Value.Count > 0))
                {
                    var part = (JObject)parts[group.Key];
                    part[key] = group.Value.Count == 1 ? (JToken)new JValue(group.Value[0]) : new JArray(group.Value);
                    var preferred = (source[PreferredProperty] as JObject)?[key];
                    if (preferred?.Type == JTokenType.String && group.Value.Contains((string)preferred))
                        SetPreferred(part, key, (string)preferred);
                }
            }
            return parts;
        }
        private static bool HasStations(JObject data) => data.Properties().Any(p =>
            !p.Name.StartsWith("_") && !p.Name.Equals("listName", StringComparison.OrdinalIgnoreCase) && Names(p.Value).Count > 0);

        // Roll back a completed first write if a paired edit fails on the second file.
        private static void CommitPair(Dictionary<string, JObject> changes, Action complete = null)
        {
            var previous = new Dictionary<string, byte[]>();
            try
            {
                foreach (var pair in changes)
                {
                    string path = ListPath(pair.Key);
                    var before = File.Exists(path) ? ReadBytes(path) : null;
                    Write(pair.Value, pair.Key);
                    previous.Add(path, before);
                }
                complete?.Invoke();
            }
            catch
            {
                foreach (var pair in previous)
                    if (pair.Value == null) File.Delete(pair.Key); else WriteAtomic(pair.Key, pair.Value);
                throw;
            }
        }

        private static int ImportParts(JObject parts, bool originals, Action complete = null)
        {
            var changes = new Dictionary<string, JObject>();
            int added = 0;
            foreach (string g in Games)
            {
                var incoming = (JObject)parts[g];
                string file = originals ? Original(g) : Selected(g);
                var data = Read(file);
                bool empty = !HasStations(data);
                int count = MergeImported(data, incoming);
                if (count == 0) continue;
                if (empty)
                    foreach (var field in incoming.Properties().Where(p => p.Name.StartsWith("_") && p.Name != TitleProperty))
                        data[field.Name] = field.Value.DeepClone();
                changes[file] = data;
                added += count;
            }
            CommitPair(changes, complete);
            return added;
        }

        private static bool Legacy410ArchiveName(string name) =>
            System.Text.RegularExpressions.Regex.IsMatch(name, @"^favourites_4\.1\.0(?:_[0-9]+)?\.bak\.json$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private static string Legacy410Archive(int number, bool local) =>
            Legacy410BackupStem + (number > 1 ? "_" + number : "") + (local ? ".json.bak" : ".bak.json");

        private static int ImportLegacy410(byte[] bytes, JObject data, string fallback, JObject hints = null, string sourceName = null)
        {
            return ImportParts(Split(data, fallback, hints: hints), true, () => ArchiveLegacy410(bytes, sourceName));
        }

        private static void ArchiveLegacy410(byte[] bytes, string sourceName)
        {
            string localSource = null;
            // The browser supplies the file name only. Match its contents against files in this installation.
            if (ValidListName(sourceName) && !Legacy410ArchiveName(sourceName))
            {
                localSource = new[] { ListPath(sourceName), Path.Combine(NgData.ApplicationDirectory, sourceName) }
                    .FirstOrDefault(path => File.Exists(path) && !IsLink(path) &&
                        new FileInfo(path).Length == bytes.Length && ReadBytes(path).SequenceEqual(bytes));
            }
            int number = 1;
            while (true)
            {
                string path = ListPath(Legacy410Archive(number++, localSource != null));
                if (!File.Exists(path) && !Directory.Exists(path))
                {
                    if (localSource == null) WriteAtomic(path, bytes, replaceExisting: false);
                    else File.Move(localSource, path);
                    return;
                }
                // Repeated uploads reuse the same copy. Separate originals can be archived independently.
                if (localSource == null && File.Exists(path) && !IsLink(path) &&
                    new FileInfo(path).Length == bytes.Length && ReadBytes(path).SequenceEqual(bytes)) return;
            }
        }

        // Called by setup, portable startup and the 4.1.0 import command.
        // Never retire a combined file until its replacement has been committed.
        internal static void PrepareLibraries()
        {
            Locked(() =>
            {
                VerifyWritableListDirectory();
                foreach (string game in Games)
                    if (!File.Exists(ListPath(Original(game))))
                        WriteAtomic(ListPath(Original(game)), Encoding.UTF8.GetBytes("{}\n"), false);
                var active = ReadSelection(SelectionPath);
                var startup = ReadSelection(DefaultSelectionPath);
                foreach (string path in Directory.GetFiles(ListsDirectory, "*.json").OrderBy(p => p))
                {
                    string file = Path.GetFileName(path);
                    bool original = CombinedOriginal(file);
                    if (IsLink(path) || FileGame(file) != null || !original && !NamedList(file)) continue;
                    try
                    {
                        var bytes = ReadBytes(path);
                        var data = ParseStore(bytes, true, out bool legacy410);
                        if (original && legacy410)
                        {
                            ImportLegacy410(bytes, data, "ats", sourceName: file);
                            continue;
                        }
                        var parts = Split(data, "ats");
                        if (original)
                        {
                            if (file == StoreName) EnsureUpgradeBackup();
                            ImportParts(parts, true);
                        }
                        else
                        {
                            foreach (string game in Games)
                            {
                                var part = (JObject)parts[game];
                                if (!HasStations(part) && (game != "ats" || HasStations(data))) continue;
                                int number = 1;
                                string target;
                                do { target = ScopedName(file, game, number++); }
                                while (File.Exists(ListPath(target)) && !JToken.DeepEquals(Read(target), part));
                                if (!File.Exists(ListPath(target))) CreateNamedList(target, Encoding.UTF8.GetBytes(Serialize(part)));
                                if (file == startup) WriteSelection(Pointer(game, true), target);
                                if (file == active) WriteSelection(Pointer(game), target);
                            }
                        }
                        string backup = path + ".before-split.bak";
                        if (File.Exists(backup)) backup = path + "." + Guid.NewGuid().ToString("N") + ".bak";
                        File.Move(path, backup);
                    }
                    catch (Exception ex) when (ex is JsonException || ex is InvalidDataException ||
                        ex is ArgumentException || ex is DecoderFallbackException)
                    {
                        // A damaged or unrelated document stays untouched and cannot block the other lists.
                        Log.Error(LogEvent.FavouritesImportError, ex);
                    }
                }
                return true;
            });
        }

        private static string PairRevision(string ats, string ets2) => Hash(Encoding.UTF8.GetBytes(ats + ":" + ets2));
        internal static JObject PairSnapshot()
        {
            return Locked(() =>
            {
                var ats = ReadSnapshot(Selected("ats"));
                var ets = ReadSnapshot(Selected("ets2"));
                return new JObject {
                    ["games"] = new JObject { ["ats"] = ats, ["ets2"] = ets },
                    ["revision"] = PairRevision((string)ats["revision"], (string)ets["revision"])
                };
            });
        }

        internal static JObject SavePair(JObject request)
        {
            return Locked(() =>
            {
                var batches = request["games"] as JObject;
                if (batches == null || !batches.HasValues) throw new ArgumentException("invalid_batch");
                var current = PairSnapshot();
                if ((string)request["revision"] != (string)current["revision"]) throw new InvalidOperationException("revision_conflict");
                var changes = new Dictionary<string, JObject>();
                foreach (var item in batches.Properties())
                {
                    string game = Game(item.Name);
                    var update = item.Value as JObject;
                    if (update == null) throw new ArgumentException("invalid_batch");
                    string file = Selected(game);
                    update["revision"] = current["games"][game]["revision"];
                    changes[file] = ApplyBatch(update, file);
                }
                CommitPair(changes);
                return PairSnapshot();
            });
        }

        // Empty lists use the same schema as generated lists, but have no station keys.
        // Validate the entire selection before creating either file.
        private static object CreateEmptyLists(JObject request)
        {
            var games = request["games"] as JArray;
            var title = ListTitle(request["title"]);
            if (games == null || !games.HasValues || games.Count > Games.Length || title == null)
                throw new ArgumentException("invalid_selection");
            var payload = new Dictionary<string, byte[]>();
            foreach (var item in games)
            {
                var game = Game((string)item);
                var document = new JObject { [TitleProperty] = title };
                payload.Add(game, Encoding.UTF8.GetBytes(Serialize(document)));
            }
            return CreateLibraryFiles(request, payload, false);
        }

        // A missing game's empty companion must be explicitly requested. Do not
        // infer it from the selected tab or from a station's geographic region.
        internal static object SaveGenerated(JObject request)
        {
            var documents = request["documents"] as JObject;
            if ((string)request["action"] != "export-list" || documents == null || !documents.HasValues)
                throw new ArgumentException("invalid_export");
            var payload = new Dictionary<string, byte[]>();
            string title = null;
            foreach (var item in documents.Properties())
            {
                var data = ParseStore(Encoding.UTF8.GetBytes(item.Value.ToString(Formatting.None)));
                string current = ListTitle(data[TitleProperty]);
                if (!HasStations(data) || current == null || (title != null && current != title))
                    throw new ArgumentException("invalid_export");
                title = current;
                payload.Add(Game(item.Name), Encoding.UTF8.GetBytes(Serialize(data)));
            }
            if (request["emptyGame"] != null)
            {
                string companion = Game((string)request["emptyGame"]);
                var empty = new JObject { [TitleProperty] = title };
                payload.Add(companion, Encoding.UTF8.GetBytes(Serialize(empty)));
            }
            return CreateLibraryFiles(request, payload, true);
        }

        // Lock across name allocation, writes and activation. An export that needs a
        // numeric suffix must use the same suffix for both games. Never change defaults.
        private static object CreateLibraryFiles(JObject request, Dictionary<string, byte[]> payload, bool numberDuplicates)
        {
            string name = (string)request["name"];
            if (!NamedList(name) || payload.Values.Sum(bytes => bytes.Length) > MaxStoreBytes)
                throw new ArgumentException("invalid_export");
            return Locked<object>(() =>
            {
                VerifyWritableListDirectory();
                if (request["revision"] != null && (string)request["revision"] != CurrentRevision())
                    throw new InvalidOperationException("revision_conflict");
                var occupied = new HashSet<string>(Directory.EnumerateFileSystemEntries(ListsDirectory)
                    .Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
                int number = 1;
                Dictionary<string,string> targets;
                while (true)
                {
                    targets = payload.Keys.ToDictionary(g => g, g => ScopedName(name, g, number, fromTitle:true));
                    if (!targets.Values.Any(occupied.Contains)) break;
                    if (!numberDuplicates) throw new InvalidOperationException("file_exists");
                    number++;
                }
                var previous = payload.Keys.ToDictionary(g => g, g => Selected(g));
                var created = new List<string>();
                try
                {
                    foreach (var target in targets)
                    {
                        CreateNamedList(target.Value, payload[target.Key]);
                        created.Add(ListPath(target.Value));
                    }
                    foreach (var target in targets) WriteSelection(Pointer(target.Key), target.Value);
                }
                catch
                {
                    foreach (var item in previous)
                        if (Selected(item.Key) != item.Value) WriteSelection(Pointer(item.Key), item.Value);
                    foreach (string path in created) File.Delete(path);
                    throw;
                }
                nextPoll = DateTime.MinValue;
                return new { saved = true, active = true, files = targets };
            });
        }
    }
}
