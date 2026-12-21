using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Wren.App.Shell;

/// <summary>Small conversions for x:Bind function bindings.</summary>
public static class Bind
{
    public static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Hidden(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility HasText(string? value) => string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility NoText(string? value) => string.IsNullOrEmpty(value) ? Visibility.Visible : Visibility.Collapsed;

    public static ImageSource? Favicon(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "data"
            ? new BitmapImage(uri) { DecodePixelWidth = 32 }
            : null;

    /// <summary>The sidebar's width (Wren.Sidebar.defaultWidth), or zero when hidden.</summary>
    public static GridLength SidebarWidth(bool visible) =>
        new(visible && Application.Current.Resources.TryGetValue("Wren.Sidebar.defaultWidth", out var w) && w is double width ? width : visible ? 264 : 0);

    public static double Opacity(bool asleep) => asleep ? 0.6 : 1.0;
}
