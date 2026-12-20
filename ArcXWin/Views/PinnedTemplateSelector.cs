using ArcXWin.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ArcXWin.Views;

/// <summary>Folder headers and tabs share the pinned list; each gets its own row template.</summary>
public sealed class PinnedTemplateSelector : DataTemplateSelector
{
    public DataTemplate Tab { get; set; } = null!;
    public DataTemplate Folder { get; set; } = null!;

    protected override DataTemplate SelectTemplateCore(object item) => item is FolderRow ? Folder : Tab;
    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
