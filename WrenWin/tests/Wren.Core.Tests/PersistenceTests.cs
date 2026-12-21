using System.Text.Json;
using Wren.Core.Models;
using Wren.Core.Persistence;

namespace Wren.Core.Tests;

public class PersistenceTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "mac", name));

    [Fact]
    public void MacSessionDecodesEveryField()
    {
        var session = SessionJson.DeserializeSession(Fixture("session-v3.json"))!;
        Assert.Equal(3, session.Version);
        Assert.False(session.SidebarVisible);
        var personal = session.Spaces[0];
        var pinned = personal.Pinned[0];
        Assert.Equal("https://mail.example.com/inbox", pinned.Url);
        Assert.Equal("Work", pinned.Folder);
        Assert.Equal("https://mail.example.com/", pinned.PinnedUrl);
        Assert.Equal(AppleDateConverter.FromApple(788000000.25), pinned.LastActive);
        var tab = personal.Tabs[0];
        Assert.Equal(420, tab.ScrollY);
        Assert.Equal(1.25, tab.Zoom);
        Assert.Equal(new byte[] { 1, 2, 3 }, tab.InteractionState);
        Assert.Equal("🔥", tab.CustomIcon);
        Assert.Equal("Morning news", tab.CustomTitle);
        Assert.Equal("star.fill", personal.Favorites![0].CustomIcon);
        Assert.Equal("Profile 1", session.Profiles![1].ArcProfile);
    }

    [Fact]
    public void RoundTripKeepsMeaningAndSwiftConventions()
    {
        var original = Fixture("session-v3.json");
        var session = SessionJson.DeserializeSession(original)!;
        var written = SessionJson.Serialize(session);

        // Same document once both are parsed: no field lost, renamed or added.
        Assert.True(JsonEquals(original, written), written);
        // Swift conventions: upper-case UUIDs, numeric dates, nil omitted.
        Assert.Contains("\"6F9619FF-8B86-D011-B42D-00C04FC964FF\"", written, StringComparison.Ordinal);
        Assert.Contains("\"lastActive\":788000000.25", written, StringComparison.Ordinal);
        Assert.DoesNotContain("null", written, StringComparison.Ordinal);
    }

    [Fact]
    public void HistoryAndArchiveRoundTrip()
    {
        foreach (var (name, parse) in new (string, Func<string, string>)[]
                 {
                     ("history.json", j => SessionJson.Serialize(SessionJson.DeserializeHistory(j)!)),
                     ("archive.json", j => SessionJson.Serialize(SessionJson.DeserializeArchive(j)!)),
                 })
        {
            var original = Fixture(name);
            Assert.True(JsonEquals(original, parse(original)), name);
        }
        var archive = SessionJson.DeserializeArchive(Fixture("archive.json"))!;
        Assert.Null(archive[0].Reason);
        Assert.Equal(ClosedReason.Tidied, archive[1].Reason);
    }

    [Fact]
    public void Version1SessionMigratesLikeTheMac()
    {
        var ids = new Queue<Guid>([Guid.Parse("00000000-0000-4000-8000-0000000000F1")]);
        var session = SessionJson.DeserializeSession(Fixture("session-v1.json"))!.Normalized(() => ids.Dequeue());

        Assert.Equal(SessionRecord.CurrentVersion, session.Version);
        // The space with a data store becomes a profile of its own, named after it.
        var school = Assert.Single(session.Profiles!, p => p.Name == "School");
        Assert.Equal(Guid.Parse("D5000000-0000-4000-8000-000000000001"), school.Id);
        Assert.Equal("Default", school.ArcProfile);
        Assert.Equal(school.Id, session.Spaces[0].ProfileId);
        Assert.Null(session.Spaces[0].DataStoreId);
        // A space without one joins the first profile.
        Assert.Equal(session.Profiles![0].Id, session.Spaces[1].ProfileId);
        // Legacy global favorites move to the selected space only.
        Assert.Null(session.Favorites);
        Assert.Null(session.Spaces[0].Favorites);
        Assert.Equal("Mail", Assert.Single(session.Spaces[1].Favorites!).Title);
    }

    [Fact]
    public void EmptySessionBecomesDefaultProfileAndPersonalSpace()
    {
        var session = new SessionRecord { Spaces = [] }.Normalized();
        Assert.Equal("Default", Assert.Single(session.Profiles!).Name);
        var space = Assert.Single(session.Spaces);
        Assert.Equal("Personal", space.Name);
        Assert.Equal("#7C5CFF", space.ColorHex);
        Assert.Equal("sparkles", space.Icon);
        Assert.Equal(space.Id, session.SelectedSpaceId);
    }

    [Fact]
    public void AtomicWritesKeepABackupAndSurviveACorruptFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wren-fs-" + Guid.NewGuid().ToString("N"));
        using var files = new FileStore(dir);
        try
        {
            files.Save("x.json", "[1]");
            files.Save("x.json", "[2]");
            Assert.Equal("[2]", File.ReadAllText(files.PathOf("x.json")));
            Assert.Equal("[1]", File.ReadAllText(files.PathOf("x.json.bak")));
            Assert.False(File.Exists(files.PathOf("x.json.tmp")));

            File.WriteAllText(files.PathOf("x.json"), "{not json");
            var loaded = files.Load("x.json", s => JsonSerializer.Deserialize<int[]>(s));
            Assert.Equal([1], loaded!);
            Assert.True(File.Exists(files.PathOf("x.json.corrupt")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SettingsUseMacKeysAndDefaults()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wren-settings-" + Guid.NewGuid().ToString("N"));
        using var files = new FileStore(dir);
        try
        {
            var settings = Settings.Load(files);
            Assert.Equal(264, settings.SidebarWidth);
            Assert.Equal(10, settings.TabSleepMinutes);
            Assert.Equal(12, settings.ArchiveAfterHours);
            Assert.True(settings.PeekLinksFromPinnedTabs);
            Assert.Equal("google", settings.SearchEngine);

            settings.ArchiveAfterHours = 24 * 7;
            var space = Guid.NewGuid();
            settings.SetCollapsedFolders(space, ["Work", "Admin"]);
            settings.SetSiteZoom("example.com", 1.25);
            settings.SetSiteZoom("plain.com", 1.0);
            settings.Save();

            var json = File.ReadAllText(files.PathOf(FileStore.SettingsFile));
            Assert.Contains("\"archiveAfterHours\": 168", json, StringComparison.Ordinal);
            Assert.Contains("collapsedFolders." + space.ToString("D").ToUpperInvariant(), json, StringComparison.Ordinal);

            var reloaded = Settings.Load(files);
            Assert.Equal(168, reloaded.ArchiveAfterHours);
            Assert.Equal(new HashSet<string> { "Admin", "Work" }, reloaded.CollapsedFolders(space));
            Assert.Equal(1.25, reloaded.SiteZoom("example.com"));
            Assert.Null(reloaded.SiteZoom("plain.com"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static bool JsonEquals(string a, string b) =>
        JsonElement.DeepEquals(JsonDocument.Parse(a).RootElement, JsonDocument.Parse(b).RootElement);
}
