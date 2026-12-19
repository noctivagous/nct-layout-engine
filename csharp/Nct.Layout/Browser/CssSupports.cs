namespace Nct.Layout.Browser;

/// <summary>An @supports condition, evaluated ONCE at parse time
/// against the engine's own implementation registry (CssSupports):
/// support truth is static per build - a property or value form is
/// either implemented by this engine or it is not - so the verdict
/// never changes between parse and cascade. The original text and
/// the verdict are recorded on every rule the block produced, so
/// the behaviour is inspectable from the sheet (CssRule.Supports),
/// and an unsatisfied condition also leaves a sheet diagnostic.
/// Nested @supports conditions AND-combine, like nested @media.</summary>
public sealed record CssSupportsCondition(string Text, bool Satisfied)
{
    public CssSupportsCondition And(CssSupportsCondition other) =>
        new($"({Text}) and ({other.Text})", Satisfied && other.Satisfied);
}

/// <summary>The @supports evaluator (CSS Conditional 3): declaration
/// terms (property: value), not/and/or combinators over parenthesised
/// terms, selector(...) terms answered by the selector parser itself,
/// and font-format()/font-tech() terms, which this engine's font
/// stack cannot answer (format negotiation happens by signature
/// sniffing in the browser layer, not as a queryable capability), so
/// they answer false with a diagnostic - the recorded choice.
///
/// Truth source: there is no separate support table in the engine -
/// the cascade carries every parsed declaration through, and support
/// is what the consumers (box generation, layout, paint) actually
/// read. KnownProperties makes that consumer knowledge explicit in
/// one place: it is the census of properties read via
/// ComputedStyle.Get / Length across the engine and the rendering
/// layer, plus the shorthand and longhand forms those readers are
/// fed by shorthand expansion. A property outside the census is NOT
/// implemented and answers false; a known property with a value form
/// its consumer cannot use (an unknown display keyword, position:
/// sticky, an unparseable length, a NaN length) also answers false.
/// Custom properties (--name) answer true: any value is a valid
/// custom-property value. A value containing var() answers true for
/// a known property: the declaration form is valid and substitution
/// is a computed-value-time question, not a support question.</summary>
public static class CssSupports
{
    private static readonly HashSet<string> KnownProperties = new(StringComparer.Ordinal)
    {
        "align-content", "align-items", "align-self", "aspect-ratio", "background", "background-attachment", "background-color",
        "background-clip", "background-image", "background-origin", "background-position", "background-repeat",
        "background-size",
        "border", "border-bottom", "border-bottom-color", "border-bottom-style", "border-bottom-width",
        "border-collapse", "border-color", "border-left", "border-left-color", "border-left-style", "border-left-width",
        "border-right", "border-right-color", "border-right-style", "border-right-width", "border-spacing",
        "border-style", "border-top", "border-top-color", "border-top-style", "border-top-width", "border-width",
        "bottom", "box-shadow", "box-sizing", "caption-side", "clear", "clip-path", "color", "content",
        "content-visibility", "direction", "display", "filter", "flex", "flex-basis", "flex-direction",
        "flex-grow", "flex-shrink", "flex-wrap", "float", "font", "font-family", "font-size", "font-style",
        "font-variant", "font-weight", "gap", "grid-template-columns", "grid-template-rows", "height",
        "inset", "justify-content", "left", "line-break", "line-height", "list-style-type", "margin",
        "margin-bottom", "margin-left", "margin-right", "margin-top", "mask", "mask-image", "mask-mode",
        "mask-position", "mask-repeat", "mask-size",
        "max-height", "max-width", "min-height", "min-width", "opacity", "outline", "outline-color",
        "outline-offset", "outline-style", "outline-width", "overflow", "padding",
        "padding-bottom", "padding-left", "padding-right", "padding-top", "position", "right",
        "table-layout", "text-align", "text-decoration", "top", "transform", "transform-origin", "vertical-align",
        "visibility", "white-space", "width", "word-break", "-webkit-box-orient", "-webkit-line-clamp",
    };

