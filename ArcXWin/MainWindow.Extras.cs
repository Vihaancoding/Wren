using ArcXWin.Models;
using ArcXWin.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ArcXWin;

public sealed partial class MainWindow
{
    private TabItem? _split;
    private TabItem? _peekTab;
    private Grid? _peekLayer;

    // ---- host: one pane, or two when split view is on --------------------------------------------------

    private static void DetachFromParent(FrameworkElement v)
    {
        if (v.Parent is Panel p) p.Children.Remove(v);
    }

    private async Task HostAsync()
    {
        if (_current?.View is not { } view) return;
        DetachFromParent(view);
        WebHost.Children.Clear();

        if (_split is { } sp && sp != _current)
        {
            var sv = await EnsureViewAsync(sp);
            if (sv is not null && _current?.View == view)
            {
                DetachFromParent(sv);
                var g = new Grid { ColumnSpacing = 6 };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(sv, 1);
                g.Children.Add(view);
                g.Children.Add(sv);
                WebHost.Children.Add(g);
                sv.CoreWebView2.MemoryUsageTargetLevel = Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Normal;
                if (sv.CoreWebView2.IsSuspended) sv.CoreWebView2.Resume();
                return;
            }
            _split = null;
        }
        WebHost.Children.Add(view);
    }

    private async void Split_Click(object sender, RoutedEventArgs e)
    {
        if (TagTab(sender) is not { } t) return;
        if (t == _current) { await ToggleSplitAsync(); return; }
        _split = t;
        await HostAsync();
    }

    private async Task ToggleSplitAsync()
    {
        if (_split is not null) { _split = null; await HostAsync(); return; }
        if (_current is null) return;
        var others = _space.Pinned.Concat(_space.Tabs).Concat(_space.Favorites).Where(t => t != _current).ToList();
        if (others.Count == 0) { await ShowMessageAsync("Split View", "Open another tab first."); return; }
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = others.Select(t => t.DisplayTitle).ToList(), SelectedIndex = 0 };
        var d = new ContentDialog { XamlRoot = Root.XamlRoot, Title = "Split view with", Content = box, PrimaryButtonText = "Split", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
        if (await d.ShowAsync() != ContentDialogResult.Primary || box.SelectedIndex < 0) return;
        _split = others[box.SelectedIndex];
        await HostAsync();
    }

    // ---- peek: a floating card over the page --------------------------------------------------------------

    private async Task OpenPeekAsync(string url, Guid profileId)
    {
        ClosePeek();
        var tab = new TabItem { Url = url, Title = "Peek", ProfileId = profileId };
        _peekTab = tab;
        var view = await EnsureViewAsync(tab);
        if (view is null || _peekTab != tab) { if (_peekTab == tab) _peekTab = null; return; }

        var title = new TextBlock { Text = tab.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        tab.PropertyChanged += (_, _) => title.Text = tab.DisplayTitle;
        var keep = new Button { Content = "\uE8A7", FontFamily = new FontFamily("Segoe Fluent Icons"), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
        ToolTipService.SetToolTip(keep, "Open as a tab");
        keep.Click += (_, _) => KeepPeek();
        var close = new Button { Content = "\uE711", FontFamily = new FontFamily("Segoe Fluent Icons"), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
        ToolTipService.SetToolTip(close, "Close (Esc)");
        close.Click += (_, _) => ClosePeek();

        var header = new Grid { ColumnSpacing = 4, Padding = new Thickness(14, 6, 6, 6) };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(title);
        Grid.SetColumn(keep, 1); header.Children.Add(keep);
        Grid.SetColumn(close, 2); header.Children.Add(close);

        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition());
        body.Children.Add(header);
        DetachFromParent(view);
        Grid.SetRow(view, 1);
        body.Children.Add(view);

        var card = new Border
        {
            Margin = new Thickness(56), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1),
            Background = (Brush)Application.Current.Resources["SolidBackgroundFillColorBaseBrush"],
            BorderBrush = (Brush)Application.Current.Resources["SurfaceStrokeColorDefaultBrush"],
            Child = body
        };
        card.Tapped += (_, ev) => ev.Handled = true;

        var layer = new Grid { Background = new SolidColorBrush(Windows.UI.Color.FromArgb(110, 0, 0, 0)) };
        layer.Children.Add(card);
        layer.Tapped += (_, _) => ClosePeek();
        Grid.SetColumn(layer, 1);
        Root.Children.Add(layer);
        _peekLayer = layer;
    }

    private void ClosePeek()
    {
        if (_peekLayer is not null) { Root.Children.Remove(_peekLayer); _peekLayer = null; }
        if (_peekTab is not null)
        {
            _peekTab.View?.Close();
            _peekTab.View = null;
            _peekTab = null;
        }
    }

    /// Keeps the peeked page as a normal tab with its history.
    private void KeepPeek()
    {
        if (_peekTab is not { View: { } view } tab || _peekLayer is null) return;
        DetachFromParent(view);
        Root.Children.Remove(_peekLayer);
        _peekLayer = null;
        _peekTab = null;
        _space.Tabs.Add(tab);
        _ = SelectTabAsync(tab);
    }

    // ---- import: Arc, passwords CSV, export PDF -----------------------------------------------------------------

    private async Task<string?> PickFileAsync(string extension)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(extension);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        return (await picker.PickSingleFileAsync())?.Path;
    }

