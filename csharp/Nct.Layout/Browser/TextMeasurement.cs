namespace Nct.Layout.Browser;

/// <summary>A host-shaped text run measurement: advance size plus the baseline offset from the run's top.
/// ContentHeight, when the host supplies it, is the font's ascent+descent
/// box (no line gap): the rect reported for a text fragment, where Size
/// carries the full natural line height (ascent+descent+gap) used to size
/// line boxes.</summary>
public readonly record struct TextMeasure(Size Size, double Baseline, double ContentHeight = 0)
{
    /// <summary>The fragment rect height: ContentHeight when supplied, else the natural height.</summary>
    public double FragmentHeight => ContentHeight > 0 ? ContentHeight : Size.Height;
}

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

    /// <summary>The x-height of the face at the given size -- the
    /// basis of the CSS ex unit -- or null when the measurer cannot
    /// supply one (an ex length then resolves to unset, the same
    /// treatment ch gets without a measured context). Hosts with
    /// real font metrics override it.</summary>
    double? XHeight(double fontSize, FontFace face) => null;

    /// <summary>Per-character advances of the text shaped as a whole, one
    /// entry per UTF-16 code unit in logical order, or null when the host
    /// cannot provide them. Layout uses these to slice a word that is
    /// shaped as one segment across an element boundary: re-measuring a
    /// prefix shapes it as if it ended the word, which mis-prices joining
    /// scripts (Arabic letter forms change at word end; ligatures span
    /// the cut). A ligature's advance belongs to its first character and
    /// the characters it covers get 0, so range sums are exact at cluster
    /// boundaries. The entries should sum to Measure's width.</summary>
    System.Collections.Generic.IReadOnlyList<double>? ClusterAdvances(string text, double fontSize, FontFace face) => null;
}

/// <summary>The paragraph direction a bidi resolution is requested for:
/// explicit left-to-right or right-to-left (CSS direction / the dir
/// attribute), or Auto — determine it from the first strong character
/// (UAX #9 rules P2/P3).</summary>
public enum BidiParagraphDirection { Auto, LeftToRight, RightToLeft }

/// <summary>The result of resolving one paragraph's bidirectional levels:
/// the resolved paragraph direction and one embedding level per UTF-16
/// code unit of the text (Levels.Length == text.Length). The document
/// stays in logical order; layout uses the levels to arrange each line's
/// runs in visual order (UAX #9 rule L2, implemented in the engine and
/// cross-checked against ICU ubidi_reorderVisual in the host's tests).</summary>
public sealed record BidiResult(bool IsRightToLeft, byte[] Levels);

/// <summary>
/// The bidirectional-resolution seam between the engine and the host,
/// parallel to ITextMeasurer: level resolution is table-heavy Unicode
/// work that belongs to a maintained implementation on the host side
/// (the browser host uses ICU's ubidi). The engine consumes only the
/// levels. When no resolver is supplied, layout keeps its historical
/// behaviour: logical order, left-to-right.
/// </summary>
public interface IBidiResolver
{
    BidiResult Resolve(string text, BidiParagraphDirection paragraphDirection);
}
