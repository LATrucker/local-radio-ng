using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json.Linq;

namespace ETS2_Local_Radio_server
{
    public partial class Main
    {
        private bool radioStartupBuilding=true,radioStartupClosing;
        private int radioAddressGeneration,radioPluginProbeGeneration;
        private readonly System.Diagnostics.Stopwatch radioStartupWatch=System.Diagnostics.Stopwatch.StartNew();
        private bool hasInstalledPlugin, probingPlugins;
        private Label pluginInstallHint;
        private Panel radioPlayerSurface;

        private void StartPluginDetection(object sender, EventArgs args)
        {
            Shown -= StartPluginDetection;
            var timer = new Timer(components) { Interval = 15000 };
            timer.Tick += (o, e) => RefreshPluginStatus();
            timer.Start();
            RefreshPluginStatus();
        }

        private async void RefreshPluginStatus()
        {
            if (probingPlugins || changingPlugin || radioStartupClosing)
                return;
            probingPlugins = true;
            string ats = Settings.AtsFolder, ets2 = Settings.Ets2Folder;
            int generation = radioPluginProbeGeneration;
            try
            {
                var result = await Task.Run(() =>
                {
                    if (!IsGameFolder(ats, "amtrucks.exe") || !IsGameFolder(ets2, "eurotrucks2.exe"))
                    {
                        var libraries = FindSteamLibraries();
                        ats = FindSteamGame(ats, "amtrucks.exe", "American Truck Simulator", libraries);
                        ets2 = FindSteamGame(ets2, "eurotrucks2.exe", "Euro Truck Simulator 2", libraries);
                    }
                    return new { Ats = HasGamePlugin(ats, "amtrucks.exe"), Ets2 = HasGamePlugin(ets2, "eurotrucks2.exe") };
                });
                if (radioStartupClosing || changingPlugin || generation != radioPluginProbeGeneration)
                    return;
                Settings.AtsFolder = ats;
                Settings.Ets2Folder = ets2;
                ApplyPluginStatus(result.Ats, result.Ets2);
            }
            catch (Exception ex) { Log.Error(LogEvent.PluginCheckError, ex); }
            finally { probingPlugins = false; }
        }

        private void ApplyPluginStatus(bool ats, bool ets2)
        {
            bool changed = pluginStates.TryGetValue(installAtsButton, out var previousAts) && previousAts != ats ||
                pluginStates.TryGetValue(installEts2Button, out var previousEts2) && previousEts2 != ets2;
            SetPluginStatus(installAtsButton, ats);
            SetPluginStatus(installEts2Button, ets2);
            if (hasInstalledPlugin == (ats || ets2))
            {
                if (changed) QueueRadioLayout();
                return;
            }
            hasInstalledPlugin = ats || ets2;
            if (!hasInstalledPlugin)
            {
                radioDetailsVisible = false;
                CancelKeyboardCapture();
                CancelControllerCapture();
                controllerPopup?.Close();
            }
            ApplyPluginAvailability();
            QueueRadioLayout();
        }

        private void ApplyPluginAvailability()
        {
            tableLayoutPanel1.Enabled = hasInstalledPlugin;
            radioPlayerSurface.Enabled = hasInstalledPlugin;
            radioGroup.Visible = ShowRadioGroup;
            pluginInstallHint.Visible = !hasInstalledPlugin;
            if (radioDetailsToggle != null) radioDetailsToggle.Enabled = hasInstalledPlugin;
            if (radioFooter != null)
            {
                comboLang.Enabled = hasInstalledPlugin;
                editCreditPanel.Enabled = hasInstalledPlugin;
                updateLink.Enabled = hasInstalledPlugin;
            }
            UpdatePlayerAvailability();
        }

        private async void UpdatePlayerAvailability()
        {
            if (radioStartupClosing || radioView?.CoreWebView2 == null) return;
            try
            {
                // A windowed WebView does not inherit the visual disabled state.
                string disabled = hasInstalledPlugin ? "false" : "true";
                await radioView.ExecuteScriptAsync("document.body.inert=" + disabled +
                    ";document.body.style.opacity=" + disabled + "?'0.42':'';");
            }
            catch (Exception ex) { Log.Error(LogEvent.WebViewMessageError, ex); }
        }

        private static bool HasGamePlugin(string folder, string executable)
        {
            return IsGameFolder(folder, executable) && File.Exists(PluginPath(folder));
        }
        private readonly System.Threading.CancellationTokenSource radioMaintenanceStop=new System.Threading.CancellationTokenSource();
        private GroupBox radioGroup,jointInputGroup;
        private WebView2 radioView;
        private TableLayoutPanel radioRoot;
        private RadioContentViewport radioViewport;
        private Panel radioFooter;
        private Label radioBuildVersion;
        private Button radioDetailsToggle;
        // Always start compact; showing settings is a session-only action.
        private bool radioDetailsVisible;
        private Panel radioLeft,bindingBody,pluginBody;
        private Panel overlayFrameHost;
        private Button bindingsFold,pluginsFold;
        private bool bindingsExpanded=true,pluginsExpanded=true;
        private bool arrangingRadio,radioLayoutQueued,radioLayoutDirty=true,radioFirstContent;
        private bool radioPreparingFirstLayout=true;
        private Size radioLastLayoutClientSize;
        private int radioLastLayoutDpi,radioMeasuredPanelWidth,radioContentHeight;
        private Rectangle radioLastLayoutWorkingArea;
        private Label radioLoadingLabel;
        private const int InitialPlayerHeight=180;

        private bool RadioLayoutUnchanged()
        {
            return radioLeft!=null && !radioLayoutDirty && ClientSize==radioLastLayoutClientSize &&
                radioMeasuredPanelWidth==radioLeft.Width && DeviceDpi==radioLastLayoutDpi &&
                Screen.FromControl(this).WorkingArea==radioLastLayoutWorkingArea;
        }

        private void PrepareInitialRadioLayout()
        {
            radioStartupBuilding=false;
            UpdateOverlayPreview();
            SettleRadioLayout();
            radioPreparingFirstLayout=false;
        }

        private void SettleRadioLayout()
        {
            // Column widths can change on the first table layout pass.
            for(int pass=0;pass<6 && !RadioLayoutUnchanged();pass++)
                ArrangeRadioWindow();
        }

        private void ToggleRadioDetails()
        {
            if(radioStartupClosing || IsDisposed || !hasInstalledPlugin)return;
            radioDetailsVisible=!radioDetailsVisible;
            if(!radioDetailsVisible)
            {
                CancelKeyboardCapture();CancelControllerCapture();
                if(controllerPopup!=null)controllerPopup.Close();
            }

            radioViewport.ResetOffset();
            radioLayoutDirty=true;
            radioPreparingFirstLayout=true;
            try{SettleRadioLayout();}
            finally{radioPreparingFirstLayout=false;}
            if(radioDetailsVisible){UpdateOverlayPreview();overlayPreview.StartPreviewLoading();}
        }

