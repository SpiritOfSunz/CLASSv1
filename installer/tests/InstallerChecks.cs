using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

// Integration runner loads the shipped EXE and invokes the same engine used by its buttons.
internal static class InstallerChecks
{
    private static Assembly assembly;
    private static string cache,root;
    private static Type T(string n){return assembly.GetType("ClassSetup."+n,true);}
    private static object New(string n,params object[] args) {
        return Activator.CreateInstance(T(n),BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,args,null);
    }
    internal static string Run(string path,string role,bool remove) {
        var engine=New("InstallEngine",New("Packages",cache));
        try {
            return (string)T("InstallEngine").GetMethod("Run",BindingFlags.NonPublic|BindingFlags.Instance)
                .Invoke(engine,new object[]{path,Enum.Parse(T("Role"),role),remove,(Action<string>)Console.WriteLine});
        } catch(TargetInvocationException ex) {throw ex.InnerException;}
    }
    private const string Client="BepInEx/plugins/CLASSv1-Input/ClassV1.Input.dll",Server="BepInEx/plugins/CLASSv1-Server/ClassV1.Probe.dll",
        Config="BepInEx/config/classv1.probeinput.cfg",VCF="BepInEx/plugins/deca-VampireCommandFramework/VampireCommandFramework.dll",
        Fix="BepInEx/plugins/Mythic-ServerLaunchFix/ServerLaunchFix.dll",Cam="BepInEx/plugins/zfolmt-RetroCamera/RetroCamera.dll";
    private static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
    private static void Write(string path,string rel,string value){var f=Path.Combine(path,rel);Directory.CreateDirectory(Path.GetDirectoryName(f));File.WriteAllText(f,value);}
    private static string Fixture(string name,bool server) {
        var d=Path.Combine(root,name);
        if(Directory.Exists(d))throw new IOException("Use a fresh test directory.");
        var game=server?"VRisingServer":"VRising";
        Directory.CreateDirectory(Path.Combine(d,game+"_Data"));Write(d,game+".exe","stand-in");
        if(!server)Write(d,"VRising_Server/VRisingServer.exe","stand-in");
        return d;
    }
    private static void ExpectFailure(Action op) {
        bool failed=false;try{op();}catch(IOException){failed=true;}catch(UnauthorizedAccessException){failed=true;}
        Check(failed,"Expected a rejected operation");
    }
    private static void Tests() {
        var host=Fixture("host",false);
        const string cfg="[Bindings]\r\nSecondary = Mouse1\r\n[Connection]\r\nEnablePrivateGame = false\r\n";
        Write(host,Config,cfg);Write(host,"VRising_Server/doorstop_config.ini","custom server settings");
        Write(host,"private-save.save.gz","sentinel save");
        Run(host,"Host",false);
        foreach(string f in new[]{Client,Server,VCF,Fix,Cam,"BepInEx/plugins/StrafeFollow/StrafeFollow.dll","winhttp.dll","BepInEx/core/BepInEx.Unity.IL2CPP.dll","dotnet/coreclr.dll"})
            Check(File.Exists(Path.Combine(host,f)),"Missing host file "+f);
        string config=Path.Combine(host,Config);
        Check(File.ReadAllText(config).Contains("EnablePrivateGame = true") && File.ReadAllText(config).Contains("Mouse1"),"keybind preservation");
        var client=Path.Combine(host,Client);
        var expected=File.ReadAllBytes(client);
        File.WriteAllText(client,"corrupt");
        Write(host,"doorstop_config.ini","incomplete file");
        Run(host,"Host",false);Check(expected.SequenceEqual(File.ReadAllBytes(client)),"repair corrupted DLL");
        Check(File.ReadAllText(Path.Combine(host,"doorstop_config.ini")).Contains("BepInEx.Unity.IL2CPP.dll"),"repair owned loader configuration");
        File.Delete(Path.Combine(host,VCF));
        Run(host,"Host",false);Check(File.Exists(Path.Combine(host,VCF)),"repair missing dependency");
        File.AppendAllText(config,"\r\n[Another]\r\nCustom = preserved\r\n");
        File.Copy(Path.Combine(host,"winhttp.dll"),Path.Combine(host,"VRising_Server/winhttp.dll"));
        Run(host,"Guest",false);
        Check(File.Exists(client) && File.Exists(Path.Combine(host,Cam)) && !File.Exists(Path.Combine(host,Server)) &&
            !File.Exists(Path.Combine(host,Fix)) && !File.Exists(Path.Combine(host,VCF)),"role switch");
        Check(File.ReadAllText(config).Contains("EnablePrivateGame = false") && File.ReadAllText(config).Contains("Custom = preserved"),"role config restore");
        Check(!File.Exists(Path.Combine(host,"VRising_Server/winhttp.dll")) && File.ReadAllText(Path.Combine(host,"VRising_Server/doorstop_config.ini"))=="custom server settings","host side effects");
        Run(host,"Guest",true);
        Check(!File.Exists(client) && !File.Exists(Path.Combine(host,"winhttp.dll")) && !Directory.Exists(Path.Combine(host,"CLASSv1.Setup")),"clean uninstall");
        Check(File.ReadAllText(Path.Combine(host,"private-save.save.gz"))=="sentinel save","save preservation");

        var dedicated=Fixture("server",true);Run(dedicated,"Server",false);
        Check(File.Exists(Path.Combine(dedicated,Server)) && File.Exists(Path.Combine(dedicated,VCF)) &&
            !File.Exists(Path.Combine(dedicated,"BepInEx/plugins/StrafeFollow/StrafeFollow.dll")) && !File.Exists(Path.Combine(dedicated,Client)) && !File.Exists(Path.Combine(dedicated,Cam)) &&
            !File.Exists(Path.Combine(dedicated,Fix)) && !File.Exists(Path.Combine(dedicated,Config)),"dedicated role");
        Write(dedicated,"BepInEx/plugins/Other/FriendsMod.dll","external");
        Run(dedicated,"Server",true);
        Check(File.Exists(Path.Combine(dedicated,"winhttp.dll")) && File.Exists(Path.Combine(dedicated,VCF)) &&
            !File.Exists(Path.Combine(dedicated,Server)) && File.Exists(Path.Combine(dedicated,"BepInEx/plugins/Other/FriendsMod.dll")),"shared dependencies");

        var existing=Fixture("manual",false);
        const string alternate="BepInEx/plugins/custom/ClassV1.Input.dll";
        Write(existing,alternate,"older project client");Run(existing,"Guest",false);
        Check(!File.Exists(Path.Combine(existing,Client)) && File.ReadAllBytes(Path.Combine(existing,alternate)).SequenceEqual(expected),"existing alternative path");
        Run(existing,"Guest",true);
        Check(File.ReadAllText(Path.Combine(existing,alternate))=="older project client","restored previous manual DLL");
        var collision=Fixture("collision",false);Write(collision,"winhttp.dll","unrelated loader");
        ExpectFailure(()=>Run(collision,"Guest",false));
        Check(File.ReadAllText(Path.Combine(collision,"winhttp.dll"))=="unrelated loader" && !File.Exists(Path.Combine(collision,Client)),"preexisting incompatible loader");

        var rollback=Fixture("rollback",false);
        Directory.CreateDirectory(Path.Combine(rollback,Client));
        ExpectFailure(()=>Run(rollback,"Guest",false));
        Check(!File.Exists(Path.Combine(rollback,"winhttp.dll")) && !File.Exists(Path.Combine(rollback,Cam)) &&
            !File.Exists(Path.Combine(rollback,"CLASSv1.Setup/installed.json")),"rolled back partial install");

        var fresh=Fixture("guest",false);
        using(var form=(Form)New("SetupWindow",New("Packages",cache))){
            var controls=form.Controls.Cast<Control>().ToList();
            var modes=controls.OfType<ComboBox>().Single();
            Check(modes.Items.Count==3 && modes.Items[0].ToString()=="Host & Play","role picker");
            modes.SelectedIndex=0;
            var explanation=controls.OfType<Label>().Single(l=>l.Text.Contains("first private launch"));
            Check(explanation.Text.Contains("automatically") && explanation.Text.Contains("normally faster"),"host setup explanation");
            modes.SelectedIndex=1;
            Check(!explanation.Text.Contains("first private launch"),"guest role does not show server preparation");
            controls.OfType<TextBox>().Single().Text=fresh;
            Check(controls.OfType<Button>().Any(b=>b.Text=="Install"&&b.Enabled),"Install button");
        }
        Run(fresh,"Guest",false);
        using(var form=(Form)New("SetupWindow",New("Packages",cache))){
            var controls=form.Controls.Cast<Control>().ToList();
            controls.OfType<ComboBox>().Single().SelectedIndex=1;
            controls.OfType<TextBox>().Single().Text=fresh;
            Check(controls.OfType<Button>().Any(b=>b.Text=="Update / Repair"&&b.Enabled) &&
                controls.OfType<Button>().Any(b=>b.Text=="Uninstall"&&b.Enabled),"maintenance buttons");
        }
        cache=Path.Combine(root,"offline-cache");
        Run(fresh,"Guest",true);
        Check(!Directory.Exists(cache),"offline uninstall requested packages");
        Console.WriteLine("PASS installation roles, maintenance UI, repair, role switch, config, save, shared dependencies, alternate path, rollback, uninstall.");
    }
    [STAThread]
    private static int Main(string[] args){
        try{
            assembly=Assembly.LoadFrom(args[0]); cache=args[1]; root=args[2];
            if(args.Length==5)Console.WriteLine(Run(root,args[3],args[4]=="remove"));else Tests();
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
