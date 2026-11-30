namespace Nct.Layout;

/// <summary>The window-system meaning of a layout box, carried by its ID. A borderless
/// window's hit-testing (drag regions, caption buttons, resize edges) is answered from the
/// same boxes the layout produced, so the drawn chrome and the hit chrome cannot drift.</summary>
public enum RegionRole { None, CaptionButton, Drag, Resize, Hit }

public sealed record LayoutRegion(string Id, RegionRole Role, string Name, Rect Rect);

/// <summary>Reserved ID prefixes that give a box a region role:
/// <c>caption.&lt;name&gt;</c> (a window caption button, e.g. caption.min, caption.max,
/// caption.close — a host reports the close/max buttons to the OS so snap layouts and the
/// system menu keep working), <c>drag.&lt;name&gt;</c> (moves the window),
/// <c>resize.&lt;edge&gt;</c> (n, s, e, w, ne, nw, se, sw), <c>hit.&lt;name&gt;</c> (an
/// in-app hit target). Any other ID has role <see cref="RegionRole.None"/>.</summary>
public static class LayoutRegions
{
    public const string CaptionPrefix = "caption.";
    public const string DragPrefix = "drag.";
    public const string ResizePrefix = "resize.";
    public const string HitPrefix = "hit.";

    public static string CaptionButton(string name) => CaptionPrefix + name;
    public static string Drag(string name) => DragPrefix + name;
    public static string Resize(string edge) => ResizePrefix + edge;
    public static string Hit(string name) => HitPrefix + name;

    public static RegionRole RoleOf(string id, out string name)
    {
        if (id.StartsWith(CaptionPrefix, StringComparison.Ordinal)) { name = id[CaptionPrefix.Length..]; return RegionRole.CaptionButton; }
        if (id.StartsWith(DragPrefix, StringComparison.Ordinal)) { name = id[DragPrefix.Length..]; return RegionRole.Drag; }
        if (id.StartsWith(ResizePrefix, StringComparison.Ordinal)) { name = id[ResizePrefix.Length..]; return RegionRole.Resize; }
        if (id.StartsWith(HitPrefix, StringComparison.Ordinal)) { name = id[HitPrefix.Length..]; return RegionRole.Hit; }
        name = id; return RegionRole.None;
    }
    public static bool IsRegion(string id) => RoleOf(id, out _) != RegionRole.None;

    /// <summary>The region boxes among <paramref name="boxes"/>, in input order. Later
    /// entries are on top of earlier ones.</summary>
    public static IReadOnlyList<LayoutRegion> FromBoxes(IEnumerable<KeyValuePair<string, Rect>> boxes)
    {
        var result = new List<LayoutRegion>();
        foreach (var (id, rect) in boxes) { var role = RoleOf(id, out var name); if (role != RegionRole.None) result.Add(new(id, role, name, rect)); }
        return result;
    }
    public static IReadOnlyList<LayoutRegion> FromBoxes(IReadOnlyDictionary<string, Rect> boxes) => FromBoxes((IEnumerable<KeyValuePair<string, Rect>>)boxes);

    private static bool Contains(Rect r, Point p) => p.X >= r.X && p.Y >= r.Y && p.X < r.X + r.Width && p.Y < r.Y + r.Height;

    /// <summary>The topmost region containing <paramref name="point"/>, or null. Caption
    /// buttons and resize edges are expected to be registered after (above) the drag region
    /// they overlap.</summary>
    public static LayoutRegion? HitTest(IEnumerable<KeyValuePair<string, Rect>> boxes, Point point)
    {
        LayoutRegion? hit = null;
        foreach (var region in FromBoxes(boxes)) if (Contains(region.Rect, point)) hit = region;
        return hit;
    }
    public static LayoutRegion? HitTest(IReadOnlyDictionary<string, Rect> boxes, Point point) => HitTest((IEnumerable<KeyValuePair<string, Rect>>)boxes, point);
}
