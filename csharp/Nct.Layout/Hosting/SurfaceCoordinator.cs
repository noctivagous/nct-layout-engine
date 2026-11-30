namespace Nct.Layout;

/// <summary>Binds one edge of a surface (a window, in shared screen coordinates) to an edge of a
/// box on another surface, or to that surface's own edge when <see cref="TargetBox"/> is null.
/// A surface may carry several attachments; two attachments on opposite edges of one axis also
/// set that axis's extent (an exterior keyboard attached on Left and Right takes the main
/// window's width). Attachments never resize the target.</summary>
public sealed record SurfaceAttachment(string Surface, BoxEdge Edge, string TargetSurface, string? TargetBox = null, BoxEdge? TargetEdge = null, double Offset = 0);

public sealed record CoordinatorResult(bool Ok, string? Error, IReadOnlyDictionary<string, Rect>? Surfaces, IReadOnlyList<string> Order, IReadOnlyList<string>? Cycle = null, IReadOnlyList<string>? Blocked = null);

/// <summary>Resolves the positions of several layout surfaces (windows) in one shared
/// coordinate space. Each surface keeps its own layout (a <see cref="ViewportAdapter{TElement}"/>
/// per surface); the coordinator only decides where each surface's viewport sits, from
/// edge-to-edge attachments between surfaces. Boxes registered with <see cref="SetBoxes"/> are
/// surface-local, exactly as a layout produced them; the coordinator translates them.</summary>
public sealed class SurfaceCoordinator
{
    private readonly Dictionary<string, Rect> surfaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyDictionary<string, Rect>> boxes = new(StringComparer.Ordinal);
    private readonly List<SurfaceAttachment> attachments = [];
    private CoordinatorResult? resolved;

