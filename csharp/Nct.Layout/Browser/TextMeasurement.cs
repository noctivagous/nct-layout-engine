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
public readonly record struct FontFace(string? Family, int Weight = 400, bool Italic = false,
    double LetterSpacingPx = 0, double LetterSpacingEm = 0, double WordSpacingPx = 0, double WordSpacingEm = 0)
{
    public static readonly FontFace Default = new(null);

    /// <summary>True when either spacing property carries a value.</summary>
    public bool HasSpacing => LetterSpacingPx != 0 || LetterSpacingEm != 0 || WordSpacingPx != 0 || WordSpacingEm != 0;

    /// <summary>The used letter-spacing in px at a font size: the fixed
    /// part plus the font-size-relative part (em, and percentages --
    /// Chrome resolves spacing percentages against the font size;
    /// measured on the fx-spacing fixture pair, section 276).</summary>
    public double LetterSpacingAt(double fontSize) => LetterSpacingPx + LetterSpacingEm * fontSize;

    /// <summary>The used word-spacing in px at a font size (added to
    /// each word separator's advance).</summary>
    public double WordSpacingAt(double fontSize) => WordSpacingPx + WordSpacingEm * fontSize;

    /// <summary>Parses a letter-spacing / word-spacing value into its
    /// fixed (px) and font-size-relative (em) parts, unresolved because
    /// the element's font size is only known where the face is used.
    /// Returns null when the property is absent or the value cannot be
    /// decomposed in this seam (viewport-relative and font-metric
    /// units, function calc()s) -- the caller then keeps the inherited
    /// spacing, which is also how an invalid declaration behaves.
    /// "normal" is an explicit zero. Percentages fold into the em
    /// part: Chrome's basis for both properties' percentages is the
    /// font size (fx-spacing2: word-spacing:100% added exactly
    /// 1.00 x font-size per separator; letter-spacing:10% added
    /// 0.10 x font-size per character).</summary>
    public static (double Px, double Em)? ParseSpacing(string? raw, double rootFontSize)
    {
        if (raw is null) return null;
        var value = raw.Trim();
        if (value.Length == 0) return null;
        if (value.Equals("normal", StringComparison.OrdinalIgnoreCase)) return (0, 0);
        if (CssLength.TryParse(value, out var length))
        {
            return length.Unit switch
            {
                CssLengthUnit.Px => (length.Value, 0),
                CssLengthUnit.Em => (0, length.Value),
                CssLengthUnit.Rem => (length.Value * rootFontSize, 0),
                CssLengthUnit.Percent => (0, length.Value / 100),
                CssLengthUnit.Pt => (length.Value * 96.0 / 72.0, 0),
                CssLengthUnit.Pc => (length.Value * 16.0, 0),
                _ => null,
            };
        }
        if (CssCalc.TryParse(value, out var calc))
        {
            if (calc.IsNumber) return calc.Number == 0 ? (0, 0) : null;
            // A linear calc decomposes by probing: resolve against
            // contexts that isolate one basis at a time (unquantized --
            // the probes measure coefficients, not geometry). A calc
            // that leans on the viewport or on font metrics cannot be
            // decomposed here and is left unapplied.
            double? Probe(double fontSize = 0, double root = 0, double? percent = null, double vw = 0, double vh = 0, double ch = 0, double ex = 0) =>
                calc.ResolveLength(new CssLengthContext(fontSize, root, percent, vw, vh, ch, ex, OnGrid: false));
            if (Probe() is not { } basePx) return null;
            if (Probe(vw: 100) != basePx || Probe(vh: 100) != basePx || Probe(ch: 1) != basePx || Probe(ex: 1) != basePx) return null;
            if (Probe(fontSize: 1) is not { } atEm || Probe(root: 1) is not { } atRem || Probe(percent: 1) is not { } atPct) return null;
            return (basePx + (atRem - basePx) * rootFontSize, (atEm - basePx) + (atPct - basePx));
        }
        return null;
    }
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
