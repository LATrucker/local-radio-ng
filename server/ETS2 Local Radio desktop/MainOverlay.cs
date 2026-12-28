using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;
using OverlayPacket=Capture.Hook.Common.Overlay;

namespace ETS2_Local_Radio_server
{
    public partial class Main
    {
        private GroupBox overlayGroup;
        private ComboBox overlayProfile,overlayMode,overlayLayout;
        private Label overlayProfileLabel;
        private NumericUpDown overlaySize;
        private TrackBar overlaySizeSlider;
        private bool overlaySizeSync,overlayLiveReady;
        private Timer overlaySaveTimer;
        private bool overlaySavePending,overlaySaveFailed,overlaySaved;
        private Label overlaySaveLabel,overlayDialogSaveLabel;
        private CheckBox overlayEts2Locations,overlayStationNames;
        private Label overlayEts2LocationsHelp;
        private TextBox overlayKey,overlayButton,bestReceptionKey,bestReceptionButton,preferFavouriteKey,preferFavouriteButton;
        private TextBox switchBandKey,switchBandButton;
        private Label bestReceptionLabel,preferFavouriteLabel,switchBandLabel;
        private Button overlayInformationButton,overlaySizeReset;
        private NumericUpDown overlayDuration;
        private CheckBox overlayBriefChange;
        private Label overlayDurationLabel;
        private static readonly string[] OverlayProfileChoices = { Settings.SharedOverlayProfile, "ets2", "ats" };
        private string overlayEditingProfile = Settings.SharedOverlayProfile;
        private bool overlayProfilePicked, overlayInformationOpen;
        private Label overlayLayoutLabel,overlayToggleLabel,overlayModeLabel,overlaySizeLabel,overlayPreviewLabel;
        private OverlayPreview overlayPreview;
        private OverlayOptions overlayDraft;
        private bool overlayFilling;
        private const string OriginalAuthor = "Koenvh";
        private const string OriginalRepositoryUrl = "https://github.com/Koenvh1/ets2-local-radio";
        private const string CreditAuthor = "LATrucker";
        private const string CreditFormat = "Original by {original} · Enhanced by {enhanced}";
        private Panel editCreditPanel;
        private LinkLabel editCredit;
        private string editCreditTranslation;
        private TabControl overlayTabs;
        private float[] fixedGroupHeights;
        private sealed class BindingCell {internal Control Control;internal int Column,Row;}
        private List<BindingCell> bindingCells;

        private string languageCacheKey;
        private JObject languageCache;

        private JObject CurrentServerLanguage()
        {
            // Read the selected translation once, rather than reopening the file
            // for every label while preparing the controls.
            if(!String.Equals(languageCacheKey,Settings.Language,StringComparison.Ordinal))
            {
                languageCacheKey=Settings.Language;languageCache=null;
                try{languageCache=new Language(Settings.Language).GetFile() as JObject;}catch{}
            }
            return languageCache;
        }

        private string OverlayText(string key,string en,string de)
        {
            var token=CurrentServerLanguage()?["overlay-"+key];
            return token!=null && token.Type==JTokenType.String?(string)token:OverlayLanguages.Get(Settings.Language,key,en);
        }
        private void InitialiseOverlayControls()
        {
            float uiScale=DeviceDpi/96f;
            int bindingExtra=(int)Math.Ceiling(125*uiScale);
            int initialSettingsHeight=groupSettings.Height;
            if (Settings.SeparateOverlayProfiles)
                overlayEditingProfile = Settings.IsOverlayGame(currentGame) ? currentGame : "ats";
            overlayDraft=OverlayDesign.OriginalAppearance?new OverlayOptions {Mode=Settings.Overlay?"change":"off"}:Settings.OptionsForGame(overlayEditingProfile);
            overlayKey=new TextBox {ReadOnly=true,ShortcutsEnabled=false,Dock=DockStyle.Fill,Text=Settings.OverlayKey};
            overlayButton=new TextBox {ReadOnly=true,ShortcutsEnabled=false,Dock=DockStyle.Fill,Text=Settings.OverlayButton};
            overlayToggleLabel=new Label {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoSize=true};
            bestReceptionKey=new TextBox {ReadOnly=true,ShortcutsEnabled=false,Dock=DockStyle.Fill,Text=Settings.BestReceptionKey};
            bestReceptionButton=new TextBox {ReadOnly=true,ShortcutsEnabled=false,Dock=DockStyle.Fill,Text=Settings.BestReceptionButton};
            bestReceptionLabel=new Label {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoSize=true};
            preferFavouriteKey=new TextBox {ReadOnly=true,ShortcutsEnabled=false,Dock=DockStyle.Fill,Text=Settings.PreferFavouriteKey};
            preferFavouriteButton=new TextBox {ReadOnly=true,ShortcutsEnabled=false,Dock=DockStyle.Fill};
            preferFavouriteLabel=new Label {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoSize=true};
            switchBandKey=new TextBox {ReadOnly=true,ShortcutsEnabled=false,Dock=DockStyle.Fill,Text=Settings.SwitchBandKey};
            switchBandButton=new TextBox {ReadOnly=true,ShortcutsEnabled=false,Dock=DockStyle.Fill};
            switchBandLabel=new Label {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoSize=true};
            tableLayoutPanel2.SuspendLayout();
            tableLayoutPanel2.RowCount=13;
            tableLayoutPanel2.SetRow(saveButton,12);
            foreach(Control field in new Control[]{goToFavouriteKeyLabel,goToFavouriteKeyTextbox,goToFavouriteButtonTextbox})tableLayoutPanel2.SetRow(field,8);
            while(tableLayoutPanel2.RowStyles.Count<tableLayoutPanel2.RowCount)tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Absolute,35));
            for(int row=7;row<12;row++)tableLayoutPanel2.RowStyles[row]=new RowStyle(SizeType.Absolute,30*uiScale);
            tableLayoutPanel2.RowStyles[12]=new RowStyle(SizeType.Absolute,38*uiScale);
            tableLayoutPanel2.Controls.Add(preferFavouriteLabel,0,7);tableLayoutPanel2.Controls.Add(preferFavouriteKey,1,7);tableLayoutPanel2.Controls.Add(preferFavouriteButton,2,7);
            tableLayoutPanel2.Controls.Add(bestReceptionLabel,0,9);tableLayoutPanel2.Controls.Add(bestReceptionKey,1,9);tableLayoutPanel2.Controls.Add(bestReceptionButton,2,9);
            tableLayoutPanel2.Controls.Add(switchBandLabel,0,10);tableLayoutPanel2.Controls.Add(switchBandKey,1,10);tableLayoutPanel2.Controls.Add(switchBandButton,2,10);
            tableLayoutPanel2.Controls.Add(overlayToggleLabel,0,11);tableLayoutPanel2.Controls.Add(overlayKey,1,11);tableLayoutPanel2.Controls.Add(overlayButton,2,11);
            tableLayoutPanel2.Height+=bindingExtra;groupSettings.Height+=bindingExtra;tableLayoutPanel2.ResumeLayout();
            bestReceptionKey.KeyDown+=keyInput;bestReceptionKey.KeyDown+=removeBinding;bestReceptionButton.KeyDown+=removeBinding;
            switchBandKey.KeyDown+=keyInput;switchBandKey.KeyDown+=removeBinding;switchBandButton.KeyDown+=removeBinding;
            overlayKey.KeyDown+=keyInput;overlayKey.KeyDown+=removeBinding;overlayButton.KeyDown+=removeBinding;

