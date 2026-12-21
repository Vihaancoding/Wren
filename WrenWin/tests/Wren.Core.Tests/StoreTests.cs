using Wren.Core.Models;
using Wren.Core.Persistence;
using Wren.Core.State;

namespace Wren.Core.Tests;

public class TabLifecycleTests
{
    [Fact]
    public void NewTabsGoOnTopAndAreSelectedAndAwake()
    {
        using var h = Harness.Fresh();
        var a = h.Open("A");
        var b = h.Open("B");
        Assert.Equal([b, a], h.Space.Tabs);
        Assert.Same(b, h.Store.SelectedTab);
        Assert.True(b.IsAwake);
        Assert.Contains("snapshot:A", h.Engine.Calls);
    }

    [Fact]
    public void ClosingSelectsTheTabNowAtTheSameIndexAndArchivesIt()
    {
        using var h = Harness.Fresh();
        var c = h.Open("C"); var b = h.Open("B"); var a = h.Open("A"); // order: A, B, C
        h.Store.Select(b);
        h.Store.CloseTab(b);
        Assert.Same(c, h.Store.SelectedTab);
        Assert.False(b.IsAwake);
        var archived = Assert.Single(h.Store.ArchivedTabs);
        Assert.Equal(ClosedReason.Closed, archived.Reason);
        Assert.Equal(b.Id, archived.TabId);
        _ = a;
    }

    [Fact]
    public void ReopenRestoresPositionAndRemovesTheArchiveEntry()
    {
        using var h = Harness.Fresh();
        h.Open("C"); var b = h.Open("B"); h.Open("A");
        h.Store.CloseTab(b);
        h.Store.ReopenClosedTab();
        Assert.Equal("B", h.Space.Tabs[1].Title);
        Assert.Equal(b.Id, h.Space.Tabs[1].Id);
        Assert.Empty(h.Store.ArchivedTabs);
        Assert.Same(h.Space.Tabs[1], h.Store.SelectedTab);
    }

    [Fact]
    public void ReopenStackKeepsTheLast50()
    {
        using var h = Harness.Fresh();
        for (var i = 0; i < 60; i++) h.Store.CloseTab(h.Open($"T{i}"));
        Assert.Equal(50, h.Store.ClosedTabs.Count);
        Assert.Equal("T10", h.Store.ClosedTabs[0].Record.Title);
    }

    [Fact]
    public void CtrlWUnloadsAPinnedTabAndSendsItHome()
    {
        using var h = Harness.Fresh();
        var mail = h.Open("Mail", "https://mail.example/");
        h.Store.TogglePin(mail);
        h.Store.Load("https://mail.example/thread/1", mail);
        Assert.True(mail.HasLeftPinnedUrl);
        h.Store.CloseSelectedTab();
        Assert.Contains(mail, h.Space.PinnedTabs);
        Assert.False(mail.IsAwake);
        Assert.Equal("https://mail.example/", mail.Url);
        Assert.Empty(h.Store.ArchivedTabs);
    }

    [Fact]
    public void BlankAndPrivateTabsAreNeverArchived()
    {
        using var h = Harness.Fresh();
        var blank = h.Store.NewTab(null)!;
        h.Store.CloseTab(blank);
        var priv = h.Store.NewPrivateTab("https://secret.example/")!;
        h.Store.CloseTab(priv);
        Assert.Empty(h.Store.ArchivedTabs);
        Assert.Single(h.Store.ClosedTabs); // the blank tab can still be reopened; the private one cannot
        Assert.Equal(1, h.Engine.PrivateReleases);
    }

    [Fact]
    public void PrivateTabsAreNeverSavedOrSelectedInTheRecord()
    {
        using var h = Harness.Fresh();
        h.Open("Public");
        var priv = h.Store.NewPrivateTab("https://secret.example/")!;
        Assert.Same(priv, h.Store.SelectedTab);
        var record = h.Store.SessionRecord();
        Assert.Null(record.Spaces[0].SelectedTabId);
        Assert.DoesNotContain(record.Spaces[0].Tabs, t => t.Url == "https://secret.example/");
        h.Store.RecordHistory("https://secret.example/", "Secret", priv);
        Assert.Empty(h.Store.AllHistory);
    }

