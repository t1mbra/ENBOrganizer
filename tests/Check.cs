using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ENBOrganizer.App;
using System.Net.Http;
using System.Threading.Tasks;

class Check {
    static System.Collections.Generic.IEnumerable<Button> Buttons(DependencyObject root)
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
        {
            var child=VisualTreeHelper.GetChild(root,i);
            if(child is Button) yield return (Button)child;
            foreach(var b in Buttons(child)) yield return b;
        }
    }

    static void CheckActions(ContentControl view, int page)
    {
        Button more=null;
        int sync=0,all=0;
        foreach(var b in Buttons(view))
        {
            if(b.Name=="MoreActions" && more==null) more=b;
            if(b.Name=="SyncAll" && b.Command!=null && b.IsVisible) all++;
            if((string)(b.ToolTip as string)=="Sync this item from the game" && b.Visibility==Visibility.Visible) sync++;
        }
        if(page>1 && (all!=1 || sync!=1)) throw new Exception("Sync visibility "+page+" "+all+" "+sync);
        if(more==null) throw new Exception("Missing menu");
        var height=view.ActualHeight;
        more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        more.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
        var popup=more.ContextMenu;
        popup.UpdateLayout();
        if(!popup.IsOpen || popup.Items.Count<3 || height!=view.ActualHeight) throw new Exception("Dropdown layout");
        foreach(MenuItem option in popup.Items)
        {
            if(String.IsNullOrEmpty(option.Header as string)) throw new Exception("Missing label");
            if((string)option.Header!="Change cover" && (option.Command==null || option.CommandParameter!=more.DataContext))
                throw new Exception("Missing action: "+option.Header);
        }
        var image=new RenderTargetBitmap((int)popup.ActualWidth,(int)popup.ActualHeight,96,96,PixelFormats.Pbgra32);
        image.Render(popup);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using(var stream=File.Create("screens/actions"+page+".png")) encoder.Save(stream);
        popup.IsOpen=false;
    }

    static void Expect(string file,string expected) {
        if (File.ReadAllText(file)!=expected) throw new Exception("Wrong bytes: "+file);
    }

    sealed class Limited : HttpMessageHandler
    {
        public int Calls;
        public bool WrongFile;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, System.Threading.CancellationToken token)
        {
            ++Calls;
            var url = request.RequestUri.AbsoluteUri;
            const string root = "https://github.com/t1mbra/ENBOrganizer/releases/";
            if (url.StartsWith("https://api.github.com/"))
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden));
            if (url == root+"latest")
                return Task.FromResult(new HttpResponseMessage { RequestMessage=new HttpRequestMessage(HttpMethod.Get,root+"tag/v3.2.0") });
            if (url != root+"download/v3.2.0/ENB-Organizer-3.2.0.zip.sha256") throw new Exception(url);
            return Task.FromResult(new HttpResponseMessage { Content=new StringContent(new string('f',64)+"  "+(WrongFile?"wrong.zip":"ENB-Organizer-3.2.0.zip")) });
        }
    }

    static void TestUpdates()
    {
        var limited = new Limited();
        using (var client = new HttpClient(limited))
        {
            var installed = new Version(3,1,0,4);
            var result = UpdateService.Query(client,installed).GetAwaiter().GetResult();
            if (limited.Calls!=3 || result!="v3.2.0|"+new string('f',64)) throw new Exception("403 fallback");
            limited.WrongFile=true;
            try { UpdateService.Query(client,installed).GetAwaiter().GetResult(); throw new Exception("Wrong checksum accepted"); }
            catch (InvalidDataException) {}
            if (limited.Calls!=5) throw new Exception("API cooldown");
        }
        var json="{\"tag_name\":\"v3.2.0\",\"assets\":[{\"name\":\"ENB-Organizer-3.2.0.zip\",\"digest\":\"sha256:"+new string('A',64)+"\",\"browser_download_url\":\"https://github.com/t1mbra/ENBOrganizer/releases/download/v3.2.0/ENB-Organizer-3.2.0.zip\"}]}";
        if (UpdateService.Parse(json,new Version(3,1,0,1))==null || UpdateService.Parse(json,new Version(4,0,0,0))!=null ||
           UpdateService.Parse(json.Replace("\"tag_name\"","\"prerelease\":true,\"tag_name\""),new Version(3,1,0,1))!=null) throw new Exception("Version policy");
        try { UpdateService.Parse(json.Replace("github.com","example.org"),new Version(3,1,0,1)); throw new Exception("Foreign host"); } catch(InvalidDataException){}
        var game = new ENBOrganizer.Domain.Entities.Game("Missing", Path.GetFullPath("lost.exe"));
        if(game.ExecutableExists) throw new Exception("Missing fixture");
        try { new ENBOrganizer.Domain.Entities.Binary("Unavailable",game).Enable(); throw new Exception("Missing game write allowed"); } catch(IOException){}
        string zip="package.zip", stage="package", backup="previous", target="installed";
        System.IO.Compression.ZipFile.CreateFromDirectory("../dist",zip);
        string digest;
        using(var sha=System.Security.Cryptography.SHA256.Create()) digest=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(zip))).Replace("-","");
        var version=System.Diagnostics.FileVersionInfo.GetVersionInfo("ENB Organizer.exe").ProductVersion;
        if(version!="3.1.1") throw new Exception("Incorrect stable version");
        try { UpdateService.Unpack(zip,new string('0',64),version,stage); throw new Exception("Hash not enforced"); } catch(InvalidDataException){}
        foreach(var dir in new[]{stage,backup,target}) UpdateService.Unpack(zip,digest,version,dir);
        var config="ENB Organizer.exe.config";
        foreach(var dir in new[]{backup,target}) File.WriteAllText(Path.Combine(dir,config),"old");
        File.WriteAllText(Path.Combine(target,"Game.xml"),"untouched");
        try { UpdateService.Install(target,stage,backup,delegate {throw new IOException("Simulated restart failure");}); throw new Exception("Expected rollback"); }
        catch(IOException ex) { if(ex.Message!="Simulated restart failure") throw; }
        Expect(Path.Combine(target,config),"old");
        UpdateService.Install(target,stage,backup,delegate {});
        Expect(Path.Combine(target,config),File.ReadAllText(Path.Combine(stage,config)));
        Expect(Path.Combine(target,"Game.xml"),"untouched");
        Console.WriteLine("Update version, integrity, rollback, preservation and missing game checks passed");
    }

    static void TestLegacySync(ENBOrganizer.Domain.Entities.Binary binary, ENBOrganizer.Domain.Entities.Preset preset, string root)
    {
        binary.IsEnabled=preset.IsEnabled=true;
        var active=new ENBOrganizer.Domain.Entities.FileSystemEntity[] { binary,preset };
        foreach(var item in active) {
            var name=item.Name+".ini";
            var dest=Path.Combine(item.Directory.FullName,name);
            var gameFile=Path.Combine(root,name);
            File.WriteAllText(dest,"previous");
            File.WriteAllText(gameFile,"edited");

            Expect(dest,"previous");
            ENBOrganizer.Domain.Deployment.SyncFiles(item,active);
            Expect(dest,"edited");
            Expect(gameFile,"edited");
            Expect(Path.Combine(item.Directory.FullName,"shared.ini"),item==binary?"binary":"preset");
            var backup=Directory.GetFiles(Path.Combine(ENBOrganizer.Domain.Deployment.Storage(item.Game),"LibrarySync"),name,SearchOption.AllDirectories);
            Expect(backup[0],"previous");
            if(!ENBOrganizer.Domain.Deployment.SyncFiles(item,active).StartsWith("Synced: 0")) throw new Exception("Repeated import");
            File.Delete(dest);
            File.Delete(gameFile);
        }
        Expect(Path.Combine(root,"shared.ini"),"original");
        if(File.Exists(Path.Combine(ENBOrganizer.Domain.Deployment.Storage(binary.Game),"manifest.xml"))) throw new Exception("Synthetic originals");
        binary.IsEnabled=preset.IsEnabled=false;
        Console.WriteLine("Legacy Sync: binary, preset, backup, repeat and collision verified");
    }

    static void TestFiles() {
        var root=Path.GetFullPath("MockGame");
        Directory.CreateDirectory(Path.Combine(root,"effects"));
        var game=new ENBOrganizer.Domain.Entities.Game("Fixture",Path.Combine(root,"mock.exe"));
        File.WriteAllText(game.ExecutablePath,"fixture");
        var binary=new ENBOrganizer.Domain.Entities.Binary("Runtime",game);
        var preset=new ENBOrganizer.Domain.Entities.Preset("Light",game);
        var other=new ENBOrganizer.Domain.Entities.Preset("Other",game);
        binary.Directory.Create();
        preset.Directory.Create();
        other.Directory.Create();
        string file=Path.Combine(root,"shared.ini"), source=Path.Combine(binary.Directory.FullName,"shared.ini");
        string presetFile=Path.Combine(preset.Directory.FullName,"shared.ini");
        File.WriteAllText(file,"original");
        File.WriteAllText(source,"binary");
        File.WriteAllText(presetFile,"preset");
        File.WriteAllText(Path.Combine(root,"effects","mine.ini"),"untouched");
        Directory.CreateDirectory(Path.Combine(preset.Directory.FullName,"effects"));
        File.WriteAllText(Path.Combine(preset.Directory.FullName,"effects","new.fx"),"effect");
        TestLegacySync(binary,preset,root);
        var ghost=new ENBOrganizer.Domain.Entities.Binary("Missing SKSE",game) { IsEnabled=true };
        binary.IsEnabled=preset.IsEnabled=true;
        var peers=new ENBOrganizer.Domain.Entities.FileSystemEntity[] {binary,preset,ghost};
        var extra=Path.Combine(root,"legacy.ini");
        var local=Path.Combine(binary.Directory.FullName,"legacy.ini");
        File.WriteAllText(extra,"edited");
        File.WriteAllText(local,"library");
        ENBOrganizer.Domain.Deployment.SyncFiles(binary,peers);
        Expect(local,"edited");
        if (!ghost.FolderMissing || !ENBOrganizer.Domain.Deployment.SyncFiles(ghost,peers).Contains("missing")) throw new Exception("Stale row");
        string note; Action restore;
        if(!ENBOrganizer.Domain.Deployment.DisableWithBackup(ghost,peers,out restore,out note)) throw new Exception("Missing folder reset");
        ghost.IsEnabled=false;
        Expect(extra,"edited");
        if(!ENBOrganizer.Domain.Deployment.DisableWithBackup(binary,peers,out restore,out note)) throw new Exception("Legacy disable");
        if(File.Exists(extra)) throw new Exception("Matching file left");
        var copies=Directory.GetFiles(Path.Combine(ENBOrganizer.Domain.Deployment.Storage(game),"LegacyDisabled"),"legacy.ini",SearchOption.AllDirectories);
        Expect(copies[0],"edited");
        File.WriteAllText(extra,"later");
        try { restore(); throw new Exception("Undo overwrote a newer file"); } catch(IOException) {}
        Expect(extra,"later");
        File.Delete(extra);
        restore();
        Expect(extra,"edited");
        File.Delete(extra);
        Expect(file,"original");
        File.Delete(local);
        binary.IsEnabled=preset.IsEnabled=false;
        ghost.Directory.Create();
        File.WriteAllText(Path.Combine(ghost.Directory.FullName,"shared.ini"),"managed");
        ghost.ChangeState();
        Directory.Delete(ghost.Directory.FullName,true);
        if (!ENBOrganizer.Domain.Deployment.DisableWithBackup(ghost,peers,out restore,out note)) throw new Exception("Restore without library");
        Expect(file,"original");
        Console.WriteLine("Missing peer, legacy disable and undo conflict, backup, shared path and managed recovery verified");
        binary.ChangeState();
        Expect(file,"binary");
        File.WriteAllText(file,"binary tweak");
        binary.Sync();
        Expect(source,"binary tweak");
        preset.ChangeState();
        Expect(file,"preset");
        File.WriteAllText(file,"preset tweak");
        preset.Sync();
        Expect(presetFile,"preset tweak");
        Expect(source,"binary tweak");
        preset.ChangeState();
        Expect(file,"binary tweak");
        Expect(Path.Combine(root,"effects","mine.ini"),"untouched");
        if (File.Exists(Path.Combine(root,"effects","new.fx"))) throw new Exception("Orphan file");
        binary.ChangeState();
        Expect(file,"original");
        binary.ChangeState();
        preset.ChangeState();
        binary.ChangeState();
        Expect(file,"preset tweak");
        var reloaded=new ENBOrganizer.Domain.Entities.Preset("Light",game);
        ENBOrganizer.Domain.Deployment.Reconcile(game,new[]{reloaded});
        if (!reloaded.IsEnabled) throw new Exception("Lost deployment");
        reloaded.ChangeState();
        Expect(file,"original");
        other.Binary=binary;
        other.ChangeState();
        Expect(file,"binary tweak");
        other.ChangeState();
        Expect(file,"original");
        File.WriteAllText(Path.Combine(root,"busy.ini"),"locked");
        File.WriteAllText(Path.Combine(binary.Directory.FullName,"busy.ini"),"overwrite");
        using (var locked=File.Open(Path.Combine(root,"busy.ini"),FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
            try { binary.ChangeState(); throw new Exception("Unexpected enable"); }
            catch(IOException) {}
        }
        Expect(file,"original");
        Expect(Path.Combine(root,"busy.ini"),"locked");
        var vault=ENBOrganizer.Domain.Deployment.Storage(game);
        var xml=new System.Xml.Serialization.XmlSerializer(typeof(ENBOrganizer.Domain.FileLedger));
        ENBOrganizer.Domain.FileLedger ledger;
        using (var stream=File.OpenRead(Path.Combine(vault,"manifest.xml")))
            ledger=(ENBOrganizer.Domain.FileLedger)xml.Deserialize(stream);
        var original=ledger.Originals.Find(x=>x.Relative=="shared.ini");
        Expect(Path.Combine(vault,original.Original+".bin"),"original");
        var undo=new ENBOrganizer.Domain.FileLedger { Revision="interrupted" };
        var created=new ENBOrganizer.Domain.ManagedPath { Relative="interrupted.ini", Original=null };
        created.Layers.Add(new ENBOrganizer.Domain.FileLayer { Blob=original.Original });
        undo.Files.Add(created);
        using (var stream=File.Create(Path.Combine(vault,"pending.xml"))) xml.Serialize(stream,undo);
        var interrupted=Path.Combine(root,"interrupted.ini");
        File.WriteAllText(interrupted,"original");
        ENBOrganizer.Domain.Deployment.Reconcile(game,new[]{binary});
        if(File.Exists(interrupted) || File.Exists(Path.Combine(vault,"pending.xml"))) throw new Exception("Recovery failed");
        Expect(file,"original");
        Console.WriteLine("Verified retained originals and interrupted transaction recovery");
        Console.WriteLine("Passed deployment, sync, overlapping owners, linked binary, reload and locked target");
    }

    [STAThread]
    static int Main() {
        try {
            var app = new App();
            app.InitializeComponent();
            var window = new MainView();
            window.Show();
            if (Environment.GetCommandLineArgs().Length>1) {
                dynamic restored=window.DataContext;
                var expectedOrder=File.ReadAllLines("expected-order.txt");
                var reloadList=(ListBox)window.FindName("Navigation");
                restored.SettingsService.CurrentGame=restored.PageViewModels[1].Models[1];
                for(int section=1;section<=3;section++) {
                    reloadList.SelectedIndex=section;
                    window.UpdateLayout();
                    dynamic entries=restored.PageViewModels[section].Models;
                    if(entries.Count!=2 || entries[0].Name!=expectedOrder[section-1] || entries[1].Name!=expectedOrder[section+2])
                        throw new Exception("List order after restart: "+section);
                }
                var alternatives=(ENBOrganizer.Domain.Entities.Game[])typeof(MainView).GetMethod("OtherGames",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(window,null);
                if(alternatives.Length!=1 || alternatives[0].Equals(restored.SettingsService.CurrentGame)) throw new Exception("Duplicate selection");
                Console.WriteLine("Restart verified for Games, Binaries, Presets and current-game exclusion");
                window.Close();
                return 0;
            }
            Directory.CreateDirectory("screens");
            var list = (ListBox)window.FindName("Navigation");
            var button = (Button)window.FindName("Expand");
            if (list.Items.Count != 4) throw new Exception("Navigation count");
            for (int pass=0; pass<3; pass++) {
                if (pass == 1) {
            dynamic model = window.DataContext;
            var game = new ENBOrganizer.Domain.Entities.Game("Skyrim Special Edition", Path.GetFullPath("Check.exe"));
            model.PageViewModels[1].Models.Add(game);
            model.SettingsService.CurrentGame = game;
            var binary = new ENBOrganizer.Domain.Entities.Binary("ENBSeries 0.499", game) { IsEnabled = true };
            model.PageViewModels[2].Models.Add(binary);
            model.PageViewModels[2].Models.Add(new ENBOrganizer.Domain.Entities.Binary("Previous version", game));
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) {
                dc.DrawRectangle(new LinearGradientBrush(Colors.SlateBlue, Colors.DarkCyan, 25), null, new Rect(0,0,800,400));
                dc.DrawEllipse(Brushes.LightCyan, null, new Point(560,180), 64,64);
            }
            var artwork = new RenderTargetBitmap(800,400,96,96,PixelFormats.Pbgra32);
            artwork.Render(visual);
            var fixture = new PngBitmapEncoder();
            fixture.Frames.Add(BitmapFrame.Create(artwork));
            using (var output = File.Create("panorama.png")) fixture.Save(output);
            model.PageViewModels[3].Models.Add(new ENBOrganizer.Domain.Entities.Preset("Northern Light", game) {
                ImagePath = Path.GetFullPath("panorama.png"), IsEnabled = true, Binary = binary, Description = "Daylight and interiors"
            });
            model.PageViewModels[3].Models.Add(new ENBOrganizer.Domain.Entities.Preset("Winter", game));
                }
                if (pass==2) {
                    dynamic active=window.DataContext;
                    active.SettingsService.CurrentGame.ExecutablePath=Path.GetFullPath("MissingGame.exe");
                }
                window.Width = pass != 2 ? 980 : 720;
                window.Height = 600;
                if(pass==2) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i=0; i<4; i++) {
                    list.SelectedIndex=i;
                    window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
                    window.UpdateLayout();
                    var view = (ContentControl)window.FindName("Workspace");
                    if (view.Content != list.SelectedItem || view.ActualWidth < 300) throw new Exception("Page selection");
                    var bmp = new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
                    bmp.Render(window);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bmp));
                    using (var file = File.Create("screens/page"+pass+i+".png")) png.Save(file);
                    if(pass==1 && i>0) CheckActions(view,i);
                    Console.WriteLine(view.Content.GetType().Name);
                }
            }
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (((FrameworkElement)window.FindName("Rail")).Width != 174) throw new Exception("Sidebar");
            var pv = new ENBOrganizer.App.Views.Presets.PresetsView();
            var popup = (System.Windows.Controls.Primitives.Popup)pv.FindName("AddPopup");
            var child = (FrameworkElement)popup.Child;
            child.Measure(new Size(400,400));
            child.Arrange(new Rect(child.DesiredSize));
            child.UpdateLayout();
            var menuBmp = new RenderTargetBitmap(330,275,96,96,PixelFormats.Pbgra32);
            menuBmp.Render(child);
            var menuPng = new PngBitmapEncoder();
            menuPng.Frames.Add(BitmapFrame.Create(menuBmp));
            using(var output = File.Create("screens/add.png")) menuPng.Save(output);
            var info = (Button)window.FindName("InfoButton");
            info.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
            var menu = info.ContextMenu;
            menu.UpdateLayout();
            if (!menu.IsOpen || menu.Items.Count != 6) throw new Exception("Info menu did not open");
            var github = (MenuItem)menu.Items[1];
            if ((string)github.Header != "GitHub" || github.Command == null || ((MenuItem)menu.Items[0]).Command == null)
                throw new Exception("Missing project links");
            var menuImage = new RenderTargetBitmap((int)menu.ActualWidth,(int)menu.ActualHeight,96,96,PixelFormats.Pbgra32);
            menuImage.Render(menu);
            var menuEncoder = new PngBitmapEncoder();
            menuEncoder.Frames.Add(BitmapFrame.Create(menuImage));
            using(var output = File.Create("screens/info.png")) menuEncoder.Save(output);
            menu.IsOpen=false;
            Console.WriteLine("Info menu and project commands verified");
            if(window.Icon==null || ((Image)window.FindName("BrandMark")).Source==null) throw new Exception("Missing brand");
            var bar=(NoticeBar)window.FindName("Notifications");
            var dialogs=new DialogService();
            dialogs.ShowInfoDialog("All active binaries are in sync.");
            dialogs.ShowWarningDialog("Disable this item before editing.");
            dialogs.ShowErrorDialog("No original backup for this older installation. No game files were changed.");
            window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
            foreach(var kind in new[]{"Info","Warning","Error"}) {
                window.UpdateLayout();
                if(!bar.IsVisible || !System.Windows.Automation.AutomationProperties.GetName(bar).StartsWith(kind+":") || !window.IsEnabled)
                    throw new Exception("Notification queue: "+kind);
                var render=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
                render.Render(window);
                var pngNotice=new PngBitmapEncoder();
                pngNotice.Frames.Add(BitmapFrame.Create(render));
                using(var output=File.Create("screens/notice"+kind+".png")) pngNotice.Save(output);
                bar.Dismiss();
            }
            if(bar.IsVisible) throw new Exception("Dismiss notification");
            NoticeBar.Show("Sync complete",NoticeKind.Info,window,detail:"Synced: 12 · Missing: 0 · Shared or overridden: 0");
            window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
            window.UpdateLayout();
            Button expand=null;
            foreach(var b in Buttons(bar)) if((b.Content as string)=="Details" && b.IsVisible) expand=b;
            if(expand==null) throw new Exception("Details not available");
            for(int step=0;step<2;step++) {
                window.UpdateLayout();
                var capture=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
                capture.Render(window);
                var screenshot=new PngBitmapEncoder();
                screenshot.Frames.Add(BitmapFrame.Create(capture));
                using(var output=File.Create("screens/details"+step+".png")) screenshot.Save(output);
                expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if((string)expand.Content!=(step==0?"Hide details":"Details")) throw new Exception("Disclosure failed");
            }
            bar.Dismiss();
            Console.WriteLine("Logo and Details verified");
            bool clicked=false;
            NoticeBar.Show("Engine Fixes disabled. Backup saved.",NoticeKind.Info,window,delegate{clicked=true;});
            window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
            window.UpdateLayout();
            var undoShot=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
            undoShot.Render(window);
            var shotEncoder=new PngBitmapEncoder();
            shotEncoder.Frames.Add(BitmapFrame.Create(undoShot));
            using(var output=File.Create("screens/undo.png")) shotEncoder.Save(output);
            foreach(var b in Buttons(bar)) if((b.Content as string)=="Undo" && b.IsVisible) {
                b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
            }
            if(!clicked || bar.IsVisible) throw new Exception("Undo button");
            Console.WriteLine("Notification queue and Undo verified");
            var prefs = new Preferences { Owner = window };
            prefs.Show();
            prefs.UpdateLayout();
            var shot = new RenderTargetBitmap(590,640,96,96,PixelFormats.Pbgra32);
            shot.Render(prefs);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(shot));
            using (var stream = File.Create("screens/settings.png")) encoder.Save(stream);
            prefs.Close();
            dynamic vm = window.DataContext;
            var savedOrder = new string[6];
            for (int page=1; page<=3; page++)
            {
                dynamic tab = vm.PageViewModels[page];
                if(page==1) tab.Models.Add(new ENBOrganizer.Domain.Entities.Game("Second game", Path.GetFullPath("ENB Organizer.exe")));
                Type basePage = ((object)tab).GetType();
                while (!basePage.Name.StartsWith("PageViewModelBase")) basePage = basePage.BaseType;
                var prop = basePage.GetProperty("DataService", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                dynamic service = prop.GetValue(tab,null);
                service.Items.Clear();
                foreach (var item in tab.Models) service.Items.Add(item);
                string expected = tab.Models[1].Name;
                savedOrder[page-1]=expected;
                savedOrder[page+2]=tab.Models[0].Name;
                var originalDirectory=Environment.CurrentDirectory;
                Directory.CreateDirectory("dialog-folder");
                try {
                    Environment.CurrentDirectory=Path.GetFullPath("dialog-folder");
                    tab.MoveRow(1,0);
                } finally { Environment.CurrentDirectory=originalDirectory; }
                if(Directory.GetFiles("dialog-folder","*.xml").Length!=0) throw new Exception("Redirected library write");
                Type repoType = typeof(ENBOrganizer.Domain.Data.Repository<>).MakeGenericType(((object)tab.Models[0]).GetType());
                if(page>1) {
                    Directory.CreateDirectory("RemovalFixture");
                    var gameForRemoval=new ENBOrganizer.Domain.Entities.Game("RemovalFixture",Path.GetFullPath("RemovalFixture/game.exe"));
                    File.WriteAllText(gameForRemoval.ExecutablePath,"game");
                    dynamic stale=Activator.CreateInstance(((object)tab.Models[0]).GetType(),"Removed legacy folder",gameForRemoval);
                    stale.IsEnabled=true;
                    service.Add(stale);
                    dynamic saved=Activator.CreateInstance(repoType);
                    if (saved.Items.Count!=3 || !saved.Items[2].IsEnabled || !stale.FolderMissing) throw new Exception("Stale fixture");
                    string savedAt;
                    Action restoreEntry=service.RemoveRecoverable(stale,true,out savedAt);
                    restoreEntry();
                    if(service.Items.Count!=3) throw new Exception("Undo missing entry");
                    stale.IsEnabled=false;
                    string path=stale.Directory.FullName;
                    Directory.CreateDirectory(path);
                    File.WriteAllText(Path.Combine(path,"fixture.ini"),"saved");
                    Action restoreFolder=service.RemoveRecoverable(stale,false,out savedAt);
                    if(Directory.Exists(path)) throw new Exception("Folder still present");
                    restoreFolder();
                    Expect(Path.Combine(path,"fixture.ini"),"saved");
                    service.RemoveEntry(stale);
                    Console.WriteLine("Reversible removal verified "+page);
                    if (tab.Models.Count!=2) throw new Exception("Stale row survived removal");
                    Console.WriteLine("Stale XML entry removed: "+page);
                }
                dynamic fresh = Activator.CreateInstance(repoType);
                if(fresh.Items.Count!=2) throw new Exception("Stale entry after reload");
                if (fresh.Items[0].Name != expected) throw new Exception("Order failed");
                Console.WriteLine("Reloaded order " + page);
            }
            File.WriteAllLines("expected-order.txt",savedOrder);
            var trial = (ENBOrganizer.Domain.Entities.Game)vm.PageViewModels[1].Models[1];
            trial.BinariesDirectory.Create();
            trial.PresetsDirectory.Create();
            var marker = Path.Combine(trial.BinariesDirectory.FullName,"test.txt");
            File.WriteAllText(marker,"sample");
            var target = new Options { Games=Path.GetFullPath("Games"), Binaries=Path.GetFullPath("TestBinaries") };
            Directory.CreateDirectory(target.Binaries);
            Preferences.CopyLibraries(target,new[]{trial});
            if (!File.Exists(marker) || File.ReadAllText(Path.Combine(target.Binaries,trial.Name,"test.txt"))!="sample") throw new Exception("Copy failed");
            try { Preferences.CopyLibraries(target,new[]{trial}); throw new Exception("Unexpected overwrite"); }
            catch(IOException) { Console.WriteLine("Copy verified, repeat blocked"); }
            var relocated=new ENBOrganizer.Domain.Entities.Game(trial.Name,Path.GetFullPath("ENB Organizer.exe"));
            Type gamesPage=((object)vm.PageViewModels[1]).GetType().BaseType;
            dynamic gamesService=gamesPage.GetProperty("DataService",System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(vm.PageViewModels[1],null);
            gamesService.Rename(trial,relocated);
            if(vm.PageViewModels[2].Models[0].Game.ExecutablePath!=relocated.ExecutablePath || vm.PageViewModels[3].Models[0].Game.ExecutablePath!=relocated.ExecutablePath)
                throw new Exception("Stale game location");
            Console.WriteLine("Game path re-link verified");
            TestFiles();
            TestUpdates();
            window.Close();
            return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
