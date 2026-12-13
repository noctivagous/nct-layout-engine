namespace Nct.Layout.Browser;

public enum ImportedHtmlKind { Element, Text, Comment, Doctype, Template }

/// <summary>The document compatibility mode the HTML standard derives
/// from the doctype (no doctype at all is quirks mode). The parser
/// computes it (lexbor's parser implements the standard's rules,
/// tokenizer force-quirks included) and import records it on the
/// document: the cascade's quirks rules and script's
/// document.compatMode read it from there.</summary>
public enum HtmlCompatMode { NoQuirks, Quirks, LimitedQuirks }
public sealed record ImportedHtmlAttribute(string Name,string Value);
public sealed record ImportedHtmlNode(ImportedHtmlKind Kind,string? Name=null,string? Namespace=null,string Text="",IReadOnlyList<ImportedHtmlAttribute>? Attributes=null,IReadOnlyList<ImportedHtmlNode>? Children=null);
public sealed record ParsedHtml(IReadOnlyList<ImportedHtmlNode> Nodes,IReadOnlyList<string> Diagnostics,HtmlCompatMode CompatMode=HtmlCompatMode.NoQuirks);
/// <summary>The parser owns decoding and returns managed values; no native pointers may escape.</summary>
public interface IHtmlByteParser
{
    ParsedHtml Parse(ReadOnlyMemory<byte> bytes,string? encodingOverride);
}
/// <summary>Opt-in streaming import: the parser feeds a stateful native
/// session in boundary-preserving segments and builds the ParsedHtml
/// from its end-of-input snapshot. Only the Lexbor production parser
/// implements this; test parsers stay one-shot.</summary>
public interface IStreamingHtmlParser:IHtmlByteParser
{
    ParsedHtml ParseStreaming(ReadOnlyMemory<byte> bytes,string? encodingOverride);
}
public sealed record HtmlImportResult(BrowserDocument Document,IReadOnlyList<string> Diagnostics);

/// <summary>Copies a parsed static document into a fresh managed document.</summary>
public static class HtmlImport
{
    public static HtmlImportResult Parse(IHtmlByteParser parser,ReadOnlyMemory<byte> bytes,string? encodingOverride=null)
    {
        ArgumentNullException.ThrowIfNull(parser);
        var parsed=parser.Parse(bytes,encodingOverride)??throw new InvalidOperationException("Parser returned no document.");
        return ImportParsed(parsed);
    }

    /// <summary>Copies an already-parsed document into a fresh managed
    /// document. Shared by the one-shot path (above) and the streaming
    /// import (which builds its ParsedHtml from session snapshots).</summary>
    public static HtmlImportResult ImportParsed(ParsedHtml parsed)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        var document=new BrowserDocument(initialImport:true);document.CompatMode=parsed.CompatMode;var diagnostics=new List<string>(parsed.Diagnostics);
        foreach(var node in parsed.Nodes){var created=ImportSubtree(document,node,diagnostics);if(created is not null)document.Insert(document.DocumentNode,created);}
        document.FinishInitialImport();
        return new(document,diagnostics.AsReadOnly());
    }

    /// <summary>Creates a detached subtree in an existing document from one
    /// parsed node — the fragment-import path used by script-driven mutation
    /// (insertAdjacentHTML). Same mapping as a whole-document import: a
    /// doctype node is not kept as a node (null, with a diagnostic); the
    /// document's compatibility mode is a whole-document property the
    /// parser reports on ParsedHtml, never through a fragment. A template
    /// element's content imports into the element's inert contents
    /// fragment, never into its child list, so it neither renders nor
    /// executes until cloned or moved into the tree. The caller
    /// inserts the returned root where it belongs.</summary>
    public static BrowserDocument.Node? ImportSubtree(BrowserDocument document,ImportedHtmlNode item,List<string> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(document);ArgumentNullException.ThrowIfNull(item);ArgumentNullException.ThrowIfNull(diagnostics);
        if(item.Kind==ImportedHtmlKind.Doctype){diagnostics.Add("Document type node was omitted; the document compatibility mode is recorded on the document.");return null;}
        if(item.Kind==ImportedHtmlKind.Template)
        {
            // Children of a template item are its contents; they
            // import below, into the contents fragment.
        }
        BrowserDocument.Node node=item.Kind switch {
            ImportedHtmlKind.Element or ImportedHtmlKind.Template => document.CreateElement(item.Name??throw new InvalidOperationException("Element name is missing."),item.Namespace),
            ImportedHtmlKind.Text => document.CreateText(item.Text),
            ImportedHtmlKind.Comment => document.CreateComment(item.Text),
            _ => throw new InvalidOperationException("Unsupported HTML node kind.")};
        // Preserve parser traversal order; the current facade has no attribute-order contract.
        if(item.Attributes is not null)foreach(var attribute in item.Attributes)document.SetAttribute(node,attribute.Name,attribute.Value);
        if(item.Kind==ImportedHtmlKind.Template)
        {
            var content=document.TemplateContentOf(node)??throw new InvalidOperationException("Template element has no contents fragment.");
            if(item.Children is not null)foreach(var child in item.Children){var created=ImportSubtree(document,child,diagnostics);if(created is not null)document.Insert(content,created);}
        }
        else if(item.Children is not null)foreach(var child in item.Children){var created=ImportSubtree(document,child,diagnostics);if(created is not null)document.Insert(node,created);}
        return node;
    }
}

/// <summary>Publishes a newly imported document only after the entire import succeeds.</summary>
public sealed class BrowserDocumentSlot
{
    public BrowserDocument? Current {get;private set;}
    public HtmlImportResult Load(IHtmlByteParser parser,ReadOnlyMemory<byte> bytes,string? encodingOverride=null)
    {var result=HtmlImport.Parse(parser,bytes,encodingOverride);Current=result.Document;return result;}
}