    [Fact]
    public void ClearArchivesEveryTodayTabWithReasonCleared()
    {
        using var h = Harness.Fresh();
        h.Open("A"); h.Open("B");
        h.Store.ClearUnpinnedTabs(h.Space);
        Assert.Empty(h.Space.Tabs);
        Assert.All(h.Store.ArchivedTabs, a => Assert.Equal(ClosedReason.Cleared, a.Reason));
        Assert.Equal(2, h.Store.ArchivedTabs.Count);
        Assert.Null(h.Store.SelectedTab);
    }

    [Fact]
    public void ClosingTheSameTabTwiceKeepsOneArchiveEntry()
    {
        using var h = Harness.Fresh();
        var a = h.Open("A");
        h.Store.CloseTab(a);
        h.Store.ReopenClosedTab();
        h.Store.CloseTab(h.Space.Tabs[0]);
        Assert.Single(h.Store.ArchivedTabs);
    }

    [Fact]
    public void Ctrl9SelectsTheLastTab()
    {
        using var h = Harness.Fresh();
        for (var i = 0; i < 12; i++) h.Open($"T{i}");
        h.Store.SelectTabAtIndex(8);
        Assert.Same(h.Space.Tabs[^1], h.Store.SelectedTab);
        h.Store.SelectTabAtIndex(0);
        Assert.Same(h.Space.Tabs[0], h.Store.SelectedTab);
        h.Store.SelectAdjacentTab(-1);
        Assert.Same(h.Space.Tabs[^1], h.Store.SelectedTab);
    }
}

public class PinningAndMovingTests
{
    [Fact]
    public void PinAppendsAndUnpinGoesToTopOfToday()
    {
        using var h = Harness.Fresh();
        var a = h.Open("A", "https://a.example/");
        h.Open("B");
        h.Store.TogglePin(a);
        Assert.Equal([a], h.Space.PinnedTabs);
        Assert.Equal("https://a.example/", a.PinnedUrl);
        h.Store.SetFolder(a, "Work");
        h.Store.TogglePin(a);
        Assert.Same(a, h.Space.Tabs[0]);
        Assert.Null(a.PinnedUrl);
        Assert.Null(a.Folder);
    }

    [Fact]
    public void DroppingBeforeAPinnedTabTakesItsFolder()
    {
        using var h = Harness.Fresh();
        var anchor = h.Open("Anchor");
        h.Store.TogglePin(anchor);
        h.Store.SetFolder(anchor, "Work");
        var moving = h.Open("Moving");
        h.Store.MoveTab(moving, h.Space, pinned: true, before: anchor);
        Assert.Equal([moving, anchor], h.Space.PinnedTabs);
        Assert.Equal("Work", moving.Folder);
        Assert.Equal(moving.Url, moving.PinnedUrl);
    }

    [Fact]
    public void MovingToAnotherProfilesSpaceUnloadsTheTab()
    {
        using var h = Harness.Fresh();
        var work = h.Store.AddProfile("Work");
        var other = h.Store.AddSpace("Work", "#2EB8E6", "leaf.fill", work);
        h.Store.SelectSpace(h.Store.Spaces[0]);
        var tab = h.Open("Doc");
        h.Store.MoveTab(tab, other);
        Assert.Contains(tab, other.Tabs);
        Assert.False(tab.IsAwake);
        Assert.Null(h.Store.Spaces[0].SelectedTabId);
    }

    [Fact]
    public void MovingWithinTheSameProfileKeepsTheTabAwake()
    {
        using var h = Harness.Fresh();
        var other = h.Store.AddSpace("Two", "#FF5C8A", "leaf.fill", h.Store.Profiles[0]);
        h.Store.SelectSpace(h.Store.Spaces[0]);
        var tab = h.Open("Doc");
        h.Store.MoveTab(tab, other);
        Assert.True(tab.IsAwake);
    }

    [Fact]
    public void PinnedTabAdoptsServerRedirectAsItsPinnedUrl()
    {
        using var h = Harness.Fresh();
        var app = h.Open("App", "https://app.example/");
        h.Store.TogglePin(app);
        h.Store.ResetPinnedTab(app);
        h.Store.PinnedTabRedirected(app, "https://app.example/home");
        Assert.Equal("https://app.example/home", app.PinnedUrl);
    }
}

