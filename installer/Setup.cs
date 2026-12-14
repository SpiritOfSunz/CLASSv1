using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly:AssemblyTitle("CLASSv1 Setup")]
[assembly:AssemblyProduct("CLASSv1")]
[assembly:AssemblyDescription("Host, join, or run a CLASSv1 dedicated server for V Rising")]
[assembly:AssemblyVersion("0.17.15.0")]
[assembly:AssemblyFileVersion("0.17.15.0")]

namespace ClassSetup
{
    internal static class SteamFolders
    {
        private static string Field(string file,string field)
        {
            var m=Regex.Match(file,"\""+Regex.Escape(field)+"\"\\s*\"([^\"]+)\"",RegexOptions.IgnoreCase);
            return m.Success?m.Groups[1].Value.Replace(@"\\",@"\"):"";
        }
        internal static string Find(Role role)
        {
            string steam=(string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null);
            if(string.IsNullOrEmpty(steam)) steam=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
            var libs=new List<string>{steam};
            string vdf=Path.Combine(steam,@"steamapps\libraryfolders.vdf");
            if(File.Exists(vdf)) foreach(Match m in Regex.Matches(File.ReadAllText(vdf),"\"path\"\\s*\"([^\"]+)\""))
                libs.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
            bool dedicated=role==Role.Server;
            foreach(var library in libs.Distinct(Packages.IgnoreCase)) {
                string apps=Path.Combine(library,"steamapps");
                string manifest=Path.Combine(apps,"appmanifest_"+(dedicated?"1829350":"1604030")+".acf");
                string folder=File.Exists(manifest)?Field(File.ReadAllText(manifest),"installdir"):"";
                foreach(string name in new[]{folder,dedicated?"VRisingDedicatedServer":"VRising"}) {
                    if(string.IsNullOrEmpty(name) || name!=Path.GetFileName(name)) continue;
                    string path=Path.Combine(apps,"common",name);
                    if(File.Exists(Path.Combine(path,dedicated?"VRisingServer.exe":"VRising.exe"))) return path;
                }
            }
            return "";
        }
    }

