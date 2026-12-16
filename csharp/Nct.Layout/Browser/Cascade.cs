namespace Nct.Layout.Browser;

public sealed record CssDeclaration(string Property, string Value, bool Important = false);

public sealed record CssRule(BrowserSelector Selector, IReadOnlyList<CssDeclaration> Declarations, CssMediaCondition? Media = null, string? Layer = null, CssSupportsCondition? Supports = null);

/// <summary>One media query: an optional media type plus and-joined (feature: value) terms.
/// Negated carries a leading "not" (a leading "only" is a no-op and is dropped at parse).
/// Ranges carries the Media Queries 4 range terms (feature, operator,
/// value) the parser reads out of comparison forms -- (width &gt; 400px),
/// (400px &lt;= width &lt;= 1200px) -- plus bare-feature boolean terms
/// ((width), operator "bool"); the classic Features list cannot express
/// either. (Leads backlog block B item 3.)</summary>
public sealed record CssMediaQuery(string? MediaType, IReadOnlyList<(string Feature, string Value)> Features, bool Negated = false, IReadOnlyList<(string Feature, string Op, string Value)>? Ranges = null);

/// <summary>A media condition: alternatives are OR-joined (the comma list).</summary>
public sealed record CssMediaCondition(IReadOnlyList<CssMediaQuery> Alternatives)
{
    /// <summary>AND-combines two conditions (nested @media): every pairing of
    /// alternatives, features concatenated; pairings whose media types conflict drop out.
    /// A pairing involving a negated alternative also drops out — a negation cannot be
    /// distributed over a conjunction in this model, so a "not" query nested inside
    /// another @media matches nothing rather than something wrong.</summary>
    public CssMediaCondition And(CssMediaCondition other)
    {
        var combined = new List<CssMediaQuery>();
        foreach (var a in Alternatives)
            foreach (var b in other.Alternatives)
            {
                if (a.Negated || b.Negated) continue;
                if (a.MediaType is not null && b.MediaType is not null && a.MediaType != b.MediaType) continue;
                combined.Add(new(a.MediaType ?? b.MediaType, [.. a.Features, .. b.Features],
                    Ranges: [.. a.Ranges ?? [], .. b.Ranges ?? []]));
            }
        return new(combined);
    }
}

/// <summary>The environment media queries evaluate against.</summary>
public sealed record CssMediaContext(double ViewportWidth, double ViewportHeight, string MediaType = "screen")
{
    public static CssMediaContext Default => new(1024, 768);

    public bool Matches(CssMediaCondition condition) => condition.Alternatives.Any(MatchesQuery);

    private bool MatchesQuery(CssMediaQuery query)
    {
        var matched = MatchesQueryPositive(query);
        return query.Negated ? !matched : matched;
    }

    private bool MatchesQueryPositive(CssMediaQuery query)
    {
        if (query.MediaType is not null and not "all" && !string.Equals(query.MediaType, MediaType, StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var (feature, value) in query.Features)
        {
            if (!CssCalc.TryParse(value, out var length)) return false;
            var resolved = length.ResolveLength(new(16, 16, null, ViewportWidth, ViewportHeight));
            if (resolved is null) return false;
            bool ok = feature switch
            {
                "width" => Math.Abs(ViewportWidth - resolved.Value) < 0.01,
                "min-width" => ViewportWidth >= resolved.Value - 0.001,
                "max-width" => ViewportWidth <= resolved.Value + 0.001,
                "height" => Math.Abs(ViewportHeight - resolved.Value) < 0.01,
                "min-height" => ViewportHeight >= resolved.Value - 0.001,
                "max-height" => ViewportHeight <= resolved.Value + 0.001,
                _ => false
            };
            if (!ok) return false;
        }
        if (query.Ranges is not null)
        {
            foreach (var (feature, op, value) in query.Ranges)
            {
                double actual = feature switch
                {
                    "width" => ViewportWidth,
                    "height" => ViewportHeight,
                    _ => double.NaN,
                };
                if (double.IsNaN(actual)) return false;
                if (op == "bool") { if (actual <= 0) return false; continue; }
                if (!CssCalc.TryParse(value, out var rangeLength)) return false;
                var rangeResolved = rangeLength.ResolveLength(new(16, 16, null, ViewportWidth, ViewportHeight));
                if (rangeResolved is null) return false;
                bool ok = op switch
                {
                    "<" => actual < rangeResolved.Value,
                    "<=" => actual <= rangeResolved.Value + 0.001,
                    ">" => actual > rangeResolved.Value,
                    ">=" => actual >= rangeResolved.Value - 0.001,
                    "=" => Math.Abs(actual - rangeResolved.Value) < 0.01,
                    _ => false,
                };
                if (!ok) return false;
            }
        }
        return true;
    }
}

/// <summary>Stylesheet origin. In the cascade, author beats user-agent at normal
/// weight regardless of specificity; user-agent !important beats everything.</summary>
public enum CssOrigin { UserAgent, Author }

/// <summary>One @font-face rule: the family it registers, its source
/// candidates in declaration order (url + optional format hint;
/// local() candidates are not carried), the weight range it covers
/// (a single weight is a range of one), and its style
/// (normal/italic/oblique). unicode-range is carried verbatim but
/// not applied in this slice. BaseUri is the URL of the
/// stylesheet that declared the rule (stamped by the parser;
/// null for rules built in code), against which the sources
/// resolve -- for a rule spliced in from an @imported sheet
/// that is the imported sheet's URL, not the importing one's.
/// Media / Supports are the conditional context the rule was
/// declared under (an @media / @supports block, an @import's
/// conditions, or the composition of both -- section 197),
/// stamped by the parser; null when the rule is unconditional.
/// The host fetches and registers only faces whose context
/// admits them.</summary>
public sealed record CssFontFaceRule(string Family, IReadOnlyList<(string Url, string? Format)> Sources, int WeightMin, int WeightMax, string Style, string? UnicodeRange, Uri? BaseUri = null, CssMediaCondition? Media = null, CssSupportsCondition? Supports = null);

/// <summary>One @import rule found in its valid position (ahead of
/// every other rule of its sheet except @charset rules and @layer
/// statements): the URL as written, and the layer / supports / media
/// conditions the import carries. The parser records these on the
/// sheet; a parse given an import resolver fetches each imported
/// sheet through it and splices the sheet's rules in at the import's
/// position, the imported text parsed under these very conditions
/// (CssStylesheetParser.ParseImported), so the conditions ride on
/// the spliced rules themselves.</summary>
public sealed record CssImportRule(string Url, string? Layer, CssSupportsCondition? Supports, CssMediaCondition? Media)
{
    /// <summary>The import's effective context when the import
    /// sits inside another conditional context (its sheet was
    /// itself imported under conditions): the media and supports
    /// conditions AND together and the layers nest as dotted
    /// paths, exactly as if the import's sheet were written at
    /// the outer context's position. The parser composes every
    /// import it records or hands to a resolver with the context
    /// the import's own sheet was parsed under (section 197), so
    /// this record is the one shared provenance + conditional
    /// context representation at every import depth: a resolver
    /// that parses the target with ParseImported under the rule
    /// it is handed gets the complete context, and nothing has
    /// to be reconstructed from flattened text.</summary>
    public CssImportRule ComposeInside(CssMediaCondition? media, string? layer, CssSupportsCondition? supports) => new(
        Url,
        layer is null ? Layer : Layer is null ? layer : layer + "." + Layer,
        supports is null ? Supports : Supports is null ? supports : supports.And(Supports),
        media is null ? Media : Media is null ? media : media.And(Media));
}

/// <summary>An ordered set of parsed rules. Selector order is assigned on Add and drives the cascade's source-order tiebreak.</summary>
public sealed class CssStylesheet
{
    private readonly List<CssRule> rules = [];
    private readonly List<CssFontFaceRule> fontFaces = [];
    private readonly List<CssImportRule> imports = [];
    private readonly List<string> diagnostics = [];
    private readonly List<string> layerOrder = [];
    private int nextOrder;
    private int anonymousLayers;
    public CssOrigin Origin { get; init; } = CssOrigin.Author;
    /// <summary>The URL this sheet was fetched from: the base
    /// against which relative URLs inside the sheet resolve. A
    /// stylesheet's relative URLs resolve against the stylesheet
    /// itself, not against the document that linked it (CSS
    /// Values 4, relative URL resolution). Null for inline
    /// &lt;style&gt; sheets and built sheets, whose base is the
    /// document's own URL; the host stamps it at parse time for
    /// fetched sheets (see CssStylesheetParser.Parse).</summary>
    public Uri? BaseUri { get; internal set; }
    public IReadOnlyList<CssRule> Rules => rules.AsReadOnly();
    /// <summary>Cascade layer names in first-mention order within
    /// this sheet (an @layer statement or the first block using the
    /// name). The cascade merges the sheets' lists in sheet order
    /// into the document's layer order. Anonymous layers appear
    /// under generated names that cannot collide with author
    /// names.</summary>
    public IReadOnlyList<string> LayerOrder => layerOrder.AsReadOnly();
    internal void RegisterLayer(string name)
    {
        if (!layerOrder.Contains(name)) layerOrder.Add(name);
    }
    /// <summary>A generated name segment for an anonymous layer;
    /// the parser composes it into the layer path and registers
    /// the path. Control characters cannot appear in an author
    /// layer name, so collisions are impossible.</summary>
    /// <summary>The host-assigned identity of this sheet's
    /// occurrence (section 198), stamped by the parser from the
    /// parse's sheet key: anonymous-layer names minted in this
    /// sheet carry it, so two sheets in one cascade never mint
    /// the same anonymous-layer name, while the probe and
    /// expansion parses of one sheet (the same key) mint the
    /// same names. Empty for sheets parsed without a key (built
    /// sheets, engine-level parses), whose names keep the
    /// historical per-sheet form.</summary>
    internal string AnonymousLayerKey { get; set; } = "";

