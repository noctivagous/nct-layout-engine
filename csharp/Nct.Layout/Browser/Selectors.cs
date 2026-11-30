namespace Nct.Layout.Browser;

public readonly record struct SelectorSpecificity(int Ids,int Classes,int Types) : IComparable<SelectorSpecificity>
{
    public int CompareTo(SelectorSpecificity other){var n=Ids.CompareTo(other.Ids);if(n!=0)return n;n=Classes.CompareTo(other.Classes);return n!=0?n:Types.CompareTo(other.Types);}
}

/// <summary>A parsed selector from the deliberately limited browser prototype subset.</summary>
public sealed class BrowserSelector
{
    private enum Relation { None, Descendant, Child, NextSibling, Sibling }
    private sealed record Simple(char Kind,string Name,string? Value=null);
    private sealed record Part(Relation Relation,IReadOnlyList<Simple> Tests);
    private readonly IReadOnlyList<Part> parts;
    public SelectorSpecificity Specificity {get;}
    public int StylesheetOrder {get;}
    private BrowserSelector(IReadOnlyList<Part> parts,SelectorSpecificity specificity,int order){this.parts=parts;Specificity=specificity;StylesheetOrder=order;}

    /// <summary>Accepts ASCII identifiers, type/universal, ID, class, [name], [name=value], and the descendant, child, adjacent-sibling and general-sibling combinators.</summary>
    public static BrowserSelector Parse(string source,int stylesheetOrder=0)
    {
        ArgumentNullException.ThrowIfNull(source);int i=0,ids=0,classes=0,types=0;var result=new List<Part>();Relation relation=Relation.None;
        bool Space(char c)=>c is ' ' or '\t' or '\r' or '\n' or '\f';
        bool Start(char c)=>c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_' or '-';
        bool Continue(char c)=>Start(c)||c is >= '0' and <= '9';
        void Skip(){while(i<source.Length&&Space(source[i]))i++;}
        string Ident(){int start=i;if(i>=source.Length||!Start(source[i]))throw new FormatException($"Expected identifier at {i}.");i++;while(i<source.Length&&Continue(source[i]))i++;return source[start..i];}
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

    /// <summary>Matches descendants of scope, using scope itself as the outer ancestor boundary.</summary>
    public IReadOnlyList<BrowserDocument.Node> QueryAll(BrowserDocument document,BrowserDocument.Node scope)
    {
        ArgumentNullException.ThrowIfNull(document);ArgumentNullException.ThrowIfNull(scope);
        bool MatchesPart(BrowserDocument.Node node,Part part)
        {
            if(node.Kind!=BrowserNodeKind.Element)return false;
            foreach(var test in part.Tests)
            {
                var value=test.Kind switch {'#'=>node.GetAttribute("id"),'.'=>node.GetAttribute("class"),'['=>node.GetAttribute(test.Name),_=>null};
                if(test.Kind=='t' && !string.Equals(node.Name,test.Name,node.Namespace is null or "http://www.w3.org/1999/xhtml"?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))return false;
                if(test.Kind=='#'&&value!=test.Name)return false;
                if(test.Kind=='.'&&(value is null||!value.Split([' ','\t','\r','\n','\f'],StringSplitOptions.RemoveEmptyEntries).Contains(test.Name,StringComparer.Ordinal)))return false;
                if(test.Kind=='['&&(value is null||test.Value is not null&&value!=test.Value))return false;
            }
            return true;
        }
        bool Match(BrowserDocument.Node node,int index)
        {
            if(!MatchesPart(node,parts[index]))return false;if(index==0)return true;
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
                    if(Match(siblings[j],index-1))return true;
                    if(parts[index].Relation==Relation.NextSibling)break;
                }
                return false;
            }
            var parent=node.Parent;while(parent is not null)
            {
                if(Match(parent,index-1))return true;
                if(parts[index].Relation==Relation.Child||ReferenceEquals(parent,scope))break;
                parent=parent.Parent;
            }
            return false;
        }
        return document.Descendants(scope).Where(n=>n.Kind==BrowserNodeKind.Element&&Match(n,parts.Count-1)).ToArray();
    }
}
