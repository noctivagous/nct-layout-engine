using Nct.Layout;

namespace Nct.Layout.Browser;

public enum FloatSide { Left, Right }
public enum ClearSide { None, Left, Right, Both }
public sealed record PlacedFloat(string Id, FloatSide Side, Rect Bounds);
public readonly record struct FloatInterval(double Left, double Right)
{
    public double Width => Math.Max(0, Right - Left);
}

/// <summary>Rectangular margin-box floats within one caller-owned formatting context.</summary>
public sealed class FloatFormatting
{
    private readonly Rect bounds;
    private readonly List<PlacedFloat> floats = [];
    private double lastTop;
    public IReadOnlyList<PlacedFloat> Floats => floats.AsReadOnly();

    public FloatFormatting(Rect bounds)
    {
        if (!double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) || !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height) || bounds.Width < 0 || bounds.Height < 0)
            throw new ArgumentException("Invalid float containing block.", nameof(bounds));
        this.bounds = bounds;
        lastTop = bounds.Y;
    }

    internal FloatFormatting Copy()
    {
        var copy = new FloatFormatting(bounds) { lastTop = lastTop };
        copy.floats.AddRange(floats);
        return copy;
    }

    public FloatInterval AvailableAt(double top, double height) => Available(top, height, clip: true);

    /// <summary>The interval a line box may use at a band: narrowed only
    /// by floats, NOT clipped to this context's bounds. A child whose
    /// content box extends past the context's edge (negative margins)
    /// still gets its full width — no float exists out there to exclude
    /// it. Float placement keeps using the clipped AvailableAt.</summary>
    public FloatInterval LineIntervalAt(double top, double height) => Available(top, height, clip: false);

    private FloatInterval Available(double top, double height, bool clip)
    {
        if (!double.IsFinite(top) || !double.IsFinite(height) || height < 0) throw new ArgumentException("Invalid line band.");
        double left = clip ? bounds.X : double.NegativeInfinity, right = clip ? bounds.X + bounds.Width : double.PositiveInfinity;
        foreach (var f in floats)
        {
            // Zero-height floats do not exclude line boxes.
            if (f.Bounds.Height <= 0 || top >= f.Bounds.Y + f.Bounds.Height || top + height <= f.Bounds.Y) continue;
            if (f.Side == FloatSide.Left) left = Math.Max(left, f.Bounds.X + f.Bounds.Width);
            else right = Math.Min(right, f.Bounds.X);
        }
        return new(left, right);
    }

    public double Clearance(double top, ClearSide clear)
    {
        if (!double.IsFinite(top) || !Enum.IsDefined(clear)) throw new ArgumentException("Invalid clearance.");
        foreach (var f in floats)
            if (clear == ClearSide.Both || clear == ClearSide.Left && f.Side == FloatSide.Left || clear == ClearSide.Right && f.Side == FloatSide.Right)
                top = Math.Max(top, f.Bounds.Y + f.Bounds.Height);
        return top;
    }

    /// <summary>Find the first band at or below top that can accommodate a measured line.</summary>
    public (double Top, FloatInterval Interval) FindLineBand(double top, double height, double requiredWidth) => FindBand(top, height, requiredWidth, clip: true);

    /// <summary>FindLineBand over the unclipped line interval (see
    /// LineIntervalAt): the first band at or below top whose float-free
    /// span, clamped to the run's own bounds, fits the required width.
    /// The returned interval stays unclipped — placement clamps it to
    /// the run bounds itself; only the fit judgment needs them, since
    /// an unbounded span would otherwise "fit" every item beside a
    /// float instead of moving below it.</summary>
    public (double Top, FloatInterval Interval) FindLineBandForLine(double top, double height, double requiredWidth, Rect runBounds) => FindBand(top, height, requiredWidth, clip: false, runBounds);

    private (double Top, FloatInterval Interval) FindBand(double top, double height, double requiredWidth, bool clip, Rect? runBounds = null)
    {
        if (!double.IsFinite(requiredWidth) || requiredWidth < 0) throw new ArgumentException("Invalid line width.");
        while (true)
        {
            var interval = Available(top, height, clip);
            if (runBounds is { } run) interval = new(Math.Max(interval.Left, run.X), Math.Min(interval.Right, run.X + run.Width));
            if (interval.Width >= requiredWidth) return (top, interval);
            var bottoms = floats.Where(f => f.Bounds.Height > 0 && f.Bounds.Y < top + height && f.Bounds.Y + f.Bounds.Height > top)
                .Select(f => f.Bounds.Y + f.Bounds.Height).ToArray();
            if (bottoms.Length == 0) return (top, interval); // Oversized unbreakable content overflows.
            top = bottoms.Min();
        }
    }

    public PlacedFloat Place(string id, FloatSide side, Size size, double top, ClearSide clear = ClearSide.None)
        => Place(id, side, size, top, bounds, clear);

    /// <summary>Place a float against an explicit containing block:
    /// the interval the float may occupy is the containing block's
    /// content edges narrowed by the floats already placed in this
    /// context, NOT this context's own bounds. A shared context's
    /// bounds are the box that created it (often the root); a
    /// float's containing block is its parent block's content box,
    /// which can be narrower and offset (a right float in an
    /// 800-wide container sits at the container's right edge, not
    /// the viewport's).</summary>
    public PlacedFloat Place(string id, FloatSide side, Size size, double top, Rect containingBlock, ClearSide clear = ClearSide.None)
    {
        if (string.IsNullOrWhiteSpace(id) || floats.Any(f => f.Id == id)) throw new ArgumentException("Float IDs must be unique and nonempty.");
        if (!Enum.IsDefined(side) || !double.IsFinite(size.Width) || !double.IsFinite(size.Height) || size.Width < 0 || size.Height < 0 || !double.IsFinite(top)) throw new ArgumentException("Invalid float.");
        if (!double.IsFinite(containingBlock.X) || !double.IsFinite(containingBlock.Y) || !double.IsFinite(containingBlock.Width) || containingBlock.Width < 0) throw new ArgumentException("Invalid float containing block.", nameof(containingBlock));
        top = Clearance(Math.Max(Math.Max(top, containingBlock.Y), lastTop), clear);
        while (true)
        {
            var available = AvailableIn(top, size.Height, containingBlock);
            // Oversized floats overflow at the containing edge once nothing blocks them.
            var blockers = floats.Where(f => f.Bounds.Height > 0 && f.Bounds.Y < top + size.Height && f.Bounds.Y + f.Bounds.Height > top).ToArray();
            if (size.Width <= available.Width || blockers.Length == 0)
            {
                var x = side == FloatSide.Left ? available.Left : available.Right - size.Width;
                var result = new PlacedFloat(id, side, new Rect(x, top, size.Width, size.Height));
                floats.Add(result); lastTop = top; return result;
            }
            top = blockers.Min(f => f.Bounds.Y + f.Bounds.Height);
        }
    }

    /// <summary>The float-free interval at a band, clipped to an
    /// explicit containing block's edges instead of this context's
    /// bounds.</summary>
    public FloatInterval AvailableIn(double top, double height, Rect containingBlock)
    {
        if (!double.IsFinite(top) || !double.IsFinite(height) || height < 0) throw new ArgumentException("Invalid line band.");
        double left = containingBlock.X, right = containingBlock.X + containingBlock.Width;
        foreach (var f in floats)
        {
            if (f.Bounds.Height <= 0 || top >= f.Bounds.Y + f.Bounds.Height || top + height <= f.Bounds.Y) continue;
            if (f.Side == FloatSide.Left) left = Math.Max(left, f.Bounds.X + f.Bounds.Width);
            else right = Math.Min(right, f.Bounds.X);
        }
        return new(left, right);
    }

    public Scaffold Guidelines()
    {
        var registry = new ElementRegistry();
        foreach (var f in floats) registry.RegisterBox(f.Id, f.Bounds);
        return registry.EmitInto(new Scaffold("BrowserFloats"), new Point(bounds.X, bounds.Y));
    }
}
