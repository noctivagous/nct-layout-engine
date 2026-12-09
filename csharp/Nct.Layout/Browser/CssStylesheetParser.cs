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
/// (CssSupports) and recorded on each rule. @import rules in
/// their valid position -- ahead of every other rule except
/// @charset rules and @layer statements -- are recorded on the
/// sheet, and when the parse is given an import resolver the
/// imported sheet is spliced in at the import's position under
/// the import's own layer / supports / media conditions (see
/// ParseImported); an @import anywhere else is ignored, per CSS
/// Cascading. Other at-rules
/// (@container, ...) are skipped with a diagnostic. Unsupported selectors are dropped
/// per-selector with a diagnostic; the rest of the rule still applies.
/// </summary>
public static class CssStylesheetParser
{
    public static CssStylesheet Parse(string css) => ParseCore(css, null, null, null, null, null);

    /// <summary>Parses a fetched stylesheet and stamps the URL
    /// it was fetched from as the sheet's base for relative-URL
    /// resolution (see CssStylesheet.BaseUri).</summary>
    public static CssStylesheet Parse(string css, Uri? baseUri) => ParseCore(css, baseUri, null, null, null, null);

    /// <summary>Parses a stylesheet, resolving its @import rules
    /// through <paramref name="importResolver"/>: for each valid
    /// import the resolver returns the imported sheet, already
    /// parsed with ParseImported under the import's conditions,
    /// and its rules, font faces, layer order and diagnostics
    /// splice into this sheet at the import's position. A null
    /// return (unfetchable, cyclic, refused) splices nothing
    /// and leaves a diagnostic on this sheet.</summary>
    public static CssStylesheet Parse(string css, Uri? baseUri, Func<CssImportRule, CssStylesheet?>? importResolver, string? sheetKey = null) =>
        ParseCore(css, baseUri, null, null, null, importResolver, sheetKey);

    /// <summary>Parses the text of a sheet pulled in by an
    /// @import: the import's layer / supports / media conditions
    /// become the sheet's initial context, so every rule the
    /// sheet produces carries them (its own nested blocks
    /// AND-combine on top), and the layer the import names is
    /// registered first in the sheet's layer order.</summary>
    public static CssStylesheet ParseImported(string css, Uri? baseUri, CssImportRule import, Func<CssImportRule, CssStylesheet?>? importResolver, string? sheetKey = null) =>
        ParseCore(css, baseUri, import.Media, import.Layer, import.Supports, importResolver, sheetKey);

    private static CssStylesheet ParseCore(string css, Uri? baseUri, CssMediaCondition? media, string? layer, CssSupportsCondition? supports, Func<CssImportRule, CssStylesheet?>? importResolver, string? sheetKey = null)
    {
        ArgumentNullException.ThrowIfNull(css);
        var sheet = new CssStylesheet { BaseUri = baseUri, AnonymousLayerKey = sheetKey ?? "" };
        if (layer is not null) sheet.RegisterLayer(layer);
        var text = StripComments(css, sheet);
        ParseRuleList(text, sheet, media, layer, supports, topLevel: true, importResolver);
        return sheet;
    }

