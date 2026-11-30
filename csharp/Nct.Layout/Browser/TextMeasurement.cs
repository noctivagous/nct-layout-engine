namespace Nct.Layout.Browser;

/// <summary>A host-shaped text run measurement: advance size plus the baseline offset from the run's top.</summary>
public readonly record struct TextMeasure(Size Size, double Baseline);

/// <summary>
/// The text measurement seam between the engine and the host. The host shapes text
/// (HarfBuzz or platform text) and returns measurements; the engine never shapes.
/// Implementations must return finite, nonnegative sizes with 0 &lt;= Baseline &lt;= Size.Height.
/// </summary>
public interface ITextMeasurer
{
    TextMeasure Measure(string text, double fontSize);
}
