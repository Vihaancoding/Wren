using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Wren.App.Engine;
using Wren.App.Shell;
using Wren.Core.Persistence;
using Wren.Core.State;
using Wren.Core.Time;

namespace Wren.App;

/// <summary>Composition root: builds the store, engine and window, and runs start-up in order.</summary>
public partial class App : Application
{
    private MainWindow? _window;
    private FileStore? _files;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        var dataFolder = FileStore.DefaultDirectory;
        _files = new FileStore(dataFolder);
        var settings = Settings.Load(_files);

        var window = new MainWindow();
        var engine = new WebView2Engine(window.WebHost, dataFolder);
        var store = new BrowserStore(engine, SystemClock.Instance, new DispatcherDebouncer(queue), settings, _files);

        // 1. Restore every file (corrupt files fall back to their .bak).
        store.Restore();
        // 2. Archive Today tabs left idle past the limit, before anything wakes.
        store.ArchiveStaleTodayTabs();
        if (store.Spaces.Count > 0 && store.CurrentSpace is { } space && space.AllTabs.FirstOrDefault() is null)
        {
            store.NewTab(null, space);
        }

        var viewModel = new ShellViewModel(store, engine);
        var sleep = new SleepScheduler(new TabSleepManager(store, SystemClock.Instance), queue);
        window.Attach(viewModel, sleep);
        _window = window;
        window.Activate();

        // 3. Start the browser process, then wake the selected tab.
        _ = engine.WarmUpAsync();
        if (store.SelectedTab is { } selected) store.Select(selected);
        else if (store.CurrentSpace?.AllTabs.FirstOrDefault() is { } first) store.Select(first);
        else store.NewTab(null);

        window.Closed += (_, _) =>
        {
            // 4. Write everything before the process ends.
            store.SaveNow(synchronously: true);
            _files?.Dispose();
        };
    }
}
