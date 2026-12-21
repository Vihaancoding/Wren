namespace Wren.Core.Persistence;

/// <summary>
/// Wren's data folder: the same file names as the Mac app (Support/Persistence.swift:5-9,
/// spec §4.6). Every write goes to a temporary file first and then replaces the real file,
/// so a crash mid-write never leaves a half-written file. Writes run one at a time, in order.
/// </summary>
public sealed class FileStore : IDisposable
{
    public const string SessionFile = "session.json";
    public const string HistoryFile = "history.json";
    public const string BookmarksFile = "bookmarks.json";
    public const string ArchiveFile = "archive.json";
    public const string SettingsFile = "settings.json";

    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public FileStore(string directory)
    {
        Directory = directory;
        System.IO.Directory.CreateDirectory(directory);
    }

    /// <summary>%LocalAppData%\Wren on Windows; ~/.local/share/Wren elsewhere (tests, tools).</summary>
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wren");

    public string Directory { get; }

    public void Dispose() => _writeGate.Dispose();

    public string PathOf(string name) => Path.Combine(Directory, name);

    /// <summary>True when any of the main files exists, so this is not a brand-new install (Persistence.swift:24-29).</summary>
    public bool HasSavedData =>
        new[] { SessionFile, HistoryFile, BookmarksFile, ArchiveFile }.Any(n => File.Exists(PathOf(n)));

    /// <summary>
    /// Reads a file, or null when it is missing or cannot be parsed. A file that fails to parse
    /// is kept as "name.corrupt" so the next save cannot overwrite the user's only copy, and the
    /// last good copy ("name.bak") is tried instead.
    /// </summary>
    public T? Load<T>(string name, Func<string, T?> parse) where T : class
    {
        var path = PathOf(name);
        var value = TryParse(path, parse, out var failed);
        if (value is not null) return value;
        if (failed)
        {
            try { File.Copy(path, path + ".corrupt", overwrite: true); } catch (IOException) { }
        }
        return TryParse(path + ".bak", parse, out _);
    }

    private static T? TryParse<T>(string path, Func<string, T?> parse, out bool failed) where T : class
    {
        failed = false;
        if (!File.Exists(path)) return null;
        try
        {
            return parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or FormatException or UnauthorizedAccessException)
        {
            failed = true;
            return null;
        }
    }

    public void Save(string name, string contents)
    {
        _writeGate.Wait();
        try { WriteAtomically(PathOf(name), contents); }
        finally { _writeGate.Release(); }
    }

    public async Task SaveAsync(string name, string contents)
    {
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try { WriteAtomically(PathOf(name), contents); }
        finally { _writeGate.Release(); }
    }

    private static void WriteAtomically(string path, string contents)
    {
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(contents);
        }
        if (File.Exists(path))
        {
            // Keeps the previous version as .bak in the same step.
            File.Replace(temp, path, path + ".bak", ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(temp, path);
        }
    }
}
