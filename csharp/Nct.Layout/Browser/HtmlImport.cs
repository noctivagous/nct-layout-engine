namespace Nct.Layout.Browser;

public enum ImportedHtmlKind { Element, Text, Comment, Doctype, Template }
public sealed record ImportedHtmlAttribute(string Name,string Value);
public sealed record ImportedHtmlNode(ImportedHtmlKind Kind,string? Name=null,string? Namespace=null,string Text="",IReadOnlyList<ImportedHtmlAttribute>? Attributes=null,IReadOnlyList<ImportedHtmlNode>? Children=null);
public sealed record ParsedHtml(IReadOnlyList<ImportedHtmlNode> Nodes,IReadOnlyList<string> Diagnostics);
/// <summary>The parser owns decoding and returns managed values; no native pointers may escape.</summary>
public interface IHtmlByteParser
{
    ParsedHtml Parse(ReadOnlyMemory<byte> bytes,string? encodingOverride);
}
public sealed record HtmlImportResult(BrowserDocument Document,IReadOnlyList<string> Diagnostics);

/// <summary>Copies a parsed static document into a fresh managed document.</summary>
public static class HtmlImport
{
    public static HtmlImportResult Parse(IHtmlByteParser parser,ReadOnlyMemory<byte> bytes,string? encodingOverride=null)
    {
        ArgumentNullException.ThrowIfNull(parser);
        var parsed=parser.Parse(bytes,encodingOverride)??throw new InvalidOperationException("Parser returned no document.");
        var document=new BrowserDocument(initialImport:true);var diagnostics=new List<string>(parsed.Diagnostics);
        void Add(ImportedHtmlNode item,BrowserDocument.Node parent)
        {
            if(item.Kind==ImportedHtmlKind.Doctype){diagnostics.Add("Document type was omitted; compatibility mode is not represented.");return;}
            if(item.Kind==ImportedHtmlKind.Template){diagnostics.Add("Template content was omitted; inert template fragments are not represented.");}
            BrowserDocument.Node node=item.Kind switch {
                ImportedHtmlKind.Element or ImportedHtmlKind.Template => document.CreateElement(item.Name??throw new InvalidOperationException("Element name is missing."),item.Namespace),
                ImportedHtmlKind.Text => document.CreateText(item.Text),
                ImportedHtmlKind.Comment => document.CreateComment(item.Text),
                _ => throw new InvalidOperationException("Unsupported HTML node kind.")};
            // Preserve parser traversal order; the current facade has no attribute-order contract.
            if(item.Attributes is not null)foreach(var attribute in item.Attributes)document.SetAttribute(node,attribute.Name,attribute.Value);
            document.Insert(parent,node);
            if(item.Kind!=ImportedHtmlKind.Template&&item.Children is not null)foreach(var child in item.Children)Add(child,node);
        }
        foreach(var node in parsed.Nodes)Add(node,document.DocumentNode);
        document.FinishInitialImport();
        return new(document,diagnostics.AsReadOnly());
    }
}

/// <summary>Publishes a newly imported document only after the entire import succeeds.</summary>
public sealed class BrowserDocumentSlot
{
    public BrowserDocument? Current {get;private set;}
    public HtmlImportResult Load(IHtmlByteParser parser,ReadOnlyMemory<byte> bytes,string? encodingOverride=null)
    {var result=HtmlImport.Parse(parser,bytes,encodingOverride);Current=result.Document;return result;}
}