    /// <summary>Properties whose value must be a length (or a sizing
    /// keyword the layout engine resolves) for the declaration to
    /// count as supported.</summary>
    private static readonly HashSet<string> LengthProperties = new(StringComparer.Ordinal)
    {
        "width", "height", "min-width", "min-height", "max-width", "max-height", "top", "right", "bottom", "left",
        "margin-top", "margin-right", "margin-bottom", "margin-left", "padding-top", "padding-right",
        "padding-bottom", "padding-left", "flex-basis", "gap", "font-size", "border-spacing",
    };

    /// <summary>The display values box generation maps to real box
    /// kinds (plus none). Anything else (run-in, subgrid, ...) is
    /// not implemented: the cascade drops such a declaration (see
    /// IsImplementedDisplayValue), so it does not count as
    /// supported here either.</summary>
    private static readonly HashSet<string> DisplayValues = new(StringComparer.Ordinal)
    {
        "block", "inline", "inline-block", "flex", "inline-flex", "grid", "inline-grid", "none",
        "table", "table-row", "table-cell", "table-row-group", "table-header-group", "table-footer-group",
        "table-column", "table-column-group", "table-caption", "list-item", "contents", "flow-root",
        "-webkit-box", "-webkit-inline-box",
    };

    /// <summary>Normalizes a display value to the single-keyword
    /// form the rest of the engine consumes, VALIDATING the
    /// multi-keyword grammar (section 201; the earlier version
    /// dropped parts it did not recognize, turning
    /// "flex list-item" and "none list-item" into a plain
    /// "list-item"). The CSS Display grammar, as Chrome accepts
    /// it (probed value by value): a list-item form is a SET --
    /// exactly one list-item, at most one outside (block /
    /// inline), at most one inside (flow / flow-root), in any
    /// order -- and every valid list-item form maps to the
    /// engine's one list-item kind (Chrome computes inline and
    /// flow-root list items to two-value forms; box generation
    /// has no separate kind for them). A two-keyword form is
    /// one outside (block / inline) and one inside (flow /
    /// flow-root / flex / grid / table / ruby), in either order,
    /// mapping to its legacy equivalent -- block flow-root is
    /// flow-root, inline flow-root is inline-block, block flex
    /// is flex, and so on. Anything else -- a display-box or
    /// internal keyword in a combination (none list-item,
    /// block table-cell), two outsides or two insides
    /// (inline block, block flow flow), a legacy keyword in a
    /// combination (inline-grid block), a list-item with a
    /// non-flow inside (flex list-item) -- is INVALID grammar:
    /// the value is returned unchanged, so
    /// IsImplementedDisplayValue rejects it and the cascade
    /// drops the declaration as an invalid value (the section
    /// 174 rule). A single keyword passes through; its validity
    /// is the implemented-set test's business, not this one's.</summary>
    public static string NormalizeDisplayValue(string value)
    {
        var text = (value ?? "").Trim().ToLowerInvariant();
        var parts = text.Split(new[] { ' ', '\t', '\n', '\r', '\f' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return text;
        if (parts.Contains("list-item"))
        {
            int outside = 0, inside = 0, items = 0;
            foreach (var part in parts)
            {
                switch (part)
                {
                    case "list-item": items++; break;
                    case "block" or "inline": outside++; break;
                    case "flow" or "flow-root": inside++; break;
                    default: return text;
                }
            }
            return items == 1 && outside <= 1 && inside <= 1 ? "list-item" : text;
        }
        if (parts.Length != 2) return text;
        string? outsideKw = null, insideKw = null;
        foreach (var part in parts)
        {
            if (part is "block" or "inline") { if (outsideKw is not null) return text; outsideKw = part; }
            else if (part is "flow" or "flow-root" or "flex" or "grid" or "table" or "ruby") { if (insideKw is not null) return text; insideKw = part; }
            else return text;
        }
        if (outsideKw is null || insideKw is null) return text;
        return (outsideKw, insideKw) switch
        {
            ("block", "flow") => "block",
            ("inline", "flow") => "inline",
            ("block", "flow-root") => "flow-root",
            ("inline", "flow-root") => "inline-block",
            ("block", "flex") => "flex",
            ("inline", "flex") => "inline-flex",
            ("block", "grid") => "grid",
            ("inline", "grid") => "inline-grid",
            ("block", "table") => "table",
            ("inline", "table") => "inline-table",
            ("block", "ruby") => "block ruby",
            ("inline", "ruby") => "ruby",
            _ => text,
        };
    }

    /// <summary>The keyword sets of the properties whose grammar is
    /// a closed keyword list (single-keyword form). A declaration
    /// for one of these properties whose value is a single bare
    /// identifier outside the set is an INVALID value -- a
    /// vendor-era keyword such as -moz-pre-wrap, or a keyword
    /// belonging to another property -- and CSS error handling
    /// drops the declaration. Properties whose values can also be
    /// lengths, numbers, strings or custom identifiers
    /// (vertical-align, font-weight, list-style-type) are
    /// deliberately not tabled: their bare identifiers are not
    /// decidable here.</summary>
    private static readonly Dictionary<string, HashSet<string>> KeywordProperties = new(StringComparer.Ordinal)
    {
        ["white-space"] = new(StringComparer.Ordinal) { "normal", "pre", "nowrap", "pre-wrap", "pre-line", "break-spaces" },
        ["position"] = new(StringComparer.Ordinal) { "static", "relative", "absolute", "fixed", "sticky", "-webkit-sticky" },
        ["float"] = new(StringComparer.Ordinal) { "none", "left", "right", "inline-start", "inline-end" },
        ["clear"] = new(StringComparer.Ordinal) { "none", "left", "right", "both", "inline-start", "inline-end" },
        ["overflow"] = new(StringComparer.Ordinal) { "visible", "hidden", "clip", "scroll", "auto" },
        ["overflow-x"] = new(StringComparer.Ordinal) { "visible", "hidden", "clip", "scroll", "auto" },
        ["overflow-y"] = new(StringComparer.Ordinal) { "visible", "hidden", "clip", "scroll", "auto" },
        ["visibility"] = new(StringComparer.Ordinal) { "visible", "hidden", "collapse" },
        ["box-sizing"] = new(StringComparer.Ordinal) { "content-box", "border-box" },
        ["border-collapse"] = new(StringComparer.Ordinal) { "separate", "collapse" },
        ["table-layout"] = new(StringComparer.Ordinal) { "auto", "fixed" },
        ["text-align"] = new(StringComparer.Ordinal) { "left", "right", "center", "justify", "start", "end", "justify-all", "match-parent", "-webkit-left", "-webkit-right", "-webkit-center" },
        ["flex-direction"] = new(StringComparer.Ordinal) { "row", "row-reverse", "column", "column-reverse" },
        ["flex-wrap"] = new(StringComparer.Ordinal) { "nowrap", "wrap", "wrap-reverse" },
        ["flex-flow"] = new(StringComparer.Ordinal) { "row", "row-reverse", "column", "column-reverse", "nowrap", "wrap", "wrap-reverse" },
        ["font-style"] = new(StringComparer.Ordinal) { "normal", "italic", "oblique" },
        ["text-transform"] = new(StringComparer.Ordinal) { "none", "capitalize", "uppercase", "lowercase", "full-width", "full-size-kana" },
        ["direction"] = new(StringComparer.Ordinal) { "ltr", "rtl" },
        ["unicode-bidi"] = new(StringComparer.Ordinal) { "normal", "embed", "isolate", "bidi-override", "isolate-override", "plaintext" },
        ["word-break"] = new(StringComparer.Ordinal) { "normal", "break-all", "keep-all", "break-word" },
        ["overflow-wrap"] = new(StringComparer.Ordinal) { "normal", "break-word", "anywhere" },
        ["word-wrap"] = new(StringComparer.Ordinal) { "normal", "break-word", "anywhere" },
        ["line-break"] = new(StringComparer.Ordinal) { "auto", "loose", "normal", "strict", "anywhere" },
        ["hyphens"] = new(StringComparer.Ordinal) { "none", "manual", "auto" },
        ["caption-side"] = new(StringComparer.Ordinal) { "top", "bottom", "inline-start", "inline-end" },
        ["empty-cells"] = new(StringComparer.Ordinal) { "show", "hide" },
        ["list-style-position"] = new(StringComparer.Ordinal) { "inside", "outside" },
        ["object-fit"] = new(StringComparer.Ordinal) { "fill", "contain", "cover", "none", "scale-down" },
        ["resize"] = new(StringComparer.Ordinal) { "none", "both", "horizontal", "vertical" },
        ["writing-mode"] = new(StringComparer.Ordinal) { "horizontal-tb", "vertical-rl", "vertical-lr", "sideways-rl", "sideways-lr" },
        ["text-orientation"] = new(StringComparer.Ordinal) { "mixed", "upright", "sideways" },
        ["border-style"] = new(StringComparer.Ordinal) { "none", "hidden", "dotted", "dashed", "solid", "double", "groove", "ridge", "inset", "outset" },
        ["outline-style"] = new(StringComparer.Ordinal) { "none", "hidden", "dotted", "dashed", "solid", "double", "groove", "ridge", "inset", "outset" },
        ["column-rule-style"] = new(StringComparer.Ordinal) { "none", "hidden", "dotted", "dashed", "solid", "double", "groove", "ridge", "inset", "outset" },
        ["align-items"] = new(StringComparer.Ordinal) { "normal", "stretch", "center", "start", "end", "flex-start", "flex-end", "self-start", "self-end", "baseline", "left", "right", "anchor-center" },
        ["align-self"] = new(StringComparer.Ordinal) { "auto", "normal", "stretch", "center", "start", "end", "flex-start", "flex-end", "self-start", "self-end", "baseline", "left", "right", "anchor-center" },
        ["justify-items"] = new(StringComparer.Ordinal) { "normal", "stretch", "center", "start", "end", "flex-start", "flex-end", "self-start", "self-end", "baseline", "left", "right", "legacy", "anchor-center" },
        ["justify-self"] = new(StringComparer.Ordinal) { "auto", "normal", "stretch", "center", "start", "end", "flex-start", "flex-end", "self-start", "self-end", "baseline", "left", "right", "anchor-center" },
        ["justify-content"] = new(StringComparer.Ordinal) { "normal", "center", "start", "end", "flex-start", "flex-end", "space-between", "space-around", "space-evenly", "stretch", "left", "right", "baseline" },
        ["align-content"] = new(StringComparer.Ordinal) { "normal", "center", "start", "end", "flex-start", "flex-end", "space-between", "space-around", "space-evenly", "stretch", "left", "right", "baseline" },
        ["text-decoration-style"] = new(StringComparer.Ordinal) { "solid", "double", "dotted", "dashed", "wavy" },
        ["mix-blend-mode"] = new(StringComparer.Ordinal) { "normal", "multiply", "screen", "overlay", "darken", "lighten", "color-dodge", "color-burn", "hard-light", "soft-light", "difference", "exclusion", "hue", "saturation", "color", "luminosity", "plus-darker", "plus-lighter" },
        ["isolation"] = new(StringComparer.Ordinal) { "auto", "isolate" },
        ["transform-style"] = new(StringComparer.Ordinal) { "flat", "preserve-3d" },
        ["backface-visibility"] = new(StringComparer.Ordinal) { "visible", "hidden" },
        ["scroll-behavior"] = new(StringComparer.Ordinal) { "auto", "smooth" },
        ["pointer-events"] = new(StringComparer.Ordinal) { "auto", "none", "visiblepainted", "visiblefill", "visiblestroke", "visible", "painted", "fill", "stroke", "all" },
        ["user-select"] = new(StringComparer.Ordinal) { "none", "auto", "text", "all", "contain" },
        ["cursor"] = new(StringComparer.Ordinal) { "auto", "default", "none", "context-menu", "help", "pointer", "progress", "wait", "cell", "crosshair", "text", "vertical-text", "alias", "copy", "move", "no-drop", "not-allowed", "grab", "grabbing", "e-resize", "n-resize", "ne-resize", "nw-resize", "s-resize", "se-resize", "sw-resize", "w-resize", "ew-resize", "ns-resize", "nesw-resize", "nwse-resize", "col-resize", "row-resize", "all-scroll", "zoom-in", "zoom-out" },
        ["image-rendering"] = new(StringComparer.Ordinal) { "auto", "smooth", "high-quality", "crisp-edges", "pixelated" },
    };

    private static readonly HashSet<string> CssWideKeywords = new(StringComparer.Ordinal)
    {
        "inherit", "initial", "unset", "revert", "revert-layer",
    };

    /// <summary>Whether a declaration's value may stand for a
    /// keyword-grammar property. Only a value that is a single bare
    /// identifier is decidable here: lengths, numbers, functions
    /// (var() included), strings and multi-token values pass
    /// untouched, as do the CSS-wide keywords. Before this filter
    /// an invalid keyword value won the cascade and the layout
    /// readers defaulted it to the property's initial behaviour,
    /// silently discarding every valid declaration behind it --
    /// python.org's "white-space: -moz-pre-wrap !important" beat
    /// both the same rule's pre-wrap and the UA sheet's pre, and
    /// the text walker read the unknown keyword as normal flow, so
    /// the pre's lines merged into wrapped prose and its height
    /// halved (section 271).</summary>
    public static bool IsValidKeywordValue(string property, string value)
    {
        if (!KeywordProperties.TryGetValue(property, out var set)) return true;
        var text = (value ?? "").Trim().ToLowerInvariant();
        if (text.Length == 0) return true;
        int i = text[0] == '-' ? 1 : 0;
        if (i >= text.Length || !(char.IsLetter(text[i]) || text[i] == '_')) return true;
        for (int k = i + 1; k < text.Length; k++)
            if (!(char.IsLetterOrDigit(text[k]) || text[k] is '-' or '_')) return true;
        if (CssWideKeywords.Contains(text)) return true;
        return set.Contains(text);
    }

    /// <summary>Whether a display value is one box generation
    /// implements, judged after two-value normalization. CSS-wide
    /// keywords pass (the cascade resolves them at computed-value
    /// time), and a value still carrying var() passes (it can only
    /// be judged after substitution; the cascade's resolution
    /// pass applies this same test then). Any other unimplemented
    /// value (run-in, -webkit-box, an unknown keyword) makes the
    /// declaration invalid, so the cascade drops it and the next
    /// declaration in the cascade -- typically the UA sheet's --
    /// stands: the CSS error-handling rule, and what a browser
    /// does with a display value it does not support.</summary>
    public static bool IsImplementedDisplayValue(string value)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) return false;
        if (text.Contains("var(", StringComparison.OrdinalIgnoreCase)) return true;
        var normalized = NormalizeDisplayValue(text);
        return normalized is "inherit" or "initial" or "unset" or "revert" or "revert-layer"
            || DisplayValues.Contains(normalized);
    }

