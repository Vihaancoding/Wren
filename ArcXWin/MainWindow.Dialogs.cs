using ArcXWin.Models;
using ArcXWin.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ArcXWin;

public sealed partial class MainWindow
{
    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        var s = AppSettings.Current;
        var engine = new ComboBox { Header = "Search engine", ItemsSource = Enum.GetNames(typeof(SearchEngine)), SelectedItem = s.SearchEngine, HorizontalAlignment = HorizontalAlignment.Stretch };
        var sleep = new NumberBox { Header = "Sleep background tabs after (minutes, 0 = never)", Value = s.SleepMinutes, Minimum = 0, Maximum = 240, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
        var archive = new NumberBox { Header = "Archive unused tabs after (hours, 0 = never)", Value = s.ArchiveHours, Minimum = 0, Maximum = 720, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
        var block = new ToggleSwitch { Header = "Block ads and trackers", IsOn = s.ContentBlocking };
        var pw = new ToggleSwitch { Header = "Save and fill passwords", IsOn = s.PasswordsEnabled };
        var resetAds = new Button { Content = $"Reset ad-blocking exceptions ({s.AllowedAdSites.Count})", IsEnabled = s.AllowedAdSites.Count > 0 };
        resetAds.Click += (_, _) => { s.AllowedAdSites.Clear(); resetAds.IsEnabled = false; resetAds.Content = "Reset ad-blocking exceptions (0)"; };

        // Profiles: rename, delete (only when no space uses it).
        var renames = new Dictionary<Profile, TextBox>();
        var deleted = new List<Profile>();
        var profileRows = new StackPanel { Spacing = 6 };
        foreach (var p in _profiles.ToList())
        {
            var box = new TextBox { Text = p.Name, MinWidth = 220 };
            renames[p] = box;
            var used = _spaces.Where(sp => sp.ProfileId == p.Id).Select(sp => sp.Name).ToList();
            var del = new Button { Content = "Delete", IsEnabled = used.Count == 0 && _profiles.Count - deleted.Count > 1 };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(box);
            row.Children.Add(new TextBlock { Text = used.Count == 0 ? "unused" : "used by " + string.Join(", ", used), Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
            row.Children.Add(del);
            var profile = p;
            del.Click += (_, _) => { deleted.Add(profile); profileRows.Children.Remove(row); };
            profileRows.Children.Add(row);
        }

        var content = new StackPanel
        {
            Spacing = 14, Width = 460,
            Children =
            {
                engine, sleep, archive, block, resetAds, pw,
                new TextBlock { Text = "Profiles", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                profileRows
            }
        };
        var d = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, Title = "Settings",
            Content = new ScrollViewer { Content = content, MaxHeight = 560 },
            PrimaryButtonText = "Save", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary
        };
        if (await d.ShowAsync() != ContentDialogResult.Primary) { s.AllowedAdSites = AppSettings.Current.AllowedAdSites; return; }

        s.SearchEngine = engine.SelectedItem as string ?? nameof(SearchEngine.Google);
        s.SleepMinutes = double.IsNaN(sleep.Value) ? 10 : (int)sleep.Value;
        s.ArchiveHours = double.IsNaN(archive.Value) ? 12 : (int)archive.Value;
        s.ContentBlocking = block.IsOn;
        s.PasswordsEnabled = pw.IsOn;
        AppSettings.Save();
        foreach (var (p, box) in renames) if (!string.IsNullOrWhiteSpace(box.Text)) p.Name = box.Text.Trim();
        foreach (var p in deleted) _profiles.Remove(p);
        SaveWorkspace();
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var profiles = ChromiumImporter.FindProfiles();
        if (profiles.Count == 0)
        {
            await ShowMessageAsync("Import", "No Chrome, Edge, Brave, Vivaldi or Chromium profile was found for this Windows user.");
            return;
        }

        var picker = new ComboBox { ItemsSource = profiles, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var bm = new CheckBox { Content = "Bookmarks", IsChecked = true };
        var hist = new CheckBox { Content = "History", IsChecked = true };
        var pw = new CheckBox { Content = "Passwords (stored encrypted for your Windows account)", IsChecked = false };
        var note = new TextBlock
        {
            Text = "Cookies are not imported. Close the other browser first for a complete history import.",
            TextWrapping = TextWrapping.Wrap, Opacity = 0.7
        };
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "Import from another browser",
            Content = new StackPanel { Spacing = 10, Children = { picker, bm, hist, pw, note } },
            PrimaryButtonText = "Import",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || picker.SelectedItem is not ChromiumImporter.SourceProfile profile) return;

        var result = await Task.Run(() => ChromiumImporter.Import(profile, bm.IsChecked == true, hist.IsChecked == true, pw.IsChecked == true, _space.ProfileId, _space.ProfileId == _profiles[0].Id));
        FlushHistory();
        LoadLibrary();
        var text = $"Imported {result.Bookmarks:N0} bookmarks, {result.History:N0} history entries and {result.Passwords:N0} passwords from {profile}.";
        if (result.Warning is not null) text += "\n\n" + result.Warning;
        await ShowMessageAsync("Import finished", text);
    }

    private async void Passwords_Click(object sender, RoutedEventArgs e)
    {
        var logins = PasswordStore.Load().OrderBy(l => l.Origin).ThenBy(l => l.Username).ToList();
        List<string> Labels() => logins.Select(l => $"{(Uri.TryCreate(l.Origin, UriKind.Absolute, out var u) ? u.Host : l.Origin)}   {l.Username}").ToList();
        var list = new ListView { ItemsSource = Labels(), Height = 300, SelectionMode = ListViewSelectionMode.Single };
        var copy = new Button { Content = "Copy password (clears in 30 s)", IsEnabled = false };
        var del = new Button { Content = "Delete", IsEnabled = false };
        list.SelectionChanged += (_, _) => copy.IsEnabled = del.IsEnabled = list.SelectedIndex >= 0;
        copy.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var pkg = new Windows.ApplicationModel.DataTransfer.DataPackage();
            pkg.SetText(logins[list.SelectedIndex].Password);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(pkg);
            var timer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
            timer.Interval = TimeSpan.FromSeconds(30);
            timer.IsRepeating = false;
            timer.Tick += (_, _) => Windows.ApplicationModel.DataTransfer.Clipboard.Clear();
            timer.Start();
        };
        del.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var i = list.SelectedIndex;
            PasswordStore.Remove(logins[i]);
            logins.RemoveAt(i);
            list.ItemsSource = Labels();
        };
        var empty = new TextBlock
        {
            Text = "No saved passwords. Sign in to a site and choose Save, or use Import.",
            Visibility = logins.Count == 0 ? Visibility.Visible : Visibility.Collapsed
        };
        await new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "Saved passwords",
            Content = new StackPanel
            {
                Spacing = 8,
                Children = { empty, list, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { copy, del } } }
            },
            CloseButtonText = "Close"
        }.ShowAsync();
    }

    private Task<ContentDialogResult> ShowMessageAsync(string title, string text) =>
        new ContentDialog { XamlRoot = Root.XamlRoot, Title = title, Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, CloseButtonText = "OK" }
            .ShowAsync().AsTask();

}
