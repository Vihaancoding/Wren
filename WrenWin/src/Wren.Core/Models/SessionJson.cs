using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wren.Core.Models;

/// <summary>
/// JSON settings that match Swift's default JSONEncoder/JSONDecoder, so files move between the
/// Mac and Windows apps unchanged in meaning:
/// dates are seconds since 2001-01-01 00:00 UTC as a number, UUIDs are upper-case strings,
/// Data is base64 (System.Text.Json's byte[] default), nil optionals are omitted.
/// </summary>
[JsonSourceGenerationOptions(
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(AppleDateConverter), typeof(UpperGuidConverter)])]
[JsonSerializable(typeof(SessionRecord))]
[JsonSerializable(typeof(List<HistoryEntry>))]
[JsonSerializable(typeof(List<Bookmark>))]
[JsonSerializable(typeof(List<ArchivedTab>))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
internal sealed partial class WrenJsonContext : JsonSerializerContext;

public static class SessionJson
{
    private static readonly JsonSerializerOptions Options = new(WrenJsonContext.Default.Options)
    {
        // Swift escapes nothing a browser would care about; keep '+', '&', '<' readable too.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly WrenJsonContext Context = new(Options);

    public static string Serialize(SessionRecord value) => JsonSerializer.Serialize(value, Context.SessionRecord);
    public static string Serialize(List<HistoryEntry> value) => JsonSerializer.Serialize(value, Context.ListHistoryEntry);
    public static string Serialize(List<Bookmark> value) => JsonSerializer.Serialize(value, Context.ListBookmark);
    public static string Serialize(List<ArchivedTab> value) => JsonSerializer.Serialize(value, Context.ListArchivedTab);

    public static SessionRecord? DeserializeSession(string json) => JsonSerializer.Deserialize(json, Context.SessionRecord);
    public static List<HistoryEntry>? DeserializeHistory(string json) => JsonSerializer.Deserialize(json, Context.ListHistoryEntry);
    public static List<Bookmark>? DeserializeBookmarks(string json) => JsonSerializer.Deserialize(json, Context.ListBookmark);
    public static List<ArchivedTab>? DeserializeArchive(string json) => JsonSerializer.Deserialize(json, Context.ListArchivedTab);

    internal static SessionRecord DeepCopy(SessionRecord value) =>
        DeserializeSession(Serialize(value)) ?? new SessionRecord();
}

/// <summary>Swift's default Date strategy: a number of seconds since 2001-01-01T00:00:00Z.</summary>
public sealed class AppleDateConverter : JsonConverter<DateTimeOffset>
{
    public static readonly DateTimeOffset ReferenceDate = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static double ToApple(DateTimeOffset value) => (value - ReferenceDate).TotalSeconds;

    public static DateTimeOffset FromApple(double seconds) =>
        ReferenceDate.AddTicks((long)Math.Round(seconds * TimeSpan.TicksPerSecond));

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.Number => FromApple(reader.GetDouble()),
            // Tolerate ISO-8601 strings written by other tools.
            JsonTokenType.String => DateTimeOffset.Parse(reader.GetString()!, CultureInfo.InvariantCulture),
            _ => throw new JsonException("Expected a date as seconds since 2001-01-01."),
        };

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(ToApple(value));
}

/// <summary>Swift encodes UUID as an upper-case string; reads either case.</summary>
public sealed class UpperGuidConverter : JsonConverter<Guid>
{
    public override Guid Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Guid.Parse(reader.GetString() ?? throw new JsonException("Expected a UUID string."));

    public override void Write(Utf8JsonWriter writer, Guid value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("D").ToUpperInvariant());
}
