namespace Nct.Layout.Browser;

public readonly record struct SelectorSpecificity(int Ids,int Classes,int Types) : IComparable<SelectorSpecificity>
{
    public int CompareTo(SelectorSpecificity other){var n=Ids.CompareTo(other.Ids);if(n!=0)return n;n=Classes.CompareTo(other.Classes);return n!=0?n:Types.CompareTo(other.Types);}
    public static SelectorSpecificity operator +(SelectorSpecificity a,SelectorSpecificity b)=>new(a.Ids+b.Ids,a.Classes+b.Classes,a.Types+b.Types);
}

/// <summary>
/// A parsed selector. Supported: type/universal, ID, class, [name],
/// [name=value]; the descendant, child, adjacent-sibling and general-sibling
/// combinators; structural pseudo-classes (:first-child, :nth-child(an+b),
/// of-type variants, :only-child, :empty, :root); :not()/:is()/:where()
/// with selector-list arguments; state pseudo-classes answered from the
/// document (:link, :any-link, :checked, :disabled, :enabled, :required,
/// :optional, :read-only, :read-write, :placeholder-shown, :lang(), :dir()).
/// Dynamic pseudo-classes (:hover, :focus, :visited, …) and all
/// pseudo-elements parse but never match an element: this engine has no
/// interaction state to answer them with and generates no pseudo boxes, so
/// a rule like "a:hover, .b { … }" still styles .b instead of being
/// dropped wholesale. Genuinely unmodelled syntax (:has(), :nth-col(),
/// attribute operators other than =) is rejected with FormatException.
/// </summary>
public sealed class BrowserSelector
{
    private enum Relation { None, Descendant, Child, NextSibling, Sibling }
    private sealed record Simple(char Kind,string Name,string? Value=null,IReadOnlyList<BrowserSelector>? Args=null,(int A,int B)? Nth=null);
    private sealed record Part(Relation Relation,IReadOnlyList<Simple> Tests);
    private readonly IReadOnlyList<Part> parts;
    public SelectorSpecificity Specificity {get;}
    public int StylesheetOrder {get;}
    private BrowserSelector(IReadOnlyList<Part> parts,SelectorSpecificity specificity,int order){this.parts=parts;Specificity=specificity;StylesheetOrder=order;}

