using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Windows.Forms;

namespace ETS2_Local_Radio_server
{
    static class Settings
    {
        public static string Language = ETS2_Local_Radio_server.Language.Fallback;
        public static int Port = 8331;
        public static bool Overlay = true;
        internal static OverlayOptions OverlayOptions=new OverlayOptions();
        public static string OverlayKey="",OverlayButton="";
        public static string BestReceptionKey="",BestReceptionButton="";
        public static string SwitchBandKey="";
        private static readonly object SettingsGate=new object();
        // The layout is an ordered list. Merging array entries would retain stale rows and sizes.
        private static readonly JsonMergeSettings OverlayMerge=new JsonMergeSettings { MergeArrayHandling=MergeArrayHandling.Replace };
        internal const string SharedOverlayProfile = "shared";
        private static bool separateOverlayProfiles;
        private static bool localizeEts2Locations=true;
        private static bool localizeStationNames;
        private static readonly Dictionary<string,OverlayOptions> OverlayProfiles=new Dictionary<string,OverlayOptions>();

        internal static bool IsOverlayGame(string game) => game == "ets2" || game == "ats";

        internal static bool SeparateOverlayProfiles
        {
            get { lock (SettingsGate) return separateOverlayProfiles; }
        }

        internal static bool SetSeparateOverlayProfiles(bool separate)
        {
            lock (SettingsGate)
            {
                if (separateOverlayProfiles == separate) return false;
                separateOverlayProfiles = separate;
                return true;
            }
        }

        internal static OverlayOptions OptionsForGame(string game)
        {
            lock (SettingsGate)
            {
                var options=(separateOverlayProfiles && IsOverlayGame(game) && OverlayProfiles.TryGetValue(game,out var saved)
                    ?saved:OverlayOptions).Copy();
                options.LocalizeEts2Locations=localizeEts2Locations;
                options.LocalizeStationNames=localizeStationNames;
                return options;
            }
        }

        internal static void SetEts2LocationLocalization(bool enabled)
        {
            lock(SettingsGate) localizeEts2Locations=enabled;
        }

        internal static void SetStationNameLocalization(bool enabled)
        {
            lock(SettingsGate) localizeStationNames=enabled;
        }

        internal static void SetOverlayOptions(string profile, OverlayOptions value)
        {
            lock(SettingsGate)
            {
                var next = value.Copy();
                next.Validate();
                if (profile == SharedOverlayProfile)
                {
                    OverlayOptions = next;
                    Overlay = next.Mode != "off";
                }
                else if (IsOverlayGame(profile))
                    OverlayProfiles[profile] = next;
            }
        }

        private static void ReadOverlayProfiles(JObject document)
        {
            OverlayProfiles.Clear();
            var settings = document["overlayOptions"] as JObject;
            localizeEts2Locations = settings?["localizeEts2Locations"]?.Type!=JTokenType.Boolean || (bool)settings["localizeEts2Locations"];
            localizeStationNames = settings?["localizeStationNames"]?.Type==JTokenType.Boolean && (bool)settings["localizeStationNames"];
            separateOverlayProfiles = settings?["separateGames"] is JValue mode && mode.Type == JTokenType.Boolean && (bool)mode;
            var profiles = settings?["games"] as JObject;
            foreach (string game in new[] { "ats", "ets2" })
            {
                var saved = profiles?[game] as JObject;
                if (saved == null) continue;
                var merged = OverlayOptions.ToJson();
                // A legacy per-game format placement takes priority over inherited shared rows.
                if (!(saved["informationLayout"] is JArray) && (saved["formatPositions"] is JObject || saved["formatPosition"]?.Type==JTokenType.String))
                    merged.Remove("informationLayout");
                if(saved[ETS2_Local_Radio_server.OverlayOptions.SongTitleSpeedKey]==null &&
                    saved[ETS2_Local_Radio_server.OverlayOptions.LegacySongTitleSpeedKey]?.Type==JTokenType.Integer)
                    merged.Remove(ETS2_Local_Radio_server.OverlayOptions.SongTitleSpeedKey);
                merged.Merge(saved,OverlayMerge);
                OverlayProfiles[game] = ETS2_Local_Radio_server.OverlayOptions.Read(merged, Overlay);
            }
        }

