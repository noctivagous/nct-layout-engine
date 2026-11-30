namespace Nct.Layout.Browser;

/// <summary>A host-shaped text run measurement: advance size plus the baseline offset from the run's top.</summary>
public readonly record struct TextMeasure(Size Size, double Baseline);

/// <summary>
/// The font a run of text is measured and painted with: the CSS font-family
/// list as declared (the host resolves generic families and fallbacks), the
/// numeric weight (100–900; 400 normal, 700 bold), and the italic/oblique
/// flag. Font properties inherit, so layout threads the face down the tree
/// exactly like font size and color.
/// </summary>
public readonly record struct FontFace(string? Family, int Weight = 400, bool Italic = false)
{
    public static readonly FontFace Default = new(null);
}

/// <summary>
/// The text measurement seam between the engine and the host. The host shapes text
/// (HarfBuzz or platform text) and returns measurements; the engine never shapes.
/// Implementations must return finite, nonnegative sizes with 0 &lt;= Baseline &lt;= Size.Height.
/// </summary>
public interface ITextMeasurer
{
    TextMeasure Measure(string text, double fontSize);

    /// <summary>Measures with a specific face. The default forwards to the
    /// face-less overload, so existing measurers keep working; hosts that can
    /// resolve families override it — layout always calls this overload.</summary>
    TextMeasure Measure(string text, double fontSize, FontFace face) => Measure(text, fontSize);
}
