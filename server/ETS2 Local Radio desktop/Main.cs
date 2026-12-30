using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ETS2_Local_Radio_server.Properties;
using Gma.System.MouseKeyHook;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SCSSdkClient;
using SCSSdkClient.Object;

namespace ETS2_Local_Radio_server
{
    public partial class Main : Form
    {
        public SCSSdkTelemetry Telemetry;

        public SimpleHTTPServer myServer;

        private IKeyboardMouseEvents m_GlobalHook;


        public int amount = 0;

        public static Coordinates coordinates;

        public static SCSTelemetry ets2data;
        public static Commands commandsData;

        public static string installOverlay =
            "Do you want to install the in-game overlay?\n(This will overwrite an already existing d3d9.dll, and it may in rare cases cause the game to crash when exiting the game)";

        public static string removeOverlay =
            "Do you want to remove the in-game overlay?\n(This will remove any existing d3d9.dll)";

        public static string currentGame = "none";

        public Main()
        {
            InitializeComponent();
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Opacity=0;
            BackColor=ServerWindowAppearance.WindowBackground;
            gameLabel.Text=String.Empty;
        }

        private bool serverStartupComplete;
        private void Main_Load(object sender,EventArgs e)
        {
            // WinForms raises Load before showing the window. Only the native
            // controls and their final bounds are prepared on this path.
            SuspendLayout();
            try
            {
                LoadLanguages();
                RefreshRunningGameLabel();
                RefreshSimulatorStatus();
                InitialiseOverlayControls();
                PrepareLocalAddress();
                nextKeyTextBox.Text = Settings.NextKey;
                previousKeyTextBox.Text = Settings.PreviousKey;
                stopKeyTextBox.Text = Settings.StopKey;
                volumeUpKeyTextBox.Text = Settings.VolumeUpKey;
                volumeDownKeyTextBox.Text = Settings.VolumeDownKey;
                makeFavouriteKeyTextbox.Text = Settings.MakeFavouriteKey;
                goToFavouriteKeyTextbox.Text = Settings.GoToFavouriteKey;
                InitialiseControllerControls();
                InitialiseNativeRadioControls();
                writeFile("none", "0", "0");
                //Add handlers:
                nextKeyTextBox.KeyDown += keyInput;
                previousKeyTextBox.KeyDown += keyInput;
                stopKeyTextBox.KeyDown += keyInput;
                volumeUpKeyTextBox.KeyDown += keyInput;
                volumeDownKeyTextBox.KeyDown += keyInput;
                makeFavouriteKeyTextbox.KeyDown += keyInput;
                goToFavouriteKeyTextbox.KeyDown += keyInput;

                //Remove key binding:
                nextKeyTextBox.KeyDown += removeBinding;
                previousKeyTextBox.KeyDown += removeBinding;
                stopKeyTextBox.KeyDown += removeBinding;
                volumeUpKeyTextBox.KeyDown += removeBinding;
                volumeDownKeyTextBox.KeyDown += removeBinding;
                makeFavouriteKeyTextbox.KeyDown += removeBinding;
                goToFavouriteKeyTextbox.KeyDown += removeBinding;

                nextButtonTextBox.KeyDown += removeBinding;
                previousButtonTextBox.KeyDown += removeBinding;
                stopButtonTextBox.KeyDown += removeBinding;
                volumeUpButtonTextBox.KeyDown += removeBinding;
                volumeDownButtonTextBox.KeyDown += removeBinding;
                makeFavouriteButtonTextbox.KeyDown += removeBinding;
                goToFavouriteButtonTextbox.KeyDown += removeBinding;
            }
            finally{ResumeLayout(false);}

            PrepareInitialRadioLayout();
            serverStartupComplete=true;
            Shown+=StartServerRuntime;
            Shown+=StartPluginDetection;
            Log.Record(LogEvent.WindowLayoutReady, elapsedMs: radioStartupWatch.ElapsedMilliseconds);
        }

        protected override void OnLoad(EventArgs args)
        {
            base.OnLoad(args);
            // The handle is ready and the window has not been shown yet.
            if(RadioLayoutUnchanged())return;
            radioPreparingFirstLayout=true;
            try{SettleRadioLayout();}
            finally{radioPreparingFirstLayout=false;}
        }

