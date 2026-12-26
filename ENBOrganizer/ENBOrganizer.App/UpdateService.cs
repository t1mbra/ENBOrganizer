using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;

namespace ENBOrganizer.App
{
    public static class UpdateService
    {
        const string Repo = "t1mbra/ENBOrganizer";
        const string Exe = "ENB Organizer.exe";
        static readonly string[] Files = {
            "lib/ENBOrganizer.Domain.dll","lib/ENBOrganizer.Util.dll","lib/GalaSoft.MvvmLight.dll",
            "lib/GalaSoft.MvvmLight.Extras.dll","lib/GalaSoft.MvvmLight.Platform.dll",
            "lib/MadMilkman.Ini.dll","lib/MaterialDesignColors.dll","lib/MaterialDesignThemes.Wpf.dll",
            "lib/Microsoft.Practices.ServiceLocation.dll","lib/Octokit.dll","lib/System.Windows.Interactivity.dll",
            Exe+".config",Exe
        };
        static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
        public sealed class Release {
            public string tag_name { get; set; }
            public bool draft { get; set; }
            public bool prerelease { get; set; }
            public Asset[] assets { get; set; }
        }
        public sealed class Asset {
            public string name { get; set; }
            public string digest { get; set; }
            public string browser_download_url { get; set; }
        }

        public static string Parse(string json, Version installed)
        {
            return ValidateRelease(new JavaScriptSerializer().Deserialize<Release>(json), installed);
        }

        static string ValidateRelease(Release r, Version installed)
        {
            if (r==null || r.draft || r.prerelease) return null;
            Version next;
            if (r.tag_name==null || !Version.TryParse(r.tag_name.TrimStart('v'),out next) ||
                next.Build<0 || next.Revision!=-1 || r.tag_name!="v"+next) throw new InvalidDataException("Invalid release tag.");
            var current = new Version(installed.Major,installed.Minor,installed.Build);
            if (next<current || (next==current && !FileVersionInfo.GetVersionInfo(typeof(App).Assembly.Location).ProductVersion.Contains("-"))) return null;
            var name="ENB-Organizer-"+next+".zip";
            var asset=(r.assets??new Asset[0]).SingleOrDefault(a=>a.name==name);
            if (asset==null || asset.browser_download_url!="https://github.com/"+Repo+"/releases/download/"+r.tag_name+"/"+name ||
                asset.digest==null || !asset.digest.StartsWith("sha256:") || asset.digest.Length!=71 || !asset.digest.Substring(7).All(Uri.IsHexDigit))
                throw new InvalidDataException("No verified Windows package for "+r.tag_name+".");
            return r.tag_name+"|"+asset.digest.Substring(7);
        }

        static HttpClient Client()
        {
            var client=new HttpClient { Timeout=TimeSpan.FromSeconds(45), MaxResponseContentBufferSize=64*1024*1024 };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ENB-Organizer/"+typeof(App).Assembly.GetName().Version);
            return client;
        }

        static DateTime retryApiAfter;
        static DateTime checkedUntil;
        static string lastResult;

        public static async Task<string> Check()
        {
            if (DateTime.UtcNow < checkedUntil) return lastResult;
            using (var client = Client())
            {
                lastResult = await Query(client, typeof(App).Assembly.GetName().Version);
                checkedUntil = DateTime.UtcNow.AddMinutes(5);
                return lastResult;
            }
        }

        public static async Task<string> Query(HttpClient client, Version installed)
        {
            if (DateTime.UtcNow >= retryApiAfter)
            {
                using (var response = await client.GetAsync("https://api.github.com/repos/"+Repo+"/releases/latest").ConfigureAwait(false))
                {
                    if ((int)response.StatusCode != 403 && (int)response.StatusCode != 429)
                    {
                        response.EnsureSuccessStatusCode();
                        return Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false), installed);
                    }
                    var retry = response.Headers.RetryAfter;
                    retryApiAfter = retry != null && retry.Date.HasValue ? retry.Date.Value.UtcDateTime :
                        DateTime.UtcNow.Add(retry != null && retry.Delta.HasValue ? retry.Delta.Value : TimeSpan.FromMinutes(15));
                }
            }

