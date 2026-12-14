using System;
using System.IO;
using System.IO.Compression;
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
    internal static string Run(string path,string role,bool remove,bool dev=false) {
        var engine=New("InstallEngine",New("Packages",cache));
        try {
            return (string)T("InstallEngine").GetMethod("Run",BindingFlags.NonPublic|BindingFlags.Instance)
                .Invoke(engine,new object[]{path,Enum.Parse(T("Role"),role),remove,dev,(Action<string>)Console.WriteLine});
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
    private static string Report(string game, string role, string target, bool dev=true)
    {
        try {
            return (string)T("Diagnostics").GetMethod("Export", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[]{game, Enum.Parse(T("Role"), role), Path.Combine(root,"unity"), target, dev});
        } catch(TargetInvocationException ex) { throw ex.InnerException; }
    }
    private static string ReadEntry(ZipArchive zip, string path)
    {
        var entry=zip.GetEntry(path);
        Check(entry!=null,"Expected "+path);
        using(var reader=new StreamReader(entry.Open())) return reader.ReadToEnd();
    }
    private static void CheckReports(string game, string dedicated)
    {
        var archive=Path.Combine(root,"playtest.zip");
        File.WriteAllText(archive,"existing file");
        ExpectFailure(()=>Report(game,"Guest",archive));
        ExpectFailure(()=>Report(game,"Guest",archive,false));
        Check(File.ReadAllText(archive)=="existing file","Missing logs must preserve an existing file");
        const string path="BepInEx/LogOutput.log";
        const string timing="[Info   :CLASSv1 extra weapon key] FrameTiming ";
        const string fields=" meanMs=4.00 worstMs=35.60 modHudMsPerFrame=0.015 modVisualMsPerFrame=0.005 visualSamples=12 renderOverrides=10\n";
        const string log="[Info   :   BepInEx] Loading [CLASSv1 extra weapon key 0.17.7]\n"+
            timing+"Harvest fps=250.0"+fields+timing+"Combat fps=175.0"+fields+timing+"Combat fps=125.0"+fields+
            timing+"Harvest fps=invalid\n"+
            "[Error  :CLASSv1 extra weapon key] System.InvalidOperationException: token=PRIVATE\n"+
            @"  at ClassV1.Input.HudTicker.Update() in C:\Users\PRIVATE\file.cs:line 45"+"\n"+
            "[Info   :CLASSv1 extra weapon key] Sent Javelin on Weapon Skill 5 utc=2026-12-11T20:00:00.000Z bind=PRIVATE\n";
        Write(game,path,log);
        Write(game,"BepInEx_Server/LogOutput.log","[Info   :CLASSv1 weapon probe] ClassMode actor=Entity(123:1) combat=True time=505.2\n");
        Write(game,"VERSION","VRising: v1.1.13.0-r99712-b17 (202605251526)");
        Write(root,"unity/VRising/Player.log","processorType: Example CPU\nsystemMemorySize: 8192\n"+
            "graphicsDeviceName: Example GPU\nSetResolution 1920, 1080, fullScreenMode FullScreenWindow\n"+
            "password: PRIVATE\nChat: PRIVATE 76561111111111111 192.168.1.1\n");
        Write(root,"unity/VRising/Player-server.log","System.TimeoutException: PRIVATE\n");
        Write(root,"unity/VRising/Player-prev.log","System.PreviousSessionException: PRIVATE\n");
        Write(game,"BepInEx/ErrorLog.log","PRIVATE");
        using (File.Open(Path.Combine(game,"BepInEx/ErrorLog.log"),FileMode.Open,FileAccess.Read,FileShare.None)) {
            Check(Report(game,"Guest",archive).Contains("3 FPS samples"),"Recognized sample count");
        }
        using(var zip=ZipFile.OpenRead(archive)) {
            string summary=ReadEntry(zip,"Summary.txt");
            Check(summary.Contains("150.0 FPS") && summary.Contains("250.0 FPS") &&
                summary.Contains("unreadable or locked") && summary.Contains("Example GPU") &&
                summary.Contains("1920 x 1080") && summary.Contains("0.17.7"),"FPS and hardware summary");
            string csv=ReadEntry(zip,"FrameTiming.csv");
            Check(csv.Contains("1,Harvest,250.0") && csv.Contains("3,Combat,125.0"),"Ordered frame samples");
            string client=ReadEntry(zip,"client/LogOutput.log");
            Check(client.Contains("System.InvalidOperationException") && client.Contains("HudTicker.Update") &&
                client.Contains("Sent Javelin"),"Error and skill context");
            Check(!zip.Entries.Any(e=>e.FullName.Contains("server")),"Guest excludes private host data");
            foreach(var entry in zip.Entries) {
                string data=ReadEntry(zip,entry.FullName);
                Check(!data.Contains("PRIVATE") && !data.Contains("76561111111111111") &&
                    !data.Contains("192.168.1.1") && !data.Contains("PreviousSessionException"),"Filtered personal fields");
            }
        }
        Report(game,"Host",archive);
        using(var zip=ZipFile.OpenRead(archive)) {
            Check(ReadEntry(zip,"private-server/LogOutput.log").Contains("ClassMode combat=True"),"Host mod events");
            Check(ReadEntry(zip,"private-server/Player-server.log").Contains("TimeoutException"),"Host runtime events");
        }
        foreach(string role in new[]{"Host","Guest"}) {
            Check(Report(game,role,archive,false).Contains("Retail report"),"Retail success message");
            using(var zip=ZipFile.OpenRead(archive)) {
                string summary=ReadEntry(zip,"Summary.txt");
                Check(summary.Contains("CLASSv1 Retail report") && summary.Contains("Example GPU") &&
                    summary.Contains("0.17.7") && summary.Contains("v1.1.13.0") && !summary.Contains("PERFORMANCE"),
                    "Basic report has versions and available hardware");
                Check(ReadEntry(zip,"client/LogOutput.log").Contains("InvalidOperationException"),"Retail error signature");
                Check(zip.GetEntry("FrameTiming.csv")==null,"No previous Dev timing data in Retail");
                if(role=="Host")Check(ReadEntry(zip,"private-server/Player-server.log").Contains("TimeoutException"),"Retail host errors");
                else Check(!zip.Entries.Any(e=>e.FullName.Contains("server")),"Retail guest excludes server");
                foreach(var entry in zip.Entries) {
                    string data=ReadEntry(zip,entry.FullName);
                    Check(!data.Contains("PRIVATE") && !data.Contains("76561111111111111") && !data.Contains("192.168.1.1")
                        && !data.Contains("ClassMode") && !data.Contains("Sent Javelin") && !data.Contains("fps="),
                        "Retail excludes personal data and earlier Dev events");
                }
            }
        }
        Write(dedicated,path,"[Info   :   BepInEx] Loading [CLASSv1 weapon probe 0.17.10]\n");
        Report(dedicated,"Server",archive,false);
        using(var zip=ZipFile.OpenRead(archive)) {
            Check(ReadEntry(zip,"dedicated-server/LogOutput.log").Contains("0.17.10") &&
                !ReadEntry(zip,"Summary.txt").Contains("Example CPU"),"Retail dedicated server only");
        }
        Console.WriteLine("PASS Retail exports for host, guest and dedicated server, filtered errors, no stale Dev telemetry.");
        Report(dedicated,"Server",archive);
        using(var zip=ZipFile.OpenRead(archive)) {
            Check(ReadEntry(zip,"dedicated-server/LogOutput.log").Contains("0.17.10") &&
                zip.GetEntry("FrameTiming.csv")==null && !ReadEntry(zip,"Summary.txt").Contains("Example CPU"),"Dedicated only");
        }
        Check(File.ReadAllText(Path.Combine(game,path))==log,"Source log left intact");
        Console.WriteLine("PASS diagnostic ZIP contents, roles, timing, filtering, locked and missing sources, safe replacement.");
    }
    private static byte[] Resource(string name)
    {
        using(var stream=assembly.GetManifestResourceStream(name))
        using(var copy=new MemoryStream()) {
            if(stream==null)throw new Exception("Missing resource "+name);
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }

    private static void CheckEdition(string game, string role, bool dev)
    {
        var plugins=new System.Collections.Generic.Dictionary<string,string> {
            {Client,"client"},{Server,"server"},{"BepInEx/plugins/StrafeFollow/StrafeFollow.dll","follow"}
        };
        foreach(var pair in plugins) {
            if(pair.Key==Server ? role=="Guest" : role=="Server")continue;
            byte[] actual=File.ReadAllBytes(Path.Combine(game,pair.Key));
            Check(actual.SequenceEqual(Resource((dev?"dev-":"")+pair.Value)),role+" installed "+pair.Value);
            Check(!actual.SequenceEqual(Resource((dev?"":"dev-")+pair.Value)),pair.Value+" has distinct editions");
        }
        using(var form=(Form)New("SetupWindow",New("Packages",cache))) {
            var controls=form.Controls.Cast<Control>().ToList();
            controls.OfType<ComboBox>().Single().SelectedIndex=(int)Enum.Parse(T("Role"),role);
            controls.OfType<TextBox>().Single().Text=game;
            Check(controls.OfType<RadioButton>().Single(b=>b.Checked).Text==(dev?"Dev installer":"Retail version"),"Remember edition");
            var export=controls.OfType<Button>().Single(b=>b.Text.StartsWith("Export Diagnostics"));
            var report=controls.OfType<Label>().Single(l=>l.Text.StartsWith(dev?"Dev report":"Retail report"));
            Check(export.Enabled,"Both installed editions allow export");
            controls.OfType<RadioButton>().Single(b=>!b.Checked).Checked=true;
            Check(export.Enabled && report.Text.StartsWith(dev?"Dev report":"Retail report"),"Preview keeps installed report");
            Check(controls.OfType<Button>().Any(b=>b.Text==(dev?"Switch to Retail":"Switch to Dev")),"Edition switch");
        }
    }

    private static void Tests() {
        var host=Fixture("host",false);
        const string cfg="[Bindings]\r\nSecondary = Mouse1\r\n[Connection]\r\nEnablePrivateGame = false\r\n";
        Write(host,Config,cfg);Write(host,"VRising_Server/doorstop_config.ini","custom server settings");
        Write(host,"private-save.save.gz","sentinel save");
        Run(host,"Host",false);
        CheckEdition(host,"Host",false);
        Run(host,"Host",false,true);
        CheckEdition(host,"Host",true);
        Run(host,"Host",false,false);
        CheckEdition(host,"Host",false);
        Check(Encoding.UTF8.GetString(Resource("notice")).Contains("AGPL-3.0-only") &&
            Encoding.UTF8.GetString(Resource("license")).Contains("GNU AFFERO GENERAL PUBLIC LICENSE"),"Bundled license");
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
        CheckEdition(dedicated,"Server",false);
        Run(dedicated,"Server",false,true);
        CheckEdition(dedicated,"Server",true);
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
        CheckReports(fresh,dedicated);
        using(var form=(Form)New("SetupWindow",New("Packages",cache))){
            var controls=form.Controls.Cast<Control>().ToList();
            var modes=controls.OfType<ComboBox>().Single();
            Check(modes.Items.Count==3 && modes.Items[0].ToString()=="Host & Play","role picker");
            modes.SelectedIndex=0;
            var explanation=controls.OfType<Label>().Single(l=>l.Text.Contains("first private launch"));
            Check(controls.OfType<Button>().Any(b=>b.Text=="Check for Updates" && b.Enabled)
                && controls.OfType<Button>().Any(b=>b.Text=="Update Installer" && !b.Enabled)
                && controls.OfType<CheckBox>().Any(c=>c.Text=="Include prereleases")
                && controls.OfType<LinkLabel>().Any(l=>l.Text=="View patch notes")
                && controls.OfType<Label>().Any(l=>l.Text.StartsWith(assembly.GetName().Version.ToString(3))),
                "Installer controls are separate from mod maintenance");
            Check(explanation.Text.Contains("automatically") && explanation.Text.Contains("normally faster"),"host setup explanation");
            modes.SelectedIndex=1;
            Check(!explanation.Text.Contains("first private launch"),"guest role does not show server preparation");
            controls.OfType<TextBox>().Single().Text=fresh;
            Check(controls.OfType<Button>().Any(b=>b.Text=="Install"&&b.Enabled),"Install button");
            Check(controls.OfType<RadioButton>().Single(b=>b.Checked).Text=="Retail version","Fresh default");
            Check(controls.OfType<Button>().Any(b=>b.Text.StartsWith("Export Diagnostics")&&b.Enabled),"Export on a manual Retail installation");
            controls.OfType<RadioButton>().Single(b=>b.Text=="Dev installer").Checked=true;
            Check(controls.OfType<Button>().Any(b=>b.Text.StartsWith("Export Diagnostics")&&b.Enabled),"Export on a manual Dev installation");
        }
        Run(fresh,"Guest",false);
        CheckEdition(fresh,"Guest",false);
        Run(fresh,"Guest",false,true);
        CheckEdition(fresh,"Guest",true);
        var receipt=Path.Combine(fresh,"CLASSv1.Setup/installed.json");
        string current=File.ReadAllText(receipt);
        string legacy=current.Replace("\"DiagnosticsEnabled\":true,","");
        Check(legacy!=current,"Old receipt fixture");
        File.WriteAllText(receipt,legacy);
        CheckEdition(fresh,"Guest",true);
        Console.WriteLine("PASS Retail and Dev payloads and menus for all three roles, migration and edition changes.");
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