        private async void StartServerRuntime(object sender,EventArgs e)
        {
            Shown-=StartServerRuntime;
            // Keep pumping Windows messages while the player starts in the
            // transparent window. Reveal on readiness or after a bounded wait.
            var deadline=new System.Windows.Forms.Timer {Interval=8000};
            deadline.Tick+=(o,args)=>{deadline.Dispose();RevealRadioWindow();};
            FormClosed+=(o,args)=>deadline.Dispose();
            deadline.Start();
            await System.Threading.Tasks.Task.Yield();
            if(radioStartupClosing || IsDisposed || Disposing)return;
            Log.Record(LogEvent.WindowHandleReady, elapsedMs: radioStartupWatch.ElapsedMilliseconds);
            try
            {
                var backup=System.Threading.Tasks.Task.Run(new Action(Favourites.Load));
                // Prepare the browser environment while the backup runs; the
                // local HTTP server is still opened only after the backup.
                radioEnvironmentWarmup=PrepareRadioEnvironmentAsync();
                _=radioEnvironmentWarmup.ContinueWith(task=>Log.Error(LogEvent.WebViewStartupError, task.Exception.GetBaseException()),
                    System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
                await backup;
                if(radioStartupClosing || IsDisposed || Disposing)return;
                OverlayDesign.ApplySettings();
                myServer=new SimpleHTTPServer(NgData.WebDirectory,Settings.Port);
                InitialiseNativeRadio();
                if(radioDetailsVisible)overlayPreview.StartPreviewLoading();
                LoadAddresses();
                Subscribe();StartControllerRuntime();
                currentGameTimer_Tick(this,EventArgs.Empty);currentGameTimer.Start();

                var telemetry=await System.Threading.Tasks.Task.Run(()=>new SCSSdkTelemetry(250));
                if(radioStartupClosing || IsDisposed || Disposing){telemetry.Dispose();return;}
                Telemetry=telemetry;Telemetry.Data+=Telemetry_Data;
                if(Telemetry.Error!=null)
                {
                    MessageBox.Show(this,
                        "General info:\r\nFailed to open memory map "+Telemetry.Map+
                        " - on some systems you need to run the client (this app) with elevated permissions, because e.g. you're running Steam/ETS2 with elevated permissions as well. .NET reported the following Exception:\r\n"+
                        Telemetry.Error.Message+"\r\n\r\nStacktrace:\r\n"+Telemetry.Error.StackTrace);
                }
            }
            catch(Exception ex)
            {
                Log.Error(LogEvent.StartupError, ex);
                if(!radioStartupClosing && !IsDisposed && !Disposing)
                {RevealRadioWindow();MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);Close();}
            }
        }

        private void LoadLanguages()
        {
            try
            {
                if (!Directory.Exists(NgData.LanguagesDirectory))
                {
                    throw new DirectoryNotFoundException(NgData.LanguagesDirectory);
                }
                foreach (string file in Directory.EnumerateFiles(NgData.LanguagesDirectory, "*.json"))
                {
                    comboLang.Items.Add(Path.GetFileNameWithoutExtension(file));
                }
                comboLang.Text = Settings.Language;
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.StartupError, ex);
            }
        }

        private static string PluginPath(string folder)
        {
            return Path.Combine(folder, "bin", "win_x64", "plugins", "local-radio.dll");
        }

        private static bool IsGameFolder(string folder, string gameExe)
        {
            if (string.IsNullOrWhiteSpace(folder)) return false;
            try { return File.Exists(Path.Combine(folder, "bin", "win_x64", gameExe)); }
            catch (ArgumentException) { return false; }
        }