    /// <summary>The position values layout implements. sticky is
    /// parsed as a value but never positioned, so it is not
    /// supported.</summary>
    private static readonly HashSet<string> PositionValues = new(StringComparer.Ordinal)
    {
        "static", "relative", "absolute", "fixed",
    };

    private static readonly HashSet<string> SizingKeywords = new(StringComparer.Ordinal)
    {
        "auto", "min-content", "max-content", "fit-content", "none", "normal",
    };

    /// <summary>Evaluates one @supports prelude. Malformed input is
    /// a false condition with a diagnostic, never an exception: an
    /// @supports block whose condition cannot be understood simply
    /// does not apply (CSS Conditional error handling).</summary>
    public static CssSupportsCondition Evaluate(string source, Action<string>? diagnostic = null)
    {
        var text = (source ?? "").Trim();
        if (text.Length == 0)
        {
            diagnostic?.Invoke("@supports with an empty condition: treated as not satisfied");
            return new(text, false);
        }
        var parser = new Parser(text, diagnostic);
        var satisfied = parser.ParseCondition();
        if (parser.Failed || !parser.AtEnd)
        {
            diagnostic?.Invoke($"@supports condition not understood: '{FirstLine(text)}' (treated as not satisfied)");
            return new(text, false);
        }
        return new(text, satisfied);
    }

