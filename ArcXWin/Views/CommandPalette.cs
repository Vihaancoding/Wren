using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ArcXWin.Views;

public sealed class CommandItem
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Glyph { get; init; } = "";
    public Action? Run { get; init; }
}

/// <summary>
/// The command bar (Ctrl+T / Ctrl+L / Ctrl+K): one field, results grouped as Suggestions, Tabs,
/// Spaces, Bookmarks, History and Commands, fully keyboard-driven.
/// </summary>
public sealed class CommandPalette : UserControl
{
    private readonly TextBox _input = new() { FontSize = 16, Height = 44, Padding = new Thickness(14, 11, 14, 8), BorderThickness = new Thickness(0), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    private readonly ListView _list = new() { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 420, IsItemClickEnabled = true };
    private readonly Border _card = new() { Width = 640, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 90, 0, 0), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1) };
    private List<CommandItem> _items = new();

    /// <summary>Builds the results for the text typed so far.</summary>
    public Func<string, List<CommandItem>>? Provider;

    public CommandPalette()
    {
        Visibility = Visibility.Collapsed;
        _card.Background = (Brush)Application.Current.Resources["AcrylicInAppFillColorDefaultBrush"];
        _card.BorderBrush = (Brush)Application.Current.Resources["SurfaceStrokeColorDefaultBrush"];
        var stack = new StackPanel();
        stack.Children.Add(_input);
        stack.Children.Add(new Border { Height = 1, Background = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"] });
        stack.Children.Add(_list);
        _card.Child = stack;
        _card.Tapped += (_, e) => e.Handled = true;

        var scrim = new Grid { Background = new SolidColorBrush(Windows.UI.Color.FromArgb(90, 0, 0, 0)) };
        scrim.Children.Add(_card);
        scrim.Tapped += (_, _) => Hide();
        Content = scrim;

        _input.TextChanged += (_, _) => Rebuild();
        _input.KeyDown += Input_KeyDown;
        _list.ItemClick += (_, e) => { if (e.ClickedItem is ListViewItem li && li.Tag is CommandItem c) Run(c); };
    }

    public bool IsOpen => Visibility == Visibility.Visible;

    public void Show(string placeholder, string initial = "")
    {
        _input.PlaceholderText = placeholder;
        _input.Text = initial;
        Visibility = Visibility.Visible;
        Rebuild();
        _input.Focus(FocusState.Programmatic);
        _input.SelectAll();
    }

    public void Hide() => Visibility = Visibility.Collapsed;

    private void Rebuild()
    {
        _items = Provider?.Invoke(_input.Text) ?? new();
        _list.Items.Clear();
        string? lastKind = null;
        foreach (var c in _items)
        {
            if (c.Kind != lastKind)
            {
                lastKind = c.Kind;
                _list.Items.Add(new ListViewItem
                {
                    IsEnabled = false,
                    MinHeight = 24,
                    Padding = new Thickness(12, 4, 12, 0),
                    Content = new TextBlock { Text = c.Kind.ToUpperInvariant(), FontSize = 11, Opacity = 0.55 }
                });
            }
            var row = new Grid { ColumnSpacing = 10, Height = 38 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = c.Glyph, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center });
            var title = new TextBlock { Text = c.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(title, 1);
            row.Children.Add(title);
            if (c.Subtitle.Length > 0)
            {
                var s = new TextBlock { Text = c.Subtitle, FontSize = 12, Opacity = 0.5, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(s, 2);
                row.Children.Add(s);
            }
            _list.Items.Add(new ListViewItem { Content = row, Tag = c });
        }
        SelectFirst();
    }

    private void SelectFirst()
    {
        for (var i = 0; i < _list.Items.Count; i++)
            if (_list.Items[i] is ListViewItem { Tag: CommandItem }) { _list.SelectedIndex = i; return; }
        _list.SelectedIndex = -1;
    }

    private void Move(int step)
    {
        var i = _list.SelectedIndex;
        for (var n = 0; n < _list.Items.Count; n++)
        {
            i += step;
            if (i < 0 || i >= _list.Items.Count) return;
            if (_list.Items[i] is ListViewItem { Tag: CommandItem }) { _list.SelectedIndex = i; _list.ScrollIntoView(_list.Items[i]); return; }
        }
    }

    private void Input_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case Windows.System.VirtualKey.Down: Move(1); e.Handled = true; break;
            case Windows.System.VirtualKey.Up: Move(-1); e.Handled = true; break;
            case Windows.System.VirtualKey.Escape: Hide(); e.Handled = true; break;
            case Windows.System.VirtualKey.Enter:
                if (_list.SelectedItem is ListViewItem { Tag: CommandItem c }) Run(c);
                e.Handled = true;
                break;
        }
    }

    private void Run(CommandItem c)
    {
        Hide();
        c.Run?.Invoke();
    }
}
