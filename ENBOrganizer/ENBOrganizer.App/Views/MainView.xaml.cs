using GalaSoft.MvvmLight.Ioc;
using System.Windows;
using System.Linq;
using System.Windows.Controls;
using System.Runtime.InteropServices;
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

            _settingsService.LoadWindowPosition(this);
            SizeWindowToFit();
            MoveWindowIntoView();
            _settingsService.PropertyChanged += (sender, args) =>
            {
                if (args.PropertyName == "CurrentGame")
                    Dispatcher.BeginInvoke(new Action(RefreshDashboard));
            };
            SourceInitialized += (sender, args) =>
            {
                int dark = 1;
                DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle, 20, ref dark, 4);
            };
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private void SelectGame(object sender, RoutedEventArgs e)
        {
            ResizeSidebar(sender, e);
            GameSelector.UpdateLayout();
            GameSelector.Focus();
            GameSelector.IsDropDownOpen = true;
        }

        private void ResizeSidebar(object sender, RoutedEventArgs e)
        {
            bool compact = Rail.Width > 60;
            CompactGame.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            Rail.Width = compact ? 60 : 218;
            Expand.Content = compact ? "\uE76C" : "\uE76B";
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
            presets.Text = _settingsService.CurrentGame == null ? "No game selected" :
                string.Join(Environment.NewLine, locator.PresetsViewModel.Models.Where(x => x.IsEnabled).Select(x => x.Name).DefaultIfEmpty("None enabled"));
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
            _settingsService.SaveWindowPosition(this);
        }
    }
}