using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ClassSetup
{
    internal static class SafeFiles
    {
        internal static string Under(string root,string relative)
        {
            if(string.IsNullOrWhiteSpace(relative) || relative.Contains("\\") || Path.IsPathRooted(relative) ||
               relative.Split('/').Any(s=>s=="" || s=="." || s==".." || s.EndsWith(".") || s.EndsWith(" ") ||
               s.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)",RegexOptions.IgnoreCase)))
                throw new InvalidDataException("Invalid installation path.");
            var path=root;
            CheckLink(path);
            foreach(var part in relative.Split('/')) {
                path=Path.Combine(path,part);
                CheckLink(path);
            }
            return path;
        }
        internal static void CheckLink(string path)
        {
            try {
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("The selected layout contains a linked path: "+path+". Select the actual installation directory.");
            } catch(FileNotFoundException) {} catch(DirectoryNotFoundException) {}
        }
        internal static void Publish(string temp,string dest)
        {
            if(File.Exists(dest)) File.Replace(temp,dest,null); else File.Move(temp,dest);
        }
        internal static void Write(string path,byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=Path.Combine(Path.GetDirectoryName(path),".classv1-"+Guid.NewGuid().ToString("N")+".tmp");
            try {
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    f.Write(bytes,0,bytes.Length); f.Flush(true);
                }
                Publish(temp,path);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        internal static string HashValue(string hash)
        {
            if(hash!="-" && (hash==null || !Regex.IsMatch(hash,@"\A[0-9A-F]{64}\z"))) throw new InvalidDataException("Invalid backup checksum.");
            return hash;
        }
    }

    public sealed class InstalledFile
    {
        public string Path {get;set;}
        public string Original {get;set;}
        public string Installed {get;set;}
        public string Group {get;set;}
    }
    public sealed class Receipt
    {
        public int Format {get;set;}
        public string RoleName {get;set;}
        // Before edition selection, all managed installations included diagnostics.
        public bool? DiagnosticsEnabled {get;set;}
        internal bool IsDev {get{return DiagnosticsEnabled ?? (RoleName != null);}}
        public List<InstalledFile> Files {get;set;}
    }
    public sealed class Change
    {
        public string Path {get;set;}
        public string Before {get;set;}
        public string After {get;set;}
    }

    internal sealed class Storage
    {
        internal const string Folder="CLASSv1.Setup";
        internal const string Index=Folder+"/installed.json";
        private const string Journal=Folder+"/pending.json";
        internal readonly string Root;
        private readonly Packages packages;
        private readonly JavaScriptSerializer json=new JavaScriptSerializer { MaxJsonLength=4*1024*1024 };

        internal Storage(string root,Packages p) { Root=root; packages=p; }
        internal string Full(string rel) { return SafeFiles.Under(Root,rel); }
        internal string Hash(string rel) { return Packages.FileHash(Full(rel)); }
        internal byte[] Bytes(string hash)
        {
            SafeFiles.HashValue(hash);
            if(hash=="-") return null;
            string file=Full(Folder+"/backups/"+hash);
            var data=File.ReadAllBytes(file);
            if(Packages.Digest(data)!=hash) throw new InvalidDataException("A CLASSv1 backup failed its integrity check.");
            return data;
        }
        internal string Store(byte[] data)
        {
            if(data==null) return "-";
            string hash=Packages.Digest(data), f=Full(Folder+"/backups/"+hash);
            if(!File.Exists(f)) SafeFiles.Write(f,data);
            else if(Packages.FileHash(f)!=hash) throw new InvalidDataException("A backup was changed: "+f);
            return hash;
        }
        internal string SavePrior(string path)
        {
            string f=Full(path);
            return File.Exists(f)?Store(File.ReadAllBytes(f)):"-";
        }
        private void ValidatePath(string path)
        {
            if(path!=Index && !packages.Allowed(path)) throw new InvalidDataException("Unrecognized path in installer records: "+path);
            Full(path);
        }
        internal Receipt Read()
        {
            var f=Full(Index);
            if(!File.Exists(f)) return new Receipt {Format=1,Files=new List<InstalledFile>()};
            string record=File.ReadAllText(f);
            Receipt r;
            try {r=json.Deserialize<Receipt>(record);}
            catch(ArgumentException ex) {throw new InvalidDataException("The CLASSv1 installation record is unreadable.",ex);}
            catch(InvalidOperationException ex) {throw new InvalidDataException("The CLASSv1 installation record is unreadable.",ex);}
            Role role;
            if(r==null || r.Format!=1 || r.Files==null || !Enum.TryParse(r.RoleName,out role) ||
               !Enum.IsDefined(typeof(Role),role) || r.Files.Any(i=>i==null || string.IsNullOrEmpty(i.Path)) || r.Files.Select(i=>i.Path).Distinct(Packages.IgnoreCase).Count()!=r.Files.Count)
                throw new InvalidDataException("The existing CLASSv1 installation record is unreadable.");
            foreach(var row in r.Files) {
                if(!packages.Allowed(row.Path)) throw new InvalidDataException("Unexpected installed path.");
                ValidatePath(row.Path); SafeFiles.HashValue(row.Original); SafeFiles.HashValue(row.Installed);
            }
            return r;
        }
        internal void Add(List<Change> plan,string path,string before,string after)
        {
            ValidatePath(path);
            if(before==after) return;
            plan.Add(new Change {Path=path,Before=before,After=after});
        }
        private void Apply(Change c,bool undo)
        {
            ValidatePath(c.Path);
            string from=SafeFiles.HashValue(undo?c.After:c.Before), to=SafeFiles.HashValue(undo?c.Before:c.After);
            string now=Hash(c.Path);
            if(now==to) return;
            if(now!=from) throw new IOException("A file changed during setup: "+c.Path+". Close the game and retry.");
            string f=Full(c.Path);
            if(to=="-") File.Delete(f); else SafeFiles.Write(f,Bytes(to));
        }
        internal void Recover()
        {
            string journal=Full(Journal);
            if(!File.Exists(journal)) return;
            var changes=json.Deserialize<List<Change>>(File.ReadAllText(journal));
            if(changes==null) throw new InvalidDataException("The installation journal is unreadable.");
            // Roll back only entries already written. Any conflicting external edit remains untouched.
            for(int i=changes.Count-1;i>=0;i--) Apply(changes[i],true);
            File.Delete(journal);
        }
        internal void Commit(List<Change> plan, Receipt next)
        {
            string old=SavePrior(Index);
            string after=next==null?"-":Store(Packages.Utf8.GetBytes(json.Serialize(next)));
            Add(plan,Index,old,after);
            if(plan.Count==0) return;
            foreach(var c in plan)
                if(Hash(c.Path)!=c.Before) throw new IOException("A file changed while preparing setup: "+c.Path);
            string journal=Full(Journal);
            SafeFiles.Write(journal,Packages.Utf8.GetBytes(json.Serialize(plan)));
            try { foreach(var c in plan) Apply(c,false); File.Delete(journal); }
            catch { Recover(); throw; }
        }

        internal void Clean(Receipt receipt,IEnumerable<string> paths)
        {
            // Only consider empty parent folders of known files. Never traverse a game tree for deletion.
            var kept=new HashSet<string>(Packages.IgnoreCase);
            if(receipt!=null) foreach(var row in receipt.Files) kept.Add(row.Original);
            var dir=Full(Folder+"/backups");
            if(Directory.Exists(dir)) foreach(string path in Directory.GetFiles(dir)) {
                string name=Path.GetFileName(path);
                if(Regex.IsMatch(name,@"\A[0-9A-F]{64}\z") && !kept.Contains(name)) {
                    SafeFiles.CheckLink(path); File.Delete(path);
                }
            }
            var dirs=new HashSet<string>(Packages.IgnoreCase);
            foreach(string file in paths.Concat(new[]{Folder+"/backups/placeholder"})) {
                string rel=file;
                int slash=rel.LastIndexOf('/');
                while(slash>0) {rel=rel.Substring(0,slash); dirs.Add(rel); slash=rel.LastIndexOf('/');}
            }
            foreach(string rel in dirs.OrderByDescending(s=>s.Length)) {
                // The bundled server and game config folders belong to the game.
                if(rel=="VRising_Server") continue;
                string path=Full(rel);
                if(Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
            }
        }
    }
}