public class FavoritesTests
{
    [Fact]
    public void AddToFavoritesIgnoresDuplicatesButADropMovesThem()
    {
        using var h = Harness.Fresh();
        var a = h.Open("A", "https://a.example/");
        var b = h.Open("B", "https://b.example/");
        h.Store.AddToFavorites(a);
        h.Store.AddToFavorites(b);
        h.Store.AddToFavorites(a);
        Assert.Equal(["A", "B"], h.Space.Favorites.Select(f => f.Title));
        h.Store.AddToFavorites(b, index: 0);
        Assert.Equal(["B", "A"], h.Space.Favorites.Select(f => f.Title));
    }

    [Fact]
    public void ClickingAFavoriteNavigatesTheCurrentTab()
    {
        using var h = Harness.Fresh();
        var tab = h.Open("A", "https://a.example/");
        var fav = new Bookmark { Title = "Docs", Url = "https://docs.example/" };
        h.Store.AddFavorite(fav, null);
        h.Store.OpenFavorite(fav);
        Assert.Single(h.Space.Tabs);
        Assert.Equal("https://docs.example/", tab.Url);
        Assert.True(h.Store.IsFavoriteActive(fav));
    }

    [Fact]
    public void FavoriteInEmptySpaceOpensATabWithItsIcon()
    {
        using var h = Harness.Fresh();
        var fav = new Bookmark { Title = "Docs", Url = "https://docs.example/", CustomIcon = "🎧" };
        h.Store.AddFavorite(fav, null);
        h.Store.OpenFavorite(fav);
        Assert.Equal("🎧", Assert.Single(h.Space.Tabs).CustomIcon);
    }

    [Fact]
    public void MovingAFavoriteIntoASpaceThatHasItKeepsTheTargets()
    {
        using var h = Harness.Fresh();
        var two = h.Store.AddSpace("Two", "#FF5C8A", "leaf.fill", h.Store.Profiles[0]);
        var mine = new Bookmark { Title = "Mine", Url = "https://x.example/" };
        var theirs = new Bookmark { Title = "Theirs", Url = "https://x.example/" };
        h.Store.AddFavorite(mine, null, h.Store.Spaces[0]);
        h.Store.AddFavorite(theirs, null, two);
        h.Store.MoveFavorite(mine, null, two);
        Assert.Empty(h.Store.Spaces[0].Favorites);
        Assert.Equal("Theirs", Assert.Single(two.Favorites).Title);
    }

    [Fact]
    public void CustomIconAlsoUpdatesMatchingFavorites()
    {
        using var h = Harness.Fresh();
        var tab = h.Open("A", "https://a.example/");
        h.Store.AddToFavorites(tab);
        h.Store.SetCustomIcon(tab, "star.fill", "#F5C542");
        Assert.Equal("star.fill", h.Space.Favorites[0].CustomIcon);
        Assert.Equal("#F5C542", h.Space.Favorites[0].CustomIconColor);
        h.Store.SetCustomIcon(tab, "🔥", "#F5C542");
        Assert.Null(tab.CustomIconColor); // a tint only applies to symbols
    }
}

public class HistoryTests
{
    [Fact]
    public void RevisitWithin60SecondsOnlyUpdatesTheTitle()
    {
        using var h = Harness.Fresh();
        var tab = h.Open("A");
        h.Store.RecordHistory("https://a.example/", "Loading", tab);
        h.Clock.Advance(TimeSpan.FromSeconds(30));
        h.Store.RecordHistory("https://a.example/", "Final", tab);
        Assert.Equal("Final", Assert.Single(h.Store.AllHistory).Title);
        h.Clock.Advance(TimeSpan.FromSeconds(31));
        h.Store.RecordHistory("https://a.example/", "Final", tab);
        Assert.Equal(2, h.Store.AllHistory.Count);
    }