            // GitHub redirects /latest to the stable tag. Never scrape or execute page content.
            const string releases = "https://github.com/" + Repo + "/releases/";
            string tag;
            using (var page = await client.GetAsync(releases+"latest", HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                page.EnsureSuccessStatusCode();
                var url = page.RequestMessage.RequestUri.AbsoluteUri;
                if (!url.StartsWith(releases+"tag/v", StringComparison.Ordinal))
                    throw new InvalidDataException("Unexpected release address.");
                tag = url.Substring((releases+"tag/").Length);
            }
            Version next;
            if (!Version.TryParse(tag.Substring(1),out next) || next.Build<0 || next.Revision!=-1 || tag!="v"+next)
                throw new InvalidDataException("Unexpected stable tag.");
            if (next < new Version(installed.Major,installed.Minor,installed.Build)) return null;
            var name = "ENB-Organizer-"+next+".zip";
            var download = releases+"download/"+tag+"/"+name;
            var checksum = (await client.GetStringAsync(download+".sha256").ConfigureAwait(false)).Trim();
            var parts = checksum.Split(new[]{' ', '\t'}, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || parts[1] != name || parts[0].Length != 64 || !parts[0].All(Uri.IsHexDigit))
                throw new InvalidDataException("Missing release checksum.");
            var release = new Release { tag_name=tag, assets=new[] {
                new Asset { name=name, digest="sha256:"+parts[0], browser_download_url=download }
            }};
            return ValidateRelease(release, installed);
        }