        private void InstallPlugin(string game, string gameExe, string folder)
        {
            try
            {
                if (!IsGameFolder(folder, gameExe))
                {
                    folderDialog.Description = RadioText("pluginFolder", "Select the game's installation folder.");
                    if (folderDialog.ShowDialog(this) != DialogResult.OK)
                        return;

                    folder = folderDialog.SelectedPath;
                    if (!IsGameFolder(folder, gameExe))
                    {
                        MessageBox.Show(this, RadioText("pluginFolder", "Select the game's installation folder."),
                            Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                }

                bool installed = false;
                string target = Path.GetFullPath(PluginPath(folder));
                while (!File.Exists(target))
                {
                    if (!WaitForSimulatorsToClose()) return;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    string temporary=target+".ng-"+Guid.NewGuid().ToString("N")+".tmp";
                    try
                    {
                        File.Copy(PluginPath(Path.Combine(NgData.ApplicationDirectory, "plugins")), temporary);
                        // Check once more before publishing the DLL to the simulator's plugin folder.
                        if (RunningPluginSimulators().Length!=0) continue;
                        File.Move(temporary,target);
                        installed = true;
                    }
                    catch (IOException) when (File.Exists(target))
                    {
                        // Another installation supplied the shared plugin in the meantime.
                    }
                    finally
                    {
                        if (File.Exists(temporary)) File.Delete(temporary);
                    }
                }

                if (game == "ets2")
                    Settings.Ets2Folder = folder;
                else
                    Settings.AtsFolder = folder;

                Settings.Save();
                radioPluginProbeGeneration++;
                ApplyPluginStatus(HasGamePlugin(Settings.AtsFolder, "amtrucks.exe"),
                    HasGamePlugin(Settings.Ets2Folder, "eurotrucks2.exe"));
                Log.Record(LogEvent.PluginReady, game: game);

                if (installed)
                {
                    string message = RadioText("pluginInstalled", "The plugin is installed. You can start the simulator now.");
                    string pathLabel = RadioText("pluginInstallPath", "Installation path");
                    MessageBox.Show(this, message + Environment.NewLine + Environment.NewLine + pathLabel + Environment.NewLine + target,
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.PluginInstallError, ex);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private bool changingPlugin;

        private void ManageGamePlugin(string game, string gameExe, string gameName, string folder)
        {
            if (changingPlugin) return;
            changingPlugin = true;
            try
            {
                if (!HasGamePlugin(folder, gameExe))
                {
                    InstallPlugin(game, gameExe, folder);
                    return;
                }

                string question = RadioText("pluginRemoveConfirm",
                    "Remove the Local Radio plugin for {0}? Other Local Radio installations also use this plugin.");
                if (MessageBox.Show(this, String.Format(question, gameName), Text, MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;

                if (!WaitForSimulatorsToClose(gameExe)) return;
                // Keep the game folder for reinstallation and touch only the shared DLL.
                if (IsGameFolder(folder, gameExe)) File.Delete(PluginPath(folder));
                radioPluginProbeGeneration++;
                ApplyPluginStatus(HasGamePlugin(Settings.AtsFolder, "amtrucks.exe"),
                    HasGamePlugin(Settings.Ets2Folder, "eurotrucks2.exe"));
                Log.Record(LogEvent.PluginRemoved, game: game);
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.PluginRemoveError, ex);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                changingPlugin = false;
            }
        }

        private static string[] RunningPluginSimulators()
        {
            return new[] {
                IsGameRunning("amtrucks") ? "American Truck Simulator" : null,
                IsGameRunning("eurotrucks2") ? "Euro Truck Simulator 2" : null
            }.Where(game=>game!=null).ToArray();
        }

        private bool WaitForSimulatorsToClose(string removingGameExe = null)
        {
            string[] running;
            Func<string[]> detect = () => removingGameExe == null ? RunningPluginSimulators() :
                IsGameRunning(Path.GetFileNameWithoutExtension(removingGameExe))
                    ? new[] { removingGameExe == "amtrucks.exe" ? "American Truck Simulator" : "Euro Truck Simulator 2" }
                    : new string[0];
            while ((running = detect()).Length != 0)
            {
                using(var dialog=new Form {Text=Text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                    FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
                    MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,Padding=new Padding(16)})
                using(var layout=new FlowLayoutPanel {AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                    FlowDirection=FlowDirection.TopDown,WrapContents=false,Dock=DockStyle.Fill})
                {
                    var message=new Label {Text=(removingGameExe == null
                        ? RadioText("pluginCloseSimulators","Close these simulators before installing the plugin:")
                        : RadioText("pluginCloseForRemoval","Close this simulator before removing the plugin."))+
                        Environment.NewLine+String.Join(Environment.NewLine,running),AutoSize=true,MaximumSize=new Size(380,0)};
                    var actions=new FlowLayoutPanel {AutoSize=true,WrapContents=false,Margin=new Padding(0,12,0,0)};
                    var retry=new Button {Text=RadioText("pluginRetry",RadioText("retry","Retry")),DialogResult=DialogResult.Retry,AutoSize=true};
                    var cancel=new Button {Text=OverlayLanguages.Get(Settings.Language,"cancel","Cancel"),DialogResult=DialogResult.Cancel,AutoSize=true};
                    actions.Controls.Add(retry);actions.Controls.Add(cancel);
                    layout.Controls.Add(message);layout.Controls.Add(actions);
                    dialog.Controls.Add(layout);
                    dialog.AcceptButton=retry;dialog.CancelButton=cancel;
                    if (dialog.ShowDialog(this)!=DialogResult.Retry) return false;
                }
            }
            return true;
        }

        private static string[] FindSteamLibraries()
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
            try
            {
                string path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (!string.IsNullOrWhiteSpace(path))
                    roots.Add(path);
            }
            catch (Exception ex) { Log.Error(LogEvent.SteamDiscoveryError, ex); }

            var libraries = new HashSet<string>(roots, StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots)
            {
                try
                {
                    string manifest = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                    if (!File.Exists(manifest)) continue;
                    string contents = File.ReadAllText(manifest);
                    foreach (Match match in Regex.Matches(contents, @"(?im)^\s*""(?:path|\d+)""\s*""([^""\r\n]+)"""))
                    {
                        string path = match.Groups[1].Value.Replace(@"\\", @"\");
                        if (Path.IsPathRooted(path))
                            libraries.Add(path);
                    }
                }
                catch (Exception ex) { Log.Error(LogEvent.SteamLibraryError, ex); }
            }
            return libraries.ToArray();
        }

        private static string FindSteamGame(string folder, string gameExe, string directory, string[] libraries)
        {
            if (IsGameFolder(folder, gameExe))
                return folder;
            return libraries.Select(root => Path.Combine(root, "steamapps", "common", directory))
                .FirstOrDefault(candidate => IsGameFolder(candidate, gameExe)) ?? folder;
        }

        private void PrepareLocalAddress()
        {
            // The native player and local links need no DNS or LAN address.
            string local="http://127.0.0.1:"+Settings.Port;
            if(!comboIP.Items.Contains(local))comboIP.Items.Add(local);
            if(comboIP.SelectedIndex<0)comboIP.SelectedItem=local;
        }
        private async void LoadAddresses()
        {
            int generation=++radioAddressGeneration,port=Settings.Port;
            try
            {
                var addresses=await System.Threading.Tasks.Task.Run(()=>Dns.GetHostEntry(Dns.GetHostName()).AddressList
                    .Where(ip=>ip.AddressFamily==AddressFamily.InterNetwork)
                    .Select(ip=>"http://"+ip+":"+port).Distinct().ToArray());
                if(radioStartupClosing || IsDisposed || Disposing || generation!=radioAddressGeneration)return;
                // Append discovery results; never replace a user's selection.
                foreach(string address in addresses)if(!comboIP.Items.Contains(address))comboIP.Items.Add(address);
            }
            catch(Exception ex){Log.Error(LogEvent.AddressDiscoveryError, ex);}
        }

        internal sealed class MapTruckPosition
        {
            internal MapTruckPosition(string game, double x, double z)
            {
                Game = game;
                X = x;
                Z = z;
            }

            internal string Game { get; }
            internal double X { get; }
            internal double Z { get; }
        }

        // Retain the last fix across menus and playback-owner changes. The
        // HTTP listener serves this immutable snapshot to the player and map.
        internal static volatile MapTruckPosition LastMapTruckPosition;

        private void RememberMapTruckPosition(SCSTelemetry data)
        {
            if (!data.SdkActive || data.Timestamp == 0) return;
            var point = coordinates;
            if (point.X == 0 && point.Z == 0 ||
                Double.IsNaN(point.X) || Double.IsNaN(point.Z) ||
                Double.IsInfinity(point.X) || Double.IsInfinity(point.Z)) return;

            // The first valid packet may arrive before the process timer ticks.
            if (currentGame == "none") currentGameTimer_Tick(this, EventArgs.Empty);
            string game = data.Game == SCSGame.Ats ? "ats" :
                data.Game == SCSGame.Ets2 ? "ets2" : currentGame;
            if (game == "none" || game != currentGame) return;

            var previous = LastMapTruckPosition;
            if (previous != null && previous.Game == game &&
                (data.Paused || (previous.X == point.X && previous.Z == point.Z))) return;
            LastMapTruckPosition = new MapTruckPosition(game, point.X, point.Z);
        }

        private bool? telemetryActiveLogged;
        private void Telemetry_Data(SCSTelemetry data, bool updated)
        {
            if (!updated)
            {
                return;
            }
            try
            {
                if (this.InvokeRequired)
                {
                    this.Invoke(new TelemetryData(Telemetry_Data), data, updated);
                    return;
                }

                coordinates = new Coordinates(data.TruckValues.Positioning.HeadPositionInWorldSpace.X, data.TruckValues.Positioning.HeadPositionInWorldSpace.Y, data.TruckValues.Positioning.HeadPositionInWorldSpace.Z);
                RememberMapTruckPosition(data);
                ets2data = data;
                locationLabel.Text = (int)coordinates.X + "; " + (int)coordinates.Y + "; " + (int)coordinates.Z;

                if (telemetryActiveLogged != data.SdkActive)
                {
                    telemetryActiveLogged = data.SdkActive;
                    Log.Record(LogEvent.TelemetryChanged, code: data.SdkActive ? 1 : 0, game: currentGame);
                }
                RefreshSimulatorStatus();
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.TelemetryError, ex);
            }
        }

        private void RefreshSimulatorStatus()
        {
            var data = ets2data;
            if (data == null || !data.SdkActive)
                SetSimulatorStatus("simulator-not-running", "Simulator not yet running", Color.FromArgb(153, 38, 45));
            else if (data.Timestamp == 0)
                SetSimulatorStatus("simulator-not-driving", "Simulator running, let's get driving!", Color.FromArgb(128, 74, 16));
            else
                SetSimulatorStatus("simulator-running", "Simulator running!", Color.FromArgb(21, 101, 65));
        }

        private void SetSimulatorStatus(string key, string fallback, Color color)
        {
            var translation = CurrentServerLanguage()?[key];
            string text = translation?.Type == JTokenType.String ? (string)translation : null;
            if (String.IsNullOrWhiteSpace(text)) text = fallback;
            if (statusLabel.Text != text)
            {
                statusLabel.Text = text;
                QueueRadioLayout();
            }
            statusLabel.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : color;
        }

        // A failed settings write must not prevent releasing hooks or the listener.
        private static void StopServerResource(Action stop)
        {try{stop();}catch(Exception ex){Log.Error(LogEvent.ShutdownError, ex);}}
        private void Main_FormClosing(object sender, EventArgs e)
        {
            // Stop pending setup/download work before any late UI continuation runs.
            if(radioStartupClosing)return;
            radioStartupClosing=true;radioMaintenanceStop.Cancel();
            try
            {
                //Global keyboard hook logic by https://github.com/gmamaladze/globalmousekeyhook/blob/vNext/Demo/Main.cs
                if(serverStartupComplete)
                {
                    StopServerResource(Settings.Save);
                }
                StopServerResource(Unsubscribe);
                if(Telemetry!=null){Telemetry.Data-=Telemetry_Data;StopServerResource(Telemetry.Dispose);}
                if(myServer!=null)StopServerResource(myServer.Stop);
                writeFile("none", "0", "0");
                //DeleteException();
                StopServerResource(joystickTimer.Stop);
                if(controllerHub!=null)StopServerResource(controllerHub.Dispose);
                if(controllerTips!=null)StopServerResource(controllerTips.Dispose);
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.ShutdownError, ex);
            }
            finally
            {
                if(controllerHub!=null)StopServerResource(controllerHub.Dispose);
                Application.Exit();
            }
        }

        public void Subscribe()
        {
            try
            {
                // Note: for the application hook, use the Hook.AppEvents() instead
                m_GlobalHook = Hook.GlobalEvents();

                m_GlobalHook.KeyDown += GlobalHookKeyDown;
                m_GlobalHook.KeyUp += GlobalHookKeyUp;
            } catch (Exception ex)
            {
                Log.Error(LogEvent.KeyboardHookError, ex);
            }
        }

        private void GlobalHookKeyDown(object sender, KeyEventArgs e)
        {
            try
            {
                // The global hook runs before Windows updates the key being reported.
                // Read the modifiers already held instead of using the UI thread's key state.
                Keys modifiers = (GetAsyncKeyState((int)Keys.ControlKey) < 0 ? Keys.Control : Keys.None) |
                    (GetAsyncKeyState((int)Keys.ShiftKey) < 0 ? Keys.Shift : Keys.None) |
                    (GetAsyncKeyState((int)Keys.Menu) < 0 ? Keys.Alt : Keys.None);
                Keys binding = keyboardPresses.Down(e.KeyCode, modifiers, out bool first);
                if (keyboardCapture != null)
                {
                    AcceptKeyboardCapture(e, binding);
                    return;
                }
                if(controllerCaptureAction!=null && e.KeyCode==Keys.Escape)
                {
                    e.Handled=true;e.SuppressKeyPress=true;
                    if(InvokeRequired)BeginInvoke(new Action(CancelControllerCapture));else CancelControllerCapture();return;
                }
                if (!RadioKeyBinding.IsModifier(e.KeyCode)) RunKeyboardBinding(binding, first);
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.KeyboardActionError, ex);
            }
        }

        private void GlobalHookKeyUp(object sender, KeyEventArgs e)
        {
            try
            {
                if (keyboardPresses.Up(e.KeyCode))
                {
                    if (keyboardCapture != null) AcceptKeyboardCapture(e, e.KeyCode, modifierTap: true);
                    else RunKeyboardBinding(e.KeyCode, first: true);
                }
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.KeyboardActionError, ex);
            }
            finally
            {
                keyboardState.Release(e.KeyCode);
            }
        }

        private void RunKeyboardBinding(Keys binding, bool first)
        {
            if (IsBindingFocused() || HandleOverlayKey(binding, first)) return;
            if (RadioKeyBinding.Matches(Settings.PreviousKey, binding))
            {
                keyTimeout.Stop();
                amount--;
                keyTimeout.Start();
            }
            if (RadioKeyBinding.Matches(Settings.NextKey, binding))
            {
                keyTimeout.Stop();
                amount++;
                keyTimeout.Start();
            }
            if (RadioKeyBinding.Matches(Settings.StopKey, binding)) writeFile("stop", "0");
            if (RadioKeyBinding.Matches(Settings.VolumeUpKey, binding)) writeFile("volume", "5");
            if (RadioKeyBinding.Matches(Settings.VolumeDownKey, binding)) writeFile("volume", "-5");
            if (RadioKeyBinding.Matches(Settings.MakeFavouriteKey, binding)) writeFile("favourite", "0");
            if (RadioKeyBinding.Matches(Settings.GoToFavouriteKey, binding)) writeFile("goToFavourite", "0");
        }

        public void Unsubscribe()
        {
            if(m_GlobalHook==null)return;
            m_GlobalHook.KeyDown -= GlobalHookKeyDown;
            m_GlobalHook.KeyUp -= GlobalHookKeyUp;
            keyboardPresses.Clear();

            //It is recommened to dispose it
            m_GlobalHook.Dispose();m_GlobalHook=null;
        }
        private void keyTimeout_Tick(object sender, EventArgs e)
        {
            keyTimeout.Stop();
            writeFile("next", amount.ToString());
            amount = 0;
        }

        private void writeFile(string action, string amount, string id = null)
        {
            if (id == null)
            {
                id = Guid.NewGuid().ToString("n");
            }

            Commands command = new Commands(id, action, amount, Settings.Language);
            commandsData = command;
            NativeRadio.RecordLocalPlaybackAction(action, currentGame);
        }
        private void saveButton_Click(object sender, EventArgs e)
        {
            CancelKeyboardCapture();
            if(!ValidateControllerDraft() || !SaveOverlayControls())return;
            CancelControllerCapture();
            Settings.NextKey = nextKeyTextBox.Text;
            Settings.PreviousKey = previousKeyTextBox.Text;
            Settings.StopKey = stopKeyTextBox.Text;
            Settings.VolumeUpKey = volumeUpKeyTextBox.Text;
            Settings.VolumeDownKey = volumeDownKeyTextBox.Text;
            Settings.MakeFavouriteKey = makeFavouriteKeyTextbox.Text;
            Settings.PreferFavouriteKey = preferFavouriteKey.Text;
            Settings.GoToFavouriteKey = goToFavouriteKeyTextbox.Text;

            var previousControllers=Settings.Controllers;
            Settings.Controllers=controllerDraft.Copy();
            try {Settings.Save();}
            catch(Exception ex)
            {
                Settings.Controllers=previousControllers;
                MessageBox.Show(this,ControllerText("save-error","Settings could not be saved.")+"\n"+ex.Message);return;
            }
            controllerHub.Apply(Settings.Controllers);

            OverlayDesign.ApplySettings();
        }

        /*
        public static void SaveAppSettings(string key, string value)
        {
            try
            {
                var configFile = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);
                var settings = configFile.AppSettings.Settings;
                if (settings[key] == null)
                {
                    settings.Add(key, value);
                }
                else
                {
                    settings[key].Value = value;
                }
                configFile.Save(ConfigurationSaveMode.Modified);
                ConfigurationManager.RefreshSection(configFile.AppSettings.SectionInformation.Name);
                Console.WriteLine(configFile.FilePath);
            }
            catch (ConfigurationErrorsException ex)
            {
                Console.WriteLine("Error writing app settings");
                Log.Error(LogEvent.SettingsSaveError, ex);
            }
        }
        */

        private void keyInput(object sender, KeyEventArgs e) { AcceptKeyboardCapture(e, e.KeyData); }
        private void removeBinding(object sender,KeyEventArgs e)
        {
            if(ControllerBindingKey(sender,e))return;
            // X is the sole deletion affordance. Delete remains an assignable key.
            if (keyboardCapture != null) keyInput(sender, e);
        }

        private void URLLabel_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            OpenRadioPage("/");
        }

        private void comboLang_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                Language language = new Language(comboLang.SelectedItem.ToString());
                dynamic server = language.GetFile();

                groupInfo.Text = (server["info"] ?? groupInfo.Text);
                gameInfo.Text = (server["game"] ?? gameInfo.Text);
                statusInfo.Text = (server["status"] ?? statusInfo.Text);
                coordinatesInfo.Text = (server["coordinates"] ?? coordinatesInfo.Text);
                URLInfo.Text = (server["url"] ?? URLInfo.Text);
                URLLabel.Text = RadioText("openBrowser","Open Local Radio in browser");
                groupSettings.Text = (server["settings"] ?? groupSettings.Text);
                keyLabel.Text = (server["keyboard"] ?? keyLabel.Text);
                buttonLabel.Text = (server["controller"] ?? buttonLabel.Text);
                nextKeyLabel.Text = (server["next-station-key"] ?? nextKeyLabel.Text);
                previousKeyLabel.Text = (server["previous-station-key"] ?? previousKeyLabel.Text);
                stopKeyLabel.Text = (server["stop-playback-key"] ?? stopKeyLabel.Text);
                volumeUpKeyLabel.Text = (server["volume-up-key"] ?? volumeUpKeyLabel.Text);
                volumeDownKeyLabel.Text = (server["volume-down-key"] ?? volumeDownKeyLabel.Text);
                makeFavouriteKeyLabel.Text = (server["make-favourite-key"] ?? makeFavouriteKeyLabel.Text);
                goToFavouriteKeyLabel.Text = (server["go-to-favourite-key"] ?? goToFavouriteKeyLabel.Text);
                saveButton.Text = (server["save"] ?? saveButton.Text);
                groupController.Text = (server["controller"] ?? groupController.Text);
                groupInstall.Text = (server["install"] ?? groupInstall.Text);
                if (server["install-plugin-ats"] != null) pluginInstallCaptions[installAtsButton] = server["install-plugin-ats"];
                if (server["install-plugin-ets2"] != null) pluginInstallCaptions[installEts2Button] = server["install-plugin-ets2"];
                installOverlay = (server["install-overlay"] ?? installOverlay);
                removeOverlay = (server["remove-overlay"] ?? removeOverlay);
                folderDialog.Description = (server["ets2-folder-dialog"] ?? folderDialog.Description);

                Settings.Language = comboLang.SelectedItem.ToString();
                languageCacheKey=Settings.Language;languageCache=server as JObject;
                RefreshRunningGameLabel();
                RefreshSimulatorStatus();

                if(language.GetRTL())
                {
                    this.RightToLeft = RightToLeft.Yes;
                    this.RightToLeftLayout = true;
                } else
                {
                    this.RightToLeft = RightToLeft.No;
                    this.RightToLeftLayout = false;
                }

                RefreshOverlayLanguage();
                RefreshControllerLanguage();if(radioGroup!=null)ArrangeRadioWindow();
                writeFile("language", "0");
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.SettingsSaveError, ex);
                MessageBox.Show(ex.Message);
            }
        }

        private void joystickTimer_Tick(object sender, EventArgs e)
        {ProcessControllerInput();}

        private void RefreshRunningGameLabel()
        {
            gameLabel.Text=currentGame=="ats"?"American Truck Simulator":currentGame=="ets2"?"Euro Truck Simulator 2":OverlayLanguages.Get(Settings.Language,"radio-no-game","No game running");
        }

        private void currentGameTimer_Tick(object sender, EventArgs e)
        {
            string detected = IsGameRunning("amtrucks") ? "ats" :
                IsGameRunning("eurotrucks2") ? "ets2" : "none";
            if (detected != currentGame)
            {
                LastMapTruckPosition = null;
                ets2data = null;
                currentGame = detected;
                OverlayDesign.SimulatorChanged(detected);
                RefreshSimulatorStatus();
                Log.Record(LogEvent.SimulatorChanged, game: detected);
                UpdateOverlayForRunningGame();
                if (Settings.IsOverlayGame(detected))
                    writeFile("game", "0", "0");
            }
            RefreshRunningGameLabel();
        }

        private static bool IsGameRunning(string executable)
        {
            var processes = Process.GetProcessesByName(executable);
            foreach (var process in processes) process.Dispose();
            return processes.Length > 0;
        }

        private void installAtsButton_Click(object sender, EventArgs e)
        {
            ManageGamePlugin("ats", "amtrucks.exe", "American Truck Simulator", Settings.AtsFolder);
        }

        private void installEts2Button_Click(object sender, EventArgs e)
        {
            ManageGamePlugin("ets2", "eurotrucks2.exe", "Euro Truck Simulator 2", Settings.Ets2Folder);
        }

        private void comboController_SelectedIndexChanged(object sender, EventArgs e)
        { /* Replaced by the compact multiple-device selector. */ }

        private System.Windows.Forms.Timer ngUpdateTimer;
        private bool checkingUpdate;
        private Version lastOfferedUpdate;

        private void StartNgUpdateTimer()
        {
            ngUpdateTimer = new System.Windows.Forms.Timer(components) { Interval = 2000 };
            ngUpdateTimer.Tick += async (sender, args) =>
            {
                ngUpdateTimer.Interval = (int)TimeSpan.FromHours(4).TotalMilliseconds;
                await CheckForUpdatesAsync(false);
            };
            ngUpdateTimer.Start();
        }

        private async void updateLink_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            await CheckForUpdatesAsync(true);
        }

        private async Task CheckForUpdatesAsync(bool manual)
        {
            if (checkingUpdate || radioStartupClosing)
                return;

            checkingUpdate = true;
            Log.Record(LogEvent.UpdateCheckStarted, code: manual ? 1 : 0);
            try
            {
                CancellationToken token = radioMaintenanceStop.Token;
                var release = await Task.Run(() => NgUpdater.FindUpdateAsync(token), token);
                if (radioStartupClosing) return;
                NgUpdater.Available = release;
                Log.Record(release == null ? LogEvent.UpdateNotFound : LogEvent.UpdateAvailable);
                if (release == null)
                {
                    if (manual) MessageBox.Show(this, RadioText("updateNone", "No newer update is available for this edition."),
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (!LocalRadioSettingsApi.AutomaticUpdatesEnabled)
                {
                    if (manual) OpenManagement(null);
                    return;
                }
                // Dismissal suppresses this version only until the next process start.
                if (!manual && release.Version.Equals(lastOfferedUpdate)) return;

                lastOfferedUpdate = release.Version;
                bool started = await NgUpdater.OfferUpdateAsync(this, release, RadioText, token);
                if (started) Log.Record(LogEvent.UpdateStarted);
                if (started && !radioStartupClosing)
                    Close();
            }
            catch (OperationCanceledException) when (radioMaintenanceStop.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.UpdateError, ex);
                if (manual && !radioStartupClosing)
                    MessageBox.Show(this, RadioText("updateCheckFailed", "GitHub could not be checked for updates. Please try again later."),
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                checkingUpdate = false;
            }
        }
    }
}