    internal string NextAnonymousLayerName() => AnonymousLayerKey.Length == 0
        ? "\u0001anon-" + anonymousLayers++
        : "\u0001anon-" + AnonymousLayerKey + "-" + anonymousLayers++;
    /// <summary>The @font-face rules declared in this sheet, in order.</summary>
    public IReadOnlyList<CssFontFaceRule> FontFaces => fontFaces.AsReadOnly();
    /// <summary>The @import rules declared in this sheet's valid
    /// import position, in order. When the sheet was parsed with
    /// an import resolver, the imported sheets' rules already
    /// stand spliced into Rules at each import's position and
    /// these records are the provenance; when parsed without
    /// one, the imports were not resolved (a diagnostic says
    /// so) and the records are what a resolving host fetches.</summary>
    public IReadOnlyList<CssImportRule> Imports => imports.AsReadOnly();
    internal void AddImport(CssImportRule import) => imports.Add(import);
    /// <summary>Non-fatal problems found while parsing this sheet's text (empty for built sheets).</summary>
    public IReadOnlyList<string> Diagnostics => diagnostics.AsReadOnly();
    /// <summary>Property names are ASCII-lowercased, except custom properties
    /// (--name), whose names are case-sensitive by specification.</summary>
    internal static string NormalizeProperty(string property) => property.StartsWith("--", StringComparison.Ordinal) ? property : property.ToLowerInvariant();
    internal void AddDiagnostic(string diagnostic) => diagnostics.Add(diagnostic);
    internal void AddRule(CssRule rule) => rules.Add(rule);
    internal void AddFontFace(CssFontFaceRule rule) => fontFaces.Add(rule);
    internal int NextOrder() => nextOrder++;
    public CssStylesheet Add(string selector, params CssDeclaration[] declarations)
    { rules.Add(new(BrowserSelector.Parse(selector, nextOrder++), declarations)); return this; }
    public CssStylesheet Add(string selector, string declarations) => Add(selector, ParseDeclarations(declarations));
    /// <summary>Parses a declaration block or an inline style attribute. Property names are ASCII-lowercased; a trailing !important is recognised.
    /// Declaration-level error recovery follows CSS: a malformed declaration (no colon,
    /// an empty property, an empty value) is DROPPED and parsing continues with the next
    /// declaration - it never throws on page input, and an invalid later declaration of a
    /// property leaves an earlier valid one standing. The split is top-level: a ';'
    /// inside a string or parentheses (a data URI, a url(...)) does not end a
    /// declaration. Each drop is reported to the optional diagnostics sink (the
    /// stylesheet parser records them on the sheet). Only malformed declarations
    /// recover; a null source still throws.</summary>
    public static CssDeclaration[] ParseDeclarations(string source, Action<string>? diagnostic = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new List<CssDeclaration>();
        foreach (var part in CssStylesheetParser.SplitTopLevel(source, ';'))
        {
            var declaration = part.Trim();
            if (declaration.Length == 0) continue;
            int colon = declaration.IndexOf(':');
            if (colon < 1) { diagnostic?.Invoke($"declaration dropped: '{CssStylesheetParser.FirstLine(declaration)}'"); continue; }
            var property = NormalizeProperty(declaration[..colon].Trim());
            var value = declaration[(colon + 1)..].Trim();
            bool important = false;
            if (value.EndsWith("!important", StringComparison.OrdinalIgnoreCase)) { important = true; value = value[..^"!important".Length].Trim(); }
            // A custom property may carry an EMPTY value: "--x:;" defines
            // --x as the empty token stream (CSS Variables: an empty value
            // is a valid custom-property value). Dropping it made
            // var(--x, fallback) take the fallback where a browser
            // substitutes the empty value and the referencing declaration
            // goes invalid at computed-value time instead.
            if (property.Length == 0 || (value.Length == 0 && !property.StartsWith("--", StringComparison.Ordinal))) { diagnostic?.Invoke($"declaration dropped: '{CssStylesheetParser.FirstLine(declaration)}'"); continue; }
            result.Add(new(property, value, important));
        }
        return result.ToArray();
    }
    /// <summary>A minimal user-agent stylesheet: display defaults only. Selector lists are unsupported, so tags are added one rule at a time.</summary>
    public static CssStylesheet CreateUserAgent()
    {
        var sheet = new CssStylesheet { Origin = CssOrigin.UserAgent };
        foreach (var tag in new[] { "html", "body", "div", "p", "section", "article", "header", "footer", "nav", "main", "aside", "ul", "ol", "h1", "h2", "h3", "h4", "h5", "h6", "form", "blockquote", "pre", "figure", "figcaption", "dl", "dt", "dd", "fieldset", "legend", "address", "details", "summary", "dialog" })
            sheet.Add(tag, "display: block");
        // A closed dialog and a datalist generate no rendering:
        // Chrome's UA sheet hides both. (An open dialog is a plain
        // block here; Chrome's out-of-flow centred placement is not
        // modelled — see the dialog notes in the architecture doc.)
        sheet.Add("dialog:not([open])", "display: none");
        sheet.Add("datalist", "display: none");
        // The hidden attribute's UA mapping (HTML rendering):
        // an element with the attribute generates no rendering
        // unless an author display value overrides it -- the
        // cascade's origin order gives exactly that (this rule
        // is UA-origin, so a normal author display wins, and
        // an author [hidden] rule -- kevlar carries one with
        // !important -- wins over both). Without the rule,
        // attribute-hidden elements with no author display of
        // their own (the common case) rendered.
        sheet.Add("[hidden]:not([hidden=until-found i]):not(embed)", "display: none");
        sheet.Add("[hidden=until-found i]:not(embed)", "content-visibility: hidden");
        sheet.Add("embed[hidden]", "display: inline; height: 0; width: 0");
        // R-15.3.1-05 NOT transcribed (gap G-24): input[type=hidden i] display:none
        // !important removes the hidden input's box (Chrome: none), but the engine
        // classifies hidden inputs through their box (ParityChecks controls:
        // TypKind + a zero-size fragment). Hiding them in the cascade breaks
        // that contract; the coordination belongs in box generation.
        sheet.Add("body", "margin: 8px");
        // Fieldset chrome, measured against Chrome for Testing: a 2px
        // groove border, 2px inline margins, em-based padding (0.35em
        // top, 0.75em inline, 0.625em bottom); the legend pads 2px
        // inline. The legend's seat on the border is layout's work
        // (the straddle in DocumentLayout), not the cascade's.
        sheet.Add("fieldset", "margin: 0 2px; border-width: 2px; border-style: groove; border-color: #c0c0c0; padding: 0.35em 0.75em 0.625em");
        sheet.Add("legend", "padding: 0 2px");
        // Form controls carry UA chrome (longhands: the border shorthand
        // is not expanded by the cascade in this slice) and Chrome's
        // control defaults, measured against Chrome for Testing:
        // controls do not inherit the page font — they carry the
        // small-control font (13.3333px; monospace for textarea) —
        // and each kind carries its own padding, border width and
        // box-sizing. The host's control metrics are calibrated to
        // compose with exactly these values. Line-height is normal
        // on every control: a control's used line height is its own
        // (an ancestor's line-height never reaches it). The
        // text-entry kinds carry no box-sizing here: Chrome reads a
        // specified size on an input or textarea as a content size
        // in standards mode and as the border box in quirks mode
        // (measured both ways, section 261); the quirks half is
        // applied at compute time in ResolveStyle below. The
        // metrics themselves are converted by layout in their own
        // terms (section 261), so no sheet value distorts an auto
        // size.
        sheet.Add("button", "background-color: #f0f0f0; border-width: 2px; border-style: solid; border-color: #767676; padding: 1px 6px; box-sizing: border-box; font-size: 13.3333px; font-family: Arial; text-align: center; line-height: normal");
        sheet.Add("input", "background-color: #ffffff; border-width: 2px; border-style: solid; border-color: #767676; padding: 1px 2px; font-size: 13.3333px; font-family: Arial; line-height: normal");
        // Chrome gives an unstyled iframe a 2px inset border per
        // side (measured: a 10x10 attribute-sized iframe reports a
        // 14x14 border box; border:0 removes it exactly). Without
        // the rule every unstyled iframe measures 4px small in both
        // dimensions (section 264).
        sheet.Add("iframe", "border-width: 2px; border-style: inset");
        sheet.Add("textarea", "background-color: #ffffff; border-width: 1px; border-style: solid; border-color: #767676; padding: 2px; font-size: 13.3333px; font-family: monospace; line-height: normal");
        sheet.Add("select", "background-color: #f0f0f0; border-width: 1px; border-style: solid; border-color: #767676; box-sizing: border-box; font-size: 13.3333px; font-family: Arial; line-height: normal");
        // Checkbox and radio draw their own box inside the content box;
        // the generic input chrome would double-draw around it.
        sheet.Add("input[type=checkbox]", "background-color: transparent; border-width: 0px; padding: 0px; box-sizing: border-box; margin: 3px 3px 3px 4px");
        sheet.Add("input[type=radio]", "background-color: transparent; border-width: 0px; padding: 0px; box-sizing: border-box; margin: 3px 3px 0px 5px");
        // Button inputs size like <button> (border-box, button padding).
        sheet.Add("input[type=submit]", "box-sizing: border-box; padding: 1px 6px");
        sheet.Add("input[type=reset]", "box-sizing: border-box; padding: 1px 6px");
        sheet.Add("input[type=button]", "box-sizing: border-box; padding: 1px 6px");
        // Range, file and image inputs paint their own content too.
        sheet.Add("input[type=range]", "background-color: transparent; border-width: 0px; padding: 0px; margin: 2px");
        sheet.Add("input[type=file]", "background-color: transparent; border-width: 0px; padding: 0px");
        sheet.Add("input[type=image]", "background-color: transparent; border-width: 0px; padding: 0px");
        sheet.Add("input[type=hidden]", "background-color: transparent; border-width: 0px; padding: 0px");
        sheet.Add("input[type=color]", "padding: 1px 2px; border-width: 1px; box-sizing: border-box");
        // Chrome's UA block margins and heading sizes, so unstyled pages
        // stack the way every other browser stacks them.
        sheet.Add("p", "margin: 1em 0");
        sheet.Add("h1", "font-size: 2em; margin: 0.67em 0; font-weight: bold");
        sheet.Add("h2", "font-size: 1.5em; margin: 0.83em 0; font-weight: bold");
        sheet.Add("h3", "font-size: 1.17em; margin: 1em 0; font-weight: bold");
        sheet.Add("h4", "margin: 1.33em 0; font-weight: bold");
        sheet.Add("h5", "font-size: 0.83em; margin: 1.67em 0; font-weight: bold");
        sheet.Add("h6", "font-size: 0.67em; margin: 2.33em 0; font-weight: bold");
        sheet.Add("ul", "margin: 1em 0; padding-left: 40px");
        sheet.Add("ol", "margin: 1em 0; padding-left: 40px");
        // A list nested inside another list carries no block margins
        // of its own (the UA rule Chrome ships: nested lists have no
        // top/bottom margins). Without it each nesting level adds its
        // own 1em above and below the nested list, and the items after
        // it are displaced by two margin quanta per nested item (the
        // SQLite sidebar's nested ULs: +64 over two items, section
        // 206). The descendant combinator is Chrome's: the rule also
        // reaches a list nested through an intermediate box (a div
        // inside an li). Author rules still win -- this is UA origin.
        foreach (var nested in new[] { "ul ul", "ul ol", "ol ul", "ol ol" })
            sheet.Add(nested, "margin-top: 0; margin-bottom: 0");
        // List items and marker types (leads backlog block B
        // item 2: the sheet carried no list-style-type at all and
        // li was a plain block, so no marker concept could form).
        // li is display:list-item; the marker type comes from the
        // list: disc on ul, decimal on ol, and a nested ul takes
        // circle with one list ancestor and square with two or
        // more (the HTML rendering rules' depth counting, which
        // the descendant selectors express directly -- a deeper
        // rule wins on specificity).
        sheet.Add("li", "display: list-item; text-align: match-parent");
        sheet.Add("ul", "list-style-type: disc");
        sheet.Add("ol", "list-style-type: decimal");
        sheet.Add("ul ul", "list-style-type: circle");
        sheet.Add("ol ul", "list-style-type: circle");
        sheet.Add("ul ul ul", "list-style-type: square");
        sheet.Add("ul ol ul", "list-style-type: square");
        sheet.Add("ol ul ul", "list-style-type: square");
        sheet.Add("ol ol ul", "list-style-type: square");
        sheet.Add("menu", "display: block");
        sheet.Add("menu", "list-style-type: disc");
        sheet.Add("dir", "display: block");
        sheet.Add("dir", "list-style-type: disc");
        sheet.Add("blockquote", "margin: 1em 40px");
        sheet.Add("figure", "margin: 1em 40px");
        sheet.Add("pre", "margin: 1em 0");
        // The pre-formatted elements (HTML rendering): white-space:
        // pre and the monospace family are UA rules like the margin
        // -- without them a <pre>'s newlines collapsed in line
        // construction even though an author's white-space: pre on a
        // div worked, because the line builder only ever saw the
        // collapsed default (section 205; the gate's D1). xmp and
        // listing share Chrome's UA rule and its display.
        sheet.Add("pre", "white-space: pre; font-family: monospace");
        sheet.Add("xmp", "display: block; white-space: pre; font-family: monospace; margin: 1em 0");
        sheet.Add("listing", "display: block; white-space: pre; font-family: monospace; margin: 1em 0");
        // The inline monospace elements (HTML rendering: code,
        // kbd, samp and tt take the generic family in Chrome's UA
        // sheet). NCT's sheet had no rule for them, so they
        // inherited the proportional family outright -- the other
        // half of the section-278 gap beside the fixed size.
        sheet.Add("code", "font-family: monospace");
        sheet.Add("kbd", "font-family: monospace");
        sheet.Add("samp", "font-family: monospace");
        sheet.Add("tt", "font-family: monospace");
        sheet.Add("b", "font-weight: bold");
        sheet.Add("strong", "font-weight: bold");
        sheet.Add("i", "font-style: italic");
        sheet.Add("em", "font-style: italic");
        // Links (Chrome's UA rules, in Chrome's own spelling -- the
        // selector engine reads :-webkit-any-link as :any-link):
        // an unvisited link is rgb(0,0,238) and underlined. Without
        // the rule a bare link painted in the inherited text colour
        // with no underline at all (the arXiv black-links lead:
        // (0,0,0) against Chrome's (0,0,238); leads backlog block B
        // item 1). :visited never matches in this engine (the
        // privacy model the leads investigation verified), so no
        // visited rule is carried. The active colour is Chrome's
        // -webkit-activelink, rgb(255,0,0).
        sheet.Add("a:-webkit-any-link", "color: rgb(0, 0, 238); text-decoration: underline");
        sheet.Add("a:-webkit-any-link:active", "color: rgb(255, 0, 0)");
        // The HTML rendering rules' text-level decorations (also
        // Chrome's UA sheet): u/ins underline, s/strike/del strike
        // through. They ride the same text-decoration machinery.
        sheet.Add("u", "text-decoration: underline");
        sheet.Add("ins", "text-decoration: underline");
        sheet.Add("s", "text-decoration: line-through");
        sheet.Add("strike", "text-decoration: line-through");
        sheet.Add("del", "text-decoration: line-through");
        sheet.Add("table", "display: table; border-spacing: 2px");
        sheet.Add("col", "display: table-column");
        sheet.Add("colgroup", "display: table-column-group");
        sheet.Add("caption", "display: table-caption");
        sheet.Add("center", "display: block; text-align: -webkit-center");
        foreach (var tag in new[] { "head", "title", "meta", "link", "script", "style", "template", "base", "noscript" })
            sheet.Add(tag, "display: none");
        sheet.Add("tr", "display: table-row");
        foreach (var tag in new[] { "td", "th" }) sheet.Add(tag, "padding: 1px");
        foreach (var tag in new[] { "td", "th" }) sheet.Add(tag, "display: table-cell");
        // Section 274 (investigation (l) arm K3): Chrome's UA sheet
        // bolds header cells; without the rule a th rendered at the
        // td weight -- the fx-bold2 fixture measured the th text at
        // exactly its td width (75.4px) against Chrome's 83.1px.
        sheet.Add("th", "font-weight: bold");

        foreach (var tag in new[] { "thead", "tbody", "tfoot" }) sheet.Add(tag, "display: table-row-group");
        // Section 280 (WHATWG HTML rendering 15.3/15.4/15.5.5/15.5.13-16, checklist-ua15.md):
        // exact-spec transcription of every implementable MISSING row. One Add per
        // selector (built sheets do not split selector lists, so comma groups are
        // written as loops or repeated Adds). System-color values (Canvas, LinkText,
        // ...) are transcribed verbatim but the engine has no system colors, so they
        // surface unresolved (flagged UNRESOLVABLE in the checklist). Popover-gated
        // rules, table border magic, quirks-conditional rules, :heading() and the
        // huge table border-color selector list are recorded gaps (G-01/G-08/G-06/
        // G-05), not transcribed here.
        foreach (var tag in new[] { "area", "base", "basefont", "noembed", "noframes", "param", "rp" })
            sheet.Add(tag, "display: none");
        sheet.Add("html", "display: block");
        sheet.Add("hr", "display: block");
        sheet.Add("plaintext", "display: block; margin: 1em 0; font-family: monospace; white-space: pre");
        sheet.Add("search", "display: block");
        sheet.Add("address", "font-style: italic");
        sheet.Add("dialog", "position: absolute; inset-inline-start: 0; inset-inline-end: 0; width: fit-content; height: fit-content; margin: auto; border: solid; padding: 1em; background-color: Canvas; color: CanvasText");
        sheet.Add("dialog:modal", "position: fixed; overflow: auto; inset-block: 0; max-width: calc(100% - 6px - 2em); max-height: calc(100% - 6px - 2em)");
        sheet.Add("dialog::backdrop", "background: rgba(0, 0, 0, 0.1)");
        sheet.Add("slot", "display: contents");
        sheet.Add("cite", "font-style: italic");
        sheet.Add("dfn", "font-style: italic");
        sheet.Add("var", "font-style: italic");
        sheet.Add("big", "font-size: larger");
        sheet.Add("small", "font-size: smaller");
        sheet.Add("sub", "vertical-align: sub");
        sheet.Add("sup", "vertical-align: super");
        sheet.Add("sub", "line-height: normal; font-size: smaller");
        sheet.Add("sup", "line-height: normal; font-size: smaller");
        sheet.Add("ruby", "display: ruby");
        sheet.Add("rt", "display: ruby-text");
        sheet.Add(":any-link", "cursor: pointer");
        sheet.Add(":focus-visible", "outline: auto");
        sheet.Add("mark", "background: yellow; color: black");
        sheet.Add("abbr[title]", "text-decoration: dotted underline");
        sheet.Add("acronym[title]", "text-decoration: dotted underline");
        sheet.Add("q::before", "content: open-quote");
        sheet.Add("q::after", "content: close-quote");
        sheet.Add("br", "display-outside: newline");
        sheet.Add("nobr", "white-space: nowrap");
        sheet.Add("wbr", "display-outside: break-opportunity");
        sheet.Add("nobr wbr", "white-space: normal");
        sheet.Add("[dir]:dir(ltr)", "direction: ltr");
        sheet.Add("bdi:dir(ltr)", "direction: ltr");
        sheet.Add("input[type=tel i]:dir(ltr)", "direction: ltr");
        sheet.Add("[dir]:dir(rtl)", "direction: rtl");
        sheet.Add("bdi:dir(rtl)", "direction: rtl");
        // 15.3.5 isolate list, verbatim except :heading (unparsable, covered by h1-h6 rules).
        foreach (var tag in new[] { "address", "blockquote", "center", "div", "figure", "figcaption", "footer", "form", "header", "hr", "legend", "listing", "main", "p", "plaintext", "pre", "summary", "xmp", "article", "aside", "hgroup", "nav", "search", "section", "table", "caption", "colgroup", "col", "thead", "tbody", "tfoot", "tr", "td", "th", "dir", "dd", "dl", "dt", "menu", "ol", "ul", "li", "bdi", "output", "[dir=ltr i]", "[dir=rtl i]", "[dir=auto i]" })
            sheet.Add(tag, "unicode-bidi: isolate");
        sheet.Add("bdo", "unicode-bidi: isolate-override");
        sheet.Add("bdo[dir]", "unicode-bidi: isolate-override");
        sheet.Add("input[dir=auto i]:is([type=search i], [type=tel i], [type=url i], [type=email i])", "unicode-bidi: plaintext");
        sheet.Add("textarea[dir=auto i]", "unicode-bidi: plaintext");
        sheet.Add("pre[dir=auto i]", "unicode-bidi: plaintext");
        sheet.Add("hgroup", "display: block");
        sheet.Add("menu", "margin-block: 1em; padding-inline-start: 40px");
        sheet.Add("dir", "margin-block: 1em; padding-inline-start: 40px");
        sheet.Add("dd", "margin-inline-start: 40px");
        sheet.Add(":is(dir, dl, menu, ol, ul) :is(dir, dl, menu, ol, ul)", "margin-block: 0");
        sheet.Add("ol", "counter-reset: list-item");
        sheet.Add("ul", "counter-reset: list-item");
        sheet.Add("menu", "counter-reset: list-item");
        foreach (var tag in new[] { "colgroup[hidden]", "col[hidden]", "thead[hidden]", "tbody[hidden]", "tfoot[hidden]", "tr[hidden]" })
            sheet.Add(tag, "visibility: collapse");
        sheet.Add("table", "box-sizing: border-box; border-collapse: separate; text-indent: initial");
        sheet.Add("caption", "text-align: center");
        sheet.Add("thead", "vertical-align: middle");
        sheet.Add("tbody", "vertical-align: middle");
        sheet.Add("tfoot", "vertical-align: middle");
        sheet.Add("table > tr", "vertical-align: middle");
        sheet.Add("tr", "vertical-align: inherit");
        sheet.Add("td", "vertical-align: inherit");
        sheet.Add("th", "vertical-align: inherit");
        sheet.Add("thead", "border-color: inherit");
        sheet.Add("tbody", "border-color: inherit");
        sheet.Add("tfoot", "border-color: inherit");
        sheet.Add("tr", "border-color: inherit");
        // R-15.3.8-26 NOT transcribed (gap G-23): :is(table,thead,tbody,tfoot,tr)>form
        // display:none !important hides script-inserted table-child forms (Chrome: none),
        // but the engine's table fixup deliberately keeps them boxed (Checks section 57:
        // "a form inserted into a table keeps its box"). Hiding them in the cascade
        // breaks that contract; the coordination belongs in box generation.
        // 15.3.10 additions (measured control chrome above is kept: deviation D-01).
        sheet.Add("input", "letter-spacing: initial; word-spacing: initial");
        sheet.Add("button", "letter-spacing: initial; word-spacing: initial");
        sheet.Add("textarea", "letter-spacing: initial; word-spacing: initial");
        sheet.Add("input", "text-transform: initial; text-indent: initial; text-shadow: initial; appearance: auto");
        sheet.Add("select", "text-transform: initial; text-indent: initial; text-shadow: initial; appearance: auto");
        sheet.Add("button", "text-transform: initial; text-indent: initial; text-shadow: initial; appearance: auto");
        sheet.Add("textarea", "text-transform: initial; text-indent: initial; text-shadow: initial; appearance: auto");
        sheet.Add("input:not([type=range i], [type=checkbox i], [type=radio i])", "overflow: clip !important; overflow-clip-margin: 0 !important");
        sheet.Add("input[type=image i]", "overflow-clip-margin: content-box !important");
        sheet.Add("input", "text-align: initial");
        sheet.Add("select", "text-align: initial");
        sheet.Add("textarea", "text-align: initial");
        sheet.Add(":autofill", "field-sizing: fixed !important");
        sheet.Add("input:is([type=reset i], [type=button i], [type=submit i])", "text-align: center");
        sheet.Add("button", "text-align: center");
        sheet.Add("input", "display: inline-block");
        // No `button` display rule (gap G-10): display:inline-block perturbs the
        // engine's custom button box (Checks section 162: child margins collapse
        // through), because the spec's button-layout block (new formatting
        // context) is unmodelled. Buttons keep their engine-default display.
        sheet.Add("input[type=hidden i]", "appearance: none");
        sheet.Add("input[type=file i]", "appearance: none");
        sheet.Add("input[type=image i]", "appearance: none");
        sheet.Add("input[type=search i]", "box-sizing: border-box");
        sheet.Add("textarea", "white-space: pre-wrap");
        sheet.Add("input:not([type=file i], [type=range i], [type=checkbox i], [type=radio i])", "align-content: unsafe center");
        sheet.Add("button", "align-content: center");
        sheet.Add("input:is([type=color i], [type=reset i], [type=button i], [type=submit i])", "align-content: center");
        sheet.Add("hr", "color: gray; border-style: inset; border-width: 1px; margin-block: 0.5em; margin-inline: auto; overflow: hidden");
        sheet.Add("legend[align=left i]", "justify-self: left");
        sheet.Add("legend[align=center i]", "justify-self: center");
        sheet.Add("legend[align=right i]", "justify-self: right");
        sheet.Add("video", "object-fit: contain");
        sheet.Add("img:is([sizes=\"auto\" i], [sizes^=\"auto,\" i])", "contain: size !important; contain-intrinsic-size: 300px 150px");
        sheet.Add("details > summary:first-of-type", "display: list-item; counter-increment: list-item 0; list-style: disclosure-closed inside");
        sheet.Add("details[open] > summary:first-of-type", "list-style-type: disclosure-open");
        sheet.Add("marquee", "display: inline-block; text-align: initial; overflow: hidden !important");
        sheet.Add("meter", "appearance: auto");
        sheet.Add("progress", "appearance: auto");
        sheet.Add("option", "display: block");
        sheet.Add("optgroup", "display: block; font-weight: bolder");
        sheet.Add("select selectedcontent > option:not(:checked)", "display: none");
        return sheet;
    }
}

/// <summary>The cascaded, inherited result for one element. Values are unresolved strings; typed resolution happens through CssValues at layout time.</summary>
public sealed class ComputedStyle(IReadOnlyDictionary<string, string> values, bool marginTopFromUserAgent = false, bool marginBottomFromUserAgent = false)
{
    public IReadOnlyDictionary<string, string> Values => values;
    public string? Get(string property)
    {
        var key = CssStylesheet.NormalizeProperty(property);
        if (values.TryGetValue(key, out var value)) return value;
        // Section 284: the tail's spec initial values are the unset default.
        // Properties outside the tail keep the pre-existing absence contract.
        return CssPropertyTail.Initials.TryGetValue(key, out var initial) ? initial : null;
    }

    /// <summary>Whether the used margin-top value was supplied by a
    /// user-agent-sheet declaration, tracked through ResolveStyle
    /// (the winning declaration's cascade origin, followed through
    /// the pending-shorthand and logical-property passes). Layout's
    /// quirks-mode root-chain rule consumes it (section 258): in a
    /// quirks document a UA-origin margin in the body element's
    /// first-child collapse chain contributes zero. A margin with
    /// no cascaded supplier (initial value) reports false.</summary>
    public bool MarginTopFromUserAgent => marginTopFromUserAgent;