        static string Hash(string path)
        {
            using (var input=File.OpenRead(path))
            using (var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
        }

        public static void Unpack(string zip,string digest,string version,string stage)
        {
            if (!String.Equals(Hash(zip),digest,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("SHA-256 mismatch.");
            Directory.CreateDirectory(Path.Combine(stage,"lib"));
            using (var archive=ZipFile.OpenRead(zip)) {
                if (archive.Entries.Count!=Files.Length || archive.Entries.Sum(x=>x.Length)>128*1024*1024)
                    throw new InvalidDataException("Unexpected package layout.");
                foreach (var name in Files) {
                    var item=archive.Entries.SingleOrDefault(x=>x.FullName.Replace('\\','/')==name);
                    if (item==null || item.Length==0) throw new InvalidDataException("Missing "+name);
                    item.ExtractToFile(Path.Combine(stage,name));
                }
            }
            if (FileVersionInfo.GetVersionInfo(Path.Combine(stage,Exe)).ProductVersion!=version)
                throw new InvalidDataException("Package version mismatch.");
        }

        static void ValidateFolder(string dir)
        {
            foreach(var file in Files.Concat(new[]{"lib"}))
                if ((File.GetAttributes(Path.Combine(dir,file)) & FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Linked application files are not supported.");
        }

        public static async Task Prepare(string release)
        {
            var parts=release.Split('|');
            string version=parts[0].Substring(1);
            var work=Path.Combine(Root,".enb-update-"+Guid.NewGuid().ToString("N"));
            var backup=Path.Combine(work,"previous");
            bool handedOff=false;
            try {
            Directory.CreateDirectory(Path.Combine(backup,"lib"));
            var zip=Path.Combine(work,"update.zip");
            using (var client=Client()) {
                var bytes=await client.GetByteArrayAsync("https://github.com/"+Repo+"/releases/download/v"+version+"/ENB-Organizer-"+version+".zip");
                await Task.Run(()=> {
                    File.WriteAllBytes(zip,bytes);
                    Unpack(zip,parts[1],version,Path.Combine(work,"next"));
                    ValidateFolder(Root);
                    foreach(var name in Files) File.Copy(Path.Combine(Root,name),Path.Combine(backup,name));
                });
            }
            string signal="ENBUpdate"+Guid.NewGuid().ToString("N");
            using (var ready=new EventWaitHandle(false,EventResetMode.AutoReset,signal)) {
                using (var helper=Process.Start(new ProcessStartInfo(Path.Combine(backup,Exe),
                    "--apply-update "+Process.GetCurrentProcess().Id+" "+signal) { WorkingDirectory=backup,UseShellExecute=false })) {
                    if (!await Task.Run(()=>ready.WaitOne(12000))) {
                        if (!helper.HasExited) helper.Kill();
                        throw new IOException("Updater did not start.");
                    }
                }
            }
            handedOff=true;
            } finally { if (!handedOff) Cleanup(work); }
        }

        static void Cleanup(string work)
        {
            try {
                if ((File.GetAttributes(work) & FileAttributes.ReparsePoint)!=0) return;
                foreach(var sub in new[]{"next","previous"}) {
                    var path=Path.Combine(work,sub);
                    if (!Directory.Exists(path)) continue;
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint)!=0) return;
                    var lib=Path.Combine(path,"lib");
                    if (Directory.Exists(lib) && (File.GetAttributes(lib) & FileAttributes.ReparsePoint)!=0) return;
                    foreach (var name in Files) File.Delete(Path.Combine(path,name));
                    if (Directory.Exists(lib)) Directory.Delete(lib);
                    Directory.Delete(path);
                }
                File.Delete(Path.Combine(work,"update.zip"));
                Directory.Delete(work);
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }

        public static async void Finish(string[] args)
        {
            Guid id;
            int pid;
            if (args.Length!=4 || args[1]!="--updated" || !Guid.TryParseExact(args[2],"N",out id) || !int.TryParse(args[3],out pid)) return;
            var work=Path.Combine(Root,".enb-update-"+id.ToString("N"));
            await Task.Run(()=> {
                try { using (var helper=Process.GetProcessById(pid)) if(!helper.WaitForExit(45000)) return; }
                catch(ArgumentException) {} catch(Exception) { return; }
                if (File.Exists(Path.Combine(work,"success"))) {
                    Cleanup(work);
                    try { File.Delete(Path.Combine(work,"success")); Directory.Delete(work); } catch(Exception) {}
                }
            });
        }

        static void Swap(string source,string target)
        {
            var temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.Copy(source,temp);
                File.Replace(temp,target,null);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }

        public static void Install(string target,string stage,string backup,Action restart)
        {
            ValidateFolder(target);
            ValidateFolder(stage);
            ValidateFolder(backup);
            foreach (var name in Files)
                if (Hash(Path.Combine(target,name))!=Hash(Path.Combine(backup,name))) throw new IOException("Installation changed. Please retry.");
            var changed=new Stack<string>();
            try {
                foreach(var name in Files) {
                    Swap(Path.Combine(stage,name),Path.Combine(target,name));
                    changed.Push(name);
                }
                restart();
            } catch {
                var failed=new List<string>();
                foreach (var name in changed) {
                    try { Swap(Path.Combine(backup,name),Path.Combine(target,name)); }
                    catch { failed.Add(name); }
                }
                if (failed.Count!=0) throw new IOException("Restore application files from "+backup);
                throw;
            }
        }

        public static void Apply(string[] args)
        {
            try {
                using (var parent=Process.GetProcessById(int.Parse(args[2]))) {
                    var exe=parent.MainModule.FileName;
                    if(Path.GetFileName(exe)!=Exe || Hash(exe)!=Hash(Path.Combine(Root,Exe))) throw new IOException("Invalid parent.");
                    var target=Path.GetDirectoryName(exe);
                    var work=Directory.GetParent(Root.TrimEnd('\\')).FullName;
                    Guid token;
                    if (!Path.GetFileName(work).StartsWith(".enb-update-") ||
                        !Guid.TryParseExact(Path.GetFileName(work).Substring(12),"N",out token) ||
                        !String.Equals(Path.GetDirectoryName(work),target,StringComparison.OrdinalIgnoreCase) ||
                        !String.Equals(Path.GetFileName(Root.TrimEnd('\\')),"previous",StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Unexpected updater location.");
                    using (var ready=EventWaitHandle.OpenExisting(args[3])) ready.Set();
                    if(!parent.WaitForExit(30000)) throw new IOException("Close ENB Organizer and try again.");
                    Install(target,Path.Combine(work,"next"),Root,()=>{
                        using (var app=Process.Start(new ProcessStartInfo(exe,"--updated "+Path.GetFileName(work).Substring(12)+" "+Process.GetCurrentProcess().Id){WorkingDirectory=target,UseShellExecute=false})) {
                            for (int i=0;i<100;i++) {
                                if (app.WaitForExit(200)) throw new IOException("New version closed unexpectedly.");
                                app.Refresh();
                                if (app.MainWindowTitle=="ENB Organizer" && app.Responding) return;
                            }
                            if (!app.HasExited) { app.Kill(); app.WaitForExit(); }
                            throw new IOException("New version did not start.");
                        }
                    });
                    File.WriteAllText(Path.Combine(work,"success"),"ok");
                }
            } catch(Exception ex) { MessageBox.Show(ex.Message,"ENB Organizer update"); }
        }
    }
}