        private static void MergeOverlaySettings(JObject document)
        {
            var options = document["overlayOptions"] as JObject ?? new JObject();
            options.Remove(ETS2_Local_Radio_server.OverlayOptions.LegacySongTitleSpeedKey);
            options.Merge(OverlayOptions.ToJson(),OverlayMerge);
            options["separateGames"] = separateOverlayProfiles;
            options["localizeEts2Locations"] = localizeEts2Locations;
            options["localizeStationNames"] = localizeStationNames;
            var games = options["games"] as JObject ?? new JObject();
            foreach (var profile in OverlayProfiles)
            {
                var saved = games[profile.Key] as JObject ?? new JObject();
                saved.Remove(ETS2_Local_Radio_server.OverlayOptions.LegacySongTitleSpeedKey);
                saved.Merge(profile.Value.ToJson(),OverlayMerge);
                games[profile.Key] = saved;
            }
            options["games"] = games;
            document["overlayOptions"] = options;
            document["overlay"] = Overlay;
        }
        public static string Controller = null;
        internal static ControllerConfiguration Controllers=new ControllerConfiguration();
        public static bool VR = false;

        public static string PreviousKey = "PageUp";
        public static string NextKey = "Next";
        public static string StopKey = "End";
        public static string VolumeUpKey = "Oemplus";
        public static string VolumeDownKey = "OemMinus";
        public static string MakeFavouriteKey = "Pause";
        public static string PreferFavouriteKey = "";
        public static string GoToFavouriteKey = "";

        public static string PreviousButton = "";
        public static string NextButton = "";
        public static string StopButton = "";
        public static string VolumeUpButton = "";
        public static string VolumeDownButton = "";
        public static string MakeFavouriteButton = "";
        public static string GoToFavouriteButton = "";

        public static string Ets2Folder = null;
        public static string AtsFolder = null;

