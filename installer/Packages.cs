using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace ClassSetup
{
    public enum Role { Host, Guest, Server }

    internal sealed class Asset
    {
        internal string Group, Entry, Path, Hash;
        internal Asset(string group, string entry, string path, string hash)
        {
            Group = group; Entry = entry; Path = path; Hash = hash;
        }
    }

    internal sealed class Packages
    {
        internal const string Client = "BepInEx/plugins/CLASSv1-Input/ClassV1.Input.dll";
        internal const string Server = "BepInEx/plugins/CLASSv1-Server/ClassV1.Probe.dll";
        internal const string Settings = "BepInEx/config/classv1.probeinput.cfg";
        internal const string Door = "doorstop_config.ini";
        internal const string LoaderCfg = "BepInEx/config/BepInEx.cfg";
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        internal static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        internal readonly List<Asset> Assets = new List<Asset>();
        internal readonly Dictionary<string, string[]> Sources = new Dictionary<string, string[]>();
        internal readonly string Cache;

        internal Packages(string cache)
        {
            Cache = cache;
            foreach (string line in Lines("dependencies")) {
                string[] v = line.Split('\t');
                Sources.Add(v[0], v);
            }
            foreach (string line in Lines("catalog")) {
                string[] v = line.Split('\t');
                Assets.Add(new Asset(v[0], v[1], v[2], v[3]));
            }
            Assets.Add(new Asset("client","client",Client,Digest(Resource("client"))));
            Assets.Add(new Asset("server","server",Server,Digest(Resource("server"))));
            Assets.Add(new Asset("follow","follow","BepInEx/plugins/StrafeFollow/StrafeFollow.dll",Digest(Resource("follow"))));
        }

        internal static byte[] Resource(string name)
        {
            using (var s = typeof(Packages).Assembly.GetManifestResourceStream(name))
            using (var mem = new MemoryStream()) { s.CopyTo(mem); return mem.ToArray(); }
        }
        private static IEnumerable<string> Lines(string name)
        {
            return Utf8.GetString(Resource(name)).TrimStart('\uFEFF').Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
        }
        internal static string Digest(byte[] bytes)
        {
            using (var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        }
        internal static string FileHash(string path)
        {
            if (!File.Exists(path)) return "-";
            using (var s=File.OpenRead(path))
            using (var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","");
        }

        internal static bool Included(string group, Role role)
        {
            switch (group) {
                case "camera": case "client": case "follow": return role != Role.Server;
                case "commands": case "server": return role != Role.Guest;
                case "launch": return role == Role.Host;
                case "loader": return true;
                default: return false;
            }
        }

        internal string Fetch(string[] source, Action<string> progress)
        {
            Directory.CreateDirectory(Cache);
            string target=Path.Combine(Cache,source[2]+".zip");
            if (FileHash(target)==source[2]) return target;
            string temp=Path.Combine(Cache,Guid.NewGuid().ToString("N")+".part");
            try {
                progress("Downloading "+source[1].Replace("/", "  "));
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req=(HttpWebRequest)WebRequest.Create("https://thunderstore.io/package/download/"+source[1]+"/");
                req.UserAgent="CLASSv1-Setup/"+typeof(Packages).Assembly.GetName().Version.ToString(3);
                req.Timeout=90000; req.ReadWriteTimeout=90000;
                using (var response=(HttpWebResponse)req.GetResponse())
                using (var input=response.GetResponseStream())
                using (var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    if(response.ResponseUri.Scheme!="https") throw new IOException("An HTTPS download is required.");
                    var buffer=new byte[81920]; int n; long sum=0;
                    while((n=input.Read(buffer,0,buffer.Length))>0) {
                        sum+=n;
                        if(sum>100L*1024*1024) throw new IOException("Unexpected package size for "+source[1]);
                        output.Write(buffer,0,n);
                    }
                }
                if(FileHash(temp)!=source[2]) throw new IOException("The download checksum did not match "+source[1]+". Please retry.");
                if(FileHash(target)==source[2]) return target;
                SafeFiles.Publish(temp,target);
                return target;
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }

        internal Dictionary<string,byte[]> Payload(Role role, bool dev, Action<string> progress)
        {
            var files=new Dictionary<string,byte[]>(IgnoreCase);
            foreach(var group in Assets.Where(a=>Included(a.Group,role)).GroupBy(a=>a.Group)) {
                if(!Sources.ContainsKey(group.Key)) {
                    string prefix = dev ? "dev-" : "";
                    foreach(var a in group) files.Add(a.Path,Resource(prefix+a.Entry));
                    continue;
                }
                using(var z=ZipFile.OpenRead(Fetch(Sources[group.Key],progress))) {
                    foreach(var a in group) {
                        var e=z.GetEntry(a.Entry);
                        if(e==null) throw new InvalidDataException("Missing package file "+a.Entry);
                        using(var s=e.Open()) using(var mem=new MemoryStream()) {
                            s.CopyTo(mem); var bytes=mem.ToArray();
                            if(Digest(bytes)!=a.Hash) throw new InvalidDataException(a.Entry+" failed verification.");
                            files.Add(a.Path,bytes);
                        }
                    }
                }
            }
            return files;
        }

        internal bool Allowed(string path)
        {
            if(IgnoreCase.Equals(path,Settings) || HostSideEffects.ContainsKey(path)) return true;
            if(Assets.Any(a=>IgnoreCase.Equals(a.Path,path))) return true;
            return path.StartsWith("BepInEx/plugins/",StringComparison.OrdinalIgnoreCase) &&
                Assets.Any(a=>a.Path.StartsWith("BepInEx/plugins/") && IgnoreCase.Equals(Path.GetFileName(a.Path),Path.GetFileName(path)));
        }
        internal readonly Dictionary<string,string> HostSideEffects=new Dictionary<string,string>(IgnoreCase) {
            {"VRising_Server/winhttp.dll","loader"},
            {"VRising_Server/doorstop_config.ini","F1A6255540FB0FCD9782A89980EF21A7EF8846A02B948A4527A4DF3FDD3B303A"},
            {"BepInEx_Server/config/BepInEx.cfg","453755730BA878246D7E9C6E8AEAD869F6E466AFE2553D58214BB525A596E8FE"}
        };
    }
}
