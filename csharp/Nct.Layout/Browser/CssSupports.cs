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
        "align-content", "align-items", "align-self", "background", "background-attachment", "background-color",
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
        "table-layout", "text-align", "top", "transform", "transform-origin", "vertical-align",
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
