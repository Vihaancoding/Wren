using System.Collections.Specialized;
using ArcXWin.Models;
using ArcXWin.Services;
using ArcXWin.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ArcXWin;

public sealed partial class MainWindow
{
    private readonly HashSet<Space> _wired = new();

    private async Task ActivateSpaceAsync(Space s)
    {
        WireSpace(s);
        _space = s;
        FavGrid.ItemsSource = s.Favorites;
        TabList.ItemsSource = s.Tabs;
        RebuildPinnedView();
        SpaceIcon.Text = s.Icon;
        SpaceName.Text = s.Name;
        Sidebar.Background = Ui.SpaceWash(s.ColorHex);
        SpaceMenuBtn.Flyout = BuildSpaceMenu();
        RebuildSpaceBar();
        UpdateSectionVisibility();
        await SelectTabAsync(s.AllTabs.FirstOrDefault(t => t.Id == s.SelectedTabId));
    }

    private void WireSpace(Space s)
    {
        if (!_wired.Add(s)) return;
        NotifyCollectionChangedEventHandler h = (_, _) => { if (s == _space) { UpdateSectionVisibility(); RebuildPinnedView(); } MarkDirty(); };
        s.Favorites.CollectionChanged += h;
        s.Pinned.CollectionChanged += h;
        s.Tabs.CollectionChanged += h;
    }

