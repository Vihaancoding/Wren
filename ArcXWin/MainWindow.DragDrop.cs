using System.Collections.ObjectModel;
using ArcXWin.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace ArcXWin;

public sealed partial class MainWindow
{
    private readonly ObservableCollection<object> _pinnedView = new();
    private TabItem? _dragTab;

    // ---- pinned section: tabs plus collapsible folder headers -----------------------------------------

    /// Flattens the pinned tabs into rows: root tabs, and a header (then members) per folder.
    private void RebuildPinnedView()
    {
        if (_space is null) return;
        _syncing = true;
        _pinnedView.Clear();
        var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in _space.Pinned)
        {
            if (string.IsNullOrEmpty(t.Folder)) { _pinnedView.Add(t); continue; }
            if (!emitted.Add(t.Folder)) continue;
            var members = _space.Pinned.Where(x => string.Equals(x.Folder, t.Folder, StringComparison.OrdinalIgnoreCase)).ToList();
            var collapsed = _space.CollapsedFolders.Contains(t.Folder);
            _pinnedView.Add(new FolderRow { Name = t.Folder, Count = members.Count, Collapsed = collapsed });
            if (!collapsed) foreach (var m in members) _pinnedView.Add(m);
        }
        _syncing = false;
        SyncSelection();
    }

    private async void MoveToFolder_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is not { } t || OwnerOf(t) is not { } space) return;
        var folders = space.Pinned.Select(x => x.Folder).Where(f => !string.IsNullOrEmpty(f)).Select(f => f!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var items = new List<string> { "(No folder)" };
        items.AddRange(folders);
        items.Add("New folder...");
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = items, SelectedIndex = Math.Max(0, folders.FindIndex(f => string.Equals(f, t.Folder, StringComparison.OrdinalIgnoreCase)) + 1) };
        var name = new TextBox { PlaceholderText = "Folder name", Visibility = Visibility.Collapsed };
        box.SelectionChanged += (_, _) => name.Visibility = box.SelectedIndex == items.Count - 1 ? Visibility.Visible : Visibility.Collapsed;
        var d = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, Title = "Move to folder",
            Content = new StackPanel { Spacing = 8, Children = { box, name, new TextBlock { Text = "Folders hold pinned tabs. The tab is pinned if it isn't already.", Opacity = 0.6, FontSize = 12, TextWrapping = TextWrapping.Wrap } } },
            PrimaryButtonText = "Move", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary
        };
        if (await d.ShowAsync() != ContentDialogResult.Primary || box.SelectedIndex < 0) return;
        string? folder = box.SelectedIndex == 0 ? null
            : box.SelectedIndex == items.Count - 1 ? (string.IsNullOrWhiteSpace(name.Text) ? null : name.Text.Trim())
            : folders[box.SelectedIndex - 1];
        if (folder is null) { if (t.IsPinned) { t.Folder = null; RebuildPinnedView(); } return; }
        if (space.Pinned.Contains(t)) { t.Folder = folder; RebuildPinnedView(); MarkDirty(); }
        else MoveTab(t, "pinned", space.Pinned.Count, folder);
    }

    private async void RenameFolder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not FolderRow row) return;
        var box = new TextBox { Text = row.Name };
        var d = new ContentDialog { XamlRoot = Root.XamlRoot, Title = "Rename folder", Content = box, PrimaryButtonText = "Rename", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
        if (await d.ShowAsync() != ContentDialogResult.Primary || string.IsNullOrWhiteSpace(box.Text)) return;
        var newName = box.Text.Trim();
        foreach (var t in _space.Pinned.Where(t => string.Equals(t.Folder, row.Name, StringComparison.OrdinalIgnoreCase))) t.Folder = newName;
        if (_space.CollapsedFolders.Remove(row.Name)) _space.CollapsedFolders.Add(newName);
        MarkDirty();
        RebuildPinnedView();
    }

    private void Ungroup_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not FolderRow row) return;
        foreach (var t in _space.Pinned.Where(t => string.Equals(t.Folder, row.Name, StringComparison.OrdinalIgnoreCase))) t.Folder = null;
        _space.CollapsedFolders.Remove(row.Name);
        MarkDirty();
        RebuildPinnedView();
    }

    // ---- drag and drop: reorder, pin by dropping above the divider, move to a space ---------------------

    private void DragStart(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items.FirstOrDefault() is not TabItem t) { e.Cancel = true; return; }
        _dragTab = t;
        e.Data.RequestedOperation = DataPackageOperation.Move;
        e.Data.SetText(t.Url);
        // Show the favorites grid as a target while dragging.
        FavGrid.Visibility = Visibility.Visible;
        FavGrid.MinHeight = 44;
    }

    private void DragDone(ListViewBase sender, DragItemsCompletedEventArgs e)
    {
        _dragTab = null;
        FavGrid.MinHeight = 0;
        UpdateSectionVisibility();
    }

    private void Drag_Over(object sender, DragEventArgs e) =>
        e.AcceptedOperation = _dragTab is not null ? DataPackageOperation.Move : DataPackageOperation.None;

    private void List_Drop(object sender, DragEventArgs e)
    {
        if (_dragTab is not { } t) return;
        e.Handled = true;
        var list = (ListViewBase)sender;
        var at = InsertIndex(list, e.GetPosition(list));
        _dragTab = null;
        if (list == FavGrid) MoveTab(t, "favorites", at);
        else if (list == TabList) MoveTab(t, "tabs", at);
        else DropIntoPinned(t, at);
    }

    private void Divider_Drop(object sender, DragEventArgs e)
    {
        if (_dragTab is not { } t) return;
        e.Handled = true;
        _dragTab = null;
        MoveTab(t, "pinned", _space.Pinned.Count);
    }

    /// Where a drop lands: the index of the first row whose middle is after the pointer.
    private static int InsertIndex(ListViewBase list, Windows.Foundation.Point pos)
    {
        for (var i = 0; i < list.Items.Count; i++)
        {
            if (list.ContainerFromIndex(i) is not FrameworkElement c) continue;
            var p = c.TransformToVisual(list).TransformPoint(new Windows.Foundation.Point(0, 0));
            if (pos.Y < p.Y) return i;
            if (list is GridView) { if (pos.Y < p.Y + c.ActualHeight && pos.X < p.X + c.ActualWidth / 2) return i; }
            else if (pos.Y < p.Y + c.ActualHeight / 2) return i;
        }
        return list.Items.Count;
    }

    /// Dropping on a folder (or one of its tabs) puts the tab in that folder.
    private void DropIntoPinned(TabItem t, int viewIndex)
    {
        var idx = _space.Pinned.Count;
        string? folder = null;
        if (viewIndex < _pinnedView.Count)
        {
            switch (_pinnedView[viewIndex])
            {
                case FolderRow fr:
                    folder = fr.Name;
                    var last = -1;
                    for (var i = 0; i < _space.Pinned.Count; i++)
                        if (string.Equals(_space.Pinned[i].Folder, fr.Name, StringComparison.OrdinalIgnoreCase)) last = i;
                    idx = last + 1;
                    break;
                case TabItem other:
                    folder = other.Folder;
                    idx = _space.Pinned.IndexOf(other);
                    break;
            }
        }
        MoveTab(t, "pinned", idx, folder);
    }

    /// Moves a tab between favorites, pinned and tabs (within the current space) at an index.
    private void MoveTab(TabItem t, string kind, int index, string? folder = null)
    {
        var space = OwnerOf(t) ?? _space;
        var target = kind == "favorites" ? space.Favorites : kind == "pinned" ? space.Pinned : space.Tabs;
        var old = target.IndexOf(t);
        _syncing = true;
        Detach(t);
        if (old >= 0 && old < index) index--;
        index = Math.Clamp(index, 0, target.Count);
        switch (kind)
        {
            case "pinned":
                t.IsPinned = true;
                t.PinnedUrl ??= t.Url;
                t.Folder = folder;
                break;
            case "favorites":
                t.IsPinned = false;
                t.PinnedUrl ??= t.Url;
                break;
            default:
                t.IsPinned = false;
                t.PinnedUrl = null;
                break;
        }
        target.Insert(index, t);
        _syncing = false;
        RebuildPinnedView();
        SyncSelection();
        MarkDirty();
    }
}
