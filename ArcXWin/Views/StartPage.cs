using ArcXWin.Models;
using ArcXWin.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ArcXWin.Views;

/// <summary>
/// Calm start page shown when a space has no selected tab: greeting, one search field,
/// space chips, pinned destinations and recent sites. No widgets, no dashboard.
/// </summary>
public sealed class StartPage : UserControl
{
    private readonly TextBlock _greeting = new() { FontSize = 34, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBox _search = new() { Height = 46, MaxWidth = 520, MinWidth = 320, FontSize = 15, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12, 14, 8) };
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel _pinned = new() { Orientation = Orientation.Horizontal, Spacing = 18, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel _recent = new() { Spacing = 2, MaxWidth = 420, MinWidth = 320 };

    public Action<string>? OpenQuery;
    public Action<Space>? SelectSpace;
    public Action<TabItem>? SelectTab;
    public Action<string>? OpenUrl;

    public StartPage()
    {
        var sub = new TextBlock { Text = "What are you looking for?", FontSize = 15, Opacity = 0.65, HorizontalAlignment = HorizontalAlignment.Center };
        _search.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            var q = _search.Text.Trim();
            if (q.Length == 0) return;
            _search.Text = "";
            OpenQuery?.Invoke(q);
        };

        var stack = new StackPanel { Spacing = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(24) };
        var head = new StackPanel { Spacing = 4 };
        head.Children.Add(_greeting);
        head.Children.Add(sub);
        stack.Children.Add(head);
        stack.Children.Add(_search);
        stack.Children.Add(_chips);
        stack.Children.Add(_pinned);
        stack.Children.Add(_recent);
        Content = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    public void FocusSearch() => _search.Focus(FocusState.Programmatic);

    public void Refresh(Space current, IReadOnlyList<Space> spaces, IEnumerable<HistoryEntry> history)
    {
        var h = DateTime.Now.Hour;
        _greeting.Text = h switch { >= 5 and < 12 => "Good morning", >= 12 and < 17 => "Good afternoon", >= 17 and < 22 => "Good evening", _ => "Good night" };
        _search.PlaceholderText = $"Search {UrlParser.EngineName} or enter website";

        _chips.Children.Clear();
        _chips.Visibility = spaces.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var s in spaces)
        {
            var isCurrent = s == current;
            var b = new Button
            {
                Content = $"{s.Icon}  {s.Name}",
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 4, 12, 4),
                Background = isCurrent ? Ui.Brush(s.ColorHex, 50) : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                FontWeight = isCurrent ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal
            };
            b.Click += (_, _) => SelectSpace?.Invoke(s);
            _chips.Children.Add(b);
        }

        _pinned.Children.Clear();
        foreach (var t in current.Pinned.Concat(current.Favorites).Take(6))
        {
            var tile = new StackPanel { Spacing = 6, Width = 76 };
            tile.Children.Add(new Border
            {
                Width = 52, Height = 52, CornerRadius = new CornerRadius(12),
                Background = (Brush)Application.Current.Resources["ControlFillColorDefaultBrush"],
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new Image { Width = 24, Height = 24, Source = t.Favicon }
            });
            tile.Children.Add(new TextBlock { Text = t.DisplayTitle, FontSize = 11, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 76 });
            var btn = new Button { Content = tile, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0) };
            btn.Click += (_, _) => SelectTab?.Invoke(t);
            _pinned.Children.Add(btn);
        }

        _recent.Children.Clear();
        var seen = new HashSet<string>();
        var rows = new List<HistoryEntry>();
        foreach (var e in history.OrderByDescending(x => x.LastVisit))
        {
            if (!Uri.TryCreate(e.Url, UriKind.Absolute, out var u) || !seen.Add(u.Host)) continue;
            rows.Add(e);
            if (rows.Count == 4) break;
        }
        if (rows.Count > 0)
            _recent.Children.Add(new TextBlock { Text = "RECENT", FontSize = 11, Opacity = 0.5, Margin = new Thickness(6, 0, 0, 4) });
        foreach (var e in rows)
        {
            var host = new Uri(e.Url).Host;
            var row = new Grid { ColumnSpacing = 10, Padding = new Thickness(6, 0, 6, 0), Height = 32 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new Image { Width = 14, Height = 14, Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri($"https://{host}/favicon.ico")) });
            var title = new TextBlock { Text = string.IsNullOrWhiteSpace(e.Title) ? e.Url : e.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(title, 1);
            row.Children.Add(title);
            var hostText = new TextBlock { Text = host, Opacity = 0.5, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(hostText, 2);
            row.Children.Add(hostText);
            var btn = new Button { Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0) };
            var url = e.Url;
            btn.Click += (_, _) => OpenUrl?.Invoke(url);
            _recent.Children.Add(btn);
        }
    }
}
