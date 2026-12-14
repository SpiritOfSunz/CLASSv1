using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ClassSetup
{
    [DataContract]
    internal sealed class ReleaseAsset
    {
        [DataMember(Name="name")] internal string Name { get; set; }
        [DataMember(Name="state")] internal string State { get; set; }
        [DataMember(Name="size")] internal long Size { get; set; }
        [DataMember(Name="digest")] internal string Digest { get; set; }
    }

    [DataContract]
    internal sealed class SetupRelease
    {
        [DataMember(Name="tag_name")] internal string Tag { get; set; }
        [DataMember(Name="prerelease")] internal bool Preview { get; set; }
        [DataMember(Name="draft")] internal bool Draft { get; set; }
        [DataMember(Name="published_at")] internal string Published { get; set; }
        [DataMember(Name="assets")] internal ReleaseAsset[] Assets { get; set; }
        internal Version Number;
        internal DateTime Date;

        internal bool Parse()
        {
            DateTime date;
            if(Draft || Tag==null || !Regex.IsMatch(Tag,@"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") ||
                !Version.TryParse(Tag.Substring(1),out Number) || Tag!="v"+Number ||
                !DateTime.TryParse(Published,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out date))return false;
            Date=date.ToLocalTime();
            return true;
        }
        internal ReleaseAsset FileNamed(string name)
        {
            if(Assets==null)return null;
            var hits=Assets.Where(a=>a!=null && a.Name==name && a.State=="uploaded").ToArray();
            return hits.Length==1?hits[0]:null;
        }
        internal bool HasUpdateFiles {
            get {
                var exe=FileNamed(UpdateFeed.Installer);
                var signature=FileNamed(UpdateFeed.Signature);
                return exe!=null && exe.Size>0 && exe.Size<=UpdateFeed.MaxSize &&
                    signature!=null && signature.Size==384;
            }
        }
    }

    internal static class UpdateFeed
    {
        internal const string Repository="SpiritOfSunz/CLASSv1";
        internal const string Releases="https://github.com/"+Repository+"/releases/";
        internal const string Installer="CLASSv1-Setup.exe", Signature=Installer+".sig";
        internal const int MaxSize=32*1024*1024;
        internal const string ReleaseDate="Dec 13, 2026";
        internal static readonly Version Current=new Version(typeof(UpdateFeed).Assembly.GetName().Version.ToString(3));
        private const string Api="https://api.github.com/repos/"+Repository+"/releases?per_page=100";

        internal static SetupRelease[] Check()
        {
            return Read(Get(Api,4*1024*1024));
        }
        internal static SetupRelease[] Read(byte[] data)
        {
            var parser=new DataContractJsonSerializer(typeof(SetupRelease[]));
            using(var stream=new MemoryStream(data)) {
                var rows=(SetupRelease[])parser.ReadObject(stream);
                if(rows==null)throw new InvalidDataException("Missing GitHub releases.");
                return rows.Where(r=>r!=null && r.Parse()).OrderByDescending(r=>r.Number).ToArray();
            }
        }
        internal static SetupRelease Latest(SetupRelease[] releases,bool previews)
        {
            return releases.FirstOrDefault(r=>previews || !r.Preview);
        }

        // Never execute a URL from release metadata. Construct the asset path from
        // the pinned repository and a validated numeric version.
        internal static byte[] Download(SetupRelease release)
        {
            if(!release.HasUpdateFiles || release.Number<=Current)throw new InvalidDataException("No signed upgrade available.");
            string url=Releases+"download/v"+release.Number+"/";
            var sig=Get(url+Signature,384);
            var bytes=Get(url+Installer,MaxSize);
            Verify(release,bytes,sig);
            return bytes;
        }

        internal static void Verify(SetupRelease release,byte[] bytes,byte[] signature)
        {
            var exe=release.FileNamed(Installer);
            if(exe==null || exe.Size!=bytes.Length || bytes.Length>MaxSize || signature.Length!=384 ||
                (!string.IsNullOrEmpty(exe.Digest) && !string.Equals("sha256:"+Packages.Digest(bytes),exe.Digest,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("The installer download was incomplete or corrupted.");
            using(var rsa=new RSACng()) {
                rsa.ImportParameters(new RSAParameters {
                    Modulus=Convert.FromBase64String(Packages.Utf8.GetString(Packages.Resource("update-key")).Trim()),
                    Exponent=new byte[]{1,0,1}
                });
                if(!rsa.VerifyData(bytes,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
                    throw new InvalidDataException("The installer signature did not match the CLASSv1 release key.");
            }
        }

        private static byte[] Get(string url,int limit)
        {
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            Uri uri=new Uri(url);
            for(int i=0;i<4;i++) {
                if(uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo.Length!=0 ||
                    (uri.Host!="api.github.com" && uri.Host!="github.com" &&
                     uri.Host!="release-assets.githubusercontent.com" && uri.Host!="objects.githubusercontent.com"))
                    throw new InvalidDataException("Unexpected download location.");
                var req=(HttpWebRequest)WebRequest.Create(uri);
                req.UserAgent="CLASSv1-Setup/"+Current;
                req.AllowAutoRedirect=false;
                req.Timeout=req.ReadWriteTimeout=limit==MaxSize?60000:15000;
                req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using(var response=(HttpWebResponse)req.GetResponse()) {
                    if((int)response.StatusCode>=300 && (int)response.StatusCode<400) {
                        uri=new Uri(uri,response.Headers["Location"]);
                        continue;
                    }
                    if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>limit)
                        throw new InvalidDataException("Unexpected release download.");
                    using(var input=response.GetResponseStream())
                    using(var data=new MemoryStream()) {
                        byte[] block=new byte[65536];
                        int n;
                        while((n=input.Read(block,0,block.Length))>0) {
                            if(data.Length+n>limit)throw new InvalidDataException("Download exceeds the size limit.");
                            data.Write(block,0,n);
                        }
                        return data.ToArray();
                    }
                }
            }
            throw new InvalidDataException("Too many GitHub redirects.");
        }
    }
}