    internal sealed partial class SetupWindow : Form
    {
        private readonly ComboBox roleBox=new ComboBox();
        private readonly TextBox folder=new TextBox();
        private readonly Label hint=new Label(), status=new Label();
        private readonly Button browse=new Button(), install=new Button(), uninstall=new Button(), credits=new Button();
        private readonly Button export=new Button();
        private readonly RadioButton retail=new RadioButton(), dev=new RadioButton();
        private readonly Label reportHint=new Label();
        private string loadedRoot;
        private Role exportRole;
        private bool exportDev;
        private readonly ProgressBar bar=new ProgressBar();
        private bool busy;
        private readonly Packages packages;
        private Role Selected {get{return (Role)roleBox.SelectedIndex;}}
        private readonly string[] roleTips={
            "The first private launch takes longer while your modded server is prepared. Your world opens automatically when ready. Future launches are normally faster.",
            "Join a friend's world or a rented server. Includes the class controls, HUD, and camera.",
            "Install the class rules and command framework on a Windows dedicated server."
        };
        internal SetupWindow(Packages source)
        {
            packages=source;
            Text="CLASSv1 Setup "+UpdateFeed.Current; Font=new Font("Segoe UI",10f); BackColor=Color.White;
            ClientSize=new Size(610,689); FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
            AutoScroll=true;
            StartPosition=FormStartPosition.CenterScreen; AutoScaleMode=AutoScaleMode.Dpi;
            var heading=LabelAt("CLASSv1 for V Rising",24,17,550,35);
            heading.Font=new Font("Segoe UI",19f,FontStyle.Bold);
            LabelAt("Installation type",26,67,545,22);
            Place(roleBox,26,91,558,32);roleBox.DropDownStyle=ComboBoxStyle.DropDownList;
            roleBox.Items.AddRange(new object[]{"Host & Play","Join Only","Dedicated Server"});
            Place(hint,26,129,558,44); hint.ForeColor=Color.FromArgb(54,65,78);
            Place(retail,26,179,155,26);retail.Text="Retail version";retail.Checked=true;
            Place(dev,297,179,190,26);dev.Text="Dev installer";
            retail.Font=dev.Font=new Font(Font,FontStyle.Bold);
            LabelAt("Basic reports from existing logs. CLASSv1 logging stays off.",46,207,245,42).ForeColor=hint.ForeColor;
            LabelAt("Add CLASSv1 events and client FPS samples to reports.",317,207,265,42).ForeColor=hint.ForeColor;
            LabelAt("Steam game or dedicated server folder",26,255,550,23);
            Place(folder,26,281,461,30);Place(browse,495,279,89,31);browse.Text="Browse…";
            Place(status,26,320,558,48);status.ForeColor=Color.FromArgb(44,57,74);status.UseMnemonic=false;status.AutoEllipsis=true;
            Place(bar,26,371,558,8);bar.Visible=false;bar.Style=ProgressBarStyle.Marquee;
            LabelAt("",26,387,558,1).BackColor=Color.FromArgb(210,218,226);
            LabelAt("Playtest report",26,397,350,24).Font=new Font(Font,FontStyle.Bold);
            Place(reportHint,26,423,372,60);reportHint.ForeColor=hint.ForeColor;
            Place(export,411,414,173,38);export.Text="Export Diagnostics…";
            AddUpdates();
            Place(credits,23,627,151,36);credits.Text="License and credits";credits.FlatStyle=FlatStyle.Flat;credits.FlatAppearance.BorderSize=0;
            Place(uninstall,292,627,110,36);uninstall.Text="Uninstall";
            Place(install,411,626,173,38);install.Text="Install";install.FlatStyle=FlatStyle.Flat;
            install.BackColor=Color.FromArgb(33,78,107);install.ForeColor=Color.White;
            install.FlatAppearance.BorderSize=0;AcceptButton=install;
            roleBox.SelectedIndexChanged+=(s,e)=>{
                hint.Text=roleTips[roleBox.SelectedIndex]; string found="";
                try{found=SteamFolders.Find(Selected);}catch(IOException){}catch(UnauthorizedAccessException){}
                if(Selected==Role.Server || folder.TextLength==0 || !File.Exists(Path.Combine(folder.Text,"VRising.exe"))) folder.Text=found;
                RefreshState();
            };
            folder.TextChanged+=(s,e)=>RefreshState();
            retail.CheckedChanged+=(s,e)=>{if(retail.Checked) RefreshState();};
            dev.CheckedChanged+=(s,e)=>{if(dev.Checked) RefreshState();};
            browse.Click+=(s,e)=>{using(var chooser=new FolderBrowserDialog()){
                chooser.Description="Select the folder containing "+(Selected==Role.Server?"VRisingServer.exe":"VRising.exe");
                chooser.ShowNewFolderButton=false;
                if(Directory.Exists(folder.Text))chooser.SelectedPath=folder.Text;
                if(chooser.ShowDialog(this)==DialogResult.OK)folder.Text=chooser.SelectedPath;
            }};
            install.Click+=async(s,e)=>await Run(false);
            uninstall.Click+=async(s,e)=>await Run(true);
            export.Click+=async(s,e)=>await ExportDiagnostics();
            credits.Click+=(s,e)=>{using(var win=new Form{Text="CLASSv1 license, source and credits",Size=new Size(660,460),StartPosition=FormStartPosition.CenterParent})
            using(var body=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Font=Font,
                Text=string.Join("\n\n",new[]{"notice","third-party","credits","kenney","license"}.Select(key=>Packages.Utf8.GetString(Packages.Resource(key)))).Replace("\r\n","\n").Replace("\n",Environment.NewLine)}){
                win.Controls.Add(body);win.ShowDialog(this);
            }};
            FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
            roleBox.SelectedIndex=0;
            if(folder.TextLength>0) {
                try{var r=new Storage(folder.Text,packages).Read(); if(r.RoleName=="Guest")roleBox.SelectedIndex=1;}catch(IOException){}catch(InvalidDataException){}catch(UnauthorizedAccessException){}
            }
        }
        private void Place(Control c,int x,int y,int w,int h){c.SetBounds(x,y,w,h);Controls.Add(c);}
        private Label LabelAt(string text,int x,int y,int w,int h){var l=new Label{Text=text};Place(l,x,y,w,h);return l;}
        private void RefreshState()
        {
            if(busy)return;
            uninstall.Enabled=false;install.Text="Install";install.Enabled=false;export.Enabled=false;
            reportHint.Text="Select your game or server folder to export a local report.";
            try {
                string root=InstallEngine.Validate(folder.Text,Selected);
                var store=new Storage(root,packages);
                var r=store.Read();
                bool interrupted=File.Exists(store.Full(Storage.Folder+"/pending.json"));
                bool exists=r.RoleName!=null;
                if(!Packages.IgnoreCase.Equals(loadedRoot,root)) {
                    loadedRoot=root;
                    if(r.IsDev) dev.Checked=true;
                    else retail.Checked=true;
                }
                exportRole=r.RoleName=="Guest"?Role.Guest:Selected;
                // Previewing an edition change must not change the installed edition's report.
                exportDev=exists?r.IsDev:dev.Checked;
                export.Enabled=true;
                reportHint.Text=exportRole==Role.Server
                    ?(exportDev?"Dev report includes server errors, versions and CLASSv1 events.":"Retail report includes server errors and versions from existing logs.")
                    :(exportDev?"Dev report includes errors, PC specs, CLASSv1 events and FPS. Export before the next launch."
                               :"Retail report includes errors, versions and PC specs. Export before the next launch. FPS requires Dev.");
                uninstall.Enabled=exists;install.Enabled=true;
                if(interrupted)status.Text="An interrupted installation was found. Run setup again to recover it.";
                else if(exists) {
                    string current=new[]{"Host & Play","Join Only","Dedicated Server"}[(int)Enum.Parse(typeof(Role),r.RoleName)];
                    status.Text="Installed here: "+current+" ("+(r.IsDev?"Dev":"Retail")+").";
                    if(r.RoleName!=Selected.ToString()) install.Text="Change installation";
                    else if(r.IsDev!=dev.Checked) install.Text=dev.Checked?"Switch to Dev":"Switch to Retail";
                    else install.Text="Update / Repair";
                } else status.Text="Setup downloads the required packages from Thunderstore and checks them before installing.";
            } catch(Exception ex) {status.Text=ex.Message;}
        }
        private void SetBusy(bool value)
        {
            busy=value;
            retail.Enabled=dev.Enabled=roleBox.Enabled=folder.Enabled=browse.Enabled=!busy;
            bar.Visible=busy;
            if(busy) install.Enabled=uninstall.Enabled=export.Enabled=false;
            else RefreshState();
            UpdateButtons();
        }
        private async Task ExportDiagnostics()
        {
            if(busy)return;
            string directory=folder.Text;
            Role role=exportRole;
            bool includePlaytest=exportDev;
            using(var dialog=new SaveFileDialog {
                Title="Save CLASSv1 playtest report", Filter="ZIP archive (*.zip)|*.zip",
                FileName="CLASSv1-"+(includePlaytest?"Dev":"Retail")+"-"+DateTime.Now.ToString("yyyy-MM-dd-HHmmss")+".zip",
                InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                DefaultExt="zip", RestoreDirectory=true
            }) {
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                string target=dialog.FileName;
                SetBusy(true);
                status.Text="Reading the latest playtest logs…";
                string result;
                try {
                    result=await Task.Run(()=>Diagnostics.Export(directory,role,Diagnostics.GameLogs,target,includePlaytest));
                } catch(Exception ex) {
                    result="Export failed. "+ex.Message;
                    MessageBox.Show(this,result,"CLASSv1 diagnostics",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                } finally { SetBusy(false); }
                status.Text=result;
            }
        }
        private async Task Run(bool remove)
        {
            if(busy)return;
            string directory=folder.Text;Role role=Selected;
            bool useDev=dev.Checked;
            if(remove && MessageBox.Show(this,"Remove the CLASSv1 installation from this folder?\n\n"+directory,
                "Uninstall CLASSv1", MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
            SetBusy(true);
            status.Text="Preparing…";
            string result;
            try{
                IProgress<string> p=new Progress<string>(s=>{if(busy)status.Text=s;});
                result=await Task.Run(()=>new InstallEngine(packages).Run(directory,role,remove,useDev,p.Report));
            }catch(Exception ex){
                result=ex is UnauthorizedAccessException
                    ?"Windows denied access. Close setup and use Run as administrator if your Steam folder requires it."
                    :ex.Message;
                MessageBox.Show(this,result,"CLASSv1 Setup",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }finally{
                SetBusy(false);
            }
            status.Text=result;
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [STAThread]
        private static void Main()
        {
            SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CLASSv1","Packages");
            using(var form=new SetupWindow(new Packages(cache))) Application.Run(form);
        }
    }
}
