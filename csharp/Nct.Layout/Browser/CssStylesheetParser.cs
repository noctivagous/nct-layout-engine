namespace Nct.Layout.Browser;

/// <summary>
/// CSS text → CssStylesheet: the subset of CSS Syntax Level 3 the cascade
/// consumes. Style rules with comma-separated selector lists; declarations
/// parsed tolerantly (a bad declaration is dropped with a diagnostic, per CSS
/// error handling, instead of failing the block). Comments and strings are
/// honoured while scanning. At-rules (@media, @import, @font-face, …) are
/// skipped with a diagnostic in v1 — none are evaluated yet. Unsupported
/// selectors are dropped per-selector with a diagnostic; the rest of the rule
/// still applies.
/// </summary>
public static class CssStylesheetParser
{
    public static CssStylesheet Parse(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        var sheet = new CssStylesheet();
        var text = StripComments(css, sheet);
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
            if (prelude.StartsWith('@'))
            {
                sheet.AddDiagnostic($"at-rule skipped (not evaluated in v1): {FirstLine(prelude)}");
                continue;
            }
            if (prelude.Length == 0) { sheet.AddDiagnostic("rule with an empty selector skipped"); continue; }
            var declarations = ParseDeclarationsTolerant(block, sheet);
            if (declarations.Length == 0) continue;
            foreach (var selectorText in SplitTopLevel(prelude, ','))
            {
                var selector = selectorText.Trim();
                if (selector.Length == 0) continue;
                try { sheet.AddRule(new(BrowserSelector.Parse(selector, sheet.NextOrder()), declarations)); }
                catch (FormatException ex) { sheet.AddDiagnostic($"selector skipped: '{selector}' ({ex.Message})"); }
            }
        }
        return sheet;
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
            var property = declaration[..colon].Trim().ToLowerInvariant();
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
