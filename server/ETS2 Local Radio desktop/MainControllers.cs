using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace ETS2_Local_Radio_server
{
    public partial class Main
    {
        private ControllerConfiguration controllerDraft;
        private ControllerHub controllerHub;
        private Button controllerSelector;
        private ToolStripDropDown controllerPopup;
        private CheckedListBox controllerList;
        private TextBox controllerSearch;
        private Label controllerEmpty,controllerHint;
        private Button controllerDone,controllerRemap;
        private readonly ToolTip controllerTips=new ToolTip {AutoPopDelay=20000};
        private Dictionary<string,TextBox> controllerFields;
        private string controllerCaptureAction;
        private long controllerCapture;
        private bool controllerListing;
        private string inventoryKey="";
        private string ControllerText(string key,string en){return OverlayLanguages.Get(Settings.Language,"controller-"+key,en);}
        private sealed class DeviceChoice
        {
            internal ControllerDevice Device;internal string Caption;
            public override string ToString(){return Caption;}
        }
        private void InitialiseControllerControls()
        {
            controllerDraft=Settings.Controllers.Copy();
            controllerFields=new Dictionary<string,TextBox> {{"next",nextButtonTextBox},{"previous",previousButtonTextBox},{"stop",stopButtonTextBox},{"volumeUp",volumeUpButtonTextBox},{"volumeDown",volumeDownButtonTextBox},{"makeFavourite",makeFavouriteButtonTextbox},{"preferFavourite",preferFavouriteButton},{"goToFavourite",goToFavouriteButtonTextbox},{"bestReception",bestReceptionButton},{"overlay",overlayButton}};
            controllerFields.Add("switchBand",switchBandButton);
            comboController.Visible=false;comboController.TabStop=false;
            controllerSelector=new Button {Location=comboController.Location,Size=comboController.Size,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right,TextAlign=ContentAlignment.MiddleLeft};
            groupController.Controls.Add(controllerSelector);controllerSelector.Click+=(o,e)=>OpenControllerSelection();
            foreach(var entry in controllerFields)
            {
                string action=entry.Key;var field=entry.Value;field.ReadOnly=true;field.ShortcutsEnabled=false;
                field.Enter+=(o,e)=>BeginControllerCapture(action);field.MouseDown+=(o,e)=>{if(e.Button==MouseButtons.Left)BeginControllerCapture(action);};
                field.Leave+=(o,e)=>{if(controllerCaptureAction==action)CancelControllerCapture();};
                var menu=new ContextMenuStrip();var clear=new ToolStripMenuItem();menu.Items.Add(clear);
                menu.Opening+=(o,e)=>{clear.Text=ControllerText("clear","Clear binding");};clear.Click+=(o,e)=>ClearControllerBinding(action);field.ContextMenuStrip=menu;
            }
            RefreshControllerLanguage();
        }
        private void StartControllerRuntime()
        {
            StartControllerHub();
            HandleDestroyed+=(o,e)=>{var old=controllerHub;controllerHub=null;if(old!=null)old.Dispose();};
            HandleCreated+=(o,e)=>{if(!IsDisposed && !Disposing)StartControllerHub();};
            joystickTimer.Start();
        }
        private void StartControllerHub()
        {
            var old=controllerHub;controllerHub=null;if(old!=null)old.Dispose();
            controllerCaptureAction=null;controllerCapture=0;inventoryKey="new-window";
            IntPtr controllerWindow=Handle;controllerHub=new ControllerHub(()=>new DirectInputControllerProvider(controllerWindow),Settings.Controllers);
            controllerHub.SetDraft(controllerDraft);RefreshControllerFields();
        }
        private string DeviceCaption(ControllerDevice device,bool shortName=false)
        {
            string name=String.IsNullOrWhiteSpace(device.Name)?ControllerText("unassigned","Unassigned device"):device.Name;
            if(shortName)
            {
                var points=StringInfo.ParseCombiningCharacters(name);if(points.Length>8)name=name.Substring(0,points[8])+"…";
            }
            string suffix=device.Id.StartsWith("di:",StringComparison.Ordinal)?device.Id.Substring(3):device.Id;
            if(suffix.Length>8)suffix=suffix.Substring(0,8);
            return name+" ["+suffix+"]";
        }
        private string DeviceDisplayName(ControllerDevice device)
        {return RadioDeviceLabels.Name(device,controllerDraft,ControllerText("unassigned","Unassigned device"));}
        private string BindingCaption(ControllerBinding binding,bool detail=false)
        {
            ControllerDevice device;if(!controllerDraft.Devices.TryGetValue(binding.DeviceId,out device))device=new ControllerDevice {Id=binding.DeviceId,Name=binding.DeviceId};
            string control=binding.Type=="pov"?"POV "+(binding.Identifier+1)+" "+new[]{"↑","↗","→","↘","↓","↙","←","↖"}[binding.Direction/4500]:binding.Identifier.ToString(CultureInfo.InvariantCulture);
            return (detail?DeviceCaption(device,false):DeviceDisplayName(device))+" · "+control+(detail?"\n"+device.Id:"");
        }
        private void RefreshControllerFields()
        {
            if(controllerFields==null)return;
            foreach(var entry in controllerFields)
            {
                if(controllerCaptureAction==entry.Key)continue;
                ControllerBinding binding;entry.Value.Text=controllerDraft.Bindings.TryGetValue(entry.Key,out binding)?BindingCaption(binding):"";
                if(binding!=null)
                {
                    string text=entry.Value.Text;int split=text.LastIndexOf(" · ",StringComparison.Ordinal);
                    string suffix=split>=0?text.Substring(split):"",name=split>=0?text.Substring(0,split):text;
                    // Keep the input identifier visible. Full device text/identity remains in the tooltip.
                    while(name.Length>3 && TextRenderer.MeasureText(name+suffix,entry.Value.Font).Width>entry.Value.ClientSize.Width-8)
                    {
                        int word=name.IndexOf(' ');if(word>0 && name.IndexOf('[')!=0){name=name.Substring(word+1);continue;}
                        var starts=StringInfo.ParseCombiningCharacters(name);if(starts.Length<2)break;name=name.Substring(0,starts[starts.Length-1]);
                    }
                    entry.Value.Text=name+suffix;
                }
                entry.Value.BackColor=SystemColors.Window;
                string help=RadioText("bindingHelp","New input · Escape: cancel · ×: clear");
                if(entry.Key=="switchBand")help=SwitchBandBindingHelp()+"\n"+help;
                controllerTips.SetToolTip(entry.Value,binding==null?help:BindingCaption(binding,true)+"\n"+help);
            }
        }
        private void RefreshControllerLanguage()
        {
            if(controllerSelector==null)return;
            int count=controllerDraft.Selected.Count;
            controllerSelector.Text=count==0?ControllerText("none","No controller selected"):count==1?ControllerText("one","1 controller selected"):String.Format(CultureInfo.CurrentCulture,ControllerText("many","{0} controllers selected"),count);
            controllerTips.SetToolTip(controllerSelector,String.Join("\n",controllerDraft.Selected.Select(id=>DeviceCaption(controllerDraft.Devices[id])+" · "+id)));
            controllerSelector.TextAlign=RightToLeft==RightToLeft.Yes?ContentAlignment.MiddleRight:ContentAlignment.MiddleLeft;
            RefreshControllerFields();
            if(controllerSearch!=null)
            {
                controllerTips.SetToolTip(controllerSearch,ControllerText("search","Search devices"));controllerHint.Text=ControllerText("search","Search devices")+" · "+ControllerText("save","Apply with Save");controllerTips.SetToolTip(controllerRemap,ControllerText("identity-help","If Windows changes a device identity, reassign it explicitly. Bindings are never moved by name alone."));
                controllerDone.Text=OverlayText("done","Done","");controllerRemap.Text=ControllerText("remap","Reassign…");RefreshControllerList();
            }
        }
        private void UpdateControllerInventory()
        {
            if(controllerHub==null)return;
            var found=controllerHub.Inventory();
            string key=String.Join("|",found.OrderBy(d=>d.Id,StringComparer.Ordinal).Select(d=>d.Id+":"+d.Name+":"+d.Connected+":"+d.Available+":"+d.ButtonCount));if(key==inventoryKey)return;inventoryKey=key;
            controllerDraft.ResolveLegacy(found);
            foreach(var known in controllerDraft.Devices.Values){known.Connected=false;known.Available=false;}
            foreach(var device in found){controllerDraft.Devices[device.Id]=device.Copy();controllerDraft.ResolveButtons(device);}
            controllerHub.SetDraft(controllerDraft);RefreshControllerLanguage();
        }
        private void OpenControllerSelection()
        {
            if(controllerPopup!=null){controllerPopup.Close(ToolStripDropDownCloseReason.CloseCalled);return;}
            CancelControllerCapture();UpdateControllerInventory();
            float dpi=DeviceDpi/96f;Func<int,int> px=n=>(int)Math.Ceiling(n*dpi);
            var screen=controllerSelector.RectangleToScreen(controllerSelector.ClientRectangle);var work=Screen.FromRectangle(screen).WorkingArea;
            int[] bounds=ControllerUiPolicy.Popup(work.X,work.Y,work.Width,work.Height,screen.Left,screen.Top,screen.Bottom,controllerSelector.Width,dpi);
            int x=bounds[0],y=bounds[1],width=bounds[2],height=bounds[3];
            var panel=new TableLayoutPanel {RightToLeft=RightToLeft,Size=new Size(width,height),Padding=new Padding(px(6)),ColumnCount=1,RowCount=4};
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));panel.RowStyles.Add(new RowStyle(SizeType.Absolute,px(28)));panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            controllerHint=new Label {AutoSize=true,Dock=DockStyle.Fill,MaximumSize=new Size(width-px(20),0)};
            controllerSearch=new TextBox {Dock=DockStyle.Fill};controllerList=new CheckedListBox {Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false,HorizontalScrollbar=true};
            controllerEmpty=new Label {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,AutoSize=false};
            var listPanel=new Panel {Dock=DockStyle.Fill};listPanel.Controls.Add(controllerList);listPanel.Controls.Add(controllerEmpty);
            var footer=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,FlowDirection=FlowDirection.RightToLeft,WrapContents=true};
            controllerDone=new Button {AutoSize=true};controllerRemap=new Button {AutoSize=true};footer.Controls.Add(controllerDone);footer.Controls.Add(controllerRemap);
            panel.Controls.Add(controllerHint,0,0);panel.Controls.Add(controllerSearch,0,1);panel.Controls.Add(listPanel,0,2);panel.Controls.Add(footer,0,3);
            controllerPopup=new ToolStripDropDown {RightToLeft=RightToLeft,AutoClose=true,AutoSize=false,Padding=Padding.Empty,Size=new Size(width,height)};
            // AutoClose otherwise dismisses on mouse-down, before the selector's
            // Click runs, causing that same click to open a second dropdown.
            // Let the selector's normal Click close it; other outside clicks,
            // Escape, Done and focus changes retain normal dropdown behaviour.
            controllerPopup.Closing+=(o,e)=>
            {
                if(e.CloseReason==ToolStripDropDownCloseReason.AppClicked && controllerSelector.IsHandleCreated &&
                    controllerSelector.RectangleToScreen(controllerSelector.ClientRectangle).Contains(Cursor.Position))e.Cancel=true;
            };
            var host=new ToolStripControlHost(panel) {AutoSize=false,Size=panel.Size,Padding=Padding.Empty,Margin=Padding.Empty};controllerPopup.Items.Add(host);
            controllerSearch.TextChanged+=(o,e)=>RefreshControllerList();
            controllerList.ItemCheck+=(o,e)=>
            {
                if(controllerListing || !ReferenceEquals(o,controllerList) || e.Index<0 || e.Index>=controllerList.Items.Count)return;var choice=(DeviceChoice)controllerList.Items[e.Index];
                if(e.NewValue==CheckState.Checked)controllerDraft.Selected.Add(choice.Device.Id);else controllerDraft.Selected.Remove(choice.Device.Id);
                controllerHub.SetDraft(controllerDraft);RefreshControllerSummary();
            };
            controllerList.SelectedIndexChanged+=(o,e)=>{if(!ReferenceEquals(o,controllerList) || controllerRemap==null)return;var choice=controllerList.SelectedItem as DeviceChoice;controllerRemap.Enabled=choice!=null && !choice.Device.Connected;};
            controllerList.MouseMove+=(o,e)=>{if(!ReferenceEquals(o,controllerList))return;int index=controllerList.IndexFromPoint(e.Location);if(index>=0)controllerTips.SetToolTip(controllerList,((DeviceChoice)controllerList.Items[index]).Caption+"\n"+((DeviceChoice)controllerList.Items[index]).Device.Id);};
            KeyEventHandler escape=(o,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;if(controllerPopup!=null)controllerPopup.Close();}};
            controllerSearch.KeyDown+=escape;controllerList.KeyDown+=escape;
            KeyEventHandler navigate=(o,e)=>
            {
                if(e.KeyCode==Keys.Tab)
                {
                    var stops=new Control[]{controllerSearch,controllerList,controllerRemap,controllerDone}.Where(c=>c!=null && c.Visible && c.Enabled).ToArray();
                    int current=Array.IndexOf(stops,(Control)o);if(stops.Length>0)stops[(current+(e.Shift?-1:1)+stops.Length)%stops.Length].Focus();
                    e.Handled=true;e.SuppressKeyPress=true;
                }
                else if(e.KeyCode==Keys.Escape && controllerPopup!=null){e.Handled=true;e.SuppressKeyPress=true;controllerPopup.Close();}
                else if(o==controllerSearch && e.KeyCode==Keys.Down && controllerList.Items.Count>0)
                {controllerList.Focus();if(controllerList.SelectedIndex<0)controllerList.SelectedIndex=0;e.SuppressKeyPress=true;}
            };
            controllerSearch.KeyDown+=navigate;controllerList.KeyDown+=navigate;controllerDone.KeyDown+=navigate;controllerRemap.KeyDown+=navigate;
            controllerDone.Click+=(o,e)=>controllerPopup.Close();controllerRemap.Click+=(o,e)=>ReassignController();
            controllerPopup.Closed+=(o,e)=>
            {
                var old=(ToolStripDropDown)o;
                if(ReferenceEquals(old,controllerPopup)){controllerPopup=null;controllerSearch=null;controllerList=null;controllerHint=null;controllerEmpty=null;controllerDone=null;controllerRemap=null;}
                if(!IsDisposed && IsHandleCreated)BeginInvoke(new Action(()=>{old.Dispose();if(!IsDisposed && controllerPopup==null)controllerSelector.Focus();}));else old.Dispose();
            };
            RefreshControllerLanguage();controllerPopup.Show(new Point(x,y));controllerSearch.Focus();
        }
        private void RefreshControllerSummary()
        {
            int count=controllerDraft.Selected.Count;controllerSelector.Text=count==0?ControllerText("none","No controller selected"):count==1?ControllerText("one","1 controller selected"):String.Format(CultureInfo.CurrentCulture,ControllerText("many","{0} controllers selected"),count);
        }
        private void RefreshControllerList()
        {
            if(controllerList==null)return;controllerListing=true;
            try
            {
                string selected=(controllerList.SelectedItem as DeviceChoice)?.Device.Id,query=controllerSearch.Text.Trim();controllerList.Items.Clear();
                foreach(var d in ControllerUiPolicy.Search(controllerDraft.Devices.Values,query))
                {
                    string status=!d.Connected?ControllerText("disconnected","Not connected"):d.Available?ControllerText("connected","Connected"):ControllerText("unavailable","Input unavailable");
                    int index=controllerList.Items.Add(new DeviceChoice {Device=d,Caption=DeviceCaption(d)+" · "+status},controllerDraft.Selected.Contains(d.Id));if(d.Id==selected)controllerList.SelectedIndex=index;
                }
                controllerEmpty.Text=ControllerText("empty","No matching devices");controllerEmpty.Visible=controllerList.Items.Count==0;controllerList.Visible=!controllerEmpty.Visible;
                var row=controllerList.SelectedItem as DeviceChoice;controllerRemap.Enabled=row!=null && !row.Device.Connected;
            }
            finally{controllerListing=false;}
        }
        private void ReassignController()
        {
            var row=controllerList.SelectedItem as DeviceChoice;if(row==null || row.Device.Connected)return;
            ControllerDevice[] choices;
            // Connected devices discovered for display may already have a record, but are
            // still safe targets if neither selected nor referenced by any binding.
            choices=controllerHub.Inventory().Where(d=>d.Connected && !controllerDraft.Selected.Contains(d.Id) && !controllerDraft.Bindings.Values.Any(b=>b.DeviceId==d.Id)).ToArray();
            if(choices.Length==0){MessageBox.Show(this,ControllerText("no-target","No unassigned connected device is available."));return;}
            controllerPopup.Close();
            using(var dialog=new Form {RightToLeft=RightToLeft,RightToLeftLayout=RightToLeft==RightToLeft.Yes,Text=ControllerText("remap","Reassign…"),Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,ClientSize=new Size(560,170)})
            {
                var work=Screen.FromControl(this).WorkingArea;float dpi=DeviceDpi/96f;
                dialog.ClientSize=new Size(Math.Min((int)(560*dpi),Math.Max(240,work.Width-48)),Math.Min((int)(180*dpi),Math.Max(140,work.Height-64)));
                var label=new Label {Text=ControllerText("remap-help","Choose the replacement device explicitly. Saved bindings will follow it after Save."),Dock=DockStyle.Top,AutoSize=true,MaximumSize=new Size(dialog.ClientSize.Width-16,0)};
                var devices=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Top};foreach(var d in choices)devices.Items.Add(new DeviceChoice {Device=d,Caption=DeviceCaption(d)});devices.SelectedIndex=0;
                devices.DropDownWidth=Math.Min(work.Width-32,Math.Max(dialog.ClientSize.Width,choices.Max(d=>TextRenderer.MeasureText(DeviceCaption(d),devices.Font).Width)+24));
                Action deviceTip=()=>{var selected=devices.SelectedItem as DeviceChoice;if(selected!=null)controllerTips.SetToolTip(devices,selected.Caption+"\n"+selected.Device.Id);};devices.SelectedIndexChanged+=(o,e)=>deviceTip();deviceTip();
                var buttons=new FlowLayoutPanel {Dock=DockStyle.Bottom,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,FlowDirection=FlowDirection.RightToLeft};var ok=new Button {Text=OverlayText("done","Done",""),AutoSize=true,DialogResult=DialogResult.OK};var cancel=new Button {Text=OverlayText("cancel","Cancel",""),AutoSize=true,DialogResult=DialogResult.Cancel};buttons.Controls.Add(ok);buttons.Controls.Add(cancel);
                dialog.Controls.Add(devices);dialog.Controls.Add(label);dialog.Controls.Add(buttons);dialog.AcceptButton=ok;dialog.CancelButton=cancel;
                if(dialog.ShowDialog(this)==DialogResult.OK)
                {
                    var replacement=((DeviceChoice)devices.SelectedItem).Device;controllerDraft.Devices.Remove(replacement.Id);controllerDraft.Remap(row.Device.Id,replacement);controllerDraft.ResolveButtons(replacement);controllerHub.SetDraft(controllerDraft);RefreshControllerLanguage();
                }
            }
        }
        private void BeginControllerCapture(string action)
        {
            if(controllerHub==null || controllerCaptureAction==action)return;
            CancelControllerCapture();
            if(controllerDraft.Selected.Count==0){controllerTips.Show(ControllerText("select-first","Select a controller first."),controllerFields[action],0,controllerFields[action].Height,2500);return;}
            controllerCaptureAction=action;controllerHub.SetDraft(controllerDraft);controllerCapture=controllerHub.BeginCapture();
            controllerFields[action].Text=ControllerText("waiting","Press a new input…");controllerFields[action].BackColor=SystemColors.Info;
        }
        private void CancelControllerCapture()
        {
            controllerCaptureAction=null;controllerCapture=0;if(controllerHub!=null)controllerHub.EndCapture();RefreshControllerFields();
        }
        private void ClearControllerBinding(string action){CancelControllerCapture();controllerDraft.Bindings.Remove(action);RefreshControllerFields();}
        private bool ControllerBindingKey(object sender,KeyEventArgs e)
        {
            if(controllerFields==null)return false;var entry=controllerFields.FirstOrDefault(p=>ReferenceEquals(p.Value,sender));if(entry.Key==null)return false;
            if(e.KeyCode==Keys.Escape)CancelControllerCapture();else return true;
            e.Handled=true;e.SuppressKeyPress=true;return true;
        }
        private string ControllerActionName(string action)
        {
            switch(action){case "next":return nextKeyLabel.Text;case "previous":return previousKeyLabel.Text;case "stop":return stopKeyLabel.Text;case "volumeUp":return volumeUpKeyLabel.Text;case "volumeDown":return volumeDownKeyLabel.Text;case "makeFavourite":return makeFavouriteKeyLabel.Text;case "preferFavourite":return preferFavouriteLabel.Text;case "goToFavourite":return goToFavouriteKeyLabel.Text;case "bestReception":return bestReceptionLabel.Text;case "switchBand":return switchBandLabel.Text;default:return overlayToggleLabel.Text;}
        }
        private bool ValidateControllerDraft()
        {
            foreach(var binding in controllerDraft.Bindings)
            {
                string conflict=controllerDraft.Conflict(binding.Key,binding.Value);if(conflict==null)continue;
                MessageBox.Show(this,String.Format(CultureInfo.CurrentCulture,ControllerText("conflict","The same device input is already assigned to {0}; it cannot also be assigned to {1}."),ControllerActionName(conflict),ControllerActionName(binding.Key)));return false;
            }
            return true;
        }
        private void ProcessControllerInput()
        {
            if(controllerHub==null)return;UpdateControllerInventory();
            foreach(var e in controllerHub.Drain())
            {
                if(e.Candidate!=null)
                {
                    if(controllerCaptureAction==null || e.Capture!=controllerCapture)continue;
                    string action=controllerCaptureAction,conflict=controllerDraft.Conflict(action,e.Candidate);CancelControllerCapture();
                    if(conflict!=null)MessageBox.Show(this,String.Format(CultureInfo.CurrentCulture,ControllerText("conflict","The same device input is already assigned to {0}; it cannot also be assigned to {1}."),ControllerActionName(conflict),ControllerActionName(action)));
                    else {controllerDraft.Bindings[action]=e.Candidate.Copy();RefreshControllerFields();}continue;
                }
                if(controllerCaptureAction!=null || IsBindingFocused() || e.Revision!=controllerHub.Revision)continue;
                switch(e.Action)
                {
                    case "next":keyTimeout.Stop();amount++;keyTimeout.Start();break;
                    case "previous":keyTimeout.Stop();amount--;keyTimeout.Start();break;
                    case "stop":writeFile("stop","0");break;
                    case "volumeUp":writeFile("volume","5");break;
                    case "volumeDown":writeFile("volume","-5");break;
                    case "makeFavourite":writeFile("favourite","0");break;
                    case "preferFavourite":writeFile("preferFavourite","0");break;
                    case "goToFavourite":writeFile("goToFavourite","0");break;
                    case "bestReception":writeFile("bestReception","0");break;
                    case "switchBand":writeFile("switchBand","0");break;
                    case "overlay":OverlayDesign.Toggle();break;
                }
            }
        }
    }
}
