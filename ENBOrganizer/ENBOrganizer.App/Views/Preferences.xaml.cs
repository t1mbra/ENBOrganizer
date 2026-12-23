using ENBOrganizer.App.ViewModels;
using ENBOrganizer.Domain.Entities;
using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Serialization;
using System.Threading.Tasks;

namespace ENBOrganizer.App
{
    public sealed class Options
    {
        public bool Tray, Minimize;
        public string Games = "Games", Binaries, Presets;
        public void Apply()
        {
            Game.GamesRoot = Games;
            Game.BinariesRoot = Binaries;
            Game.PresetsRoot = Presets;
        }
    }

    public partial class Preferences : Window
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Entry = "ENB Organizer";
        const string Config = "Organizer.settings.xml";
        const string DefaultLocation = "Inside each game folder";
        public static Options Current = new Options();
        bool saving;

        public static void LoadOptions()
        {
            if (File.Exists(Config))
                using (var stream = File.OpenRead(Config))
                    Current = (Options)new XmlSerializer(typeof(Options)).Deserialize(stream);
            Current.Apply();
        }

        static string LaunchCommand { get { return "\"" + typeof(App).Assembly.Location + "\""; } }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public Preferences()
        {
            InitializeComponent();
            SourceInitialized += (s,e) => {
                int dark = 1;
                DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle,20,ref dark,4);
            };
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                Startup.IsChecked = key != null && (string)key.GetValue(Entry) == LaunchCommand;
            Minimise.IsChecked = Current.Minimize;
            ToTray.IsChecked = Current.Tray;
            Games.Text = Path.GetFullPath(Current.Games);
            Binaries.Text = Current.Binaries ?? DefaultLocation;
            Presets.Text = Current.Presets ?? DefaultLocation;
            Closing += (s,e) => e.Cancel = saving;
        }

        private void Browse(object sender, RoutedEventArgs e)
        {
            var name = (string)((Button)sender).Tag;
            using (var picker = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose the exact folder for " + name })
            {
                if (picker.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    ((TextBox)FindName(name)).Text = picker.SelectedPath;
            }
        }

        static void CopyTree(string source, string destination)
        {
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cannot copy linked folders: " + source);
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            foreach (var child in Directory.GetDirectories(source))
                CopyTree(child, Path.Combine(destination, Path.GetFileName(child)));
        }

        static bool Inside(string path, string root)
        {
            return (Path.GetFullPath(path).TrimEnd('\\') + "\\").StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static void CopyLibraries(Options next, Game[] games)
        {
            var old = new[] { Path.GetFullPath(Current.Games), Current.Binaries, Current.Presets };
            var targets = new[] { next.Games, next.Binaries, next.Presets };
            for (int i=0; i<3; i++)
            {
                var target = targets[i];
                if (string.Equals(target, old[i], StringComparison.OrdinalIgnoreCase)) continue;
                if (old.Concat(targets).Any(x => x != null && x != target && (Inside(target,x) || Inside(x,target))))
                    throw new IOException("Choose separate, non-nested library folders.");
                if (targets.Count(t => String.Equals(t,target,StringComparison.OrdinalIgnoreCase)) > 1 || (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) || File.Exists(target))
                    throw new IOException("Choose a separate empty folder: " + target);
                if (i == 0 && !Directory.Exists(old[0]) && games.Length > 0)
                    throw new IOException("The current game library is unavailable.");
                if (i != 0 && games.Any(g => !(i == 1 ? g.BinariesDirectory : g.PresetsDirectory).Exists))
                    throw new IOException("A game library is unavailable. Reconnect it before changing folders.");
            }
            for (int i=0; i<3; i++)
            {
                var target = targets[i];
                if (string.Equals(target, old[i], StringComparison.OrdinalIgnoreCase)) continue;
                var stage = target + ".partial-" + Guid.NewGuid().ToString("N");
                Directory.CreateDirectory(stage);
                if (i == 0 && Directory.Exists(old[0])) CopyTree(old[0], stage);
                if (i != 0) foreach (var game in games)
                {
                    if (Path.GetFileName(game.Name) != game.Name || game.Name == ".." || game.Name == ".") throw new IOException("Invalid game folder");
                    CopyTree((i == 1 ? game.BinariesDirectory : game.PresetsDirectory).FullName, Path.Combine(stage,game.Name));
                }
                if (Directory.Exists(target)) {
                    if ((File.GetAttributes(target) & FileAttributes.ReparsePoint)!=0) throw new IOException("Linked destination.");
                    foreach (var file in Directory.GetFiles(stage)) File.Move(file,Path.Combine(target,Path.GetFileName(file)));
                    foreach (var child in Directory.GetDirectories(stage)) Directory.Move(child,Path.Combine(target,Path.GetFileName(child)));
                    Directory.Delete(stage);
                } else Directory.Move(stage,target);
            }
        }

        private async void Save(object sender, RoutedEventArgs e)
        {
            var next = new Options { Tray = ToTray.IsChecked == true, Minimize = Minimise.IsChecked == true,
                Games = Games.Text, Binaries = Binaries.Text == DefaultLocation ? null : Binaries.Text,
                Presets = Presets.Text == DefaultLocation ? null : Presets.Text };
            saving = true;
            IsEnabled = false;
            SaveButton.Content = "Saving…";
            try
            {
                var games = ((ViewModelLocator)FindResource("ViewModelLocator")).GamesViewModel.Models.ToArray();
                await Task.Run(() => CopyLibraries(next,games));
                using (var stream = File.Create(Config + ".tmp"))
                    new XmlSerializer(typeof(Options)).Serialize(stream,next);
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    var previous = key.GetValue(Entry) as string;
                    if (Startup.IsChecked == true) key.SetValue(Entry,LaunchCommand);
                    else if (previous == LaunchCommand) key.DeleteValue(Entry,false);
                    try {
                        if (File.Exists(Config)) File.Replace(Config + ".tmp",Config,Config + ".bak");
                        else File.Move(Config + ".tmp",Config);
                    } catch {
                        if (previous != null) key.SetValue(Entry, previous);
                        else key.DeleteValue(Entry,false);
                        throw;
                    }
                }
                Current = next;
                next.Apply();
                saving = false;
                DialogResult = true;
            }
            catch (Exception ex) { MessageBox.Show(this,ex.Message,"Settings could not be saved"); }
            finally { saving = false; IsEnabled = true; SaveButton.Content = "Save"; }
        }
    }
}