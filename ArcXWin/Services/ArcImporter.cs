using System.Text.Json;
using System.Text.Json.Nodes;
using ArcXWin.Models;

namespace ArcXWin.Services;

public sealed record ParsedArcTab(string Title, string Url, string? Folder = null);
public sealed record ParsedArcSpace(string Id, string Name, string? ColorHex, string? Icon, List<ParsedArcTab> Pinned, List<ParsedArcTab> Unpinned);

public sealed class ParsedArcSidebar
{
    public List<ParsedArcSpace> Spaces { get; } = new();
    public List<ParsedArcTab> Favorites { get; } = new();
    public Dictionary<string, int> Skipped { get; } = new();
    public List<string> Warnings { get; } = new();
}

/// <summary>
/// Defensive port of the macOS ArcSidebarParser for Arc's StorableSidebar.json. The format is
/// undocumented and changes between versions, so every field is optional and unknown item kinds
/// are counted as skipped instead of failing the import.
/// </summary>
public sealed class ArcSidebarParser
{
    private readonly Dictionary<string, JsonObject> _items = new();
    private readonly HashSet<string> _visited = new();
    private readonly ParsedArcSidebar _result = new();

    /// <summary>Where Arc for Windows keeps the file (a Store-package path), or null.</summary>
    public static string? FindSidebarFile()
    {
        var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
        if (!Directory.Exists(packages)) return null;
        foreach (var dir in Directory.EnumerateDirectories(packages, "TheBrowserCompany.Arc_*"))
        {
            var f = Path.Combine(dir, "LocalCache", "Local", "Arc", "StorableSidebar.json");
            if (File.Exists(f)) return f;
        }
        return null;
    }

    public static ParsedArcSidebar Parse(string path)
    {
        JsonNode? node;
        try { node = JsonNode.Parse(File.ReadAllText(path)); }
        catch (JsonException e) { throw new InvalidDataException("StorableSidebar.json isn't valid JSON (" + e.Message + ")."); }
        if (node is not JsonObject root) throw new InvalidDataException("StorableSidebar.json has an unexpected top-level structure.");
        var p = new ArcSidebarParser();
        p.Run(root);
        return p._result;
    }

    private void Run(JsonObject root)
    {
        var containers = FindContainers(root);
        if (containers.Count == 0) { _result.Warnings.Add("No sidebar containers found: this Arc version may use a newer format."); return; }

        var rawSpaces = new List<(string Id, JsonObject Obj)>();
        var seen = new HashSet<string>();
        foreach (var c in containers)
        {
            foreach (var (id, item) in Keyed(c["items"])) _items.TryAdd(id, item);
            foreach (var (id, space) in Keyed(c["spaces"])) if (seen.Add(id)) rawSpaces.Add((id, space));
        }

        // Favorites ("top apps").
        foreach (var (id, item) in _items.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (item["data"]?["itemContainer"]?["containerType"]?["topApps"] is null) continue;
            _visited.Add(id);
            var favs = new List<ParsedArcTab>();
            foreach (var child in Children(item)) Collect(child, 0, favs, new());
            _result.Favorites.AddRange(favs);
        }

        var index = 0;
        foreach (var (spaceId, raw) in rawSpaces)
        {
            index++;
            var name = NonEmpty(raw["title"]?.GetValueOrDefault()) ?? $"Space {index}";
            var (pinnedIds, unpinnedIds) = ContainerIds(raw);

            if (pinnedIds.Count == 0 && unpinnedIds.Count == 0)
            {
                foreach (var (id, item) in _items)
                    if (item["data"]?["itemContainer"]?["containerType"]?["spaceItems"]?["_0"]?.GetValueOrDefault() == spaceId) pinnedIds.Add(id);
                if (pinnedIds.Count == 0) _result.Warnings.Add($"Space \"{name}\" has no recognizable tab containers.");
            }

            var pinned = new List<ParsedArcTab>();
            foreach (var cid in pinnedIds)
            {
                if (!_items.TryGetValue(cid, out var container)) { _result.Warnings.Add($"Space \"{name}\" references a missing pinned container."); continue; }
                _visited.Add(cid);
                foreach (var child in Children(container)) Collect(child, 0, pinned, new());
            }
            var unpinned = new List<ParsedArcTab>();
            foreach (var cid in unpinnedIds)
            {
                if (!_items.TryGetValue(cid, out var container)) continue;
                _visited.Add(cid);
                foreach (var child in Children(container)) Collect(child, 0, unpinned, new());
            }

            var custom = raw["customInfo"] as JsonObject;
            _result.Spaces.Add(new ParsedArcSpace(spaceId, name, FindColor(custom?["windowTheme"], 0) ?? FindColor(custom, 0), Icon(custom), pinned, unpinned));
        }
    }

