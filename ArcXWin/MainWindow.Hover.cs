using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace ArcXWin;

public sealed partial class MainWindow
{
    // The close button on a tab row only appears while the pointer is on the row (like the Mac app).
    private static void SetCloseVisible(object sender, bool on)
    {
        if (sender is Grid row && row.Children.OfType<Button>().FirstOrDefault() is { } b) b.Opacity = on ? 1 : 0;
    }

    private void Row_PointerEntered(object sender, PointerRoutedEventArgs e) => SetCloseVisible(sender, true);
    private void Row_PointerExited(object sender, PointerRoutedEventArgs e) => SetCloseVisible(sender, false);
}
