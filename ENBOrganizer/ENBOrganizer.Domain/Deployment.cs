using ENBOrganizer.Domain.Entities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Serialization;

namespace ENBOrganizer.Domain
{
    public sealed class FileLayer
    {
        public string Owner, Blob;
        public bool Direct;
    }
    public sealed class ManagedPath
    {
        public string Relative, Original;
        public List<FileLayer> Layers = new List<FileLayer>();
    }
    public sealed class FileLedger
    {
        public string Revision;
        public List<ManagedPath> Files = new List<ManagedPath>();
        public List<ManagedPath> Originals = new List<ManagedPath>();
        public List<string> Known = new List<string>();
        public List<string> Enabled = new List<string>();
    }

    // One lock per installation. A pending transaction describes the exact pre-write state.
    public sealed class Deployment : IDisposable
    {
        readonly string root, vault, index, pending;
        readonly FileStream gate;
        readonly FileLedger state;
        static readonly StringComparer Match = StringComparer.OrdinalIgnoreCase;
        static readonly XmlSerializer Xml = new XmlSerializer(typeof(FileLedger));

        static string Hash(Stream stream)
        {
            using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(stream)).Replace("-","");
        }

        public static string Storage(Game game)
        {
            using (var input = new MemoryStream(Encoding.UTF8.GetBytes(game.ExecutableDirectory.FullName.TrimEnd('\\').ToUpperInvariant())))
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ENB Organizer","Backups",Hash(input));
        }

