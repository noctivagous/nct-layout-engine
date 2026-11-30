namespace Nct.Layout.Browser;

public sealed record CssDeclaration(string Property, string Value, bool Important = false);

public sealed record CssRule(BrowserSelector Selector, IReadOnlyList<CssDeclaration> Declarations);

/// <summary>An ordered set of parsed rules. Selector order is assigned on Add and drives the cascade's source-order tiebreak.</summary>
public sealed class CssStylesheet
{
    private readonly List<CssRule> rules = [];
    private int nextOrder;
    public IReadOnlyList<CssRule> Rules => rules.AsReadOnly();
    public CssStylesheet Add(string selector, params CssDeclaration[] declarations)
    { rules.Add(new(BrowserSelector.Parse(selector, nextOrder++), declarations)); return this; }
    public CssStylesheet Add(string selector, string declarations) => Add(selector, ParseDeclarations(declarations));
    /// <summary>Parses a declaration block or an inline style attribute. Property names are ASCII-lowercased; a trailing !important is recognised.</summary>
    public static CssDeclaration[] ParseDeclarations(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new List<CssDeclaration>();
        foreach (var part in source.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = part.IndexOf(':'); if (colon < 1) throw new FormatException($"Invalid declaration '{part}'.");
            var property = part[..colon].Trim().ToLowerInvariant(); var value = part[(colon + 1)..].Trim(); bool important = false;
            if (value.EndsWith("!important", StringComparison.OrdinalIgnoreCase)) { important = true; value = value[..^"!important".Length].Trim(); }
            if (property.Length == 0 || value.Length == 0) throw new FormatException($"Invalid declaration '{part}'.");
            result.Add(new(property, value, important));
        }
        return result.ToArray();
    }
    /// <summary>A minimal user-agent stylesheet: display defaults only. Selector lists are unsupported, so tags are added one rule at a time.</summary>
    public static CssStylesheet CreateUserAgent()
    {
        var sheet = new CssStylesheet();
        foreach (var tag in new[] { "html", "body", "div", "p", "section", "article", "header", "footer", "nav", "main", "aside", "ul", "ol", "li", "h1", "h2", "h3", "h4", "h5", "h6", "form", "blockquote", "pre", "figure", "figcaption", "dl", "dt", "dd", "fieldset", "address" })
            sheet.Add(tag, "display: block");
        sheet.Add("table", "display: table");
        foreach (var tag in new[] { "head", "title", "meta", "link", "script", "style", "template", "base" })
            sheet.Add(tag, "display: none");
        sheet.Add("tr", "display: table-row");
        foreach (var tag in new[] { "td", "th" }) sheet.Add(tag, "display: table-cell");
        foreach (var tag in new[] { "thead", "tbody", "tfoot" }) sheet.Add(tag, "display: table-row-group");
        return sheet;
    }
}

/// <summary>The cascaded, inherited result for one element. Values are unresolved strings; typed resolution happens through CssValues at layout time.</summary>
public sealed class ComputedStyle(IReadOnlyDictionary<string, string> values)
{
    public IReadOnlyDictionary<string, string> Values => values;
    public string? Get(string property) => values.TryGetValue(property.ToLowerInvariant(), out var value) ? value : null;
}

/// <summary>
/// Whole-document cascade over the live managed document: author rules, inline styles, !important tiers,
/// specificity and stylesheet order, then inheritance and initial values. Matching is recomputed from the
/// current tree on every call; there is no cache to invalidate.
/// </summary>
public static class Cascade
{
    public static readonly IReadOnlySet<string> InheritedProperties = new HashSet<string>(StringComparer.Ordinal)
    { "color", "font-family", "font-size", "font-style", "font-weight", "line-height", "text-align", "visibility", "white-space", "cursor", "list-style-type" };

    public static IReadOnlyDictionary<string, ComputedStyle> Compute(BrowserDocument document, CssStylesheet stylesheet, IReadOnlyDictionary<string, string>? initialValues = null)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(stylesheet);
        var matches = stylesheet.Rules.Select(rule => (rule, ids: new HashSet<string>(rule.Selector.QueryAll(document, document.DocumentNode).Select(n => n.Id)))).ToArray();
        var result = new Dictionary<string, ComputedStyle>(StringComparer.Ordinal);
        // Descendants is preorder, so an element's parent is always computed before the element itself.
        foreach (var element in document.Descendants(document.DocumentNode).Where(n => n.Kind == BrowserNodeKind.Element))
        {
            var winners = new Dictionary<string, (int Tier, SelectorSpecificity Specificity, int Order, int Sequence, string Value)>(StringComparer.Ordinal);
            int sequence = 0;
            void Offer(CssDeclaration declaration, int tier, SelectorSpecificity specificity, int order)
            {
                var property = declaration.Property.ToLowerInvariant();
                var seq = sequence++;
                (int, SelectorSpecificity, int, int) key = (tier, specificity, order, seq);
                if (!winners.TryGetValue(property, out var current) ||
                    key.CompareTo((current.Tier, current.Specificity, current.Order, current.Sequence)) > 0)
                    winners[property] = (tier, specificity, order, seq, declaration.Value);
            }
            foreach (var (rule, ids) in matches)
                if (ids.Contains(element.Id))
                    foreach (var declaration in rule.Declarations) Offer(declaration, declaration.Important ? 2 : 0, rule.Selector.Specificity, rule.Selector.StylesheetOrder);
            var inline = element.GetAttribute("style");
            if (inline is not null)
            {
                var declarations = CssStylesheet.ParseDeclarations(inline);
                for (int i = 0; i < declarations.Length; i++) Offer(declarations[i], declarations[i].Important ? 3 : 1, new(0, 0, 0), i);
            }
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (initialValues is not null) foreach (var (property, value) in initialValues) values[property.ToLowerInvariant()] = value;
            var parent = element.Parent;
            if (parent is not null && result.TryGetValue(parent.Id, out var parentStyle))
                foreach (var property in InheritedProperties)
                    if (parentStyle.Get(property) is { } inherited) values[property] = inherited;
            foreach (var (property, winner) in winners) values[property] = winner.Value;
            result.Add(element.Id, new(values));
        }
        return result;
    }
}
