namespace Nct.Layout;

/// <summary>Maps linear progress (0..1) to eased progress. Inputs are clamped before use.</summary>
public delegate double Easing(double t);

public static class Easings
{
    public static double Linear(double t) => t;
    public static double EaseInOutCubic(double t) => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    public static double EaseOutCubic(double t) => 1 - Math.Pow(1 - t, 3);
}

/// <summary>Blends two layout results so a host can animate between two states (a drawer
/// parked and open, a panel in two homes) by re-applying interpolated boxes each frame.
/// Interpolation is pure geometry: the engine re-solves nothing, and either endpoint can be
/// produced by any layout path (host, container, template).</summary>
public static class LayoutInterpolation
{
    public static Rect Lerp(Rect a, Rect b, double t) => new(
        a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t,
        a.Width + (b.Width - a.Width) * t, a.Height + (b.Height - a.Height) * t);

    public static AffineTransform Lerp(AffineTransform a, AffineTransform b, double t) => new(
        a.A + (b.A - a.A) * t, a.B + (b.B - a.B) * t, a.C + (b.C - a.C) * t,
        a.D + (b.D - a.D) * t, a.E + (b.E - a.E) * t, a.F + (b.F - a.F) * t);

    /// <summary>Boxes present in both states are lerped. A box present only in
    /// <paramref name="from"/> is reported (unchanged) while t &lt; 1; a box present only in
    /// <paramref name="to"/> appears when t &gt; 0. A host that needs a disappearing box to
    /// shrink or fade should give it an explicit endpoint in both states instead.</summary>
    public static IReadOnlyDictionary<string, Rect> Between(IReadOnlyDictionary<string, Rect> from, IReadOnlyDictionary<string, Rect> to, double t, Easing? easing = null)
    {
        t = Math.Clamp(t, 0, 1); if (easing is not null) t = Math.Clamp(easing(t), 0, 1);
        var result = new Dictionary<string, Rect>(StringComparer.Ordinal);
        foreach (var (id, a) in from) if (to.TryGetValue(id, out var b)) result[id] = Lerp(a, b, t); else if (t < 1) result[id] = a;
        foreach (var (id, b) in to) if (!from.ContainsKey(id) && t > 0) result[id] = b;
        return result;
    }

    public static IReadOnlyDictionary<string, AffineTransform> BetweenTransforms(IReadOnlyDictionary<string, AffineTransform> from, IReadOnlyDictionary<string, AffineTransform> to, double t, Easing? easing = null)
    {
        t = Math.Clamp(t, 0, 1); if (easing is not null) t = Math.Clamp(easing(t), 0, 1);
        var result = new Dictionary<string, AffineTransform>(StringComparer.Ordinal);
        foreach (var (id, a) in from) if (to.TryGetValue(id, out var b)) result[id] = Lerp(a, b, t); else if (t < 1) result[id] = a;
        foreach (var (id, b) in to) if (!from.ContainsKey(id) && t > 0) result[id] = b;
        return result;
    }
}

/// <summary>Drives a growable <see cref="Guideline"/> toward a target shift one frame at a
/// time, so a scaffold line can slide (a drawer edge, a split position) while the layout
/// re-resolves from the moved line each frame. The guideline's own negotiation applies:
/// fraction-based lines refuse shifts and the animator reports not-animating.</summary>
public sealed class GuidelineAnimator(Guideline guideline)
{
    private double from, target, duration = 1, elapsed;
    public Guideline Guideline { get; } = guideline;
    /// <summary>The total shift applied so far, in the guideline's spec units.</summary>
    public double CurrentShift { get; private set; }
    public bool IsAnimating { get; private set; }

    public bool Start(double targetShift, double durationSeconds)
    {
        if (!double.IsFinite(targetShift) || !double.IsFinite(durationSeconds) || durationSeconds < 0) return false;
        from = CurrentShift; target = targetShift; duration = durationSeconds; elapsed = 0; IsAnimating = true;
        if (duration == 0) { Step(0); }
        return IsAnimating;
    }

    /// <summary>Advances the animation by <paramref name="dtSeconds"/> and applies the
    /// incremental shift. Returns true while the animation is still running.</summary>
    public bool Step(double dtSeconds, Easing? easing = null)
    {
        if (!IsAnimating) return false;
        elapsed += Math.Max(0, dtSeconds);
        var progress = duration == 0 ? 1 : Math.Clamp(elapsed / duration, 0, 1);
        var eased = easing is null ? progress : Math.Clamp(easing(progress), 0, 1);
        var desired = from + (target - from) * eased;
        var applied = Guideline.RequestShift(desired - CurrentShift);
        CurrentShift += applied.Applied;
        if (!applied.Accepted || progress >= 1) { IsAnimating = false; return false; }
        return true;
    }

    public void Cancel() => IsAnimating = false;
}