        Deployment(Game game)
        {
            root = game.ExecutableDirectory.FullName;
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
            vault = Storage(game);
            if (Below(vault,root) || Below(root,vault)) throw new IOException("Backup location overlaps the game.");
            Directory.CreateDirectory(vault);
            index = Path.Combine(vault,"manifest.xml");
            pending = Path.Combine(vault,"pending.xml");
            gate = File.Open(Path.Combine(vault,"lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            try {
                state = File.Exists(index) ? Read(index) : new FileLedger();
                Recover();
            } catch { gate.Dispose(); throw; }
        }

        public void Dispose() { gate.Dispose(); }
        static bool Below(string path,string parent)
        {
            return (Path.GetFullPath(path).TrimEnd('\\')+"\\").StartsWith(Path.GetFullPath(parent).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
        }
        static FileLedger Read(string path)
        {
            using (var stream = File.OpenRead(path)) return (FileLedger)Xml.Deserialize(stream);
        }
        static void Save(string path,FileLedger value)
        {
            var temp = path + "." + Guid.NewGuid().ToString("N");
            using (var stream = File.Create(temp)) { Xml.Serialize(stream,value); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }

        static void RejectLink(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint)!=0)
                throw new IOException("Linked files and folders are not supported: "+path);
        }
        static string Resolve(string folder,string relative)
        {
            if (String.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.Contains(":"))
                throw new IOException("Invalid library path.");
            var path = folder;
            foreach (var part in relative.Split('\\','/')) {
                if (part.Length==0 || part==".." || part=="." || part.TrimEnd(' ','.')!=part) throw new IOException("Invalid path: "+relative);
                path = Path.Combine(path,part);
                if (Directory.Exists(path) || File.Exists(path)) RejectLink(path);
            }
            if (!Below(path,folder) || Directory.Exists(path)) throw new IOException("File conflict: "+path);
            return path;
        }

        string Blob(string id)
        {
            if (id.Length!=64 || !id.All(Uri.IsHexDigit)) throw new IOException("Invalid backup reference.");
            return Path.Combine(vault,id+".bin");
        }
        string Capture(string path)
        {
            try {
                using (var input = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    string id=Hash(input), dest=Blob(id);
                    if (!File.Exists(dest)) {
                        input.Position=0;
                        var tmp=dest+".tmp";
                        using (var output=File.Create(tmp)) { input.CopyTo(output); output.Flush(true); }
                        File.Move(tmp,dest);
                    }
                    using (var check=File.OpenRead(dest)) if (Hash(check)!=id) throw new IOException("Backup verification failed: "+path);
                    return id;
                }
            } catch (FileNotFoundException) { if (File.Exists(path)) throw; return null; }
              catch (DirectoryNotFoundException) { if (File.Exists(path)) throw; return null; }
        }
        static void Replace(string source,string target,string expected)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.Copy(source,temp);
                using (var check=File.OpenRead(temp)) if (Hash(check)!=expected) throw new IOException("File verification failed: "+target);
                if (File.Exists(target)) File.Replace(temp,target,null);
                else File.Move(temp,target);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        void Put(string relative,string id)
        {
            var path=Resolve(root,relative);
            if (id==null) File.Delete(path);
            else Replace(Blob(id),path,id);
        }

        void Recover()
        {
            if (!File.Exists(pending)) return;
            var undo=Read(pending);
            if (undo.Revision!=ReadRevision()) {
                foreach (var item in undo.Files) {
                    var current=Capture(Resolve(root,item.Relative));
                    if (current==item.Original) continue;
                    if (current!=item.Layers[0].Blob) throw new IOException("File changed during recovery: "+item.Relative);
                    Put(item.Relative,item.Original);
                }
            }
            File.Delete(pending);
        }
        string ReadRevision() { return File.Exists(index) ? Read(index).Revision : null; }

        static string Key(FileSystemEntity item)
        {
            return (item.GetType().Name+"|"+item.Game.Name+"|"+item.Name).ToUpperInvariant();
        }
        static IEnumerable<string> Walk(string dir)
        {
            RejectLink(dir);
            foreach (var file in Directory.GetFiles(dir)) { RejectLink(file); yield return file; }
            foreach (var sub in Directory.GetDirectories(dir))
                foreach (var file in Walk(sub)) yield return file;
        }

        void Include(FileSystemEntity item, Dictionary<string,FileLayer> wanted,bool direct)
        {
            string folder=item.Directory.FullName;
            if (Below(folder,root) || Below(root,folder)) throw new IOException("Keep the library separate from the game.");
            foreach (var file in Walk(folder)) {
                string relative=file.Substring(folder.TrimEnd('\\').Length+1);
                var target=Resolve(root,relative);
                if (Match.Equals(target,Path.GetFullPath(item.Game.ExecutablePath))) throw new IOException("Cannot replace the game executable.");
                wanted[relative]=new FileLayer { Blob=Capture(file) ?? throw new IOException("Missing source: "+file), Direct=direct };
            }
        }

        void Apply(FileSystemEntity item,bool enable)
        {
            string key=Key(item);
            var wanted=new Dictionary<string,FileLayer>(Match);
            if (enable) {
                Include(item,wanted,true);
                var preset=item as Preset;
                if (preset!=null && preset.Binary!=null) Include(preset.Binary,wanted,false);
                if (preset!=null && preset.IsGlobalENBLocalEnabled && preset.Game.GlobalENBLocalFile.Exists)
                    wanted[preset.Game.GlobalENBLocalFile.Name]=new FileLayer { Blob=Capture(preset.Game.GlobalENBLocalFile.FullName) ?? throw new IOException("Missing global INI") };
            }
            if (!enable && !state.Enabled.Contains(key)) throw new IOException("No original backup for this older installation. No game files were changed.");
            var undo=new FileLedger { Revision=Guid.NewGuid().ToString("N") };
            var paths=state.Files.Where(x=>x.Layers.Any(l=>l.Owner==key)).Select(x=>x.Relative).Union(wanted.Keys,Match).ToArray();
            foreach (var relative in paths) {
                string current=Capture(Resolve(root,relative));
                var entry=state.Files.FirstOrDefault(x=>Match.Equals(x.Relative,relative));
                if (entry==null) {
                    entry=new ManagedPath { Relative=relative, Original=current };
                    state.Files.Add(entry);
                    if (current!=null && !state.Originals.Any(x=>Match.Equals(x.Relative,relative) && x.Original==current))
                        state.Originals.Add(new ManagedPath { Relative=relative, Original=current });
                }
                var top=entry.Layers.LastOrDefault();
                if (top!=null && top.Owner!=key) top.Blob=current;
                var previous=entry.Layers.FindIndex(l=>l.Owner==key);
                if (previous>=0) entry.Layers.RemoveAt(previous);
                FileLayer layer;
                if (wanted.TryGetValue(relative,out layer)) {
                    layer.Owner=key;
                    if (previous<0) entry.Layers.Add(layer); else entry.Layers.Insert(previous,layer);
                }
                string next=entry.Layers.Count==0 ? entry.Original : entry.Layers.Last().Blob;
                if (entry.Layers.Count==0) state.Files.Remove(entry);
                if (next!=current) {
                    var change=new ManagedPath { Relative=relative, Original=current };
                    change.Layers.Add(new FileLayer { Blob=next });
                    undo.Files.Add(change);
                }
            }
            if (!state.Known.Contains(key)) state.Known.Add(key);
            state.Enabled.Remove(key);
            if (enable) state.Enabled.Add(key);
            Commit(undo);
        }

        void Commit(FileLedger undo)
        {
            state.Revision=undo.Revision;
            Save(pending,undo);
            try {
                foreach (var change in undo.Files) {
                    if (Capture(Resolve(root,change.Relative))!=change.Original) throw new IOException("File changed: "+change.Relative);
                    Put(change.Relative,change.Layers[0].Blob);
                }
                Save(index,state);
            } catch { Recover(); throw; }
            File.Delete(pending);
        }

        public static void Reconcile(Game game,IEnumerable<FileSystemEntity> items)
        {
            if (game==null || !game.ExecutableDirectory.Exists || !Directory.Exists(Storage(game))) return;
            using (var session=new Deployment(game))
                foreach (var item in items)
                    if (session.state.Known.Contains(Key(item))) item.IsEnabled=session.state.Enabled.Contains(Key(item));
        }

        public static void RequireInactive(Game game)
        {
            if (!Directory.Exists(Storage(game))) return;
            if (!game.ExecutableDirectory.Exists) {
                var store=Storage(game);
                var manifest=Path.Combine(store,"manifest.xml");
                if (File.Exists(Path.Combine(store,"pending.xml")) || (File.Exists(manifest) && Read(manifest).Enabled.Count>0))
                    throw new IOException("Restore the original game folder before changing active deployments.");
                return;
            }
            using (var session=new Deployment(game))
                if (session.state.Enabled.Count>0) throw new IOException("Disable active files before editing or deleting this game.");
        }

        public static void Set(FileSystemEntity item,bool enable)
        {
            if (!item.Game.ExecutableExists) throw new IOException("Game not found: " + item.Game.ExecutablePath);
            using (var session=new Deployment(item.Game)) session.Apply(item,enable);
        }
        public static bool IsManaged(FileSystemEntity item)
        {
            if (!Directory.Exists(Storage(item.Game))) return false;
            using (var d=new Deployment(item.Game)) return d.state.Enabled.Contains(Key(item));
        }

        public static bool DisableWithBackup(FileSystemEntity item, IEnumerable<FileSystemEntity> active,
                                             out Action restore, out string report)
        {
            restore=null;
            report=null;
            if (!item.IsEnabled) return false;
            if (!item.Game.ExecutableExists) throw new IOException("Game not found: "+item.Game.ExecutablePath);
            using (var d=new Deployment(item.Game)) {
                if (d.state.Enabled.Contains(Key(item))) {
                    d.Apply(item,false);
                    return true;
                }
                var undo=new FileLedger { Revision=Guid.NewGuid().ToString("N") };
                int skipped=0;
                var blocked=new HashSet<string>(d.state.Files.Select(x=>x.Relative), Match);
                var peers=active.Where(x=>x.IsEnabled && Match.Equals(x.Game.ExecutableDirectory.FullName,d.root)).ToArray();
                if (!peers.Any(x=>ReferenceEquals(x,item))) throw new IOException("Refresh the active game.");
                bool unknown=false;
                foreach(var x in peers) {
                    if (!ReferenceEquals(x,item) && !BlockFolder(x.Directory.FullName,blocked)) unknown=true;
                    var preset=x as Preset;
                    if (preset==null) continue;
                    if (preset.Binary!=null && !BlockFolder(preset.Binary.Directory.FullName,blocked)) unknown=true;
                    if (preset.IsGlobalENBLocalEnabled) blocked.Add(preset.Game.GlobalENBLocalFile.Name);
                }
                string folder=item.Directory.FullName;
                if (!unknown && Directory.Exists(folder) && !Below(folder,d.root) && !Below(d.root,folder)) {
                    foreach(var file in Walk(folder)) {
                        string relative=file.Substring(folder.TrimEnd(Path.DirectorySeparatorChar).Length+1);
                        string path=Resolve(d.root,relative);
                        if (!File.Exists(path)) continue;
                        if (blocked.Contains(relative) || Match.Equals(path,Path.GetFullPath(item.Game.ExecutablePath))) { skipped++; continue; }
                        string id;
                        using(var input=File.OpenRead(file)) id=Hash(input);
                        using(var input=File.OpenRead(path)) if (Hash(input)!=id) { skipped++; continue; }
                        undo.Files.Add(new ManagedPath { Relative=relative, Original=id, Layers={new FileLayer()} });
                    }
                }
                if (undo.Files.Count==0) {
                    string reason=!Directory.Exists(folder) ? "Library folder missing." :
                        unknown ? "Another active library folder is missing. Remove its stale entry first." :
                        "No exclusive matching files found.";
                    report=reason+" Game files unchanged.";
                    restore=delegate {};
                    return true;
                }
                var backup=Path.Combine(d.vault,"LegacyDisabled",undo.Revision);
                foreach(var change in undo.Files) {
                    if (d.Capture(Resolve(d.root,change.Relative))!=change.Original) throw new IOException("File changed: "+change.Relative);
                    Replace(d.Blob(change.Original),Resolve(backup,change.Relative),change.Original);
                }
                if (!d.state.Known.Contains(Key(item))) d.state.Known.Add(Key(item));
                d.Commit(undo);
                string originalKey=Key(item), originalRoot=d.root;
                restore=()=> {
                    if (Key(item)!=originalKey || !Match.Equals(item.Game.ExecutableDirectory.FullName,originalRoot))
                        throw new IOException("Game or item changed. Backup: "+backup);
                    using(var session=new Deployment(item.Game)) {
                        if(session.state.Enabled.Contains(originalKey)) throw new IOException("Item is already active.");
                        var reverse=new FileLedger { Revision=Guid.NewGuid().ToString("N") };
                        foreach(var change in undo.Files) {
                            if(session.state.Files.Any(f=>Match.Equals(f.Relative,change.Relative)) ||
                               File.Exists(Resolve(session.root,change.Relative)))
                                throw new IOException("Cannot overwrite "+change.Relative+". Backup: "+backup);
                            if(session.Capture(Resolve(backup,change.Relative))!=change.Original)
                                throw new IOException("Backup verification failed: "+change.Relative);
                            reverse.Files.Add(new ManagedPath { Relative=change.Relative,
                                Layers={new FileLayer { Blob=change.Original }} });
                        }
                        session.state.Known.Remove(originalKey);
                        session.Commit(reverse);
                    }
                };
                if (skipped>0) report="Kept "+skipped+" shared or changed file(s).";
                return true;
            }
        }

        public static void Sync(FileSystemEntity item)
        {
            SyncFiles(item, null, null);
        }

        // Untracked installations can be imported into the library only with user approval.
        // Never reconstruct the deployment ledger or infer pre-install originals from live files.
        public static string SyncFiles(FileSystemEntity item, IEnumerable<FileSystemEntity> active,
                                       Func<string,bool> confirm)
        {
            if (!item.Game.ExecutableExists) throw new IOException("Game not found: " + item.Game.ExecutablePath);
            using (var session=new Deployment(item.Game)) {
                string key=Key(item), folder=item.Directory.FullName;
                if (Below(folder,session.root) || Below(session.root,folder) ||
                    Below(folder,session.vault) || Below(session.vault,folder))
                    throw new IOException("Keep the library separate from game files and backups.");
                if (!Directory.Exists(folder)) return "Library folder missing. Use More actions > Remove from list.";
                RejectLink(folder);
                if (!session.state.Known.Contains(key)) {
                    if (!item.IsEnabled || active==null || confirm==null)
                        throw new IOException("No deployment record. Use Sync in ENB Organizer to review matching files.");
                    return session.ImportMatches(item,active,confirm);
                }
                int count=0, missing=0, covered=0;
                foreach (var entry in session.state.Files) {
                    var layer=entry.Layers.Last();
                    if (layer.Owner!=key || !layer.Direct) {
                        if (entry.Layers.Any(l=>l.Owner==key && l.Direct)) covered++;
                        continue;
                    }
                    var dest=Resolve(folder,entry.Relative);
                    var id=session.Capture(Resolve(session.root,entry.Relative));
                    if (id==null) { missing++; continue; }
                    Replace(session.Blob(id),dest,id);
                    count++;
                }
                return Summary(count,missing,covered);
            }
        }

        static string Summary(int count,int missing,int covered)
        {
            return String.Format("Synced: {0} · Missing: {1} · Shared or overridden: {2}",count,missing,covered);
        }

        string ImportMatches(FileSystemEntity item, IEnumerable<FileSystemEntity> active, Func<string,bool> confirm)
        {
            string folder=item.Directory.FullName;
            var blocked=new HashSet<string>(state.Files.Select(f=>f.Relative),Match);
            var peers=active.Where(x=>x.IsEnabled && Match.Equals(x.Game.ExecutableDirectory.FullName,root)).ToArray();
            if (!peers.Any(x=>ReferenceEquals(x,item))) throw new IOException("Refresh the active game before syncing.");
            bool incomplete=false;
            foreach (var peer in peers) {
                if (!ReferenceEquals(peer,item) && !BlockFolder(peer.Directory.FullName,blocked)) incomplete=true;
                var preset=peer as Preset;
                if (preset==null) continue;
                if (preset.Binary!=null && !BlockFolder(preset.Binary.Directory.FullName,blocked)) incomplete=true;
                if (preset.IsGlobalENBLocalEnabled) blocked.Add(preset.Game.GlobalENBLocalFile.Name);
            }
            int missing=0, covered=0, same=0;
            var changes=new List<ManagedPath>();
            foreach (var file in Walk(folder)) {
                string relative=file.Substring(folder.TrimEnd(Path.DirectorySeparatorChar).Length+1);
                if (blocked.Contains(relative)) { covered++; continue; }
                var live=Resolve(root,relative);
                if (Match.Equals(live,Path.GetFullPath(item.Game.ExecutablePath))) { covered++; continue; }
                if (!File.Exists(live)) { missing++; continue; }
                string oldId, newId;
                using (var input=File.OpenRead(file)) oldId=Hash(input);
                using (var input=File.OpenRead(live)) newId=Hash(input);
                if (oldId==newId) { same++; continue; }
                changes.Add(new ManagedPath { Relative=relative, Original=oldId, Layers={new FileLayer { Blob=newId }} });
            }
            string report=" · Unchanged: "+same;
            if (changes.Count==0) return Summary(0,missing,covered)+report;
            string backup=Path.Combine(vault,"LibrarySync",Guid.NewGuid().ToString("N"));
            string preview=String.Join(Environment.NewLine,changes.Take(6).Select(c=>c.Relative));
            if (changes.Count>6) preview+=Environment.NewLine+"…";
            if (!confirm((incomplete ? "Another library folder is missing. Shared paths cannot be fully checked.\n" : "")+item.Name+" has no deployment record. File ownership cannot be verified.\n"+
                "Copy "+changes.Count+" changed game file(s) into the library?\n\n"+preview+
                "\n\nCurrent library files will be backed up in:\n"+backup+"\nGame files will not change."))
                return "Skipped by user.";
            foreach (var change in changes) {
                string dest=Resolve(folder,change.Relative);
                if (Capture(dest)!=change.Original) throw new IOException("Library changed: "+dest);
                Replace(Blob(change.Original),Resolve(backup,change.Relative),change.Original);
            }
            foreach (var change in changes) {
                var id=Capture(Resolve(root,change.Relative));
                if (id!=change.Layers[0].Blob) throw new IOException("Game file changed: "+change.Relative);
            }
            foreach (var change in changes) {
                var dest=Resolve(folder,change.Relative);
                if (Capture(dest)!=change.Original) throw new IOException("Library changed: "+dest);
                var id=change.Layers[0].Blob;
                Replace(Blob(id),dest,id);
            }
            return Summary(changes.Count,missing,covered)+report+"\nBackup: "+backup;
        }

        static bool BlockFolder(string folder,HashSet<string> blocked)
        {
            if (!Directory.Exists(folder)) return false;
            foreach (var file in Walk(folder)) blocked.Add(file.Substring(folder.TrimEnd(Path.DirectorySeparatorChar).Length+1));
            return true;
        }
    }
}
