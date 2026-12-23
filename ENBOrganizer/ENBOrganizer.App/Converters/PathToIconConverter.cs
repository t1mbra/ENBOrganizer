using ENBOrganizer.Util;
using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Data;

namespace ENBOrganizer.App.Converters
{
    public class PathToIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                string executableName = value.ToString();

                using (var icon = Icon.ExtractAssociatedIcon(executableName))
                {
                    if (icon == null) return null;
                    var image = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle,
                        System.Windows.Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    image.Freeze();
                    return image;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
