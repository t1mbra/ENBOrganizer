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
            var prefs = new Preferences { Owner = window };
            prefs.Show();
            prefs.UpdateLayout();
            var shot = new RenderTargetBitmap(590,575,96,96,PixelFormats.Pbgra32);
            shot.Render(prefs);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(shot));
            using (var stream = File.Create("screens/settings.png")) encoder.Save(stream);
            prefs.Close();
            window.Close();
            return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