    [Fact]
    public void HistoryIsCappedAt20000()
    {
        using var h = Harness.Fresh();
        var tab = h.Open("A");
        var profile = h.Store.Profiles[0].Id;
        h.Store.MergeHistory(Enumerable.Range(0, 20_005).Select(i => new HistoryEntry
        {
            Url = $"https://e{i}.example/", Title = "", Date = Harness.Start.AddSeconds(i), ProfileId = profile,
        }));
        Assert.Equal(BrowserStore.HistoryLimit, h.Store.AllHistory.Count);
        Assert.Equal("https://e5.example/", h.Store.AllHistory[0].Url);
        _ = tab;
    }

    [Fact]
    public void MergeSkipsEntriesWithTheSameProfileUrlAndSecond()
    {
        using var h = Harness.Fresh();
        var p = h.Store.Profiles[0].Id;
        var e = new HistoryEntry { Url = "https://a.example/", Date = Harness.Start.AddMilliseconds(100), ProfileId = p };
        Assert.Equal(1, h.Store.MergeHistory([e]));
        Assert.Equal(0, h.Store.MergeHistory([new HistoryEntry { Url = e.Url, Date = Harness.Start.AddMilliseconds(900), ProfileId = p }]));
    }

    [Fact]
    public void ClearHistoryOnlyTouchesTheCurrentProfile()
    {
        using var h = Harness.Fresh();
        var work = h.Store.AddProfile("Work");
        h.Store.MergeHistory([
            new HistoryEntry { Url = "https://a.example/", Date = Harness.Start, ProfileId = h.Store.Profiles[0].Id },
            new HistoryEntry { Url = "https://b.example/", Date = Harness.Start, ProfileId = work.Id },
        ]);
        h.Store.ClearHistory();
        Assert.Equal(work.Id, Assert.Single(h.Store.AllHistory).ProfileId);
    }
}

public class ArchiveSleepAndTidyTests
{
    [Fact]
    public void StaleTodayTabsAreArchivedButNotTheVisibleOneOrDownloads()
    {
        using var h = Harness.Fresh();
        var old = h.Open("Old");
        var downloading = h.Open("Downloading");
        var visible = h.Open("Visible");
        h.Clock.Advance(TimeSpan.FromHours(13));
        downloading.ActiveDownloads = 1;
        Assert.Same(visible, h.Store.SelectedTab);
        Assert.Equal(1, h.Store.ArchiveStaleTodayTabs());
        Assert.DoesNotContain(old, h.Space.Tabs);
        Assert.Equal(ClosedReason.Inactive, Assert.Single(h.Store.ArchivedTabs).Reason);
    }

    [Fact]
    public void ArchiveNeverWhenSetToZeroAndPinnedTabsAreExempt()
    {
        using var h = Harness.Fresh();
        var pinned = h.Open("Pinned");
        h.Store.TogglePin(pinned);
        h.Open("Today"); h.Open("Visible");
        h.Clock.Advance(TimeSpan.FromDays(40));
        h.Store.Settings.ArchiveAfterHours = 0;
        Assert.Equal(0, h.Store.ArchiveStaleTodayTabs());
        h.Store.Settings.ArchiveAfterHours = 12;
        Assert.Equal(1, h.Store.ArchiveStaleTodayTabs());
        Assert.Contains(pinned, h.Space.PinnedTabs);
    }

    [Fact]
    public void ArchiveKeepsTheNewest2000()
    {
        using var h = Harness.Fresh();
        var tab = h.Open("A");
        for (var i = 0; i < 2005; i++)
        {
            var t = new TabState(Guid.NewGuid(), $"https://e{i}.example/", $"E{i}", h.Clock.Now);
            h.Store.RecordClosed(t, h.Space, ClosedReason.Closed);
        }
        Assert.Equal(BrowserStore.ArchiveLimit, h.Store.ArchivedTabs.Count);
        Assert.Equal("E5", h.Store.ArchivedTabs[0].Title);
        _ = tab;
    }