        private int radioHeight=InitialPlayerHeight;
        private bool radioBrowserOwned;
        private bool ShowRadioGroup => !radioBrowserOwned || !hasInstalledPlugin;
        private TableLayoutPanel radioLinks;
        private LinkLabel radioMapLink, radioSettingsLink;

        private void OpenRadioSettings(object sender, EventArgs e) => OpenManagement(null);

        private void OpenManagement(string game)
        {
            if (myServer == null || !myServer.IsListening)
            {
                Log.Record(LogEvent.SettingsBrowserError, LogLevel.Warning, status: 503);
                MessageBox.Show(this, RadioText("settingsServerUnavailable",
                    "The Local Radio NG server is unavailable. Restart Local Radio NG and try again."),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!myServer.HasSettingsPageFiles)
            {
                Log.Record(LogEvent.SettingsBrowserError, LogLevel.Warning, status: 404);
                MessageBox.Show(this, SimpleHTTPServer.SettingsFilesMissingMessage,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Open settings on the current loopback port without handing playback off to the browser.
            var url = new UriBuilder("http", "127.0.0.1", myServer.Port, "/settings/").Uri.AbsoluteUri;
            if (game == "ats" || game == "ets2") url += "?game=" + game + "#favorites";
            try
            {
                OpenBrowserLink(url);
                Log.Record(LogEvent.SettingsBrowserOpened);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception ||
                ex is InvalidOperationException || ex is System.Security.SecurityException)
            {
                Log.Error(LogEvent.SettingsBrowserError, ex);
                MessageBox.Show(this, RadioText("settingsManual", "Open this address in your browser") +
                    Environment.NewLine + url, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static void OpenBrowserLink(string url)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) {UseShellExecute=true})?.Dispose();
        }

        private void OpenRadioPage(string path)
        {
            Uri address;string selected=Convert.ToString(comboIP.SelectedItem);
            if(!Uri.TryCreate(selected,UriKind.Absolute,out address) || (address.Scheme!="http" && address.Scheme!="https"))address=new Uri("http://127.0.0.1:"+Settings.Port+"/");
            System.Diagnostics.Process.Start(new Uri(address.GetLeftPart(UriPartial.Authority)+path).AbsoluteUri);
        }
        private void InitialiseRadioLinks()
        {
            if(radioLinks!=null)return;
            int row = tableLayoutPanel1.GetRow(URLLabel);
            tableLayoutPanel1.Controls.Remove(URLLabel);
            radioLinks = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, Margin = Padding.Empty, Dock = DockStyle.Fill };
            // Put all spare width before the links so their gaps stay fixed.
            radioLinks.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            radioLinks.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            radioLinks.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            radioLinks.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            URLLabel.AutoSize = true;
            URLLabel.Dock = DockStyle.None;
            URLLabel.TabIndex = 0;
            radioMapLink = new LinkLabel { AutoSize = true, Font = URLLabel.Font, TabStop = true, TabIndex = 1 };
            // The desktop map uses the same local origin as its station-tuning endpoint.
            radioMapLink.LinkClicked+=(o,e)=>System.Diagnostics.Process.Start("http://127.0.0.1:"+Settings.Port+"/map.html");
            radioSettingsLink = new LinkLabel { Name = "radioSettingsLink", AutoSize = true,
                Font = URLLabel.Font, TabStop = true, TabIndex = 2, UseMnemonic = false };
            radioSettingsLink.LinkClicked += OpenRadioSettings;
            radioLinks.Controls.Add(URLLabel, 1, 0);
            radioLinks.Controls.Add(radioMapLink, 2, 0);
            radioLinks.Controls.Add(radioSettingsLink, 3, 0);
            // Give the links the full width of the info panel, including the label column.
            tableLayoutPanel1.Controls.Add(radioLinks, 0, row);
            tableLayoutPanel1.SetColumnSpan(radioLinks, tableLayoutPanel1.ColumnCount);
        }

        private readonly Dictionary<Button,bool> pluginStates=new Dictionary<Button,bool>();
        private readonly Dictionary<Button,string> pluginInstallCaptions = new Dictionary<Button,string>();
        private readonly Dictionary<Button,PictureBox> pluginIcons=new Dictionary<Button,PictureBox>();
        private TextBox keyboardCapture;
        private string keyboardBefore;
        private readonly RadioKeyCapture keyboardState=new RadioKeyCapture();
        private readonly RadioKeyPresses keyboardPresses = new RadioKeyPresses();
        private readonly Dictionary<TextBox,Button> bindingClear=new Dictionary<TextBox,Button>();
        [DllImport("user32.dll")]private static extern short GetAsyncKeyState(int key);
        private string RadioText(string key,string fallback){return OverlayLanguages.Get(Settings.Language,"radio-"+key,fallback);}
        private void InitialiseNativeRadioControls()
        {
            if(radioGroup==null)
            {
                var stored=NativeRadio.Options();bindingsExpanded=(bool?)stored["bindingsOpen"]??true;pluginsExpanded=(bool?)stored["pluginsOpen"]??true;
                radioGroup=new ServerSection() {Text="Radio Player",Height=radioHeight,Font=groupSettings.Font};
                // Keep the notice enabled and above the disabled browser surface.
                radioPlayerSurface = new Panel();
                var hintFont = new Font(radioGroup.Font, FontStyle.Bold);
                pluginInstallHint = new Label
                {
                    Name = "pluginInstallHint", Font = hintFont, UseMnemonic = false,
                    TextAlign = ContentAlignment.MiddleCenter, TabStop = false,
                    BackColor = ServerWindowAppearance.PlayerBackground,
                    ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : ServerWindowAppearance.Ink
                };
                pluginInstallHint.Disposed += (o, e) => hintFont.Dispose();
                radioGroup.Controls.Add(radioPlayerSurface);
                radioGroup.Controls.Add(pluginInstallHint);
                jointInputGroup=new ServerSection(reserveFoldSpace: true) {Text=RadioText("bindings","Keyboard & controller")};
                InitialiseRadioLinks();InitialiseBindingEditors();
                radioLoadingLabel=CreateRadioLoadingLabel();
                FormClosed+=(o,e)=>radioMaintenanceStop.Dispose();
                Resize+=(o,e)=>
                {
                    if(WindowState==FormWindowState.Minimized){radioLayoutDirty=true;return;}
                    if(!arrangingRadio)QueueRadioLayout(false);
                };
                LocationChanged+=(o,e)=>{if(!arrangingRadio)QueueRadioLayout(false);};
                DpiChanged+=(o,e)=>QueueRadioLayout();
            }
        }

        private Label CreateRadioLoadingLabel()
        {
            var label=new Label {Text=RadioText("loading","Loading…"),TextAlign=ContentAlignment.MiddleCenter,Dock=DockStyle.Fill};
            radioPlayerSurface.Controls.Add(label);return label;
        }

        private Task<CoreWebView2Environment> radioEnvironmentWarmup;
        private async Task<CoreWebView2Environment> PrepareRadioEnvironmentAsync()
        {
            bool runtimeReady=await WebViewRuntimeMaintenance.EnsureAvailableAsync(radioMaintenanceStop.Token);
            if(radioStartupClosing || IsDisposed)throw new OperationCanceledException();
            if(!runtimeReady)throw new InvalidOperationException("WebView2 Runtime unavailable; automatic setup could not complete.");
            string profile=NgData.FilePath("WebView2");
            return await CoreWebView2Environment.CreateAsync(null,profile,new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows --disk-cache-size=67108864 --media-cache-size=16777216"));
        }
        private void RevealRadioWindow()
        {
            if(radioStartupClosing || IsDisposed || Disposing || Opacity>=1)return;
            radioPreparingFirstLayout=true;
            try{SettleRadioLayout();}
            finally{radioPreparingFirstLayout=false;}
            Opacity=1;
            if (!RadioAudioDebug.IsDebugExecutable) StartNgUpdateTimer();
            Log.Record(LogEvent.WindowVisible, elapsedMs: radioStartupWatch.ElapsedMilliseconds);
        }
        private async void InitialiseNativeRadio()
        {
            Label runtimePreparation=radioLoadingLabel??CreateRadioLoadingLabel();
            radioLoadingLabel=runtimePreparation;
            PositionRadioPlayer();
            try
            {
                var preparation=radioEnvironmentWarmup??PrepareRadioEnvironmentAsync();
                radioEnvironmentWarmup=null;
                var environment=await preparation;
                if(radioStartupClosing || IsDisposed)return;
                radioPlayerSurface.Controls.Remove(runtimePreparation);runtimePreparation.Dispose();runtimePreparation=null;radioLoadingLabel=null;
                NativeRadio.SetSurface(ServerWindowAppearance.CssColor(SystemColors.Control));
                radioView=new WebView2 {DefaultBackgroundColor=ServerWindowAppearance.PlayerBackground,Dock=DockStyle.Fill};radioPlayerSurface.Controls.Add(radioView);PositionRadioPlayer();
                if(radioStartupClosing || IsDisposed || radioView.IsDisposed)return;
                // Adopt installed Evergreen updates on the next normal launch.
                // Restarting this environment now would interrupt the shared player.
                environment.NewBrowserVersionAvailable+=(o,e)=>Log.Record(LogEvent.WebViewRuntimeUpdated);
                await radioView.EnsureCoreWebView2Async(environment);
                if(radioStartupClosing || IsDisposed || radioView.IsDisposed)return;
                Log.Record(LogEvent.WebViewReady, elapsedMs: radioStartupWatch.ElapsedMilliseconds);
                radioView.CoreWebView2.Settings.AreDefaultContextMenusEnabled=false;
                radioView.CoreWebView2.Settings.AreDevToolsEnabled=false;
                radioView.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled=false;
                radioView.CoreWebView2.NewWindowRequested+=(o,e)=>{e.Handled=true;};
                radioView.CoreWebView2.NavigationStarting+=(o,e)=>
                {
                    Uri uri;if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out uri) || !uri.IsLoopback || uri.Port!=Settings.Port)e.Cancel=true;
                };
                radioView.CoreWebView2.DOMContentLoaded += (o, e) => UpdatePlayerAvailability();
                radioView.CoreWebView2.WebMessageReceived+=(o,e)=>
                {
                    Uri source;if(!Uri.TryCreate(e.Source,UriKind.Absolute,out source) || !source.IsLoopback || source.Port!=Settings.Port || source.AbsolutePath!="/native-radio/v1/ui")return;
                    try
                    {
                        var data=JObject.Parse(e.WebMessageAsJson);
                        if ((string)data["type"]=="manage-favourites")
                        {
                            if (hasInstalledPlugin) OpenManagement((string)data["game"]);
                            return;
                        }
                        if(hasInstalledPlugin && (string)data["type"]=="radio-options")
                            NativeRadio.Draft(data["value"] as JObject ?? new JObject());
                        if((string)data["type"]=="radio-height")
                        {
                            double measured=(double?)data["height"]??180,ratio=(double?)data["pixelRatio"]??DeviceDpi/96.0;
                            if(Double.IsNaN(measured) || Double.IsInfinity(measured) || measured<0 || Double.IsNaN(ratio) || Double.IsInfinity(ratio) || ratio<.5 || ratio>8)return;
                            // CSS pixels * browser scale -> physical pixels -> WinForms logical units.
                            int next=(int)Math.Ceiling(Math.Max(125,Math.Min(4096,measured*ratio/(DeviceDpi/96.0))));
                            bool browserOwned=(bool?)data["browserOwned"]??false;
                            bool listOpen=(bool?)data["listOpen"]??false;
                            // Keep the reserved collapsed area stable while the
                            // player paints its first content and loads assets.
                            if(!listOpen && !browserOwned)next=Math.Max(InitialPlayerHeight,next);
                            bool changed=next!=radioHeight;radioHeight=next;
                            // Keep the lease engine alive while a browser owns playback.
                            bool ownerChanged=browserOwned!=radioBrowserOwned;
                            radioBrowserOwned=browserOwned;radioGroup.Visible=ShowRadioGroup;
                            bool first=!radioFirstContent;radioFirstContent=true;
                            if(first)
                            {
                                Log.Record(LogEvent.WebViewLayoutReady, elapsedMs: radioStartupWatch.ElapsedMilliseconds);
                                // Let the initialized player finish its first UI turn before revealing.
                                BeginInvoke(new Action(RevealRadioWindow));
                            }
                            if(changed || ownerChanged)QueueRadioLayout();
                        }
                    }
                    catch(Exception ex){Log.Error(LogEvent.WebViewMessageError, ex);}
                };
                var diagnostics = new RadioAudioDebug();
                await diagnostics.AttachAsync(radioView.CoreWebView2);
                if (radioStartupClosing || IsDisposed || radioView.IsDisposed) return;
                radioView.Source=new Uri(NativeRadio.NativeUrl);
            }
            catch(Exception ex)
            {
                Log.Error(LogEvent.WebViewStartupError, ex);
                if(radioStartupClosing || IsDisposed)return;
                if(runtimePreparation!=null){radioPlayerSurface.Controls.Remove(runtimePreparation);runtimePreparation.Dispose();radioLoadingLabel=null;}
                if(radioView!=null){radioPlayerSurface.Controls.Remove(radioView);radioView.Dispose();radioView=null;}
                var message=new Label {Text=RadioText("runtime","WebView2 Runtime is required for integrated playback."),AutoSize=true,Dock=DockStyle.Top,MaximumSize=new Size(Math.Max(200,radioGroup.Width-24),0)};
                var retry=new Button {Text=RadioText("retry","Retry"),AutoSize=true,Dock=DockStyle.Top};
                retry.Click+=(o,e)=>InitialiseRadioRetry();
                var download=new LinkLabel {Text=RadioText("runtimeLink","Install WebView2 Runtime"),AutoSize=true,Dock=DockStyle.Top};download.LinkClicked+=(o,e)=>System.Diagnostics.Process.Start("https://developer.microsoft.com/microsoft-edge/webview2/");
                radioPlayerSurface.Controls.Add(retry);radioPlayerSurface.Controls.Add(download);radioPlayerSurface.Controls.Add(message);
                RevealRadioWindow();
            }
        }
        private void InitialiseRadioRetry()
        {
            // Retain controls, settings, binding editors and window arrangement on retry.
            foreach (Control control in radioPlayerSurface.Controls.Cast<Control>().ToArray())
                control.Dispose();
            radioView = null;
            radioLoadingLabel = null;
            radioFirstContent = false;
            InitialiseNativeRadio();
        }
        private TextBox[] KeyboardBindingFields() => new[]{nextKeyTextBox,previousKeyTextBox,stopKeyTextBox,
            volumeUpKeyTextBox,volumeDownKeyTextBox,makeFavouriteKeyTextbox,preferFavouriteKey,goToFavouriteKeyTextbox,
            overlayKey,bestReceptionKey,switchBandKey};

        private void InitialiseBindingEditors()
        {
            RestoreBindingTable();
            var keyboards=KeyboardBindingFields();
            foreach(var field in keyboards)
            {
                field.ReadOnly=true;field.ShortcutsEnabled=false;
                field.Enter+=(o,e)=>BeginKeyboardCapture(field);field.MouseDown+=(o,e)=>{if(e.Button==MouseButtons.Left)BeginKeyboardCapture(field);};
                field.Leave+=(o,e)=>{if(keyboardCapture==field)CancelKeyboardCapture();};
                field.KeyUp += (o, e) => keyboardState.Release(e.KeyCode);
                field.TextChanged += (o, e) => controllerTips.SetToolTip(field, field == keyboardCapture ? null : field.Text);
                controllerTips.SetToolTip(field, field.Text);
            }
            foreach(var field in keyboards.Concat(controllerFields.Values))
            {
                if(bindingClear.ContainsKey(field))continue;
                int column=tableLayoutPanel2.GetColumn(field),row=tableLayoutPanel2.GetRow(field);
                tableLayoutPanel2.Controls.Remove(field);
                var panel=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,Margin=Padding.Empty,Padding=Padding.Empty};
                panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                var clear=new Button {Text="×",AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=Padding.Empty,Margin=new Padding(2,0,0,0),TabStop=true,AccessibleName=RadioText("clear","Clear binding")};
                field.Dock=DockStyle.Fill;field.Margin=Padding.Empty;panel.Controls.Add(field,0,0);panel.Controls.Add(clear,1,0);tableLayoutPanel2.Controls.Add(panel,column,row);
                bindingClear[field]=clear;
                foreach(var cell in bindingCells)if(cell.Control==field)cell.Control=panel;
                clear.Click+=(o,e)=>
                {
                    var action=controllerFields.FirstOrDefault(p=>p.Value==field);
                    if(action.Key!=null)ClearControllerBinding(action.Key);
                    else {if(keyboardCapture==field)CancelKeyboardCapture();field.Text="";}
                };
                controllerTips.SetToolTip(clear,RadioText("clear","Clear binding"));
            }
        }
        private void BeginKeyboardCapture(TextBox field)
        {
            if(keyboardCapture==field)return;CancelKeyboardCapture();CancelControllerCapture();keyboardCapture=field;keyboardBefore=field.Text;var initiallyHeld=new HashSet<int>();
            foreach(Keys key in Enum.GetValues(typeof(Keys)))if((int)key>0 && (int)key<256 && GetAsyncKeyState((int)key)<0)initiallyHeld.Add((int)key);
            keyboardState.Begin(initiallyHeld);
            field.Text=RadioText("pressKey","Press a key…");field.BackColor=SystemColors.Info;
        }
        private void CancelKeyboardCapture()
        {
            if (keyboardCapture == null) return;
            FinishKeyboardCapture(keyboardBefore);
        }
        private void FinishKeyboardCapture(string value)
        {
            TextBox field = keyboardCapture;
            keyboardCapture = null;
            keyboardState.Clear();
            field.Text = value;
            field.BackColor = SystemColors.Window;
        }
        private void AcceptKeyboardCapture(KeyEventArgs e, Keys binding, bool modifierTap = false)
        {
            if (keyboardCapture == null || (!modifierTap && RadioKeyBinding.IsModifier(e.KeyCode))) return;
            if (e.KeyCode != Keys.Escape && !RadioKeyBinding.CanBind(binding)) return;
            // Let modifier events reach Windows so their state stays available to the global hook.
            if (!modifierTap) e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape)
            {
                CancelKeyboardCapture();
                return;
            }
            if (keyboardState.WasHeld(e.KeyCode)) return;
            if (KeyboardBindingFields().Any(field => field != keyboardCapture && RadioKeyBinding.Matches(field.Text, binding)))
            {
                BeginInvoke(new Action(() => MessageBox.Show(this, OverlayText("binding-conflict", "This binding is already used.", ""))));
                return;
            }
            FinishKeyboardCapture(RadioKeyBinding.Format(binding));
        }
        private void SetPluginStatus(Button button,bool installed)
        {
            pluginStates[button] = installed;
            if (pluginIcons.TryGetValue(button, out var icon))
                icon.Image = installed ? Properties.Resources.check : null;

            string game = button == installAtsButton ? "American Truck Simulator" : "Euro Truck Simulator 2";
            if (!pluginInstallCaptions.TryGetValue(button, out var installCaption))
            {
                installCaption = button.Text;
                pluginInstallCaptions[button] = installCaption;
            }
            string caption = installed
                ? String.Format(RadioText("pluginRemoveAction", "Remove plugin for {0}"), game)
                : installCaption;
            button.Text = RadioWindowLayout.PluginCaption(caption, game);
            button.AccessibleName = button.Text;
            controllerTips?.SetToolTip(button, installed
                ? RadioText("pluginRemoveHint", "Click again to uninstall this plugin.")
                : null);
        }
        private static int TextHeight(string text,Font font,int width)
        {return TextRenderer.MeasureText(text??"",font,new Size(Math.Max(12,width),Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl|TextFormatFlags.NoPadding).Height;}
        private void QueueRadioLayout(bool contentChanged=true)
        {
            radioLayoutDirty|=contentChanged;
            if(radioPreparingFirstLayout || radioLayoutQueued || IsDisposed || !IsHandleCreated || WindowState==FormWindowState.Minimized)return;
            if(RadioLayoutUnchanged())return;
            radioLayoutQueued=true;
            BeginInvoke(new Action(()=>
            {
                radioLayoutQueued=false;
                if(IsDisposed || WindowState==FormWindowState.Minimized)return;
                if(!RadioLayoutUnchanged())ArrangeRadioWindow();
            }));
        }
        private Button FoldButton(GroupBox group,Func<bool> read,Action<bool> write)
        {
            var button=new Button {FlatStyle=FlatStyle.Flat,TabStop=true,Padding=Padding.Empty,Margin=Padding.Empty,UseVisualStyleBackColor=false,BackColor=SystemColors.Control};
            button.FlatAppearance.BorderSize=0;group.Controls.Add(button);
            button.Click+=(o,e)=>{CancelKeyboardCapture();CancelControllerCapture();if(controllerPopup!=null)controllerPopup.Close();write(!read());NativeRadio.Draft(new JObject {["bindingsOpen"]=bindingsExpanded,["pluginsOpen"]=pluginsExpanded});QueueRadioLayout();};
            return button;
        }
        private void PlaceFold(Button button,GroupBox group,bool expanded,int head,Func<int,int> px)
        {
            button.Text=expanded?"▾":"▸";button.SetBounds(Math.Max(0,group.Width-px(35)),px(2),px(26),head-px(3));button.BringToFront();
            button.AccessibleName=group.Text+" · "+RadioText(expanded?"collapse":"expand",expanded?"Collapse":"Expand");controllerTips.SetToolTip(button,button.AccessibleName);
        }
        private int ArrangeInfo(int width,int head,Func<int,int> px)
        {
            tableLayoutPanel1.Dock=DockStyle.None;tableLayoutPanel1.Anchor=AnchorStyles.Top|AnchorStyles.Left;tableLayoutPanel1.AutoSize=false;int tableWidth=width-px(16),total=0;
            string browser = RadioText("openBrowser", "Open Local Radio in browser");
            string map = RadioText("openMap", "Open Local Radio Map");
            URLLabel.Text = URLLabel.AccessibleName = browser;
            radioMapLink.Text = radioMapLink.AccessibleName = map;
            radioSettingsLink.Text = RadioText("webSettings", "Local Radio NG Administration");
            radioSettingsLink.AccessibleName = RadioText("webSettingsHint", "Manage stations, categories and favourites in your browser");
            int spaceForLocalLinks = tableWidth - comboIP.Margin.Right - radioSettingsLink.PreferredSize.Width;
            if (URLLabel.PreferredSize.Width + radioMapLink.PreferredSize.Width + 2 * px(8) > spaceForLocalLinks)
            {
                URLLabel.Text = RadioText("openBrowserShort", "Browser");
                radioMapLink.Text = RadioText("openMapShort", "Map");
            }
            int availableGap = spaceForLocalLinks - URLLabel.PreferredSize.Width - radioMapLink.PreferredSize.Width;
            int gap = Math.Min(px(14), Math.Max(0, availableGap / 2));
            URLLabel.Margin = radioMapLink.Margin = new Padding(0, px(2), gap, px(2));
            radioSettingsLink.Margin = new Padding(0, px(2), comboIP.Margin.Right, px(2));
            controllerTips.SetToolTip(URLLabel, browser);
            controllerTips.SetToolTip(radioMapLink, map);
            for(int row=0;row<tableLayoutPanel1.RowCount;row++)
            {
                int height=px(22);
                foreach(Control c in tableLayoutPanel1.Controls)if(tableLayoutPanel1.GetRow(c)==row)
                {
                    var label=c as Label;
                    if(label!=null){label.AutoSize=false;label.Dock=DockStyle.Fill;int col=tableLayoutPanel1.GetColumn(c);height=Math.Max(height,TextHeight(label.Text,label.Font,(int)(tableWidth*(col==0?.25f:.75f))-px(8))+px(4));}
                    else if(c==radioLinks)
                    {
                        int linksHeight = radioLinks.GetPreferredSize(new Size(tableWidth, 0)).Height;
                        height = Math.Max(height, linksHeight + px(4));
                    }
                    else height=Math.Max(height,c.PreferredSize.Height+px(4));
                }
                tableLayoutPanel1.RowStyles[row].SizeType=SizeType.Absolute;tableLayoutPanel1.RowStyles[row].Height=height;total+=height;
            }
            tableLayoutPanel1.SetBounds(px(8),head,tableWidth,total);return head+total+px(8);
        }
        private int ArrangeBindings(int width,int head,Func<int,int> px)
        {
            bindingBody.Visible=bindingsExpanded;
            if(!bindingsExpanded)return head+px(4);
            int bodyWidth=width-px(16),selectorHeight=Math.Max(px(28),controllerSelector.GetPreferredSize(new Size(bodyWidth,0)).Height);
            controllerSelector.Dock=DockStyle.None;controllerSelector.Anchor=AnchorStyles.Top|AnchorStyles.Left;controllerSelector.SetBounds(0,0,bodyWidth,selectorHeight);
            tableLayoutPanel2.Dock=DockStyle.None;tableLayoutPanel2.Anchor=AnchorStyles.Top|AnchorStyles.Left;tableLayoutPanel2.AutoSize=false;
            float[] columns={42,26,32};for(int i=0;i<3;i++){tableLayoutPanel2.ColumnStyles[i].SizeType=SizeType.Percent;tableLayoutPanel2.ColumnStyles[i].Width=columns[i];}
            int total=0;
            for(int row=0;row<tableLayoutPanel2.RowCount;row++)
            {
                int height=px(row==0?24:30);
                foreach(Control c in tableLayoutPanel2.Controls)if(tableLayoutPanel2.GetRow(c)==row && c is Label)
                {c.AutoSize=false;c.Dock=DockStyle.Fill;height=Math.Max(height,TextHeight(c.Text,c.Font,(int)(bodyWidth*.4f)-px(10))+px(6));}
                tableLayoutPanel2.RowStyles[row].SizeType=SizeType.Absolute;tableLayoutPanel2.RowStyles[row].Height=height;total+=height;
            }
            tableLayoutPanel2.SetBounds(0,selectorHeight+px(8),bodyWidth,total);
            bindingBody.SetBounds(px(8),head,bodyWidth,selectorHeight+px(8)+total);
            return head+bindingBody.Height+px(8);
        }
        private int ArrangePlugins(int width,int head,Func<int,int> px)
        {
            if(pluginBody==null)
            {
                pluginBody=new Panel();
                foreach(var b in new[]{installAtsButton,installEts2Button})
                {b.Parent?.Controls.Remove(b);pluginBody.Controls.Add(b);var icon=new PictureBox {SizeMode=PictureBoxSizeMode.Zoom};pluginIcons[b]=icon;pluginBody.Controls.Add(icon);}
                foreach(Control c in groupInstall.Controls.Cast<Control>().ToArray())if(c!=pluginsFold){groupInstall.Controls.Remove(c);c.Dispose();}
                groupInstall.Controls.Add(pluginBody);
            }
            pluginBody.Visible=!hasInstalledPlugin || pluginsExpanded;
            if(hasInstalledPlugin && !pluginsExpanded)return head+px(4);
            int bodyWidth=width-px(16),columns=bodyWidth>=px(360)?2:1,gap=px(8),cellWidth=(bodyWidth-(columns-1)*gap)/columns;
            int buttonWidth=cellWidth-px(28),common=px(44);
            foreach(var b in new[]{installAtsButton,installEts2Button})
            {
                SetPluginStatus(b, pluginStates.TryGetValue(b, out var installed) && installed);
                b.UseCompatibleTextRendering=false;b.UseMnemonic=false;b.AutoEllipsis=false;
                common=Math.Max(common,TextHeight(b.Text,b.Font,buttonWidth-px(16))+px(20));
            }
            int index=0;
            foreach(var b in new[]{installAtsButton,installEts2Button})
            {
                int x=(index%columns)*(cellWidth+gap),y=(index/columns)*(common+gap);var icon=pluginIcons[b];
                bool installed;icon.Image=pluginStates.TryGetValue(b,out installed)&&installed?Properties.Resources.check:null;
                icon.SetBounds(x,y,px(24),common);b.Image=null;b.Dock=DockStyle.None;b.Anchor=AnchorStyles.Top|AnchorStyles.Left;b.AutoSize=false;b.MinimumSize=Size.Empty;b.Padding=new Padding(px(6));b.TextAlign=ContentAlignment.MiddleCenter;b.SetBounds(x+px(28),y,buttonWidth,common);index++;
            }
            int rows=(2+columns-1)/columns;
            pluginBody.SetBounds(px(8),head,bodyWidth,rows*common+(rows-1)*gap);return head+pluginBody.Height+px(8);
        }
        private IEnumerable<Control> RadioSections()
        {
            yield return groupInfo;
            if(ShowRadioGroup)yield return radioGroup;
            if(!hasInstalledPlugin)yield return groupInstall;
            if(radioDetailsVisible)
            {
                yield return jointInputGroup;
                if(hasInstalledPlugin)yield return groupInstall;
            }
        }
        private int ArrangeRadioFooter()
        {
            if(radioFooter==null)return 0;
            float dpi=DeviceDpi/96f;Func<int,int> px=n=>(int)Math.Ceiling(n*dpi);
            int width=Math.Max(1,radioFooter.ClientSize.Width),gap=px(8);
            string title=radioDetailsVisible?RadioText("hideSettings","Hide settings"):RadioText("showSettings","Show settings");
            radioDetailsToggle.Text=title;radioDetailsToggle.AccessibleName=title;
            int buttonWidth=Math.Min(width,Math.Max(px(235),TextRenderer.MeasureText(title,radioDetailsToggle.Font).Width+px(24)));
            int buttonHeight=Math.Max(px(30),TextHeight(title,radioDetailsToggle.Font,buttonWidth-px(16))+px(12));
            radioDetailsToggle.SetBounds(Math.Max(0,(width-buttonWidth)/2),0,buttonWidth,buttonHeight);
            editCreditPanel.Visible=true;
            comboLang.Visible=true;
            RefreshEditCredit();
            int offset=buttonHeight+gap;
            int textWidth=TextRenderer.MeasureText(comboLang.Text??"",comboLang.Font).Width;
            foreach(var item in comboLang.Items)textWidth=Math.Max(textWidth,TextRenderer.MeasureText(Convert.ToString(item),comboLang.Font).Width);
            int languageWidth=Math.Min(width,Math.Max(px(160),textWidth+SystemInformation.VerticalScrollBarWidth+px(20)));
            int languageHeight=Math.Max(comboLang.PreferredHeight,comboLang.Font.Height+px(8));
            var bounds=RadioWindowLayout.FooterBounds(width,Size.Empty,MeasureEditCredit(width,gap),new Size(languageWidth,languageHeight),gap);
            for(int i=0;i<bounds.Length;i++)bounds[i].Offset(0,offset);
            editCreditPanel.Bounds=bounds[1];comboLang.Bounds=bounds[2];
            int attributionBottom=Math.Max(bounds[1].Bottom,bounds[2].Bottom);
            radioBuildVersion.Location=new Point(0,attributionBottom+gap/2);
            updateLink.Text=RadioText("checkUpdates","Check for updates");
            updateLink.Location=new Point(radioBuildVersion.Right+gap,radioBuildVersion.Top);
            // Native combo popups can open above the field at a screen edge;
            // their height is independent of this non-scrolling footer panel.
            var work=Screen.FromControl(this).WorkingArea;
            comboLang.DropDownWidth=Math.Max(comboLang.Width,Math.Min(textWidth+px(32),Math.Max(1,work.Width-px(32))));
            comboLang.DropDownHeight=Math.Max(comboLang.ItemHeight,Math.Min(px(240),work.Height/2));
            comboLang.BringToFront();
            return SetRadioFooterHeight(Math.Max(radioBuildVersion.Bottom,updateLink.Bottom)+gap);
        }
        private int SetRadioFooterHeight(int height)
        {
            int row=radioRoot.GetRow(radioFooter);
            if(row>=0 && row<radioRoot.RowStyles.Count && radioRoot.RowStyles[row].Height!=height+radioFooter.Margin.Vertical)
                radioRoot.RowStyles[row].Height=height+radioFooter.Margin.Vertical;
            return height;
        }
        private void PositionRadioPlayer()
        {
            float scale=DeviceDpi/96f;Func<int,int> px=n=>(int)Math.Ceiling(n*scale);
            int head=Math.Max(px(26),groupInfo.Font.Height+px(11)),width=Math.Max(1,radioGroup.Width-px(16));
            var content = new Rectangle(px(8), head, width, px(radioHeight));
            radioPlayerSurface.Bounds = content;

            pluginInstallHint.Text = RadioText("pluginRequired", "Please install at least one plugin");
            int padding = px(12);
            int hintWidth = Math.Min(content.Width, TextRenderer.MeasureText(pluginInstallHint.Text, pluginInstallHint.Font).Width + padding * 2);
            int hintHeight = Math.Min(content.Height, TextHeight(pluginInstallHint.Text, pluginInstallHint.Font, hintWidth - padding * 2) + px(16));
            pluginInstallHint.Padding = new Padding(padding, 0, padding, 0);
            pluginInstallHint.SetBounds(
                content.Left + (content.Width - hintWidth) / 2,
                content.Top + (content.Height - hintHeight) / 2,
                hintWidth, hintHeight);
            pluginInstallHint.BringToFront();
        }
        private void ArrangeRadioWindow()
        {
            if(WindowState==FormWindowState.Minimized){radioLayoutDirty=true;return;}
            if(radioStartupBuilding || arrangingRadio || radioGroup==null)return;arrangingRadio=true;SuspendLayout();
            try
            {
                float scale=DeviceDpi/96f;Func<int,int> px=n=>(int)Math.Ceiling(n*scale);var work=Screen.FromControl(this).WorkingArea;
                Size chrome=SizeFromClientSize(Size.Empty);
                int initialHeight=radioContentHeight>0?radioContentHeight:px(430);
                Rectangle initial=RadioWindowLayout.FitContent(Bounds,work,chrome,scale,radioDetailsVisible,initialHeight);
                if(initial.Width!=Width)Bounds=initial;
                if(radioRoot==null)
                {
                    RestoreBindingTable();
                    var kept=new Control[]{groupInfo,groupSettings,groupController,groupInstall,overlayGroup,comboLang,editCreditPanel,radioGroup};
                    foreach(var c in kept)if(c.Parent!=null)c.Parent.Controls.Remove(c);
                    foreach(Control c in Controls.Cast<Control>().ToArray()){Controls.Remove(c);c.Dispose();}
                    radioViewport=new RadioContentViewport {Dock=DockStyle.Fill};
                    Controls.Add(radioViewport);
                    radioRoot=new TableLayoutPanel {ColumnCount=2,RowCount=2,Padding=new Padding(px(10)),AutoScroll=false};
                    radioViewport.SetContent(radioRoot);
                    radioRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));radioRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));radioRoot.RowStyles.Add(new RowStyle(SizeType.Percent,100));radioRoot.RowStyles.Add(new RowStyle(SizeType.Absolute,px(74)));
                    radioLeft=new Panel {Dock=DockStyle.Fill};radioRoot.Controls.Add(radioLeft,0,0);radioLeft.SizeChanged+=(o,e)=>QueueRadioLayout(false);
                    foreach(var c in new[]{groupInfo,radioGroup,jointInputGroup,groupInstall}){c.Dock=DockStyle.None;c.Anchor=AnchorStyles.Top|AnchorStyles.Left;radioLeft.Controls.Add(c);}
                    groupSettings.Visible=false;groupController.Visible=false;jointInputGroup.Controls.Add(groupSettings);jointInputGroup.Controls.Add(groupController);
                    bindingBody=new Panel();jointInputGroup.Controls.Add(bindingBody);
                    controllerSelector.Parent?.Controls.Remove(controllerSelector);controllerSelector.AutoSize=false;bindingBody.Controls.Add(controllerSelector);
                    tableLayoutPanel2.Parent?.Controls.Remove(tableLayoutPanel2);bindingBody.Controls.Add(tableLayoutPanel2);
                    bindingsFold=FoldButton(jointInputGroup,()=>bindingsExpanded,v=>bindingsExpanded=v);pluginsFold=FoldButton(groupInstall,()=>pluginsExpanded,v=>pluginsExpanded=v);
                    overlayFrameHost=new Panel {Dock=DockStyle.Fill,Margin=radioLeft.Margin};
                    radioRoot.Controls.Add(overlayFrameHost,1,0);overlayFrameHost.SizeChanged+=(o,e)=>QueueRadioLayout(false);
                    overlayGroup.Dock=DockStyle.Top;overlayGroup.Margin=Padding.Empty;overlayFrameHost.Controls.Add(overlayGroup);
                    radioFooter=new Panel {Dock=DockStyle.Fill};var footer=radioFooter;radioRoot.Controls.Add(footer,0,1);radioRoot.SetColumnSpan(footer,2);
                    radioBuildVersion=new Label {Text=NgUpdater.DisplayVersion,AutoSize=true,UseMnemonic=false,
                        Font=editCredit.Font,ForeColor=SystemColors.GrayText,TabStop=false};
                    footer.Controls.Add(radioBuildVersion);
                    footer.Controls.Add(updateLink);
                    updateLink.Font=radioBuildVersion.Font;
                    updateLink.UseMnemonic=false;
                    footer.Controls.Add(editCreditPanel);footer.Controls.Add(comboLang);
                    // The language selector came from a docked designer cell. Reset
                    // those constraints before placing it in the independent footer.
                    comboLang.Dock=DockStyle.None;comboLang.Anchor=AnchorStyles.Top|AnchorStyles.Left;
                    comboLang.AutoSize=false;comboLang.MinimumSize=Size.Empty;comboLang.MaximumSize=Size.Empty;
                    comboLang.Margin=Padding.Empty;comboLang.IntegralHeight=false;comboLang.MaxDropDownItems=12;
                    radioDetailsToggle=new Button {Name="radioDetailsToggle",Font=groupInfo.Font,UseMnemonic=false};
                    ServerWindowAppearance.StyleButton(radioDetailsToggle);
                    footer.Controls.Add(radioDetailsToggle);radioDetailsToggle.Click+=(o,e)=>ToggleRadioDetails();
                    footer.Resize+=(o,e)=>ArrangeRadioFooter();
                    radioViewport.TrackFocus(radioRoot);
                    ApplyServerWindowAppearance();
                    ApplyPluginAvailability();
                }
                radioViewport.SizeContent(radioContentHeight);
                radioRoot.SuspendLayout();
                bool narrow=radioDetailsVisible && ClientSize.Width<px(1160);
                bool singleColumn=!radioDetailsVisible || narrow;
                radioRoot.ColumnStyles[0].Width=singleColumn?100:50;radioRoot.ColumnStyles[1].Width=singleColumn?0:50;
                overlayFrameHost.Visible=jointInputGroup.Visible=radioDetailsVisible;
                groupInstall.Visible=radioDetailsVisible || !hasInstalledPlugin;
                overlayGroup.MinimumSize=Size.Empty;
                // Rebuild the grid structure only when crossing the narrow-window
                // breakpoint. Ordinary resize/restore keeps the same rows alive.
                int rows=narrow?3:2;
                if(radioRoot.RowCount!=rows || radioRoot.RowStyles.Count!=rows || radioRoot.RowStyles[0].SizeType!=SizeType.Absolute)
                {
                    radioRoot.RowStyles.Clear();radioRoot.RowCount=rows;
                    radioRoot.RowStyles.Add(new RowStyle(SizeType.Absolute,px(650)));
                    if(narrow)radioRoot.RowStyles.Add(new RowStyle(SizeType.Absolute,px(600)));
                    radioRoot.RowStyles.Add(new RowStyle(SizeType.Absolute,px(74)));
                }
                radioRoot.SetCellPosition(overlayFrameHost,new TableLayoutPanelCellPosition(narrow?0:1,narrow?1:0));radioRoot.SetColumnSpan(overlayFrameHost,narrow?2:1);radioRoot.SetCellPosition(radioFooter,new TableLayoutPanelCellPosition(0,narrow?2:1));
                int width=Math.Max(px(250),radioLeft.Width-px(8)),head=Math.Max(px(26),groupInfo.Font.Height+px(11));
                radioMeasuredPanelWidth=radioLeft.Width;
                radioGroup.Text="Radio Player";jointInputGroup.Text=RadioText("bindings","Keyboard & controller");
                foreach(Control c in radioLeft.Controls)c.Width=width;
                groupInfo.Height=ArrangeInfo(width,head,px);
                radioGroup.Height=head+px(radioHeight)+px(8);PositionRadioPlayer();
                if(radioDetailsVisible)
                {
                    jointInputGroup.Height=ArrangeBindings(width,head,px);
                    PlaceFold(bindingsFold,jointInputGroup,bindingsExpanded,head,px);
                }
                if(radioDetailsVisible || !hasInstalledPlugin)
                {
                    groupInstall.Text=RadioText("pluginSection","Install plugin");
                    groupInstall.Height=ArrangePlugins(width,head,px);
                    pluginsFold.Visible=hasInstalledPlugin;
                    if(hasInstalledPlugin)PlaceFold(pluginsFold,groupInstall,pluginsExpanded,head,px);
                }
                int y=0;foreach(var c in RadioSections()){c.Location=new Point(0,y);y+=c.Height+px(8);}
                // Both outer frames use the same content span, not the stretched grid row.
                int naturalSpan=Math.Max(0,y-px(8));
                int sharedSpan=naturalSpan;
                if(radioDetailsVisible)
                {
                    int overlayMinimum=Math.Max(px(560),overlayGroup.Height-overlayPreview.Height+overlayPreview.MinimumContentHeight);
                    sharedSpan=RadioWindowLayout.AlignedColumnHeight(naturalSpan,overlayMinimum);
                    if(!narrow && hasInstalledPlugin)groupInstall.Height+=sharedSpan-naturalSpan;
                    overlayGroup.Height=sharedSpan;
                }
                int leftRow=(narrow?naturalSpan:sharedSpan)+radioLeft.Margin.Vertical;
                int rightRow=radioDetailsVisible?sharedSpan+overlayFrameHost.Margin.Vertical:0;
                radioRoot.RowStyles[0].Height=narrow?leftRow:Math.Max(leftRow,rightRow);
                if(narrow)radioRoot.RowStyles[1].Height=rightRow;
                foreach(var pair in bindingClear){pair.Value.AccessibleName=RadioText("clear","Clear binding");controllerTips.SetToolTip(pair.Value,RadioText("clear","Clear binding"));}
                if(radioDetailsVisible)RefreshControllerFields();
                int footerHeight=ArrangeRadioFooter();
                radioContentHeight=(int)radioRoot.RowStyles[0].Height+(narrow?rightRow:0)+
                    footerHeight+radioFooter.Margin.Vertical+radioRoot.Padding.Vertical;
                // Keep oversized content reachable without enabling native scrollbars.
                radioViewport.SizeContent(radioContentHeight);
                Rectangle fitted=RadioWindowLayout.FitContent(Bounds,work,chrome,scale,radioDetailsVisible,radioContentHeight);
                if(Bounds!=fitted)Bounds=fitted;
            }
            finally{if(radioRoot!=null)radioRoot.ResumeLayout(true);ResumeLayout(true);arrangingRadio=false;}
            radioLastLayoutClientSize=ClientSize;radioLastLayoutDpi=DeviceDpi;
            radioLastLayoutWorkingArea=Screen.FromControl(this).WorkingArea;radioLayoutDirty=false;
            if(radioMeasuredPanelWidth!=radioLeft.Width)QueueRadioLayout(false);
        }
    }

    // Moving the content inside a clipped panel avoids native scrollbars and keeps
    // the available layout width stable as the window expands and collapses.
    internal sealed class RadioContentViewport : Panel
    {
        private Control content;
        private int contentHeight,offset;
        internal void SetContent(Control value)
        {
            content=value;
            Controls.Add(content);
            SizeContent(0);
        }
        internal void SizeContent(int height)
        {
            contentHeight=Math.Max(0,height);
            if(content==null)return;
            SetOffset(offset);
            content.Size=new Size(ClientSize.Width,Math.Max(contentHeight,ClientSize.Height));
        }
        internal void ResetOffset(){SetOffset(0);}
        private void SetOffset(int value)
        {
            offset=Math.Max(0,Math.Min(value,contentHeight-ClientSize.Height));
            if(content!=null)content.Location=new Point(0,-offset);
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SizeContent(contentHeight);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if(contentHeight<=ClientSize.Height)return;
            var handled=e as HandledMouseEventArgs;
            if(handled!=null && handled.Handled)return;
            int lines=SystemInformation.MouseWheelScrollLines;
            int step=lines<0?ClientSize.Height:lines*Math.Max(1,Font.Height);
            SetOffset(offset-(int)Math.Round(e.Delta*step/120.0));
            if(handled!=null)handled.Handled=true;
        }
        internal void TrackFocus(Control branch)
        {
            branch.Enter+=RevealOnFocus;
            branch.ControlAdded+=(sender,args)=>TrackFocus(args.Control);
            foreach(Control child in branch.Controls)TrackFocus(child);
        }
        private void RevealOnFocus(object sender,EventArgs e)
        {
            var child=sender as Control;
            if(child==null || !child.CanSelect || child.HasChildren || contentHeight<=ClientSize.Height || !IsHandleCreated)return;
            var bounds=RectangleToClient(child.RectangleToScreen(child.ClientRectangle));
            if(bounds.Top<0)SetOffset(offset+bounds.Top);
            else if(bounds.Bottom>ClientSize.Height)SetOffset(offset+Math.Min(bounds.Top,bounds.Bottom-ClientSize.Height));
        }
    }

    internal static class RadioWindowLayout
    {
        internal static Rectangle FitContent(Rectangle current,Rectangle work,Size chrome,float dpi,
            bool details,int contentHeight)
        {
            int width=(int)Math.Ceiling((details?1320:620)*dpi)+chrome.Width;
            int height=Math.Max(1,contentHeight)+chrome.Height;
            int margin=(int)Math.Ceiling(16*dpi);
            return FitWindow(new Rectangle(current.Location,new Size(width,height)),work,margin);
        }

        internal static Rectangle[] FooterBounds(int width,Size branding,Size credit,Size language,int gap)
        {
            width=Math.Max(1,width);gap=Math.Max(0,gap);
            var logo=new Rectangle(Math.Max(0,(width-branding.Width)/2),0,branding.Width,branding.Height);
            var author=new Rectangle(Math.Max(0,(width-credit.Width)/2),branding.IsEmpty?0:logo.Bottom+gap,credit.Width,credit.Height);
            int fieldWidth=Math.Min(width,Math.Max(1,language.Width));
            int fieldHeight=Math.Max(1,language.Height);
            int x=width-fieldWidth,y=gap/2;
            if(x<Math.Max(branding.IsEmpty?0:logo.Right,author.Right)+gap)y=author.Bottom+gap;
            return new[]{logo,author,new Rectangle(x,y,fieldWidth,fieldHeight)};
        }
        internal static int AlignedColumnHeight(int leftSpan,int overlayMinimum)
        {return Math.Max(leftSpan,overlayMinimum);}
        internal static Rectangle FitWindow(Rectangle requested,Rectangle work,int margin)
        {
            // A margin is best effort on exceptionally small working areas.
            int xGap=Math.Min(Math.Max(0,margin),Math.Max(0,(work.Width-1)/2));
            int yGap=Math.Min(Math.Max(0,margin),Math.Max(0,(work.Height-1)/2));
            int width=Math.Max(1,Math.Min(requested.Width,work.Width-2*xGap));
            int height=Math.Max(1,Math.Min(requested.Height,work.Height-2*yGap));
            return new Rectangle(Math.Max(work.Left+xGap,Math.Min(requested.X,work.Right-xGap-width)),Math.Max(work.Top+yGap,Math.Min(requested.Y,work.Bottom-yGap-height)),width,height);
        }
        internal static string PluginCaption(string translated,string game)
        {
            string text=(translated??"").Trim();
            // Some existing translations contain only the action, others include
            // the game already. Preserve that translation and show the game once.
            return text.IndexOf(game,StringComparison.OrdinalIgnoreCase)>=0?text:text.Length==0?game:text+Environment.NewLine+game;
        }
    }
}
