namespace Nct.Layout.Browser;

public readonly record struct SelectorSpecificity(int Ids,int Classes,int Types) : IComparable<SelectorSpecificity>
{
    public int CompareTo(SelectorSpecificity other){var n=Ids.CompareTo(other.Ids);if(n!=0)return n;n=Classes.CompareTo(other.Classes);return n!=0?n:Types.CompareTo(other.Types);}
    public static SelectorSpecificity operator +(SelectorSpecificity a,SelectorSpecificity b)=>new(a.Ids+b.Ids,a.Classes+b.Classes,a.Types+b.Types);
}

/// <summary>
/// A parsed selector. Supported: type/universal, ID, class, [name],
/// [name=value] and the attribute operators ~= |= ^= $= *=, each with
/// an optional case-insensitivity flag ([name=value i]); quoted and
/// unquoted values support CSS escapes; the descendant, child, adjacent-sibling and general-sibling
/// combinators; structural pseudo-classes (:first-child, :nth-child(an+b),
/// of-type variants, :only-child, :empty, :root); :not()/:is()/:where()
/// with selector-list arguments; state pseudo-classes answered from the
/// document (:link, :any-link, :checked, :disabled, :enabled, :required,
/// :optional, :read-only, :read-write, :placeholder-shown, :lang(), :dir()).
/// Dynamic pseudo-classes (:hover, :active, :focus, :focus-visible,
/// :focus-within, :target) match against the InteractionState the host
/// supplies at cascade time; without one they never match, so a rule
/// like "a:hover, .b { … }" still styles .b instead of being dropped
/// wholesale. (:visited and :user-valid/:user-invalid have no state
/// model here and never match.) :has() takes relative selectors (an optional
/// leading combinator anchors the argument at the candidate element).
/// Genuinely unmodelled syntax (:nth-col()) is rejected with
/// FormatException.
/// </summary>
/// <summary>
/// The interaction snapshot dynamic pseudo-classes answer from,
/// supplied by the host each time it computes styles: the element
/// under the pointer (hover), the element being pressed (active),
/// the focused element, and the current URL's fragment (target).
/// Node ids are BrowserDocument node ids. :hover/:active apply to
/// the named element and its ancestors; :focus-within likewise for
/// the focused element. :focus-visible shares :focus's answer in
/// this model — focus here arrives by keyboard, key-click or tap on
/// a control, and the engine keeps no modality history to separate
/// them. A null state (the default everywhere) matches nothing.
/// </summary>
public sealed record InteractionState(string? HoveredNodeId = null, string? FocusedNodeId = null, string? ActiveNodeId = null, string? FragmentId = null, IReadOnlySet<string>? CheckedNodeIds = null)
{
    public static readonly InteractionState None = new();
}

public sealed class BrowserSelector
{
    private enum Relation { None, Descendant, Child, NextSibling, Sibling }
    private sealed record Simple(char Kind,string Name,string? Value=null,IReadOnlyList<BrowserSelector>? Args=null,(int A,int B)? Nth=null,IReadOnlyList<Relation>? Anchors=null,char Op='=',bool Insensitive=false);
    private sealed record Part(Relation Relation,IReadOnlyList<Simple> Tests);
    private readonly IReadOnlyList<Part> parts;
    public SelectorSpecificity Specificity {get;}
    public int StylesheetOrder {get;}
    /// <summary>The exact source text this selector was parsed
    /// from (untrimmed, unnormalised). The cascade keys its
    /// per-computation matched-set memo on it: two rules with the
    /// same text are the same function of the document, so their
    /// matched sets are identical by construction.</summary>
    public string Source {get;}
    private BrowserSelector(IReadOnlyList<Part> parts,SelectorSpecificity specificity,int order,string source=""){this.parts=parts;Specificity=specificity;StylesheetOrder=order;Source=source;}

    private static readonly HashSet<string> StructuralPseudos = new(StringComparer.Ordinal)
    { "first-child", "last-child", "only-child", "first-of-type", "last-of-type", "only-of-type", "empty", "root" };
    private static readonly HashSet<string> StatePseudos = new(StringComparer.Ordinal)
    { "link", "any-link", "checked", "disabled", "enabled", "required", "optional", "read-only", "read-write", "placeholder-shown",
      "valid", "invalid", "in-range", "out-of-range" };
    private static readonly HashSet<string> DynamicPseudos = new(StringComparer.Ordinal)
    { "hover", "active", "focus", "focus-visible", "focus-within", "target" };
    private static readonly HashSet<string> NeverMatchPseudos = new(StringComparer.Ordinal)
    { "visited",
      "user-valid", "user-invalid",
      "default", "indeterminate", "autofill", "fullscreen", "modal", "paused",
      "playing", "muted", "locked", "seeking", "buffering", "stalled",
      "picture-in-picture", "current", "past", "future", "enabled-state" };
    private static readonly HashSet<string> LegacyPseudoElements = new(StringComparer.Ordinal)
    { "before", "after", "first-line", "first-letter" };

