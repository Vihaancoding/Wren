using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ArcXWin.Views;

public static class Ui
{
    public static Color Parse(string hex, byte alpha = 255)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6) return Colors.Gray;
        return Color.FromArgb(alpha, Convert.ToByte(hex[..2], 16), Convert.ToByte(hex.Substring(2, 2), 16), Convert.ToByte(hex.Substring(4, 2), 16));
    }

    public static SolidColorBrush Brush(string hex, byte alpha = 255) => new(Parse(hex, alpha));

    /// <summary>The sidebar wash: a soft gradient of the space's color fading to the normal surface.</summary>
    public static LinearGradientBrush SpaceWash(string hex) => new()
    {
        StartPoint = new(0, 0),
        EndPoint = new(0, 1),
        GradientStops =
        {
            new GradientStop { Color = Parse(hex, 70), Offset = 0 },
            new GradientStop { Color = Parse(hex, 18), Offset = 0.55 },
            new GradientStop { Color = Parse(hex, 6), Offset = 1 },
        }
    };
}