    private void Collect(string id, int depth, List<ParsedArcTab> output, List<string> path)
    {
        if (depth >= 40 || !_visited.Add(id) || !_items.TryGetValue(id, out var item)) return;
        var data = item["data"] as JsonObject ?? new JsonObject();

        if (data["tab"] is JsonObject tab)
        {
            var url = tab["savedURL"]?.GetValueOrDefault() ?? tab["url"]?.GetValueOrDefault();
            if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var u))
            {
                Skip("Tabs without a usable URL");
                return;
            }
            var title = NonEmpty(item["title"]?.GetValueOrDefault()) ?? NonEmpty(tab["savedTitle"]?.GetValueOrDefault()) ?? (u.Host.Length > 0 ? u.Host : url);
            output.Add(new ParsedArcTab(title, url, path.Count > 0 ? string.Join(" / ", path) : null));
        }
        else if (data["list"] is not null)
        {
            var name = NonEmpty(item["title"]?.GetValueOrDefault()) ?? "Folder";
            var inner = new List<string>(path) { name };
            foreach (var c in Children(item)) Collect(c, depth + 1, output, inner);
        }
        else if (data["itemContainer"] is not null)
        {
            foreach (var c in Children(item)) Collect(c, depth + 1, output, path);
        }
        else if (data["splitView"] is not null)
        {
            Skip("Split views (their tabs were imported individually)");
            foreach (var c in Children(item)) Collect(c, depth + 1, output, path);
        }
        else
        {
            var kind = data.Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "unknown";
            Skip(kind switch { "easel" => "Easels", "arcDocument" or "note" or "notes" => "Notes", "space" => "Nested space references", _ => $"Unsupported sidebar items (\"{kind}\")" });
        }
    }

    private void Skip(string why) => _result.Skipped[why] = _result.Skipped.GetValueOrDefault(why) + 1;

    // ---- helpers ----------------------------------------------------------------------------------

    private static List<JsonObject> FindContainers(JsonObject root)
    {
        if (root["sidebar"]?["containers"] is JsonArray a1)
        {
            var l = a1.OfType<JsonObject>().ToList();
            if (l.Count > 0) return l;
        }
        if (root["containers"] is JsonArray a2) return a2.OfType<JsonObject>().ToList();
        if (root["spaces"] is not null || root["items"] is not null) return new() { root };
        return new();
    }

    /// Arc stores collections either as alternating ["id", {object}, ...] arrays or as dictionaries keyed by id.
    private static List<(string, JsonObject)> Keyed(JsonNode? value)
    {
        var res = new List<(string, JsonObject)>();
        if (value is JsonArray arr)
        {
            string? pending = null;
            foreach (var el in arr)
            {
                if (el is JsonValue v && v.TryGetValue<string>(out var s)) pending = s;
                else if (el is JsonObject o)
                {
                    var id = o["id"]?.GetValueOrDefault() ?? pending;
                    if (id is not null) res.Add((id, o));
                    pending = null;
                }
            }
        }
        else if (value is JsonObject dict)
        {
            foreach (var kv in dict.OrderBy(k => k.Key, StringComparer.Ordinal))
                if (kv.Value is JsonObject o) res.Add((o["id"]?.GetValueOrDefault() ?? kv.Key, o));
        }
        return res;
    }

    private static List<string> Children(JsonObject item)
    {
        var arr = item["childrenIds"] as JsonArray ?? item["childrenIDs"] as JsonArray;
        return arr?.Select(n => n?.GetValueOrDefault()).Where(s => s is not null).Select(s => s!).ToList() ?? new();
    }

    private static (List<string> Pinned, List<string> Unpinned) ContainerIds(JsonObject space)
    {
        var pinned = new List<string>();
        var unpinned = new List<string>();
        foreach (var key in new[] { "containerIDs", "newContainerIDs" })
        {
            if (space[key] is not JsonArray arr) continue;
            var i = 0;
            while (i < arr.Count)
            {
                var marker = arr[i];
                var kind = marker is JsonValue v && v.TryGetValue<string>(out var s) ? s : (marker as JsonObject)?.Select(kv => kv.Key).FirstOrDefault();
                if ((kind == "pinned" || kind == "unpinned") && i + 1 < arr.Count && arr[i + 1]?.GetValueOrDefault() is { } id)
                {
                    var target = kind == "pinned" ? pinned : unpinned;
                    if (!target.Contains(id)) target.Add(id);
                    i += 2;
                }
                else i++;
            }
        }
        return (pinned, unpinned);
    }

    private static string? Icon(JsonObject? custom)
    {
        if (custom?["iconType"] is not JsonObject it) return null;
        foreach (var key in new[] { "emoji_v2", "emoji" })
        {
            if (it[key] is JsonValue v)
            {
                if (v.TryGetValue<string>(out var s) && NonEmpty(s) is { } str) return str;
                if (v.TryGetValue<int>(out var n) && n > 0 && n < 0x110000 && !(n is >= 0xD800 and <= 0xDFFF)) return char.ConvertFromUtf32(n);
            }
        }
        return null;
    }

    /// Depth-first search for the first {red, green, blue} object.
    private static string? FindColor(JsonNode? v, int depth)
    {
        if (depth >= 14) return null;
        if (v is JsonObject o)
        {
            if (Num(o["red"]) is { } r && Num(o["green"]) is { } g && Num(o["blue"]) is { } b)
            {
                var scale = Math.Max(r, Math.Max(g, b)) > 1 ? 255.0 : 1.0;
                string H(double x) => ((int)Math.Round(Math.Clamp(x / scale, 0, 1) * 255)).ToString("X2");
                return "#" + H(r) + H(g) + H(b);
            }
            foreach (var kv in o.OrderBy(k => k.Key, StringComparer.Ordinal))
                if (FindColor(kv.Value, depth + 1) is { } f) return f;
        }
        else if (v is JsonArray a)
        {
            foreach (var el in a) if (FindColor(el, depth + 1) is { } f) return f;
        }
        return null;
    }

    private static double? Num(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
    private static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

internal static class JsonNodeExt
{
    public static string? GetValueOrDefault(this JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
