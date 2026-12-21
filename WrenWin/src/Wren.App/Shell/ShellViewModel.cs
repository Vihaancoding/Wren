using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Wren.App.Engine;
using Wren.Core.Rules;
using Wren.Core.State;

namespace Wren.App.Shell;

/// <summary>
/// The window's view model. Holds no rules of its own: every command calls the store, and the
/// view reads the store's state. It also keeps the engine showing the right views.
/// </summary>
public sealed class ShellViewModel : ObservableObject
{
    private readonly WebView2Engine _engine;
    private SpaceState? _space;
    private TabState? _watchedTab;
    private string _address = "";
    private bool _isEditingAddress;

    public ShellViewModel(BrowserStore store, WebView2Engine engine)
    {
        Store = store;
        _engine = engine;
        NewTabCommand = new RelayCommand(NewTab);
        CloseTabCommand = new RelayCommand(() => Store.CloseSelectedTab());
        ReopenClosedTabCommand = new RelayCommand(() => Store.ReopenClosedTab());
        BackCommand = new RelayCommand(() => With(_engine.GoBack));
        ForwardCommand = new RelayCommand(() => With(_engine.GoForward));
        ReloadOrStopCommand = new RelayCommand(() => With(t => { if (t.IsLoading) _engine.Stop(t); else _engine.Reload(t); }));
        ReloadCommand = new RelayCommand(() => With(_engine.Reload));
        NextTabCommand = new RelayCommand(() => Store.SelectAdjacentTab(1));
        PreviousTabCommand = new RelayCommand(() => Store.SelectAdjacentTab(-1));
        TabAtIndexCommand = new RelayCommand<string>(i => { if (int.TryParse(i, out var n)) Store.SelectTabAtIndex(n); });
        NewPrivateTabCommand = new RelayCommand(() => { Store.NewPrivateTab(); FocusAddressRequested?.Invoke(); });
        TogglePinCommand = new RelayCommand(() => { if (Store.SelectedTab is { IsPrivate: false } t) Store.TogglePin(t); });
        TidyCommand = new RelayCommand(() => { if (Store.CurrentSpace is { } s) Store.TidyAndReport(s); });
        ToggleSidebarCommand = new RelayCommand(() => Store.SidebarVisible = !Store.SidebarVisible);

        Store.PropertyChanged += OnStoreChanged;
        _engine.PageLoaded += (tab, url, title) =>
        {
            Store.RecordHistory(url, title, tab);
            Store.PinnedTabRedirected(tab, url);
            Store.ScheduleSave();
        };
        _engine.NewWindowRequested += (opener, url) => Store.OpenInNewTab(url, opener, select: true);
        _engine.ProfileResolver = tab => Store.SpaceContaining(tab) is { } s ? Store.ProfileFor(s) : Store.Profiles[0];
        Refresh();
    }

    public BrowserStore Store { get; }

    /// <summary>Raised when the address box should take focus (new tab, Ctrl+L).</summary>
    public event Action? FocusAddressRequested;

    public RelayCommand NewTabCommand { get; }
    public RelayCommand CloseTabCommand { get; }
    public RelayCommand ReopenClosedTabCommand { get; }
    public RelayCommand BackCommand { get; }
    public RelayCommand ForwardCommand { get; }
    public RelayCommand ReloadOrStopCommand { get; }
    public RelayCommand ReloadCommand { get; }
    public RelayCommand NextTabCommand { get; }
    public RelayCommand PreviousTabCommand { get; }
    public RelayCommand<string> TabAtIndexCommand { get; }
    public RelayCommand NewPrivateTabCommand { get; }
    public RelayCommand TogglePinCommand { get; }
    public RelayCommand TidyCommand { get; }
    public RelayCommand ToggleSidebarCommand { get; }

    public SpaceState? Space { get => _space; private set => SetProperty(ref _space, value); }
    public ObservableCollection<TabState>? PinnedTabs => Space?.PinnedTabs;
    public ObservableCollection<TabState>? Tabs => Space?.Tabs;
    public ObservableCollection<TabState>? PrivateTabs => Space?.PrivateTabs;
    public string SpaceName => Space?.Name ?? "";

    public TabState? SelectedTab => Store.SelectedTab;

    /// <summary>The list selections: each list shows the selected tab only if it holds it.</summary>
    public TabState? SelectedPinned { get => Pick(PinnedTabs); set => SelectFromList(value); }
    public TabState? SelectedToday { get => Pick(Tabs); set => SelectFromList(value); }
    public TabState? SelectedPrivate { get => Pick(PrivateTabs); set => SelectFromList(value); }

    public string Address
    {
        get => _address;
        set => SetProperty(ref _address, value);
    }

    public bool IsEditingAddress
    {
        get => _isEditingAddress;
        set { if (SetProperty(ref _isEditingAddress, value) && !value) Address = DisplayAddress(SelectedTab); }
    }