        public static void Load()
        {
            NgData.MigrateProgramData();
            lock(SettingsGate)
            {
                string path=NgData.ProgramFilePath("settings.json");
                if(!File.Exists(path))
                {
                    Language=ETS2_Local_Radio_server.Language.FromSystem(CultureInfo.CurrentUICulture);
                    return;
                }
                var s=JObject.Parse(File.ReadAllText(path));
                string savedLanguage=(string)s["language"];
                Language=String.IsNullOrWhiteSpace(savedLanguage)
                    ?ETS2_Local_Radio_server.Language.FromSystem(CultureInfo.CurrentUICulture):savedLanguage;
                Port=(int?)s["port"]??Port;
                Overlay=(bool?)s["overlay"]??Overlay;Controller=(string)s["controller"]??Controller;VR=(bool?)s["vr"]??VR;
                OverlayOptions=ETS2_Local_Radio_server.OverlayOptions.Read(s["overlayOptions"],Overlay);Overlay=OverlayOptions.Mode!="off";ReadOverlayProfiles(s);
                NativeRadio.ReadOptions(s["nativeRadio"]);
                var keys=s["keys"] as JObject??new JObject();var buttons=s["buttons"] as JObject??new JObject();var folders=s["folders"] as JObject??new JObject();
                PreviousKey=(string)keys["previous"]??PreviousKey;
                NextKey=(string)keys["next"]??NextKey;
                StopKey=(string)keys["stop"]??StopKey;
                VolumeUpKey=(string)keys["volumeUp"]??VolumeUpKey;
                VolumeDownKey=(string)keys["volumeDown"]??VolumeDownKey;
                MakeFavouriteKey=(string)keys["makeFavourite"]??MakeFavouriteKey;
                PreferFavouriteKey=(string)keys["preferFavourite"]??PreferFavouriteKey;
                GoToFavouriteKey=(string)keys["goToFavourite"]??GoToFavouriteKey;
                BestReceptionKey=(string)keys["bestReception"]??BestReceptionKey;
                SwitchBandKey=(string)keys["switchBand"]??SwitchBandKey;
                OverlayKey=(string)keys["overlay"]??OverlayKey;
                PreviousButton=(string)buttons["previous"]??PreviousButton;
                NextButton=(string)buttons["next"]??NextButton;
                StopButton=(string)buttons["stop"]??StopButton;
                VolumeUpButton=(string)buttons["volumeUp"]??VolumeUpButton;
                VolumeDownButton=(string)buttons["volumeDown"]??VolumeDownButton;
                MakeFavouriteButton=(string)buttons["makeFavourite"]??MakeFavouriteButton;
                GoToFavouriteButton=(string)buttons["goToFavourite"]??GoToFavouriteButton;
                BestReceptionButton=(string)buttons["bestReception"]??BestReceptionButton;
                OverlayButton=(string)buttons["overlay"]??OverlayButton;
                Controllers=ControllerConfiguration.Read(s["controllers"],Controller,new Dictionary<string,string> {
                    {"next",NextButton},{"previous",PreviousButton},{"stop",StopButton},{"volumeUp",VolumeUpButton},{"volumeDown",VolumeDownButton},{"makeFavourite",MakeFavouriteButton},{"goToFavourite",GoToFavouriteButton},{"bestReception",BestReceptionButton},{"overlay",OverlayButton}});
                Ets2Folder=(string)folders["ets2"]??Ets2Folder;AtsFolder=(string)folders["ats"]??AtsFolder;
            }
        }
        public static void Save()
        {
            lock(SettingsGate)
            {
                string path=NgData.ProgramFilePath("settings.json");
                // Merge into the existing document; retain settings owned by other components.
                var s=File.Exists(path)?JObject.Parse(File.ReadAllText(path)):new JObject();
                s["language"]=Language;s["port"]=Port;s["overlay"]=Overlay;s["controller"]=Controller;s["vr"]=VR;
                MergeOverlaySettings(s);
                var keys=s["keys"] as JObject??new JObject();var buttons=s["buttons"] as JObject??new JObject();var folders=s["folders"] as JObject??new JObject();
                keys["previous"]=PreviousKey;
                keys["next"]=NextKey;
                keys["stop"]=StopKey;
                keys["volumeUp"]=VolumeUpKey;
                keys["volumeDown"]=VolumeDownKey;
                keys["makeFavourite"]=MakeFavouriteKey;
                keys["preferFavourite"]=PreferFavouriteKey;
                keys["goToFavourite"]=GoToFavouriteKey;
                keys["bestReception"]=BestReceptionKey;
                keys["switchBand"]=SwitchBandKey;
                keys["overlay"]=OverlayKey;
                buttons["previous"]=PreviousButton;
                buttons["next"]=NextButton;
                buttons["stop"]=StopButton;
                buttons["volumeUp"]=VolumeUpButton;
                buttons["volumeDown"]=VolumeDownButton;
                buttons["makeFavourite"]=MakeFavouriteButton;
                buttons["goToFavourite"]=GoToFavouriteButton;
                buttons["bestReception"]=BestReceptionButton;
                buttons["overlay"]=OverlayButton;
                folders["ets2"]=Ets2Folder;folders["ats"]=AtsFolder;s["keys"]=keys;s["buttons"]=buttons;s["folders"]=folders;
                s["controllers"]=Controllers.ToJson();s["nativeRadio"]=NativeRadio.Options();
                WriteDocument(path,s);
                Log.Record(LogEvent.SettingsSaved);
            }
        }
        // Persist only live overlay appearance; binding/controller drafts are
        // independent. Merge unknown fields and use the shared atomic writer.
        internal static void SaveOverlayOptions()
        {
            lock(SettingsGate)
            {
                string path=NgData.ProgramFilePath("settings.json");
                var s=File.Exists(path)?JObject.Parse(File.ReadAllText(path)):new JObject();
                MergeOverlaySettings(s);
                WriteDocument(path,s);
                Log.Record(LogEvent.OverlaySettingsSaved);
            }
        }
        // Window size is immediate UI state. Persist only this field, not unsaved
        // overlay/controller drafts or the playback owner's other preferences.
        internal static void SaveNativeWindow(JObject value)
        {
            lock(SettingsGate)
            {
                string path=NgData.ProgramFilePath("settings.json");
                var s=File.Exists(path)?JObject.Parse(File.ReadAllText(path)):new JObject();
                var native=s["nativeRadio"] as JObject??new JObject();
                var window=native["window"] as JObject??new JObject();window.Merge(value);
                native["window"]=window;s["nativeRadio"]=native;
                WriteDocument(path,s);NativeRadio.RememberWindow(value);
                Log.Record(LogEvent.SettingsSaved);
            }
        }
        internal static void ImportLegacyBindings(string sourcePath)
        {
            lock (SettingsGate)
            {
                string target = NgData.ProgramFilePath("settings.json");
                if (String.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Local Radio settings source and target are identical.");

                var source = JObject.Parse(File.ReadAllText(sourcePath));
                var sourceKeys = source["keys"] as JObject ?? new JObject();

                var settings = File.Exists(target) ? JObject.Parse(File.ReadAllText(target)) : new JObject();
                var keys = settings["keys"] as JObject ?? new JObject();
                bool changed = false;
                foreach (string name in ControllerConfiguration.Actions)
                {
                    if (sourceKeys[name]?.Type != JTokenType.String) continue;
                    string value = ((string)sourceKeys[name]).Trim();
                    if (value.Length > 0)
                    {
                        if (value.Length > 64 || !RadioKeyBinding.TryParse(value, out Keys key)) continue;
                        value = RadioKeyBinding.Format(key);
                    }
                    if (keys[name]?.Type == JTokenType.String && (string)keys[name] == value) continue;
                    keys[name] = value;
                    changed = true;
                }
                if (changed) settings["keys"] = keys;
                changed |= ImportControllerBindings(source,settings);
                if (!changed) return;

                string backup = NgData.ProgramFilePath("settings.json.before-local-radio-keys.bak");
                WriteDocument(target, settings, File.Exists(backup) ? null : backup);
            }
        }

        private static Dictionary<string,string> LegacyButtons(JObject settings)
        {
            var result=new Dictionary<string,string>();
            foreach (string action in ControllerConfiguration.Actions)
            {
                var token=(settings["buttons"] as JObject)?[action];
                if (token?.Type!=JTokenType.String && token?.Type!=JTokenType.Integer) continue;
                string value=token.ToString().Trim();
                if (value.Length==0 || Int32.TryParse(value,out int button) && button>=0) result[action]=value;
            }
            return result;
        }

        private static bool ImportControllerBindings(JObject source,JObject settings)
        {
            var modern=source["controllers"] as JObject;
            string legacyName=source["controller"]?.Type==JTokenType.String?(string)source["controller"]:null;
            var incomingButtons=LegacyButtons(source);
            if (modern==null && String.IsNullOrWhiteSpace(legacyName) && incomingButtons.Count==0) return false;
            var previous=settings.DeepClone();
            var currentButtons=LegacyButtons(settings);
            var controller=ControllerConfiguration.Read(settings["controllers"],(string)settings["controller"],currentButtons);
            var incoming=ControllerConfiguration.Read(modern,legacyName,incomingButtons);

            // Legacy DirectInput bindings retain the device name for normal resolution on first connection.
            // Reuse a unique saved device with that name if this installation already knows its ID.
            if (modern==null && incoming.Devices.Count==1 && !String.IsNullOrWhiteSpace(legacyName))
            {
                var known=controller.Devices.Values.Where(d=>d.Name==legacyName && !d.Id.StartsWith("legacy:",StringComparison.Ordinal)).ToArray();
                if (known.Length==1) incoming.Remap(incoming.Devices.Keys.First(),known[0]);
            }
            foreach (var device in incoming.Devices)
                if (!controller.Devices.ContainsKey(device.Key)) controller.Devices.Add(device.Key,device.Value);
            controller.Selected.UnionWith(incoming.Selected);
            foreach (string action in ControllerConfiguration.Actions)
            {
                if (incoming.Bindings.TryGetValue(action,out ControllerBinding binding)) controller.Bindings[action]=binding;
                else if (modern!=null ? (modern["bindings"] as JObject)?[action]?.Type==JTokenType.Null :
                    incomingButtons.TryGetValue(action,out string value) && value.Length==0) controller.Bindings.Remove(action);
            }
            if (!String.IsNullOrWhiteSpace(legacyName)) settings["controller"]=legacyName;
            if (incomingButtons.Count!=0)
            {
                var buttons=settings["buttons"] as JObject??new JObject();
                foreach (var pair in incomingButtons) buttons[pair.Key]=pair.Value;
                settings["buttons"]=buttons;
            }
            settings["controllers"]=controller.ToJson();
            return !JToken.DeepEquals(previous,settings);
        }

        private static void WriteDocument(string path, JObject document, string backup = null)
        {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(temp,document.ToString(),new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(temp,path,backup);else File.Move(temp,path);
            }
            finally {if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
