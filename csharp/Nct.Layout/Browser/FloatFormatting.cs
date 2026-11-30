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

    public FloatInterval AvailableAt(double top, double height)
    {
        if (!double.IsFinite(top) || !double.IsFinite(height) || height < 0) throw new ArgumentException("Invalid line band.");
        double left = bounds.X, right = bounds.X + bounds.Width;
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
    public (double Top, FloatInterval Interval) FindLineBand(double top, double height, double requiredWidth)
    {
        if (!double.IsFinite(requiredWidth) || requiredWidth < 0) throw new ArgumentException("Invalid line width.");
        while (true)
        {
            var interval = AvailableAt(top, height);
            if (interval.Width >= requiredWidth) return (top, interval);
            var bottoms = floats.Where(f => f.Bounds.Height > 0 && f.Bounds.Y < top + height && f.Bounds.Y + f.Bounds.Height > top)
                .Select(f => f.Bounds.Y + f.Bounds.Height).ToArray();
            if (bottoms.Length == 0) return (top, interval); // Oversized unbreakable content overflows.
            top = bottoms.Min();
        }
    }

    public PlacedFloat Place(string id, FloatSide side, Size size, double top, ClearSide clear = ClearSide.None)
    {
        if (string.IsNullOrWhiteSpace(id) || floats.Any(f => f.Id == id)) throw new ArgumentException("Float IDs must be unique and nonempty.");
        if (!Enum.IsDefined(side) || !double.IsFinite(size.Width) || !double.IsFinite(size.Height) || size.Width < 0 || size.Height < 0 || !double.IsFinite(top)) throw new ArgumentException("Invalid float.");
        top = Clearance(Math.Max(Math.Max(top, bounds.Y), lastTop), clear);
        while (true)
        {
            var available = AvailableAt(top, size.Height);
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

    public Scaffold Guidelines()
    {
        var registry = new ElementRegistry();
        foreach (var f in floats) registry.RegisterBox(f.Id, f.Bounds);
        return registry.EmitInto(new Scaffold("BrowserFloats"), new Point(bounds.X, bounds.Y));
    }
}
