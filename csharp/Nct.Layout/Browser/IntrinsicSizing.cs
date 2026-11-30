namespace Nct.Layout.Browser;

/// <summary>Host-measured intrinsic content widths in CSS pixels.</summary>
public readonly record struct IntrinsicWidths
{
    public double MinContent { get; }
    public double MaxContent { get; }
    public IntrinsicWidths(double minContent, double maxContent)
    {
        if (!double.IsFinite(minContent) || !double.IsFinite(maxContent) || minContent < 0 || maxContent < minContent)
            throw new ArgumentException("Intrinsic widths must be finite and 0 <= min-content <= max-content.");
        MinContent = minContent; MaxContent = maxContent;
    }
    public double FitContent(double available) => double.IsFinite(available) && available >= 0
        ? Math.Max(MinContent, Math.Min(MaxContent, available))
        : throw new ArgumentException("Available width must be finite and nonnegative.", nameof(available));
}
