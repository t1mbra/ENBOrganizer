using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace ENBOrganizer.App
{
    internal static class WindowMaterial
    {
        const int ImmersiveDarkMode = 20;
        const int SystemBackdrop = 38;
        const int DesktopAcrylic = 3;

        [StructLayout(LayoutKind.Sequential)]
        struct Margins { public int Left, Right, Top, Bottom; }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("dwmapi.dll")]
        static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

        static bool TransparencyEnabled()
        {
            if (SystemParameters.HighContrast || SystemParameters.IsRemoteSession) return false;
            try {
                var value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1);
                return value == null || value.Equals(1);
            }
            catch (Exception) { return false; }
        }

        public static void Attach(Window window)
        {
            window.SourceInitialized += (s,e) => {
                var handle = new WindowInteropHelper(window).Handle;
                var source = HwndSource.FromHwnd(handle);
                if (source == null || source.CompositionTarget == null) return;
                int dark = 1;
                DwmSetWindowAttribute(handle,ImmersiveDarkMode,ref dark,sizeof(int));
                if (!TransparencyEnabled()) return;
                // Older Windows builds reject this attribute. Keep the opaque XAML background there.
                int material = DesktopAcrylic;
                if (DwmSetWindowAttribute(handle,SystemBackdrop,ref material,sizeof(int)) != 0) return;
                var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                if (DwmExtendFrameIntoClientArea(handle,ref margins) != 0) return;
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
                window.Background = (Brush)window.FindResource("GlassTint");
            };
        }
    }
}