    public static BrowserSelector Parse(string source,int stylesheetOrder=0)
    {
        ArgumentNullException.ThrowIfNull(source);int i=0,ids=0,classes=0,types=0;var result=new List<Part>();Relation relation=Relation.None;
        bool Space(char c)=>c is ' ' or '\t' or '\r' or '\n' or '\f';
        bool Start(char c)=>c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_' or '-';
        bool Continue(char c)=>Start(c)||c is >= '0' and <= '9';
        void Skip(){while(i<source.Length&&Space(source[i]))i++;}
        // An identifier: the plain run of identifier characters, or
        // the same with CSS escapes honoured anywhere in it (an
        // escape may also be the first character). Escapes are the
        // only way to write class names like USWDS's
        // "desktop:grid-col-3" (.desktop\:grid-col-3) -- before this,
        // Ident() stopped at the backslash, the compound loop fell
        // out, and the whole selector failed to describe the element
        // (Group B correction block, section 252).
        string Ident()
        {
            if(i>=source.Length||!(Start(source[i])||source[i]=='\\'))
                throw new FormatException($"Expected identifier at {i}.");
            if(source.IndexOf('\\',i)<0)
            {
                int start=i;i++;
                while(i<source.Length&&Continue(source[i]))i++;
                return source[start..i];
            }
            var sb=new System.Text.StringBuilder();
            if(source[i]=='\\')sb.Append(ReadEscape());
            else sb.Append(source[i++]);
            while(i<source.Length)
            {
                if(source[i]=='\\'){sb.Append(ReadEscape());continue;}
                if(!Continue(source[i]))break;
                sb.Append(source[i++]);
            }
            return sb.ToString();
        }
        // One CSS escape at source[i]=='\\': a hex escape (1-6 digits,
        // one optional trailing whitespace) yields that code point;
        // any other escaped character stands for itself.
        string ReadEscape()
        {
            i++;
            if(i>=source.Length)throw new FormatException("Unterminated escape in selector.");
            bool Hex(char c)=>c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
            if(Hex(source[i]))
            {
                int start=i;
                while(i<source.Length&&i-start<6&&Hex(source[i]))i++;
                int cp=int.Parse(source[start..i],System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture);
                if(i<source.Length&&Space(source[i]))i++;
                if(cp==0||cp>0x10FFFF||cp is >= 0xD800 and <= 0xDFFF)return "\uFFFD";
                return char.ConvertFromUtf32(cp);
            }
            return source[i++].ToString();
        }
        // An attribute value: a quoted string (escapes honoured) or an
        // unquoted identifier (escapes honoured).
        string ReadAttrValue()
        {
            if(i<source.Length&&source[i] is '\'' or '"')
            {
                char quote=source[i++];
                var sb=new System.Text.StringBuilder();
                while(i<source.Length&&source[i]!=quote)
                {
                    if(source[i]=='\\'){sb.Append(ReadEscape());continue;}
                    sb.Append(source[i++]);
                }
                if(i==source.Length)throw new FormatException("Unterminated attribute value.");
                i++;
                return sb.ToString();
            }
            var usb=new System.Text.StringBuilder();
            if(i<source.Length&&source[i]=='\\')usb.Append(ReadEscape());
            else if(i<source.Length&&Start(source[i]))usb.Append(source[i++]);
            else throw new FormatException($"Expected attribute value at {i}.");
            while(i<source.Length)
            {
                if(source[i]=='\\'){usb.Append(ReadEscape());continue;}
                if(!Continue(source[i]))break;
                usb.Append(source[i++]);
            }
            return usb.ToString();
        }
        // Captures a balanced (...) argument starting at source[i]=='(',
        // honouring quoted strings; returns the inner text and advances past ')'.
        string ParenArg()
        {
            int start=i+1,depth=0,j=i;
            while(j<source.Length)
            {
                char c=source[j];
                if(c is '"' or '\''){char q=c;j++;while(j<source.Length&&source[j]!=q){if(source[j]=='\\')j++;j++;}if(j<source.Length)j++;continue;}
                if(c=='(')depth++;
                else if(c==')'){depth--;if(depth==0){var arg=source[start..j];i=j+1;return arg;}}
                j++;
            }
            throw new FormatException("Unterminated '(' in selector.");
        }
        Skip();while(i<source.Length)
        {
            var tests=new List<Simple>();
            if(source[i]=='*'){tests.Add(new('*',"*"));i++;}
            else if(Start(source[i])||source[i]=='\\'){tests.Add(new('t',Ident()));types++;}
            while(i<source.Length)
            {
                char c=source[i];
                if(c is '#' or '.'){i++;tests.Add(new(c,Ident()));if(c=='#')ids++;else classes++;continue;}
                if(c=='['){i++;Skip();var name=Ident();Skip();string? value=null;char op='=';bool insensitive=false;if(i<source.Length&&source[i] is '=' or '~' or '|' or '^' or '$' or '*'){if(source[i]=='='){i++;}else{op=source[i++];if(i>=source.Length||source[i]!='=')throw new FormatException("Invalid or unsupported attribute selector.");i++;}Skip();value=ReadAttrValue();Skip();if(i<source.Length&&source[i] is 'i' or 'I' or 's' or 'S'){insensitive=source[i] is 'i' or 'I';i++;Skip();}}if(i>=source.Length||source[i++]!=']')throw new FormatException("Invalid or unsupported attribute selector.");tests.Add(new('[',name,value,null,null,null,op,insensitive));classes++;continue;}
                if(c==':')
                {
                    i++;
                    bool element=false;
                    if(i<source.Length&&source[i]==':'){element=true;i++;}
                    var name=Ident().ToLowerInvariant();
                    if(!element&&LegacyPseudoElements.Contains(name))element=true;
                    if(element){tests.Add(new('E',name));types++;continue;}
                    if(i<source.Length&&source[i]=='(')
                    {
                        var arg=ParenArg();
                        switch(name)
                        {
                            case "not": case "is": case "where":
                            {
                                var args=new List<BrowserSelector>();
                                foreach(var piece in SplitTopLevel(arg))
                                {
                                    var trimmed=piece.Trim();
                                    if(trimmed.Length==0)throw new FormatException($"Empty selector in :{name}().");
                                    args.Add(Parse(trimmed,0));
                                }
                                if(name!="where")
                                {
                                    var best=args[0].Specificity;
                                    foreach(var a in args)if(a.Specificity.CompareTo(best)>0)best=a.Specificity;
                                    ids+=best.Ids;classes+=best.Classes;types+=best.Types;
                                }
                                tests.Add(new(':',name,null,args));
                                continue;
                            }
                            case "has":
                            {
                                // Relative selectors: an optional leading
                                // combinator anchors the argument at the
                                // candidate element (descendant by default).
                                var args=new List<BrowserSelector>();
                                var anchors=new List<Relation>();
                                foreach(var piece in SplitTopLevel(arg))
                                {
                                    var trimmed=piece.Trim();
                                    if(trimmed.Length==0)throw new FormatException("Empty selector in :has().");
                                    var anchor=Relation.Descendant;
                                    if(trimmed[0] is '>' or '+' or '~')
                                    {
                                        anchor=trimmed[0] switch { '>' => Relation.Child, '+' => Relation.NextSibling, _ => Relation.Sibling };
                                        trimmed=trimmed[1..].Trim();
                                        if(trimmed.Length==0)throw new FormatException("Missing selector after combinator in :has().");
                                    }
                                    args.Add(Parse(trimmed,0));
                                    anchors.Add(anchor);
                                }
                                var best=args[0].Specificity;
                                foreach(var a in args)if(a.Specificity.CompareTo(best)>0)best=a.Specificity;
                                ids+=best.Ids;classes+=best.Classes;types+=best.Types;
                                tests.Add(new(':',name,null,args,null,anchors));
                                continue;
                            }
                            case "host": case "host-context":
                            {
                                // :host() / :host-context() take one
                                // compound selector per argument (CSS
                                // Scoping): a combinator inside is
                                // rejected here because Parse accepts
                                // full complex selectors.
                                var args=new List<BrowserSelector>();
                                foreach(var piece in SplitTopLevel(arg))
                                {
                                    var trimmed=piece.Trim();
                                    if(trimmed.Length==0)throw new FormatException($"Empty selector in :{name}().");
                                    var sub=Parse(trimmed,0);
                                    if(sub.parts.Count!=1)throw new FormatException($":{name}() takes a compound selector.");
                                    args.Add(sub);
                                }
                                if(args.Count==0)throw new FormatException($"Empty selector in :{name}().");
                                var best=args[0].Specificity;
                                foreach(var a in args)if(a.Specificity.CompareTo(best)>0)best=a.Specificity;
                                ids+=best.Ids;classes+=best.Classes+1;types+=best.Types;
                                tests.Add(new(':',name,null,args));
                                continue;
                            }
                            case "nth-child": case "nth-last-child": case "nth-of-type": case "nth-last-of-type":
                                tests.Add(new(':',name,null,null,ParseNth(arg,name)));classes++;continue;
                            case "lang": case "dir":
                                tests.Add(new(':',name,arg.Trim().Trim('"','\'')));classes++;continue;
                            default:
                                throw new FormatException($"Unsupported functional pseudo-class :{name}().");
                        }
                    }
                    // Bare :host is the host element itself (CSS Scoping);
                    // bare :host-context stays invalid (functional only).
                    if(name=="host"){tests.Add(new(':',name));classes++;continue;}
                    if(StructuralPseudos.Contains(name)||StatePseudos.Contains(name)||DynamicPseudos.Contains(name)){tests.Add(new(':',name));classes++;continue;}
                    // The vendor-prefixed spelling of :any-link is
                    // the same state in Chrome (its UA sheet and a
                    // large share of author sheets use it), so it
                    // parses to the any-link test rather than to the
                    // never-match bucket every other prefixed pseudo
                    // lands in (leads backlog block B item 1).
                    if(name=="-webkit-any-link"){tests.Add(new(':',"any-link"));classes++;continue;}
                    if(NeverMatchPseudos.Contains(name)||name.StartsWith('-')){tests.Add(new(':',name));classes++;continue;}
                    throw new FormatException($"Unsupported pseudo-class :{name}.");
                }
                break;
            }
            if(tests.Count==0)throw new FormatException($"Unsupported selector syntax at {i}.");result.Add(new(relation,tests));
            int before=i;Skip();bool whitespace=i>before;if(i==source.Length)break;
            if(source[i]=='>'){i++;Skip();relation=Relation.Child;if(i==source.Length)throw new FormatException("Missing selector after combinator.");}
            else if(source[i]=='+'){i++;Skip();relation=Relation.NextSibling;if(i==source.Length)throw new FormatException("Missing selector after combinator.");}
            else if(source[i]=='~'){i++;Skip();relation=Relation.Sibling;if(i==source.Length)throw new FormatException("Missing selector after combinator.");}
            else if(whitespace)relation=Relation.Descendant;else throw new FormatException($"Unsupported selector syntax at {i}.");
        }
        if(result.Count==0)throw new FormatException("Empty selector.");return new(result,new(ids,classes,types),stylesheetOrder,source);
    }

