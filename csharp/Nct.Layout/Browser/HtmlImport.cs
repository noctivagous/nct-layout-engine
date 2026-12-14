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

/// <summary>One native session snapshot node, with plain types only so
/// the managed streaming driver (which owns the native session) can
/// cross the layer boundary without native pointers escaping.</summary>
public readonly record struct SnapshotRecord(ulong Id,ulong Parent,int Kind,string Name,string Text,int Ns,IReadOnlyList<(string Name,string Value)> Attrs);
/// <summary>Incremental mirror for streaming import (Stage 4 Step 3).
/// Owns an importing-because-unfinished BrowserDocument and reconciles
/// it from native session snapshots keyed by stable native node ids,
/// so the same managed Node wrapper survives parser moves. Script
/// execution, presentation, and invalidation live in the driver; this
/// class only maintains the mirror and finishes it. Not thread-safe;
/// the driver serializes all calls.</summary>
public sealed class StreamingImport:IDisposable
{
    const string HtmlNamespace="http://www.w3.org/1999/xhtml";
    const string SvgNamespace="http://www.w3.org/2000/svg";
    const string MathMlNamespace="http://www.w3.org/1998/Math/MathML";
    public BrowserDocument Document{get;}
    readonly Dictionary<ulong,BrowserDocument.Node> map=[];
    readonly Dictionary<ulong,ulong> parents=[];
    bool doctypeSeen;bool finished;bool disposed;
    public StreamingImport(){Document=new BrowserDocument(initialImport:true);}
    public void SetCompatMode(int mode){ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");Document.CompatMode=mode switch{1=>HtmlCompatMode.Quirks,2=>HtmlCompatMode.LimitedQuirks,_=>HtmlCompatMode.NoQuirks};}
    public void Sync(IEnumerable<SnapshotRecord> records)
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");
        // Sync's own reconciliation must not bank script-ownership
        // tombstones: boundary scripts bank them between syncs, and
        // this body restores the flag when it leaves.
        var bankScriptTombstones=Document.BankScriptTombstones;
        Document.BankScriptTombstones=false;
        try
        {
        var byId=new Dictionary<ulong,SnapshotRecord>();var kids=new Dictionary<ulong,List<ulong>>();
        foreach(var r in records){byId[r.Id]=r;if(!kids.TryGetValue(r.Parent,out var list))kids[r.Parent]=list=[];list.Add(r.Id);}
        BrowserDocument.Node Materialize(SnapshotRecord r)
        {
            if(map.TryGetValue(r.Id,out var existing))return existing;
            BrowserDocument.Node created=r.Kind switch{
                1=>Document.CreateElement(r.Ns==1?r.Name.ToLowerInvariant():r.Name,r.Ns switch{1=>HtmlNamespace,2=>SvgNamespace,3=>MathMlNamespace,_=>null}),
                2=>Document.CreateElement(r.Ns==1?r.Name.ToLowerInvariant():r.Name,r.Ns switch{1=>HtmlNamespace,2=>SvgNamespace,3=>MathMlNamespace,_=>null}),
                3=>Document.CreateText(r.Text),
                4=>Document.CreateComment(r.Text),
                _=>throw new InvalidOperationException($"Unsupported snapshot node kind {r.Kind}.")};
            map[r.Id]=created;
            return created;
        }
        // Materialize every node first so order enforcement below only moves.
        foreach(var r in records){if(r.Kind is 1 or 2 or 3 or 4)Materialize(r);}
        // Template content fragments host their template's children.
        var contentOf=new Dictionary<ulong,ulong>();
        foreach(var r in records)if(r.Kind==2&&kids.TryGetValue(r.Id,out var direct))foreach(var c in direct)if(byId[c].Kind==11)contentOf[r.Id]=c;
        // Reverse content map, first-wins to match the former
        // First() scan exactly (snapshot ids are unique, so the
        // winner is unambiguous in practice).
        var hostOf=new Dictionary<ulong,ulong>();
        foreach(var kv in contentOf)if(!hostOf.ContainsKey(kv.Value))hostOf[kv.Value]=kv.Key;
        BrowserDocument.Node ParentFor(ulong snapshotParent)
        {
            if(!byId.TryGetValue(snapshotParent,out var p))throw new InvalidOperationException("Snapshot parent is missing.");
            if(p.Kind==0)return Document.DocumentNode;
            if(p.Kind==11){if(!hostOf.TryGetValue(snapshotParent,out var hostId))throw new InvalidOperationException("Snapshot content fragment has no host.");return Document.TemplateContentOf(map[hostId])??throw new InvalidOperationException("Template element has no contents fragment.");}
            return map[snapshotParent];
        }
        // A boundary script owns this state: the snapshot's older
        // value must not revert it. Tombstones are banked by the
        // mirror's Record between syncs (never by this body, whose
        // flag is cleared above).
        bool ScriptOwned(BrowserDocument.Node node,string detail)=>Document.ImportScriptOwned.Contains((node.Id,detail));
        // Indexed reconciliation (Stage 4 integration fix): the
        // expected order per snapshot parent and the mirror order
        // per parent node are computed once per sync and consulted
        // by id. The per-record decisions below (at/have/safe, the
        // transient at<0 skip, clamping, script-owned skips) are
        // unchanged; only the linear scans are gone.
        var expectedMemo=new Dictionary<ulong,(List<ulong> Ids,Dictionary<ulong,int> At)>();
        (List<ulong> Ids,Dictionary<ulong,int> At) ExpectedOrder(ulong snapshotParent)
        {
            if(!expectedMemo.TryGetValue(snapshotParent,out var m))
            {
                List<ulong> ids;
                if(!kids.TryGetValue(snapshotParent,out var list))ids=[];
                else if(byId[snapshotParent].Kind==2&&contentOf.TryGetValue(snapshotParent,out var content)&&kids.TryGetValue(content,out var contentKids))ids=[.. contentKids];
                else ids=[.. list.Where(id=>byId[id].Kind is not (5 or 11))];
                var at=new Dictionary<ulong,int>(ids.Count);
                for(int i=0;i<ids.Count;i++)if(!at.ContainsKey(ids[i]))at[ids[i]]=i;
                m=(ids,at);expectedMemo[snapshotParent]=m;
            }
            return m;
        }
        // Mirror order shadow per parent node id: materialized once
        // per sync from Children, then kept exact by mirroring every
        // Insert this body performs (attribute/text ops never
        // reorder). First-wins At matches FindIndex exactly.
        var mirrorMemo=new Dictionary<string,(List<string> Ids,Dictionary<string,int> At)>();
        // Which shadow currently lists each child: a cross-parent
        // move must evict the child from its old shadow, or a later
        // record under the old parent would decide from stale order.
        var shadowHome=new Dictionary<string,string>();
        (List<string> Ids,Dictionary<string,int> At) MirrorOrder(BrowserDocument.Node parent)
        {
            if(!mirrorMemo.TryGetValue(parent.Id,out var m))
            {
                var ids=parent.Children.Select(n=>n.Id).ToList();
                var at=new Dictionary<string,int>(ids.Count);
                for(int i=0;i<ids.Count;i++)if(!at.ContainsKey(ids[i]))at[ids[i]]=i;
                m=(ids,at);mirrorMemo[parent.Id]=m;
                foreach(var id in ids)shadowHome[id]=parent.Id;
            }
            return m;
        }
        // Recompute positions over [lo,hi] after a list edit; entries
        // outside the span keep their positions, so appends stay O(1).
        void ReindexRange(string parentId,int lo,int hi)
        {
            var m=mirrorMemo[parentId];
            if(lo<0)lo=0;if(hi>=m.Ids.Count)hi=m.Ids.Count-1;
            for(int i=lo;i<=hi;i++)m.At[m.Ids[i]]=i;
        }
        void MirrorMoved(BrowserDocument.Node parent,string childId,int from,int to)
        {
            if(shadowHome.TryGetValue(childId,out var oldHome)&&oldHome!=parent.Id&&mirrorMemo.TryGetValue(oldHome,out var old))
            {
                int oi=old.Ids.IndexOf(childId);
                if(oi>=0){old.Ids.RemoveAt(oi);ReindexRange(oldHome,oi,old.Ids.Count-1);}
            }
            var m=mirrorMemo[parent.Id];
            if(from<0&&to>=m.Ids.Count)
            {
                // Pure append: no element shifts, one index write.
                m.Ids.Add(childId);m.At[childId]=to;
            }
            else
            {
                if(from>=0)m.Ids.RemoveAt(from);
                m.Ids.Insert(to,childId);
                // Insert-only (from<0) shifts everything from to to
                // the end; a same-parent move only spans [min,max].
                if(from<0)ReindexRange(parent.Id,to,m.Ids.Count-1);
                else ReindexRange(parent.Id,from<to?from:to,from<to?to:from);
            }
            shadowHome[childId]=parent.Id;
        }
        foreach(var r in records)
        {
            if(r.Kind is 5){doctypeSeen=true;continue;}
            if(r.Kind is 0 or 11)continue;
            var node=map[r.Id];
            var parent=ParentFor(r.Parent);
            if(r.Kind is 1 or 2)
            {
                var want=r.Attrs.ToDictionary(a=>a.Name,a=>a.Value,StringComparer.Ordinal);
                foreach(var existing in node.Attributes.Select(a=>a.Key).ToList())if(!want.ContainsKey(existing)&&!ScriptOwned(node,existing))Document.RemoveAttribute(node,existing);
                foreach(var (name,value) in r.Attrs)if(!ScriptOwned(node,name))Document.SetAttribute(node,name,value);
            }
            else if(r.Kind is 3 or 4){if(node.Text!=r.Text&&!ScriptOwned(node,"#text"))Document.SetText(node,r.Text);}
            if(r.Kind==2)continue; // template element itself is ordered below; its children live in content.
            var expected=ExpectedOrder(r.Parent);
            if(!expected.At.TryGetValue(r.Id,out var at))continue;
            // Transient template nesting: mid-parse a node can be
            // parented directly to the template element while the
            // snapshot already hosts its content fragment, so the
            // node has no position in the content's child list yet.
            // Leave it detached; a later sync nests it properly.
            var mirror=MirrorOrder(parent);
            int have=mirror.At.TryGetValue(node.Id,out var h)?h:-1;
            // Clamp the target into the range the move allows: record
            // order is not document order, so a node can be positioned
            // past siblings the mirror has not placed yet. The exact
            // position converges on later syncs; the post-Finish sync
            // places every node exactly.
            int room=mirror.Ids.Count-(have>=0?1:0);
            int safe=at>room?room:at;
            if(have!=safe&&!ScriptOwned(node,"#position")){Document.Insert(parent,node,safe);MirrorMoved(parent,node.Id,have,safe);}
            parents[r.Id]=r.Parent;
        }
        // Order template elements among their siblings.
        foreach(var r in records)
        {
            if(r.Kind!=2)continue;
            var node=map[r.Id];var parent=ParentFor(r.Parent);
            parents[r.Id]=r.Parent;
            var expected=ExpectedOrder(r.Parent);
            if(!expected.At.TryGetValue(r.Id,out var at))continue;
            // Same transient as above for a template nested directly
            // under another template element: order it once the
            // content fragment hosts it.
            var mirror=MirrorOrder(parent);
            int have=mirror.At.TryGetValue(node.Id,out var h)?h:-1;
            int room=mirror.Ids.Count-(have>=0?1:0);
            int safe=at>room?room:at;
            if(have!=safe&&!ScriptOwned(node,"#position")){Document.Insert(parent,node,safe);MirrorMoved(parent,node.Id,have,safe);}
        }
        // Detach orphans top-down: only orphans whose recorded parent is
        // not itself orphaned are removed; nested orphans leave with them.
        var seen=new HashSet<ulong>(byId.Keys);
        var orphans=map.Keys.Where(id=>!seen.Contains(id)).ToList();
        var orphanSet=new HashSet<ulong>(orphans);
        foreach(var id in orphans)
        {
            if(!parents.TryGetValue(id,out var p)||orphanSet.Contains(p))continue;
            if(!map.TryGetValue(p,out var parentNode))continue;
            try{Document.Remove(parentNode,map[id]);}catch(InvalidOperationException){}
            map.Remove(id);parents.Remove(id);
        }
        foreach(var id in orphans){map.Remove(id);parents.Remove(id);}
        }
        finally{Document.BankScriptTombstones=bankScriptTombstones;}
    }
    /// <summary>Looks up a mirrored node by its native session identity,
    /// for per-boundary script execution. Null when the node was never
    /// materialized or was detached as an orphan by a later sync.</summary>
    public BrowserDocument.Node? TryGetNode(ulong id)=>map.TryGetValue(id,out var node)?node:null;
    /// <summary>Ends the import: the document leaves its importing state
    /// and the doctype diagnostic (when a doctype was seen) matches the
    /// one-shot import wording.</summary>
    public List<string> Finish()
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");
        finished=true;Document.FinishInitialImport();
        return doctypeSeen?["Document type node was omitted; the document compatibility mode is recorded on the document."]:[];
    }
    public void Dispose(){disposed=true;map.Clear();parents.Clear();}
}
/// <summary>Publishes a newly imported document only after the entire import succeeds.</summary>
public sealed class BrowserDocumentSlot
{
    public BrowserDocument? Current {get;private set;}
    public HtmlImportResult Load(IHtmlByteParser parser,ReadOnlyMemory<byte> bytes,string? encodingOverride=null)
    {var result=HtmlImport.Parse(parser,bytes,encodingOverride);Current=result.Document;return result;}
}