    private async void ImportArc_Click(object sender, RoutedEventArgs e)
    {
        var path = ArcSidebarParser.FindSidebarFile();
        if (path is null)
        {
            await ShowMessageAsync("Import from Arc", "ArcX couldn't find Arc's data on this PC. Choose Arc's StorableSidebar.json next.");
            path = await PickFileAsync(".json");
            if (path is null) return;
        }

        ParsedArcSidebar parsed;
        try { parsed = await Task.Run(() => ArcSidebarParser.Parse(path)); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        { await ShowMessageAsync("Import from Arc", ex.Message); return; }

        var profile = _profiles[0];
        var existing = new HashSet<string>(_spaces.SelectMany(s => s.AllTabs).Select(t => t.Url));
        int spacesAdded = 0, tabs = 0;
        Space? first = null;

        foreach (var ps in parsed.Spaces)
        {
            var space = _spaces.FirstOrDefault(s => s.Name.Equals(ps.Name, StringComparison.OrdinalIgnoreCase));
            if (space is null)
            {
                space = new Space
                {
                    Name = ps.Name,
                    ColorHex = ps.ColorHex ?? Space.Palette[_spaces.Count % Space.Palette.Length],
                    Icon = ps.Icon ?? Space.Icons[_spaces.Count % Space.Icons.Length],
                    ProfileId = profile.Id
                };
                _spaces.Add(space);
                spacesAdded++;
            }
            first ??= space;
            foreach (var t in ps.Pinned.Where(t => existing.Add(t.Url)))
            {
                space.Pinned.Add(new TabItem { Url = t.Url, Title = t.Title, IsPinned = true, PinnedUrl = t.Url, Folder = t.Folder, ProfileId = space.ProfileId });
                tabs++;
            }
            foreach (var t in ps.Unpinned.Where(t => existing.Add(t.Url)))
            {
                space.Tabs.Add(new TabItem { Url = t.Url, Title = t.Title, ProfileId = space.ProfileId });
                tabs++;
            }
        }
        var favSpace = first ?? _space;
        var favs = 0;
        foreach (var f in parsed.Favorites.Where(f => !favSpace.Favorites.Any(x => x.Url == f.Url)))
        {
            favSpace.Favorites.Add(new TabItem { Url = f.Url, Title = f.Title, PinnedUrl = f.Url, ProfileId = favSpace.ProfileId });
            favs++;
        }
        SaveWorkspace();
        RebuildSpaceBar();

        var text = $"Imported {spacesAdded} new space(s), {tabs} tabs and {favs} favorites.";
        if (parsed.Skipped.Count > 0) text += "\n\nSkipped:\n" + string.Join("\n", parsed.Skipped.Select(kv => $"  {kv.Value} x {kv.Key}"));
        if (parsed.Warnings.Count > 0) text += "\n\n" + string.Join("\n", parsed.Warnings);
        text += "\n\nPinned folders were kept, unpinned folders flattened, and all spaces use your first profile. For bookmarks and history, use Import from another browser.";
        await ShowMessageAsync("Arc import finished", text);
    }

    private async void ImportPasswordsCsv_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(".csv");
        if (path is null) return;
        try
        {
            var logins = PasswordCsv.Parse(await File.ReadAllTextAsync(path));
            var added = PasswordStore.Add(logins);
            await ShowMessageAsync("Import passwords", $"Read {logins.Count} logins ({added} new). Delete the CSV file now: it holds your passwords in plain text.");
        }
        catch (IOException ex) { await ShowMessageAsync("Import passwords", ex.Message); }
    }

    private async void ExportPdf_Click(object sender, RoutedEventArgs e)
    {
        if (_current?.View?.CoreWebView2 is not { } core) return;
        var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = string.IsNullOrWhiteSpace(_current.Title) ? "page" : string.Concat(_current.Title.Where(c => !Path.GetInvalidFileNameChars().Contains(c))) };
        picker.FileTypeChoices.Add("PDF", new List<string> { ".pdf" });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        var ok = await core.PrintToPdfAsync(file.Path, core.Environment.CreatePrintSettings());
        if (!ok) await ShowMessageAsync("Export as PDF", "The page couldn't be exported.");
    }
}