    private static readonly HashSet<string> StructuralPseudos = new(StringComparer.Ordinal)
    { "first-child", "last-child", "only-child", "first-of-type", "last-of-type", "only-of-type", "empty", "root" };
    private static readonly HashSet<string> StatePseudos = new(StringComparer.Ordinal)
    { "link", "any-link", "checked", "disabled", "enabled", "required", "optional", "read-only", "read-write", "placeholder-shown" };
    private static readonly HashSet<string> NeverMatchPseudos = new(StringComparer.Ordinal)
    { "hover", "active", "focus", "focus-visible", "focus-within", "visited", "target",
      "valid", "invalid", "user-valid", "user-invalid", "in-range", "out-of-range",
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
        string Ident(){int start=i;if(i>=source.Length||!Start(source[i]))throw new FormatException($"Expected identifier at {i}.");i++;while(i<source.Length&&Continue(source[i]))i++;return source[start..i];}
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
            else if(Start(source[i])){tests.Add(new('t',Ident()));types++;}
            while(i<source.Length)
            {
                char c=source[i];
                if(c is '#' or '.'){i++;tests.Add(new(c,Ident()));if(c=='#')ids++;else classes++;continue;}
                if(c=='['){i++;Skip();var name=Ident();Skip();string? value=null;if(i<source.Length&&source[i]=='='){i++;Skip();if(i<source.Length&&source[i] is '\'' or '"'){char quote=source[i++];int start=i;while(i<source.Length&&source[i]!=quote){if(source[i]=='\\')throw new FormatException("Escapes are not supported.");i++;}if(i==source.Length)throw new FormatException("Unterminated attribute value.");value=source[start..i++];}else value=Ident();Skip();}if(i>=source.Length||source[i++]!=']')throw new FormatException("Invalid or unsupported attribute selector.");tests.Add(new('[',name,value));classes++;continue;}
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
                            case "nth-child": case "nth-last-child": case "nth-of-type": case "nth-last-of-type":
                                tests.Add(new(':',name,null,null,ParseNth(arg,name)));classes++;continue;
                            case "lang": case "dir":
                                tests.Add(new(':',name,arg.Trim().Trim('"','\'')));classes++;continue;
                            default:
                                throw new FormatException($"Unsupported functional pseudo-class :{name}().");
                        }
                    }
                    if(StructuralPseudos.Contains(name)||StatePseudos.Contains(name)){tests.Add(new(':',name));classes++;continue;}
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
        if(result.Count==0)throw new FormatException("Empty selector.");return new(result,new(ids,classes,types),stylesheetOrder);
    }

    /// <summary>Splits a selector list on commas outside parentheses and strings.</summary>
    private static IEnumerable<string> SplitTopLevel(string text)
    {
        int start=0,depth=0,j=0;
        while(j<text.Length)
        {
            char c=text[j];
            if(c is '"' or '\''){char q=c;j++;while(j<text.Length&&text[j]!=q){if(text[j]=='\\')j++;j++;}if(j<text.Length)j++;continue;}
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

    /// <summary>Matches one node against the whole selector, using scope as the outer ancestor boundary.</summary>
    public bool Matches(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node)
    {
        ArgumentNullException.ThrowIfNull(document);ArgumentNullException.ThrowIfNull(scope);ArgumentNullException.ThrowIfNull(node);
        return node.Kind==BrowserNodeKind.Element&&Match(document,scope,node,parts.Count-1);
    }

    /// <summary>Matches descendants of scope, using scope itself as the outer ancestor boundary.</summary>
    public IReadOnlyList<BrowserDocument.Node> QueryAll(BrowserDocument document,BrowserDocument.Node scope)
    {
        ArgumentNullException.ThrowIfNull(document);ArgumentNullException.ThrowIfNull(scope);
        return document.Descendants(scope).Where(n=>Matches(document,scope,n)).ToArray();
    }

    private bool Match(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node,int index)
    {
        if(!MatchesPart(document,scope,node,parts[index]))return false;if(index==0)return true;
        if(ReferenceEquals(node,scope))return false;
        if(parts[index].Relation is Relation.NextSibling or Relation.Sibling)
        {
            // Sibling combinators walk preceding ELEMENT siblings (text
            // nodes never count), within the same parent.
            var parentOfNode=node.Parent;if(parentOfNode is null)return false;
            var siblings=parentOfNode.Children;int at=-1;
            for(int j=0;j<siblings.Count;j++)if(siblings[j].Id==node.Id){at=j;break;}
            if(at<0)return false;
            for(int j=at-1;j>=0;j--)
            {
                if(siblings[j].Kind!=BrowserNodeKind.Element)continue;
                if(Match(document,scope,siblings[j],index-1))return true;
                if(parts[index].Relation==Relation.NextSibling)break;
            }
            return false;
        }
        var parent=node.Parent;while(parent is not null)
        {
            if(Match(document,scope,parent,index-1))return true;
            if(parts[index].Relation==Relation.Child||ReferenceEquals(parent,scope))break;
            parent=parent.Parent;
        }
        return false;
    }

    private bool MatchesPart(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node,Part part)
    {
        if(node.Kind!=BrowserNodeKind.Element)return false;
        foreach(var test in part.Tests)
        {
            // A pseudo-element anywhere in the compound means the rule
            // styles a generated box, never the element itself.
            if(test.Kind=='E')return false;
            var value=test.Kind switch {'#'=>node.GetAttribute("id"),'.'=>node.GetAttribute("class"),'['=>node.GetAttribute(test.Name),_=>null};
            if(test.Kind=='t' && !string.Equals(node.Name,test.Name,node.Namespace is null or "http://www.w3.org/1999/xhtml"?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))return false;
            if(test.Kind=='#'&&value!=test.Name)return false;
            if(test.Kind=='.'&&(value is null||!value.Split([' ','\t','\r','\n','\f'],StringSplitOptions.RemoveEmptyEntries).Contains(test.Name,StringComparer.Ordinal)))return false;
            if(test.Kind=='['&&(value is null||test.Value is not null&&value!=test.Value))return false;
            if(test.Kind==':'&&!MatchesPseudo(document,scope,node,test))return false;
        }
        return true;
    }

    private bool MatchesPseudo(BrowserDocument document,BrowserDocument.Node scope,BrowserDocument.Node node,Simple test)
    {
        switch(test.Name)
        {
            case "not": return !test.Args!.Any(a=>a.Matches(document,scope,node));
            case "is": case "where": return test.Args!.Any(a=>a.Matches(document,scope,node));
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
            case "checked": return (TagIs(node,"input")&&node.GetAttribute("checked") is not null)||(TagIs(node,"option")&&node.GetAttribute("selected") is not null);
            case "disabled": return IsFormAssociated(node)&&node.GetAttribute("disabled") is not null;
            case "enabled": return IsFormAssociated(node)&&node.GetAttribute("disabled") is null;
            case "required": return (TagIs(node,"input")||TagIs(node,"select")||TagIs(node,"textarea"))&&node.GetAttribute("required") is not null;
            case "optional": return (TagIs(node,"input")||TagIs(node,"select")||TagIs(node,"textarea"))&&node.GetAttribute("required") is null;
            case "read-write": return (TagIs(node,"input")||TagIs(node,"textarea"))&&node.GetAttribute("readonly") is null&&node.GetAttribute("disabled") is null;
            case "read-only": return !((TagIs(node,"input")||TagIs(node,"textarea"))&&node.GetAttribute("readonly") is null&&node.GetAttribute("disabled") is null);
            case "placeholder-shown": return (TagIs(node,"input")||TagIs(node,"textarea"))&&node.GetAttribute("placeholder") is not null&&string.IsNullOrEmpty(node.GetAttribute("value"));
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
            default: return false; // dynamic pseudo-classes: no interaction state
        }
    }

    private static bool TagIs(BrowserDocument.Node node,string tag) =>
        string.Equals(node.Name,tag,node.Namespace is null or "http://www.w3.org/1999/xhtml"?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);

    private static bool IsLinkElement(BrowserDocument.Node node) => TagIs(node,"a")||TagIs(node,"area");

    private static bool IsFormAssociated(BrowserDocument.Node node) =>
        TagIs(node,"button")||TagIs(node,"input")||TagIs(node,"select")||TagIs(node,"textarea")||TagIs(node,"optgroup")||TagIs(node,"option")||TagIs(node,"fieldset");

    /// <summary>1-based position among element siblings, optionally only
    /// counting siblings with the same element name.</summary>
    private static (int Index,int Count) SiblingPosition(BrowserDocument.Node node,bool ofType)
    {
        var parent=node.Parent;
        if(parent is null)return(1,1);
        int index=0,count=0;
        foreach(var sibling in parent.Children)
        {
            if(sibling.Kind!=BrowserNodeKind.Element)continue;
            if(ofType&&!(string.Equals(sibling.Name,node.Name,StringComparison.Ordinal)&&sibling.Namespace==node.Namespace))continue;
            count++;
            if(sibling.Id==node.Id)index=count;
        }
        return(index==0?(1,Math.Max(count,1)):(index,count));
    }
}
