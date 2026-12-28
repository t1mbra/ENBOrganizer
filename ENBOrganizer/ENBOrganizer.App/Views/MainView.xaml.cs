using GalaSoft.MvvmLight.Ioc;
using System.Windows;
using System.Linq;
using System.Windows.Controls;
using System;
using ENBOrganizer.App.ViewModels;

namespace ENBOrganizer.App
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainView : Window
    {
        private readonly SettingsService _settingsService;

        public MainView()
        {
            InitializeComponent();

            _settingsService = SimpleIoc.Default.GetInstance<SettingsService>();

            var available = ((ViewModelLocator)FindResource("ViewModelLocator")).GamesViewModel.Models;
            if (available.Count == 1 && !available[0].Equals(_settingsService.CurrentGame)) _settingsService.CurrentGame = available[0];
            Activated += (s,e) => RefreshGames();
            Navigation.SelectionChanged += (s,e) => RefreshGames();
            _settingsService.LoadWindowPosition(this);
            Loaded += (s, e) => {
                ConfigureTray();
                if (System.Reflection.Assembly.GetEntryAssembly() == typeof(App).Assembly) CheckVersion(false);
                if (Preferences.Current.Minimize) WindowState = WindowState.Minimized;
            };
            Application.Current.SessionEnding += (s,e) => sessionEnding = true;
            Closed += (s,e) => { if (tray != null) tray.Dispose(); };
            SizeWindowToFit();
            MoveWindowIntoView();
            _settingsService.PropertyChanged += (sender, args) =>
            {
                if (args.PropertyName == "CurrentGame")
                    Dispatcher.BeginInvoke(new Action(RefreshDashboard));
            };
            WindowMaterial.Attach(this);
        }

        private string availableUpdate;
        private bool checking, installing;

        private int statusSequence;

        private async void ShowUpdateStatus(string text)
        {
            int sequence = ++statusSequence;
            UpdateStatus.Text = text;
            await System.Threading.Tasks.Task.Delay(6000);
            if (sequence == statusSequence) UpdateStatus.Text = "";
        }

        private async void CheckVersion(bool manual)
        {
            if (checking || installing) return;
            checking = true;
            UpdateButton.IsEnabled = false;
            if (manual) ShowUpdateStatus("Checking…");
            try {
                availableUpdate = await UpdateService.Check();
                if (availableUpdate != null) {
                    ShowUpdateStatus("");
                    var tag = availableUpdate.Split('|')[0];
                    UpdateButton.Content = "↑  " + tag;
                    UpdateButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(22,71,114));
                    UpdateButton.ToolTip = "Install " + tag + " and restart";
                } else if (manual) {
                    UpdateButton.ToolTip = "Up to date";
                    ShowUpdateStatus("No newer stable release");
                }
            } catch (Exception ex) {
                UpdateButton.ToolTip = "Update check unavailable. Click to retry.";
                System.Diagnostics.Trace.WriteLine(ex);
                if (manual) NoticeBar.Show("Update check unavailable. Try again later.", NoticeKind.Warning, this);
            } finally { checking=false; UpdateButton.IsEnabled=true; }
        }

        private async void CheckUpdates(object sender, RoutedEventArgs e)
        {
            if (installing || checking) return;
            if (availableUpdate==null) { CheckVersion(true); return; }
            var tag=availableUpdate.Split('|')[0];
            if (MessageBox.Show(this,"Install " + tag + " and restart ENB Organizer?", "Update",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK) return;
            installing=true;
            UpdateButton.Content="Updating…";
            IsEnabled=false;
            try {
                await UpdateService.Prepare(availableUpdate);
                installing=false;
                exitRequested=true;
                Close();
            } catch(Exception ex) {
                installing=false;
                exitRequested=false;
                IsEnabled=true;
                UpdateButton.Content="↑  "+tag;
                NoticeBar.Show("Could not update. " + ex.Message, NoticeKind.Error, this);
            }
        }

        private void RefreshGames()
        {
            var games = ((ViewModelLocator)FindResource("ViewModelLocator")).GamesViewModel.Models;
            foreach (var game in games) game.RefreshAvailability();
            var locator=(ViewModelLocator)FindResource("ViewModelLocator");
            foreach(var item in locator.BinariesViewModel.Models) item.RefreshFolder();
            foreach(var item in locator.PresetsViewModel.Models) item.RefreshFolder();
            if (_settingsService.CurrentGame != null) _settingsService.CurrentGame.RefreshAvailability();
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }

        private ENBOrganizer.Domain.Entities.Game[] OtherGames()
        {
            var games = ((ViewModelLocator)FindResource("ViewModelLocator")).GamesViewModel.Models;
            return games.Where(g => !g.Equals(_settingsService.CurrentGame)).ToArray();
        }

        private void SelectGame(object sender, RoutedEventArgs e)
        {
            var games = OtherGames();
            if (games.Length == 0) return;
            var anchor = (Button)sender;
            var panel = new StackPanel();
            var menu = new System.Windows.Controls.Primitives.Popup {
                PlacementTarget = anchor, StaysOpen = false,
                Placement = anchor == CurrentGameButton ? System.Windows.Controls.Primitives.PlacementMode.Top : System.Windows.Controls.Primitives.PlacementMode.Bottom,
                Child = new Border { Background = (System.Windows.Media.Brush)FindResource("FlyoutSurface"), Padding = new Thickness(1),
                    Child = new ScrollViewer { Width = 204, MaxHeight = 310, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel } }
            };
            foreach (var game in games)
            {
                var row = new Button { Style = (Style)FindResource("Action"), Height = 44, ToolTip = game.Name };
                var line = new StackPanel { Orientation=Orientation.Horizontal, Width=168 };
                var icon = new Image { Width=28, Height=28, Margin=new Thickness(0,0,10,0) };
                icon.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding("ExecutablePath") {
                    Source=game, Converter=(System.Windows.Data.IValueConverter)FindResource("PathToIconConverter") });
                if (game.ExecutableExists) line.Children.Add(icon);
                else {
                    row.ToolTip = "Game not found\n" + game.ExecutablePath;
                    line.Children.Add(new TextBlock { Text="⚠", FontSize=20, Width=38, Foreground=System.Windows.Media.Brushes.Salmon });
                }
                line.Children.Add(new TextBlock { Text=game.Name, Width=126, VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis });
                row.Content=line;
                row.Click += (s, args) => { _settingsService.CurrentGame = game; menu.IsOpen = false; anchor.Focus(); };
                panel.Children.Add(row);
            }
            panel.PreviewKeyDown += (s, args) => { if (args.Key == System.Windows.Input.Key.Escape) { menu.IsOpen = false; anchor.Focus(); } };
            menu.IsOpen = true;
            ((Button)panel.Children[0]).Focus();
        }

        private void ResizeSidebar(object sender, RoutedEventArgs e)
        {
            bool compact = Rail.Width > 60;

            Rail.Width = compact ? 60 : 174;
            Expand.ToolTip = compact ? "Expand sidebar" : "Collapse sidebar";
            ((MainViewModel)DataContext).NavigationLabels = compact ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShowInfo(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.DataContext = DataContext;
            button.ContextMenu.IsOpen = true;
        }

        private void DashboardLoaded(object sender, RoutedEventArgs e)
        {
            dashboard = (FrameworkElement)sender;
            RefreshDashboard();
        }

        private FrameworkElement dashboard;
        private void RefreshDashboard()
        {
            if (dashboard == null || !dashboard.IsLoaded) return;
            var locator = (ViewModelLocator)FindResource("ViewModelLocator");
            var binaries = (TextBlock)dashboard.FindName("EnabledBinaries");
            var presets = (TextBlock)dashboard.FindName("EnabledPresets");
            if (binaries == null || presets == null) return;
            binaries.Text = _settingsService.CurrentGame == null ? "No game selected" :
                string.Join(Environment.NewLine, locator.BinariesViewModel.Models.Where(x => x.IsEnabled).Select(x => x.Name).DefaultIfEmpty("None enabled"));
            presets.Tag = _settingsService.CurrentGame == null ? null : locator.PresetsViewModel.Models.FirstOrDefault(x => x.IsEnabled);
            presets.Text = _settingsService.CurrentGame == null ? "No game selected" :
                string.Join(Environment.NewLine, locator.PresetsViewModel.Models.Where(x => x.IsEnabled).Select(x => x.Name).DefaultIfEmpty("None enabled"));
        }

        private bool exitRequested, sessionEnding;
        private System.Windows.Forms.NotifyIcon tray;

        private void ConfigureTray()
        {
            if (tray != null) { tray.Dispose(); tray = null; }
            if (!Preferences.Current.Tray) return;
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Open ENB Organizer", null, (s,e) => RestoreWindow());
            menu.Items.Add("Exit", null, (s,e) => { exitRequested = true; Close(); });
            tray = new System.Windows.Forms.NotifyIcon {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location),
                ContextMenuStrip = menu, Text = "ENB Organizer", Visible = true
            };
            tray.DoubleClick += (s,e) => RestoreWindow();
        }

        private void RestoreWindow()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        private void ShowPreferences(object sender, RoutedEventArgs e)
        {
            if (new Preferences { Owner = this }.ShowDialog() == true) ConfigureTray();
        }

        private void SizeWindowToFit()
        {
            Height = Height <= SystemParameters.VirtualScreenHeight ? Height : SystemParameters.VirtualScreenHeight;
            Width = Width <= SystemParameters.VirtualScreenWidth ? Width : SystemParameters.VirtualScreenWidth;
        }

        public void MoveWindowIntoView()
        {
            if (Top + Height / 2 > SystemParameters.VirtualScreenHeight)
                Top = SystemParameters.VirtualScreenHeight - Height;

            if (Left + Width / 2 > SystemParameters.VirtualScreenWidth)
                Left = SystemParameters.VirtualScreenWidth - Width;

            Top = Top >= 0 ? Top : 0;
            Left = Left >= 0 ? Left : 0;
        }

        private void RootElement_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (installing && !sessionEnding) { e.Cancel = true; return; }
            if (!exitRequested && Preferences.Current.Tray && !sessionEnding)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            _settingsService.SaveWindowPosition(this);
        }
    }
}
