using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ENBOrganizer.App;

class Check {
    [STAThread]
    static int Main() {
        try {
            var app = new App();
            app.InitializeComponent();
            var window = new MainView();
            window.Show();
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
            model.PageViewModels[3].Models.Add(new ENBOrganizer.Domain.Entities.Preset("Northern Light", game) {
                IsEnabled = true, Binary = binary, Description = "Daylight and interiors"
            });
            model.PageViewModels[3].Models.Add(new ENBOrganizer.Domain.Entities.Preset("Winter", game));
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
                    Console.WriteLine(view.Content.GetType().Name);
                }
            }
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (((FrameworkElement)window.FindName("Rail")).Width != 218) throw new Exception("Sidebar");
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
            var prefs = new Preferences { Owner = window };
            prefs.Show();
            prefs.UpdateLayout();
            var shot = new RenderTargetBitmap(590,575,96,96,PixelFormats.Pbgra32);
            shot.Render(prefs);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(shot));
            using (var stream = File.Create("screens/settings.png")) encoder.Save(stream);
            prefs.Close();
            dynamic vm = window.DataContext;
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
                tab.MoveRow(1,0);
                Type repoType = typeof(ENBOrganizer.Domain.Data.Repository<>).MakeGenericType(((object)tab.Models[0]).GetType());
                dynamic fresh = Activator.CreateInstance(repoType);
                if (fresh.Items[0].Name != expected) throw new Exception("Order failed");
                Console.WriteLine("Reloaded order " + page);
            }
            var trial = (ENBOrganizer.Domain.Entities.Game)vm.PageViewModels[1].Models[1];
            trial.BinariesDirectory.Create();
            trial.PresetsDirectory.Create();
            var marker = Path.Combine(trial.BinariesDirectory.FullName,"test.txt");
            File.WriteAllText(marker,"sample");
            var target = new Options { Games=Path.GetFullPath("Games"), Binaries=Path.GetFullPath("TestBinaries") };
            Preferences.CopyLibraries(target,new[]{trial});
            if (!File.Exists(marker) || File.ReadAllText(Path.Combine(target.Binaries,trial.Name,"test.txt"))!="sample") throw new Exception("Copy failed");
            try { Preferences.CopyLibraries(target,new[]{trial}); throw new Exception("Unexpected overwrite"); }
            catch(IOException) { Console.WriteLine("Copy verified, repeat blocked"); }
            window.Close();
            return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
