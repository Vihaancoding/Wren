using System.Collections.Generic;

namespace Wren.App.Themes;

/// <summary>SF Symbol name (as used in the Mac app) to Segoe Fluent Icons code point. Generated from the symbols found in Wren/*.swift.</summary>
public static class SymbolMap
{
    public static readonly IReadOnlyDictionary<string, string> Glyphs = new Dictionary<string, string>
    {
        ["archivebox"] = "\uE10C", // More; TODO no close match (nearest idea: Package / archive box (Segoe has no archive; Package))
        ["arrow.clockwise"] = "\uE72C", // Refresh
        ["arrow.counterclockwise"] = "\uE7A7", // Undo
        ["arrow.down.circle"] = "\uE896", // Download
        ["arrow.down.doc.fill"] = "\uE896", // Download
        ["arrow.left"] = "\uE72B", // Back
        ["arrow.right"] = "\uE72A", // Forward
        ["arrow.right.square"] = "\uE10C", // More; TODO no close match (nearest idea: OpenInNewWindow? (E8AD = Forward to window))
        ["arrow.up.left.and.arrow.down.right"] = "\uE740", // FullScreen
        ["arrow.up.right.square"] = "\uE8A7", // OpenInNewWindow
        ["arrow.uturn.backward"] = "\uE7A7", // Undo
        ["arrow.uturn.right.circle"] = "\uE7A6", // Redo
        ["book"] = "\uE736", // Library / book
        ["bookmark"] = "\uE8A4", // FavoriteList? use Bookmarks E8A4
        ["checkmark"] = "\uE73E", // Accept
        ["checkmark.circle"] = "\uE930", // Completed
        ["checkmark.circle.fill"] = "\uEC61", // CompletedSolid
        ["chevron.down"] = "\uE70D", // ChevronDown
        ["chevron.left"] = "\uE76B", // ChevronLeft
        ["chevron.right"] = "\uE76C", // ChevronRight
        ["chevron.up"] = "\uE70E", // ChevronUp
        ["circle"] = "\uEA3A", // StatusCircleOuter
        ["clock"] = "\uE121", // Clock
        ["doc"] = "\uE8A5", // Document
        ["doc.richtext"] = "\uE8A5", // Document
        ["ellipsis"] = "\uE712", // More
        ["exclamationmark.shield"] = "\uEA18", // Shield
        ["exclamationmark.shield.fill"] = "\uE10C", // More; TODO no close match (nearest idea: Shield)
        ["exclamationmark.triangle.fill"] = "\uE7BA", // Warning
        ["eyeglasses"] = "\uE10C", // More; TODO no close match (nearest idea: InPrivate? approximated)
        ["face.smiling"] = "\uE76E", // Emoji2
        ["gearshape"] = "\uE713", // Settings
        ["globe"] = "\uE774", // Globe
        ["hammer"] = "\uE10C", // More; TODO no close match (nearest idea: Repair? hammer approximated by Repair)
        ["hand.raised"] = "\uE10C", // More; TODO no close match (nearest idea: Stop? hand approximated by Hand E7C9)
        ["hourglass"] = "\uE10C", // More; TODO no close match (nearest idea: Timer? hourglass approximated)
        ["key"] = "\uE192", // Permissions/Key
        ["key.fill"] = "\uE192", // Key
        ["link"] = "\uE71B", // Link
        ["list.bullet.rectangle"] = "\uE8FD", // BulletedList
        ["magnifyingglass"] = "\uE721", // Search
        ["magnifyingglass.circle.fill"] = "\uE721", // Search
        ["minus"] = "\uE738", // Remove
        ["minus.circle"] = "\uE10C", // More; TODO no close match (nearest idea: CircleMinus? use Remove E738 circle variant)
        ["moon.zzz"] = "\uE708", // QuietHours (moon)
        ["network"] = "\uE968", // NetworkTower
        ["note.text.badge.plus"] = "\uE10C", // More; TODO no close match (nearest idea: AddNotes? use QuickNote E70B)
        ["pencil"] = "\uE70F", // Edit
        ["person.2"] = "\uE716", // People
        ["person.crop.circle"] = "\uE77B", // Contact / Person
        ["pin.circle"] = "\uE718", // Pin
        ["plus"] = "\uE710", // Add
        ["plus.magnifyingglass"] = "\uE8A3", // ZoomIn
        ["plus.square.on.square"] = "\uE8C8", // Copy / duplicate
        ["printer"] = "\uE749", // Print
        ["puzzlepiece.extension"] = "\uEA86", // Puzzle
        ["quote.opening"] = "\uE10C", // More; TODO no close match (nearest idea: Quote? approximated by OpenQuote)
        ["rectangle.split.2x1"] = "\uE10C", // More; TODO no close match (nearest idea: SplitView? use Dock/ViewAll E8A9)
        ["return"] = "\uE751", // Return
        ["scope"] = "\uE7B3", // Target
        ["sidebar.left"] = "\uE8A0", // OpenPane / sidebar
        ["slider.horizontal.3"] = "\uE9E9", // Equalizer/Sliders
        ["square.and.arrow.down"] = "\uE78C", // Save? use SaveLocal E78C
        ["square.and.arrow.up"] = "\uE72D", // Share
        ["square.stack.3d.up"] = "\uE81E", // MapLayers
        ["star"] = "\uE734", // FavoriteStar
        ["star.slash"] = "\uE10C", // More; TODO no close match (nearest idea: FavoriteStarFill (no slash glyph) -> approximated)
        ["sun.horizon"] = "\uE706", // Brightness
        ["trash"] = "\uE74D", // Delete
        ["xmark"] = "\uE711", // Cancel
        ["xmark.circle.fill"] = "\uEA39", // StatusErrorFull
        ["xmark.octagon"] = "\uE783", // StatusErrorFull? Error E783
    };

    /// <summary>Glyph for an SF Symbol name; falls back to More (U+E10C).</summary>
    public static string Get(string sfSymbol) =>
        sfSymbol is not null && Glyphs.TryGetValue(sfSymbol, out var g) ? g : "\uE10C";
}