    public bool CanGoBack => SelectedTab?.CanGoBack ?? false;
    public bool CanGoForward => SelectedTab?.CanGoForward ?? false;
    public bool IsLoading => SelectedTab?.IsLoading ?? false;
    public string ReloadGlyph => IsLoading ? "\uE711" : "\uE72C"; // Cancel / Refresh
    public bool ShowStartPage => SelectedTab is null || SelectedTab.Url is null;
    public string PageTitle => SelectedTab?.DisplayTitle ?? "Wren";
    public bool HasPrivateTabs => PrivateTabs is { Count: > 0 };
    public string? TidyFeedback => Store.TidyFeedback;

    /// <summary>Enter in the address box: a URL loads, anything else searches.</summary>
    public void SubmitAddress()
    {
        var text = Address.Trim();
        if (text.Length == 0) return;
        var url = AddressInput.Destination(text, SearchEngines.Parse(Store.Settings.SearchEngine));
        Store.Open(url, inNewTab: false);
        IsEditingAddress = false;
        Address = url;
    }

    public void CloseTab(TabState tab) => Store.CloseTab(tab);

    public void Select(TabState tab) => Store.Select(tab);

    private void NewTab()
    {
        Store.NewTab(null);
        FocusAddressRequested?.Invoke();
    }

    private void With(Action<TabState> action)
    {
        if (SelectedTab is { IsAwake: true } tab) action(tab);
    }

    private TabState? Pick(ObservableCollection<TabState>? list) =>
        SelectedTab is { } t && list is not null && list.Contains(t) ? t : null;

    private void SelectFromList(TabState? tab)
    {
        if (tab is not null && !ReferenceEquals(tab, SelectedTab)) Store.Select(tab);
    }

    private void OnStoreChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(BrowserStore.SelectedTab):
            case nameof(BrowserStore.SelectedSpaceId):
            case nameof(BrowserStore.CurrentSpace):
            case nameof(BrowserStore.SplitTabId):
            case nameof(BrowserStore.SplitTab):
                Refresh();
                break;
            case nameof(BrowserStore.TidyFeedback):
                OnPropertyChanged(nameof(TidyFeedback));
                break;
            default:
                break;
        }
    }

    /// <summary>Re-reads the selection after any change and points the engine at it.</summary>
    public void Refresh()
    {
        if (!ReferenceEquals(Space, Store.CurrentSpace))
        {
            if (Space is { } old)
            {
                old.PrivateTabs.CollectionChanged -= OnPrivateTabsChanged;
                old.PropertyChanged -= OnSpaceChanged;
            }
            Space = Store.CurrentSpace;
            if (Space is { } now)
            {
                now.PrivateTabs.CollectionChanged += OnPrivateTabsChanged;
                now.PropertyChanged += OnSpaceChanged;
            }
            OnPropertyChanged(nameof(PinnedTabs));
            OnPropertyChanged(nameof(Tabs));
            OnPropertyChanged(nameof(PrivateTabs));
            OnPropertyChanged(nameof(SpaceName));
            OnPropertyChanged(nameof(HasPrivateTabs));
        }
        if (!ReferenceEquals(_watchedTab, SelectedTab))
        {
            if (_watchedTab is { } old) old.PropertyChanged -= OnTabChanged;
            _watchedTab = SelectedTab;
            if (_watchedTab is { } now) now.PropertyChanged += OnTabChanged;
        }
        _engine.Show(SelectedTab, Store.SplitTab);
        if (!IsEditingAddress) Address = DisplayAddress(SelectedTab);
        OnPropertyChanged(nameof(SelectedTab));
        OnPropertyChanged(nameof(SelectedPinned));
        OnPropertyChanged(nameof(SelectedToday));
        OnPropertyChanged(nameof(SelectedPrivate));
        RaiseTabFacts();
    }

    private void OnSpaceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SpaceState.SelectedTabId) or nameof(SpaceState.SelectedTab)) Refresh();
        else if (e.PropertyName is nameof(SpaceState.Name)) OnPropertyChanged(nameof(SpaceName));
    }

    private void OnPrivateTabsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        OnPropertyChanged(nameof(HasPrivateTabs));

    private void OnTabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TabState.IsAwake)) _engine.Show(SelectedTab, Store.SplitTab);
        if (e.PropertyName is nameof(TabState.Url) && !IsEditingAddress) Address = DisplayAddress(SelectedTab);
        RaiseTabFacts();
    }

    private void RaiseTabFacts()
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        OnPropertyChanged(nameof(IsLoading));
        OnPropertyChanged(nameof(ReloadGlyph));
        OnPropertyChanged(nameof(ShowStartPage));
        OnPropertyChanged(nameof(PageTitle));
    }

    private static string DisplayAddress(TabState? tab) => tab?.Url ?? "";
}
