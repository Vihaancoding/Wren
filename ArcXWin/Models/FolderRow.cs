namespace ArcXWin.Models;

/// <summary>A folder header row in the pinned section of the sidebar.</summary>
public sealed class FolderRow
{
    public string Name { get; init; } = "";
    public int Count { get; init; }
    public bool Collapsed { get; init; }
    public string Chevron => Collapsed ? "\uE76C" : "\uE70D";
}