    [Fact]
    public async Task SweepSleepsOnlyIdleBackgroundTabsThatAreFree()
    {
        using var h = Harness.Fresh();
        h.Store.Settings.ArchiveAfterHours = 0;
        var idle = h.Open("Idle");
        var busy = h.Open("Busy");
        var priv = h.Store.NewPrivateTab("https://p.example/", select: false)!;
        var visible = h.Open("Visible");
        h.Engine.Busy.Add(busy.Id);
        var manager = new TabSleepManager(h.Store, h.Clock);
        Assert.Equal(TimeSpan.FromSeconds(60), manager.SweepInterval);

        h.Clock.Advance(TimeSpan.FromMinutes(9));
        Assert.Equal(0, await manager.SweepAsync());
        h.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(1, await manager.SweepAsync());

        Assert.False(idle.IsAwake);
        Assert.Equal(120, idle.ScrollY);
        Assert.Equal(new byte[] { 1, 2, 3 }, idle.SavedInteractionState);
        Assert.True(busy.IsAwake && priv.IsAwake && visible.IsAwake);
    }

    [Fact]
    public async Task WakingRestoresSavedStateInsteadOfReloading()
    {
        using var h = Harness.Fresh();
        var idle = h.Open("Idle");
        h.Open("Other");
        h.Clock.Advance(TimeSpan.FromMinutes(11));
        await new TabSleepManager(h.Store, h.Clock).SweepAsync();
        h.Store.Select(idle);
        var wake = h.Engine.LastWake[idle.Id];
        Assert.Equal(new byte[] { 1, 2, 3 }, wake.RestoreState);
        Assert.Null(wake.LoadUrl);
        Assert.Null(idle.SavedInteractionState);
    }

    [Fact]
    public void SweepIntervalFollowsTheSetting()
    {
        using var h = Harness.Fresh();
        var manager = new TabSleepManager(h.Store, h.Clock);
        h.Store.Settings.TabSleepMinutes = 1;
        Assert.Equal(TimeSpan.FromSeconds(15), manager.SweepInterval);
        h.Store.Settings.TabSleepMinutes = 0;
        Assert.Null(manager.SleepAfter);
    }

    [Fact]
    public void TidyArchivesDuplicatesThenGroupsBySite()
    {
        using var h = Harness.Fresh();
        var dup = h.Open("x1 again", "https://x.example/1#section");
        var yb = h.Open("yb", "https://y.example/b");
        var x1 = h.Open("x1", "https://x.example/1");
        var ya = h.Open("ya", "https://y.example/a");
        // Order: ya (selected), x1, yb, dup. The first copy of a page is kept.
        var result = h.Store.TidyTabs(h.Space);

        Assert.Equal(new TidyResult(1, true), result);
        Assert.Equal("Archived 1 duplicate, grouped by site", result.Message);
        Assert.Equal([ya, yb, x1], h.Space.Tabs);
        Assert.Equal(ClosedReason.Tidied, Assert.Single(h.Store.ArchivedTabs).Reason);
        Assert.Equal(dup.Id, h.Store.ArchivedTabs[0].TabId);
    }

    [Fact]
    public void TidyKeepsTheSelectedCopyAndNeverTheSplitPartner()
    {
        using var h = Harness.Fresh();
        var later = h.Open("later", "https://x.example/1");
        var split = h.Open("split", "https://x.example/1");
        var first = h.Open("first", "https://x.example/1");
        h.Store.Select(later);
        h.Store.OpenSplit(split);
        // Order: first, split, later(selected).
        var result = h.Store.TidyTabs(h.Space);

        Assert.Equal("Archived 1 duplicate tab", result.Message);
        Assert.Equal([split, later], h.Space.Tabs);
        Assert.Equal(first.Id, h.Store.ArchivedTabs[0].TabId);
    }

    [Fact]
    public void TidyOnATidySpaceSaysSo()
    {
        using var h = Harness.Fresh();
        h.Open("a", "https://a.example/");
        Assert.Equal("Already tidy", h.Store.TidyTabs(h.Space).Message);
    }
}

public class SpacesAndProfilesTests
{
    [Fact]
    public void NewSpacesGetDistinctIconsAndPaletteColours()
    {
        using var h = Harness.Fresh();
        Assert.Equal("leaf.fill", h.Store.NextSpaceIcon());
        Assert.Equal("#FF5C8A", h.Store.NextSpaceColor());
        var s = h.Store.AddSpace("Two", h.Store.NextSpaceColor(), h.Store.NextSpaceIcon(), h.Store.Profiles[0]);
        Assert.Same(s, h.Store.CurrentSpace);
        Assert.Equal("flame.fill", h.Store.NextSpaceIcon());
    }