    /// <summary>Parses a selector LIST as scripts supply one to
    /// querySelector, querySelectorAll, matches and closest: the
    /// members are split on top-level commas and each is parsed
    /// on its own. Any member failing to parse -- including an
    /// empty member, as from a trailing comma -- fails the whole
    /// list with the same FormatException (the DOM rule: an
    /// invalid member invalidates the list and the call throws).
    /// The cascade never comes here: CssStylesheetParser splits
    /// rule preludes itself and parses each member with Parse,
    /// so a stylesheet's list semantics are unchanged.</summary>
    public static BrowserSelectorList ParseList(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var members = new List<BrowserSelector>();
        foreach (var piece in SplitTopLevel(source))
        {
            var trimmed = piece.Trim();
            if (trimmed.Length == 0) throw new FormatException("Empty selector in selector list.");
            members.Add(Parse(trimmed, 0));
        }
        if (members.Count == 0) throw new FormatException("Empty selector.");
        return new BrowserSelectorList(members, source);
    }

    /// <summary>Splits a selector list on commas outside parentheses and strings.</summary>
    private static IEnumerable<string> SplitTopLevel(string text)
    {
        int start=0,depth=0,j=0;
        while(j<text.Length)
        {
            char c=text[j];
            if(c is '"' or '\''){char q=c;j++;while(j<text.Length&&text[j]!=q){if(text[j]=='\\')j++;j++;}if(j<text.Length)j++;continue;}
            if(c=='\\'){j+=2;continue;}
            if(c=='(')depth++;
            else if(c==')')depth=Math.Max(0,depth-1);
            else if(c==','&&depth==0){yield return text[start..j];start=j+1;}
            j++;
        }
        yield return text[start..];
    }

