using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace ClassSetup
{
    // The old process stays alive until the replacement has shown its window.
    // No separate updater, command shell, scheduled task or elevated process.
    internal static class SetupUpdate
    {
        private const string Prefix="CLASSV1_SETUP_RESTART_";
        private const string ReadyName=@"Local\CLASSv1-Setup-Ready-";
        private static string PathFor(string target,string id,string extension)
        {
            return Path.Combine(Path.GetDirectoryName(target),".classv1-"+id+extension);
        }

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        private static extern bool MoveFileEx(string from,string to,int flags);

        internal static void Install(SetupRelease release,Role role,string directory,bool dev)
        {
            var next=UpdateFeed.Download(release);
            RestartWithVerifiedInstaller(release.Number,next,role,directory,dev);
        }

        internal static void RestartWithVerifiedInstaller(Version version,byte[] next,Role role,string directory,bool dev)
        {
            string current=typeof(SetupUpdate).Assembly.Location;
            Replace(current,version,next,(backupId,oldHash)=>Restart(current,backupId,oldHash,role,directory,dev));
        }

        // Only called with authenticated bytes. Stage on the same volume. Keep a
        // read lock on the installed bytes from the last check through startup.
        internal static void Replace(string current,Version expected,byte[] next,Action<string,string> launch)
        {
            string id=Guid.NewGuid().ToString("N");
            string temp=PathFor(current,id,".tmp"),backup=PathFor(current,id,".bak");
            SafeFiles.CheckLink(current);
            SafeFiles.CheckLink(Path.GetDirectoryName(current));
            string oldHash=Packages.FileHash(current),newHash=Packages.Digest(next);
            if(expected<=UpdateFeed.Current || oldHash=="-" || oldHash==newHash)
                throw new InvalidDataException("Setup requires a newer version.");
            if(AssemblyName.GetAssemblyName(current).Version!=typeof(SetupUpdate).Assembly.GetName().Version)
                throw new IOException("Setup has already changed. Reopen it to check for updates.");
            bool staged=false;
            try {
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    staged=true;f.Write(next,0,next.Length);f.Flush(true);
                }
                if(Packages.FileHash(temp)!=newHash)throw new InvalidDataException("Staged installer verification failed.");
                var identity=AssemblyName.GetAssemblyName(temp);
                if(identity.Name!="CLASSv1-Setup" || identity.Version!=new Version(expected.Major,expected.Minor,expected.Build,0))
                    throw new InvalidDataException("The signed installer does not match the release version.");
                if(Packages.FileHash(current)!=oldHash)throw new IOException("Another installer changed this file. Reopen Setup.");
                try {
                    File.Replace(temp,current,backup);
                    using(File.OpenRead(current)) {
                        if(Packages.FileHash(current)!=newHash || Packages.FileHash(backup)!=oldHash)
                            throw new IOException("The replacement could not be verified.");
                        launch(id,oldHash);
                    }
                } catch {
                    // File.Replace cannot take the still-running backup as its
                    // source. MoveFileEx renames it back without copying it.
                    if(File.Exists(backup)) {
                        string hash=Packages.FileHash(current);
                        if(Packages.FileHash(backup)!=oldHash || (hash!="-" && hash!=newHash) ||
                            !MoveFileEx(backup,current,1|8))
                            throw new IOException("Could not restore automatically. Keep the backup at "+backup);
                    }
                    throw;
                }
            } finally {
                if(staged && File.Exists(temp))File.Delete(temp);
            }
        }

        private static void Restart(string path,string id,string hash,Role role,string directory,bool dev)
        {
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,ReadyName+id))
            using(var parent=Process.GetCurrentProcess()) {
                var start=new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)};
                start.EnvironmentVariables[Prefix+"ID"]=id;
                start.EnvironmentVariables[Prefix+"PID"]=parent.Id.ToString();
                start.EnvironmentVariables[Prefix+"HASH"]=hash;
                start.EnvironmentVariables[Prefix+"ROLE"]=role.ToString();
                start.EnvironmentVariables[Prefix+"FOLDER"]=directory;
                start.EnvironmentVariables[Prefix+"DEV"]=dev?"1":"0";
                using(var child=Process.Start(start)) {
                    var timer=Stopwatch.StartNew();
                    while(!ready.WaitOne(150)) {
                        if(child.HasExited || timer.Elapsed.TotalSeconds>30)
                            throw new IOException("The new Setup could not start. The previous installer was restored.");
                    }
                }
            }
        }

        private static string Take(string field)
        {
            var value=Environment.GetEnvironmentVariable(Prefix+field);
            Environment.SetEnvironmentVariable(Prefix+field,null);
            return value;
        }

        internal static bool Resume(Action<Role,string,bool> restore)
        {
            string id=Take("ID");
            if(id==null)return false;
            string hash=Take("HASH"),dir=Take("FOLDER"),selected=Take("ROLE"),dev=Take("DEV");
            int pid;
            Guid token;
            Role role;
            if(!int.TryParse(Take("PID"),out pid) || !Guid.TryParseExact(id,"N",out token) ||
                !Enum.TryParse(selected,out role) || !Enum.IsDefined(typeof(Role),role))throw new InvalidDataException();
            string backup=PathFor(typeof(SetupUpdate).Assembly.Location,token.ToString("N"),".bak");
            using(var ready=EventWaitHandle.OpenExisting(ReadyName+id)) {
                var parent=Process.GetProcessById(pid);
                SafeFiles.CheckLink(backup);
                if(hash=="-" || Packages.FileHash(backup)!=hash)throw new InvalidDataException();
                restore(role,dir??"",dev=="1");
                ready.Set();
                // Finish cleanup even if the player closes the reopened window immediately.
                new Thread(()=>{
                    using(parent) {
                        try {
                            if(!parent.WaitForExit(10000))return;
                            for(int attempt=0;attempt<10;attempt++) {
                                try {
                                    SafeFiles.CheckLink(backup);
                                    if(Packages.FileHash(backup)==hash)File.Delete(backup);
                                    return;
                                } catch(IOException){} catch(UnauthorizedAccessException){}
                                Thread.Sleep(150);
                            }
                        } catch(InvalidOperationException){} catch(System.ComponentModel.Win32Exception){}
                    }
                }).Start();
            }
            return true;
        }
    }
}