    [Fact]
    public void DeleteSpaceNeedsTwoAndSelectsThePreviousOne()
    {
        using var h = Harness.Fresh();
        var first = h.Space;
        h.Store.DeleteSpace(first);
        Assert.Single(h.Store.Spaces);
        var second = h.Store.AddSpace("Two", "#FF5C8A", "leaf.fill", h.Store.Profiles[0]);
        var tab = h.Open("T");
        h.Store.DeleteSpace(second);
        Assert.Same(first, h.Store.CurrentSpace);
        Assert.False(tab.IsAwake);
        Assert.Empty(h.Store.ArchivedTabs); // deleted spaces' tabs are not archived
    }

    [Fact]
    public async Task ProfilesInUseCannotBeDeletedAndDeletionWipesData()
    {
        using var h = Harness.Fresh(withFiles: true);
        var main = h.Store.Profiles[0];
        Assert.False(h.Store.CanDeleteProfile(main));
        var spare = h.Store.AddProfile("  ");
        Assert.Equal("Profile 2", spare.Name);
        await h.Store.DeleteProfileAsync(spare, TimeSpan.Zero);
        Assert.Single(h.Store.Profiles);
        Assert.Equal([spare.Id], h.Engine.DeletedProfiles);
    }

    [Fact]
    public void ChangingASpacesProfileUnloadsItsTabsAndWakesTheSelectedOne()
    {
        using var h = Harness.Fresh();
        var a = h.Open("A");
        var b = h.Open("B");
        var work = h.Store.AddProfile("Work");
        h.Engine.Calls.Clear();
        h.Store.SetProfile(work, h.Space);
        Assert.False(a.IsAwake);
        Assert.True(b.IsAwake);
        Assert.Contains("attach:B:Work", h.Engine.Calls);
    }

    [Fact]
    public void GenericLegacyIconsAreReplaced()
    {
        using var h = new Harness();
        h.Store.Apply(new SessionRecord
        {
            Spaces = [new SpaceRecord { Id = Guid.NewGuid(), Name = "Old", ColorHex = "#7C5CFF", Icon = "person.fill" }],
        });
        h.Store.EnsureDistinctSpaceIcons();
        Assert.Equal("sparkles", h.Store.Spaces[0].Icon);
    }
}

public class SaveRestoreTests
{
    [Fact]
    public void SaveIsDebouncedOneSecondAndRestoresIdentically()
    {
        using var h = Harness.Fresh(withFiles: true);
        var tab = h.Open("Doc", "https://doc.example/");
        h.Store.TogglePin(tab);
        h.Store.AddToFavorites(tab);
        Assert.True(h.Clock.HasPending);
        Assert.False(File.Exists(h.Files!.PathOf(FileStore.SessionFile)));
        h.Store.SaveNow();

        var again = new BrowserStore(new FakeEngine(), h.Clock, h.Clock, Settings.InMemory(), h.Files);
        again.Restore();
        Assert.False(again.IsNewInstall);
        var space = Assert.Single(again.Spaces);
        Assert.Equal("Doc", Assert.Single(space.PinnedTabs).Title);
        Assert.Equal("https://doc.example/", space.PinnedTabs[0].PinnedUrl);
        Assert.Single(space.Favorites);
        Assert.Equal(tab.Id, space.SelectedTabId);
    }

    [Fact]
    public void FreshInstallIsDetected()
    {
        using var h = Harness.Fresh(withFiles: true);
        Assert.True(h.Store.IsNewInstall);
        Assert.Equal("Personal", h.Space.Name);
        Assert.Equal("Default", h.Store.Profiles[0].Name);
    }

    [Fact]
    public void ManualSchedulerRunsTheSaveAfterOneSecond()
    {
        using var h = Harness.Fresh(withFiles: true);
        h.Open("A");
        h.Clock.Advance(TimeSpan.FromMilliseconds(900));
        Assert.True(h.Clock.HasPending);
        h.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.False(h.Clock.HasPending);
    }
}
