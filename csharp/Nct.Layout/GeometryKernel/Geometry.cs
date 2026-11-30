namespace Nct.Layout;

public readonly record struct Rect(double X, double Y, double Width, double Height);
public enum Axis { Vertical, Horizontal }
public enum GuidelineUnit { Points, FromMaxPoints, Fraction, FromMaxFraction }
public readonly record struct GuidelineSpec(GuidelineUnit Unit, double Value);
public readonly record struct ShiftResult(bool Accepted, double Applied, bool Clipped);

public sealed class Guideline
{
    public Axis Axis { get; }
    public GuidelineSpec Spec { get; private set; }
    public bool Growable { get; }
    public double MaxShift { get; }
    public Guideline(Axis axis, GuidelineSpec spec, bool growable = false, double maxShift = double.PositiveInfinity)
    { Axis = axis; Spec = spec; Growable = growable; MaxShift = maxShift; }
    public double Resolve(double min, double size) => Spec.Unit switch
    {
        GuidelineUnit.Points => min + Spec.Value,
        GuidelineUnit.FromMaxPoints => min + size - Spec.Value,
        GuidelineUnit.Fraction => min + size * Spec.Value,
        GuidelineUnit.FromMaxFraction => min + size * (1 - Spec.Value),
        _ => throw new ArgumentOutOfRangeException()
    };
    public ShiftResult RequestShift(double delta)
    {
        if (!Growable || Spec.Unit is GuidelineUnit.Fraction or GuidelineUnit.FromMaxFraction) return new(false, 0, true);
        var applied = Math.Clamp(delta, -MaxShift, MaxShift);
        Spec = Spec with { Value = Spec.Value + (Spec.Unit == GuidelineUnit.Points ? applied : -applied) };
        return new(true, applied, applied != delta);
    }
}