    /// <summary>The margin-bottom counterpart of
    /// MarginTopFromUserAgent.</summary>
    public bool MarginBottomFromUserAgent => marginBottomFromUserAgent;
}

/// <summary>
/// Whole-document cascade over the live managed document: author rules, inline styles, !important tiers,
/// specificity and stylesheet order, then inheritance and initial values. Matching is recomputed from the
/// current tree on every call; there is no cache to invalidate.
/// </summary>
public static class Cascade
{
    public static readonly IReadOnlySet<string> InheritedProperties = BuildInheritedProperties();

    private static HashSet<string> BuildInheritedProperties()
    {
        // Section 284: the tail's per-spec inherited flags ride the same set.
        var set = new HashSet<string>(StringComparer.Ordinal)
        { "color", "font-family", "font-size", "font-style", "font-weight", "line-height", "text-align", "text-indent", "visibility", "white-space", "cursor", "list-style-type", "list-style-position", "list-style-image", "direction", "word-break", "line-break", "letter-spacing", "word-spacing" };
        set.UnionWith(CssPropertyTail.InheritedNames);
        return set;
    }

    // Section 284: the place-* axis membership sets for shorthand expansion.
    private static readonly IReadOnlySet<string> PlaceAlignContent = new HashSet<string>(StringComparer.Ordinal)
    { "normal", "center", "start", "end", "flex-start", "flex-end", "space-between", "space-around", "space-evenly", "stretch", "left", "right", "baseline", "anchor-center" };
    private static readonly IReadOnlySet<string> PlaceJustifyContent = new HashSet<string>(StringComparer.Ordinal)
    { "normal", "center", "start", "end", "flex-start", "flex-end", "space-between", "space-around", "space-evenly", "stretch", "left", "right", "baseline" };
    private static readonly IReadOnlySet<string> PlaceAlignItems = new HashSet<string>(StringComparer.Ordinal)
    { "normal", "stretch", "center", "start", "end", "flex-start", "flex-end", "self-start", "self-end", "baseline", "left", "right", "anchor-center" };
    private static readonly IReadOnlySet<string> PlaceJustifyItems = new HashSet<string>(StringComparer.Ordinal)
    { "normal", "stretch", "center", "start", "end", "flex-start", "flex-end", "self-start", "self-end", "baseline", "left", "right", "legacy", "anchor-center" };
    private static readonly IReadOnlySet<string> PlaceAlignSelf = new HashSet<string>(StringComparer.Ordinal)
    { "auto", "normal", "stretch", "center", "start", "end", "flex-start", "flex-end", "self-start", "self-end", "baseline", "left", "right", "anchor-center" };
    private static readonly IReadOnlySet<string> PlaceJustifySelf = new HashSet<string>(StringComparer.Ordinal)
    { "auto", "normal", "stretch", "center", "start", "end", "flex-start", "flex-end", "self-start", "self-end", "baseline", "left", "right", "anchor-center" };

    public static IReadOnlyDictionary<string, ComputedStyle> Compute(BrowserDocument document, CssStylesheet stylesheet, IReadOnlyDictionary<string, string>? initialValues = null) =>
        Compute(document, [stylesheet], initialValues, null);

    /// <summary>Cascade over several sheets in order (user-agent first, then author
    /// sheets in document order). Source order is global across the sheets.
    /// Media-conditioned rules evaluate against CssMediaContext.Default.</summary>
    public static IReadOnlyDictionary<string, ComputedStyle> Compute(BrowserDocument document, IReadOnlyList<CssStylesheet> stylesheets, IReadOnlyDictionary<string, string>? initialValues = null, InteractionState? interaction = null) =>
        Compute(document, stylesheets, CssMediaContext.Default, initialValues, interaction);

    /// <summary>Cascade over several sheets with an explicit media context:
    /// rules inside @media blocks apply only when their condition matches.</summary>
    public static IReadOnlyDictionary<string, ComputedStyle> Compute(BrowserDocument document, IReadOnlyList<CssStylesheet> stylesheets, CssMediaContext media, IReadOnlyDictionary<string, string>? initialValues = null, InteractionState? interaction = null) =>
        ComputeCore(document, stylesheets, media, initialValues, interaction).Elements;

    /// <summary>The cascade plus ::before/::after pseudo-element styles:
    /// Pseudos is keyed by origin element id + "::before"/"::after" and
    /// holds a computed style for every element a pseudo rule matches
    /// (whether or not its content generates a box is box generation's
    /// call). A pseudo style inherits from its origin element.</summary>
    public static (IReadOnlyDictionary<string, ComputedStyle> Elements, IReadOnlyDictionary<string, ComputedStyle> Pseudos) ComputeWithPseudos(BrowserDocument document, IReadOnlyList<CssStylesheet> stylesheets, CssMediaContext media, IReadOnlyDictionary<string, string>? initialValues = null, InteractionState? interaction = null) =>
        ComputeCore(document, stylesheets, media, initialValues, interaction);

    // Tiers: UA normal 0, author normal 1, inline normal 2, author
    // important 3, inline important 4, UA important 5 (spec order).
    private static int TierOf(CssOrigin origin, bool important) => (origin, important) switch
    {
        (CssOrigin.UserAgent, false) => 0,
        (CssOrigin.Author, false) => 1,
        (CssOrigin.Author, true) => 3,
        (CssOrigin.UserAgent, true) => 5,
        _ => 1
    };

    /// <summary>Diagnostics from the most recent ComputeCore on
    /// this thread's last completed call: how the cascade's time
    /// split between selector matching and per-element resolution,
    /// and how many rules took the unindexed full-walk path. A
    /// diagnostics surface only (hosts log it for heavy pages);
    /// concurrent computations overwrite it.</summary>
    public static (long MatchMs, long ElementMs, long OfferMs, long ResolveMs, int Rules, int FallbackRules, int Elements, int DistinctSelectors, int MemoHits) LastTimings { get; private set; }

    /// <summary>Declarations dropped from inline style attributes during the most
    /// recent ComputeCore: malformed declarations are dropped per CSS error
    /// recovery (never thrown), and the drops are recorded here so a host can log
    /// them. A diagnostics surface only, like LastTimings; concurrent
    /// computations overwrite it.</summary>
    public static IReadOnlyList<string> LastInlineDiagnostics { get; private set; } = [];

    /// <summary>The most recent document-scope ComputeCore's
    /// per-element rule lists, layer rank and rule count, read
    /// back by the shadow-:host overlay of a later scoped
    /// computation on the same document version. The overlay
    /// re-offers the host's document declarations with their
    /// original keys, so specificity, importance and inline
    /// styles decide exactly as in the document cascade.
    /// Stale (another document, a newer version, or a scoped
    /// computation) reads as absent and the overlay stays off.</summary>
    internal static (BrowserDocument Document, long Version, IReadOnlyDictionary<string, List<(CssRule Rule, CssOrigin Origin, int Order)>> RulesByElement, Dictionary<string, int> LayerRank, int RuleCount)? LastDocumentCascade { get; private set; }

    /// <summary>Equality for matched-set memo keys: the selector
    /// text compares ordinally (exact text only — a differently
    /// spaced or cased text is a miss, never a wrong hit).</summary>
    private sealed class SelectorTextKeyComparer : IEqualityComparer<(string Text, bool Origin)>
    {
        public bool Equals((string Text, bool Origin) x, (string Text, bool Origin) y) =>
            x.Origin == y.Origin && string.Equals(x.Text, y.Text, StringComparison.Ordinal);
        public int GetHashCode((string Text, bool Origin) key) =>
            HashCode.Combine(StringComparer.Ordinal.GetHashCode(key.Text), key.Origin);
    }

    /// <summary>Each computed style's extracted custom-property
    /// set, cached on the style object itself: children inherit
    /// the set, and extracting it once per style (instead of once
    /// per child) is what makes the sharing in ResolveStyle
    /// possible. Entries die with their style.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ComputedStyle, Dictionary<string, string>> CustomsByStyle = new();

    /// <summary>The values an element starts its winner resolution
    /// from: normalized initial values overlaid with the parent's
    /// inherited properties. ResolveStyle builds this eagerly as
    /// its working dictionary; the pending-shorthand failure path
    /// rebuilds it lazily (see there).</summary>
    private static Dictionary<string, string> BuildPreWinnerValues(ComputedStyle? parentStyle, IReadOnlyDictionary<string, string>? initialValues, bool cutTextAlignInheritance = false)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (initialValues is not null) foreach (var (property, value) in initialValues) values[CssStylesheet.NormalizeProperty(property)] = value;
        if (parentStyle is not null)
            foreach (var property in InheritedProperties)
            {
                if (cutTextAlignInheritance && property == "text-align") continue;
                if (parentStyle.Get(property) is { } inherited) values[property] = inherited;
            }
        return values;
    }