    private static string FirstLine(string text) => text.Length <= 60 ? text : text[..60] + "…";

    /// <summary>One (property: value) term against the registry.</summary>
    private static bool EvaluateDeclaration(string property, string value, Action<string>? diagnostic)
    {
        property = CssStylesheet.NormalizeProperty(property.Trim());
        value = value.Trim();
        if (property.Length == 0 || value.Length == 0) return false;
        if (property.StartsWith("--", StringComparison.Ordinal)) return true; // custom property: any value is valid
        if (!KnownProperties.Contains(property)) return false;
        if (value.Contains("var(", StringComparison.OrdinalIgnoreCase)) return true;
        return property switch
        {
            "display" => DisplayValues.Contains(value.ToLowerInvariant()),
            "position" => PositionValues.Contains(value.ToLowerInvariant()),
            "color" or "background-color" or "border-color" or "border-top-color" or "border-right-color"
                or "border-bottom-color" or "border-left-color" => CssColor.TryParse(value, out _)
                || value.Equals("transparent", StringComparison.OrdinalIgnoreCase)
                || value.Equals("currentcolor", StringComparison.OrdinalIgnoreCase),
            _ => !LengthProperties.Contains(property)
                || SizingKeywords.Contains(value.ToLowerInvariant())
                || CssCalc.TryParse(value, out _),
        };
    }

