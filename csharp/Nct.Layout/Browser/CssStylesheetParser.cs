namespace Nct.Layout.Browser;

/// <summary>
/// CSS text → CssStylesheet: the subset of CSS Syntax Level 3 the cascade
/// consumes. Style rules with comma-separated selector lists; declarations
/// parsed tolerantly (a bad declaration is dropped with a diagnostic, per CSS
/// error handling, instead of failing the block). Comments and strings are
/// honoured while scanning. @media blocks are parsed into media-conditioned
/// rules (width/height features, media types, and-joined terms with
/// leading only/not modifiers; nested
/// @media AND-combines). @font-face blocks are parsed into font-face
/// rules on the sheet. @layer statements register cascade-layer
/// order and @layer blocks parse their rules under that layer
/// (nested layers compose dotted paths; an unnamed block is an
/// anonymous layer). @supports blocks are parsed into
/// supports-conditioned rules: the condition is evaluated once at
/// parse time against the engine's implementation registry
/// (CssSupports) and recorded on each rule. Other at-rules
/// (@import, @container, …) are skipped with a diagnostic. Unsupported selectors are dropped
/// per-selector with a diagnostic; the rest of the rule still applies.
/// </summary>
public static class CssStylesheetParser
{
    public static CssStylesheet Parse(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        var sheet = new CssStylesheet();
        var text = StripComments(css, sheet);
        ParseRuleList(text, sheet, null, null, null);
        return sheet;
    }

    private static void ParseRuleList(string text, CssStylesheet sheet, CssMediaCondition? media, string? layer, CssSupportsCondition? supports)
    {
        int i = 0;
        while (true)
        {
            SkipWhitespace(text, ref i);
            if (i >= text.Length) break;
            int preludeStart = i;
            int open = ScanTo(text, ref i, '{', ';');
            if (open < 0) break; // trailing text with no block: dropped
            var prelude = text[preludeStart..i].Trim();
            if (text[i] == ';')
            {
                i++;
                if (prelude.StartsWith("@layer", StringComparison.OrdinalIgnoreCase) && (prelude.Length == 6 || char.IsWhiteSpace(prelude[6])))
                {
                    // An @layer statement: establishes layer order
                    // (first mention fixes a layer's position).
                    foreach (var part in SplitTopLevel(prelude[6..], ','))
                    {
                        var name = part.Trim();
                        if (name.Length > 0) sheet.RegisterLayer(layer is null ? name : layer + "." + name);
                    }
                    continue;
                }
                if (prelude.StartsWith('@')) sheet.AddDiagnostic($"at-rule without a block skipped: {FirstLine(prelude)}");
                continue;
            }
            i++; // consume '{'
            int blockStart = i;
            int depth = 1;
            while (i < text.Length && depth > 0)
            {
                char c = text[i];
                if (c is '"' or '\'') { SkipString(text, ref i); continue; }
                if (c == '{') depth++;
                else if (c == '}') depth--;
                i++;
            }
            var block = text[blockStart..(depth == 0 ? i - 1 : i)];
            if (prelude.StartsWith("@media", StringComparison.OrdinalIgnoreCase) && (prelude.Length == 6 || char.IsWhiteSpace(prelude[6]) || prelude[6] == '('))
            {
                var condition = ParseMediaCondition(prelude[6..].Trim(), sheet);
                if (condition is not null) ParseRuleList(block, sheet, media is null ? condition : media.And(condition), layer, supports);
                continue;
            }
            if (prelude.StartsWith("@layer", StringComparison.OrdinalIgnoreCase) && (prelude.Length == 6 || char.IsWhiteSpace(prelude[6])))
            {
                // A layer block: its rules join the named layer (a
                // nested name composes a dotted path; an unnamed
                // block is an anonymous layer of its own). First
                // mention — here or in a statement — fixes the
                // layer's position in the order.
                var name = prelude[6..].Trim();
                string blockLayer;
                if (name.Length == 0) blockLayer = (layer is null ? "" : layer + ".") + sheet.NextAnonymousLayerName();
                else blockLayer = layer is null ? name : layer + "." + name;
                sheet.RegisterLayer(blockLayer);
                ParseRuleList(block, sheet, media, blockLayer, supports);
                continue;
            }
            if (prelude.StartsWith("@supports", StringComparison.OrdinalIgnoreCase) && (prelude.Length == 9 || char.IsWhiteSpace(prelude[9]) || prelude[9] == '('))
            {
                // An @supports block: the condition is evaluated
                // once, here, against the engine's registry and
                // recorded on every rule the block produces (nested
                // @supports AND-combines, like nested @media). An
                // unsatisfied condition still parses its rules - the
                // cascade filters on the recorded verdict - and
                // leaves a diagnostic, so the decision is
                // inspectable from the sheet.
                var condition = CssSupports.Evaluate(prelude[9..].Trim(), sheet.AddDiagnostic);
                if (!condition.Satisfied) sheet.AddDiagnostic($"@supports condition not satisfied: {FirstLine(condition.Text)}");
                ParseRuleList(block, sheet, media, layer, supports is null ? condition : supports.And(condition));
                continue;
            }
            if (prelude.StartsWith("@font-face", StringComparison.OrdinalIgnoreCase) && (prelude.Length == 10 || char.IsWhiteSpace(prelude[10])))
            {
                ParseFontFace(block, sheet);
                continue;
            }
            if (prelude.StartsWith('@'))
            {
                sheet.AddDiagnostic($"at-rule skipped (not evaluated): {FirstLine(prelude)}");
                continue;
            }
            if (prelude.Length == 0) { sheet.AddDiagnostic("rule with an empty selector skipped"); continue; }
            var declarations = ParseDeclarationsTolerant(block, sheet);
            if (declarations.Length == 0) continue;
            foreach (var selectorText in SplitTopLevel(prelude, ','))
            {
                var selector = selectorText.Trim();
                if (selector.Length == 0) continue;
                try { sheet.AddRule(new(BrowserSelector.Parse(selector, sheet.NextOrder()), declarations, media, layer, supports)); }
                catch (FormatException ex) { sheet.AddDiagnostic($"selector skipped: '{selector}' ({ex.Message})"); }
            }
        }
    }