    private void UpdateSectionVisibility()
    {
        FavGrid.Visibility = _space.Favorites.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PinnedList.Visibility = _space.Pinned.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- space bar and menus ---------------------------------------------------------------------------

    private void RebuildSpaceBar()
    {
        SpaceBar.Children.Clear();
        foreach (var s in _spaces)
        {
            var space = s;
            var current = s == _space;
            var b = new Button
            {
                Content = new TextBlock { Text = s.Icon, FontSize = 16 },
                Width = 36, Height = 32, Padding = new Thickness(0), CornerRadius = new CornerRadius(10),
                Background = current ? Ui.Brush(s.ColorHex, 70) : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0)
            };
            ToolTipService.SetToolTip(b, $"{s.Name}  (Alt+{_spaces.IndexOf(s) + 1})");
            b.Click += (_, _) => { if (space != _space) _ = ActivateSpaceAsync(space); };
            // Drop a tab on a space icon to move it there.
            b.AllowDrop = true;
            b.DragOver += (_, ev) => ev.AcceptedOperation = _dragTab is not null && space != _space ? Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move : Windows.ApplicationModel.DataTransfer.DataPackageOperation.None;
            b.DragEnter += (_, _) => { if (_dragTab is not null && space != _space) b.Background = Ui.Brush(space.ColorHex, 110); };
            b.DragLeave += (_, _) => b.Background = space == _space ? Ui.Brush(space.ColorHex, 70) : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            b.Drop += async (_, ev) =>
            {
                ev.Handled = true;
                var moving = _dragTab;
                _dragTab = null;
                b.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
                if (moving is not null && space != _space) await MoveTabToSpace(moving, space);
            };
            var menu = new MenuFlyout();
            var settings = new MenuFlyoutItem { Text = "Space Settings..." };
            settings.Click += async (_, _) => { if (await ShowSpaceDialogAsync(space)) await ActivateSpaceAsync(_space); };
            var delete = new MenuFlyoutItem { Text = "Delete Space" };
            delete.Click += async (_, _) => await DeleteSpaceAsync(space);
            menu.Items.Add(settings);
            menu.Items.Add(delete);
            b.ContextFlyout = menu;
            SpaceBar.Children.Add(b);
        }
        var add = new Button { Content = "+", Width = 32, Height = 32, Padding = new Thickness(0), Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
        ToolTipService.SetToolTip(add, "New Space");
        add.Click += async (_, _) => await NewSpaceAsync();
        SpaceBar.Children.Add(add);
    }

    private MenuFlyout BuildSpaceMenu()
    {
        var m = new MenuFlyout();
        void Add(string text, Action a) { var i = new MenuFlyoutItem { Text = text }; i.Click += (_, _) => a(); m.Items.Add(i); }
        Add("Space Settings...", async () => { if (await ShowSpaceDialogAsync(_space)) await ActivateSpaceAsync(_space); });
        Add("New Space...", async () => await NewSpaceAsync());
        m.Items.Add(new MenuFlyoutSeparator());
        Add("Tidy tabs", () => Tidy_Click(this, null!));
        Add("Clear tabs", () => Clear_Click(this, null!));
        Add("Show archive", () => ShowCommandBar(newTab: false, initial: ">archive"));
        m.Items.Add(new MenuFlyoutSeparator());
        Add("Delete Space", async () => await DeleteSpaceAsync(_space));
        return m;
    }

    private async Task NewSpaceAsync()
    {
        var s = new Space
        {
            Name = "New Space",
            ColorHex = Space.Palette[_spaces.Count % Space.Palette.Length],
            Icon = Space.Icons[_spaces.Count % Space.Icons.Length],
            ProfileId = _space.ProfileId
        };
        if (!await ShowSpaceDialogAsync(s, isNew: true)) return;
        _spaces.Add(s);
        SaveWorkspace();
        await ActivateSpaceAsync(s);
    }

    private async Task DeleteSpaceAsync(Space s)
    {
        if (_spaces.Count <= 1) { await ShowMessageAsync("Delete Space", "You need at least one space."); return; }
        var d = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, Title = $"Delete \"{s.Name}\"?",
            Content = new TextBlock { Text = "Its tabs, pinned tabs and favorites will be removed. Its profile's data (logins, cookies) stays.", TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Delete", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close
        };
        if (await d.ShowAsync() != ContentDialogResult.Primary) return;
        foreach (var t in s.AllTabs) { t.View?.Close(); t.View = null; }
        var wasCurrent = s == _space;
        var i = _spaces.IndexOf(s);
        _spaces.Remove(s);
        _wired.Remove(s);
        SaveWorkspace();
        if (wasCurrent) await ActivateSpaceAsync(_spaces[Math.Max(0, i - 1)]); else RebuildSpaceBar();
    }

    /// Name, color, icon and profile of a space. Returns true if the user saved changes.
    private async Task<bool> ShowSpaceDialogAsync(Space s, bool isNew = false)
    {
        var name = new TextBox { Text = s.Name, Header = "Name" };
        var color = s.ColorHex;
        var icon = s.Icon;

        var colors = new GridView { SelectionMode = ListViewSelectionMode.Single, Header = "Color" };
        foreach (var hex in Space.Palette)
            colors.Items.Add(new GridViewItem { Tag = hex, Content = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Ui.Brush(hex) }, IsSelected = hex == s.ColorHex });
        colors.SelectionChanged += (_, _) => { if (colors.SelectedItem is GridViewItem { Tag: string h }) color = h; };

        var icons = new GridView { SelectionMode = ListViewSelectionMode.Single, Header = "Icon" };
        foreach (var ic in Space.Icons)
            icons.Items.Add(new GridViewItem { Tag = ic, Content = new TextBlock { Text = ic, FontSize = 18 }, IsSelected = ic == s.Icon });
        icons.SelectionChanged += (_, _) => { if (icons.SelectedItem is GridViewItem { Tag: string i }) icon = i; };

        var profile = new ComboBox { Header = "Profile (cookies, logins, site data)", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var p in _profiles) profile.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p });
        profile.Items.Add(new ComboBoxItem { Content = "New profile...", Tag = null });
        profile.SelectedIndex = Math.Max(0, _profiles.FindIndex(p => p.Id == s.ProfileId));
        var newProfileName = new TextBox { PlaceholderText = "Profile name", Visibility = Visibility.Collapsed };
        profile.SelectionChanged += (_, _) => newProfileName.Visibility = profile.SelectedIndex == _profiles.Count ? Visibility.Visible : Visibility.Collapsed;

        var d = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = isNew ? "New Space" : "Space Settings",
            Content = new StackPanel { Spacing = 12, Width = 360, Children = { name, colors, icons, profile, newProfileName } },
            PrimaryButtonText = isNew ? "Create" : "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };
        if (await d.ShowAsync() != ContentDialogResult.Primary) return false;

        s.Name = string.IsNullOrWhiteSpace(name.Text) ? "Space" : name.Text.Trim();
        s.ColorHex = color;
        s.Icon = icon;

        Guid target;
        if (profile.SelectedIndex == _profiles.Count)
        {
            var p = new Profile { Name = string.IsNullOrWhiteSpace(newProfileName.Text) ? "Profile " + (_profiles.Count + 1) : newProfileName.Text.Trim() };
            p.Folder = Path.Combine("Profiles", p.Id.ToString("N"));
            _profiles.Add(p);
            target = p.Id;
        }
        else target = _profiles[Math.Max(0, profile.SelectedIndex)].Id;

        if (!isNew && target != s.ProfileId)
        {
            // Tabs reload signed in as the new profile.
            foreach (var t in s.AllTabs) { if (t == _current) WebHost.Children.Clear(); t.View?.Close(); t.View = null; t.ProfileId = target; }
        }
        s.ProfileId = target;
        SaveWorkspace();
        return true;
    }

    // ---- tab menu actions ----------------------------------------------------------------------------------

    private static TabItem? TagTab(object sender) => (sender as FrameworkElement)?.Tag as TabItem;

    private void Detach(TabItem t)
    {
        foreach (var s in _spaces)
        {
            s.Favorites.Remove(t);
            s.Pinned.Remove(t);
            s.Tabs.Remove(t);
        }
    }

    private void TogglePin_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is not { } t || OwnerOf(t) is not { } space) return;
        var pin = !space.Pinned.Contains(t);
        Detach(t);
        if (pin) { t.IsPinned = true; t.PinnedUrl = t.Url; space.Pinned.Add(t); }
        else { t.IsPinned = false; space.Tabs.Insert(0, t); }
        if (space == _space) SyncSelection();
    }

    private void ToggleFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is not { } t || OwnerOf(t) is not { } space) return;
        var fav = !space.Favorites.Contains(t);
        Detach(t);
        if (fav) { t.IsPinned = false; t.PinnedUrl = t.Url; space.Favorites.Add(t); }
        else { t.PinnedUrl = null; space.Tabs.Insert(0, t); }
        if (space == _space) SyncSelection();
    }

    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is not { } t) return;
        var box = new TextBox { Text = t.CustomTitle ?? t.Title, PlaceholderText = "Tab name" };
        var d = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, Title = "Rename Tab",
            Content = new StackPanel { Spacing = 8, Children = { box, new TextBlock { Text = "Leave empty to use the page title again.", Opacity = 0.6, FontSize = 12 } } },
            PrimaryButtonText = "Rename", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary
        };
        if (await d.ShowAsync() != ContentDialogResult.Primary) return;
        t.CustomTitle = string.IsNullOrWhiteSpace(box.Text) || box.Text.Trim() == t.Title ? null : box.Text.Trim();
        MarkDirty();
    }

    private void BackToPinned_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is not { PinnedUrl: { } home } t) return;
        if (t.View?.CoreWebView2 is { } core) core.Navigate(home); else t.Url = home;
    }

    private void SetPinnedUrl_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is { } t) { t.PinnedUrl = t.Url; MarkDirty(); }
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is { } t) OpenInNewTab(t.Url);
    }

    private void CopyLink_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is not { } t) return;
        var pkg = new Windows.ApplicationModel.DataTransfer.DataPackage();
        pkg.SetText(t.Url);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(pkg);
    }

    private async void MoveToSpace_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is not { } t || OwnerOf(t) is not { } from) return;
        var others = _spaces.Where(s => s != from).ToList();
        if (others.Count == 0) { await ShowMessageAsync("Move to Space", "Create another space first."); return; }
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = others.Select(s => $"{s.Icon}  {s.Name}").ToList(), SelectedIndex = 0 };
        var d = new ContentDialog { XamlRoot = Root.XamlRoot, Title = "Move to space", Content = box, PrimaryButtonText = "Move", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
        if (await d.ShowAsync() != ContentDialogResult.Primary || box.SelectedIndex < 0) return;
        await MoveTabToSpace(t, others[box.SelectedIndex]);
    }

    private async Task MoveTabToSpace(TabItem t, Space to)
    {
        var wasCurrent = t == _current;
        Detach(t);
        t.IsPinned = false; t.PinnedUrl = null;
        if (t.ProfileId != to.ProfileId) { if (wasCurrent) WebHost.Children.Clear(); t.View?.Close(); t.View = null; t.ProfileId = to.ProfileId; }
        to.Tabs.Add(t);
        if (wasCurrent) await SelectTabAsync(_space.Tabs.FirstOrDefault());
        else SyncSelection();
    }

    private void CloseOthers_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is not { } keep || OwnerOf(keep) is not { } space) return;
        foreach (var t in space.Tabs.Where(t => t != keep).ToList()) ArchiveAndRemove(space, t, "closed");
    }

    private void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is { } t) CloseTab(t);
    }

    private void Tidy_Click(object sender, RoutedEventArgs e)
    {
        // Tidy archives tabs that have been idle for an hour or more.
        var cutoff = DateTime.UtcNow - TimeSpan.FromHours(1);
        foreach (var t in _space.Tabs.Where(t => t != _current && t.LastActive < cutoff).ToList()) ArchiveAndRemove(_space, t, "tidied");
    }

    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        var wasCurrentBelow = _current is not null && _space.Tabs.Contains(_current);
        foreach (var t in _space.Tabs.ToList()) ArchiveAndRemove(_space, t, "cleared");
        if (wasCurrentBelow) await SelectTabAsync(null);
    }
}