    /// <summary>The an+b microsyntax: odd/even, a bare integer, or an+b forms.
    /// The Selectors-4 "of S" clause is not supported.</summary>
    private static (int A,int B) ParseNth(string arg,string pseudo)
    {
        var s=new string(arg.Where(c=>!char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();
        if(s.Contains("of"))throw new FormatException($":{pseudo}() 'of' clause is not supported.");
        if(s=="odd")return(2,1);
        if(s=="even")return(2,0);
        int nAt=s.IndexOf('n');
        if(nAt<0)
        {
            if(int.TryParse(s,out var only))return(0,only);
            throw new FormatException($"Invalid :{pseudo}() argument '{arg}'.");
        }
        var aPart=s[..nAt];var bPart=s[(nAt+1)..];
        int a=aPart switch{"" or "+"=>1,"-"=>-1,_=>int.TryParse(aPart,out var av)?av:throw new FormatException($"Invalid :{pseudo}() argument '{arg}'.")};
        int b=bPart.Length==0?0:int.TryParse(bPart,out var bv)?bv:throw new FormatException($"Invalid :{pseudo}() argument '{arg}'.");
        return(a,b);
    }

    private static bool NthMatches((int A,int B) nth,int index)
    {
        int d=index-nth.B;
        if(nth.A==0)return d==0;
        return d%nth.A==0&&d/nth.A>=0;
    }

    /// <summary>The pseudo-element this selector targets: the
    /// pseudo-element test in its last compound (::before, ::after, …),
    /// or null when the selector styles elements directly. A
    /// pseudo-element in a non-final compound is malformed; it is
    /// reported here but never matches anything, origin included.</summary>
    public string? PseudoElement
    {
        get
        {
            string? found=null;
            for(int i=0;i<parts.Count;i++)
                foreach(var test in parts[i].Tests)
                    if(test.Kind=='E')
                    {
                        if(i!=parts.Count-1)return test.Name; // misplaced: never matches
                        found??=test.Name;
                    }
            return found;
        }
    }

    private bool PseudoMisplaced
    {
        get
        {
            for(int i=0;i<parts.Count-1;i++)
                foreach(var test in parts[i].Tests)
                    if(test.Kind=='E')return true;
            return false;
        }
    }

    /// <summary>A single simple-selector test in a compound, surfaced for
    /// candidate-set restriction: the cascade narrows match candidates
    /// per compound without changing what Matches confirms. Kind is the
    /// test code the engine matches on ('#' id, '.' class, 't' type,
    /// '[' attribute, ':' pseudo-class, 'E' pseudo-element); Args carries
    /// the parsed selectors of functional pseudos (:is/:where/:not/:has).</summary>
    public readonly record struct SelectorTest(char Kind,string Name,string? Value,IReadOnlyList<BrowserSelector>? Args);

    /// <summary>The rightmost compound's tests in source order: the tests
    /// every match must satisfy on the candidate node itself. Used with
    /// RightmostIndexKey/AncestorSubtreeKeys to restrict candidates.</summary>
    public IReadOnlyList<SelectorTest> RightmostTests()
    {
        var tests=parts[parts.Count-1].Tests;
        var list=new List<SelectorTest>(tests.Count);
        foreach(var t in tests)list.Add(new(t.Kind,t.Name,t.Value,t.Args));
        return list;
    }

    /// <summary>Key alternatives from ancestor compounds connected to the
    /// rightmost by descendant/child relations only: one id, class or
    /// type test per compound, walking left while each step stays inside
    /// the ancestor's subtree (the walk stops at the first sibling
    /// combinator, past which candidates may live outside any subtree).
    /// A match's ancestor chain must pass through every such compound,
    /// so the union of the smallest bucket's subtrees is a superset of
    /// the matches — never smaller. Empty when no ancestor binds.</summary>
    public IReadOnlyList<(char Kind,string Name)> AncestorSubtreeKeys()
    {
        var keys=new List<(char,string)>();
        for(int i=parts.Count-2;i>=0;i--)
        {
            if(parts[i+1].Relation is not (Relation.Descendant or Relation.Child))break;
            foreach(var t in parts[i].Tests)
            {
                if(t.Kind=='#')keys.Add(('#',t.Name));
                else if(t.Kind=='.')keys.Add(('.',t.Name));
                else if(t.Kind=='t')keys.Add(('t',t.Name.ToLowerInvariant()));
            }
        }
        return keys;
    }

    /// <summary>True when the named pseudo-class never matches anything
    /// (the NeverMatch set: :visited has no state, the rest are
    /// unimplemented). A rightmost compound top-level test on one
    /// makes the whole selector match nothing.</summary>
    public static bool NeverMatchesPseudo(string name)=>NeverMatchPseudos.Contains(name);

    /// <summary>The sibling step into the rightmost compound, when the
    /// compound to its left carries a direct id/class/tag key: (IsNext,
    /// Kind, Name), or null. IsNext distinguishes the adjacent-sibling
    /// (+) step (the candidate is the keyed node's next sibling) from
    /// the general-sibling (~) step (any following sibling). A true
    /// match's left neighbour carries the key test, hence sits in the
    /// key's bucket — enumerating the bucket's siblings is a superset
    /// of the matches, never smaller.</summary>
    public (bool IsNext,char Kind,string Name)? LeftSiblingKey()
    {
        if(parts.Count<2)return null;
        var rel=parts[parts.Count-1].Relation;
        if(rel is not (Relation.NextSibling or Relation.Sibling))return null;
        foreach(var t in parts[parts.Count-2].Tests)
        {
            if(t.Kind=='#')return (rel==Relation.NextSibling,'#',t.Name);
            if(t.Kind=='.')return (rel==Relation.NextSibling,'.',t.Name);
            if(t.Kind=='t')return (rel==Relation.NextSibling,'t',t.Name.ToLowerInvariant());
        }
        return null;
    }

    /// <summary>True for exactly the elements :link matches (an a or
    /// area element carrying href). Restricting :link candidates to this
    /// set keeps every match: Matches confirms with the same test.</summary>
    public static bool IsLinkMatchTarget(BrowserDocument.Node node)=>IsLinkElement(node)&&node.GetAttribute("href") is not null;

    /// <summary>True for exactly the elements :any-link matches (a, area
    /// or link carrying href). See IsLinkMatchTarget.</summary>
    public static bool IsAnyLinkMatchTarget(BrowserDocument.Node node)=>(IsLinkElement(node)||TagIs(node,"link"))&&node.GetAttribute("href") is not null;

    /// <summary>An index key for this selector's rightmost compound:
    /// one simple test every match must satisfy on the candidate
    /// node itself — an id test if the compound has one, else a
    /// class test, else a type test (lowercased) — or null when the
    /// compound has none of the three. Callers may use it to narrow
    /// candidates through a document index, but must still confirm
    /// each candidate with Matches: the key is necessary, never
    /// sufficient.</summary>
    public (char Kind,string Name)? RightmostIndexKey()
    {
        var tests=parts[parts.Count-1].Tests;
        (char,string)? classKey=null,typeKey=null;
        foreach(var test in tests)
        {
            if(test.Kind=='#')return ('#',test.Name);
            if(test.Kind=='.'&&classKey is null)classKey=('.',test.Name);
            if(test.Kind=='t'&&typeKey is null)typeKey=('t',test.Name.ToLowerInvariant());
        }
        return classKey??typeKey;
    }

    /// <summary>Matches one node against the whole selector, using scope as the outer ancestor boundary.</summary>
    public bool Matches(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node,InteractionState? interaction=null)
    {
        ArgumentNullException.ThrowIfNull(document);ArgumentNullException.ThrowIfNull(scope);ArgumentNullException.ThrowIfNull(node);
        return node.Kind==BrowserNodeKind.Element&&Match(document,scope,node,parts.Count-1,interaction);
    }

    /// <summary>Matches the ORIGIN element of the pseudo-element this
    /// selector targets: the selector with its final pseudo-element
    /// test treated as satisfied. Used to compute ::before/::after
    /// styles for the element the pseudo box hangs off.</summary>
    public bool MatchesOrigin(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node,InteractionState? interaction=null)
    {
        ArgumentNullException.ThrowIfNull(document);ArgumentNullException.ThrowIfNull(scope);ArgumentNullException.ThrowIfNull(node);
        return node.Kind==BrowserNodeKind.Element&&!PseudoMisplaced&&MatchCore(document,scope,node,parts.Count-1,out _,interaction,origin:true);
    }

    /// <summary>Matches descendants of scope, using scope itself as the outer ancestor boundary.</summary>
    public IReadOnlyList<BrowserDocument.Node> QueryAll(BrowserDocument document,BrowserDocument.Node scope,InteractionState? interaction=null)
    {
        ArgumentNullException.ThrowIfNull(document);ArgumentNullException.ThrowIfNull(scope);
        return document.Descendants(scope).Where(n=>Matches(document,scope,n,interaction)).ToArray();
    }

    private bool Match(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node,int index,InteractionState? interaction) =>
        MatchCore(document,scope,node,index,out _,interaction);


    /// <summary>Match, also reporting the node that matched the
    /// selector's leftmost compound (the anchor point a :has()
    /// argument is judged against). In origin mode the final
    /// compound's pseudo-element test is treated as satisfied.</summary>
    private bool MatchCore(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node,int index,out BrowserDocument.Node? leftmost,InteractionState? interaction=null,bool origin=false)
    {
        leftmost=null;
        // The flat-tree hop: an ancestor walk that reaches the
        // scope shadow root continues at the host when the part
        // to match here is a :host/:host-context compound (that
        // compound names the host position in the flat tree).
        // Parts without host tests keep the scope boundary, so
        // document selectors still cannot reach into (or out of)
        // a shadow tree.
        if(ReferenceEquals(node,scope)&&parts[index].Tests.Any(static t=>t.Kind==':'&&(t.Name=="host"||t.Name=="host-context"))&&ShadowHostFor(document,scope) is { } hopHost)node=hopHost;
        if(!MatchesPart(document,scope,node,parts[index],interaction,origin&&index==parts.Count-1))return false;
        if(index==0){leftmost=node;return true;}
        if(ReferenceEquals(node,scope))return false;
        if(parts[index].Relation is Relation.NextSibling or Relation.Sibling)
        {
            // Sibling combinators walk preceding ELEMENT siblings (text
            // nodes never count), within the same parent. The walk reads
            // the document's cached element-sibling list: the facade
            // Children array it used before is materialized fresh on
            // every call (every child wrapped through the registry),
            // which made sibling-combinator rules cost O(parent child
            // count) of wrapper lookups per candidate.
            if(document.ElementSiblingContext(node) is not { } context)return false;
            for(int j=context.Index-1;j>=0;j--)
            {
                if(document.FindNodeById(context.Siblings[j]) is { } sibling
                    && MatchCore(document,scope,sibling,index-1,out leftmost,interaction))return true;
                if(parts[index].Relation==Relation.NextSibling)break;
            }
            return false;
        }
        var parent=node.Parent;while(parent is not null)
        {
            if(MatchCore(document,scope,parent,index-1,out leftmost,interaction))return true;
            if(parts[index].Relation==Relation.Child||ReferenceEquals(parent,scope))break;
            parent=parent.Parent;
        }
        return false;
    }

    /// <summary>One :has() argument against one candidate element: the
    /// argument selector must match some node in the anchor's search
    /// space, with its leftmost compound standing in the anchor
    /// relation to the candidate.</summary>
    private bool HasMatch(BrowserDocument document,BrowserDocument.Node candidate,BrowserSelector arg,Relation anchor,InteractionState? interaction=null)
    {
        IEnumerable<BrowserDocument.Node> Space()
        {
            if(anchor is Relation.NextSibling or Relation.Sibling)
            {
                var parent=candidate.Parent;
                if(parent is null)yield break;
                bool past=false;
                foreach(var sibling in parent.Children)
                {
                    if(!past){if(sibling.Id==candidate.Id)past=true;continue;}
                    if(sibling.Kind!=BrowserNodeKind.Element)continue;
                    yield return sibling;
                    foreach(var d in document.Descendants(sibling))if(d.Kind==BrowserNodeKind.Element)yield return d;
                    if(anchor==Relation.NextSibling)yield break;
                }
                yield break;
            }
            foreach(var d in document.Descendants(candidate))if(d.Kind==BrowserNodeKind.Element)yield return d;
        }
        foreach(var y in Space())
        {
            if(!arg.MatchCore(document,document.DocumentNode,y,arg.parts.Count-1,out var leftmost,interaction)||leftmost is null)continue;
            bool holds=anchor switch
            {
                Relation.Child=>leftmost.Parent?.Id==candidate.Id,
                Relation.NextSibling=>IsNextElementSibling(candidate,leftmost),
                Relation.Sibling=>IsFollowingElementSibling(candidate,leftmost),
                _=>leftmost.Id!=candidate.Id&&IsDescendantOf(leftmost,candidate),
            };
            if(holds)return true;
        }
        return false;
    }

    private static bool IsDescendantOf(BrowserDocument.Node node,BrowserDocument.Node ancestor)
    {
        for(var n=node.Parent;n is not null;n=n.Parent)if(n.Id==ancestor.Id)return true;
        return false;
    }

    private static bool IsNextElementSibling(BrowserDocument.Node node,BrowserDocument.Node other)
    {
        var parent=node.Parent;if(parent is null||other.Parent?.Id!=parent.Id)return false;
        bool past=false;
        foreach(var sibling in parent.Children)
        {
            if(!past){if(sibling.Id==node.Id)past=true;continue;}
            if(sibling.Kind!=BrowserNodeKind.Element)continue;
            return sibling.Id==other.Id;
        }
        return false;
    }

    private static bool IsFollowingElementSibling(BrowserDocument.Node node,BrowserDocument.Node other)
    {
        var parent=node.Parent;if(parent is null||other.Parent?.Id!=parent.Id)return false;
        bool past=false;
        foreach(var sibling in parent.Children)
        {
            if(!past){if(sibling.Id==node.Id)past=true;continue;}
            if(sibling.Id==other.Id)return true;
        }
        return false;
    }

    /// <summary>Per-document match-input cache: an element's class
    /// tokens, split once per document version instead of once per
    /// (rule, candidate) class test — MatchesPart's class test used
    /// to Split the class attribute on every call, and a cascade
    /// makes millions of calls. The cache is stamped with the
    /// document's Version and cleared when it moves, so a mutation
    /// can never be matched against stale tokens. Entries die with
    /// their document (ConditionalWeakTable).</summary>
    private sealed class DocMatchCache
    {
        public long Version = -1;
        public readonly Dictionary<string,HashSet<string>> ClassTokens = new(StringComparer.Ordinal);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BrowserDocument,DocMatchCache> MatchCaches = new();

    private static HashSet<string> ClassTokensOf(BrowserDocument document,BrowserDocument.Node node)
    {
        var cache = MatchCaches.GetValue(document, static _ => new DocMatchCache());
        lock (cache)
        {
            if (cache.Version != document.Version) { cache.Version = document.Version; cache.ClassTokens.Clear(); }
            if (!cache.ClassTokens.TryGetValue(node.Id, out var tokens))
            {
                var raw = node.GetAttribute("class");
                tokens = raw is null
                    ? new HashSet<string>(StringComparer.Ordinal)
                    : new HashSet<string>(raw.Split([' ','\t','\r','\n','\f'], StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
                cache.ClassTokens[node.Id] = tokens;
            }
            return tokens;
        }
    }

    private bool MatchesPart(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node,Part part,InteractionState? interaction=null,bool skipPseudo=false)
    {
        if(node.Kind!=BrowserNodeKind.Element)return false;
        foreach(var test in part.Tests)
        {
            // A pseudo-element anywhere in the compound means the rule
            // styles a generated box, never the element itself — except
            // in origin mode, where the final compound's pseudo-element
            // is the box being styled and its test is satisfied.
            if(test.Kind=='E'){if(skipPseudo)continue;return false;}
            var value=test.Kind switch {'#'=>node.GetAttribute("id"),'.'=>node.GetAttribute("class"),'['=>node.GetAttribute(test.Name),_=>null};
            if(test.Kind=='t' && !string.Equals(node.Name,test.Name,node.Namespace is null or "http://www.w3.org/1999/xhtml"?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))return false;
            if(test.Kind=='#'&&value!=test.Name)return false;
            if(test.Kind=='.'&&(value is null||!ClassTokensOf(document,node).Contains(test.Name)))return false;
            if(test.Kind=='['&&!MatchesAttribute(value,test))return false;
            if(test.Kind==':'&&!MatchesPseudo(document,scope,node,test,interaction))return false;
        }
        return true;
    }

    /// <summary>Attribute test semantics: presence when no value was
    /// given; otherwise the operator decides. The substring operators
    /// never match an empty wanted value (per spec, [name^=""] and
    /// friends match nothing), and ~= requires the wanted value to be
    /// a single whitespace-free token found in the attribute's
    /// whitespace-separated list. The i flag compares ASCII
    /// case-insensitively (OrdinalIgnoreCase).</summary>
    private static bool MatchesAttribute(string? actual,Simple test)
    {
        if(actual is null)return false;
        if(test.Value is null)return true;
        var wanted=test.Value;
        var cmp=test.Insensitive?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        var cmpEq=test.Insensitive?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
        return test.Op switch
        {
            '='=>string.Equals(actual,wanted,cmp),
            '~'=>wanted.Length>0&&!wanted.Any(ch=>ch is ' ' or '\t' or '\r' or '\n' or '\f')&&actual.Split([' ','\t','\r','\n','\f'],StringSplitOptions.RemoveEmptyEntries).Contains(wanted,cmpEq),
            '|'=>string.Equals(actual,wanted,cmp)||actual.StartsWith(wanted+"-",cmp),
            '^'=>wanted.Length>0&&actual.StartsWith(wanted,cmp),
            '$'=>wanted.Length>0&&actual.EndsWith(wanted,cmp),
            '*'=>wanted.Length>0&&actual.Contains(wanted,cmp),
            _=>false,
        };
    }

    private bool MatchesPseudo(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node,Simple test,InteractionState? interaction=null)
    {
        switch(test.Name)
        {
            case "not": return !test.Args!.Any(a=>a.Matches(document,scope,node,interaction));
            case "is": case "where": return test.Args!.Any(a=>a.Matches(document,scope,node,interaction));
            case "has":
                for(int ai=0;ai<test.Args!.Count;ai++)
                    if(HasMatch(document,node,test.Args[ai],test.Anchors![ai],interaction))return true;
                return false;
            case "hover": return IsSelfOrAncestor(document,node,interaction?.HoveredNodeId);
            case "active": return IsSelfOrAncestor(document,node,interaction?.ActiveNodeId);
            case "focus": return interaction?.FocusedNodeId is { } focusId&&node.Id==focusId;
            case "focus-visible": return interaction?.FocusedNodeId is { } visibleId&&node.Id==visibleId;
            case "focus-within": return IsSelfOrAncestor(document,node,interaction?.FocusedNodeId);
            case "target": return interaction?.FragmentId is { Length: > 0 } fragment&&node.GetAttribute("id")==fragment;
            case "host": case "host-context":
            {
                // :host matches the host of the shadow tree under
                // evaluation; :host() additionally requires the
                // host itself to match its argument; :host-context()
                // requires the host or any of its outer ancestors
                // to match. Outside a shadow context nothing
                // matches (the document tree has no host).
                if(ShadowHostFor(document,scope) is not { } hostNode)return false;
                if(node.Id!=hostNode.Id)return false;
                if(test.Name=="host")
                    return test.Args is null||test.Args.Any(a=>a.Matches(document,document.DocumentNode,hostNode,interaction));
                return test.Args is not null&&test.Args.Any(a=>HostContextMatches(document,hostNode,a,interaction));
            }
            case "nth-child": return NthMatches(test.Nth!.Value,SiblingPosition(node,ofType:false).Index);
            case "nth-last-child": { var p=SiblingPosition(node,ofType:false); return NthMatches(test.Nth!.Value,p.Count-p.Index+1); }
            case "nth-of-type": return NthMatches(test.Nth!.Value,SiblingPosition(node,ofType:true).Index);
            case "nth-last-of-type": { var p=SiblingPosition(node,ofType:true); return NthMatches(test.Nth!.Value,p.Count-p.Index+1); }
            case "first-child": return SiblingPosition(node,ofType:false).Index==1;
            case "last-child": { var p=SiblingPosition(node,ofType:false); return p.Index==p.Count; }
            case "only-child": return SiblingPosition(node,ofType:false).Count==1;
            case "first-of-type": return SiblingPosition(node,ofType:true).Index==1;
            case "last-of-type": { var p=SiblingPosition(node,ofType:true); return p.Index==p.Count; }
            case "only-of-type": return SiblingPosition(node,ofType:true).Count==1;
            case "empty": return node.Children.All(c=>c.Kind==BrowserNodeKind.Comment||(c.Kind==BrowserNodeKind.Text&&string.IsNullOrEmpty(c.Text)));
            case "root": return node.Parent is { Kind: BrowserNodeKind.Document };
            case "link": return IsLinkElement(node)&&node.GetAttribute("href") is not null;
            case "any-link": return (IsLinkElement(node)||TagIs(node,"link"))&&node.GetAttribute("href") is not null;
            case "checked": return IsChecked(node, interaction);
            case "disabled": return IsFormAssociated(node)&&IsDisabled(node);
            case "enabled": return IsFormAssociated(node)&&!IsDisabled(node);
            case "required": return (TagIs(node,"input")||TagIs(node,"select")||TagIs(node,"textarea"))&&node.GetAttribute("required") is not null;
            case "optional": return (TagIs(node,"input")||TagIs(node,"select")||TagIs(node,"textarea"))&&node.GetAttribute("required") is null;
            case "read-write": return (TagIs(node,"input")||TagIs(node,"textarea"))&&node.GetAttribute("readonly") is null&&!IsDisabled(node);
            case "read-only": return !((TagIs(node,"input")||TagIs(node,"textarea"))&&node.GetAttribute("readonly") is null&&!IsDisabled(node));
            case "placeholder-shown": return (TagIs(node,"input")||TagIs(node,"textarea"))&&node.GetAttribute("placeholder") is not null&&string.IsNullOrEmpty(node.GetAttribute("value"));
            case "valid": return ValidityState(node)==true;
            case "invalid": return ValidityState(node)==false;
            case "in-range": return RangeState(node)==true;
            case "out-of-range": return RangeState(node)==false;
            case "lang":
            {
                var wanted=test.Value??"";
                for(var n=node;n is not null;n=n.Parent)
                {
                    if(n.Kind!=BrowserNodeKind.Element)continue;
                    var lang=n.GetAttribute("lang");
                    if(lang is null)continue;
                    return string.Equals(lang,wanted,StringComparison.OrdinalIgnoreCase)||lang.StartsWith(wanted+"-",StringComparison.OrdinalIgnoreCase);
                }
                return false;
            }
            case "dir":
            {
                var wanted=(test.Value??"").ToLowerInvariant();
                for(var n=node;n is not null;n=n.Parent)
                {
                    if(n.Kind!=BrowserNodeKind.Element)continue;
                    var dir=n.GetAttribute("dir")?.ToLowerInvariant();
                    if(dir is "ltr" or "rtl")return dir==wanted;
                }
                return wanted=="ltr";
            }
            default: return false; // no interaction state supplied, or a pseudo-class with no state model here
        }
    }

    /// <summary>The shadow host for a selector scope: the host
    /// when the scope is itself a shadow root, otherwise the host
    /// of the nearest enclosing shadow tree (a query scope inside
    /// one). Null in the plain document tree, where :host and
    /// :host-context never match.</summary>
    private static BrowserDocument.Node? ShadowHostFor(BrowserDocument document,BrowserDocument.Node scope)
    {
        if(document.HostOf(scope) is { } direct)return direct;
        for(var n=scope.Parent;n is not null;n=n.Parent)
            if(document.HostOf(n) is { } outer)return outer;
        return null;
    }

    /// <summary>:host-context argument test: the host or any of
    /// its outer ancestors matches the (single-compound)
    /// argument, evaluated in document scope.</summary>
    private static bool HostContextMatches(BrowserDocument document,BrowserDocument.Node host,BrowserSelector arg,InteractionState? interaction=null)
    {
        for(var n=host;n is not null;n=n.Parent)
        {
            if(n.Kind!=BrowserNodeKind.Element)continue;
            if(arg.Matches(document,document.DocumentNode,n,interaction))return true;
        }
        return false;
    }

    /// <summary>Whether any compound carries a :host or
    /// :host-context test: such a rule can only match the shadow
    /// host (or, through the scope hop, its outer chain), so the
    /// scoped cascade evaluates it against the host
    /// explicitly.</summary>
    public bool UsesHost=>parts.Any(static p=>p.Tests.Any(static t=>t.Kind==':'&&(t.Name=="host"||t.Name=="host-context")));

    /// <summary>The number of compounds (ancestor hops + the rightmost
    /// one). A count above one means the selector has a non-rightmost
    /// side whose keylessness forces wide re-testing.</summary>
    public int CompoundCount=>parts.Count;

    /// <summary>Invalidation features of one selector, for the tracked-invalidation
    /// cascade (Tranche A): which change classes can alter this selector's matched
    /// set, and which feature keys govern it. Keys are (kind, name) with kind one
    /// of '#' (id), '.' (class token), 't' (lowercased tag), '[' (attribute name,
    /// exact case — the match reads the attribute by this exact name). Rightmost
    /// keys come from the selector's rightmost compound (the elements it matches
    /// directly); ancestor keys from every other compound (elements elsewhere in
    /// the tree whose change can alter a match through them); :has argument keys
    /// name features inside :has() search spaces. A selector whose rightmost
    /// compound carries no key (universal / pseudo-only) matches by tests no key
    /// change describes, so any self-change re-tests it.</summary>
    public sealed class SelectorInvalidationInfo
    {
        public bool HasSiblingCombinator;
        public bool HasStructural;
        public bool HasHas;
        public bool HasSiblingAnchoredHas;
        public bool HasDynamic;
        public bool HasState;
        public bool HasAncestorScan;
        public bool HasHost;
        /// <summary>True when a :has argument subtree contains a
        /// dynamic pseudo (:hover/:active/:focus…/:target) or
        /// :checked — verdicts that move with the interaction
        /// snapshot, evaluated on OTHER elements than the anchor.
        /// No dirty-element bound covers them (any anchor can
        /// reference the hovered/checked element), so an
        /// interaction change with such rules keeps the full
        /// cascade as its documented rule (Tranche A4).</summary>
        public bool HasInteractionHasArgs;
        /// <summary>True when a dynamic pseudo sits in a
        /// non-rightmost compound (outside :has args): candidates
        /// under a flipped ancestor flip with it, so the
        /// interaction regime widens to subtrees. Transparent
        /// :not/:is/:where arguments count positionally (their
        /// internal ancestor relations constrain the carrier).</summary>
        public bool HasAncestorDynamic;
        /// <summary>True when a dynamic pseudo or :checked sits
        /// left of a sibling step (outside :has args): candidates
        /// following a flipped element flip with it, so the
        /// regime widens to following siblings' subtrees.
        /// Transparent arguments count positionally.</summary>
        public bool HasSiblingDynamic;
        /// <summary>True when the rightmost compound has no direct
        /// positive keyable test (#, ., tag, attribute) but carries
        /// a :not at some depth (:not(.a), :not(:not(.a)),
        /// :not(.a):hover): elements that match it need not carry
        /// any of its decomposed keys, so keyed candidate lookup
        /// cannot reach it — every dirty element re-tests it, like
        /// a keyless rule. (A :not alongside a direct positive test,
        /// div:not(.a), stays keyed: non-divs cannot match.)</summary>
        public bool RightmostNegated;
        /// <summary>True when the rightmost compound is made only of
        /// universal tests, arg-less :root, and pseudo-element
        /// markers without selector arguments (*, :root, *::before):
        /// such a compound constrains nothing element-specific, so
        /// together with empty key/arg sets and no feature flags it
        /// marks a rule whose verdicts for existing elements cannot
        /// move on any pass (see the frozen-set note in Cascade).</summary>
        public bool RightmostFrozenShape;
        public readonly List<(char Kind, string Name)> RightmostKeys = new();
        public readonly List<(char Kind, string Name)> AncestorKeys = new();
        public readonly List<(char Kind, string Name)> HasArgKeys = new();
        /// <summary>True when some non-rightmost compound carries no
        /// keyable test at all (:lang, :root, a bare structural test):
        /// no key change can describe its matches, so any tree change
        /// re-tests the rule.</summary>
        public bool HasKeylessAncestorCompound;
        public IEnumerable<(char Kind, string Name)> AllKeys => RightmostKeys.Concat(AncestorKeys).Concat(HasArgKeys);
    }

    /// <summary>Extracts this selector's invalidation features (see
    /// SelectorInvalidationInfo). :not/:is/:where are transparent — their
    /// arguments' features behave as the carrying compound's own. :has
    /// arguments match OTHER elements (the search space), so their features
    /// land in HasArgKeys; the anchor relation decides whether a sibling
    /// insertion can satisfy the argument without touching the anchor.</summary>
    public SelectorInvalidationInfo GetInvalidationInfo()
    {
        var info = new SelectorInvalidationInfo();
        for (int pi = 0; pi < parts.Count; pi++)
        {
            var part = parts[pi];
            if (pi > 0 && part.Relation is Relation.NextSibling or Relation.Sibling)
                info.HasSiblingCombinator = true;
            var bucket = pi == parts.Count - 1 ? info.RightmostKeys : info.AncestorKeys;
            int before = bucket.Count;
            bool wide = false;
            foreach (var t in part.Tests) CollectTest(t, bucket, info, ref wide);
            if (pi < parts.Count - 1 && (bucket.Count == before || wide)) info.HasKeylessAncestorCompound = true;
        }
        // A4 positional volatility (never crosses :has — that is
        // HasInteractionHasArgs' territory).
        bool ancVol = false, sibVol = false;
        AccumulateVolatileShape(parts, ref ancVol, ref sibVol);
        if (ancVol) info.HasAncestorDynamic = true;
        if (sibVol) info.HasSiblingDynamic = true;
        // Rightmost negation: no direct positive keyable test but a
        // :not at some depth of the rightmost compound (see the
        // RightmostNegated note). The recursion descends into
        // :is/:where/:not arguments; :has arguments are search
        // spaces, not element tests, and stay out.
        if (parts.Count > 0)
        {
            var last = parts[parts.Count - 1];
            bool direct = false;
            foreach (var t in last.Tests)
                if (t.Kind is '#' or '.' or 't' or '[') { direct = true; break; }
            if (!direct)
                foreach (var t in last.Tests)
                    if (TestOrArgsContainNot(t)) { info.RightmostNegated = true; break; }
            bool frozenShape = true;
            foreach (var t in last.Tests)
            {
                if (t.Kind == '*') continue;
                if (t.Kind == ':' && t.Name == "root" && t.Args is null) continue;
                if (t.Kind == 'E' && t.Args is null) continue;
                frozenShape = false;
                break;
            }
            info.RightmostFrozenShape = frozenShape;
        }
        return info;
    }

    private static bool TestOrArgsContainNot(Simple t)
    {
        if (t.Kind == ':' && t.Name == "not") return true;
        if (t.Args is null) return false;
        // :has() arguments describe other elements' features, not
        // the candidate's own negation — do not descend.
        if (t.Name == "has") return false;
        foreach (var a in t.Args)
            foreach (var p in a.parts)
                foreach (var s in p.Tests)
                    if (TestOrArgsContainNot(s)) return true;
        return false;
    }

    private static void CollectTest(Simple t, List<(char Kind, string Name)> bucket, SelectorInvalidationInfo info, ref bool wide)
    {
        (char Kind, string Name)? key = t.Kind switch
        {
            '#' => ('#', t.Name),
            '.' => ('.', t.Name),
            't' => ('t', t.Name.ToLowerInvariant()),
            '[' => ('[', t.Name),
            _ => null
        };
        if (key is { } k) bucket.Add(k);
        if (t.Kind != ':') return;
        // Dynamic pseudos are gated by the interaction snapshot (a change
        // there forces a full pass until Tranche A4), so they never need a
        // DOM-change widening. :has arguments are covered by the arg-key
        // index (or the keyless-:has bucket); :host never matches in a
        // document-scope pass. Every other keyless pseudo test can move
        // matches without any key changing, so it widens the compound.
        if (DynamicPseudos.Contains(t.Name)) { info.HasDynamic = true; return; }
        if (t.Name == "has")
        {
            info.HasHas = true;
            if (t.Args is null) return;
            for (int ai = 0; ai < t.Args.Count; ai++)
            {
                var sub = t.Args[ai].GetInvalidationInfo();
                info.HasArgKeys.AddRange(sub.RightmostKeys);
                info.HasArgKeys.AddRange(sub.AncestorKeys);
                info.HasArgKeys.AddRange(sub.HasArgKeys);
                if (sub.HasSiblingCombinator) info.HasSiblingCombinator = true;
                if (sub.HasStructural) info.HasStructural = true;
                if (sub.HasDynamic) info.HasDynamic = true;
                if (sub.HasState) info.HasState = true;
                if (sub.HasInteractionHasArgs) info.HasInteractionHasArgs = true;
                if (ArgSubtreeHasInteraction(t.Args[ai])) info.HasInteractionHasArgs = true;
                if (t.Anchors is not null && ai < t.Anchors.Count
                    && t.Anchors[ai] is Relation.NextSibling or Relation.Sibling)
                    info.HasSiblingAnchoredHas = true;
            }
            return;
        }
        if (t.Name is "host" or "host-context") { info.HasHost = true; return; }
        wide = true;
        if (StatePseudos.Contains(t.Name) || t.Name is "link" or "any-link") info.HasState = true;
        else if (t.Name is "nth-child" or "nth-last-child" or "nth-of-type" or "nth-last-of-type"
            or "first-child" or "last-child" or "only-child" or "first-of-type" or "last-of-type" or "only-of-type"
            or "empty") info.HasStructural = true;
        else if (t.Name is "lang" or "dir") info.HasAncestorScan = true;
        if (t.Name is "not" or "is" or "where")
        {
            if (t.Args is null) return;
            foreach (var a in t.Args)
            {
                var sub = a.GetInvalidationInfo();
                bucket.AddRange(sub.RightmostKeys);
                bucket.AddRange(sub.AncestorKeys);
                bucket.AddRange(sub.HasArgKeys);
                if (sub.HasSiblingCombinator) info.HasSiblingCombinator = true;
                if (sub.HasStructural) info.HasStructural = true;
                if (sub.HasHas) info.HasHas = true;
                if (sub.HasSiblingAnchoredHas) info.HasSiblingAnchoredHas = true;
                if (sub.HasDynamic) info.HasDynamic = true;
                if (sub.HasState) info.HasState = true;
                if (sub.HasAncestorScan) info.HasAncestorScan = true;
                if (sub.HasHost) info.HasHost = true;
                if (sub.HasInteractionHasArgs) info.HasInteractionHasArgs = true;
                // A fully keyless non-dynamic argument (a bare :lang, a
                // state test with no keyable companion) matches by
                // criteria no key describes — even alongside keyed
                // siblings in the same transparent merge.
                if (sub.RightmostKeys.Count == 0 && sub.AncestorKeys.Count == 0 && sub.HasArgKeys.Count == 0
                    && !sub.HasDynamic) wide = true;
            }
        }
    }

    /// <summary>True when a :has argument selector's subtree
    /// contains a dynamic pseudo (:hover/:active/:focus…/:target)
    /// or :checked — verdicts that move with the interaction
    /// snapshot. Descends through transparent arguments
    /// (:not/:is/:where) and nested :has; the anchor relation
    /// does not matter (any anchor can reference the volatile
    /// element).</summary>
    private static bool ArgSubtreeHasInteraction(BrowserSelector arg)
    {
        foreach (var part in arg.parts)
            foreach (var t in part.Tests)
            {
                if (t.Kind != ':') continue;
                if (DynamicPseudos.Contains(t.Name) || t.Name == "checked") return true;
                if (t.Args is not null)
                    foreach (var a in t.Args)
                        if (ArgSubtreeHasInteraction(a)) return true;
            }
        return false;
    }

    /// <summary>Direct volatility of one test: a dynamic pseudo,
    /// or :checked when checked counts (checked rides the
    /// interaction snapshot; other state pseudos are
    /// document-derived and never flip on interaction alone).
    /// Does NOT descend into arguments — callers recurse
    /// positionally so :has boundaries stay intact.</summary>
    private static bool TestVolatileDirect(Simple t, bool includeChecked)
    {
        if (t.Kind != ':') return false;
        if (DynamicPseudos.Contains(t.Name)) return true;
        return includeChecked && t.Name == "checked";
    }

    /// <summary>Positional volatility shape of a compound-selector
    /// part list, for the interaction regime (Tranche A4).
    /// Ancestor position (non-rightmost compound) forces subtree
    /// widening; dynamic-or-checked left of a sibling step forces
    /// following-sibling widening. Descends through transparent
    /// :not/:is/:where arguments positionally (their internal
    /// relations constrain the carrier); never crosses :has
    /// (owned by HasInteractionHasArgs).</summary>
    private static void AccumulateVolatileShape(IReadOnlyList<Part> parts, ref bool anc, ref bool sib)
    {
        for (int pi = 0; pi < parts.Count; pi++)
        {
            bool directAnc = false, directSib = false;
            foreach (var t in parts[pi].Tests)
            {
                if (TestVolatileDirect(t, false)) directAnc = true;
                if (TestVolatileDirect(t, true)) directSib = true;
            }
            if (pi < parts.Count - 1 && directAnc) anc = true;
            if (directSib)
                for (int k = pi + 1; k < parts.Count; k++)
                    if (parts[k].Relation is Relation.NextSibling or Relation.Sibling) { sib = true; break; }
            foreach (var t in parts[pi].Tests)
                if (t.Kind == ':' && (t.Name == "not" || t.Name == "is" || t.Name == "where") && t.Args is not null)
                    foreach (var a in t.Args)
                        AccumulateVolatileShape(a.parts, ref anc, ref sib);
        }
    }

    /// <summary>True when node is the named element or one of its
    /// ancestors — the shape of :hover, :active and :focus-within,
    /// which apply up the ancestor chain from the element actually
    /// pointed at, pressed, or focused.</summary>
    private static bool IsSelfOrAncestor(BrowserDocument document,BrowserDocument.Node node,string? targetId)
    {
        if(targetId is null)return false;
        // Id-indexed lookup: the previous full-document descendant
        // scan here made every :hover/:active/:focus-within test
        // O(document), i.e. the whole interaction fallback
        // O(rules x elements^2) — 16+ min for one hover pass at
        // mirror scale. Same verdicts, indexed.
        var target=document.GetById(targetId);
        if(target is null)return false;
        for(var n=target;n is not null;n=n.Parent)if(n.Id==node.Id)return true;
        return false;
    }

    /// <summary>Constraint-validation state from the document alone
    /// (the value attribute / text content, as :placeholder-shown reads
    /// it — live edited values live in the host's control states):
    /// true = satisfies its constraints, false = violates them, null =
    /// not a candidate (wrong element, a barred type, or disabled /
    /// read-only), matching neither :valid nor :invalid.</summary>
    private static bool? ValidityState(BrowserDocument.Node node)
    {
        if(!IsFormAssociated(node)||!(TagIs(node,"input")||TagIs(node,"textarea")||TagIs(node,"select")))return null;
        var type=(node.GetAttribute("type")??"text").Trim().ToLowerInvariant();
        if(TagIs(node,"input")&&type is "hidden" or "reset" or "button")return null;
        if(IsDisabled(node)||node.GetAttribute("readonly") is not null)return null;
        var value=ControlValue(node);
        bool violations=false;
        if(node.GetAttribute("required") is not null&&value.Length==0)violations=true;
        if(value.Length>0)
        {
            if(TagIs(node,"input")&&type=="email"&&!IsPlausibleEmail(value))violations=true;
            if(TagIs(node,"input")&&type=="url"&&!Uri.TryCreate(value,UriKind.Absolute,out _))violations=true;
            if(node.GetAttribute("pattern") is { } pattern)
            {
                try{if(!System.Text.RegularExpressions.Regex.IsMatch(value,"\\A(?:"+pattern+")\\z"))violations=true;}
                catch(ArgumentException){/* an uncompilable pattern constrains nothing */}
            }
            if(node.GetAttribute("minlength") is { } minL&&int.TryParse(minL,out var minLv)&&value.Length<minLv)violations=true;
            if(RangeState(node)==false)violations=true;
        }
        if(node.GetAttribute("maxlength") is { } maxL&&int.TryParse(maxL,out var maxLv)&&value.Length>maxLv)violations=true;
        return !violations;
    }

    /// <summary>Range state for the numeric input types with a min or
    /// max: true = in range (an empty value is in range), false =
    /// suffering underflow/overflow, null = no range applies.</summary>
    private static bool? RangeState(BrowserDocument.Node node)
    {
        if(!TagIs(node,"input"))return null;
        var type=(node.GetAttribute("type")??"text").Trim().ToLowerInvariant();
        if(type is not ("number" or "range"))return null;
        if(node.GetAttribute("disabled") is not null||node.GetAttribute("readonly") is not null)return null;
        var minRaw=node.GetAttribute("min");var maxRaw=node.GetAttribute("max");
        if(minRaw is null&&maxRaw is null)return null;
        var value=ControlValue(node);
        if(value.Length==0)return true;
        if(!double.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var v))return true;
        if(minRaw is not null&&double.TryParse(minRaw,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var min)&&v<min)return false;
        if(maxRaw is not null&&double.TryParse(maxRaw,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var max)&&v>max)return false;
        return true;
    }

    private static string ControlValue(BrowserDocument.Node node)
    {
        if(TagIs(node,"textarea"))
            return string.Concat(node.Children.Where(c=>c.Kind==BrowserNodeKind.Text).Select(c=>c.Text));
        if(TagIs(node,"select"))
        {
            var options=node.Children.Where(c=>TagIs(c,"option")).ToArray();
            var chosen=options.FirstOrDefault(o=>o.GetAttribute("selected") is not null)??options.FirstOrDefault();
            return chosen?.GetAttribute("value")??(chosen is null?"":string.Concat(chosen.Children.Where(c=>c.Kind==BrowserNodeKind.Text).Select(c=>c.Text)).Trim());
        }
        return node.GetAttribute("value")??"";
    }

    private static bool IsPlausibleEmail(string value)
    {
        int at=value.IndexOf('@');
        return at>0&&at==value.LastIndexOf('@')&&at<value.Length-1&&!value.Contains(' ');
    }

    private static bool TagIs(BrowserDocument.Node node,string tag) =>
        string.Equals(node.Name,tag,node.Namespace is null or "http://www.w3.org/1999/xhtml"?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);

    private static bool IsLinkElement(BrowserDocument.Node node) => TagIs(node,"a")||TagIs(node,"area");

    /// <summary>:checked for an input answers from the host's live
    /// checkedness snapshot when one is supplied (script-set or
    /// clicked checkedness lives in the host's control state and
    /// never reaches the checked ATTRIBUTE, so the attribute alone
    /// left a script-driven radio hack stuck on its initial slide --
    /// render-fixes tranche 2026-12-13, cluster F). The snapshot is
    /// the complete set of live-checked input ids for the document,
    /// so absence from it means unchecked. With no snapshot (a
    /// host-free computation) the attribute decides, as before. An
    /// option's selectedness still answers from its attribute: the
    /// host snapshot covers inputs only.</summary>
    private static bool IsChecked(BrowserDocument.Node node, InteractionState? interaction)
    {
        if (TagIs(node, "input"))
        {
            if (interaction?.CheckedNodeIds is { } live) return live.Contains(node.Id);
            return node.GetAttribute("checked") is not null;
        }
        return TagIs(node, "option") && node.GetAttribute("selected") is not null;
    }

    private static bool IsFormAssociated(BrowserDocument.Node node) =>
        TagIs(node,"button")||TagIs(node,"input")||TagIs(node,"select")||TagIs(node,"textarea")||TagIs(node,"optgroup")||TagIs(node,"option")||TagIs(node,"fieldset");

    /// <summary>The HTML disablement rule: a control is disabled by
    /// its own disabled attribute, or by any ancestor fieldset that
    /// carries one — unless the control sits inside that fieldset's
    /// first legend element child, which stays enabled for that
    /// fieldset (an outer fieldset may still disable it). The host
    /// applies the same rule to control state (ControlDisablement in
    /// the browser's core library); the engine keeps its own copy
    /// because it cannot depend on the host.</summary>
    private static bool IsDisabled(BrowserDocument.Node node)
    {
        if (node.GetAttribute("disabled") is not null) return true;
        for (var ancestor = node.Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (!TagIs(ancestor, "fieldset") || ancestor.GetAttribute("disabled") is null) continue;
            BrowserDocument.Node? firstLegend = null;
            foreach (var child in ancestor.Children)
                if (child.Kind == BrowserNodeKind.Element && TagIs(child, "legend")) { firstLegend = child; break; }
            bool inLegend = false;
            if (firstLegend is not null)
                for (var walk = node; walk is not null; walk = walk.Parent)
                    if (walk == firstLegend) { inLegend = true; break; }
            if (!inLegend) return true;
        }
        return false;
    }

    /// <summary>1-based position among element siblings, optionally only
    /// counting siblings with the same element name. The document
    /// computes and caches positions from its tree store (see
    /// BrowserDocument.SiblingPositionOf): asking per candidate
    /// through Node.Children re-materialized the parent's whole
    /// child list on every call.</summary>
    private static (int Index,int Count) SiblingPosition(BrowserDocument.Node node,bool ofType)
        =>node.owner.SiblingPositionOf(node,ofType);
}

/// <summary>A parsed selector list (see
/// BrowserSelector.ParseList): the members in written order and
/// the list semantics the DOM entry points owe a script -- a
/// node matches when ANY member matches it, and a query returns
/// the scope's matching descendants in document order with
/// duplicates removed, whatever order the members are written
/// in. QueryAll gets exactly that by walking the descendants
/// once and keeping those any member matches, the same walk
/// BrowserSelector.QueryAll makes for one member.</summary>
public sealed class BrowserSelectorList
{
    public IReadOnlyList<BrowserSelector> Members { get; }
    /// <summary>The exact source text the list was parsed from.</summary>
    public string Source { get; }
    internal BrowserSelectorList(IReadOnlyList<BrowserSelector> members, string source) { Members = members; Source = source; }

    /// <summary>Matches one node against the whole list, using scope as the outer ancestor boundary.</summary>
    public bool Matches(BrowserDocument document, BrowserDocument.Node scope, BrowserDocument.Node node, InteractionState? interaction = null)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(node);
        foreach (var member in Members) if (member.Matches(document, scope, node, interaction)) return true;
        return false;
    }

    /// <summary>Matches descendants of scope, in document order, duplicates removed.</summary>
    public IReadOnlyList<BrowserDocument.Node> QueryAll(BrowserDocument document, BrowserDocument.Node scope, InteractionState? interaction = null)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(scope);
        return document.Descendants(scope).Where(n => Matches(document, scope, n, interaction)).ToArray();
    }
}