    /// <summary>Parses one @font-face block's descriptors into a
    /// font-face rule on the sheet. A rule without a family or
    /// without any url() source is dropped with a diagnostic.</summary>
    private static void ParseFontFace(string block, CssStylesheet sheet)
    {
        string? family = null;
        var sources = new List<(string, string?)>();
        int weightMin = 400, weightMax = 400;
        string style = "normal";
        string? unicodeRange = null;
        foreach (var declaration in ParseDeclarationsTolerant(block, sheet))
        {
            switch (declaration.Property)
            {
                case "font-family":
                    family = Unquote(declaration.Value.Split(',')[0].Trim());
                    break;
                case "src":
                    foreach (var item in SplitTopLevel(declaration.Value, ','))
                    {
                        var url = ExtractCssUrl(item);
                        if (url is null) continue; // local() and friends: not carried
                        sources.Add((url, ExtractFormat(item)));
                    }
                    break;
                case "font-weight":
                {
                    var parts = declaration.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 1 && TryWeight(parts[0], out var lo)) { weightMin = lo; weightMax = lo; }
                    if (parts.Length >= 2 && TryWeight(parts[1], out var hi)) weightMax = hi;
                    break;
                }
                case "font-style":
                {
                    var token = declaration.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant();
                    if (token is "italic" or "oblique" or "normal") style = token;
                    break;
                }
                case "unicode-range":
                    unicodeRange = declaration.Value;
                    break;
            }
        }
        if (string.IsNullOrEmpty(family)) { sheet.AddDiagnostic("@font-face dropped: no font-family"); return; }
        if (sources.Count == 0) { sheet.AddDiagnostic($"@font-face '{family}' dropped: no url() source"); return; }
        sheet.AddFontFace(new(family, sources, weightMin, weightMax, style, unicodeRange));
    }

    private static bool TryWeight(string token, out int weight)
    {
        weight = 400;
        if (token.Equals("normal", StringComparison.OrdinalIgnoreCase)) { weight = 400; return true; }
        if (token.Equals("bold", StringComparison.OrdinalIgnoreCase)) { weight = 700; return true; }
        return int.TryParse(token, out weight);
    }

    private static string Unquote(string text)
    {
        if (text.Length >= 2 && (text[0] == '"' && text[^1] == '"' || text[0] == '\'' && text[^1] == '\'')) return text[1..^1];
        return text;
    }

    /// <summary>The argument of the first url(...) in a src item,
    /// unquoted; null when the item carries no url().</summary>
    private static string? ExtractCssUrl(string item)
    {
        int at = item.IndexOf("url(", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        int start = at + 4;
        int end = item.IndexOf(')', start);
        if (end < 0) return null;
        return Unquote(item[start..end].Trim());
    }

    /// <summary>The argument of format(...) in a src item, lowercased
    /// and unquoted; null when absent.</summary>
    private static string? ExtractFormat(string item)
    {
        int at = item.IndexOf("format(", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        int start = at + 7;
        int end = item.IndexOf(')', start);
        if (end < 0) return null;
        return Unquote(item[start..end].Trim()).ToLowerInvariant();
    }

    /// <summary>Parses a standalone media query list — a &lt;source&gt;
    /// media attribute or a sizes condition — for evaluation against
    /// a CssMediaContext. Null when the list is not understood (the
    /// caller treats that as not matching).</summary>
    public static CssMediaCondition? TryParseMediaCondition(string source) =>
        ParseMediaCondition(source, new CssStylesheet());

    /// <summary>Parses a media query list. A leading "only" is a
    /// no-op modifier and a leading "not" negates its query.
    /// Returns null (with a diagnostic) when any query is
    /// malformed — the whole block is then dropped.</summary>
    private static CssMediaCondition? ParseMediaCondition(string source, CssStylesheet sheet)
    {
        var alternatives = new List<CssMediaQuery>();
        foreach (var queryText in SplitTopLevel(source, ','))
        {
            var query = queryText.Trim();
            if (query.Length == 0) continue;
            var negated = false;
            if (query.StartsWith("not ", StringComparison.OrdinalIgnoreCase)) { negated = true; query = query[4..].Trim(); }
            else if (query.StartsWith("only ", StringComparison.OrdinalIgnoreCase)) { query = query[5..].Trim(); }
            string? mediaType = null;
            var features = new List<(string, string)>();
            bool valid = true;
            foreach (var rawPart in System.Text.RegularExpressions.Regex.Split(query, @"\s+and\s+", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                var part = rawPart.Trim();
                if (part.StartsWith('(') && part.EndsWith(')'))
                {
                    var inner = part[1..^1];
                    int colon = inner.IndexOf(':');
                    if (colon < 1) { valid = false; break; }
                    features.Add((inner[..colon].Trim().ToLowerInvariant(), inner[(colon + 1)..].Trim()));
                }
                else if (mediaType is null && part.Length > 0 && part.All(c => char.IsLetter(c) || c == '-')) mediaType = part.ToLowerInvariant();
                else { valid = false; break; }
            }
            if (!valid) { sheet.AddDiagnostic($"media query not understood: '{FirstLine(query)}'"); return null; }
            alternatives.Add(new(mediaType, features, negated));
        }
        return alternatives.Count == 0 ? null : new(alternatives);
    }

    private static string FirstLine(string text) => text.Length <= 60 ? text : text[..60] + "…";

    private static CssDeclaration[] ParseDeclarationsTolerant(string block, CssStylesheet sheet)
    {
        var result = new List<CssDeclaration>();
        foreach (var part in SplitTopLevel(block, ';'))
        {
            var declaration = part.Trim();
            if (declaration.Length == 0) continue;
            int colon = declaration.IndexOf(':');
            if (colon < 1) { sheet.AddDiagnostic($"declaration dropped: '{FirstLine(declaration)}'"); continue; }
            var property = CssStylesheet.NormalizeProperty(declaration[..colon].Trim());
            var value = declaration[(colon + 1)..].Trim();
            bool important = false;
            if (value.EndsWith("!important", StringComparison.OrdinalIgnoreCase)) { important = true; value = value[..^"!important".Length].Trim(); }
            if (property.Length == 0 || value.Length == 0) { sheet.AddDiagnostic($"declaration dropped: '{FirstLine(declaration)}'"); continue; }
            result.Add(new(property, value, important));
        }
        return result.ToArray();
    }

    /// <summary>Splits on a separator that appears outside strings and parentheses.</summary>
    private static IEnumerable<string> SplitTopLevel(string text, char separator)
    {
        int start = 0, depth = 0, i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c is '"' or '\'') { SkipString(text, ref i); continue; }
            if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);
            else if (c == separator && depth == 0) { yield return text[start..i]; start = i + 1; }
            i++;
        }
        yield return text[start..];
    }

    /// <summary>Finds the next '{' or ';' outside strings. Returns its index via the
    /// ref cursor, or -1 at end of input.</summary>
    private static int ScanTo(string text, ref int i, char a, char b)
    {
        while (i < text.Length)
        {
            char c = text[i];
            if (c is '"' or '\'') { SkipString(text, ref i); continue; }
            if (c == a || c == b) return i;
            i++;
        }
        return -1;
    }

    private static void SkipString(string text, ref int i)
    {
        char quote = text[i];
        i++;
        while (i < text.Length)
        {
            if (text[i] == '\\') { i += 2; continue; }
            if (text[i] == quote) { i++; return; }
            i++;
        }
    }

    private static void SkipWhitespace(string text, ref int i)
    {
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
    }

    private static string StripComments(string css, CssStylesheet sheet)
    {
        var builder = new System.Text.StringBuilder(css.Length);
        int i = 0;
        while (i < css.Length)
        {
            if (css[i] is '"' or '\'')
            {
                int start = i;
                SkipString(css, ref i);
                builder.Append(css[start..i]);
                continue;
            }
            if (css[i] == '/' && i + 1 < css.Length && css[i + 1] == '*')
            {
                int end = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0) { sheet.AddDiagnostic("unterminated comment; rest of sheet dropped"); break; }
                i = end + 2;
                builder.Append(' ');
                continue;
            }
            builder.Append(css[i]);
            i++;
        }
        return builder.ToString();
    }
}