    /// <summary>Recursive-descent parser for the condition grammar:
    /// condition := ["not"] in-parens { ("and"|"or") in-parens } with
    /// one combinator per level (mixing and/or at one level is
    /// invalid per the grammar and fails the condition);
    /// in-parens := "(" condition ")" | "(" declaration ")" |
    /// function-term. Parenthesised groups recurse.</summary>
    private sealed class Parser(string text, Action<string>? diagnostic)
    {
        private int i;
        public bool Failed { get; private set; }
        public bool AtEnd { get { SkipWhitespace(); return i >= text.Length; } }

        private void SkipWhitespace() { while (i < text.Length && char.IsWhiteSpace(text[i])) i++; }

        private bool TryWord(string word)
        {
            SkipWhitespace();
            if (i + word.Length <= text.Length
                && string.Compare(text, i, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0
                && (i + word.Length >= text.Length || !(char.IsLetterOrDigit(text[i + word.Length]) || text[i + word.Length] is '-' or '_')))
            { i += word.Length; return true; }
            return false;
        }

        private bool PeekWord(string word)
        {
            int save = i;
            bool hit = TryWord(word);
            i = save;
            return hit;
        }

        public bool ParseCondition()
        {
            bool negated = TryWord("not");
            bool first = ParseInParens();
            if (Failed) return false;
            bool value = negated ? !first : first;
            string? combinator = null;
            while (true)
            {
                string? op = PeekWord("and") ? "and" : PeekWord("or") ? "or" : null;
                if (op is null) break;
                if (combinator is not null && combinator != op) { Failed = true; return false; }
                combinator = op;
                TryWord(op);
                bool next = ParseInParens();
                if (Failed) return false;
                value = op == "and" ? value && next : value || next;
            }
            return value;
        }

        private bool ParseInParens()
        {
            SkipWhitespace();
            if (i < text.Length && char.IsLetter(text[i]))
            {
                // A bare function term: name(args) - the function
                // carries its own parentheses.
                int nameStart = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '-' or '_')) i++;
                var fname = text[nameStart..i];
                SkipWhitespace();
                if (i < text.Length && text[i] == '(')
                {
                    int fdepth = 0, fj = i;
                    while (fj < text.Length)
                    {
                        char fc = text[fj];
                        if (fc is '"' or '\'') { fj = SkipString(text, fj); continue; }
                        if (fc == '(') fdepth++;
                        else if (fc == ')' && --fdepth == 0) break;
                        fj++;
                    }
                    if (fj >= text.Length) { Failed = true; return false; }
                    var farg = text[(i + 1)..fj].Trim();
                    i = fj + 1;
                    return EvaluateFunction(fname.ToLowerInvariant(), farg);
                }
                Failed = true; return false;
            }
            if (i >= text.Length || text[i] != '(') { Failed = true; return false; }
            int start = i;
            int depth = 0, j = i;
            while (j < text.Length)
            {
                char c = text[j];
                if (c is '"' or '\'') { j = SkipString(text, j); continue; }
                if (c == '(') depth++;
                else if (c == ')' && --depth == 0) break;
                j++;
            }
            if (j >= text.Length) { Failed = true; return false; }
            var inner = text[(start + 1)..j].Trim();
            i = j + 1;
            return EvaluateInner(inner);
        }