            overlayProfile = new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill };
            overlayProfileLabel = new Label();
            overlayLayout=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
            overlayLayoutLabel=new Label();
            overlayInformationButton=new Button {AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Anchor=AnchorStyles.Left,MinimumSize=Size.Empty,Padding=new Padding(8,1,8,1),Margin=new Padding(6,0,0,0)};
            overlayMode=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
            overlaySize=new NumericUpDown {Minimum=25,Maximum=200,Value=overlayDraft.Size,DecimalPlaces=0,Increment=1,Dock=DockStyle.Fill};
            overlaySizeSlider=new TrackBar {Minimum=25,Maximum=200,Value=overlayDraft.Size,TickStyle=TickStyle.None,SmallChange=1,LargeChange=5,AutoSize=false,Height=(int)Math.Ceiling(26*uiScale),Dock=DockStyle.Fill,Margin=Padding.Empty};
            var sizeInput=new TableLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,ColumnCount=4,RowCount=2,Margin=Padding.Empty,Padding=Padding.Empty};
            for(int i=0;i<4;i++)sizeInput.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute));
            sizeInput.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sizeInput.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            overlaySizeReset=new Button {AutoSize=true,Anchor=AnchorStyles.Right,Margin=new Padding(6,0,0,0)};
            overlaySizeReset.Click+=(o,e)=>{if(ConfirmOverlayReset(this))SetOverlaySize(100);};
            var percentLabel=new Label {Text="%",AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(3,0,0,0)};
            sizeInput.Controls.Add(overlaySizeReset,3,0);
            sizeInput.Controls.Add(overlaySizeSlider,0,0);sizeInput.Controls.Add(overlaySize,1,0);sizeInput.Controls.Add(percentLabel,2,0);
            overlayDuration=new NumericUpDown {Minimum=2,Maximum=15,Value=overlayDraft.DurationSeconds,Dock=DockStyle.Fill};
            overlayBriefChange=new CheckBox {AutoSize=true,Dock=DockStyle.Top,Checked=overlayDraft.ShowOnStationChange};
            overlayDurationLabel=new Label();
            overlayModeLabel=new Label();overlaySizeLabel=new Label();overlayPreviewLabel=new Label();
            var grid=new TableLayoutPanel {Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=2,Padding=new Padding(8)};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute));
            Label[] labels={overlayProfileLabel,overlayModeLabel,overlayLayoutLabel,overlaySizeLabel,overlayDurationLabel};
            Control[] inputs={overlayProfile,overlayMode,overlayLayout,sizeInput,overlayDuration};
            for(int i=0;i<inputs.Length;i++) {labels[i].Dock=DockStyle.Fill;labels[i].AutoSize=true;labels[i].TextAlign=ContentAlignment.MiddleLeft;grid.Controls.Add(labels[i],0,i);inputs[i].Margin=new Padding(0,2,0,4);labels[i].Margin=new Padding(0,2,8,4);grid.Controls.Add(inputs[i],1,i);grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));}
            overlayBriefChange.Margin = new Padding(0, 2, 0, 4);
            overlayEts2Locations = new CheckBox { AutoSize = true, Dock = DockStyle.Top,
                Checked = overlayDraft.LocalizeEts2Locations, Margin = new Padding(0, 0, 0, 2) };
            overlayEts2LocationsHelp = new Label { AutoSize = true, Dock = DockStyle.Top,
                ForeColor = SystemColors.GrayText, UseMnemonic = false, Margin = new Padding(18, 0, 0, 4) };
            overlayStationNames = new CheckBox { AutoSize = true, Dock = DockStyle.Top,
                Checked = overlayDraft.LocalizeStationNames, Margin = new Padding(0, 0, 0, 2) };
            Control[] sharedRows = { overlayBriefChange, overlayEts2Locations, overlayEts2LocationsHelp, overlayStationNames };
            for (int i = 0; i < sharedRows.Length; i++)
            {
                grid.Controls.Add(sharedRows[i], 0, inputs.Length + i);
                grid.SetColumnSpan(sharedRows[i], 2);
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            overlayPreview=new OverlayPreview {Dock=DockStyle.Fill,MinimumSize=new Size(0,(int)(170*uiScale)),Margin=new Padding(8)};
            if (!OverlayDesign.OriginalAppearance) overlayPreview.EnablePositionSelection(SetOverlayPosition);
            overlayPreview.EnableReset(ResetOverlayDefaults);
            overlayPreview.SetCustomizeButton(overlayInformationButton);
            ConfigureOverlayPreviewGame(overlayPreview);
            overlayPreviewLabel.AutoSize=true;overlayPreviewLabel.Dock=DockStyle.Top;overlayPreviewLabel.Margin=new Padding(8,0,8,0);
            overlaySaveLabel=CreateOverlaySaveLabel();
            var flow=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(3)};
            flow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute));
            flow.RowStyles.Add(new RowStyle(SizeType.AutoSize));flow.RowStyles.Add(new RowStyle(SizeType.AutoSize));flow.RowStyles.Add(new RowStyle(SizeType.AutoSize));flow.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            flow.Controls.Add(overlaySaveLabel,0,0);flow.Controls.Add(grid,0,1);flow.Controls.Add(overlayPreviewLabel,0,2);flow.Controls.Add(overlayPreview,0,3);

            void FitOverlayWidth()
            {
                // Fit the columns to the containing pane. Autosize can then grow rows for translated text without widening the preview.
                int width=Math.Max(1,flow.ClientSize.Width-flow.Padding.Horizontal);
                int gridWidth=Math.Max(2,width-grid.Margin.Horizontal-grid.Padding.Horizontal);
                int labelWidth=(int)(gridWidth*.48);
                int inputWidth=gridWidth-labelWidth;
                flow.SuspendLayout();
                grid.SuspendLayout();
                sizeInput.SuspendLayout();
                try
                {
                    flow.ColumnStyles[0].Width=width;
                    grid.ColumnStyles[0].Width=labelWidth;
                    grid.ColumnStyles[1].Width=inputWidth;
                    foreach(var label in labels)
                        label.MaximumSize=new Size(Math.Max(1,labelWidth-label.Margin.Horizontal),0);
                    foreach(var row in sharedRows)
                        row.MaximumSize=new Size(Math.Max(1,gridWidth-row.Margin.Horizontal),0);
                    foreach(var label in new[]{overlaySaveLabel,overlayPreviewLabel})
                        label.MaximumSize=new Size(Math.Max(1,width-label.Margin.Horizontal),0);

                    // Keep the numeric input and slider usable on a narrow pane by moving the reset button below them.
                    int numberWidth=(int)Math.Ceiling(70*DeviceDpi/96f);
                    int unitWidth=percentLabel.GetPreferredSize(Size.Empty).Width+percentLabel.Margin.Horizontal;
                    int resetWidth=overlaySizeReset.GetPreferredSize(Size.Empty).Width+overlaySizeReset.Margin.Horizontal;
                    bool wrap=inputWidth-numberWidth-unitWidth-resetWidth<(int)Math.Ceiling(70*DeviceDpi/96f);
                    sizeInput.ColumnStyles[0].Width=Math.Max(1,inputWidth-numberWidth-unitWidth-(wrap?0:resetWidth));
                    sizeInput.ColumnStyles[1].Width=numberWidth;
                    sizeInput.ColumnStyles[2].Width=unitWidth;
                    sizeInput.ColumnStyles[3].Width=wrap?0:resetWidth;
                    sizeInput.SetCellPosition(overlaySizeReset,new TableLayoutPanelCellPosition(wrap?0:3,wrap?1:0));
                    sizeInput.SetColumnSpan(overlaySizeReset,wrap?4:1);
                }
                finally
                {
                    sizeInput.ResumeLayout(true);
                    grid.ResumeLayout(true);
                    flow.ResumeLayout(true);
                }
            }
            flow.SizeChanged+=(sender,args)=>FitOverlayWidth();
            overlaySizeReset.TextChanged+=(sender,args)=>FitOverlayWidth();
            // This existing button saves key/controller bindings only. Overlay
            // controls are live and have no Save button in their preview.
            saveButton.Dock=DockStyle.Fill;saveButton.MinimumSize=Size.Empty;
            overlayGroup=new ServerSection() {Height=(int)Math.Ceiling(435*uiScale),Font=groupSettings.Font,Padding=new Padding(6)};overlayGroup.Controls.Add(flow);
            // Keep the backing selection owned by the form; its visible editor
            // now lives in the Information dialog and uses the same draft.

            InitialiseEditCredit();
            RefreshEditCredit();
            fixedGroupHeights=new[]{groupInfo.Height/uiScale,groupSettings.Height/uiScale,groupController.Height/uiScale,groupInstall.Height/uiScale};
            bindingCells=tableLayoutPanel2.Controls.Cast<Control>().Select(c=>new BindingCell {Control=c,Column=tableLayoutPanel2.GetColumn(c),Row=tableLayoutPanel2.GetRow(c)}).ToList();
            ArrangeFixedOverlayWindow();
            DpiChanged+=(o,e)=>BeginInvoke(new Action(ArrangeFixedOverlayWindow));
            RefreshOverlayLanguage();
            overlayProfile.SelectedIndexChanged += (s,e) =>
            {
                if (!overlayFilling && overlayProfile.SelectedIndex >= 0)
                    PickOverlayProfile(OverlayProfileChoices[overlayProfile.SelectedIndex]);
            };
            overlayLayout.SelectedIndexChanged+=(s,e)=>OverlayDraftChanged();
            overlayInformationButton.Click+=(s,e)=>EditOverlayInformation();
            overlayMode.SelectedIndexChanged+=(s,e)=>OverlayDraftChanged();
            overlayEts2Locations.CheckedChanged+=(s,e)=>
            {
                if(overlayFilling)return;
                Settings.SetEts2LocationLocalization(overlayEts2Locations.Checked);
                overlayDraft.LocalizeEts2Locations=overlayEts2Locations.Checked;
                OverlayDesign.ApplySettings();
                QueueOverlaySave();
                UpdateOverlayPreview();
            };
            overlayStationNames.CheckedChanged+=(s,e)=>
            {
                if(overlayFilling)return;
                Settings.SetStationNameLocalization(overlayStationNames.Checked);
                overlayDraft.LocalizeStationNames=overlayStationNames.Checked;
                OverlayDesign.ApplySettings();
                QueueOverlaySave();
                UpdateOverlayPreview();
            };
            overlaySize.ValueChanged+=(s,e)=>SetOverlaySize((int)overlaySize.Value);
            overlaySize.TextChanged+=(s,e)=>
            {
                int value;if(!overlayFilling && !overlaySizeSync && Int32.TryParse(overlaySize.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.CurrentCulture,out value) && value>=25 && value<=200)SetOverlaySize(value);
            };
            overlaySizeSlider.ValueChanged+=(s,e)=>SetOverlaySize(overlaySizeSlider.Value);
            overlayDuration.ValueChanged+=(s,e)=>OverlayDraftChanged();overlayBriefChange.CheckedChanged+=(s,e)=>OverlayDraftChanged();
            overlaySaveTimer=new Timer {Interval=350};
            overlaySaveTimer.Tick+=(s,e)=>FlushOverlayOptions();
            FormClosing+=(s,e)=>FlushOverlayOptions(true);
            FormClosed+=(s,e)=>overlaySaveTimer.Dispose();
            overlayLiveReady=true;UpdateOverlayPreview();
        }

        private void FillOverlayProfileChoices(ComboBox selector)
        {
            selector.Items.Clear();
            selector.Items.AddRange(new object[] { OverlayText("profile-shared","Both games","Beide Spiele"), "ETS2", "ATS" });
            selector.AccessibleName = overlayProfileLabel.Text;
            selector.SelectedIndex = Array.IndexOf(OverlayProfileChoices, overlayEditingProfile);
        }

        private void ConfigureOverlayPreviewGame(OverlayPreview preview)
        {
            bool shared = overlayEditingProfile == Settings.SharedOverlayProfile;
            preview.SetGame(shared ? currentGame : overlayEditingProfile, shared);
        }

        private void PickOverlayProfile(string profile)
        {
            overlayProfilePicked = profile != Settings.SharedOverlayProfile;
            if (Settings.SetSeparateOverlayProfiles(overlayProfilePicked))
            {
                OverlayDesign.ApplySettings();
                QueueOverlaySave();
            }
            ShowOverlayProfile(profile);
        }

        private void ShowOverlayProfile(string profile)
        {
            overlayEditingProfile = profile;
            overlayDraft = Settings.OptionsForGame(profile);
            overlayFilling = true;
            try
            {
                overlayProfile.SelectedIndex = Array.IndexOf(OverlayProfileChoices, profile);
                FillOverlayDraft();
                ConfigureOverlayPreviewGame(overlayPreview);
            }
            finally { overlayFilling = false; }
            UpdateOverlayPreview();
        }

        private void UpdateOverlayForRunningGame()
        {
            OverlayDesign.ApplySettings();
            if (overlayEditingProfile == Settings.SharedOverlayProfile)
                ConfigureOverlayPreviewGame(overlayPreview);
            else if (!overlayProfilePicked && !overlayInformationOpen && Settings.IsOverlayGame(currentGame))
                ShowOverlayProfile(currentGame);
        }
        private void SetOverlaySize(int percent)
        {
            if(overlayFilling || overlaySizeSync)return;
            overlaySizeSync=true;
            try{overlaySize.Value=percent;overlaySizeSlider.Value=percent;overlayDraft.SizeChosen=true;}
            finally{overlaySizeSync=false;}
            OverlayDraftChanged();
        }
        private void InitialiseEditCredit()
        {
            // A single label lets the translated attribution wrap and keeps both links keyboard accessible.
            var font = new Font(groupSettings.Font.FontFamily, 7.5f, FontStyle.Regular, GraphicsUnit.Point);
            editCreditPanel = new Panel
            {
                AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty,
                Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
            editCredit = new LinkLabel
            {
                Name = "overlayEditCredit", Dock = DockStyle.Fill, AutoSize = false, UseMnemonic = false,
                UseCompatibleTextRendering = true, TextAlign = ContentAlignment.MiddleLeft,
                Font = font, BackColor = Color.Transparent, ForeColor = SystemColors.GrayText, LinkColor = SystemColors.HotTrack,
                LinkBehavior = LinkBehavior.AlwaysUnderline, TabStop = true, Margin = Padding.Empty
            };
            editCredit.LinkClicked += (sender, args) =>
            {
                if (args.Link.LinkData is string url) OpenCreditLink(url);
            };
            editCreditPanel.Controls.Add(editCredit);
            editCreditPanel.Disposed += (sender, args) => font.Dispose();
        }

        private void OpenCreditLink(string url)
        {
            try { OpenBrowserLink(url); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException ||
                ex is System.Security.SecurityException)
            {
                MessageBox.Show(this, RadioText("settingsManual", "Open this address in your browser") +
                    Environment.NewLine + url, Text);
            }
        }

        private void RefreshEditCredit()
        {
            string template = OverlayLanguages.Get(Settings.Language, "edit-credit", CreditFormat);
            if (!template.Contains("{original}") || !template.Contains("{enhanced}")) template = CreditFormat;
            string text = template.Replace("{original}", OriginalAuthor).Replace("{enhanced}", CreditAuthor);
            if (editCreditTranslation == text) return;
            editCreditTranslation = text;
            SetCreditText(text);
        }

        private void SetCreditText(string text)
        {
            if (editCredit.Text == text && editCredit.Links.Count == 2) return;
            editCredit.Text = text;
            editCredit.Links.Clear();
            editCredit.Links.Add(editCredit.Text.IndexOf(OriginalAuthor, StringComparison.Ordinal), OriginalAuthor.Length, OriginalRepositoryUrl);
            editCredit.Links.Add(editCredit.Text.IndexOf(CreditAuthor, StringComparison.Ordinal), CreditAuthor.Length, NgUpdater.RepositoryUrl);
            editCredit.TabStop = true;
        }

        private Size MeasureEditCredit(int width, int gap)
        {
            int available = Math.Max(1, width - gap * 2);
            int textWidth = Math.Max(1, available - gap);
            using (var graphics = editCredit.CreateGraphics())
            {
                string text = editCreditTranslation;
                // Keep each attribution together when the complete credit needs a second line.
                if (graphics.MeasureString(text, editCredit.Font).Width > textWidth)
                    text = text.Replace(" · ", Environment.NewLine);
                SetCreditText(text);
                SizeF measured = graphics.MeasureString(text, editCredit.Font, new SizeF(textWidth, 10000));
                return new Size(Math.Min(available, (int)Math.Ceiling(measured.Width) + gap),
                    (int)Math.Ceiling(measured.Height) + Math.Max(4, gap / 2));
            }
        }

        private void SetOverlayPosition(string position)
        {
            overlayDraft.Position = position;
            overlayDraft.PositionChosen = true;
            UpdateOverlayPreview();
        }
        private void ApplyLiveOverlayOptions()
        {
            if(!overlayLiveReady || overlayFilling || radioStartupBuilding || OverlayDesign.OriginalAppearance)return;
            var next=overlayDraft.Copy();next.Validate();
            var current=Settings.OptionsForGame(overlayEditingProfile);
            if(next.ConfigurationKey==current.ConfigurationKey)return;
            Settings.SetOverlayOptions(overlayEditingProfile,next);
            OverlayDesign.ApplySettings();
            QueueOverlaySave();
        }

        private void QueueOverlaySave()
        {
            // Rendering is immediate. Coalesce disk writes while dragging, and
            // flush the last value on close without saving unrelated drafts.
            overlaySavePending=true;overlaySaveFailed=false;overlaySaveTimer.Stop();overlaySaveTimer.Start();
            UpdateOverlaySaveStatus();
        }
        private void FlushOverlayOptions(bool closing=false)
        {
            if(overlaySaveTimer==null)return;overlaySaveTimer.Stop();
            if(!overlaySavePending)return;
            try{Settings.SaveOverlayOptions();overlaySavePending=false;overlaySaveFailed=false;overlaySaved=true;}
            catch(Exception ex)
            {
                overlaySaveFailed=true;
                Log.Error(LogEvent.OverlaySettingsError, ex);
                UpdateOverlaySaveStatus();
                if(closing)
                    MessageBox.Show(this,ControllerText("save-error","Settings could not be saved.")+"\n"+ex.Message);
            }
            UpdateOverlaySaveStatus();
        }

        private Label CreateOverlaySaveLabel()
        {
            var font=new Font(groupSettings.Font,FontStyle.Bold);
            var label=new Label {AutoSize=true,Dock=DockStyle.Top,Font=font,Margin=new Padding(8,4,8,2)};
            label.Disposed+=(s,e)=>font.Dispose();
            return label;
        }

        private void UpdateOverlaySaveStatus()
        {
            string status=overlaySaveFailed?OverlayText("autosave-failed","Overlay settings could not be saved.",""):
                overlaySavePending?OverlayText("autosave-pending","Saving overlay settings…",""):
                overlaySaved?OverlayText("autosave-saved","Overlay settings saved automatically.",""):
                OverlayText("autosave-help","Overlay settings are saved automatically.","");
            // Color only the confirmed save; the informational and pending states stay neutral.
            Color color=overlaySaved && !overlaySavePending && !overlaySaveFailed?Color.DarkGreen:SystemColors.ControlText;
            foreach(var label in new[]{overlaySaveLabel,overlayDialogSaveLabel})
            {
                if(label==null)continue;
                label.ForeColor=color;label.Text=status;
            }
        }

        private void ArrangeFixedOverlayWindow()
        {if(radioStartupBuilding)return;if(radioGroup!=null)ArrangeRadioWindow();else ArrangeLegacyOverlayWindow();}
        private void ArrangeLegacyOverlayWindow()
        {
            SuspendLayout();
            try
            {
                RestoreBindingTable();
                // Keep the real controls/events when switching layout for a new DPI.
                Control[] kept={groupInfo,groupSettings,groupController,groupInstall,overlayGroup,comboLang,editCreditPanel};
                foreach(var c in kept)if(c.Parent!=null)c.Parent.Controls.Remove(c);
                foreach(var old in Controls.Cast<Control>().ToArray()){Controls.Remove(old);old.Dispose();}
                float scale=DeviceDpi/96f;
                Func<int,int> px=n=>(int)Math.Ceiling(n*scale);
                tableLayoutPanel2.Location=new Point(px(6),px(21));
                tableLayoutPanel2.ColumnStyles[1].Width=px(85);tableLayoutPanel2.ColumnStyles[2].Width=px(160);
                for(int i=0;i<tableLayoutPanel2.RowStyles.Count;i++){tableLayoutPanel2.RowStyles[i].SizeType=SizeType.Absolute;tableLayoutPanel2.RowStyles[i].Height=px(i==8 || i==9?30:25);}
                tableLayoutPanel2.Height=(int)tableLayoutPanel2.RowStyles.Cast<RowStyle>().Sum(row=>row.Height);
                var work=Screen.FromControl(this).WorkingArea;
                AutoScroll=false;AutoSize=false;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
                MinimumSize=Size.Empty;MaximumSize=Size.Empty;
                var chrome=SizeFromClientSize(Size.Empty);
                ClientSize=new Size(Math.Min(px(1060),Math.Max(320,work.Width-32-chrome.Width)),Math.Min(px(720),Math.Max(300,work.Height-32-chrome.Height)));
                MinimumSize=Size;MaximumSize=Size;
                Location=new Point(Math.Max(work.Left,Math.Min(Left,work.Right-Width)),Math.Max(work.Top,Math.Min(Top,work.Bottom-Height)));
                var root=new TableLayoutPanel {Dock=DockStyle.Fill,AutoScroll=false,ColumnCount=1,RowCount=2,Padding=new Padding(px(12))};
                root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,px(82)));
                Controls.Add(root);
                var footer=new Panel {Dock=DockStyle.Fill,AutoScroll=false};root.Controls.Add(footer,0,1);
                comboLang.Dock=DockStyle.None;comboLang.Anchor=AnchorStyles.Top|AnchorStyles.Right;
                footer.Controls.Add(editCreditPanel);footer.Controls.Add(comboLang);
                Action placeCredits = () =>
                {
                    int width = footer.ClientSize.Width, gap = px(8);
                    var bounds = RadioWindowLayout.FooterBounds(width, Size.Empty, MeasureEditCredit(width, gap),
                        new Size(comboLang.Width, comboLang.PreferredHeight), gap);
                    editCreditPanel.Bounds = bounds[1];
                    comboLang.Bounds = bounds[2];
                    int height = Math.Max(bounds[1].Bottom, bounds[2].Bottom) + gap;
                    if (root.RowStyles[1].Height != height) root.RowStyles[1].Height = height;
                };
                footer.Resize+=(o,e)=>placeCredits();
                var groups=new[]{groupInfo,groupSettings,groupController,groupInstall};
                int required=(int)Math.Ceiling(fixedGroupHeights.Sum()*scale)+px(32);
                bool compact=ClientSize.Height-px(106)<required || ClientSize.Width<px(900);
                overlayPreview.MinimumSize=Size.Empty;
                if(compact)
                {
                    root.RowStyles[1].Height=0;
                    overlayTabs=new TabControl {Dock=DockStyle.Fill,Multiline=true};root.Controls.Add(overlayTabs,0,0);
                    foreach(var group in groups.Concat(new[]{overlayGroup}))
                    {
                        var page=new TabPage(group.Text) {Tag=group,AutoScroll=false,Padding=new Padding(px(6))};
                        group.Dock=DockStyle.Fill;group.Margin=Padding.Empty;page.Controls.Add(group);overlayTabs.TabPages.Add(page);
                        if(group==groupInfo){footer.Height=px(82);footer.Dock=DockStyle.Bottom;page.Controls.Add(footer);}
                    }
                }
                else
                {
                    overlayTabs=null;
                    var columns=new TableLayoutPanel {Dock=DockStyle.Fill,AutoScroll=false,ColumnCount=2,RowCount=1};
                    columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,48));columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,52));root.Controls.Add(columns,0,0);
                    var left=new TableLayoutPanel {Dock=DockStyle.Fill,AutoScroll=false,ColumnCount=1,RowCount=5};
                    for(int i=0;i<groups.Length;i++){left.RowStyles.Add(new RowStyle(SizeType.Absolute,(int)Math.Ceiling(fixedGroupHeights[i]*scale)+px(8)));groups[i].Dock=DockStyle.Fill;groups[i].Margin=new Padding(0,0,px(6),px(8));left.Controls.Add(groups[i],0,i);}
                    left.RowStyles.Add(new RowStyle(SizeType.Percent,100));columns.Controls.Add(left,0,0);
                    overlayGroup.Dock=DockStyle.Fill;overlayGroup.Margin=new Padding(px(6),0,0,0);columns.Controls.Add(overlayGroup,1,0);
                }
                root.PerformLayout();
                if(compact){foreach(TabPage page in overlayTabs.TabPages)page.PerformLayout();PaginateBindingsIfNeeded(scale);}
                placeCredits();
                if(controllerFields!=null)RefreshControllerFields();
            }
            finally {ResumeLayout(true);}
        }

        private void RestoreBindingTable()
        {
            if(bindingCells==null)return;
            foreach(var cell in bindingCells)if(cell.Control.Parent!=null)cell.Control.Parent.Controls.Remove(cell.Control);
            foreach(var child in groupSettings.Controls.Cast<Control>().ToArray())if(child!=tableLayoutPanel2){groupSettings.Controls.Remove(child);child.Dispose();}
            groupSettings.Controls.Add(tableLayoutPanel2);
            foreach(var cell in bindingCells)tableLayoutPanel2.Controls.Add(cell.Control,cell.Column,cell.Row);
        }
        private void PaginateBindingsIfNeeded(float scale)
        {
            int row=(int)Math.Ceiling(25*scale),space=groupSettings.ClientSize.Height-(int)Math.Ceiling(30*scale);
            if(tableLayoutPanel2.Bottom<=space)return;
            // At small physical heights/high DPI, page the existing actions instead
            // of clipping rows or shrinking their fonts. The original controls are reused.
            int perPage=Math.Max(1,(space-(int)Math.Ceiling(34*scale)-row)/row);
            groupSettings.Controls.Remove(tableLayoutPanel2);
            var pages=new TabControl {Dock=DockStyle.Fill,Multiline=true};groupSettings.Controls.Add(pages);
            int lastAction=tableLayoutPanel2.GetRow(saveButton)-1;
            for(int first=1;first<=lastAction;first+=perPage)
            {
                int last=Math.Min(lastAction,first+perPage-1);
                var page=new TabPage(first+"–"+last) {AutoScroll=false,Padding=new Padding(2)};
                var grid=new TableLayoutPanel {Dock=DockStyle.Top,AutoSize=true,ColumnCount=3,RowCount=last-first+2};
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,85*scale));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,160*scale));
                for(int i=0;i<grid.RowCount;i++)grid.RowStyles.Add(new RowStyle(SizeType.Absolute,row));
                foreach(var cell in bindingCells)
                {
                    if(cell.Row==0)
                    {
                        var header=new Label {Text=cell.Control.Text,Tag=cell.Control,Dock=DockStyle.Fill,Font=cell.Control.Font,TextAlign=ContentAlignment.MiddleLeft};grid.Controls.Add(header,cell.Column,0);
                    }
                    else if(cell.Row>=first && cell.Row<=last)grid.Controls.Add(cell.Control,cell.Column,cell.Row-first+1);
                }
                page.Controls.Add(grid);pages.TabPages.Add(page);
            }
        }
        private static void RefreshBindingHeaders(Control root)
        {
            foreach(Control child in root.Controls){var source=child.Tag as Label;if(source!=null)child.Text=source.Text;RefreshBindingHeaders(child);}
        }

        private static readonly string[] OverlayModes={"permanent","change","off"};
        private string SwitchBandBindingHelp() => OverlayText("switch-am-fm-help",
            "Switches between AM and FM/HD stations with a band or frequency in the catalogue. Currently ATS only.", "");
        private void RefreshOverlayLanguage()
        {
            if(overlayGroup==null)return;overlayFilling=true;
            try
            {
                overlayGroup.Text=OverlayDesign.OriginalAppearance?OverlayText("original-overlay","Original overlay",""):OverlayText("group","Overlay","Overlay");
                overlayProfileLabel.Text = OverlayText("profile-scope","Settings for","Einstellungen für");
                FillOverlayProfileChoices(overlayProfile);
                bestReceptionLabel.Text=OverlayText("best-reception","Switch to the station with the best reception:","Zum Sender mit bestem Empfang wechseln:");
                preferFavouriteLabel.Text=OverlayText("prefer-favourite","Make station a preferred favourite","");
                controllerTips.SetToolTip(preferFavouriteLabel,OverlayText("prefer-favourite-help","Prefer this station as soon as it is in range", ""));
                switchBandLabel.Text=OverlayText("switch-am-fm","Switch between AM and FM/HD:","");
                var switchBandHelp=SwitchBandBindingHelp();
                controllerTips.SetToolTip(switchBandLabel,switchBandHelp);
                controllerTips.SetToolTip(switchBandKey,switchBandHelp);
                overlayToggleLabel.Text=OverlayText("toggle","Show/hide overlay:","Overlay ein-/ausblenden:");
                overlayLayoutLabel.Text=OverlayText("layout","Shape","Form");
                overlayLayout.Items.Clear();overlayLayout.Items.AddRange(new object[]{OverlayText("wide","Wide","Breit"),OverlayText("block","Block","Block"),OverlayText("slim","Slim","Schmal")});
                overlayInformationButton.Text=OverlayText("overlay-fields","Displayed information","");
                overlayModeLabel.Text=OverlayText("mode","Display mode","Anzeigemodus");
                overlayEts2Locations.Text = OverlayText("ets2-location-names", "ETS2: Add Latin spellings for place names", "");
                overlayEts2LocationsHelp.Text = OverlayText("ets2-location-scope",
                    "Adds an available Latin spelling alongside place names written in a non-Latin script.", "");
                overlayEts2Locations.AccessibleDescription = overlayEts2LocationsHelp.Text;
                overlayStationNames.Text=OverlayText("station-name-localization","ETS2: Add Latin spellings for station names","ETS2: Sendernamen in Lateinschrift ergänzen");
                saveButton.Text=OverlayText("save-bindings","Save key and controller bindings","");
                overlaySizeLabel.Text=OverlayText("size","Size","Größe");
                overlaySizeReset.Text=OverlayText("reset-size","Reset size","");
                overlayDurationLabel.Text=OverlayText("duration","Display duration (s)","");
                overlayBriefChange.Text=OverlayText("brief-on-change","Briefly show on station change","");
                overlayMode.Items.Clear();overlayMode.Items.AddRange(new object[]{OverlayText("permanent","Always visible","Dauerhaft"),OverlayText("change","On station change","Bei Senderwechsel"),OverlayText("off","Off","Aus")});
                overlaySize.AccessibleName=overlaySizeLabel.Text+" (%)";overlaySizeSlider.AccessibleName=overlaySize.AccessibleName;
                FillOverlayDraft();
                if(OverlayDesign.OriginalAppearance)
                    foreach(Control field in new Control[]{overlayProfile,overlayMode,overlayLayout,overlayInformationButton,overlaySize,overlaySizeSlider,overlaySizeReset,overlayDuration,overlayBriefChange,overlayEts2Locations,overlayStationNames})field.Enabled=false;
                if(overlayTabs!=null)foreach(TabPage page in overlayTabs.TabPages){var group=page.Tag as GroupBox;if(group!=null)page.Text=group.Text;}
                RefreshBindingHeaders(groupSettings);
            }
            finally {overlayFilling=false;}
            UpdateOverlayPreview();
        }
        private void ResetOverlayDefaults()
        {
            if(!ConfirmOverlayReset(this))return;
            CancelKeyboardCapture();CancelControllerCapture();
            overlayDraft=new OverlayOptions {LocalizeEts2Locations=overlayEts2Locations.Checked,LocalizeStationNames=overlayStationNames.Checked};
            overlayPreview.ShowPosition();
            bool filling=overlayFilling;overlayFilling=true;try{FillOverlayDraft();}finally{overlayFilling=filling;}
            UpdateOverlayPreview();
        }
        private bool ConfirmOverlayReset(IWin32Window owner)
        {
            // Cancel is the default so a stray Enter cannot reset saved overlay preferences.
            return MessageBox.Show(owner,OverlayText("confirm-overlay-reset","Restore the default values?","Die Standardwerte wiederherstellen?"),
                Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.OK;
        }
        private void FillOverlayDraft()
        {
            overlayMode.SelectedIndex=Array.IndexOf(OverlayModes,overlayDraft.Mode);
            overlaySize.Value=overlayDraft.Size;overlaySizeSlider.Value=overlayDraft.Size;
            overlayLayout.SelectedIndex=overlayDraft.Layout=="compact"?1:overlayDraft.Layout=="slim"?2:0;
            overlayEts2Locations.Checked=overlayDraft.LocalizeEts2Locations;
            overlayStationNames.Checked=overlayDraft.LocalizeStationNames;
            overlayDuration.Value=overlayDraft.DurationSeconds;overlayBriefChange.Checked=overlayDraft.ShowOnStationChange;
        }
        private void OverlayDraftChanged()
        {
            if(overlayFilling)return;
            overlayDraft.Mode=overlayMode.SelectedIndex<0?"change":OverlayModes[overlayMode.SelectedIndex];
            overlayDraft.Layout=overlayLayout.SelectedIndex==1?"compact":overlayLayout.SelectedIndex==2?"slim":"wide";
            overlayDraft.Size=(int)overlaySize.Value;
            overlayDraft.DurationSeconds=(int)overlayDuration.Value;
            overlayDraft.ShowOnStationChange=overlayBriefChange.Checked;
            UpdateOverlayPreview();
        }
        private void EditOverlayInformation()
        {
            float scale=DeviceDpi/96f;Func<int,int> px=n=>(int)Math.Ceiling(n*scale);
            using(var dialog=new Form {Text=OverlayText("overlay-fields","Displayed information","Angezeigte Infos"),Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false})
            using(var preview=new OverlayPreview(cardOnly:true) {Dock=DockStyle.Fill})
            {
                var work=Screen.FromControl(this).WorkingArea;
                dialog.ClientSize=new Size(px(700),px(596));
                var chrome=new Size(dialog.Width-dialog.ClientSize.Width,dialog.Height-dialog.ClientSize.Height);
                dialog.ClientSize=new Size(Math.Min(px(700),Math.Max(300,work.Width-32-chrome.Width)),Math.Min(px(596),Math.Max(280,work.Height-32-chrome.Height)));
                var viewport=new Panel {Dock=DockStyle.Fill,AutoScroll=true};dialog.Controls.Add(viewport);
                var root=new TableLayoutPanel {Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,RowCount=8,Padding=new Padding(px(12))};
                for(int row=0;row<root.RowCount;row++)root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                viewport.Controls.Add(root);
                overlayDialogSaveLabel=CreateOverlaySaveLabel();root.Controls.Add(overlayDialogSaveLabel,0,0);
                var profileSelect=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Top};
                FillOverlayProfileChoices(profileSelect);root.Controls.Add(profileSelect,0,1);
                var help=new Label {Text=OverlayText("information-layout-help","Drag fields to reorder them. Select a field to change its row or size.","Angaben zum Sortieren ziehen. Einen Eintrag auswählen, um Zeile oder Größe zu ändern."),Dock=DockStyle.Fill,AutoSize=true,
                    MaximumSize=new Size(Math.Max(px(180),dialog.ClientSize.Width-px(52)),0)};
                root.Controls.Add(help,0,2);
                var fields=new OverlayInformationList {View=View.Details,FullRowSelect=true,CheckBoxes=true,HideSelection=false,MultiSelect=false,AllowDrop=true,Dock=DockStyle.Top,Height=px(225),AccessibleName=dialog.Text};
                string rowLabel=OverlayText("information-row","Row","Zeile"),sizeLabel=OverlayText("information-scale","Size (%)","Größe (%)");
                string side=OverlayText("information-side","On the right","Seitlich rechts");
                string withLogo=OverlayText("information-with-logo","By logo","Am Logo");
                fields.AccessibleDescription=help.Text;
                string dragLabel=OverlayText("information-drag","Drag","Ziehen");
                fields.Columns.Add(OverlayText("information-field","Field","Angabe"));fields.Columns.Add(rowLabel);fields.Columns.Add(sizeLabel);
                fields.Columns.Add(dragLabel,px(64),HorizontalAlignment.Center);
                fields.Resize+=(o,e)=>{
                    int width=Math.Max(px(46),fields.ClientSize.Width/6);
                    int gripWidth=Math.Max(px(56),TextRenderer.MeasureText(dragLabel,fields.Font).Width+px(14));
                    fields.Columns[3].Width=gripWidth;
                    fields.Columns[0].Width=Math.Max(px(100),fields.ClientSize.Width-2*width-gripWidth-SystemInformation.VerticalScrollBarWidth-px(4));
                    fields.Columns[1].Width=width;fields.Columns[2].Width=width;
                };
                root.Controls.Add(fields,0,3);
                var editors=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true,WrapContents=true};root.Controls.Add(editors,0,4);
                var rowChoice=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=px(98),AccessibleName=rowLabel};
                var size=new NumericUpDown {Minimum=OverlayOptions.MinimumInfoScale,Maximum=OverlayOptions.MaximumInfoScale,Value=100,Increment=5,Width=px(62),AccessibleName=sizeLabel};
                var up=new Button {Text="↑",Width=px(32),AccessibleName=OverlayText("information-up","Move up","Nach oben")};
                var down=new Button {Text="↓",Width=px(32),AccessibleName=OverlayText("information-down","Move down","Nach unten")};
                editors.Controls.Add(new Label {Text=rowLabel,AutoSize=true,Margin=new Padding(3,px(6),0,0)});editors.Controls.Add(rowChoice);
                editors.Controls.Add(new Label {Text=sizeLabel,AutoSize=true,Margin=new Padding(px(6),px(6),0,0)});editors.Controls.Add(size);
                editors.Controls.Add(up);editors.Controls.Add(down);
                var titleSpeedRow=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true,WrapContents=true};
                var titleSpeedLabel=new Label {Text=OverlayText("song-title-scroll-speed","Live song title scroll speed (%)","Scrollgeschwindigkeit für Live-Songtitel (%)"),
                    AutoSize=true,Margin=new Padding(3,px(6),0,0)};
                var titleSpeed=new NumericUpDown {Name="songTitleScrollSpeed",Width=px(62),AccessibleName=titleSpeedLabel.Text,
                    Minimum=OverlayPacket.MinimumSongTitleSpeed,Maximum=OverlayPacket.MaximumSongTitleSpeed,Increment=10};
                titleSpeedRow.Controls.Add(titleSpeedLabel);titleSpeedRow.Controls.Add(titleSpeed);
                root.Controls.Add(titleSpeedRow,0,5);
                preview.Height=px(176);root.Controls.Add(preview,0,6);ConfigureOverlayPreviewGame(preview);
                var buttons=new TableLayoutPanel {Dock=DockStyle.Top,AutoSize=true,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
                buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                var ok=new Button {Text=OverlayText("close","Close","Schließen"),AutoSize=true,DialogResult=DialogResult.OK};
                var reset=new Button {Text=OverlayText("reset-information","Reset","Zurücksetzen"),AutoSize=true};
                buttons.Controls.Add(reset,0,0);buttons.Controls.Add(ok,2,0);
                root.Controls.Add(buttons,0,7);dialog.AcceptButton=ok;dialog.CancelButton=ok;

                Action refresh=()=>{preview.SetOptions(overlayDraft,OverlayText("preview-title","Local Radio · Preview","Local Radio · Vorschau"));UpdateOverlayPreview();};
                bool restoring=false,selectionRefreshPending=false;
                ListViewItem dragged=null;
                ListViewItem Selected()=>fields.SelectedItems.Cast<ListViewItem>()
                    .FirstOrDefault(item=>item?.Tag is OverlayInformation && item.ListView==fields && item.Index>=0);
                bool IsMovable(int index)=>index>=0 && index<fields.Items.Count &&
                    fields.Items[index]?.Tag is OverlayInformation field && !OverlayOptions.IsLogoIndicator(field) && overlayDraft.PlacementFor(field).Row>0;
                void ShowField()
                {
                    var selected=Selected();bool original=restoring;restoring=true;
                    try
                    {
                        rowChoice.Items.Clear();
                        up.Enabled=false;down.Enabled=false;rowChoice.Enabled=size.Enabled=false;
                        if(!(selected?.Tag is OverlayInformation field))return;
                        var placement=overlayDraft.PlacementFor(field);
                        size.Enabled=true;size.Value=placement.Scale;
                        if(OverlayOptions.IsLogoIndicator(field))
                        {
                            rowChoice.Items.Add(withLogo);rowChoice.SelectedIndex=0;
                            return;
                        }
                        rowChoice.Enabled=true;
                        bool logo=placement.Field==OverlayInformation.Logo;
                        if(logo)rowChoice.Items.Add(side);
                        for(int row=1;row<=OverlayOptions.MaximumInfoRow;row++)rowChoice.Items.Add(row);
                        rowChoice.SelectedIndex=logo?placement.Row:placement.Row-1;
                        int index=selected.Index;
                        // The side logo has its own column. Assign it a numbered row to move it with text.
                        if(placement.Row==0)return;
                        up.Enabled=IsMovable(index-1);
                        down.Enabled=IsMovable(index+1);
                    }
                    finally {restoring=original;}
                }
                void ShowInformation(OverlayInformation select)
                {
                    restoring=true;fields.BeginUpdate();
                    try
                    {
                        titleSpeedRow.Enabled=overlayDraft.Shows(OverlayInformation.SongTitle);
                        titleSpeed.Value=overlayDraft.SongTitleScrollSpeedPercent;
                        fields.Items.Clear();
                        foreach(var entry in overlayDraft.Information.OrderBy(item=>OverlayOptions.IsLogoIndicator(item.Field)?OverlayOptions.MaximumInfoRow+2:
                            item.Row==0?OverlayOptions.MaximumInfoRow+1:item.Row))
                        {
                            if(entry.Field==OverlayInformation.Hd && overlayEditingProfile=="ets2")continue;
                            string row=OverlayOptions.IsLogoIndicator(entry.Field)?withLogo:entry.Row==0?side:entry.Row.ToString();
                            // Attached indicators and a side logo have no numbered slot to drag.
                            string grip=entry.Row>0 && !OverlayOptions.IsLogoIndicator(entry.Field)?"⠿":"";
                            var item=new ListViewItem(new[]{OverlayFieldName(entry.Field),row,entry.Scale.ToString(),grip})
                                {Tag=entry.Field,Checked=overlayDraft.Shows(entry.Field)};
                            fields.Items.Add(item);
                            if(entry.Field==select)item.Selected=true;
                        }
                    }
                    finally {fields.EndUpdate();restoring=false;}
                    ShowField();
                }
                void UpdateField(bool rowChanged)
                {
                    var selected=Selected();
                    if(restoring || !(selected?.Tag is OverlayInformation field) || rowChanged && !rowChoice.Enabled)return;
                    int row=rowChanged?(rowChoice.SelectedItem is int line?line:0):overlayDraft.PlacementFor(field).Row;
                    overlayDraft.SetPlacement(field,row,(int)size.Value);
                    if(rowChanged)ShowInformation(field);
                    else selected.SubItems[2].Text=size.Value.ToString();
                    refresh();
                }
                void MoveField(ListViewItem source,ListViewItem target,bool after)
                {
                    if(source?.ListView!=fields || target?.ListView!=fields || !IsMovable(source.Index) || !IsMovable(target.Index))return;
                    var field=(OverlayInformation)source.Tag;
                    if(!overlayDraft.MoveInformation(field,(OverlayInformation)target.Tag,after))return;
                    ShowInformation(field);refresh();
                }
                void MoveSelected(int offset)
                {
                    var source=Selected();int index=(source?.Index??-2)+offset;
                    if(IsMovable(index))MoveField(source,fields.Items[index],offset>0);
                }
                ListViewItem DropTarget(DragEventArgs e,out bool after)
                {
                    after=false;
                    if(dragged?.ListView!=fields)return null;
                    var point=fields.PointToClient(new Point(e.X,e.Y));
                    var target=fields.GetItemAt(point.X,point.Y);
                    if(target==null || target==dragged || !IsMovable(target.Index))return null;
                    after=point.Y>=target.Bounds.Top+target.Bounds.Height/2;
                    return target;
                }
                void ShowDropTarget(object sender,DragEventArgs e)
                {
                    var target=DropTarget(e,out bool after);
                    e.Effect=target==null?DragDropEffects.None:DragDropEffects.Move;
                    fields.ShowDropLine(target==null?(int?)null:after?target.Bounds.Bottom:target.Bounds.Top);
                }
                fields.MouseMove+=(o,e)=>
                {
                    var hit=fields.HitTest(e.Location);
                    fields.Cursor=IsMovable(hit.Item?.Index??-1) && hit.SubItem==hit.Item.SubItems[3]?Cursors.SizeAll:Cursors.Default;
                };
                fields.MouseLeave+=(o,e)=>fields.Cursor=Cursors.Default;
                fields.ItemDrag+=(o,e)=>
                {
                    if(e.Button!=MouseButtons.Left || !(e.Item is ListViewItem item) || !IsMovable(item.Index))return;
                    dragged=item;
                    try{fields.DoDragDrop(new DataObject("LocalRadioNG.OverlayField",item.Text),DragDropEffects.Move);}
                    finally{dragged=null;fields.ShowDropLine(null);}
                };
                fields.DragEnter+=ShowDropTarget;fields.DragOver+=ShowDropTarget;
                fields.DragLeave+=(o,e)=>fields.ShowDropLine(null);
                fields.DragDrop+=(o,e)=>
                {
                    var target=DropTarget(e,out bool after);
                    fields.ShowDropLine(null);
                    MoveField(dragged,target,after);
                };
                fields.ItemSelectionChanged+=(o,e)=>
                {
                    // WinForms notifies during the native selection change, before SelectedItems is stable.
                    if(restoring || selectionRefreshPending || !dialog.IsHandleCreated || dialog.Disposing)return;
                    selectionRefreshPending=true;
                    dialog.BeginInvoke((Action)(()=>{
                        selectionRefreshPending=false;
                        if(!restoring && !dialog.IsDisposed && !dialog.Disposing)ShowField();
                    }));
                };
                fields.ItemCheck+=(o,e)=>
                {
                    if(restoring || e.Index<0 || e.Index>=fields.Items.Count || !(fields.Items[e.Index]?.Tag is OverlayInformation item))return;
                    int field=(int)item;
                    int next=e.NewValue==CheckState.Checked?overlayDraft.InformationMask|field:overlayDraft.InformationMask&~field;
                    if(next==0){e.NewValue=e.CurrentValue;return;}
                    overlayDraft.InformationMask=next;
                    titleSpeedRow.Enabled=overlayDraft.Shows(OverlayInformation.SongTitle);
                    if(!titleSpeedRow.Enabled)preview.StopTitleSpeedPreview();
                    refresh();
                };
                rowChoice.SelectedIndexChanged+=(o,e)=>UpdateField(true);
                size.ValueChanged+=(o,e)=>UpdateField(false);
                titleSpeed.ValueChanged+=(o,e)=>
                {
                    if(restoring)return;
                    overlayDraft.SongTitleScrollSpeedPercent=(int)titleSpeed.Value;
                    refresh();
                    preview.PlayTitleSpeedPreview();
                };
                up.Click+=(o,e)=>MoveSelected(-1);down.Click+=(o,e)=>MoveSelected(1);
                profileSelect.SelectedIndexChanged+=(o,e)=>
                {
                    if(profileSelect.SelectedIndex<0)return;
                    preview.StopTitleSpeedPreview();
                    var select=Selected()?.Tag is OverlayInformation field?field:OverlayInformation.Name;
                    PickOverlayProfile(OverlayProfileChoices[profileSelect.SelectedIndex]);
                    ConfigureOverlayPreviewGame(preview);ShowInformation(select);refresh();
                };
                reset.Click+=(o,e)=>{
                    if(!ConfirmOverlayReset(dialog))return;
                    preview.StopTitleSpeedPreview();
                    overlayDraft.ResetInformation();ShowInformation(OverlayInformation.Name);refresh();
                };
                dialog.Shown+=(o,e)=>ShowInformation(OverlayInformation.Name);
                ShowInformation(OverlayInformation.Name);refresh();
                overlayInformationOpen=true;
                try {dialog.ShowDialog(this);}
                finally {overlayInformationOpen=false;overlayDialogSaveLabel=null;}
            }
            if(!overlayProfilePicked && overlayEditingProfile!=Settings.SharedOverlayProfile && Settings.IsOverlayGame(currentGame))
                ShowOverlayProfile(currentGame);
            else UpdateOverlayPreview();
        }

        private string OverlayFieldName(OverlayInformation field)
        {
            switch(field)
            {
                case OverlayInformation.Name:return OverlayText("field-name","Station name","Sendername");
                case OverlayInformation.Format:return OverlayText("field-format","Format / category","Format / Kategorie");
                case OverlayInformation.Location:return OverlayText("field-location","City and state","Stadt und Bundesstaat");
                case OverlayInformation.Frequency:return OverlayText("field-frequency","Frequency","Frequenz");
                case OverlayInformation.Callsign:return OverlayText("field-callsign","Callsign","Rufzeichen");
                case OverlayInformation.SongTitle:return OverlayText("field-song-title","Live song title","Live-Songtitel");
                case OverlayInformation.Logo:return OverlayText("field-logo","Logo","Logo");
                case OverlayInformation.Reception:return OverlayText("field-reception","Reception bars","Empfangsbalken");
                case OverlayInformation.Hd:return OverlayText("field-hd","HD logo (ATS only)","HD Logo (nur ATS)");
                default:return OverlayText("field-favourite","Favourite star","Favoritenstern");
            }
        }
        private void UpdateOverlayPreview()
        {
            if(radioStartupBuilding)return;
            ApplyLiveOverlayOptions();
            if(overlayBriefChange!=null)overlayBriefChange.Enabled=overlayDraft.Mode=="permanent";
            if(overlayPreviewLabel!=null)overlayPreviewLabel.Text=overlayDraft.Mode=="off"?
                OverlayText("preview-place-off","Overlay off. Choose a position in the preview for later.",""):
                OverlayText("preview-place","Choose a marked position in the game preview.","");
            UpdateOverlaySaveStatus();
            if(overlayPreview!=null)overlayPreview.SetOptions(overlayDraft,OverlayText("preview-title","Local Radio · Preview","Local Radio · Vorschau"),radioDetailsVisible && !radioPreparingFirstLayout);
        }
        private bool SaveOverlayControls()
        {
            var fields=KeyboardBindingFields();
            bool keyConflict=new[]{overlayKey,bestReceptionKey,preferFavouriteKey,switchBandKey}.Any(field=>
                RadioKeyBinding.TryParse(field.Text,out var proposed) && fields.Any(other=>other!=field&&RadioKeyBinding.Matches(other.Text,proposed)));
            if(keyConflict)
            {
                MessageBox.Show(OverlayText("binding-conflict","This binding is already used. Choose another binding or clear the other action first.","Diese Belegung wird bereits verwendet. Wähle eine andere oder entferne zuerst die andere Belegung."));return false;
            }
            if (OverlayDesign.OriginalAppearance)
            {
                Settings.OverlayOptions.Mode = overlayDraft.Mode;
                Settings.Overlay = overlayDraft.Mode != "off";
            }
            Settings.OverlayKey=overlayKey.Text;
            Settings.BestReceptionKey=bestReceptionKey.Text;
            Settings.SwitchBandKey=switchBandKey.Text;
            return true;
        }
        private bool IsBindingFocused()
        {
            var controllers=controllerFields==null?Enumerable.Empty<TextBox>():controllerFields.Values;
            return KeyboardBindingFields().Concat(controllers).Any(field=>field!=null&&field.Focused);
        }
        private bool HandleOverlayKey(Keys binding, bool first)
        {
            // These actions fire once per physical key press, even when Windows repeats KeyDown.
            string action=RadioKeyBinding.Matches(Settings.PreferFavouriteKey,binding)?"preferFavourite":
                RadioKeyBinding.Matches(Settings.BestReceptionKey,binding)?"bestReception":
                RadioKeyBinding.Matches(Settings.SwitchBandKey,binding)?"switchBand":null;
            if(action!=null)
            {
                if (first) writeFile(action, "0");
                return true;
            }
            if (!RadioKeyBinding.Matches(Settings.OverlayKey, binding)) return false;
            if(first){if(InvokeRequired)BeginInvoke(new Action(OverlayDesign.Toggle));else OverlayDesign.Toggle();}
            return true;
        }

    }

    internal sealed class OverlayInformationList:ListView
    {
        private int? dropLine;

        internal void ShowDropLine(int? y)
        {
            if(dropLine==y)return;
            dropLine=y;
            Invalidate();
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            // The native insertion mark is unavailable in Details view. Paint over the native row after WM_PAINT.
            const int PaintMessage=0x000F;
            if(message.Msg!=PaintMessage || !dropLine.HasValue || ClientSize.Height<4)return;
            using(var graphics=Graphics.FromHwnd(Handle))
            using(var line=new Pen(SystemColors.Highlight,2))
            {
                int y=Math.Min(ClientSize.Height-2,dropLine.Value);
                graphics.DrawLine(line,2,y,Math.Max(2,ClientSize.Width-3),y);
            }
        }
    }

    internal sealed class OverlayPreview:Control
    {
        private const int TitlePreviewMilliseconds=2400;
        private readonly bool cardOnly;
        private OverlayOptions options=new OverlayOptions();
        private Bitmap card;
        private Bitmap background,ets2Background;
        private readonly Timer refreshTimer;
        private readonly Timer titlePreviewTimer;
        private readonly System.Diagnostics.Stopwatch titlePreviewClock=new System.Diagnostics.Stopwatch();
        private Bitmap titlePreviewCard,titlePreviewStrip;
        private Rectangle titlePreviewRow;
        private string fallbackTitle="",renderKey="";
        private bool example,detail=false;
        private readonly Button viewToggle,resetDefaults;
        private Action resetAction;
        private Button customizeButton;
        private readonly ComboBox gameChoice;
        private bool canChooseGame = true;
        private readonly Label previewCaption;
        private int previewHeaderHeight;
        private int previewWidth=1920,previewHeight=1080;
        private float previewDpi=1;
        // The preview buttons use the same fixed position IDs stored in existing overlay settings.
        private static readonly string[] PositionPresets =
        {
            "top-left", "top-center", "top-right", "legacy", "bottom-left", "bottom-center", "bottom-right"
        };
        private static readonly string[] PositionNames =
        {
            "Top left", "Top center", "Top right", "Default", "Bottom left", "Bottom center", "Bottom right"
        };
        private static readonly string[] PositionIcons = { "↖", "↑", "↗", "•", "↙", "↓", "↘" };
        private readonly ToolTip positionTips = new ToolTip();
        private readonly List<Button> positionButtons = new List<Button>();
        internal void EnablePositionSelection(Action<string> select)
        {
            for (int i = 0; i < PositionPresets.Length; i++)
            {
                string position = PositionPresets[i];
                var button = new Button
                {
                    Name = "overlayPosition_" + position,
                    Text = PositionIcons[i],
                    UseMnemonic = false,
                    TabStop = true,
                    Padding = Padding.Empty
                };
                ServerWindowAppearance.StyleButton(button, quiet: true);
                button.Click += (sender, args) => select(position);
                positionButtons.Add(button);
                Controls.Add(button);
            }
            UpdatePositionButtons();
        }
        internal OverlayPreview(bool cardOnly=false)
        {
            this.cardOnly=cardOnly;
            DoubleBuffered=true;ResizeRedraw=true;TabStop=false;
            gameChoice=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=68};gameChoice.Items.AddRange(new object[]{"ATS","ETS2"});gameChoice.SelectedIndex=Main.currentGame=="ets2"?1:0;Controls.Add(gameChoice);
            gameChoice.SelectedIndexChanged+=(o,e)=>{if(Visible)RefreshCard();};
            viewToggle=new Button {AutoSize=false,TabStop=true};Controls.Add(viewToggle);
            previewCaption=new Label {AutoSize=false,ForeColor=SystemColors.GrayText,TextAlign=ContentAlignment.MiddleLeft};Controls.Add(previewCaption);
            resetDefaults=new Button {AutoSize=false,TabStop=true,Visible=false};Controls.Add(resetDefaults);
            ServerWindowAppearance.StyleButton(viewToggle);ServerWindowAppearance.StyleButton(resetDefaults);resetDefaults.Click+=(o,e)=>{if(resetAction!=null)resetAction();};
            viewToggle.Click+=(o,e)=>{detail=!detail;UpdateViewToggle();Invalidate();};
            if(cardOnly)
            {
                gameChoice.Visible=false;viewToggle.Visible=false;previewCaption.Visible=false;
                titlePreviewTimer=new Timer {Interval=33};
                titlePreviewTimer.Tick+=(o,e)=>{
                    if(titlePreviewClock.ElapsedMilliseconds>=TitlePreviewMilliseconds)StopTitleSpeedPreview();
                    else Invalidate();
                };
            }
            refreshTimer=new Timer {Interval=1000};refreshTimer.Tick+=(o,e)=>{var form=FindForm();if(Visible && Width>0 && Height>0 && form!=null && form.WindowState!=FormWindowState.Minimized){if(!cardOnly)LoadPreviewBackgroundsAsync();RefreshCard();}};refreshTimer.Start();
        }
        private bool previewBackgroundLoading,previewBackgroundLoaded;
        private async void LoadPreviewBackgroundsAsync()
        {
            if(previewBackgroundLoading || previewBackgroundLoaded || IsDisposed)return;
            previewBackgroundLoading=true;
            Bitmap[] images=null;
            try
            {
                images=await System.Threading.Tasks.Task.Run(()=>
                {
                    var result=new Bitmap[2];
                    try
                    {
                        var rm=new System.Resources.ResourceManager("ETS2_Local_Radio_server.OverlayPreview",typeof(OverlayPreview).Assembly);
                        string[] names={"Background","Ets2Background"};
                        for(int i=0;i<names.Length;i++)
                            using(var stream=new System.IO.MemoryStream((byte[])rm.GetObject(names[i])))
                            using(var image=Image.FromStream(stream))result[i]=new Bitmap(image);
                        return result;
                    }
                    catch{foreach(var image in result)if(image!=null)image.Dispose();throw;}
                });
                if(IsDisposed || Disposing)return;
                background=images[0];ets2Background=images[1];images=null;
                previewBackgroundLoaded=true;RefreshCard();Invalidate();
            }
            catch(Exception ex)
            {
                // Do not retry a corrupt embedded resource on every preview tick.
                previewBackgroundLoaded=true;Log.Error(LogEvent.OverlayPreviewError, ex);
            }
            finally
            {
                if(images!=null)foreach(var image in images)if(image!=null)image.Dispose();
                previewBackgroundLoading=false;
            }
        }
        internal void SetGame(string game, bool canPreviewBoth)
        {
            canChooseGame = canPreviewBoth && !cardOnly;
            gameChoice.Visible = canChooseGame;
            gameChoice.AccessibleName = OverlayLanguages.Get(Settings.Language,"profile-preview","Preview game");
            if (Settings.IsOverlayGame(game))
                gameChoice.SelectedIndex = game == "ets2" ? 1 : 0;
            UpdateViewToggle();
        }
        internal void EnableReset(Action action){resetAction=action;resetDefaults.Visible=action!=null;UpdateViewToggle();}
        internal void SetCustomizeButton(Button button)
        {
            customizeButton=button;customizeButton.AutoSize=false;Controls.Add(button);UpdateViewToggle();
        }
        internal int MinimumContentHeight {get{return previewHeaderHeight+(int)Math.Ceiling(180*DeviceDpi/96f);}}
        internal void ShowPosition(){detail=false;UpdateViewToggle();Invalidate();}
        internal void StartPreviewLoading(){if(!cardOnly)LoadPreviewBackgroundsAsync();}
        internal void SetOptions(OverlayOptions value,string title,bool renderCard=true)
        {
            if(titlePreviewCard!=null && value.Key!=options.Key)StopTitleSpeedPreview();
            options=value.Copy();fallbackTitle=title;UpdateViewToggle();if(renderCard)RefreshCard();
        }
        internal void PlayTitleSpeedPreview()
        {
            if(titlePreviewTimer==null || !options.Shows(OverlayInformation.SongTitle))return;
            StopTitleSpeedPreview();
            RefreshCard(animateTitle:true);
        }
        internal void StopTitleSpeedPreview()
        {
            if(titlePreviewCard==null)return;
            titlePreviewTimer.Stop();titlePreviewClock.Reset();
            titlePreviewCard.Dispose();titlePreviewCard=null;
            titlePreviewStrip?.Dispose();titlePreviewStrip=null;
            if(!Disposing)Invalidate();
        }
        private void RefreshCard(bool animateTitle=false)
        {
            OverlayState state;Bitmap logo;
            Func<string,string,string> label=(resourceKey,en)=>OverlayLanguages.Get(Settings.Language,resourceKey,en);
            string exampleSong=label("example-song-title","Example artist – Example song");
            string snapshot=OverlayDesign.PreviewSnapshot(gameChoice.SelectedIndex==1?"ets2":"ats",fallbackTitle,
                label("example-format","Example format"),label("example-location","Example city, ST"),
                exampleSong,options,out state,out logo);
            example=snapshot.StartsWith("example|",StringComparison.Ordinal);
            OverlayDesign.PreviewSurface(gameChoice.SelectedIndex==1?"ets2":"ats",out previewWidth,out previewHeight,out previewDpi);
            string key=options.Key+"|"+options.Mode+"|"+snapshot+"|"+Settings.Language+"|"+previewWidth+"x"+previewHeight+"|"+previewDpi.ToString(System.Globalization.CultureInfo.InvariantCulture);
            try
            {
                if(!animateTitle && key==renderKey)return;
                // The sample uses the same program artwork as the web UI.
                if(example && logo==null)logo=OverlayDesign.LoadPreviewLogo();
                if(animateTitle)
                {
                    // Use the real overlay row and a long sample even when the station has no live title.
                    state.songTitle=String.Concat(Enumerable.Repeat(exampleSong+"   ·   ",12));
                    var sample=OverlayDesign.RenderSongTitlePreview(state,logo,previewWidth,previewHeight,previewDpi,
                        options,out var strip,out var row);
                    if(strip==null){sample.Dispose();return;}
                    titlePreviewCard=sample;titlePreviewStrip=strip;titlePreviewRow=row;
                    titlePreviewClock.Restart();titlePreviewTimer.Start();Invalidate();
                    return;
                }
                var next=OverlayDesign.RenderForSurface(state,logo,previewWidth,previewHeight,previewDpi,options);
                var old=card;card=next;renderKey=key;if(old!=null)old.Dispose();
            }
            catch(Exception ex){Log.Error(LogEvent.OverlayPreviewError, ex);}
            finally{if(logo!=null)logo.Dispose();}
            UpdateViewToggle();Invalidate();
        }
        private void UpdateViewToggle()
        {
            if(cardOnly || previewCaption==null)return;
            float dpi=DeviceDpi/96f;Func<int,int> px=n=>(int)Math.Ceiling(n*dpi);
            viewToggle.Text=OverlayLanguages.Get(Settings.Language,detail?"preview-position":"preview-detail",detail?"Show position":"Show details");
            AccessibleName=OverlayLanguages.Get(Settings.Language,"preview-place-keyboard","Overlay position in the game preview. Use Tab to select a marked position.");
            resetDefaults.Text=OverlayLanguages.Get(Settings.Language,"reset-defaults","Restore defaults");
            previewCaption.Text=OverlayLanguages.Get(Settings.Language,example?"example-preview":"current-preview",example?"Example preview":"Current station");
            gameChoice.SetBounds(px(2),px(2),px(68),gameChoice.Height);
            int available=Math.Max(px(80),ClientSize.Width-px(8));
            Func<Button,int> buttonWidth=b=>Math.Min(available,Math.Max(px(70),b.GetPreferredSize(Size.Empty).Width));
            Func<Button,int,int> buttonHeight=(b,w)=>Math.Max(px(24),TextRenderer.MeasureText(b.Text,b.Font,new Size(Math.Max(1,w-px(18)),Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl).Height+px(10));
            // Visible includes ancestor visibility, which is false before the
            // first show. The configured reset action determines this slot.
            bool showReset=resetAction!=null;
            var actions=new List<Button>();
            if(showReset)actions.Add(resetDefaults);
            if(customizeButton!=null)actions.Add(customizeButton);
            actions.Add(viewToggle);
            int gap=px(6);
            int[] widths=actions.Select(buttonWidth).ToArray();
            int rightWidth=widths.Sum()+gap*(actions.Count-1);
            if(rightWidth>available)
            {
                int usable=Math.Max(actions.Count,available-gap*(actions.Count-1));
                for(int i=0;i<widths.Length;i++)widths[i]=usable/widths.Length;
                rightWidth=widths.Sum()+gap*(actions.Count-1);
            }
            int captionX = px(canChooseGame ? 76 : 2);
            int gameBottom = canChooseGame ? gameChoice.Bottom : 0;
            bool inline=ClientSize.Width-captionX-px(4)-rightWidth>=px(100);
            int captionWidth=Math.Max(px(20),ClientSize.Width-captionX-px(6)-(inline?rightWidth+px(8):0));
            int captionHeight=Math.Max(canChooseGame?gameChoice.Height:0,TextRenderer.MeasureText(previewCaption.Text,previewCaption.Font,new Size(captionWidth,Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl).Height+px(4));
            previewCaption.SetBounds(captionX,px(2),captionWidth,captionHeight);
            int y=inline?px(2):Math.Max(gameBottom,previewCaption.Bottom)+px(4);
            int actionHeight=actions.Select((button,i)=>buttonHeight(button,widths[i])).Max();
            int x=Math.Max(px(2),ClientSize.Width-rightWidth-px(4));
            for(int i=0;i<actions.Count;i++)
            {
                actions[i].SetBounds(x,y,widths[i],actionHeight);
                x+=widths[i]+gap;
            }
            previewHeaderHeight=Math.Max(px(28),Math.Max(viewToggle.Bottom,Math.Max(gameBottom,previewCaption.Bottom))+px(4));
            UpdatePositionButtons();
        }
        private Rectangle GameArea()
        {
            int height=ClientSize.Height-previewHeaderHeight;
            if(height<=0 || Width<=0)return Rectangle.Empty;
            float scale=Math.Min(ClientSize.Width/(float)previewWidth,height/(float)previewHeight);
            int width=(int)(previewWidth*scale),imageHeight=(int)(previewHeight*scale);
            return new Rectangle((Width-width)/2,previewHeaderHeight+(height-imageHeight)/2,width,imageHeight);
        }
        private void UpdatePositionButtons()
        {
            var area = GameArea();
            int padding = Math.Max(2, (int)Math.Round(4 * DeviceDpi / 96f));
            int size = Math.Min((int)Math.Ceiling(28 * DeviceDpi / 96f),
                Math.Min(area.Width / 4, area.Height / 4));

            for (int i = 0; i < positionButtons.Count; i++)
            {
                var button = positionButtons[i];
                button.Visible = !detail && size > 2 * padding;
                if (detail || size <= 2 * padding) continue;

                int column = i < 3 ? i : i == 3 ? 1 : i - 4;
                int x = column == 0 ? area.Left + padding :
                    column == 2 ? area.Right - padding - size : area.Left + (area.Width - size) / 2;
                int y = i < 3 ? area.Top + padding :
                    i == 3 ? area.Top + Math.Max(area.Height / 4, size + 2 * padding) :
                    area.Bottom - padding - size;
                button.SetBounds(x, y, size, size);

                string position = PositionPresets[i];
                string name = OverlayLanguages.Get(Settings.Language, position, PositionNames[i]);
                if (button.AccessibleName != name)
                {
                    button.AccessibleName = name;
                    positionTips.SetToolTip(button, name);
                }
                bool selected = options.Position == position;
                button.BackColor = selected ? SystemColors.Highlight : SystemColors.Control;
                button.ForeColor = selected ? SystemColors.HighlightText : SystemColors.ControlText;
                button.FlatAppearance.MouseOverBackColor = selected ? SystemColors.Highlight : ServerWindowAppearance.Hover;
                button.FlatAppearance.MouseDownBackColor = selected ? SystemColors.Highlight : ServerWindowAppearance.Pressed;
            }
        }
        protected override void OnResize(EventArgs e){base.OnResize(e);if(viewToggle!=null)UpdateViewToggle();}
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);var g=e.Graphics;
            if(cardOnly)
            {
                if(card!=null || titlePreviewCard!=null)PaintCenteredCard(g,0,1f);
                return;
            }
            int header=previewHeaderHeight;
            var area=GameArea();
            if(area.Width==0 || area.Height==0)return;
            g.FillRectangle(Brushes.DimGray,area);
            var backdrop=gameChoice.SelectedIndex==1?ets2Background:background;
            if(backdrop!=null)g.DrawImage(backdrop,area);

            if(card==null)return;
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            if(detail)
            {
                // Deliberate detail zoom is confined to the settings preview. Game placement
                // and the target bitmap remain at their real configured dimensions.
                PaintCenteredCard(g,header,Math.Min(1f,options.Size/100f));
            }
            else
            {
                var p=OverlayPlacement.FromImage(options,previewWidth,previewHeight,previewDpi,card.Width,card.Height);
                float scaleX=area.Width/(float)previewWidth,scaleY=area.Height/(float)previewHeight;
                g.DrawImage(card,new RectangleF(area.X+p.X*scaleX,area.Y+p.Y*scaleY,card.Width*scaleX,card.Height*scaleY));
            }
        }
        private void PaintCenteredCard(Graphics graphics,int header,float relativeScale)
        {
            var image=titlePreviewCard??card;
            int height=ClientSize.Height-header;
            float zoom=Math.Min((ClientSize.Width-16f)/image.Width,(height-12f)/image.Height)*relativeScale;
            if(zoom<=0)return;
            graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            var bounds=new RectangleF((ClientSize.Width-image.Width*zoom)/2,header+(height-image.Height*zoom)/2,image.Width*zoom,image.Height*zoom);
            graphics.DrawImage(image,bounds);
            if(titlePreviewStrip==null)return;
            var row=titlePreviewRow;
            double distance=titlePreviewClock.Elapsed.TotalSeconds*options.SongTitleScrollPixelsPerSecond;
            int offset=Math.Min(titlePreviewStrip.Width-row.Width,(int)distance);
            var target=new RectangleF(bounds.X+row.X*zoom,bounds.Y+row.Y*zoom,row.Width*zoom,row.Height*zoom);
            graphics.DrawImage(titlePreviewStrip,target,new RectangleF(offset,0,row.Width,row.Height),GraphicsUnit.Pixel);
        }
        protected override void Dispose(bool disposing){if(disposing){StopTitleSpeedPreview();titlePreviewTimer?.Dispose();refreshTimer.Stop();refreshTimer.Dispose();positionTips.Dispose();if(card!=null){card.Dispose();card=null;}if(background!=null){background.Dispose();background=null;}if(ets2Background!=null){ets2Background.Dispose();ets2Background=null;}}base.Dispose(disposing);}
    }
}
