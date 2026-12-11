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
[assembly:AssemblyVersion("0.17.10.0")]
[assembly:AssemblyFileVersion("0.17.10.0")]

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

    internal sealed class SetupWindow : Form
    {
        private readonly ComboBox roleBox=new ComboBox();
        private readonly TextBox folder=new TextBox();
        private readonly Label hint=new Label(), status=new Label();
        private readonly Button browse=new Button(), install=new Button(), uninstall=new Button(), credits=new Button();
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
            Text="CLASSv1 Setup"; Font=new Font("Segoe UI",10f); BackColor=Color.White;
            ClientSize=new Size(610,435); FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
            StartPosition=FormStartPosition.CenterScreen; AutoScaleMode=AutoScaleMode.Dpi;
            var heading=LabelAt("CLASSv1 for V Rising",24,17,550,35);
            heading.Font=new Font("Segoe UI",19f,FontStyle.Bold);
            LabelAt("Installation type",26,67,545,22);
            Place(roleBox,26,91,558,32);roleBox.DropDownStyle=ComboBoxStyle.DropDownList;
            roleBox.Items.AddRange(new object[]{"Host & Play","Join Only","Dedicated Server"});
            Place(hint,26,129,558,44); hint.ForeColor=Color.FromArgb(54,65,78);
            LabelAt("Steam game or dedicated server folder",26,178,550,23);
            Place(folder,26,204,461,30);Place(browse,495,202,89,31);browse.Text="Browse…";
            Place(status,26,251,558,79);status.ForeColor=Color.FromArgb(44,57,74);
            Place(bar,26,334,558,8);bar.Visible=false;bar.Style=ProgressBarStyle.Marquee;
            Place(credits,23,368,90,36);credits.Text="Credits";credits.FlatStyle=FlatStyle.Flat;credits.FlatAppearance.BorderSize=0;
            Place(uninstall,292,368,110,36);uninstall.Text="Uninstall";
            Place(install,411,367,173,38);install.Text="Install";install.FlatStyle=FlatStyle.Flat;
            install.BackColor=Color.FromArgb(33,78,107);install.ForeColor=Color.White;
            install.FlatAppearance.BorderSize=0;AcceptButton=install;
            roleBox.SelectedIndexChanged+=(s,e)=>{
                hint.Text=roleTips[roleBox.SelectedIndex]; string found="";
                try{found=SteamFolders.Find(Selected);}catch(IOException){}catch(UnauthorizedAccessException){}
                if(Selected==Role.Server || folder.TextLength==0 || !File.Exists(Path.Combine(folder.Text,"VRising.exe"))) folder.Text=found;
                RefreshState();
            };
            folder.TextChanged+=(s,e)=>RefreshState();
            browse.Click+=(s,e)=>{using(var chooser=new FolderBrowserDialog()){
                chooser.Description="Select the folder containing "+(Selected==Role.Server?"VRisingServer.exe":"VRising.exe");
                chooser.ShowNewFolderButton=false;
                if(Directory.Exists(folder.Text))chooser.SelectedPath=folder.Text;
                if(chooser.ShowDialog(this)==DialogResult.OK)folder.Text=chooser.SelectedPath;
            }};
            install.Click+=async(s,e)=>await Run(false);
            uninstall.Click+=async(s,e)=>await Run(true);
            credits.Click+=(s,e)=>{using(var win=new Form{Text="CLASSv1 credits",Size=new Size(660,460),StartPosition=FormStartPosition.CenterParent})
            using(var body=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Font=Font,
                Text=Packages.Utf8.GetString(Packages.Resource("credits")).Replace("\r\n","\n").Replace("\n",Environment.NewLine)}){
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
            uninstall.Enabled=false;install.Text="Install";install.Enabled=false;
            try {
                string root=InstallEngine.Validate(folder.Text,Selected);
                var store=new Storage(root,packages);
                var r=store.Read();
                bool interrupted=File.Exists(store.Full(Storage.Folder+"/pending.json"));
                bool exists=r.RoleName!=null;
                uninstall.Enabled=exists;install.Enabled=true;
                if(interrupted)status.Text="An interrupted installation was found. Run setup again to recover it.";
                else if(exists) {
                    string current=new[]{"Host & Play","Join Only","Dedicated Server"}[(int)Enum.Parse(typeof(Role),r.RoleName)];
                    status.Text="Installed here: "+current+". You can repair, change installation type, or uninstall.";
                    install.Text=r.RoleName==Selected.ToString()?"Update / Repair":"Change installation";
                } else status.Text="Setup downloads the required packages from Thunderstore and checks them before installing.";
            } catch(Exception ex) {status.Text=ex.Message;}
        }
        private async Task Run(bool remove)
        {
            if(busy)return;
            string directory=folder.Text;Role role=Selected;
            if(remove && MessageBox.Show(this,"Remove the CLASSv1 installation from this folder?\n\n"+directory,
                "Uninstall CLASSv1", MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
            busy=true;roleBox.Enabled=folder.Enabled=browse.Enabled=install.Enabled=uninstall.Enabled=false;
            bar.Visible=true;status.Text="Preparing…";
            string result;
            try{
                IProgress<string> p=new Progress<string>(s=>{if(busy)status.Text=s;});
                result=await Task.Run(()=>new InstallEngine(packages).Run(directory,role,remove,p.Report));
            }catch(Exception ex){
                result=ex is UnauthorizedAccessException
                    ?"Windows denied access. Close setup and use Run as administrator if your Steam folder requires it."
                    :ex.Message;
                MessageBox.Show(this,result,"CLASSv1 Setup",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }finally{
                busy=false;roleBox.Enabled=folder.Enabled=browse.Enabled=true;bar.Visible=false;RefreshState();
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