        private bool EvaluateInner(string inner)
        {
            if (inner.Length == 0) { Failed = true; return false; }
            // A parenthesised group inside the parens: a nested
            // condition in its own right.
            if (inner.StartsWith('(')) return new Parser(inner, diagnostic).ParseConditionFull();
            // A function term: selector(...), font-format(...),
            // font-tech(...). Any other function is a general
            // enclosed term this engine cannot answer: false.
            int paren = inner.IndexOf('(');
            if (paren > 0 && inner.EndsWith(')') && inner[..paren].All(c => char.IsLetterOrDigit(c) || c is '-' or '_'))
                return EvaluateFunction(inner[..paren].ToLowerInvariant(), inner[(paren + 1)..^1].Trim());
            // A nested condition: "not ..." or a top-level and/or
            // chain inside the parens.
            if (StartsWithWord(inner, "not") || HasTopLevelCombinator(inner))
                return new Parser(inner, diagnostic).ParseConditionFull();
            // A declaration: split at the first top-level colon.
            int colon = TopLevelColon(inner);
            if (colon > 0) return EvaluateDeclaration(inner[..colon], inner[(colon + 1)..], diagnostic);
            // A bare identifier or anything else: not a valid
            // supports term in this grammar.
            Failed = true;
            return false;
        }

