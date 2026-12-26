using System.Windows;
using System.Windows.Controls;

namespace ENBOrganizer.App.Views.Presets
{
    /// <summary>
    /// Interaction logic for PresetsOverviewView.xaml
    /// </summary>
    public partial class PresetsView : UserControl
    {
        public PresetsView()
        {
            InitializeComponent();
        }

        private void AddButton_Click(object sender, RoutedEventArgs e)
        {
            AddPopup.IsOpen = true;
            FirstOption.Focus();
        }

        private void PopupKey(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                AddPopup.IsOpen = false;
                AddButton.Focus();
                e.Handled = true;
            }
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            AddPopup.IsOpen = false;
        }
    }
}
