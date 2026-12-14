using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClassSetup
{
    internal sealed partial class SetupWindow
    {
        private const string Preferences=@"HKEY_CURRENT_USER\Software\CLASSv1\Setup";
        private readonly Button check=new Button(),upgrade=new Button();
        private readonly CheckBox previews=new CheckBox();
        private readonly LinkLabel notes=new LinkLabel();
        private readonly Label available=new Label(),updateStatus=new Label();
        private SetupRelease[] releases;
        private SetupRelease latest;
        private bool checking;

        private void AddUpdates()
        {
            LabelAt("",26,490,558,1).BackColor=Color.FromArgb(210,218,226);
            LabelAt("Installer updates",26,499,155,24).Font=new Font(Font,FontStyle.Bold);
            Place(previews,183,498,210,26);
            previews.Text="Include prereleases";
            previews.Checked=true;
            try { previews.Checked=!object.Equals(Registry.GetValue(Preferences,"Previews",1),0); }
            catch(Exception) { /* Keep defaults if preferences are unavailable. */ }
            Place(notes,407,498,177,24);
            notes.Text="View patch notes";notes.TextAlign=ContentAlignment.MiddleRight;
            notes.LinkColor=Color.FromArgb(33,78,107);
            LabelAt("Current",26,530,90,24);
            LabelAt(UpdateFeed.Current+"     ·     "+UpdateFeed.ReleaseDate,119,530,287,24);
            LabelAt("Available",26,557,90,24);
            Place(available,119,557,287,24);
            Place(updateStatus,26,586,378,33);
            updateStatus.ForeColor=hint.ForeColor;updateStatus.AutoEllipsis=true;updateStatus.UseMnemonic=false;
            Place(check,411,528,173,36);check.Text="Check for Updates";
            Place(upgrade,411,569,173,36);upgrade.Text="Update Installer";
            LabelAt("",26,613,558,1).BackColor=Color.FromArgb(210,218,226);
            UpdateButtons();
            check.Click+=async(s,e)=>await CheckUpdates();
            upgrade.Click+=async(s,e)=>await Upgrade();
            previews.CheckedChanged+=(s,e)=>{
                ShowLatest();
                try { Registry.SetValue(Preferences,"Previews",previews.Checked?1:0); }
                catch(Exception) { updateStatus.Text="Could not save this preference."; }
            };
            notes.LinkClicked+=(s,e)=>{
                string tag=latest==null || latest.Number<UpdateFeed.Current?"v"+UpdateFeed.Current:latest.Tag;
                try{ Process.Start(new ProcessStartInfo(UpdateFeed.Releases+"tag/"+tag){UseShellExecute=true}); }
                catch(Exception){updateStatus.Text="Could not open the browser.";}
            };
            Shown+=async(s,e)=>{
                try {
                    if(SetupUpdate.Resume((role,dir,isDev)=>{
                        roleBox.SelectedIndex=(int)role;folder.Text=dir;
                        if(isDev)dev.Checked=true;else retail.Checked=true;
                    })) status.Text="Installer updated. Your installed mod is unchanged.";
                } catch(Exception) { Close();return; }
                await CheckUpdates();
            };
        }

        private void UpdateButtons()
        {
            check.Enabled=previews.Enabled=!busy && !checking;
            upgrade.Enabled=check.Enabled && latest!=null && latest.Number>UpdateFeed.Current && latest.HasUpdateFiles;
            notes.Enabled=credits.Enabled=!busy;
        }

        private void ShowLatest()
        {
            if(releases==null)return;
            latest=UpdateFeed.Latest(releases,previews.Checked);
            available.Text=latest==null?"—":latest.Number+"     ·     "+latest.Date.ToString("MMM d, yyyy",CultureInfo.InvariantCulture);
            updateStatus.Text=latest==null?(previews.Checked?"No published installer found.":"No stable release found.")
                :latest.Number<=UpdateFeed.Current?"Your installer is up to date."
                :!latest.HasUpdateFiles?"Waiting for a signed installer."
                :latest.Preview?"A new prerelease is available.":"A new installer is available.";
            UpdateButtons();
        }

        private async Task CheckUpdates()
        {
            if(busy || checking)return;
            latest=null;checking=true;UpdateButtons();
            available.Text="Checking GitHub…";updateStatus.Text="";
            try {
                var found=await Task.Run(()=>UpdateFeed.Check());
                if(IsDisposed)return;
                releases=found;ShowLatest();
            } catch(Exception) {
                if(IsDisposed)return;
                releases=null;available.Text="Unavailable";
                updateStatus.Text="GitHub check failed. You can retry later.";
            } finally { checking=false;if(!IsDisposed)UpdateButtons(); }
        }

        private async Task Upgrade()
        {
            if(!upgrade.Enabled)return;
            var update=latest;
            if(MessageBox.Show(this,"Replace this installer with "+update.Tag+" and reopen it?\n\n"+
                "Your game files and installed mod will stay unchanged.","Update CLASSv1 Setup",
                MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
            var role=Selected;string directory=folder.Text;bool useDev=dev.Checked;
            SetBusy(true);updateStatus.Text="Downloading and verifying "+update.Tag+"…";
            try {
                await Task.Run(()=>SetupUpdate.Install(update,role,directory,useDev));
            } catch(Exception ex) {
                SetBusy(false);
                updateStatus.Text="Installer update failed.";
                string message=ex is UnauthorizedAccessException?"Move Setup to a writable folder and try again.":ex.Message;
                MessageBox.Show(this,message,"CLASSv1 installer update",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return;
            }
            busy=false;Close();
        }
    }
}
