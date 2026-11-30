namespace Nct.Layout;

/// <summary>What a laid-out element is, for assistive technology and for layout assertions:
/// a role (button, slider, switch, text, …), a name, and optional help text. Kept as data
/// beside the layout, in the same spirit as <see cref="TemplateRecord"/>'s Tag and Binding.</summary>
public sealed record AutomationInfo(string Role, string Name, string? HelpText = null);

public sealed record AutomationDescriptor(string Id, string Role, string Name, string? HelpText, Rect Rect, bool Offscreen);

/// <summary>Pairs automation metadata with laid-out boxes to produce descriptors: the
/// name/role/rect records a host turns into accessibility peers for drawn controls (which
/// have no native widgets), and a test harness reads to assert that a named control sits
/// where the layout put it. Registration order is preserved in the output.</summary>
public sealed class AutomationRegistry
{
    private readonly List<(string Id, AutomationInfo Info)> entries = [];
    private readonly HashSet<string> ids = new(StringComparer.Ordinal);
    public AutomationRegistry Describe(string id, string role, string name, string? helpText = null)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("Element ID is required", nameof(id));
        if (!ids.Add(id)) throw new ArgumentException($"Duplicate automation ID: {id}", nameof(id));
        entries.Add((id, new(role, name, helpText))); return this;
    }
    public bool Remove(string id) { if (!ids.Remove(id)) return false; entries.RemoveAll(e => e.Id == id); return true; }
    private static bool Intersects(Rect a, Rect b) => a.X < b.X + b.Width && a.X + a.Width > b.X && a.Y < b.Y + b.Height && a.Y + a.Height > b.Y;
    /// <summary>Descriptors for the registered IDs present in <paramref name="boxes"/>.
    /// <paramref name="clip"/> (a layout's clip rect) marks descriptors whose box falls
    /// entirely outside it as offscreen — a parked drawer is present but offscreen, which is
    /// exactly what an assertion harness needs to distinguish from missing.</summary>
    public IReadOnlyList<AutomationDescriptor> Build(IReadOnlyDictionary<string, Rect> boxes, Rect? clip = null)
    {
        var result = new List<AutomationDescriptor>();
        foreach (var (id, info) in entries)
            if (boxes.TryGetValue(id, out var rect))
                result.Add(new(id, info.Role, info.Name, info.HelpText, rect, clip is Rect c && !Intersects(rect, c)));
        return result;
    }
    public IReadOnlyList<AutomationDescriptor> Build(HostResult result)
    {
        if (!result.Ok || result.Placement?.Boxes is null) throw new ArgumentException("A successful host result with boxes is required", nameof(result));
        return Build(result.Placement.Boxes, result.ClipRect);
    }
}