    private static void ParseRuleList(string text, CssStylesheet sheet, CssMediaCondition? media, string? layer, CssSupportsCondition? supports, bool topLevel, Func<CssImportRule, CssStylesheet?>? importResolver)
    {
        // The @import window (CSS Cascading 5): at a sheet's top
        // level an import stays valid only while nothing but
        // @charset rules, @layer statements and other imports
        // has been seen; the first style rule, block at-rule or
        // other statement closes it, and a later @import is
        // ignored. Inside a block an @import is never valid.
        var importWindowOpen = topLevel;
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
                if (IsAtRule(prelude, "@charset"))
                {
                    // The text is already decoded, so a charset
                    // rule has nothing left to declare; it may
                    // precede imports and never closes the window.
                    continue;
                }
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
                if (IsAtRule(prelude, "@import"))
                {
                    if (!topLevel) sheet.AddDiagnostic("@import ignored: imports are only valid at the top level of a stylesheet");
                    else if (!importWindowOpen) sheet.AddDiagnostic("@import ignored: an @import rule must precede all other rules in its stylesheet");
                    else ProcessImport(prelude, sheet, media, layer, supports, importResolver);
                    continue;
                }
                if (prelude.StartsWith('@')) sheet.AddDiagnostic($"at-rule without a block skipped: {FirstLine(prelude)}");
                if (prelude.Length > 0) importWindowOpen = false;
                continue;
            }
            i++; // consume '{'
            importWindowOpen = false;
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
                if (condition is not null) ParseRuleList(block, sheet, media is null ? condition : media.And(condition), layer, supports, topLevel: false, importResolver);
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
                ParseRuleList(block, sheet, media, blockLayer, supports, topLevel: false, importResolver);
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
                ParseRuleList(block, sheet, media, layer, supports is null ? condition : supports.And(condition), topLevel: false, importResolver);
                continue;
            }
            if (prelude.StartsWith("@font-face", StringComparison.OrdinalIgnoreCase) && (prelude.Length == 10 || char.IsWhiteSpace(prelude[10])))
            {
                ParseFontFace(block, sheet, media, supports);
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

    /// <summary>True when a prelude is the named at-rule: the
    /// name followed by the end of the prelude, whitespace, a
    /// string or a parenthesis.</summary>
    private static bool IsAtRule(string prelude, string name) =>
        prelude.StartsWith(name, StringComparison.OrdinalIgnoreCase) &&
        (prelude.Length == name.Length || char.IsWhiteSpace(prelude[name.Length]) || prelude[name.Length] is '"' or '\'' or '(');

    /// <summary>Handles one @import in its valid position: the
    /// rule is recorded on the sheet, and when this parse has an
    /// import resolver the imported sheet is spliced in at this
    /// point -- its layer order registered, its font faces and
    /// rules appended in order (they already carry the import's
    /// conditions: the resolver parses the imported text with
    /// ParseImported), its diagnostics carried over. Without a
    /// resolver the import is recorded and diagnosed, not
    /// resolved. The recorded (and resolver-handed) rule is the
    /// import COMPOSED with the conditional context this sheet
    /// itself was parsed under (its own import's conditions, the
    /// ParseRuleList context at the top level): a nested import
    /// whose enclosing import carried a media or supports
    /// condition used to lose that condition at the second
    /// level, because the inner import was recorded bare
    /// (section 197; the generalisation gate's Q2).</summary>
    private static void ProcessImport(string prelude, CssStylesheet sheet, CssMediaCondition? media, string? layer, CssSupportsCondition? supports, Func<CssImportRule, CssStylesheet?>? importResolver)
    {
        var import = ParseImportPrelude(prelude, sheet);
        if (import is null) return;
        import = import.ComposeInside(media, layer, supports);
        sheet.AddImport(import);
        if (importResolver is null)
        {
            sheet.AddDiagnostic($"@import not resolved (this parse has no import resolver): '{import.Url}'");
            return;
        }
        var imported = importResolver(import);
        if (imported is null)
        {
            sheet.AddDiagnostic($"@import not loaded: '{import.Url}'");
            return;
        }
        foreach (var name in imported.LayerOrder) sheet.RegisterLayer(name);
        foreach (var face in imported.FontFaces) sheet.AddFontFace(face);
        foreach (var rule in imported.Rules) sheet.AddRule(rule);
        foreach (var diagnostic in imported.Diagnostics) sheet.AddDiagnostic(diagnostic);
    }

    /// <summary>Parses an @import prelude: a url() or a string,
    /// then the optional layer (a bare "layer" keyword mints an
    /// anonymous layer of its own; layer(name) names one), the
    /// optional supports(...) condition, and the media query
    /// list that remains. The grammar fixes that order; the
    /// scan tolerates the layer and supports parts in either.
    /// Null, with a diagnostic, when the prelude carries no
    /// usable URL or an unparseable media list.</summary>
    private static CssImportRule? ParseImportPrelude(string prelude, CssStylesheet sheet)
    {
        var rest = prelude["@import".Length..].Trim();
        string? url;
        if (rest.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            url = ExtractCssUrl(rest);
            var close = rest.IndexOf(')');
            rest = close >= 0 ? rest[(close + 1)..].Trim() : "";
        }
        else if (rest.Length > 0 && (rest[0] == '"' || rest[0] == '\''))
        {
            int end = 1;
            while (end < rest.Length)
            {
                if (rest[end] == '\\') { end += 2; continue; }
                if (rest[end] == rest[0]) break;
                end++;
            }
            if (end >= rest.Length) { sheet.AddDiagnostic($"@import dropped: unterminated string in '{FirstLine(prelude)}'"); return null; }
            url = Unquote(rest[..(end + 1)]);
            rest = rest[(end + 1)..].Trim();
        }
        else
        {
            sheet.AddDiagnostic($"@import dropped: no URL in '{FirstLine(prelude)}'");
            return null;
        }
        if (string.IsNullOrEmpty(url)) { sheet.AddDiagnostic($"@import dropped: empty URL in '{FirstLine(prelude)}'"); return null; }

        CssSupportsCondition? supports = null;
        var supportsAt = FindTopLevelCall(rest, "supports");
        if (supportsAt >= 0)
        {
            var (content, after) = ExtractCall(rest, supportsAt);
            supports = EvaluateImportSupports(content, sheet);
            rest = (rest[..supportsAt] + " " + rest[after..]).Trim();
        }

        string? layer = null;
        var layerCallAt = FindTopLevelCall(rest, "layer");
        if (layerCallAt >= 0)
        {
            var (content, after) = ExtractCall(rest, layerCallAt);
            var name = content.Trim();
            if (name.Length == 0) { sheet.AddDiagnostic($"@import dropped: empty layer name in '{FirstLine(prelude)}'"); return null; }
            layer = name;
            rest = (rest[..layerCallAt] + " " + rest[after..]).Trim();
        }
        else if (FindTopLevelWord(rest, "layer") is var wordAt && wordAt >= 0)
        {
            layer = sheet.NextAnonymousLayerName();
            rest = (rest[..wordAt] + " " + rest[(wordAt + "layer".Length)..]).Trim();
        }

        CssMediaCondition? media = null;
        if (rest.Length > 0)
        {
            media = ParseMediaCondition(rest, sheet);
            if (media is null)
            {
                sheet.AddDiagnostic($"@import dropped: media query not understood in '{FirstLine(prelude)}'");
                return null;
            }
        }
        return new(url, layer, supports, media);
    }

    /// <summary>Evaluates an @import's supports() argument.
    /// The @import grammar also admits a bare declaration
    /// there -- supports(display: block) -- where the
    /// @supports rule grammar wants the parenthesised term;
    /// Chrome accepts the bare form (fixture-measured), so
    /// it is wrapped for the shared evaluator.</summary>
    private static CssSupportsCondition EvaluateImportSupports(string content, CssStylesheet sheet)
    {
        var trimmed = content.Trim();
        return CssSupports.Evaluate(IsBareDeclaration(trimmed) ? "(" + trimmed + ")" : content, sheet.AddDiagnostic);
    }

    /// <summary>True when the text is a bare declaration:
    /// a property name and a top-level colon, with no leading
    /// parenthesis or combinator.</summary>
    private static bool IsBareDeclaration(string text)
    {
        if (text.StartsWith('(')) return false;
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == ':' && depth == 0)
            {
                var property = text[..i].Trim();
                return property.Length > 0 && property.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_');
            }
        }
        return false;
    }

    /// <summary>Finds a top-level (parenthesis depth 0) call
    /// "name (" in a prelude tail: the index of the name, or
    /// -1. The name must stand alone -- not glued to a longer
    /// identifier -- and be followed by '(' after optional
    /// whitespace.</summary>
    private static int FindTopLevelCall(string text, string name)
    {
        int depth = 0, i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c is '"' or '\'') { SkipString(text, ref i); continue; }
            if (c == '(') { depth++; i++; continue; }
            if (c == ')') { depth = Math.Max(0, depth - 1); i++; continue; }
            if (depth == 0 && (i == 0 || !IsIdentifierChar(text[i - 1])) &&
                text.AsSpan(i).StartsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                int j = i + name.Length;
                while (j < text.Length && char.IsWhiteSpace(text[j])) j++;
                if (j < text.Length && text[j] == '(') return i;
            }
            i++;
        }
        return -1;
    }

    /// <summary>Finds a top-level bare word (not a call): the
    /// index of the word, or -1.</summary>
    private static int FindTopLevelWord(string text, string word)
    {
        int depth = 0, i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c is '"' or '\'') { SkipString(text, ref i); continue; }
            if (c == '(') { depth++; i++; continue; }
            if (c == ')') { depth = Math.Max(0, depth - 1); i++; continue; }
            if (depth == 0 && (i == 0 || !IsIdentifierChar(text[i - 1])) &&
                text.AsSpan(i).StartsWith(word, StringComparison.OrdinalIgnoreCase) &&
                (i + word.Length >= text.Length || !IsIdentifierChar(text[i + word.Length])))
                return i;
            i++;
        }
        return -1;
    }

    private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c is '-' or '_';

    /// <summary>Extracts a call's argument text: given the
    /// index of the call's name, returns the text inside its
    /// parentheses and the index just past the closing
    /// parenthesis (or the end of the text when unbalanced).</summary>
    private static (string Content, int After) ExtractCall(string text, int nameIndex)
    {
        int open = text.IndexOf('(', nameIndex);
        int depth = 0, i = open;
        while (i < text.Length)
        {
            char c = text[i];
            if (c is '"' or '\'') { SkipString(text, ref i); continue; }
            if (c == '(') depth++;
            else if (c == ')') { depth--; if (depth == 0) return (text[(open + 1)..i], i + 1); }
            i++;
        }
        return (text[(open + 1)..], text.Length);
    }

    /// <summary>Parses one @font-face block's descriptors into a
    /// font-face rule on the sheet. A rule without a family or
    /// without any url() source is dropped with a diagnostic.
    /// The face carries the conditional context it was declared
    /// under (the current @media / @supports context, which at a
    /// sheet's top level is its import context): a face declared
    /// under a failing condition used to be collected
    /// unconditionally, because faces are not cascade rules and
    /// nothing else records their context (section 197).</summary>
    private static void ParseFontFace(string block, CssStylesheet sheet, CssMediaCondition? media, CssSupportsCondition? supports)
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
        // The rule carries the declaring sheet's own URL: a face
        // spliced in from an @imported sheet must keep resolving
        // its sources against that sheet, not the importing one.
        sheet.AddFontFace(new(family, sources, weightMin, weightMax, style, unicodeRange, sheet.BaseUri, media, supports));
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
    /// <summary>Splits a media query into its "and"-joined parts
    /// at parenthesis depth zero. The keyword is an identifier
    /// token: it may abut a closing parenthesis with no whitespace
    /// -- "(min-width: 20em)and (min-width: 40.0625em)", the form
    /// gov.uk's homepage stylesheet uses (section 271) -- which
    /// the old whitespace-bounded split missed, gluing the two
    /// conditions into one garbage feature whose rule then never
    /// matched. An "and" immediately followed by "(" is a
    /// function token, not the keyword (Chrome rejects "and("
    /// queries too, measured on the same fixtures), and an "and"
    /// inside parentheses -- a value such as landscape -- is
    /// never a join.</summary>
    private static IEnumerable<string> SplitMediaAnd(string query)
    {
        static bool IsIdentChar(char c) => char.IsLetterOrDigit(c) || c is '-' or '_';
        int depth = 0, start = 0;
        for (int i = 0; i < query.Length; i++)
        {
            char c = query[i];
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (depth == 0 && (c is 'a' or 'A')
                && i + 3 < query.Length
                && string.Compare(query, i, "and", 0, 3, StringComparison.OrdinalIgnoreCase) == 0
                && (i == 0 || !IsIdentChar(query[i - 1]))
                && !IsIdentChar(query[i + 3]) && query[i + 3] != '(')
            {
                yield return query[start..i];
                start = i + 3;
                i += 2;
            }
        }
        yield return query[start..];
    }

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
            var ranges = new List<(string, string, string)>();
            bool valid = true;
            foreach (var rawPart in SplitMediaAnd(query))
            {
                var part = rawPart.Trim();
                if (part.StartsWith('(') && part.EndsWith(')'))
                {
                    var inner = part[1..^1];
                    if (inner.Contains('<') || inner.Contains('>') || inner.Contains('='))
                    {
                        // A Media Queries 4 range form: operands
                        // and comparison operators alternate --
                        // (width > 400px), (400px < width),
                        // (400px <= width <= 1200px). A
                        // value-first comparison flips its
                        // operator onto the feature. (Leads
                        // backlog block B item 3: these forms
                        // previously failed the colon test below
                        // and the whole condition was dropped, so
                        // MDN's (width > 1044px) navigation rules
                        // never applied at any width.)
                        var pieces = System.Text.RegularExpressions.Regex.Split(inner, @"(<=|>=|<|>|=)")
                            .Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
                        static bool IsOperator(string p) => p is "<" or "<=" or ">" or ">=" or "=";
                        static bool IsFeatureName(string p) => p.Length > 0 && char.IsLetter(p[0]) && p.All(c => char.IsLetterOrDigit(c) || c == '-');
                        static string Flip(string op) => op switch { "<" => ">", "<=" => ">=", ">" => "<", ">=" => "<=", _ => "=" };
                        if (pieces.Length == 3 && IsOperator(pieces[1]))
                        {
                            if (IsFeatureName(pieces[0]) && !IsFeatureName(pieces[2]))
                                ranges.Add((pieces[0].ToLowerInvariant(), pieces[1], pieces[2]));
                            else if (IsFeatureName(pieces[2]) && !IsFeatureName(pieces[0]))
                                ranges.Add((pieces[2].ToLowerInvariant(), Flip(pieces[1]), pieces[0]));
                            else { valid = false; break; }
                        }
                        else if (pieces.Length == 5 && IsOperator(pieces[1]) && IsOperator(pieces[3]) && IsFeatureName(pieces[2]))
                        {
                            ranges.Add((pieces[2].ToLowerInvariant(), Flip(pieces[1]), pieces[0]));
                            ranges.Add((pieces[2].ToLowerInvariant(), pieces[3], pieces[4]));
                        }
                        else { valid = false; break; }
                    }
                    else
                    {
                        int colon = inner.IndexOf(':');
                        if (colon < 1)
                        {
                            // A bare feature in parentheses is the
                            // boolean context: (width) holds when
                            // the feature's value is not zero.
                            var bare = inner.Trim().ToLowerInvariant();
                            if (bare.Length > 0 && bare.All(c => char.IsLetterOrDigit(c) || c == '-'))
                                ranges.Add((bare, "bool", ""));
                            else { valid = false; break; }
                        }
                        else features.Add((inner[..colon].Trim().ToLowerInvariant(), inner[(colon + 1)..].Trim()));
                    }
                }
                else if (mediaType is null && part.Length > 0 && part.All(c => char.IsLetter(c) || c == '-')) mediaType = part.ToLowerInvariant();
                else { valid = false; break; }
            }
            if (!valid) { sheet.AddDiagnostic($"media query not understood: '{FirstLine(query)}'"); return null; }
            alternatives.Add(new(mediaType, features, negated, ranges));
        }
        return alternatives.Count == 0 ? null : new(alternatives);
    }

    internal static string FirstLine(string text) => text.Length <= 60 ? text : text[..60] + "…";

    private static CssDeclaration[] ParseDeclarationsTolerant(string block, CssStylesheet sheet)
    {
        var declarations = CssStylesheet.ParseDeclarations(block, sheet.AddDiagnostic);
        // url() targets in a stylesheet resolve against the
        // stylesheet's own base URI (an imported sheet's rules
        // against the imported sheet, a style element's against
        // the document), never against the document the sheet
        // happens to style -- so they are absolutized here, at
        // parse time, and every downstream consumer (the cascade,
        // the computed-style API, resource collection) sees the
        // resolved form. Inline style attributes do not pass
        // through here: their urls keep resolving against the
        // document at use. Same-document references (url(#id))
        // and non-hierarchical targets (data:) are left alone.
        if (sheet.BaseUri is { } baseUri)
        {
            for (int i = 0; i < declarations.Length; i++)
                if (declarations[i].Value.Contains("url(", StringComparison.OrdinalIgnoreCase))
                    declarations[i] = declarations[i] with { Value = AbsolutizeUrls(declarations[i].Value, baseUri) };
        }
        return declarations;
    }

    /// <summary>Rewrites each url(...) target in a declaration
    /// value against the stylesheet's base URI, preserving the
    /// rest of the value byte for byte.</summary>
    private static string AbsolutizeUrls(string value, Uri baseUri)
    {
        var result = new System.Text.StringBuilder(value.Length + 32);
        int i = 0;
        while (i < value.Length)
        {
            int at = value.IndexOf("url(", i, StringComparison.OrdinalIgnoreCase);
            if (at < 0) { result.Append(value, i, value.Length - i); break; }
            result.Append(value, i, at - i);
            int depth = 0, j = at + 3; char quote = '\0'; int end = -1;
            for (; j < value.Length; j++)
            {
                var c = value[j];
                if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
                if (c is '\'' or '"') { quote = c; continue; }
                if (c == '(') depth++;
                else if (c == ')' && --depth == 0) { end = j; break; }
            }
            if (end < 0) { result.Append(value, at, value.Length - at); break; }
            var inner = value[(at + 4)..end].Trim();
            if (inner.Length >= 2 && (inner[0] is '\'' or '"') && inner[^1] == inner[0]) inner = inner[1..^1];
            if (inner.Length == 0 || inner.StartsWith('#') || !Uri.TryCreate(baseUri, inner, out var absolute))
            {
                result.Append(value, at, end - at + 1);
            }
            else
            {
                result.Append("url(\"");
                result.Append(absolute.AbsoluteUri);
                result.Append("\")");
            }
            i = end + 1;
        }
        return result.ToString();
    }

    /// <summary>Splits on a separator that appears outside strings and parentheses.</summary>
    internal static IEnumerable<string> SplitTopLevel(string text, char separator)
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
