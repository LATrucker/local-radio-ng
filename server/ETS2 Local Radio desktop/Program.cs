using System;
using System.IO;
using System.Globalization;
using System.Windows.Forms;

namespace ETS2_Local_Radio_server
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            // The updater runs from its temporary copy before normal startup or logging.
            if (args.Length == 1 && args[0] == "--apply-update")
                return NgUpdater.ApplyDownloadedUpdate();
            Log.Record(LogEvent.ApplicationStarted);
            try { return Run(args); }
            catch (Exception ex) { Log.Error(LogEvent.ApplicationError, ex); throw; }
            finally
            {
                Log.Record(LogEvent.ApplicationStopped);
                Log.Flush();
            }
        }

        private static int Run(string[] args)
        {
            Directory.SetCurrentDirectory(NgData.ApplicationDirectory);
            if (args.Length == 1 && args[0] == "--prepare-favourites")
            {
                try { Favourites.PrepareLibraries(); return 0; }
                catch (Exception ex) { Log.Error(LogEvent.FavouritesImportError, ex); return 1; }
            }
            if (args.Length == 2 && (args[0] == "--import-local-radio-410" || args[0] == "--import-local-radio-410-keys"))
            {
                try
                {
                    NgData.MigrateProgramData();
                    if (args[0] == "--import-local-radio-410-keys") Settings.ImportLegacyBindings(args[1]);
                    else Favourites.ImportFromLocalRadio410(args[1]);
                    Log.Record(LogEvent.LegacyImportCompleted);
                    return 0;
                }
                catch(Exception ex)
                {
                    Log.Error(LogEvent.LegacyImportError, ex);
                    return 1;
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool debug = RadioAudioDebug.IsDebugExecutable;
            if (debug)
            {
                Log.Record(LogEvent.DiagnosticsStarted);
                if (!File.Exists(Path.Combine(NgData.ApplicationDirectory, "LocalRadioNG.exe")))
                {
                    Log.Record(LogEvent.DiagnosticsBlocked, LogLevel.Warning);
                    MessageBox.Show("Kopiere LocalRadioNG-Audio-Debug.exe und .exe.config in den Ordner neben LocalRadioNG.exe.",
                        "Local Radio NG", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 1;
                }
                if (System.Diagnostics.Process.GetProcessesByName("LocalRadioNG").Length != 0)
                {
                    Log.Record(LogEvent.DiagnosticsBlocked, LogLevel.Warning);
                    MessageBox.Show("Beende Local Radio NG und starte die Audio-Diagnose erneut.",
                        "Local Radio NG", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 1;
                }
            }
            try { NgData.MigrateProgramData(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                string message = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de"
                    ? "Die bisherigen Einstellungen und Favoriten konnten nicht in den Programmordner übernommen werden."
                    : "The previous settings and favourites could not be copied to the application folder.";
                Log.Error(LogEvent.DataMigrationError, ex);
                MessageBox.Show(message + "\n\n" + NgData.ApplicationDirectory + "\n" + ex.Message,
                    "Local Radio NG", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            // Parse before constructing the form. A failed startup must not
            // trigger the normal form-close save with partial defaults.
            try
            {
                Settings.Load();
                if (Settings.Port < 1 || Settings.Port > 65535) throw new InvalidDataException("port");
                Log.Record(LogEvent.SettingsLoaded);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is Newtonsoft.Json.JsonException || ex is ArgumentException || ex is InvalidCastException ||
                ex is FormatException || ex is OverflowException || ex is InvalidDataException)
            {
                string message;
                switch (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)
                {
                    case "de": message = "Start abgebrochen. Bitte die Einstellungsdatei und die Zugriffsrechte prüfen. Die Datei blieb unverändert."; break;
                    case "fr": message = "Démarrage interrompu. Vérifiez le fichier de configuration et les droits d’accès. Le fichier est inchangé."; break;
                    case "es": message = "Inicio cancelado. Comprueba el archivo de configuración y los permisos. El archivo sigue intacto."; break;
                    default: message = "Startup stopped. Check the settings file and access permissions. The file was left unchanged."; break;
                }
                Log.Error(LogEvent.SettingsLoadError, ex);
                MessageBox.Show(message + "\n\n" + NgData.ProgramFilePath("settings.json") + "\n" + ex.Message,
                    "Local Radio NG", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            var window = new Main();
            if (debug) window.Text += " · Audio-Diagnose";
            Application.Run(window);
            if (debug)
            {
                Log.Flush();
                MessageBox.Show("Diagnosebericht:\n" + Log.ReportPath,
                    "Local Radio NG", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return 0;
        }
    }
}
