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
            Application.ResourceAssembly = typeof(App).Assembly;
            var app = new App();
            app.InitializeComponent();
            app.StartupUri = null;
            var window = new MainView();
            window.Show();
            Directory.CreateDirectory("screens");
            var list = (ListBox)window.FindName("Navigation");
            var button = (Button)window.FindName("Expand");
            if (list.Items.Count != 4) throw new Exception("Navigation count");
            for (int pass=0; pass<2; pass++) {
                window.Width = pass == 0 ? 980 : 720;
                window.Height = 600;
                if(pass==1) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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
            window.Close();
            return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
