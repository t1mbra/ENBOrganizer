using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
using ENBOrganizer.Domain.Entities;
using ENBOrganizer.App.ViewModels;

namespace ENBOrganizer.App.Views.Games
{
    public sealed class Selection : IMultiValueConverter
    {
        public object Convert(object[] values, Type type, object parameter, CultureInfo culture)
        {
            return Equals(values[0], values[1]) ? Visibility.Visible : Visibility.Collapsed;
        }
        public object[] ConvertBack(object value, Type[] types, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class GameCover : IValueConverter
    {
        internal static string Location(string exe)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
            {
                var key = hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(exe.ToUpperInvariant()));
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Covers", BitConverter.ToString(key) + ".png");
            }
        }

        internal static BitmapImage Load(string path)
        {
            var image = new BitmapImage();
            using (var stream = File.OpenRead(path))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.DecodePixelWidth = 640;
                image.EndInit();
                image.Freeze();
            }
            return image;
        }

        public object Convert(object value, Type type, object parameter, CultureInfo culture)
        {
            try
            {
                var path = Location((string)value);
                return File.Exists(path) ? Load(path) : null;
            }
            catch (Exception e) { System.Diagnostics.Trace.WriteLine(e); return null; }
        }
        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public partial class GamesView : UserControl
    {
        public GamesView() { InitializeComponent(); }

        private void ChooseGame(object sender, RoutedEventArgs e)
        {
            var vm = (MainViewModel)Window.GetWindow(this).DataContext;
            vm.SettingsService.CurrentGame = (Game)((Button)sender).DataContext;
        }

        private void ChangeCover(object sender, RoutedEventArgs e)
        {
            var menu = (ContextMenu)ItemsControl.ItemsControlFromItemContainer((MenuItem)sender);
            var button = (Button)menu.PlacementTarget;
            var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp" };
            if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                var file = GameCover.Location(((Game)button.DataContext).ExecutablePath);
                var image = GameCover.Load(picker.FileName);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var stream = File.Create(file + ".tmp")) encoder.Save(stream);
                if (File.Exists(file)) File.Replace(file + ".tmp", file, null);
                else File.Move(file + ".tmp", file);
                var border = (Border)button.FindName("Artwork");
                if (border != null) border.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            }
            catch (Exception error) { NoticeBar.Show("Game cover: " + error.Message, NoticeKind.Error); }
        }
    }
}
