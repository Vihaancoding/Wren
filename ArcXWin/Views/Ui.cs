using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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

    /// <summary>
    /// The window wash, ported from DS.Tint: the space color (saturation x0.9) fades along a smoothstep
    /// curve from a strong top to a quiet bottom. Dark mode is stronger and gets a darkening shade at the bottom.
    /// </summary>
    public static LinearGradientBrush SpaceWash(string hex, bool dark)
    {
        var c = Parse(hex);
        // Mute the color: scale saturation by 0.9.
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        double Mute(double v) => max - (max - v) * 0.9;
        var tinted = Color.FromArgb(255, (byte)(Mute(r) * 255), (byte)(Mute(g) * 255), (byte)(Mute(b) * 255));

        double top = dark ? 0.38 : 0.26, bottom = dark ? 0.16 : 0.10;
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        const int steps = 8;
        for (var i = 0; i <= steps; i++)
        {
            var t = (double)i / steps;
            var eased = t * t * (3 - 2 * t);
            var a = top + (bottom - top) * eased;
            var col = tinted;
            if (dark)
            {
                // Depth instead of flat color: shade toward black near the bottom.
                var shade = 0.20 * eased;
                col = Color.FromArgb(255, (byte)(tinted.R * (1 - shade)), (byte)(tinted.G * (1 - shade)), (byte)(tinted.B * (1 - shade)));
            }
            brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb((byte)(a * 255), col.R, col.G, col.B), Offset = t });
        }
        return brush;
    }

    // Space icons are stored under their SF Symbol names (like the Mac app) and drawn from Segoe Fluent Icons.
    private static readonly Dictionary<string, string> Glyphs = new()
    {
        ["sparkles"] = "\uE734", ["leaf.fill"] = "\uE774", ["flame.fill"] = "\uE706", ["bolt.fill"] = "\uE945",
        ["moon.stars.fill"] = "\uE708", ["paintpalette.fill"] = "\uE790", ["cup.and.saucer.fill"] = "\uE76E",
        ["mountain.2.fill"] = "\uE709", ["atom"] = "\uE943", ["tortoise.fill"] = "\uE753", ["hare.fill"] = "\uE7FC",
        ["drop.fill"] = "\uEA80", ["person.fill"] = "\uE77B", ["graduationcap.fill"] = "\uE7BE", ["circle.fill"] = "\uEA3B",
        // Palette rows used to be emoji.
        ["🗂"] = "\uE8B7", ["🌐"] = "\uE774", ["🔍"] = "\uE721", ["🗔"] = "\uE8A1", ["★"] = "\uE734", ["🕘"] = "\uE81C",
        ["➕"] = "\uE710", ["⚙"] = "\uE713", ["↩"] = "\uE7A7", ["🧹"] = "\uE74D", ["🧼"] = "\uE74D", ["▭"] = "\uE700",
        ["◫"] = "\uE7C4", ["📄"] = "\uE8A5", ["⇩"] = "\uE896", ["🔑"] = "\uE192", ["⟳"] = "\uE72C", ["✎"] = "\uE70F",
        ["🔗"] = "\uE71B", ["✕"] = "\uE711", ["⌂"] = "\uE80F",
    };

    public static FrameworkElement IconEl(string icon, double size, Brush? fg = null)
    {
        if (Glyphs.TryGetValue(icon, out var g))
        {
            var f = new FontIcon { Glyph = g, FontSize = size };
            if (fg is not null) f.Foreground = fg;
            return f;
        }
        return new TextBlock { Text = icon, FontSize = size };
    }
}
