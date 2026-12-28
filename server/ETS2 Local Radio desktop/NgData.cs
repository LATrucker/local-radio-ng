using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace ETS2_Local_Radio_server
{
    internal static class NgData
    {
        internal static readonly string ApplicationDirectory = AppDomain.CurrentDomain.BaseDirectory;
        internal static readonly string WebDirectory = Path.Combine(ApplicationDirectory, "web");
        internal static readonly string LanguagesDirectory = Path.Combine(WebDirectory, "lang");
        private static readonly string DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Local Radio NG");
        private static readonly object MigrationGate = new object();
        private static bool migrated;

        private const string MigrationMarker = ".ng-profile-migrated";
        private static readonly Regex SettingsFiles = new Regex(
            @"^(?:settings|overlay-settings|local-radio-user-settings)\.json(?:\..*\.bak|\.bak)?$", RegexOptions.IgnoreCase);
        private static readonly Regex FavouritesFiles = new Regex(
            @"^favou?rites(?:[_. -].*)?\.json(?:\..*\.bak|\.bak)?$|^favourites-(?:active|default)\.txt$", RegexOptions.IgnoreCase);
        private static readonly string[] ProfileDataFiles =
        {
            "settings.json", "overlay-settings.json", "favourites.json", "favorites.json", "favourites-imports.json",
            "local-radio-user-settings.json", "local-radio-user-settings.json.bak",
            "favorites.json.bak", "favourites.json.before-multi.bak", "favourites.json.before-server-update.bak"
        };

        // The data files follow the installation, independently of the process's working directory.
        internal static string ProgramFilePath(string name)
        {
            string folder = SettingsFiles.IsMatch(name) ? "settings" : FavouritesFiles.IsMatch(name) ? "favourites" : "";
            return Path.Combine(ApplicationDirectory, folder, name);
        }

        internal static string FilePath(string name)
        {
            Directory.CreateDirectory(DataDirectory);
            return Path.Combine(DataDirectory, name);
        }

        internal static void MigrateProgramData()
        {
            lock (MigrationGate)
            {
                if (migrated) return;
                string key;
                using (var hash = System.Security.Cryptography.SHA256.Create())
                    key = Convert.ToBase64String(hash.ComputeHash(
                        System.Text.Encoding.UTF8.GetBytes(ApplicationDirectory.ToUpperInvariant()))).Replace('/', '_');
                using (var mutex = new Mutex(false, "LocalRadioData_" + key))
                {
                    bool acquired = false;
                    try
                    {
                        try { acquired = mutex.WaitOne(15000); }
                        catch (AbandonedMutexException) { acquired = true; }
                        if (!acquired) throw new IOException("program_data_busy");
                        foreach (var name in new[] { "settings", "favourites" })
                        {
                            string path = ProgramFilePath(name);
                            Directory.CreateDirectory(path);
                            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                                throw new IOException("invalid_program_data_directory");
                        }

                        // Move older portable files without replacing a newer copy. If both exist, keep both.
                        foreach (var source in Directory.EnumerateFiles(ApplicationDirectory))
                        {
                            string name = Path.GetFileName(source);
                            string target = ProgramFilePath(name);
                            if (String.Equals(source, target, StringComparison.OrdinalIgnoreCase) ||
                                (File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) continue;
                            if (File.Exists(target) || Directory.Exists(target))
                                target = AvailableRecoveryPath(target, FavouritesFiles.IsMatch(name) &&
                                    name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && name != "favourites-imports.json");
                            File.Move(source, target);
                        }
                        CopyPerUserData();
                        CleanSupersededFiles();
                        OverlayDesign.MigrateDiskLogoCache();
                        migrated = true;
                        Log.Record(LogEvent.DataReady);
                    }
                    finally { if (acquired) mutex.ReleaseMutex(); }
                }
            }
        }

        private static void CleanSupersededFiles()
        {
            // These are older generated or bundled files. Never sweep user stations, settings or backups.
            foreach (string name in new[] {"Error log.txt","Microsoft.Web.WebView2.Wpf.dll",
                "Microsoft.Web.WebView2.Wpf.xml","Microsoft.Web.WebView2.Core.xml","Microsoft.Web.WebView2.WinForms.xml"})
                RemoveObsoleteFile(Path.Combine(ApplicationDirectory,name));

            string lib=Path.Combine(WebDirectory,"lib"),scripts=Path.Combine(lib,"js");
            if (new[] {WebDirectory,lib,scripts}.All(path=>Directory.Exists(path) &&
                (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0) && File.Exists(Path.Combine(scripts,"jquery.js")))
                RemoveObsoleteFile(Path.Combine(scripts,"jquery-3.1.1.js"));

            // Older installations can retain image files after the player has stopped using them.
            string images = Path.Combine(lib, "img");
            if (new[] { WebDirectory, lib, images }.All(path => Directory.Exists(path) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0))
            {
                foreach (string name in new[] { "koenvh.png", "loading.gif", "logo.svg", "logo-nav.svg", "star.png", "volume-button.png" })
                    RemoveObsoleteFile(Path.Combine(images, name));
            }

            // Remove the former bundled ATS copy. User overrides live under web/stations.
            string catalogue=Path.Combine(lib,"catalogue");
            if (new[] {WebDirectory,lib,catalogue}.All(path=>Directory.Exists(path) &&
                (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0))
                RemoveObsoleteFile(Path.Combine(catalogue,"stations-america.js"));

            // Both games use the shared Winterland archive. Remove only the two retired event archives.
            string maps = Path.Combine(lib, "map");
            string winterland = Path.Combine(maps, "winterland.pmtiles");
            if (File.Exists(winterland) && new[] { WebDirectory, lib, maps, winterland }.All(path =>
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0))
            {
                RemoveObsoleteFile(Path.Combine(maps, "ats-winterland.pmtiles"));
                RemoveObsoleteFile(Path.Combine(maps, "ets2-winterland.pmtiles"));
            }
        }

        private static void RemoveObsoleteFile(string file)
        {
            try
            {
                if (File.Exists(file) && (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0) File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error(LogEvent.DataMigrationError,ex);
            }
        }

        private static string AvailableRecoveryPath(string path, bool selectable)
        {
            string target;
            int suffix = 1;
            do
            {
                target = selectable ? Path.Combine(Path.GetDirectoryName(path),
                    Path.GetFileNameWithoutExtension(path) + "_migrated_" + suffix + ".json") : path + ".migrated-" + suffix + ".bak";
                suffix++;
            } while (File.Exists(target) || Directory.Exists(target));
            return target;
        }

        private static void CopyPerUserData()
        {
            // Preserve the established one-time import of settings from the previous per-user location.
            var marker = ProgramFilePath(MigrationMarker);
            if (File.Exists(marker) || !ProfileDataFiles.Any(name => File.Exists(Path.Combine(DataDirectory, name)))) return;
            foreach (string name in ProfileDataFiles)
            {
                string source = Path.Combine(DataDirectory, name), destination = ProgramFilePath(name);
                if (!File.Exists(source) || File.Exists(destination)) continue;
                string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.Copy(source, temporary);
                    try { File.Move(temporary, destination); }
                    catch (IOException) when (File.Exists(destination)) { }
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
            using (File.Open(marker, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite)) { }
        }
    }
}