    public SurfaceCoordinator AddSurface(string id, Rect rect)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("Surface ID is required", nameof(id));
        if (!double.IsFinite(rect.X) || !double.IsFinite(rect.Y) || !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) || rect.Width < 0 || rect.Height < 0)
            throw new ArgumentException("Invalid surface rect", nameof(rect));
        surfaces[id] = rect; resolved = null; return this;
    }
    public bool RemoveSurface(string id)
    {
        var removed = surfaces.Remove(id); boxes.Remove(id);
        attachments.RemoveAll(a => a.Surface == id || a.TargetSurface == id);
        if (removed) resolved = null; return removed;
    }
    public SurfaceCoordinator SetBoxes(string surface, IReadOnlyDictionary<string, Rect> localBoxes)
    {
        if (!surfaces.ContainsKey(surface)) throw new ArgumentException($"Unknown surface: {surface}", nameof(surface));
        boxes[surface] = localBoxes; resolved = null; return this;
    }
    public SurfaceCoordinator Attach(SurfaceAttachment attachment)
    {
        if (!surfaces.ContainsKey(attachment.Surface)) throw new ArgumentException($"Unknown surface: {attachment.Surface}");
        if (!surfaces.ContainsKey(attachment.TargetSurface)) throw new ArgumentException($"Unknown target surface: {attachment.TargetSurface}");
        var targetEdge = attachment.TargetEdge ?? attachment.Edge;
        if (Horizontal(attachment.Edge) != Horizontal(targetEdge)) throw new ArgumentException("Attachment edges must be on the same axis");
        attachments.Add(attachment); resolved = null; return this;
    }
    public SurfaceCoordinator Attach(string surface, BoxEdge edge, string targetSurface, string? targetBox = null, BoxEdge? targetEdge = null, double offset = 0)
        => Attach(new SurfaceAttachment(surface, edge, targetSurface, targetBox, targetEdge, offset));

    private static bool Horizontal(BoxEdge e) => e is BoxEdge.Left or BoxEdge.Right or BoxEdge.CenterX;
    private static double Factor(BoxEdge e) => e is BoxEdge.Left or BoxEdge.Top ? 0 : e is BoxEdge.Right or BoxEdge.Bottom ? 1 : 0.5;
    private static double Edge(Rect r, BoxEdge e) => e switch
    {
        BoxEdge.Left => r.X, BoxEdge.Right => r.X + r.Width, BoxEdge.CenterX => r.X + r.Width / 2,
        BoxEdge.Top => r.Y, BoxEdge.Bottom => r.Y + r.Height, BoxEdge.CenterY => r.Y + r.Height / 2,
        _ => throw new ArgumentOutOfRangeException(nameof(e))
    };

    public CoordinatorResult Resolve()
    {
        if (resolved is not null) return resolved;
        CoordinatorResult Fail(string error, IReadOnlyList<string>? cycle = null, IReadOnlyList<string>? blocked = null) => resolved = new(false, error, null, [], cycle, blocked);
        var deps = surfaces.Keys.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var a in attachments)
        {
            if (a.TargetBox is not null && !(boxes.TryGetValue(a.TargetSurface, out var targetBoxes) && targetBoxes.ContainsKey(a.TargetBox)))
                return Fail($"Missing target box: {a.TargetSurface}/{a.TargetBox}");
            if (a.Surface != a.TargetSurface && !deps[a.Surface].Contains(a.TargetSurface)) deps[a.Surface].Add(a.TargetSurface);
        }
        var order = new List<string>(); var done = new HashSet<string>(StringComparer.Ordinal);
        while (order.Count < surfaces.Count)
        {
            var progress = false;
            foreach (var id in surfaces.Keys) if (!done.Contains(id) && deps[id].All(done.Contains)) { done.Add(id); order.Add(id); progress = true; }
            if (!progress)
            {
                var blocked = surfaces.Keys.Where(id => !done.Contains(id)).ToArray();
                bool Reaches(string start, string current, HashSet<string> seen) { foreach (var next in deps[current]) { if (next == start) return true; if (seen.Add(next) && Reaches(start, next, seen)) return true; } return false; }
                var cycle = blocked.Where(id => Reaches(id, id, new HashSet<string>(StringComparer.Ordinal) { id })).ToArray();
                return Fail($"Surface dependency cycle: {string.Join(", ", cycle)}", cycle, blocked);
            }
        }
        var placed = new Dictionary<string, Rect>(StringComparer.Ordinal);
        foreach (var id in order)
        {
            var rect = surfaces[id];
            foreach (var horizontal in new[] { true, false })
            {
                var mine = attachments.Where(a => a.Surface == id && Horizontal(a.Edge) == horizontal)
                    .Select(a => (Factor: Factor(a.Edge), Value: Edge(TargetRect(placed, a), a.TargetEdge ?? a.Edge) + a.Offset)).ToArray();
                if (mine.Length == 0) continue;
                var first = mine[0]; var origin = horizontal ? rect.X : rect.Y; var length = horizontal ? rect.Width : rect.Height;
                var other = mine.Skip(1).FirstOrDefault(c => c.Factor != first.Factor);
                if (other != default) length = Math.Max(0, (other.Value - first.Value) / (other.Factor - first.Factor));
                origin = first.Value - first.Factor * length;
                rect = horizontal ? rect with { X = origin, Width = length } : rect with { Y = origin, Height = length };
            }
            placed[id] = rect;
        }
        return resolved = new(true, null, placed, order);

        Rect TargetRect(Dictionary<string, Rect> placedSoFar, SurfaceAttachment a)
        {
            var target = placedSoFar[a.TargetSurface];
            if (a.TargetBox is null) return target;
            var local = boxes[a.TargetSurface][a.TargetBox];
            return new(target.X + local.X, target.Y + local.Y, local.Width, local.Height);
        }
    }

    /// <summary>A box on a surface, translated into shared coordinates. Requires a successful Resolve.</summary>
    public Rect ToShared(string surface, Rect local)
    {
        var result = Resolve(); if (!result.Ok) throw new InvalidOperationException(result.Error);
        var origin = result.Surfaces![surface];
        return new(origin.X + local.X, origin.Y + local.Y, local.Width, local.Height);
    }
    public Point ToShared(string surface, Point local)
    {
        var result = Resolve(); if (!result.Ok) throw new InvalidOperationException(result.Error);
        var origin = result.Surfaces![surface];
        return new(origin.X + local.X, origin.Y + local.Y);
    }
    /// <summary>A registered box on a surface, in shared coordinates.</summary>
    public Rect BoxInShared(string surface, string boxId) => ToShared(surface, boxes[surface][boxId]);
}
