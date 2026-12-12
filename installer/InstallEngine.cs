using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ClassSetup
{
    internal static class Ini
    {
        internal static string Text(byte[] bytes)
        {
            if(bytes==null) return "";
            using(var s=new MemoryStream(bytes)) using(var reader=new StreamReader(s,Encoding.UTF8,true)) return reader.ReadToEnd();
        }
        internal static string Edit(string text,string section,string key,string newValue,out string oldValue)
        {
            oldValue=null;
            string nl=text.Contains("\r\n")?"\r\n":"\n";
            var lines=text.Replace("\r\n","\n").Split('\n').ToList();
            bool inSection=false; int sectionStart=-1;
            for(int i=0;i<lines.Count;i++) {
                string trim=lines[i].Trim();
                if(trim.StartsWith("[") && trim.EndsWith("]")) {
                    inSection=string.Equals(trim,"["+section+"]",StringComparison.OrdinalIgnoreCase);
                    if(inSection) sectionStart=i;
                } else if(inSection) {
                    int eq=lines[i].IndexOf('=');
                    if(eq<0 || !string.Equals(lines[i].Substring(0,eq).Trim(),key,StringComparison.OrdinalIgnoreCase)) continue;
                    oldValue=lines[i].Substring(eq+1).Trim();
                    if(newValue==null) lines.RemoveAt(i);
                    else if(!string.Equals(oldValue,newValue,StringComparison.OrdinalIgnoreCase)) lines[i]=lines[i].Substring(0,eq+1)+" "+newValue;
                    return string.Join(nl,lines);
                }
            }
            if(newValue==null) return text;
            if(sectionStart>=0) lines.Insert(sectionStart+1,key+" = "+newValue);
            else {
                if(lines.Count==1 && lines[0]=="") lines.Clear();
                lines.Add("["+section+"]"); lines.Add(key+" = "+newValue); lines.Add("");
            }
            return string.Join(nl,lines);
        }
    }

    internal sealed class InstallEngine
    {
        private readonly Packages packages;
        internal InstallEngine(Packages p) { packages=p; }
        internal static string Validate(string directory,Role role)
        {
            if(string.IsNullOrWhiteSpace(directory)) throw new IOException("Select the Steam installation folder.");
            string root=Path.GetFullPath(directory.Trim().Trim('"')).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            string stem=role==Role.Server?"VRisingServer":"VRising";
            if(!File.Exists(Path.Combine(root,stem+".exe")) || !Directory.Exists(Path.Combine(root,stem+"_Data")))
                throw new IOException("Select the folder containing "+stem+".exe and "+stem+"_Data.");
            SafeFiles.CheckLink(root); return root;
        }
        private static void CheckRunning(string root)
        {
            foreach(string stem in new[]{"VRising","VRisingServer"}) foreach(var proc in Process.GetProcessesByName(stem)) {
                using(proc) {
                    string exe;
                    try {exe=proc.MainModule.FileName;} catch(System.ComponentModel.Win32Exception){continue;} catch(InvalidOperationException){continue;}
                    if(exe.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Close "+stem+" normally, then run setup again.");
                }
            }
        }
        internal static IEnumerable<string> Plugins(string root)
        {
            foreach(string sub in new[]{"BepInEx/plugins","BepInEx/patchers"}) {
                string dir=SafeFiles.Under(root,sub);
                if(!Directory.Exists(dir)) continue;
                var todo=new Stack<string>(); todo.Push(dir);
                while(todo.Count>0) {
                    var current=todo.Pop();
                    foreach(var file in Directory.EnumerateFiles(current,"*.dll")) {
                        SafeFiles.CheckLink(file);
                        yield return file.Substring(root.Length+1).Replace('\\','/');
                    }
                    foreach(var child in Directory.EnumerateDirectories(current)) {
                        // A linked mod folder may belong to a manager. Never treat it as owned by setup.
                        if((File.GetAttributes(child)&FileAttributes.ReparsePoint)!=0) {
                            yield return child.Substring(root.Length+1).Replace('\\','/')+"/<linked>";
                            continue;
                        }
                        todo.Push(child);
                    }
                }
            }
        }
        internal string Run(string directory,Role role,bool uninstall,bool dev,Action<string> progress)
        {
            string root=Validate(directory,role);
            string id=Packages.Digest(Packages.Utf8.GetBytes(root.ToUpperInvariant()));
            using(var gate=new Mutex(false,@"Local\CLASSv1-Setup-"+id)) {
                try {if(!gate.WaitOne(0)) throw new IOException("Another CLASSv1 setup is working on this installation.");}
                catch(AbandonedMutexException) {}
                try {
                    CheckRunning(root);
                    var db=new Storage(root,packages);
                    db.Recover();
                    var old=db.Read();
                    try {return Execute(db,old,role,uninstall,dev,progress);}
                    catch {
                        if(!File.Exists(db.Full(Storage.Folder+"/pending.json"))) db.Clean(db.Read(),new string[0]);
                        throw;
                    }
                } finally {gate.ReleaseMutex();}
            }
        }
        private string Execute(Storage db,Receipt old,Role role,bool uninstall,bool dev,Action<string> progress)
        {
            if(uninstall && old.RoleName==null) throw new IOException("This folder has no CLASSv1 installation managed by this installer.");
            var next=new Receipt{Format=1,RoleName=role.ToString(),DiagnosticsEnabled=dev,Files=new List<InstalledFile>()};
            var oldFiles=old.Files.ToDictionary(f=>f.Path,Packages.IgnoreCase);
            var claimed=new HashSet<string>(Packages.IgnoreCase);
            var installedPlugins=Plugins(db.Root).ToList();
            var changes=new List<Change>();
            var retained=new HashSet<string>(Packages.IgnoreCase);
            if(!uninstall) {
                if(role==Role.Host && !File.Exists(Path.Combine(db.Root,@"VRising_Server\VRisingServer.exe")))
                    throw new IOException("The bundled VRising_Server folder is missing. Verify V Rising's files in Steam first.");
                var payload=packages.Payload(role,dev,progress);
                progress("Checking the game folder and preparing files...");
                foreach(var a in packages.Assets.Where(x=>Packages.Included(x.Group,role))) {
                    string path=a.Path;
                    if(path.StartsWith("BepInEx/plugins/")) {
                        var matches=installedPlugins.Where(p=>Packages.IgnoreCase.Equals(Path.GetFileName(p),Path.GetFileName(path))).ToList();
                        if(matches.Count>1) throw new IOException("Multiple copies of "+Path.GetFileName(path)+" are installed. Keep one copy and retry.");
                        if(matches.Count==1) path=matches[0];
                    }
                    byte[] desired=payload[a.Path];
                    string current=db.Hash(path);
                    InstalledFile previous; oldFiles.TryGetValue(path,out previous);
                    if(a.Path==Packages.Door && current!="-") {
                        byte[] prior=File.ReadAllBytes(db.Full(path));
                        string ini=Ini.Text(prior), oldEnabled, target;
                        Ini.Edit(ini,"General","target_assembly",null,out target);
                        if(target!=null && Packages.IgnoreCase.Equals(target.Replace('/','\\'),@"BepInEx\core\BepInEx.Unity.IL2CPP.dll")) {
                            string edited=Ini.Edit(ini,"General","enabled","true",out oldEnabled);
                            desired=edited==ini?prior:Packages.Utf8.GetBytes(edited);
                        } else if(target!=null || previous==null || previous.Original!="-") {
                            throw new IOException("The existing doorstop_config.ini selects an unknown loader. Check your BepInEx installation before retrying.");
                        }
                        // A damaged, setup-owned file with no loader target is repaired from the package.
                    } else if(a.Path==Packages.LoaderCfg) {
                        if(current!="-") desired=File.ReadAllBytes(db.Full(path));
                        else desired=Packages.Utf8.GetBytes(Ini.Text(desired).Replace("http://unity.bepinex.dev/","https://unity.bepinex.dev/"));
                    } else if(current!="-" && current!=a.Hash && previous==null && a.Group!="client" && a.Group!="server" && a.Group!="follow") {
                        throw new IOException("An existing dependency differs from the tested version: "+path+
                            ". Update or back up that dependency before retrying.");
                    }
                    Prepare(db,next,changes,claimed,path,a.Group,current,desired,previous);
                }
                if(role==Role.Host) {
                    string path=Packages.Settings, cur=db.Hash(path), prior;
                    byte[] bytes=cur=="-"?null:File.ReadAllBytes(db.Full(path));
                    string ini=Ini.Text(bytes);
                    string edited=Ini.Edit(ini,"Connection","EnablePrivateGame","true",out prior);
                    InstalledFile prev; oldFiles.TryGetValue(path,out prev);
                    Prepare(db,next,changes,claimed,path,"setting",cur,edited==ini?bytes:Packages.Utf8.GetBytes(edited),prev);
                    // ServerLaunchFix writes these three files when the first hosted world launches.
                    // Remember their pre-install contents now so uninstall can restore them safely.
                    foreach(var pair in packages.HostSideEffects) {
                        InstalledFile record; oldFiles.TryGetValue(pair.Key,out record);
                        next.Files.Add(new InstalledFile{Path=pair.Key,Group="hostRuntime",
                            Original=record==null?db.SavePrior(pair.Key):record.Original,
                            Installed=pair.Value=="loader"?packages.Assets.First(x=>x.Path=="winhttp.dll").Hash:pair.Value});
                        claimed.Add(pair.Key);
                    }
                }
            }
            bool external=installedPlugins.Any(p=>{
                InstalledFile f;
                return !claimed.Contains(p) && (!oldFiles.TryGetValue(p,out f) || f.Original!="-" || db.Hash(p)!=f.Installed);
            });
            foreach(var f in old.Files.Where(f=>!claimed.Contains(f.Path))) {
                string cur=db.Hash(f.Path);
                bool restoreExistingDoor = f.Path==Packages.Door && f.Original!="-" && f.Original!=f.Installed;
                if(external && !restoreExistingDoor && (f.Group=="loader" || f.Group=="commands" || f.Group=="camera" || f.Group=="launch" || f.Group=="hostRuntime")) {
                    if(cur!="-") retained.Add("shared mod dependencies");
                    continue;
                }
                if(cur=="-") continue;
                if(cur==f.Installed) {
                    if(cur!=f.Original) {
                        if(f.Original!="-") db.Bytes(f.Original);
                        db.SavePrior(f.Path); db.Add(changes,f.Path,cur,f.Original);
                    }
                } else if(f.Group=="setting" || (f.Path==Packages.Door && f.Original!="-")) {
                    string section=f.Group=="setting"?"Connection":"General";
                    string key=f.Group=="setting"?"EnablePrivateGame":"enabled";
                    string original, actual;
                    Ini.Edit(Ini.Text(db.Bytes(f.Original)),section,key,null,out original);
                    byte[] bytes=File.ReadAllBytes(db.Full(f.Path));
                    var text=Ini.Text(bytes);
                    var updated=Ini.Edit(text,section,key,original,out actual);
                    if(string.Equals(actual,"true",StringComparison.OrdinalIgnoreCase) && updated!=text) {
                        db.SavePrior(f.Path); db.Add(changes,f.Path,cur,db.Store(Packages.Utf8.GetBytes(updated)));
                    }
                } else retained.Add("files changed since installation");
            }
            CheckRunning(db.Root);
            progress(uninstall?"Removing CLASSv1...":"Applying the verified installation...");
            var receipt=uninstall?null:next;
            db.Commit(changes,receipt);
            db.Clean(receipt,changes.Select(c=>c.Path));
            string kept=retained.Count==0?"":" Preserved "+string.Join(" and ",retained)+".";
            if(uninstall) return "CLASSv1 uninstalled. Your saves and personal settings are preserved."+kept;
            if(role==Role.Server) return "Dedicated Server is ready. Start the server normally."+kept;
            if(role==Role.Guest) return "Join Only is ready. Click Play in Steam, then accept your friend's invite. Set your class keys in Bindings under Additional Abilities."+kept;
            return "Host & Play is ready. Open a Private Game through Steam. First-time server setup takes longer. Your world opens automatically, and future launches are normally faster. Clear LAN Server for internet invites. Set your class keys under Additional Abilities."+kept;
        }
        private static void Prepare(Storage db,Receipt next,List<Change> plan,HashSet<string> claimed,
            string path,string group,string current,byte[] desired,InstalledFile prev)
        {
            if(!claimed.Add(path)) throw new InvalidDataException("Duplicate installation path "+path);
            string after=Packages.Digest(desired);
            string original=prev==null?db.SavePrior(path):prev.Original;
            next.Files.Add(new InstalledFile{Path=path,Group=group,Original=original,Installed=after});
            if(current==after) return;
            if(prev!=null) db.SavePrior(path);
            db.Store(desired); db.Add(plan,path,current,after);
        }
    }
}
