using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
using Wren.App.Shell;
using Wren.Core.State;

namespace Wren.App;

/// <summary>
/// The browser window. Code-behind only sets up the window frame, keyboard shortcuts and the
/// few events XAML cannot bind; everything else goes through <see cref="ShellViewModel"/>.
/// </summary>
public sealed partial class MainWindow : Window
{
    private const int DefaultWidth = 1280, DefaultHeight = 820, MinWidth = 760, MinHeight = 480;
    private SleepScheduler? _sleep;

    public MainWindow()
    {
        InitializeComponent();
        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleDragRegion);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(DefaultWidth * scale), (int)(DefaultHeight * scale)));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(MinWidth * scale);
            presenter.PreferredMinimumHeight = (int)(MinHeight * scale);
        }
        Root.SizeChanged += (_, _) => KeepClearOfCaptionButtons();
        VisibilityChanged += (_, e) => _sleep?.SetVisible(e.Visible);
    }

    public ShellViewModel ViewModel { get; private set; } = null!;

    /// <summary>The grid the engine puts web views in.</summary>
    public Grid WebHost => WebHostGrid;

    public void Attach(ShellViewModel viewModel, SleepScheduler sleep)
    {
        ViewModel = viewModel;
        _sleep = sleep;
        sleep.SetVisible(true);
        viewModel.FocusAddressRequested += FocusAddress;
        AddShortcuts();
        Bindings.Update();
    }

    private void FocusAddress()
    {
        ViewModel.Store.SidebarVisible = true;
        AddressBox.Focus(FocusState.Programmatic);
        AddressBox.SelectAll();
    }

    private void KeepClearOfCaptionButtons()
    {
        var scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        TitleDragRegion.Padding = new Thickness(12, 0, AppWindow.TitleBar.RightInset / scale, 0);
    }

    // ── Keyboard (Mac Command shortcuts map to Ctrl; docs/mac-app-spec.md §3) ──

    private void AddShortcuts()
    {
        Shortcut(VirtualKey.T, VirtualKeyModifiers.Control, ViewModel.NewTabCommand.Execute);
        Shortcut(VirtualKey.T, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, ViewModel.ReopenClosedTabCommand.Execute);
        Shortcut(VirtualKey.N, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, ViewModel.NewPrivateTabCommand.Execute);
        Shortcut(VirtualKey.W, VirtualKeyModifiers.Control, ViewModel.CloseTabCommand.Execute);
        Shortcut(VirtualKey.L, VirtualKeyModifiers.Control, FocusAddress);
        Shortcut(VirtualKey.R, VirtualKeyModifiers.Control, ViewModel.ReloadCommand.Execute);
        Shortcut(VirtualKey.F5, VirtualKeyModifiers.None, ViewModel.ReloadCommand.Execute);
        Shortcut(VirtualKey.S, VirtualKeyModifiers.Control, ViewModel.ToggleSidebarCommand.Execute);
        Shortcut(VirtualKey.D, VirtualKeyModifiers.Control, ViewModel.TogglePinCommand.Execute);
        Shortcut(VirtualKey.Left, VirtualKeyModifiers.Menu, ViewModel.BackCommand.Execute);
        Shortcut(VirtualKey.Right, VirtualKeyModifiers.Menu, ViewModel.ForwardCommand.Execute);
        Shortcut(VirtualKey.Tab, VirtualKeyModifiers.Control, ViewModel.NextTabCommand.Execute);
        Shortcut(VirtualKey.Tab, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, ViewModel.PreviousTabCommand.Execute);
        for (var i = 1; i <= 9; i++)
        {
            var index = (i - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Shortcut(VirtualKey.Number0 + i, VirtualKeyModifiers.Control, () => ViewModel.TabAtIndexCommand.Execute(index));
        }
    }

    private void Shortcut(VirtualKey key, VirtualKeyModifiers modifiers, Action action)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += (_, e) =>
        {
            action();
            e.Handled = true;
        };
        Root.KeyboardAccelerators.Add(accelerator);
    }

    private void Shortcut(VirtualKey key, VirtualKeyModifiers modifiers, Action<object?> execute) =>
        Shortcut(key, modifiers, () => execute(null));

    // ── Events XAML cannot bind ──────────────────────────────────────────────

    private void OnAddressKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            ViewModel.SubmitAddress();
            WebHostGrid.Focus(FocusState.Programmatic);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            ViewModel.IsEditingAddress = false;
            WebHostGrid.Focus(FocusState.Programmatic);
            e.Handled = true;
        }
    }

    private void OnAddressGotFocus(object sender, RoutedEventArgs e) => ViewModel.IsEditingAddress = true;

    private void OnAddressLostFocus(object sender, RoutedEventArgs e) => ViewModel.IsEditingAddress = false;

    private void OnCloseTabClicked(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TabState tab) ViewModel.CloseTab(tab);
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