        private bool EvaluateFunction(string name, string argument)
        {
            switch (name)
            {
                case "selector":
                    try { BrowserSelector.Parse(argument); return true; }
                    catch (FormatException) { return false; }
                case "font-format":
                case "font-tech":
                    diagnostic?.Invoke($"@supports {name}(...) cannot be answered by this engine's font stack: treated as not satisfied");
                    return false;
                default:
                    return false;
            }
        }

        private bool ParseConditionFull()
        {
            var value = ParseCondition();
            if (!AtEnd) Failed = true;
            return value;
        }

        private static bool StartsWithWord(string s, string word) =>
            s.Length > word.Length && s.StartsWith(word, StringComparison.OrdinalIgnoreCase)
            && char.IsWhiteSpace(s[word.Length]);

        private static bool HasTopLevelCombinator(string s)
        {
            int depth = 0;
            for (int k = 0; k < s.Length; k++)
            {
                char c = s[k];
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (depth == 0 && char.IsWhiteSpace(c))
                {
                    var rest = s[(k + 1)..];
                    if (StartsWithWord(rest, "and") || StartsWithWord(rest, "or")) return true;
                }
            }
            return false;
        }

        private static int TopLevelColon(string s)
        {
            int depth = 0;
            for (int k = 0; k < s.Length; k++)
            {
                char c = s[k];
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == ':' && depth == 0) return k;
            }
            return -1;
        }

        private static int SkipString(string s, int at)
        {
            char quote = s[at];
            int j = at + 1;
            while (j < s.Length && s[j] != quote) { if (s[j] == '\\') j++; j++; }
            return Math.Min(j + 1, s.Length);
        }
    }
}
