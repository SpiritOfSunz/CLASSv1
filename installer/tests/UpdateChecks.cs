using System;
using System.IO;
using System.Text;
using System.Reflection;
using ClassSetup;

#if NEXT
[assembly: AssemblyVersion("1.1.10.0")]
#else
[assembly: AssemblyVersion("1.1.9.0")]
#endif

// Two disposable copies exercise the same Windows replace, restart, and
// readiness handshake as Setup. No game files, real credentials or network.
internal static class UpdateChecks
{
    private const string Folder=@"D:\Steam Games\V Rising Ω\";
    private static void Check(bool ok,string message)
    {
        if(!ok)throw new Exception(message);
    }
    private static void Reject(Action action)
    {
        try {action();}
        catch(InvalidDataException){return;}
        catch(IOException){return;}
        throw new Exception("Expected update rejection");
    }

    private static int Main(string[] args)
    {
        try {
#if NEXT
            bool resumed=SetupUpdate.Resume((role,dir,dev)=>{
                if(dir=="fail")throw new OperationCanceledException();
                Check(role==Role.Server && dev && dir==Folder,"Lost selection");
                File.WriteAllText("resumed.txt",UpdateFeed.Current.ToString());
            });
            Check(resumed,"Expected update handoff");
#else
            var json=@"[
                {'tag_name':'v1.1.9','published_at':'2026-12-12T12:00:00Z'},
                {'tag_name':'v1.1.10','published_at':'2026-12-13T12:00:00Z','prerelease':true,
                  'assets':[{'name':'CLASSv1-Setup.exe','size':1,'state':'uploaded'},
                            {'name':'CLASSv1-Setup.exe.sig','size':384,'state':'uploaded'}]},
                {'tag_name':'v2.0.0','draft':true,'published_at':'2026-12-12T12:00:00Z'},
                {'tag_name':'v2.0.0/other','published_at':'2026-12-12T12:00:00Z'},
                {'tag_name':'v3.0.0','published_at':null}
            ]".Replace('\'','"');
            var releases=UpdateFeed.Read(Encoding.UTF8.GetBytes(json));
            var latest=UpdateFeed.Latest(releases,true);
            Check(releases.Length==2 && latest.Tag=="v1.1.10" && latest.HasUpdateFiles,"Version order or asset selection");
            var stable=UpdateFeed.Latest(releases,false);
            Check(!stable.HasUpdateFiles && stable.Number==UpdateFeed.Current,"Stable filter or missing signature");
            Check(UpdateFeed.Latest(new[]{latest},false)==null,"No stable release");
            string target=Assembly.GetExecutingAssembly().Location;
            var next=File.ReadAllBytes(args[0]);
            var signature=File.ReadAllBytes(args[1]);
            var exe=latest.FileNamed(UpdateFeed.Installer);
            exe.Size=next.Length;
            string original=Packages.FileHash(target);
            exe.Digest="sha256:"+Packages.Digest(next).ToLowerInvariant();
            UpdateFeed.Verify(latest,next,signature);
            next[0]^=1;
            Reject(()=>UpdateFeed.Verify(latest,next,signature));
            exe.Digest=null;
            Reject(()=>UpdateFeed.Verify(latest,next,signature));
            next[0]^=1;
            signature[2]^=1;
            Reject(()=>UpdateFeed.Verify(latest,next,signature));
            signature[2]^=1;
            UpdateFeed.Verify(latest,next,signature);
            Reject(()=>SetupUpdate.RestartWithVerifiedInstaller(stable.Number,next,Role.Host,"",false));
            Reject(()=>SetupUpdate.RestartWithVerifiedInstaller(new Version("2.0.0"),next,Role.Host,"",false));
            using(File.OpenRead(target)) {
                Reject(()=>SetupUpdate.RestartWithVerifiedInstaller(latest.Number,next,Role.Host,"",false));
            }
            Check(Packages.FileHash(target)==original,"Locked file or invalid input changed Setup");
            Reject(()=>SetupUpdate.RestartWithVerifiedInstaller(latest.Number,next,Role.Guest,"fail",false));
            Check(Packages.FileHash(target)==original,"Failed startup rollback");
            Console.WriteLine("PASS releases, filtering, corrupt downloads, signature, downgrade, wrong tag, locked EXE and failed restart.");
            SetupUpdate.RestartWithVerifiedInstaller(latest.Number,next,Role.Server,Folder,true);
#endif
            return 0;
        } catch(OperationCanceledException) {return 2;}
        catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
    }
}
