using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace ENBOrganizer.App.Views
{
    public sealed class ActionMenuButton : Button
    {
        public ActionMenuButton()
        {
            Click += OpenMenu;
        }

        private void OpenMenu(object sender, RoutedEventArgs args)
        {
            ContextMenu.PlacementTarget = this;
            ContextMenu.Placement = PlacementMode.Bottom;
            ContextMenu.IsOpen = true;
        }
    }
}