    /// <summary>Scoped cascade over one shadow subtree (slice
    /// 109): author rules come from the caller (the shadow root's
    /// own &lt;style&gt; sheets plus the user-agent sheet), selector
    /// ancestor matching stops at the shadow root, and the topmost
    /// shadow elements inherit from the host's computed style
    /// (including custom properties). Document stylesheets never
    /// see shadow ids because shadow ids never enter the document
    /// cascade, and shadow sheets never enter it either. :host,
    /// :host() and :host-context() are matched against the host
    /// (the overlay re-offers the host's document declarations
    /// with their original keys, so specificity, importance and
    /// inline styles decide exactly; shadow declarations sort
    /// after document rules); ::slotted is not implemented (it
    /// hangs off slot distribution).</summary>
    public static IReadOnlyDictionary<string, ComputedStyle> ComputeShadowSubtree(BrowserDocument document, IReadOnlyList<CssStylesheet> stylesheets, CssMediaContext media, BrowserDocument.Node shadowRoot, ComputedStyle hostStyle, IReadOnlyDictionary<string, string>? initialValues = null, InteractionState? interaction = null, IReadOnlyDictionary<string, ComputedStyle>? outerStyles = null)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(stylesheets); ArgumentNullException.ThrowIfNull(media); ArgumentNullException.ThrowIfNull(shadowRoot); ArgumentNullException.ThrowIfNull(hostStyle);
        double seedFontPx = 16;
        if (hostStyle.Get("font-size") is { } raw && raw.EndsWith("px", StringComparison.Ordinal)
            && double.TryParse(raw[..^2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
            seedFontPx = parsed;
        return ComputeCore(document, stylesheets, media, initialValues, interaction, shadowRoot, hostStyle, seedFontPx, outerStyles: outerStyles).Elements;
    }

    private static (IReadOnlyDictionary<string, ComputedStyle> Elements, IReadOnlyDictionary<string, ComputedStyle> Pseudos) ComputeCore(BrowserDocument document, IReadOnlyList<CssStylesheet> stylesheets, CssMediaContext media, IReadOnlyDictionary<string, string>? initialValues, InteractionState? interaction = null, BrowserDocument.Node? scopeRoot = null, ComputedStyle? seedParentStyle = null, double seedFontPx = 16, FontSizeAnchor seedAnchor = FontSizeAnchor.Explicit, IReadOnlyDictionary<string, ComputedStyle>? outerStyles = null)
    {
        var computeWatch = System.Diagnostics.Stopwatch.StartNew();
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(stylesheets); ArgumentNullException.ThrowIfNull(media);
        var allRules = stylesheets.SelectMany(sheet => sheet.Rules.Where(rule => (rule.Media is null || media.Matches(rule.Media)) && (rule.Supports is null || rule.Supports.Satisfied)).Select(rule => (rule, sheet.Origin))).ToArray();
        // The document's cascade-layer order: first mention wins,
        // sheets in cascade order (CSS Cascade 5: a layer's position
        // is fixed where its name first appears — an @layer
        // statement or its first block).
        var layerRank = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var sheet in stylesheets)
            foreach (var name in sheet.LayerOrder)
                if (!layerRank.ContainsKey(name)) layerRank[name] = layerRank.Count;
        // The layer component of the competition key. For normal
        // declarations unlayered beats every layer and a later layer
        // beats an earlier one; for !important the order reverses —
        // layered beats unlayered and an earlier layer beats a
        // later one.
        static int LayerKeyOf(Dictionary<string, int> rank, int tier, string? layer)
        {
            var important = tier >= 3;
            if (layer is null) return important ? int.MinValue : int.MaxValue;
            var r = rank.TryGetValue(layer, out var found) ? found : rank.Count;
            return important ? -r : r;
        }
        // Rule matching, indexed (responsiveness work): a full
        // document walk per rule made the cascade scale as
        // rules × elements — a utility-framework page carries
        // ~20,000 rules, and its first cascade took tens of
        // seconds. One document pass builds id/class/tag indexes;
        // a rule whose rightmost compound carries an index key
        // (see BrowserSelector.RightmostIndexKey) tests only that
        // key's bucket, confirming each candidate with the full
        // match. Rules without a key keep the full walk. The
        // matched sets are then inverted once, so the per-element
        // loop below visits only the rules that matched it
        // instead of scanning every rule per element.
        // A scoped (shadow) computation walks and matches inside
        // the scope root instead of the document: ancestor matching
        // stops at the scope, so document rules can neither reach
        // in nor leak out.
        var scope = scopeRoot ?? document.DocumentNode;
        var allElements = document.Descendants(scope).Where(n => n.Kind == BrowserNodeKind.Element).ToArray();
        var byId = new Dictionary<string, List<BrowserDocument.Node>>(StringComparer.Ordinal);
        var byClass = new Dictionary<string, List<BrowserDocument.Node>>(StringComparer.Ordinal);
        var byTag = new Dictionary<string, List<BrowserDocument.Node>>(StringComparer.OrdinalIgnoreCase);
        void IndexAdd(Dictionary<string, List<BrowserDocument.Node>> index, string key, BrowserDocument.Node node)
        {
            if (!index.TryGetValue(key, out var list)) index[key] = list = new List<BrowserDocument.Node>();
            list.Add(node);
        }
        foreach (var element in allElements)
        {
            if (element.GetAttribute("id") is { Length: > 0 } idAttr) IndexAdd(byId, idAttr, element);
            if (element.GetAttribute("class") is { Length: > 0 } classAttr)
                foreach (var token in classAttr.Split([' ', '\t', '\r', '\n', '\f'], StringSplitOptions.RemoveEmptyEntries))
                    IndexAdd(byClass, token, element);
            if (element.Name is { Length: > 0 } tagName) IndexAdd(byTag, tagName, element);
        }
        var fallbackRules = 0;
        // Matched-set memo, scoped to this computation: within one
        // ComputeCore the document, media and interaction are fixed,
        // so a selector text's matched set is a pure function of the
        // text. Rules repeat texts across sheets (framework + reset +
        // app sheets) and each repeat used to re-walk its bucket and
        // re-run every ancestor test. Only the matched set is shared
        // — declarations, specificity, layer and order stay per rule,
        // so cascade outcomes are unchanged by construction. The key
        // is the exact source text: whitespace and case differences
        // are a safe miss, never a wrong hit.
        var matchMemo = new Dictionary<(string Text, bool Origin), HashSet<string>>(new SelectorTextKeyComparer());
        var distinctSelectors = new HashSet<string>(StringComparer.Ordinal);
        var memoHits = 0;
        HashSet<string> ComputeMatchedSet(CssRule rule, bool origin)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (rule.Selector.RightmostIndexKey() is { } key)
            {
                var bucket = key.Kind == '#' ? byId : key.Kind == '.' ? byClass : byTag;
                if (bucket.TryGetValue(key.Name, out var candidates))
                    foreach (var candidate in candidates)
                        if (origin
                            ? rule.Selector.MatchesOrigin(document, scope, candidate, interaction)
                            : rule.Selector.Matches(document, scope, candidate, interaction))
                            ids.Add(candidate.Id);
            }
            else
            {
                // No index key (universal, attribute-only or
                // pseudo-only rightmost compounds): test the one
                // cached element list instead of re-walking the
                // tree per rule.
                if (!origin) fallbackRules++;
                foreach (var candidate in allElements)
                    if (origin
                        ? rule.Selector.MatchesOrigin(document, scope, candidate, interaction)
                        : rule.Selector.Matches(document, scope, candidate, interaction))
                        ids.Add(candidate.Id);
            }
            return ids;
        }
        HashSet<string> MatchedSet(CssRule rule, bool origin)
        {
            distinctSelectors.Add(rule.Selector.Source);
            var memoKey = (rule.Selector.Source, origin);
            if (matchMemo.TryGetValue(memoKey, out var memoIds)) { memoHits++; return memoIds; }
            var computed = ComputeMatchedSet(rule, origin);
            matchMemo[memoKey] = computed;
            return computed;
        }
        var matches = allRules.Select((entry, index) =>
            (entry.rule, entry.Origin, order: index, ids: MatchedSet(entry.rule, origin: false))).ToArray();
        var matchMs = computeWatch.ElapsedMilliseconds;
        var pseudoRules = allRules.Select((entry, index) => (entry.rule, entry.Origin, order: index)).Where(e => e.rule.Selector.PseudoElement is not null).ToArray();
        var rulesByElement = new Dictionary<string, List<(CssRule Rule, CssOrigin Origin, int Order)>>(StringComparer.Ordinal);
        foreach (var (rule, origin, order, ids) in matches)
            foreach (var id in ids)
            {
                if (!rulesByElement.TryGetValue(id, out var list)) rulesByElement[id] = list = new List<(CssRule, CssOrigin, int)>();
                list.Add((rule, origin, order));
            }
        // Pseudo-element rules get the same treatment: their
        // origin matches are computed ONCE per rule (indexed like
        // element rules), not once per element per rule. The
        // per-element × per-rule MatchesOrigin scan this replaces
        // was the cascade's dominant cost on real pages — a
        // framework sheet carries hundreds of ::before/::after
        // rules, and 4,350 elements × 2 pseudos × hundreds of
        // rules is millions of ancestor-walking matches.
        var pseudoMatches = new Dictionary<string, List<(CssRule Rule, CssOrigin Origin, int Order, string Pseudo)>>(StringComparer.Ordinal);
        foreach (var (rule, origin, order) in pseudoRules)
        {
            var pseudo = rule.Selector.PseudoElement;
            if (pseudo is not "before" and not "after") continue;
            var ids = MatchedSet(rule, origin: true);
            foreach (var id in ids)
            {
                if (!pseudoMatches.TryGetValue(id, out var list)) pseudoMatches[id] = list = new List<(CssRule, CssOrigin, int, string)>();
                list.Add((rule, origin, order, pseudo));
            }
        }
        var result = new Dictionary<string, ComputedStyle>(StringComparer.Ordinal);
        var pseudos = new Dictionary<string, ComputedStyle>(StringComparer.Ordinal);
        var inlineDiagnostics = new List<string>();
        Action<string> inlineDiagnostic = inlineDiagnostics.Add;
        var fontSizePx = new Dictionary<string, double>(StringComparer.Ordinal);
        var fontSizeAnchor = new Dictionary<string, FontSizeAnchor>(StringComparer.Ordinal);
        // A fresh winner set with its offer functions (shorthand
        // expansion included), for one element or one pseudo-element.
        (Dictionary<string, (int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value)> Winners, Dictionary<string, List<(int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value)>> Runners, Action<CssDeclaration, int, SelectorSpecificity, int, string?> Offer, Action<string, string, int, SelectorSpecificity, int> OfferValue) NewOfferSet(Dictionary<string, int>? rankOverride = null)
        {
            var winners = new Dictionary<string, (int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value)>(StringComparer.Ordinal);
            // T2e: the runner-up stack per property (top-16 losers by
            // cascade key). revert / revert-layer roll back to the
            // previous origin / layer, which winner resolution has
            // already collapsed away; the retained losers restore
            // it at computed-value time.
            var runners = new Dictionary<string, List<(int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value)>>(StringComparer.Ordinal);
            const int MaxRunners = 16;
            void KeepRunner(string property, (int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value) entry)
            {
                if (!runners.TryGetValue(property, out var list)) runners[property] = list = new List<(int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value)>();
                if (list.Count >= MaxRunners)
                {
                    // Drop the weakest: the list is small, scan it.
                    int drop = 0;
                    for (int i = 1; i < list.Count; i++)
                        if (CascadeKey(list[i]).CompareTo(CascadeKey(list[drop])) < 0) drop = i;
                    if (CascadeKey(entry).CompareTo(CascadeKey(list[drop])) <= 0) return;
                    list[drop] = entry;
                    return;
                }
                list.Add(entry);
            }
            static (int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence) CascadeKey((int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value) e) =>
                (e.Tier, e.LayerKey, e.Specificity, e.Order, e.Sequence);
            int sequence = 0;
            void OfferValue(string property, string value, int tier, SelectorSpecificity specificity, int order, string? layer = null)
            {
                // A display declaration whose value box generation
                // does not implement is invalid and is never
                // offered: the next declaration in the cascade
                // (typically the UA sheet's) decides the element's
                // display, exactly as a browser drops a display
                // value it does not support. Before this filter the
                // value reached box generation, whose kind table
                // defaulted every unrecognized value to an inline
                // box -- an h2 with display:flow-root (valid CSS,
                // set on every MediaWiki heading) silently laid out
                // as an inline box and lost its block geometry,
                // line-height included (simple-first geometry
                // stage, cluster K2, Wikipedia, 2026-12-06). The
                // stored value is the normalized single-keyword
                // form, so downstream consumers never see the
                // two-value syntax either.
                if (property == "display")
                {
                    if (!CssSupports.IsImplementedDisplayValue(value)) return;
                    value = CssSupports.NormalizeDisplayValue(value);
                }
                // A keyword-grammar property carrying an invalid
                // keyword value (a vendor-era keyword, a keyword of
                // another property) is an invalid declaration: it
                // is never offered, and the next declaration in the
                // cascade decides, exactly as for display above
                // (the section 271 rule; python.org's pre).
                if (property != "display" && !CssSupports.IsValidKeywordValue(property, value)) return;
                // Section 284: the tail's per-grammar check (closed keywords
                // and value classes); anything the tail does not cover passes.
                if (!CssPropertyTail.IsValidTailValue(property, value)) return;
                var seq = sequence++;
                var layerKey = LayerKeyOf(rankOverride ?? layerRank, tier, layer);
                (int, int, SelectorSpecificity, int, int) key = (tier, layerKey, specificity, order, seq);
                var entry = (tier, layerKey, specificity, order, seq, value);
                if (!winners.TryGetValue(property, out var current))
                    winners[property] = entry;
                else if (key.CompareTo((current.Tier, current.LayerKey, current.Specificity, current.Order, current.Sequence)) > 0)
                {
                    winners[property] = entry;
                    KeepRunner(property, current);
                }
                else KeepRunner(property, entry);
            }
            void Offer(CssDeclaration declaration, int tier, SelectorSpecificity specificity, int order, string? layer = null)
            {
                var property = CssStylesheet.NormalizeProperty(declaration.Property);
                OfferValue(property, declaration.Value, tier, specificity, order, layer);
                // Shorthands also set their longhands at the same cascade
                // position: background carries its color, image and the
                // per-layer position/size/repeat/origin/clip/attachment
                // (each reset to its initial value where the shorthand
                // omits it); font carries size, line-height, style,
                // weight and family. A shorthand whose value contains
                // var() cannot be expanded yet — substitution happens at
                // computed-value time, against the element's resolved
                // custom properties — so its longhands are offered in
                // the resolution pass below, at this same cascade
                // position (the pending-substitution model of CSS
                // Variables §3.2).
                if (declaration.Value.Contains("var(", StringComparison.OrdinalIgnoreCase)) return;
                if (property == "background")
                    foreach (var (longhand, value) in CssShorthand.ExpandBackground(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "border")
                {
                    // Section 280: the border shorthand resets every side's
                    // longhands (CSS Backgrounds 3), so it must expand all
                    // the way to border-<side>-<component> like the side
                    // shorthands do. Expanding only to the meta-shorthands
                    // (border-width/style/color) lets an earlier side
                    // longhand win over a later `border:none` (Checks 162:
                    // a borderless button grew 2px UA borders per side).
                    foreach (var side in new[] { "top", "right", "bottom", "left" })
                        foreach (var (longhand, value) in CssShorthand.ExpandBorderSide(side, declaration.Value))
                            OfferValue(longhand, value, tier, specificity, order, layer);
                }
                else if (property is "border-top" or "border-right" or "border-bottom" or "border-left")
                    foreach (var (longhand, value) in CssShorthand.ExpandBorderSide(property["border-".Length..], declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "border-radius")
                    foreach (var (longhand, value) in CssShorthand.ExpandBorderRadius(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);

                else if (property == "font")
                    foreach (var (longhand, value) in CssShorthand.ExpandFont(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property is "margin" or "padding")
                    foreach (var (longhand, value) in CssShorthand.ExpandEdgeShorthand(property, declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property is "border-style" or "border-width" or "border-color")
                {
                    // The border meta-shorthands distribute one to four
                    // tokens across the four sides (CSS Backgrounds 3),
                    // like margin/padding but with side-first longhand
                    // names. Section 280: without this, hr/iframe/button
                    // borders never materialized as longhands, so
                    // getComputedStyle().borderTopWidth read "" although
                    // layout painted the border from the shorthand.
                    var component = property["border-".Length..];
                    var tokens = declaration.Value.Split([' ', '\t', '\r', '\n', '\f'], StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length is >= 1 and <= 4)
                    {
                        var (top, right, bottom, left) = tokens.Length switch
                        {
                            1 => (tokens[0], tokens[0], tokens[0], tokens[0]),
                            2 => (tokens[0], tokens[1], tokens[0], tokens[1]),
                            3 => (tokens[0], tokens[1], tokens[2], tokens[1]),
                            _ => (tokens[0], tokens[1], tokens[2], tokens[3]),
                        };
                        OfferValue("border-top-" + component, top, tier, specificity, order, layer);
                        OfferValue("border-right-" + component, right, tier, specificity, order, layer);
                        OfferValue("border-bottom-" + component, bottom, tier, specificity, order, layer);
                        OfferValue("border-left-" + component, left, tier, specificity, order, layer);
                    }
                }
                else if (property == "flex")
                    foreach (var (longhand, value) in CssShorthand.ExpandFlex(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "flex-flow")
                    foreach (var (longhand, value) in CssShorthand.ExpandFlexFlow(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "columns")
                    foreach (var (longhand, value) in CssShorthand.ExpandColumns(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "grid-template")
                    foreach (var (longhand, value) in CssShorthand.ExpandGridTemplate(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "grid-area")
                    foreach (var (longhand, value) in CssShorthand.ExpandGridArea(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property is "grid-row" or "grid-column")
                    foreach (var (longhand, value) in CssShorthand.ExpandGridLine(property, declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "text-decoration")
                    foreach (var (longhand, value) in CssShorthand.ExpandTextDecoration(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "list-style")
                    foreach (var (longhand, value) in CssShorthand.ExpandListStyle(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property is "margin-inline" or "margin-block" or "padding-inline" or "padding-block" or "inset-inline" or "inset-block")
                    foreach (var (longhand, value) in CssShorthand.ExpandLogicalAxis(property, declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property is "border-inline" or "border-block")
                    foreach (var (longhand, value) in CssShorthand.ExpandBorderAxis(property["border-".Length..], declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property is "border-inline-start" or "border-inline-end" or "border-block-start" or "border-block-end")
                    foreach (var (longhand, value) in CssShorthand.ExpandBorderSide(property["border-".Length..], declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                // Section 284 (tail shorthands): parse-to-longhands in the
                // same idiom. inset fans out to the four physical offsets;
                // overflow/overscroll-behavior split into x/y; gap (and its
                // obsolete grid-gap alias) into row/column-gap; grid-row-gap
                // and grid-column-gap are single-longhand aliases; the
                // scroll-margin/padding families fan out to physical sides
                // (or axis start/end); overflow-clip-margin fans out to its
                // four sides; place-*/text-wrap/font-synthesis/text-emphasis/
                // container/caret classify their components; animation-delay,
                // animation-range, contain-intrinsic-size and interest-delay
                // split into start/end (or width/height).
                else if (property == "inset")
                    foreach (var (longhand, value) in CssShorthand.ExpandInset(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "overflow")
                    foreach (var (longhand, value) in CssShorthand.ExpandAxisPair("overflow-x", "overflow-y", declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "overscroll-behavior")
                    foreach (var (longhand, value) in CssShorthand.ExpandAxisPair("overscroll-behavior-x", "overscroll-behavior-y", declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property is "gap" or "grid-gap")
                    foreach (var (longhand, value) in CssShorthand.ExpandAxisPair("row-gap", "column-gap", declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "grid-row-gap") OfferValue("row-gap", declaration.Value, tier, specificity, order, layer);
                else if (property == "grid-column-gap") OfferValue("column-gap", declaration.Value, tier, specificity, order, layer);
                else if (property is "scroll-margin" or "scroll-padding")
                    foreach (var (longhand, value) in CssShorthand.ExpandEdgeShorthand(property, declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property is "scroll-margin-block" or "scroll-margin-inline" or "scroll-padding-block" or "scroll-padding-inline")
                    foreach (var (longhand, value) in CssShorthand.ExpandLogicalAxis(property, declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "overflow-clip-margin")
                    foreach (var (longhand, value) in CssShorthand.ExpandEdgeShorthand(property, declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "place-content")
                    foreach (var (longhand, value) in CssShorthand.ExpandPlace("align-content", "justify-content", PlaceAlignContent, PlaceJustifyContent, declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "place-items")
                    foreach (var (longhand, value) in CssShorthand.ExpandPlace("align-items", "justify-items", PlaceAlignItems, PlaceJustifyItems, declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "place-self")
                    foreach (var (longhand, value) in CssShorthand.ExpandPlace("align-self", "justify-self", PlaceAlignSelf, PlaceJustifySelf, declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "text-wrap")
                    foreach (var (longhand, value) in CssShorthand.ExpandTextWrap(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "font-synthesis")
                    foreach (var (longhand, value) in CssShorthand.ExpandFontSynthesis(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "text-emphasis")
                    foreach (var (longhand, value) in CssShorthand.ExpandTextEmphasis(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "container")
                    foreach (var (longhand, value) in CssShorthand.ExpandContainer(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "caret")
                    foreach (var (longhand, value) in CssShorthand.ExpandCaret(declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "animation-delay")
                    foreach (var (longhand, value) in CssShorthand.ExpandAxisPair("animation-delay-start", "animation-delay-end", declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "animation-range")
                    foreach (var (longhand, value) in CssShorthand.ExpandAxisPair("animation-range-start", "animation-range-end", declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "contain-intrinsic-size")
                    foreach (var (longhand, value) in CssShorthand.ExpandAxisPair("contain-intrinsic-width", "contain-intrinsic-height", declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
                else if (property == "interest-delay")
                    foreach (var (longhand, value) in CssShorthand.ExpandAxisPair("interest-delay-start", "interest-delay-end", declaration.Value))
                        OfferValue(longhand, value, tier, specificity, order, layer);
            }
            return (winners, runners, Offer, (string p, string v, int t, SelectorSpecificity s, int o) => OfferValue(p, v, t, s, o, null));
        }
        double rootFontPx = 16;
        bool rootSeen = false;
        // Shadow :host rules (CSS Scoping): rules carrying a :host
        // or :host-context test are evaluated against the host
        // element explicitly — the host sits outside the scoped
        // walk, and inside it the :host compound matches only
        // through the ancestor hop. The host's document rule
        // declarations (re-offered from the stashed document
        // match, with their original keys), its inline style,
        // and the matching shadow :host declarations cascade in
        // ONE offer set keyed by the document layer rank, so
        // specificity, importance and inline styles decide
        // exactly as in the document cascade. Shadow :host
        // declarations sort after every document rule (the
        // recorded tie assumption); a shadow layer ranks after
        // the document layers. The recomputed host style seeds
        // the subtree (inheritance flows through it) and
        // publishes as the host's entry.
        ComputedStyle? effSeedStyle = seedParentStyle;
        double effSeedFontPx = seedFontPx;
        BrowserDocument.Node? overlayHost = null;
        if (scopeRoot is not null && seedParentStyle is not null && document.HostOf(scopeRoot) is { } hostNode
            && LastDocumentCascade is { } outer && ReferenceEquals(outer.Document, document) && outer.Version == document.Version
            && outer.RulesByElement.TryGetValue(hostNode.Id, out var hostDocRules))
        {
            var matchedShadow = new List<(CssRule Rule, CssOrigin Origin, int Index)>();
            foreach (var (entry, entryIndex) in allRules.Select((entry, index) => (entry, index)))
            {
                if (!entry.rule.Selector.UsesHost || entry.rule.Selector.PseudoElement is not null) continue;
                if (!entry.rule.Selector.Matches(document, scopeRoot, hostNode, interaction)) continue;
                matchedShadow.Add((entry.rule, entry.Origin, entryIndex));
            }
            if (matchedShadow.Count > 0)
            {
                var (hostWinners, hostRunners, hostOffer, _) = NewOfferSet(outer.LayerRank);
                foreach (var (docRule, docOrigin, docOrder) in hostDocRules)
                    foreach (var declaration in docRule.Declarations) hostOffer(declaration, TierOf(docOrigin, declaration.Important), docRule.Selector.Specificity, docOrder, docRule.Layer);
                if (hostNode.GetAttribute("style") is { } hostInline)
                {
                    // Re-parse is silent: the document cascade already
                    // reported this attribute's malformed declarations.
                    var inlineDeclarations = CssStylesheet.ParseDeclarations(hostInline, _ => { });
                    for (int i = 0; i < inlineDeclarations.Length; i++) hostOffer(inlineDeclarations[i], inlineDeclarations[i].Important ? 4 : 2, new(0, 0, 0), i, null);
                }
                int shadowOrder = outer.RuleCount;
                foreach (var (shadowRule, shadowOrigin, shadowIndex) in matchedShadow)
                    foreach (var declaration in shadowRule.Declarations) hostOffer(declaration, TierOf(shadowOrigin, declaration.Important), shadowRule.Selector.Specificity, shadowOrder + shadowIndex, shadowRule.Layer);
                overlayHost = hostNode;
                ComputedStyle? outerParent = null;
                if (outerStyles is not null && hostNode.Parent is { } hostParent && outerStyles.TryGetValue(hostParent.Id, out var ops)) outerParent = ops;
                var resolveParent = outerParent ?? seedParentStyle;
                bool hostCutTextAlign = false;
                if (resolveParent.Get("text-align") is { } hostParentTextAlign
                    && (document.CompatMode == HtmlCompatMode.Quirks || hostParentTextAlign == "-webkit-center"))
                    hostCutTextAlign = hostWinners.TryGetValue("display", out var hostDisplayWinner)
                        ? hostDisplayWinner.Value is "table" or "inline-table"
                        : string.Equals(hostNode.Name, "table", StringComparison.OrdinalIgnoreCase);
                bool hostQuirksTextEntry = document.CompatMode == HtmlCompatMode.Quirks
                    && (string.Equals(hostNode.Name, "input", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(hostNode.Name, "textarea", StringComparison.OrdinalIgnoreCase));
                bool hostQuirksForm = document.CompatMode == HtmlCompatMode.Quirks
                    && string.Equals(hostNode.Name, "form", StringComparison.OrdinalIgnoreCase);
                var (overlayResolved, overlayFontPx, _) = ResolveStyle(hostWinners, hostRunners, resolveParent, seedFontPx, seedAnchor, rootFontPx, media, initialValues, hostCutTextAlign, hostQuirksTextEntry, hostQuirksForm);
                var merged = new Dictionary<string, string>(seedParentStyle.Values, StringComparer.Ordinal);
                foreach (var (property, winner) in hostWinners)
                    merged[property] = overlayResolved.Get(property) ?? winner.Value;
                effSeedStyle = new ComputedStyle(merged, seedParentStyle.MarginTopFromUserAgent, seedParentStyle.MarginBottomFromUserAgent);
                effSeedFontPx = overlayFontPx;
            }
        }
        long offerTicks = 0, resolveStyleTicks = 0;
        // Descendants is preorder, so an element's parent is always computed before the element itself.
        // In a scoped computation the walk starts inside the scope;
        // the scope's own parent style is the caller's seed (the
        // shadow host's computed style), not a result entry.
        // The rem base for this computation: the document element's
        // computed font size, learned when the preorder walk reaches
        // it, so it is known before any descendant resolves. Until
        // then - and for the document element's own font-size - the
        // initial value 16 stands (CSS Values 4). A scoped (shadow)
        // computation never sees the document element, so its rem
        // base stays the initial value; threading the document root
        // size into the shadow cascade is a recorded limitation
        // (geometry backlog, heights cluster, 2026-12-05).
        foreach (var element in document.Descendants(scope).Where(n => n.Kind == BrowserNodeKind.Element))
        {
            var offerStart = computeWatch.ElapsedTicks;
            var (winners, runners, Offer, OfferValue) = NewOfferSet();
            if (rulesByElement.TryGetValue(element.Id, out var elementRules))
                foreach (var (rule, origin, order) in elementRules)
                    foreach (var declaration in rule.Declarations)
                        Offer(declaration, TierOf(origin, declaration.Important), rule.Selector.Specificity, order, rule.Layer);
            // Presentational hints: HTML attributes that map to CSS (HTML rendering
            // 15.2). Per CSS Cascade they are author-level rules with zero
            // specificity: they beat every UA-sheet rule and lose to every
            // author/inline declaration. Section 280 fixes the tier accordingly
            // (was UA tier with type specificity, which let specific UA tag
            // rules such as ul ul beat same-property hints). The hint order is
            // -1, below every author rule's index (author indices start after
            // the UA sheet's rule count, so are always >= 0): at equal tier
            // and specificity the author rule wins on order, while the tier
            // gap keeps every hint above every UA normal rule.
            var tag = element.Name?.ToLowerInvariant();
            void Hint(string property, string value) => Offer(new CssDeclaration(property, value), 1, new(0, 0, 0), -1, null);
            static string? Dimension(string? raw)
            {
                if (raw is null) return null;
                raw = raw.Trim();
                if (raw.Length == 0) return null;
                if (raw.EndsWith('%')) return raw;
                return double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) ? raw + "px" : raw;
            }
            // img joins the table tags here: HTML's rendering rules
            // map the width/height attributes of img (and td/th/
            // table/col) to the CSS width/height properties as
            // presentational hints. Without img in this list the
            // attributes never reached the computed style, and
            // layout sized every image from the decoded file's
            // natural size alone (cluster K1, section 175).
            if (tag is "td" or "th" or "table" or "col" or "img")
            {
                var widthAttr = element.GetAttribute("width");
                var heightAttr = element.GetAttribute("height");
                if (tag is "img")
                {
                    // In a <picture>, the dimension attributes of the
                    // SELECTED <source> are the img's hints, not the
                    // img's own: fixture-pinned against Chrome -- a
                    // selected source carrying either attribute
                    // displaces the img's pair wholesale (a dimension
                    // the source lacks stays auto, it does not fall
                    // back to the img's attribute), and a selected
                    // source carrying neither leaves the img's own
                    // pair standing. Selection is the engine's single
                    // authority (ImageSelection): the same selection
                    // the host fetches by, weighing the media
                    // condition against this computation's media
                    // context, the source's type and its srcset's
                    // candidate validity. Section 179's cascade-side
                    // mirror (media + srcset presence only) sized the
                    // box by a passed-over source's attributes for an
                    // image that never loads; section 217 consolidated
                    // the two selectors into this one.
                    if (ImageSelection.SelectSource(element, media) is { } selectedSource
                        && (selectedSource.GetAttribute("width") is not null || selectedSource.GetAttribute("height") is not null))
                    {
                        widthAttr = selectedSource.GetAttribute("width");
                        heightAttr = selectedSource.GetAttribute("height");
                    }
                }
                if (Dimension(widthAttr) is { } hintW) Hint("width", hintW);
                if (Dimension(heightAttr) is { } hintH) Hint("height", hintH);
            }
            // embed/iframe/object/video and image inputs map width/height the same way (15.2).
            if (tag is "embed" or "iframe" or "object" or "video" || (tag is "input" && string.Equals(element.GetAttribute("type"), "image", StringComparison.OrdinalIgnoreCase)))
            {
                if (Dimension(element.GetAttribute("width")) is { } embW) Hint("width", embW);
                if (Dimension(element.GetAttribute("height")) is { } embH) Hint("height", embH);
            }
            // aspect-ratio from the dimension rules: img/video/image-input with numeric
            // width+height, canvas with a non-negative-integer pair (15.2).
            static bool PlainNumber(string? raw, out double value)
            {
                value = 0;
                if (raw is null) return false;
                raw = raw.Trim();
                if (raw.Length == 0 || raw.EndsWith('%')) return false;
                return double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
            }
            if (tag is "img" or "video" || (tag is "input" && string.Equals(element.GetAttribute("type"), "image", StringComparison.OrdinalIgnoreCase)))
            {
                if (PlainNumber(element.GetAttribute("width"), out var arW) && PlainNumber(element.GetAttribute("height"), out var arH) && arW > 0 && arH > 0)
                    Hint("aspect-ratio", "auto " + arW.ToString(System.Globalization.CultureInfo.InvariantCulture) + " / " + arH.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            if (tag is "canvas")
            {
                if (element.GetAttribute("width")?.Trim() is { } cw && element.GetAttribute("height")?.Trim() is { } ch
                    && int.TryParse(cw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var cwN) && cwN >= 0
                    && int.TryParse(ch, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var chN) && chN >= 0
                    && (cwN > 0 || chN > 0))
                    Hint("aspect-ratio", "auto " + cwN + " / " + chN);
            }
            if (tag is "table")
            {
                if (Dimension(element.GetAttribute("cellspacing")) is { } cellspacing) Hint("border-spacing", cellspacing);
            }
            if (tag is "td" or "th")
            {
                // cellpadding is the table's attribute, applied to its
                // cells: the nearest ancestor table supplies it.
                for (var ancestor = element.Parent; ancestor is not null; ancestor = ancestor.Parent)
                {
                    if ((ancestor.Name?.ToLowerInvariant() ?? "") != "table") continue;
                    if (Dimension(ancestor.GetAttribute("cellpadding")) is { } cellpadding)
                        Offer(new CssDeclaration("padding", cellpadding), 1, new(0, 0, 0), -1, null);
                    break;
                }
            }
            if (tag is "thead" or "tbody" or "tfoot" or "tr")
            {
                if (Dimension(element.GetAttribute("height")) is { } sectionH) Hint("height", sectionH);
                if (element.GetAttribute("valign") is { } sectionValign) Hint("vertical-align", sectionValign.Trim().ToLowerInvariant());
            }
            if (tag is "td" or "th")
            {
                if (element.GetAttribute("nowrap") is not null) Hint("white-space", "nowrap");
                if (element.GetAttribute("valign") is { } valign) Hint("vertical-align", valign.Trim().ToLowerInvariant());
            }
            static string? AlignKeyword(string? raw)
            {
                if (raw is null) return null;
                return raw.Trim().ToLowerInvariant() switch
                {
                    "middle" or "absmiddle" or "abscenter" => "center",
                    var v => v,
                };
            }
            if (tag is "td" or "th" or "div" or "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "caption" or "legend" or "center" or "thead" or "tbody" or "tfoot" or "tr")
            {
                if (AlignKeyword(element.GetAttribute("align")) is { } align) Hint("text-align", align);
            }
            if (tag is "table")
            {
                // Table align is float/centering, not text-align (HTML rendering 15.3.8 PH).
                if (element.GetAttribute("align")?.Trim().ToLowerInvariant() is { } tableAlign)
                {
                    if (tableAlign is "left") Hint("float", "left");
                    else if (tableAlign is "right") Hint("float", "right");
                    else if (tableAlign is "center") { Hint("margin-left", "auto"); Hint("margin-right", "auto"); }
                }
                if (element.GetAttribute("background") is { } tableBg && tableBg.Trim() is { } tableBgTrim && tableBgTrim.Length > 0)
                    Hint("background-image", "url(\"" + tableBgTrim.Replace("\"", "%22") + "\")");
                if (element.GetAttribute("bordercolor") is { } tableBc && tableBc.Trim() is { } tableBcTrim && tableBcTrim.Length > 0)
                {
                    Hint("border-top-color", tableBcTrim); Hint("border-right-color", tableBcTrim);
                    Hint("border-bottom-color", tableBcTrim); Hint("border-left-color", tableBcTrim);
                }
            }
            if (tag is "caption")
            {
                if (element.GetAttribute("align")?.Trim().ToLowerInvariant() is "bottom") Hint("caption-side", "bottom");
            }
            if (tag is "thead" or "tbody" or "tfoot" or "tr" or "td" or "th" or "col" or "colgroup" or "caption")
            {
                if (element.GetAttribute("bordercolor") is { } bc && bc.Trim() is { } bcTrim && bcTrim.Length > 0)
                {
                    Hint("border-top-color", bcTrim); Hint("border-right-color", bcTrim);
                    Hint("border-bottom-color", bcTrim); Hint("border-left-color", bcTrim);
                }
            }
            // Embedded/img/object alignment, spacing and framing (HTML rendering 15.4.3 PH).
            if (tag is "embed" or "iframe" or "img" or "object" || (tag is "input" && string.Equals(element.GetAttribute("type"), "image", StringComparison.OrdinalIgnoreCase)))
            {
                if (element.GetAttribute("align")?.Trim().ToLowerInvariant() is { } embAlign)
                {
                    if (embAlign is "left") Hint("float", "left");
                    else if (embAlign is "right") Hint("float", "right");
                    else if (embAlign is "top") Hint("vertical-align", "top");
                    else if (embAlign is "baseline") Hint("vertical-align", "baseline");
                    else if (embAlign is "texttop") Hint("vertical-align", "text-top");
                    else if (embAlign is "absmiddle" or "abscenter") Hint("vertical-align", "middle");
                    else if (embAlign is "bottom") Hint("vertical-align", "bottom");
                }
                if (Dimension(element.GetAttribute("hspace")) is { } hspace) { Hint("margin-left", hspace); Hint("margin-right", hspace); }
                if (Dimension(element.GetAttribute("vspace")) is { } vspace) { Hint("margin-top", vspace); Hint("margin-bottom", vspace); }
                if (element.GetAttribute("border")?.Trim() is { } borderRaw && borderRaw.Length > 0
                    && int.TryParse(borderRaw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var borderN)
                    && borderN > 0)
                {
                    var bw = borderN + "px";
                    Hint("border-top-width", bw); Hint("border-right-width", bw);
                    Hint("border-bottom-width", bw); Hint("border-left-width", bw);
                    Hint("border-top-style", "solid"); Hint("border-right-style", "solid");
                    Hint("border-bottom-style", "solid"); Hint("border-left-style", "solid");
                }
            }
            if (tag is "iframe")
            {
                // frameborder=0 (or an unparsable value) collapses the border (15.4.3 PH).
                if (element.GetAttribute("frameborder")?.Trim() is { } fb)
                {
                    if (!int.TryParse(fb, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var fbN) || fbN == 0)
                    {
                        Hint("border-top-width", "0"); Hint("border-right-width", "0");
                        Hint("border-bottom-width", "0"); Hint("border-left-width", "0");
                    }
                }
            }
            if (tag is "body")
            {
                // Body margins and colors (HTML rendering 15.2 PH). Container-frame
                // marginheight/marginwidth need frame plumbing; only the body's own
                // attributes are mapped here (named simplification).
                static string MarginAttr(string? raw)
                {
                    if (raw is not null && int.TryParse(raw.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 0)
                        return n + "px";
                    return "8px";
                }
                var mhRaw = element.GetAttribute("marginheight") ?? element.GetAttribute("topmargin");
                if (mhRaw is not null)
                {
                    var v = MarginAttr(mhRaw); Hint("margin-top", v); Hint("margin-bottom", v);
                }
                var mwRaw = element.GetAttribute("marginwidth") ?? element.GetAttribute("leftmargin");
                if (mwRaw is not null)
                {
                    var v = MarginAttr(mwRaw); Hint("margin-left", v); Hint("margin-right", v);
                }
                if (element.GetAttribute("background") is { } bg && bg.Trim() is { } bgTrim && bgTrim.Length > 0)
                    Hint("background-image", "url(\"" + bgTrim.Replace("\"", "%22") + "\")");
                if (element.GetAttribute("text") is { } text && text.Trim() is { } textTrim && textTrim.Length > 0)
                    Hint("color", textTrim);
            }
            if (tag is "pre")
            {
                if (element.GetAttribute("wrap") is not null) Hint("white-space", "pre-wrap");
            }
            if (tag is "textarea")
            {
                if (element.GetAttribute("wrap")?.Trim().ToLowerInvariant() is "off") Hint("white-space", "pre");
            }
            if (tag is "marquee")
            {
                if (element.GetAttribute("bgcolor") is { } mbg && mbg.Trim() is { } mbgTrim && mbgTrim.Length > 0) Hint("background-color", mbgTrim);
                if (Dimension(element.GetAttribute("width")) is { } mw2) Hint("width", mw2);
                if (Dimension(element.GetAttribute("height")) is { } mh2) Hint("height", mh2);
                if (Dimension(element.GetAttribute("hspace")) is { } mhs) { Hint("margin-left", mhs); Hint("margin-right", mhs); }
                if (Dimension(element.GetAttribute("vspace")) is { } mvs) { Hint("margin-top", mvs); Hint("margin-bottom", mvs); }
            }
            if (tag is "hr")
            {
                if (element.GetAttribute("align")?.Trim().ToLowerInvariant() is { } hrAlign)
                {
                    if (hrAlign is "left") { Hint("margin-left", "0"); Hint("margin-right", "auto"); }
                    else if (hrAlign is "right") { Hint("margin-left", "auto"); Hint("margin-right", "0"); }
                    else if (hrAlign is "center") { Hint("margin-left", "auto"); Hint("margin-right", "auto"); }
                }
                if (Dimension(element.GetAttribute("width")) is { } hrW) Hint("width", hrW);
                if (element.GetAttribute("color") is { } hrColor && hrColor.Trim() is { } hrColorTrim && hrColorTrim.Length > 0)
                    Hint("color", hrColorTrim);
                bool hrSolid = element.GetAttribute("color") is not null || element.GetAttribute("noshade") is not null;
                if (hrSolid) Hint("border-style", "solid");
                if (element.GetAttribute("size")?.Trim() is { } hrSize && hrSize.Length > 0)
                {
                    if (hrSolid)
                    {
                        if (double.TryParse(hrSize, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sizeN))
                        {
                            var half = (sizeN / 2).ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
                            Hint("border-top-width", half); Hint("border-right-width", half);
                            Hint("border-bottom-width", half); Hint("border-left-width", half);
                        }
                    }
                    else if (int.TryParse(hrSize, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var sizeI))
                    {
                        if (sizeI == 1) Hint("border-bottom-width", "0");
                        else if (sizeI > 1) Hint("height", (sizeI - 2) + "px");
                    }
                }
            }
            if (tag is "br")
            {
                // The clear attribute of a line break is the CSS clear
                // property as a presentational hint (HTML rendering
                // rules): all maps to both, none to none.
                if (element.GetAttribute("clear") is { } clearAttr)
                    Hint("clear", clearAttr.Trim().ToLowerInvariant() switch { "all" => "both", "none" => "none", var v => v });
            }
            if (tag is "ol" or "ul" or "li")
            {
                // The type attribute of a list is list-style-type
                // as a presentational hint (HTML rendering rules):
                // 1/a/A/i/I on ol, disc/circle/square/none on ul, either
                // set on li. Matching is case-sensitive (Leads backlog
                // block B item 2).
                if (element.GetAttribute("type") is { } listType)
                {
                    // ol takes the numeric set, ul the disc set, li either (plus none on ul/li).
                    var t = listType.Trim();
                    string? mapped = (tag is "ol" or "li", t) switch
                    {
                        (true, "1") => "decimal",
                        (true, "a") => "lower-alpha",
                        (true, "A") => "upper-alpha",
                        (true, "i") => "lower-roman",
                        (true, "I") => "upper-roman",
                        _ => null,
                    };
                    if (mapped is null && tag is not "ol")
                    {
                        mapped = string.Equals(t, "none", StringComparison.OrdinalIgnoreCase) ? "none" : t switch
                        {
                            "disc" => "disc",
                            "circle" => "circle",
                            "square" => "square",
                            _ => null,
                        };
                    }
                    if (mapped is not null) Hint("list-style-type", mapped);
                }
            }
            // bgcolor is a presentational hint parsed with the HTML
            // legacy color rules; a value those rules reject (empty,
            // transparent) maps to nothing, leaving the property to
            // CSS. The hint carries the parsed color normalized to
            // #rrggbb so every plain-CSS consumer resolves it.
            if (element.GetAttribute("bgcolor") is { } bgcolor
                && CssColor.TryParseLegacyColor(bgcolor, out var legacy))
            {
                static byte Chan(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
                Hint("background-color", $"#{Chan(legacy.R):x2}{Chan(legacy.G):x2}{Chan(legacy.B):x2}");
            }
            // th whose parent text-align computes to initial is centered (legend-kin UA rule, 15.2).
            if (tag is "th" && !winners.ContainsKey("text-align"))
            {
                string? parentAlign = null;
                var parNode = element.Parent;
                if (parNode is not null && result.TryGetValue(parNode.Id, out var parComputed)) parentAlign = parComputed.Get("text-align");
                if (parentAlign is null or "initial" or "start")
                    Offer(new CssDeclaration("text-align", "center"), 1, new(0, 0, 0), -1, null);
            }
            // Text-entry inputs with dir=auto take plaintext bidi (15.3.5 prose UA rule).
            if (tag is "input" && string.Equals(element.GetAttribute("dir"), "auto", StringComparison.OrdinalIgnoreCase))
            {
                var inputType = (element.GetAttribute("type") ?? "text").Trim().ToLowerInvariant();
                if (inputType is "text" or "search" or "tel" or "url" or "email" or "password")
                    Hint("unicode-bidi", "plaintext");
            }
            // Quirks-mode form margin (15.3.3 quirks rule); the quirks flag is already computed below.
            if (string.Equals(element.Name, "form", StringComparison.OrdinalIgnoreCase) && document.CompatMode == HtmlCompatMode.Quirks)
                Hint("margin-block-end", "1em");
            var inline = element.GetAttribute("style");
            if (inline is not null)
            {
                var declarations = CssStylesheet.ParseDeclarations(inline, inlineDiagnostic);
                for (int i = 0; i < declarations.Length; i++) Offer(declarations[i], declarations[i].Important ? 4 : 2, new(0, 0, 0), i, null);
            }
            var parent = element.Parent;
            ComputedStyle? parentStyle = parent is not null && result.TryGetValue(parent.Id, out var psMain) ? psMain : null;
            double parentFontPx = parent is not null && fontSizePx.TryGetValue(parent.Id, out var pfsMain) ? pfsMain : 16;
            var parentAnchor = parent is not null && fontSizeAnchor.TryGetValue(parent.Id, out var pfaMain) ? pfaMain : FontSizeAnchor.Standard;
            // Scoped roots have no result entry: the seed stands in.
            // The seed is the :host-merged host style when any :host
            // rule matched (so the subtree inherits through it).
            if (parentStyle is null && parent is not null && scopeRoot is not null && parent.Id == scopeRoot.Id && effSeedStyle is not null)
            { parentStyle = effSeedStyle; parentFontPx = effSeedFontPx; parentAnchor = seedAnchor; }
            offerTicks += computeWatch.ElapsedTicks - offerStart;
            var resolveStart = computeWatch.ElapsedTicks;
            // The table text-align cut (simple-first geometry stage,
            // cluster K4, Hacker News): text-align is not inherited
            // INTO a table box when the document is in quirks mode
            // (any value -- the quirks-mode rule) or when the
            // inherited value is the <center> element's internal
            // -webkit-center (any mode: that value centres the
            // center element's own content and block children and
            // stops at a table boundary -- Chrome's computed styles
            // read start on the table and its cells in both modes).
            // The table's own cascaded text-align is untouched and
            // inherits into its cells normally. A table box is an
            // element whose winning display is table / inline-table;
            // with no display winner (a cascade run without the UA
            // sheet) a <table> element stands in.
            bool cutTextAlign = false;
            if (parentStyle?.Get("text-align") is { } parentTextAlign
                && (document.CompatMode == HtmlCompatMode.Quirks || parentTextAlign == "-webkit-center"))
            {
                cutTextAlign = winners.TryGetValue("display", out var displayWinner)
                    ? displayWinner.Value is "table" or "inline-table"
                    : string.Equals(element.Name, "table", StringComparison.OrdinalIgnoreCase);
            }
            bool quirksTextEntry = document.CompatMode == HtmlCompatMode.Quirks
                && (string.Equals(element.Name, "input", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(element.Name, "textarea", StringComparison.OrdinalIgnoreCase));
            bool quirksForm = document.CompatMode == HtmlCompatMode.Quirks
                && string.Equals(element.Name, "form", StringComparison.OrdinalIgnoreCase);
            var (style, fontPx, anchor) = ResolveStyle(winners, runners, parentStyle, parentFontPx, parentAnchor, rootFontPx, media, initialValues, cutTextAlign, quirksTextEntry, quirksForm);
            resolveStyleTicks += computeWatch.ElapsedTicks - resolveStart;
            result.Add(element.Id, style);
            fontSizePx[element.Id] = fontPx;
            fontSizeAnchor[element.Id] = anchor;
            // The document element (the first element in document
            // scope whose parent is not an element) sets the rem
            // base for everything after it in the walk, including
            // its own pseudo-elements below.
            if (scopeRoot is null && !rootSeen && (element.Parent is null || element.Parent.Kind != BrowserNodeKind.Element))
            { rootFontPx = fontPx; rootSeen = true; }
            if (pseudoMatches.TryGetValue(element.Id, out var elementPseudoRules))
            {
                foreach (var pseudo in new[] { "before", "after" })
                {
                    var (pw, pRunners, pOffer, _) = NewOfferSet();
                    bool any = false;
                    foreach (var (rule, origin, order, rulePseudo) in elementPseudoRules)
                    {
                        if (rulePseudo != pseudo) continue;
                        foreach (var declaration in rule.Declarations) { pOffer(declaration, TierOf(origin, declaration.Important), rule.Selector.Specificity, order, rule.Layer); any = true; }
                    }
                    if (!any) continue;
                    var (pStyle, _, _) = ResolveStyle(pw, pRunners, style, fontPx, anchor, rootFontPx, media, initialValues);
                    pseudos[element.Id + "::" + pseudo] = pStyle;
                }
            }
        }
        // The :host-merged host style publishes as the host's
        // entry, so the caller merges it over the document style.
        if (overlayHost is not null && effSeedStyle is not null) result[overlayHost.Id] = effSeedStyle;
        if (scopeRoot is null)
            LastDocumentCascade = (document, document.Version, rulesByElement, layerRank, allRules.Length);
        LastInlineDiagnostics = inlineDiagnostics;
        LastTimings = (matchMs, computeWatch.ElapsedMilliseconds - matchMs,
            (long)(offerTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency),
            (long)(resolveStyleTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency),
            allRules.Length, fallbackRules, allElements.Length, distinctSelectors.Count, memoHits);
        return (result, pseudos);
    }


    /// <summary>Where an element's used font size is anchored, for
    /// the family-default rule at the font-size computation in
    /// ResolveStyle (section 278): a size anchored to a family
    /// default (Standard, 16px, or Fixed, 13px) re-derives to the
    /// other family's default when an element's primary family
    /// crosses the standard/fixed class boundary; an Explicit
    /// size (an absolute length, an absolute keyword, a calc) is
    /// never re-derived, and neither are its descendants'.
    /// </summary>
    private enum FontSizeAnchor : byte { Standard, Fixed, Explicit }

    private static double DefaultSize(FontSizeAnchor anchor) => anchor == FontSizeAnchor.Fixed ? 13 : 16;

    /// <summary>Whether a computed font-family list's PRIMARY family
    /// is the generic monospace family: the first list entry, when
    /// it is the unquoted keyword monospace (a quoted 'monospace'
    /// is a named family, not the generic). Chrome 158 measured
    /// (section 278): the generic alone carries the fixed default
    /// size; ui-monospace computes at the standard default, and a
    /// named first family ('Courier New', monospace) does too.
    /// </summary>
    private static bool PrimaryFamilyIsFixed(string? familyList)
    {
        if (string.IsNullOrWhiteSpace(familyList)) return false;
        int end = familyList.Length;
        char quote = '\0';
        for (int i = 0; i < familyList.Length; i++)
        {
            var c = familyList[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == ',') { end = i; break; }
        }
        var first = familyList[..end].Trim();
        if (first.Length == 0 || first[0] is '\'' or '"') return false;
        return first.Equals("monospace", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a font-size supply is font-relative (em,
    /// rem, %, ex, ch, larger, smaller): such a supply resolves
    /// against the parent's used size, and when the result lands
    /// exactly on the parent anchor's default the size keeps that
    /// anchor (Chrome 158 measured, section 278: a 1em parent
    /// does not stop a monospace child re-deriving to 13px, where
    /// a 16px parent does). Absolute lengths, viewport units and
    /// calc() anchor Explicit.</summary>
    private static bool IsFontRelativeSupply(string raw)
    {
        var t = raw.Trim().ToLowerInvariant();
        if (t is "larger" or "smaller") return true;
        try
        {
            var len = CssLength.Parse(t);
            return len.Unit is CssLengthUnit.Em or CssLengthUnit.Rem or CssLengthUnit.Percent or CssLengthUnit.Ch or CssLengthUnit.Ex;
        }
        catch (FormatException) { return false; }
    }

    /// <summary>Resolves one element's (or pseudo-element's) winning
    /// declarations into a computed style: inheritance from the parent
    /// style, custom-property resolution, var() substitution, the
    /// pending-shorthand pass, and the line-height/font-size
    /// computation. Returns the style, the element's font size in
    /// px and the size's anchor (the pseudo-element's parent size
    /// is its origin's, and its parent anchor the origin's
    /// anchor).</summary>
    private static (ComputedStyle Style, double FontPx, FontSizeAnchor Anchor) ResolveStyle(
        Dictionary<string, (int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value)> winners,
        Dictionary<string, List<(int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value)>> runners,
        ComputedStyle? parentStyle, double parentFontPx, FontSizeAnchor parentAnchor, double rootFontPx, CssMediaContext media,
        IReadOnlyDictionary<string, string>? initialValues, bool cutTextAlignInheritance = false,
        bool quirksTextEntry = false, bool quirksForm = false)
    {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (initialValues is not null) foreach (var (property, value) in initialValues) values[CssStylesheet.NormalizeProperty(property)] = value;
            if (parentStyle is not null)
                foreach (var property in InheritedProperties)
                {
                    // The table text-align cut (the caller decides):
                    // the inherited value never enters the values a
                    // table box starts from, so the table's subtree
                    // inherits the table's own cascaded text-align or
                    // the initial value, exactly as a browser's
                    // computed styles read.
                    if (cutTextAlignInheritance && property == "text-align") continue;
                    if (parentStyle.Get(property) is { } inherited) values[property] = inherited;
                }
            // Custom properties (--name) inherit by default and are resolved
            // against the element's own environment (inherited values
            // overlaid with its own declarations). A custom property whose
            // value cannot be substituted — an undefined reference without
            // a fallback, or a reference cycle — is invalid at
            // computed-value time and behaves as unset: it inherits.
            // Performance (responsiveness work): a theme-heavy page
            // defines hundreds of custom properties at the root and
            // every element inherits all of them; copying the set per
            // element dominated the cascade. The parent's extracted
            // set is cached on the parent style object, and an
            // element with no custom declarations of its own SHARES
            // that set (it is only read in that branch) instead of
            // copying it.
            var ownCustoms = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (property, winner) in winners)
                if (property.StartsWith("--", StringComparison.Ordinal)) ownCustoms[property] = winner.Value;
            Dictionary<string, string>? parentCustoms = null;
            if (parentStyle is not null)
                parentCustoms = CustomsByStyle.GetValue(parentStyle, static style =>
                {
                    var extracted = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var (key, value) in style.Values)
                        if (key.StartsWith("--", StringComparison.Ordinal)) extracted[key] = value;
                    return extracted;
                });
            var customs = ownCustoms.Count == 0
                ? parentCustoms ?? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(parentCustoms ?? new Dictionary<string, string>(StringComparer.Ordinal), StringComparer.Ordinal);
            var resolvedCustoms = new Dictionary<string, string>(StringComparer.Ordinal);
            string? ResolveCustom(string name, HashSet<string> visiting)
            {
                if (resolvedCustoms.TryGetValue(name, out var done)) return done;
                if (!ownCustoms.TryGetValue(name, out var raw))
                    return customs.TryGetValue(name, out var inheritedOnly) ? inheritedOnly : null;
                if (!visiting.Add(name)) return null; // reference cycle
                // A custom property whose value is a CSS-wide keyword
                // is invalid at computed-value time (the keyword is
                // the one token stream a custom property may not
                // carry): it behaves as unset, which for a custom
                // property means it inherits.
                var trimmed = raw.Trim();
                var substituted = trimmed.Equals("inherit", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Equals("initial", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Equals("unset", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Equals("revert", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Equals("revert-layer", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : SubstituteVars(raw, n => ResolveCustom(n, visiting));
                visiting.Remove(name);
                var resolved = substituted ?? (customs.TryGetValue(name, out var inh) ? inh : null);
                if (resolved is not null) resolvedCustoms[name] = resolved;
                return resolved;
            }
            foreach (var name in ownCustoms.Keys)
            {
                var resolved = ResolveCustom(name, new HashSet<string>(StringComparer.Ordinal));
                if (resolved is not null) customs[name] = resolved; else customs.Remove(name);
            }
            // Ordinary properties: substitute var() references against the
            // resolved custom properties. A value that cannot be
            // substituted is invalid at computed-value time: the property
            // is unset, leaving the inherited or initial value in place.
            // The pre-winner snapshot is only read by the pending-
            // shorthand pass, and only when a shorthand winner
            // carries var(): take it lazily there, not per element.
            Dictionary<string, string>? preWinnerValues = null;
            // The element's own font-size supply, classified at the
            // font-size computation below (section 278): the winning
            // declared value after var() substitution (a direct
            // font-size winner here, a font shorthand's size
            // component in the pending pass), the wide keyword when
            // one carries it, or "inherit" when the winning
            // declaration is invalid at computed-value time (a
            // failed substitution behaves as unset, which for the
            // inherited font-size takes the parent's computed
            // size). Null when the element declares no size at all.
            string? ownFontSizeRaw = null;
            foreach (var (property, winner) in winners)
            {
                if (property.StartsWith("--", StringComparison.Ordinal)) continue;
                var value = winner.Value;
                if (value.Contains("var(", StringComparison.OrdinalIgnoreCase))
                {
                    var substituted = SubstituteVars(value, name => customs.TryGetValue(name, out var cv) ? cv : null);
                    if (substituted is null)
                    {
                        if (property == "font-size") ownFontSizeRaw = "inherit";
                        continue;
                    }
                    value = substituted;
                }
                if (property == "display")
                {
                    // A var() that resolved to a display value box
                    // generation does not implement is invalid at
                    // computed-value time, like a failed
                    // substitution above: the property is unset.
                    // The UA origin's declaration has already lost
                    // the winner competition at this point, so this
                    // path (only reachable through var()) lands on
                    // the initial value where the offer-time filter
                    // would have kept the UA value -- a recorded
                    // approximation.
                    if (!CssSupports.IsImplementedDisplayValue(value)) continue;
                    value = CssSupports.NormalizeDisplayValue(value);
                }
                if (property == "font-size") ownFontSizeRaw = value;
                values[property] = value;
            }
            foreach (var (key, value) in customs) values[key] = value;
            // Pending shorthands: a winning background/border/font whose
            // value contains var() expands now, at its own cascade
            // position. For each longhand the shorthand could set, its
            // component applies when the shorthand's position beats the
            // longhand's own winner (or the longhand has none); when
            // substitution fails the longhand is invalid at
            // computed-value time — unset, restoring the inherited or
            // initial value the winner loop started from. A component
            // the substituted value does not carry leaves the longhand
            // as it stands, matching the literal-shorthand expansion.
            foreach (var shorthand in new[] { "background", "border", "border-top", "border-right", "border-bottom", "border-left", "border-radius", "font", "margin", "padding", "flex", "flex-flow", "columns", "grid-template", "grid-area", "grid-row", "grid-column", "text-decoration", "list-style", "margin-inline", "margin-block", "padding-inline", "padding-block", "inset-inline", "inset-block", "border-inline", "border-block", "border-inline-start", "border-inline-end", "border-block-start", "border-block-end", "inset", "overflow", "overscroll-behavior", "gap", "grid-gap", "scroll-margin", "scroll-padding", "scroll-margin-block", "scroll-margin-inline", "scroll-padding-block", "scroll-padding-inline", "overflow-clip-margin", "place-content", "place-items", "place-self", "text-wrap", "font-synthesis", "text-emphasis", "container", "caret", "animation-delay", "animation-range", "contain-intrinsic-size", "interest-delay" })
            {
                if (!winners.TryGetValue(shorthand, out var sw)) continue;

                if (!sw.Value.Contains("var(", StringComparison.OrdinalIgnoreCase)) continue;
                // The snapshot the failure path restores from: the
                // values as they stood after inheritance/initials,
                // before the winner loop — reconstructed here from
                // the parent's inherited set when first needed.
                preWinnerValues ??= BuildPreWinnerValues(parentStyle, initialValues, cutTextAlignInheritance);
                (int, int, SelectorSpecificity, int, int) sKey = (sw.Tier, sw.LayerKey, sw.Specificity, sw.Order, sw.Sequence);
                var substituted = SubstituteVars(sw.Value, name => customs.TryGetValue(name, out var cv) ? cv : null);
                IReadOnlyList<(string Property, string Value)> expansion = substituted is null
                    ? []
                    : shorthand switch
                    {
                        "background" => CssShorthand.ExpandBackground(substituted),
                        "border" => CssShorthand.ExpandBorder(substituted),
                        "border-top" or "border-right" or "border-bottom" or "border-left" => CssShorthand.ExpandBorderSide(shorthand["border-".Length..], substituted),
                        "border-radius" => CssShorthand.ExpandBorderRadius(substituted),

                        "font" => CssShorthand.ExpandFont(substituted),
                        "flex" => CssShorthand.ExpandFlex(substituted),
                        "flex-flow" => CssShorthand.ExpandFlexFlow(substituted),
                        "columns" => CssShorthand.ExpandColumns(substituted),
                        "grid-template" => CssShorthand.ExpandGridTemplate(substituted),
                        "grid-area" => CssShorthand.ExpandGridArea(substituted),
                        "grid-row" or "grid-column" => CssShorthand.ExpandGridLine(shorthand, substituted),
                        "text-decoration" => CssShorthand.ExpandTextDecoration(substituted),
                        "list-style" => CssShorthand.ExpandListStyle(substituted),
                        "margin-inline" or "margin-block" or "padding-inline" or "padding-block" or "inset-inline" or "inset-block" => CssShorthand.ExpandLogicalAxis(shorthand, substituted),
                        "border-inline" or "border-block" => CssShorthand.ExpandBorderAxis(shorthand["border-".Length..], substituted),
                        "border-inline-start" or "border-inline-end" or "border-block-start" or "border-block-end" => CssShorthand.ExpandBorderSide(shorthand["border-".Length..], substituted),
                        "inset" => CssShorthand.ExpandInset(substituted),
                        "overflow" => CssShorthand.ExpandAxisPair("overflow-x", "overflow-y", substituted),
                        "overscroll-behavior" => CssShorthand.ExpandAxisPair("overscroll-behavior-x", "overscroll-behavior-y", substituted),
                        "gap" or "grid-gap" => CssShorthand.ExpandAxisPair("row-gap", "column-gap", substituted),
                        "scroll-margin-block" or "scroll-margin-inline" or "scroll-padding-block" or "scroll-padding-inline" => CssShorthand.ExpandLogicalAxis(shorthand, substituted),
                        "place-content" => CssShorthand.ExpandPlace("align-content", "justify-content", PlaceAlignContent, PlaceJustifyContent, substituted),
                        "place-items" => CssShorthand.ExpandPlace("align-items", "justify-items", PlaceAlignItems, PlaceJustifyItems, substituted),
                        "place-self" => CssShorthand.ExpandPlace("align-self", "justify-self", PlaceAlignSelf, PlaceJustifySelf, substituted),
                        "text-wrap" => CssShorthand.ExpandTextWrap(substituted),
                        "font-synthesis" => CssShorthand.ExpandFontSynthesis(substituted),
                        "text-emphasis" => CssShorthand.ExpandTextEmphasis(substituted),
                        "container" => CssShorthand.ExpandContainer(substituted),
                        "caret" => CssShorthand.ExpandCaret(substituted),
                        "animation-delay" => CssShorthand.ExpandAxisPair("animation-delay-start", "animation-delay-end", substituted),
                        "animation-range" => CssShorthand.ExpandAxisPair("animation-range-start", "animation-range-end", substituted),
                        "contain-intrinsic-size" => CssShorthand.ExpandAxisPair("contain-intrinsic-width", "contain-intrinsic-height", substituted),
                        "interest-delay" => CssShorthand.ExpandAxisPair("interest-delay-start", "interest-delay-end", substituted),
                        _ => CssShorthand.ExpandEdgeShorthand(shorthand, substituted),
                    };
                var candidates = shorthand switch
                {
                    // Section 284 tail candidates mirror the Offer branches above.
                    "inset" => new[] { "top", "right", "bottom", "left" },
                    "overflow" => new[] { "overflow-x", "overflow-y" },
                    "overscroll-behavior" => new[] { "overscroll-behavior-x", "overscroll-behavior-y" },
                    "gap" or "grid-gap" => new[] { "row-gap", "column-gap" },
                    "scroll-margin-block" or "scroll-margin-inline" or "scroll-padding-block" or "scroll-padding-inline" => new[] { shorthand + "-start", shorthand + "-end" },
                    "place-content" => new[] { "align-content", "justify-content" },
                    "place-items" => new[] { "align-items", "justify-items" },
                    "place-self" => new[] { "align-self", "justify-self" },
                    "text-wrap" => new[] { "text-wrap-mode", "text-wrap-style" },
                    "font-synthesis" => new[] { "font-synthesis-weight", "font-synthesis-style", "font-synthesis-small-caps", "font-synthesis-position" },
                    "text-emphasis" => new[] { "text-emphasis-style", "text-emphasis-color" },
                    "container" => new[] { "container-name", "container-type" },
                    "caret" => new[] { "caret-color", "caret-shape" },
                    "animation-delay" => new[] { "animation-delay-start", "animation-delay-end" },
                    "animation-range" => new[] { "animation-range-start", "animation-range-end" },
                    "contain-intrinsic-size" => new[] { "contain-intrinsic-width", "contain-intrinsic-height" },
                    "interest-delay" => new[] { "interest-delay-start", "interest-delay-end" },
                    "background" => new[] { "background-color", "background-image", "background-position", "background-size", "background-repeat", "background-origin", "background-clip", "background-attachment" },
                    "border" => new[] { "border-width", "border-style", "border-color" },
                    "border-top" or "border-right" or "border-bottom" or "border-left" => new[] { shorthand + "-width", shorthand + "-style", shorthand + "-color" },
                    "border-radius" => new[] { "border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius", "border-bottom-left-radius" },
                    "font" => new[] { "font-style", "font-variant", "font-weight", "font-size", "line-height", "font-family" },
                    "flex" => new[] { "flex-grow", "flex-shrink", "flex-basis" },
                    "flex-flow" => new[] { "flex-direction", "flex-wrap" },
                    "columns" => new[] { "column-width", "column-count" },
                    "grid-template" => new[] { "grid-template-rows", "grid-template-columns", "grid-template-areas" },
                    "grid-area" => new[] { "grid-row-start", "grid-column-start", "grid-row-end", "grid-column-end" },
                    "grid-row" => new[] { "grid-row-start", "grid-row-end" },
                    "grid-column" => new[] { "grid-column-start", "grid-column-end" },
                    "text-decoration" => new[] { "text-decoration-line", "text-decoration-style", "text-decoration-color", "text-decoration-thickness" },
                    "list-style" => new[] { "list-style-type", "list-style-position", "list-style-image" },
                    "margin-inline" or "margin-block" or "padding-inline" or "padding-block" or "inset-inline" or "inset-block" => new[] { shorthand + "-start", shorthand + "-end" },
                    "border-inline" or "border-block" => new[] { shorthand + "-start-width", shorthand + "-start-style", shorthand + "-start-color", shorthand + "-end-width", shorthand + "-end-style", shorthand + "-end-color" },
                    "border-inline-start" or "border-inline-end" or "border-block-start" or "border-block-end" => new[] { shorthand + "-width", shorthand + "-style", shorthand + "-color" },
                    _ => new[] { shorthand + "-top", shorthand + "-right", shorthand + "-bottom", shorthand + "-left" },
                };
                foreach (var longhand in candidates)

                {
                    bool beats = !winners.TryGetValue(longhand, out var lw)
                        || sKey.CompareTo((lw.Tier, lw.LayerKey, lw.Specificity, lw.Order, lw.Sequence)) > 0;
                    if (!beats) continue;
                    if (substituted is null)
                    {
                        if (shorthand == "font" && longhand == "font-size") ownFontSizeRaw = "inherit";
                        if (preWinnerValues.TryGetValue(longhand, out var pre)) values[longhand] = pre;
                        else values.Remove(longhand);
                        continue;
                    }
                    foreach (var (p, v) in expansion)
                        if (p == longhand) { values[longhand] = v; if (shorthand == "font" && longhand == "font-size") ownFontSizeRaw = v; break; }
                }
            }
            // CSS-wide keywords (CSS Cascading 5: a winning value of
            // inherit / initial / unset / revert applies to EVERY
            // property, not just the inherited set): inherit takes
            // the parent's computed value, initial the property's
            // initial value, unset whichever of the two the
            // property's own inheritance prescribes. Resolution
            // belongs here, at computed-value time -- after var()
            // substitution, which may itself produce a keyword --
            // so no downstream consumer (box generation, layout,
            // paint, the style API) ever sees the keyword. Before
            // this pass an unresolved display:inherit reached box
            // generation, whose display table has no keyword
            // entry: kevlar's stamped icon svg (component CSS sets
            // display:inherit on it) silently lost its box and
            // vanished from layout while its wrapper span and div
            // boxed normally. revert / revert-layer roll back
            // through the retained runner-up stack (ApplyRevert,
            // T2e); a normal-weight winner with nothing to roll
            // back to, and any important winner, take the unset
            // path (recorded approximation).
            static bool IsWideKeyword(string value, out string keyword)
            {
                keyword = value.Trim().ToLowerInvariant();
                return keyword is "inherit" or "initial" or "unset" or "revert" or "revert-layer";
            }
            void ApplyWideKeyword(string property, string keyword)
            {
                bool takeParent = keyword == "inherit"
                    || (keyword != "initial" && InheritedProperties.Contains(property));
                // Under the table text-align cut an explicit inherit
                // or unset on the table resolves as the initial value
                // too: the cut is on the inheritance step itself, not
                // on how the value arrived there.
                if (cutTextAlignInheritance && property == "text-align") takeParent = false;
                string? resolved = null;
                if (takeParent && parentStyle is not null) resolved = parentStyle.Get(property);
                if (resolved is null && initialValues is not null
                    && initialValues.TryGetValue(property, out var initial)) resolved = initial;
                // Section 284: the tail's spec initial for the `initial`
                // (and non-inheriting `unset`) keyword path.
                if (resolved is null && CssPropertyTail.Initials.TryGetValue(property, out var tailInitial)) resolved = tailInitial;
                if (resolved is null) values.Remove(property);
                else values[property] = resolved;
            }
            // T2e: revert / revert-layer rollback (CSS Cascading
            // 5). Every other wide keyword resolves in place
            // above, but revert needs the declaration the cascade
            // would have produced one step back -- the previous
            // origin (revert) or the previous layer of the same
            // origin (revert-layer, falling back to the previous
            // origin when its origin has no earlier layer) -- and
            // winner resolution has already collapsed that stack
            // away. NewOfferSet retains the losing declarations
            // per property (KeepRunner, the top 16 by cascade
            // key); this walks that stack strongest-first from
            // the winning declaration's position and resolves the
            // first declaration sorting into the rollback target.
            // A target carrying var() substitutes against the
            // resolved customs (a failure is invalid at
            // computed-value time: the unset path, as in the
            // winner loop); a target carrying a further revert /
            // revert-layer steps the walk on from its own
            // position. Only normal-weight winners roll back, per
            // the T2e stop-note (06b): an important winner keeps
            // the unset path below (the important-layer reversal
            // is the deferred hard part), as do inherit /
            // initial / unset winners. Assigns values[property]
            // (or removes it) exactly as ApplyWideKeyword does,
            // and returns the string the font-size supply must
            // take: the resolved value, the inner keyword it
            // resolved through, or the outer keyword on the
            // fallback paths (which reproduce today's supply
            // behaviour); null leaves the supply alone (the
            // removal paths).
            string? ApplyRevert(string property, string keyword)
            {
                // No winner (a shorthand-only longhand), an
                // important winner, or no retained stack: revert
                // with nothing to roll back to behaves as unset --
                // which is also today's behaviour on this path.
                if (!winners.TryGetValue(property, out var winner) || winner.Tier >= 3
                    || !runners.TryGetValue(property, out var stack) || stack.Count == 0)
                { ApplyWideKeyword(property, keyword); return keyword; }
                // The cascade position rolled back from: the
                // winning declaration first, then each
                // revert-valued target stepped onto. Every step
                // moves strictly down the cascade key, so the walk
                // terminates.
                (int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence) pos =
                    (winner.Tier, winner.LayerKey, winner.Specificity, winner.Order, winner.Sequence);
                var stepKeyword = keyword;
                while (true)
                {
                    // This engine has no user origin (TierOf folds
                    // it into the author tiers): origin class 0 is
                    // the UA tiers, 1 the author tiers.
                    int posOrigin = pos.Tier == 0 ? 0 : 1;
                    (int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value)? target = null;
                    for (int pass = 0; pass < 2 && target is null; pass++)
                    {
                        foreach (var runner in stack)
                        {
                            if (runner.Tier >= 3) continue;
                            (int, int, SelectorSpecificity, int, int) rkey = (runner.Tier, runner.LayerKey, runner.Specificity, runner.Order, runner.Sequence);
                            if (rkey.CompareTo(pos) >= 0) continue;
                            int rOrigin = runner.Tier == 0 ? 0 : 1;
                            bool inTarget;
                            if (stepKeyword == "revert" || pass == 1)
                                inTarget = rOrigin < posOrigin;
                            else
                                inTarget = rOrigin == posOrigin && runner.LayerKey < pos.LayerKey;
                            if (!inTarget) continue;
                            if (target is null || rkey.CompareTo((target.Value.Tier, target.Value.LayerKey, target.Value.Specificity, target.Value.Order, target.Value.Sequence)) > 0)
                                target = runner;
                        }
                        // A revert-layer with no earlier layer in
                        // its origin falls back to the previous
                        // origin (CSS Cascading 5); revert goes
                        // there directly.
                        if (stepKeyword == "revert") break;
                    }
                    if (target is null) { ApplyWideKeyword(property, keyword); return keyword; }
                    var raw = target.Value.Value;
                    string resolved = raw;
                    if (raw.Contains("var(", StringComparison.OrdinalIgnoreCase))
                    {
                        var sub = SubstituteVars(raw, n => customs.TryGetValue(n, out var cv) ? cv : null);
                        if (sub is null) { ApplyWideKeyword(property, "unset"); return null; }
                        resolved = sub;
                    }
                    if (IsWideKeyword(resolved, out var inner))
                    {
                        if (inner is "revert" or "revert-layer")
                        {
                            pos = (target.Value.Tier, target.Value.LayerKey, target.Value.Specificity, target.Value.Order, target.Value.Sequence);
                            stepKeyword = inner;
                            continue;
                        }
                        ApplyWideKeyword(property, inner);
                        return inner;
                    }
                    if (property == "display")
                    {
                        // As in the winner loop, a display value box
                        // generation does not implement is invalid
                        // at computed-value time -- but unlike that
                        // loop there is no pre-winner value left to
                        // keep (it holds this winner's keyword), so
                        // the unset path stands in.
                        if (!CssSupports.IsImplementedDisplayValue(resolved)) { ApplyWideKeyword(property, "unset"); return null; }
                        resolved = CssSupports.NormalizeDisplayValue(resolved);
                    }
                    values[property] = resolved;
                    return resolved;
                }
            }
            // A shorthand whose whole value is a wide keyword
            // applies the keyword to each of its longhands.
            foreach (var shorthand in new[] { "background", "border", "border-top", "border-right", "border-bottom", "border-left", "border-radius", "font", "margin", "padding", "flex", "flex-flow", "columns", "grid-template", "grid-area", "grid-row", "grid-column", "text-decoration", "list-style", "margin-inline", "margin-block", "padding-inline", "padding-block", "inset-inline", "inset-block", "border-inline", "border-block", "border-inline-start", "border-inline-end", "border-block-start", "border-block-end", "inset", "overflow", "overscroll-behavior", "gap", "grid-gap", "scroll-margin", "scroll-padding", "scroll-margin-block", "scroll-margin-inline", "scroll-padding-block", "scroll-padding-inline", "overflow-clip-margin", "place-content", "place-items", "place-self", "text-wrap", "font-synthesis", "text-emphasis", "container", "caret", "animation-delay", "animation-range", "contain-intrinsic-size", "interest-delay" })
            {
                if (!values.TryGetValue(shorthand, out var shorthandValue) || !IsWideKeyword(shorthandValue, out var shorthandKeyword)) continue;

                var longhands = shorthand switch
                {
                    // Section 284 tail longhands mirror the Offer branches above.
                    "inset" => new[] { "top", "right", "bottom", "left" },
                    "overflow" => new[] { "overflow-x", "overflow-y" },
                    "overscroll-behavior" => new[] { "overscroll-behavior-x", "overscroll-behavior-y" },
                    "gap" or "grid-gap" => new[] { "row-gap", "column-gap" },
                    "scroll-margin-block" or "scroll-margin-inline" or "scroll-padding-block" or "scroll-padding-inline" => new[] { shorthand + "-start", shorthand + "-end" },
                    "place-content" => new[] { "align-content", "justify-content" },
                    "place-items" => new[] { "align-items", "justify-items" },
                    "place-self" => new[] { "align-self", "justify-self" },
                    "text-wrap" => new[] { "text-wrap-mode", "text-wrap-style" },
                    "font-synthesis" => new[] { "font-synthesis-weight", "font-synthesis-style", "font-synthesis-small-caps", "font-synthesis-position" },
                    "text-emphasis" => new[] { "text-emphasis-style", "text-emphasis-color" },
                    "container" => new[] { "container-name", "container-type" },
                    "caret" => new[] { "caret-color", "caret-shape" },
                    "animation-delay" => new[] { "animation-delay-start", "animation-delay-end" },
                    "animation-range" => new[] { "animation-range-start", "animation-range-end" },
                    "contain-intrinsic-size" => new[] { "contain-intrinsic-width", "contain-intrinsic-height" },
                    "interest-delay" => new[] { "interest-delay-start", "interest-delay-end" },
                    "background" => new[] { "background-color", "background-image", "background-position", "background-size", "background-repeat", "background-origin", "background-clip", "background-attachment" },
                    "border" => new[] { "border-width", "border-style", "border-color" },
                    "border-top" or "border-right" or "border-bottom" or "border-left" => new[] { shorthand + "-width", shorthand + "-style", shorthand + "-color" },
                    "border-radius" => new[] { "border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius", "border-bottom-left-radius" },
                    "font" => new[] { "font-style", "font-variant", "font-weight", "font-size", "line-height", "font-family" },

                    "flex" => new[] { "flex-grow", "flex-shrink", "flex-basis" },
                    "flex-flow" => new[] { "flex-direction", "flex-wrap" },
                    "columns" => new[] { "column-width", "column-count" },
                    "grid-template" => new[] { "grid-template-rows", "grid-template-columns", "grid-template-areas" },
                    "grid-area" => new[] { "grid-row-start", "grid-column-start", "grid-row-end", "grid-column-end" },
                    "grid-row" => new[] { "grid-row-start", "grid-row-end" },
                    "grid-column" => new[] { "grid-column-start", "grid-column-end" },
                    "text-decoration" => new[] { "text-decoration-line", "text-decoration-style", "text-decoration-color", "text-decoration-thickness" },
                    "list-style" => new[] { "list-style-type", "list-style-position", "list-style-image" },
                    "margin-inline" or "margin-block" or "padding-inline" or "padding-block" or "inset-inline" or "inset-block" => new[] { shorthand + "-start", shorthand + "-end" },
                    "border-inline" or "border-block" => new[] { shorthand + "-start-width", shorthand + "-start-style", shorthand + "-start-color", shorthand + "-end-width", shorthand + "-end-style", shorthand + "-end-color" },
                    "border-inline-start" or "border-inline-end" or "border-block-start" or "border-block-end" => new[] { shorthand + "-width", shorthand + "-style", shorthand + "-color" },
                    _ => new[] { shorthand + "-top", shorthand + "-right", shorthand + "-bottom", shorthand + "-left" },
                };
                values.Remove(shorthand);
                foreach (var longhand in longhands)
                {
                    // Offer-time expansion may already have carried
                    // the keyword into the longhand (the main pass
                    // below resolves it); a longhand with its own
                    // stronger winner keeps that winner.
                    if (values.TryGetValue(longhand, out var current) && !IsWideKeyword(current, out _)) continue;
                    string? longhandFontRaw;
                    if (shorthandKeyword is "revert" or "revert-layer")
                        longhandFontRaw = ApplyRevert(longhand, shorthandKeyword);
                    else { ApplyWideKeyword(longhand, shorthandKeyword); longhandFontRaw = shorthandKeyword; }
                    if (shorthand == "font" && longhand == "font-size" && longhandFontRaw is not null) ownFontSizeRaw = longhandFontRaw;
                }
            }
            foreach (var property in values.Keys.ToArray())
            {
                if (property.StartsWith("--", StringComparison.Ordinal)) continue;
                if (IsWideKeyword(values[property], out var keyword))
                {
                    if (keyword is "revert" or "revert-layer")
                    {
                        var fontRaw = ApplyRevert(property, keyword);
                        if (property == "font-size" && fontRaw is not null) ownFontSizeRaw = fontRaw;
                    }
                    else ApplyWideKeyword(property, keyword);
                }
            }
            // Logical properties (CSS Logical Properties 1): a
            // logical longhand's resolved value also lands on the
            // physical property it maps to under the element's
            // writing mode and direction, competing by cascade
            // position -- a physical winner at a stronger position
            // stands, a weaker one (or none) yields. Only the
            // horizontal-tb mapping is resolved (inline-start is
            // left in ltr, right in rtl; block-start is top); a
            // vertical writing mode leaves the logical values
            // untranslated (recorded with leads block B item 4).
            // Layout reads only physical properties, so this pass
            // is the whole mechanism. The logical entries stay in
            // the computed style under their own names.
            {
                var writingMode = values.TryGetValue("writing-mode", out var wm) ? wm.Trim().ToLowerInvariant() : "horizontal-tb";
                if (writingMode is "horizontal-tb")
                {
                    bool rtl = values.TryGetValue("direction", out var dir) && dir.Trim().Equals("rtl", StringComparison.OrdinalIgnoreCase);
                    string inlineStart = rtl ? "right" : "left", inlineEnd = rtl ? "left" : "right";
                    var logicalMap = new List<(string Logical, string Physical)>();
                    foreach (var axis in new[] { ("inline-start", inlineStart), ("inline-end", inlineEnd), ("block-start", "top"), ("block-end", "bottom") })
                    {
                        logicalMap.Add(($"margin-{axis.Item1}", $"margin-{axis.Item2}"));
                        logicalMap.Add(($"padding-{axis.Item1}", $"padding-{axis.Item2}"));
                        logicalMap.Add(($"border-{axis.Item1}-width", $"border-{axis.Item2}-width"));
                        logicalMap.Add(($"border-{axis.Item1}-style", $"border-{axis.Item2}-style"));
                        logicalMap.Add(($"border-{axis.Item1}-color", $"border-{axis.Item2}-color"));
                    }
                    logicalMap.Add(("inset-inline-start", inlineStart));
                    logicalMap.Add(("inset-inline-end", inlineEnd));
                    logicalMap.Add(("inset-block-start", "top"));
                    logicalMap.Add(("inset-block-end", "bottom"));
                    logicalMap.Add(("inline-size", "width"));
                    logicalMap.Add(("block-size", "height"));
                    logicalMap.Add(("min-inline-size", "min-width"));
                    logicalMap.Add(("max-inline-size", "max-width"));
                    logicalMap.Add(("min-block-size", "min-height"));
                    logicalMap.Add(("max-block-size", "max-height"));
                    logicalMap.Add(("border-start-start-radius", rtl ? "border-top-right-radius" : "border-top-left-radius"));
                    logicalMap.Add(("border-start-end-radius", rtl ? "border-top-left-radius" : "border-top-right-radius"));
                    logicalMap.Add(("border-end-start-radius", rtl ? "border-bottom-right-radius" : "border-bottom-left-radius"));
                    logicalMap.Add(("border-end-end-radius", rtl ? "border-bottom-left-radius" : "border-bottom-right-radius"));
                    // The border axis properties (border-inline-width
                    // and kin, written directly rather than through
                    // the border-inline shorthand) map to BOTH
                    // physical sides of their axis.
                    foreach (var component in new[] { "width", "style", "color" })
                    {
                        logicalMap.Add(($"border-inline-{component}", $"border-left-{component}"));
                        logicalMap.Add(($"border-inline-{component}", $"border-right-{component}"));
                        logicalMap.Add(($"border-block-{component}", $"border-top-{component}"));
                        logicalMap.Add(($"border-block-{component}", $"border-bottom-{component}"));
                    }
                    // Section 284: the tail's logical longhands ride the
                    // same horizontal-tb mapping. The scroll-margin and
                    // scroll-padding axes fan out to both physical sides;
                    // background-position/repeat-inline are direction-blind
                    // here (an rtl approximation, recorded with the map).
                    foreach (var axis in new[] { ("inline-start", inlineStart), ("inline-end", inlineEnd), ("block-start", "top"), ("block-end", "bottom") })
                    {
                        logicalMap.Add(($"scroll-margin-{axis.Item1}", $"scroll-margin-{axis.Item2}"));
                        logicalMap.Add(($"scroll-padding-{axis.Item1}", $"scroll-padding-{axis.Item2}"));
                    }
                    logicalMap.Add(("overflow-block", "overflow-y"));
                    logicalMap.Add(("overflow-inline", "overflow-x"));
                    logicalMap.Add(("overscroll-behavior-block", "overscroll-behavior-y"));
                    logicalMap.Add(("overscroll-behavior-inline", "overscroll-behavior-x"));
                    logicalMap.Add(("overscroll-behavior-block-start", "overscroll-behavior-y"));
                    logicalMap.Add(("overscroll-behavior-block-end", "overscroll-behavior-y"));
                    logicalMap.Add(("overscroll-behavior-inline-start", "overscroll-behavior-x"));
                    logicalMap.Add(("overscroll-behavior-inline-end", "overscroll-behavior-x"));
                    logicalMap.Add(("background-position-inline", "background-position-x"));
                    logicalMap.Add(("background-position-block", "background-position-y"));
                    logicalMap.Add(("background-repeat-inline", "background-repeat-x"));
                    logicalMap.Add(("background-repeat-block", "background-repeat-y"));
                    foreach (var (logical, physical) in logicalMap)
                    {
                        if (!values.TryGetValue(logical, out var logicalValue)) continue;
                        // The logical entry's cascade position: its
                        // own winner, or -- for a value the pending
                        // shorthand pass or the wide-keyword pass
                        // produced -- the winner of the shorthand it
                        // expanded from (margin-inline-start from
                        // margin-inline; border-inline-start-width
                        // from border-inline-start or border-inline).
                        (int, int, SelectorSpecificity, int, int)? logicalKey = null;
                        for (var name = logical; name.Contains('-'); name = name[..name.LastIndexOf('-')])
                            if (winners.TryGetValue(name, out var chainWinner))
                            { logicalKey = (chainWinner.Tier, chainWinner.LayerKey, chainWinner.Specificity, chainWinner.Order, chainWinner.Sequence); break; }
                        if (logicalKey is null && winners.TryGetValue(logical, out var ownWinner))
                            logicalKey = (ownWinner.Tier, ownWinner.LayerKey, ownWinner.Specificity, ownWinner.Order, ownWinner.Sequence);
                        if (logicalKey is null) continue;
                        if (winners.TryGetValue(physical, out var physicalWinner))
                        {
                            (int, int, SelectorSpecificity, int, int) physicalKey = (physicalWinner.Tier, physicalWinner.LayerKey, physicalWinner.Specificity, physicalWinner.Order, physicalWinner.Sequence);
                            if (physicalKey.CompareTo(logicalKey.Value) >= 0) continue;
                        }
                        values[physical] = logicalValue;
                    }
                }
            }
            // line-height is the one property whose computed value is
            // not its declared value: a length or percentage computes
            // to an absolute length against the element's own font
            // size, and that length is what children inherit; a bare
            // number computes to the number itself and inherits as
            // the number (CSS 2.1 §10.8.1). The cascade otherwise
            // passes declared strings down, so compute it here, where
            // the element's font size first becomes known — font
            // sizes resolve down this preorder walk exactly as layout
            // resolves them (em/% against the parent, rem against the root element's computed size, tracked down the walk).
            // The used font size and its anchor (section 278,
            // LED-54: the UA-monospace convention, measured on
            // Chrome 158 before building). Chrome carries two
            // default sizes -- 16px standard, 13px fixed -- and a
            // size that still derives from a default takes the
            // default of the element's own primary-family class:
            // a default-chain monospace element (a bare <pre>, an
            // author monospace div, a <code> in an unsized
            // paragraph) computes 13px, and a serif child of a
            // monospace parent re-derives to 16px. font-size, like
            // line-height above, computes to an absolute length:
            // the declared em/%/keyword resolves against the
            // PARENT here, and that length -- not the declared
            // string -- is what descendants inherit (passing the
            // raw string down compounded the factor per level; an
            // h2 at 1.1em measured its span at 1.21em and its link
            // at 1.331em; found on Slashdot's article headers,
            // 2026-12-02).
            double fontPx;
            FontSizeAnchor anchor;
            bool familyFixed = PrimaryFamilyIsFixed(values.TryGetValue("font-family", out var familyRaw) ? familyRaw : null);
            if (ownFontSizeRaw is null && parentStyle is not null)
            {
                // Pure inheritance: the parent's used size, swapped
                // for this element's family default when the size
                // is still anchored to a default and the family
                // class changes across the boundary.
                fontPx = parentFontPx;
                anchor = parentAnchor;
                if (anchor != FontSizeAnchor.Explicit
                    && familyFixed != (anchor == FontSizeAnchor.Fixed)
                    && fontPx == DefaultSize(anchor))
                {
                    anchor = familyFixed ? FontSizeAnchor.Fixed : FontSizeAnchor.Standard;
                    fontPx = DefaultSize(anchor);
                }
            }
            else if (ownFontSizeRaw is null)
            {
                // A root with no supply of its own: an initial-
                // values entry resolves as an explicit size;
                // otherwise the root takes its own family default.
                if (values.TryGetValue("font-size", out var rootRaw)
                    && CssFontSize.Resolve(rootRaw, parentFontPx, rootFontPx, media.ViewportWidth, media.ViewportHeight) is { } rootPx)
                { fontPx = rootPx; anchor = FontSizeAnchor.Explicit; }
                else { anchor = familyFixed ? FontSizeAnchor.Fixed : FontSizeAnchor.Standard; fontPx = DefaultSize(anchor); }
            }
            else
            {
                var raw = ownFontSizeRaw.Trim().ToLowerInvariant();
                if (raw is "inherit" or "unset" or "revert" or "revert-layer")
                { fontPx = parentFontPx; anchor = parentAnchor; }
                else if (raw is "initial" or "medium")
                { anchor = familyFixed ? FontSizeAnchor.Fixed : FontSizeAnchor.Standard; fontPx = DefaultSize(anchor); }
                else
                {
                    fontPx = CssFontSize.Resolve(ownFontSizeRaw, parentFontPx, rootFontPx, media.ViewportWidth, media.ViewportHeight) ?? parentFontPx;
                    anchor = IsFontRelativeSupply(ownFontSizeRaw)
                        && parentAnchor != FontSizeAnchor.Explicit
                        && fontPx == DefaultSize(parentAnchor)
                        ? parentAnchor : FontSizeAnchor.Explicit;
                }
            }
            // The used size is baked where a value already stands
            // (an inherited or declared string becomes the used
            // length, as before) and wherever the used size departs
            // from the parent's: a default-chain monospace element
            // in a chain that never declared a size has no string
            // to inherit, and layout reads the size from this
            // value -- without the bake it would thread the
            // parent's 16px through the 13px element.
            if (values.ContainsKey("font-size") || fontPx != parentFontPx)
                values["font-size"] = fontPx.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
            if (values.TryGetValue("line-height", out var lhRaw) && lhRaw != "normal"
                && !double.TryParse(lhRaw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
            {
                try
                {
                    // A calc() whose result is a pure number inherits
                    // as the number, like a bare number (handled by
                    // the TryParse guard above only for literals), so
                    // only a length-typed calc is baked to pixels here.
                    var lhCalc = CssCalc.Parse(lhRaw);
                    if (!lhCalc.IsNumber && lhCalc.ResolveLength(new(fontPx, rootFontPx, fontPx, media.ViewportWidth, media.ViewportHeight)) is { } lhPx)
                        values["line-height"] = lhPx.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
                }
                catch (FormatException) { }
            }
            // Margin origins (section 258): whether the used
            // margin-top / margin-bottom value was supplied by a
            // user-agent declaration (winner tier 0 or 5). The
            // supplier is replayed for these two properties only,
            // through the same competitions the value passed above:
            // the physical longhand winner, a var()-carrying margin
            // shorthand whose pending-pass expansion beats the
            // longhand winner, and the logical longhand the logical
            // pass maps onto the physical side (horizontal-tb only,
            // its cascade key found by the same prefix walk). A
            // wide-keyword winner supplies no value of its own --
            // the used value is the parent's or the initial -- so
            // it competes as a non-UA supply; a var() shorthand
            // whose substitution fails is no supply at all.
            bool MarginFromUserAgent(string physical, string logical)
            {
                (int, int, SelectorSpecificity, int, int)? bestKey = null;
                bool bestIsUa = false;
                void Consider((int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value) winner, bool isUa)
                {
                    (int, int, SelectorSpecificity, int, int) key = (winner.Tier, winner.LayerKey, winner.Specificity, winner.Order, winner.Sequence);
                    if (bestKey is null || key.CompareTo(bestKey.Value) > 0) { bestKey = key; bestIsUa = isUa; }
                }
                if (winners.TryGetValue(physical, out var physicalWinner))
                    Consider(physicalWinner, !IsWideKeyword(physicalWinner.Value, out _)
                        && physicalWinner.Tier is 0 or 5);
                if (winners.TryGetValue("margin", out var shorthandWinner)
                    && shorthandWinner.Value.Contains("var(", StringComparison.OrdinalIgnoreCase)
                    && !IsWideKeyword(shorthandWinner.Value, out _)
                    && SubstituteVars(shorthandWinner.Value, name => customs.TryGetValue(name, out var cv) ? cv : null) is not null)
                    Consider(shorthandWinner, shorthandWinner.Tier is 0 or 5);
                var writingMode = values.TryGetValue("writing-mode", out var wmRaw) ? wmRaw.Trim().ToLowerInvariant() : "horizontal-tb";
                if (writingMode is "horizontal-tb")
                {
                    (int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value)? logicalWinner = null;
                    for (var name = logical; name.Contains('-'); name = name[..name.LastIndexOf('-')])
                        if (winners.TryGetValue(name, out var chainWinner)) { logicalWinner = chainWinner; break; }
                    if (logicalWinner is { } lw)
                        Consider(lw, !IsWideKeyword(lw.Value, out _) && lw.Tier is 0 or 5);
                }
                return bestKey is not null && bestIsUa;
            }
            // Quirks-mode text entries (section 261): in a quirks
            // document an input or textarea with no author-supplied
            // box-sizing computes to border-box, so a specified size
            // reads as the border box as Chrome reads it there; in
            // standards mode (and for an author box-sizing of either
            // value, in either mode) the cascaded value stands.
            if (quirksTextEntry
                && !(winners.TryGetValue("box-sizing", out var boxSizingWinner)
                    && boxSizingWinner.Tier is not (0 or 5)))
                values["box-sizing"] = "border-box";
            // light-dark() resolves at computed-value time against the
            // element's used color scheme (CSS Color 5): a lone "dark"
            // token in the computed color-scheme selects the dark
            // argument, a lone "light" the light one; "light dark" and
            // "normal" leave the UA default scheme (light). The
            // property tail marks color-scheme inherited, which
            // carries a subtree root's forced scheme to its
            // descendants -- the used-scheme propagation MDN's dark
            // hero relies on. Before this pass the only resolution was
            // CssColor.Parse's context-free light fallback, so every
            // forced-dark subtree rendered light (render-fixes batch
            // 2, cluster I1). Custom properties are skipped: their
            // light-dark() resolves when substituted into a real
            // property, which this same pass then sees.
            ResolveLightDark(values);
            bool marginTopFromUa = MarginFromUserAgent("margin-top", "margin-block-start");
            bool marginBottomFromUa = MarginFromUserAgent("margin-bottom", "margin-block-end");
            // The quirks-mode form margin (section 270): in a
            // quirks document a form element's margin-bottom
            // computes to 1em -- of the form's own font-size --
            // unless an author declaration supplies the margin
            // (the WHATWG quirks rule, measured against Chrome:
            // the gap appears between a form and a following
            // sibling and is contained by a table cell or a
            // bordered parent; an author margin of 0 removes it;
            // standards mode has no such margin). The supply is
            // UA-origin, so the origin flag reports it too. An
            // author supply is any non-UA, non-wide-keyword winner
            // for the physical or logical longhand or the margin
            // shorthand (a var() shorthand counts only when its
            // substitution succeeds, as in the origin replay).
            if (quirksForm && !AuthorSuppliesMarginBottom())
            {
                values["margin-bottom"] = "1em";
                marginBottomFromUa = true;
            }
            bool AuthorSuppliesMarginBottom()
            {
                bool Supplies((int Tier, int LayerKey, SelectorSpecificity Specificity, int Order, int Sequence, string Value) winner)
                    => !IsWideKeyword(winner.Value, out _) && winner.Tier is not (0 or 5);
                if (winners.TryGetValue("margin-bottom", out var physicalWinner) && Supplies(physicalWinner)) return true;
                if (winners.TryGetValue("margin", out var shorthandWinner) && Supplies(shorthandWinner)
                    && (!shorthandWinner.Value.Contains("var(", StringComparison.OrdinalIgnoreCase)
                        || SubstituteVars(shorthandWinner.Value, name => customs.TryGetValue(name, out var cv) ? cv : null) is not null)) return true;
                var writingMode = values.TryGetValue("writing-mode", out var wmRaw2) ? wmRaw2.Trim().ToLowerInvariant() : "horizontal-tb";
                if (writingMode is "horizontal-tb")
                    for (var name = "margin-block-end"; name.Contains('-'); name = name[..name.LastIndexOf('-')])
                        if (winners.TryGetValue(name, out var chainWinner)) return Supplies(chainWinner);
                return false;
            }
            return (new(values, marginTopFromUa, marginBottomFromUa), fontPx, anchor);
    }

    /// <summary>Substitutes var(--name) and var(--name, fallback) references.
    /// Fallbacks may nest further var() references. Returns null when a
    /// reference has no value and no fallback, or the syntax is malformed —
    /// the CSS "invalid at computed-value time" outcome.</summary>
    /// <summary>Rewrites light-dark() occurrences in every resolved
    /// value of one element's style when its used scheme is dark.
    /// Under a light (or default) scheme the raw light-dark() string
    /// IS the established computed form -- CssColor.Parse resolves
    /// it to the light arm at parse time -- so only the dark case
    /// needs the eager rewrite; rewriting the light case too would
    /// change computed values the cascade's consumers and pins
    /// already rely on.</summary>
    private static void ResolveLightDark(Dictionary<string, string> values)
    {
        bool dark = false;
        if (values.TryGetValue("color-scheme", out var schemeRaw))
        {
            bool hasLight = false, hasDark = false;
            foreach (var token in schemeRaw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (token.Equals("light", StringComparison.OrdinalIgnoreCase)) hasLight = true;
                else if (token.Equals("dark", StringComparison.OrdinalIgnoreCase)) hasDark = true;
            }
            dark = hasDark && !hasLight;
        }
        if (!dark) return;
        foreach (var property in values.Keys.ToArray())
        {
            if (property.StartsWith("--", StringComparison.Ordinal)) continue;
            var value = values[property];
            if (value.Contains("light-dark(", StringComparison.OrdinalIgnoreCase))
                values[property] = CssColor.ResolveLightDark(value, dark);
        }
    }

    private static string? SubstituteVars(string value, Func<string, string?> lookup)
    {
        static bool IdentChar(char c) => char.IsLetterOrDigit(c) || c is '-' or '_' || c >= 0x80;
        var builder = new System.Text.StringBuilder(value.Length);
        int i = 0;
        while (i < value.Length)
        {
            int at = value.IndexOf("var(", i, StringComparison.OrdinalIgnoreCase);
            while (at > 0 && IdentChar(value[at - 1]))
                at = value.IndexOf("var(", at + 1, StringComparison.OrdinalIgnoreCase);
            if (at < 0) { builder.Append(value, i, value.Length - i); break; }
            builder.Append(value, i, at - i);
            int j = at + 4;
            while (j < value.Length && char.IsWhiteSpace(value[j])) j++;
            int nameStart = j;
            while (j < value.Length && IdentChar(value[j])) j++;
            var name = value[nameStart..j];
            if (!name.StartsWith("--", StringComparison.Ordinal) || name.Length < 3) return null;
            while (j < value.Length && char.IsWhiteSpace(value[j])) j++;
            string? fallback = null;
            if (j < value.Length && value[j] == ',')
            {
                j++;
                int depth = 1, fallbackStart = j;
                while (j < value.Length && depth > 0)
                {
                    if (value[j] == '(') depth++;
                    else if (value[j] == ')') { depth--; if (depth == 0) break; }
                    j++;
                }
                if (depth != 0) return null;
                fallback = value[fallbackStart..j].Trim();
                j++; // past ')'
            }
            else if (j < value.Length && value[j] == ')') j++;
            else return null;
            var resolved = lookup(name);
            if (resolved is null)
            {
                if (fallback is null) return null;
                resolved = SubstituteVars(fallback, lookup);
                if (resolved is null) return null;
            }
            builder.Append(resolved);
            i = j;
        }
        return builder.ToString();
    }
}
