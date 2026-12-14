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
/// <summary>Read-only retained native snapshot access for incremental
/// reconciliation. Implementations must exclude nodes not present in the
/// native snapshot and use its exact sibling and preorder semantics.</summary>
public interface IStreamingSnapshotView
{
    bool TryGetRecord(ulong id,out SnapshotRecord record);
    IReadOnlyList<ulong> SnapshotChildren(ulong parentId);
    bool TryGetReconciliationIndex(ulong id,out int index);
    int CompareSnapshotOrder(ulong leftId,ulong rightId);
}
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
    readonly HashSet<ulong> pendingPositions=[];
    /// <summary>Parser identities whose non-script-owned placement is
    /// inconsistent at the end of a sync. These are candidates for the
    /// next pass; earlier moves may make some candidates unnecessary.</summary>
    public IReadOnlySet<ulong> PendingPositions=>pendingPositions;
    // The append checkpoint is deliberately invalidated permanently by a
    // non-append snapshot or a connected-tree mutation. Detached script
    // allocations cannot affect the already connected parser nodes.
    // General parser moves, templates and script positions use full Sync.
    readonly long initialVersion;
    List<SnapshotRecord>? appendCheckpoint;
    Dictionary<ulong,int>? appendKinds;
    long appendEpoch;
    ulong journalRoot;
    bool appendAttempted,appendDisabled,journalReady;
    bool doctypeSeen;bool finished;bool disposed;
    // General delta-only reconciliation state (Stage 4 residual fix).
    // A retained mirror order index carries placement decisions across
    // checkpoints so each boundary reconciles only its delta. Rebuilt
    // after every full Sync and replayed with script mutations.
    ulong deltaRoot;
    bool deltaReady;
    int deltaMutationsSeen;
    readonly Dictionary<string,List<string>> deltaKids=[];
    readonly Dictionary<string,int> deltaIndex=[];
    readonly Dictionary<string,string> deltaParentOf=[];
    readonly Dictionary<string,ulong> deltaNativeByManaged=[];
    public StreamingImport(){Document=new BrowserDocument(initialImport:true);initialVersion=Document.Version;}
    /// <summary>Anchors general delta reconciliation after the initial
    /// document-only checkpoint. Builds the retained mirror order index;
    /// later boundaries use <see cref="TrySyncJournalDelta"/>.</summary>
    public void AnchorJournalDelta(ulong rootId)
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");
        deltaRoot=rootId;RebuildDeltaIndex();deltaReady=true;
    }
    void RebuildDeltaIndex()
    {
        deltaKids.Clear();deltaIndex.Clear();deltaParentOf.Clear();deltaNativeByManaged.Clear();
        var reverse=new Dictionary<string,ulong>(StringComparer.Ordinal);
        foreach(var kv in map)reverse[kv.Value.Id]=kv.Key;
        void AddKids(BrowserDocument.Node parent)
        {
            var kids=parent.Children.Select(n=>n.Id).ToList();
            deltaKids[parent.Id]=kids;
            for(int i=0;i<kids.Count;i++){deltaParentOf[kids[i]]=parent.Id;deltaIndex[kids[i]]=i;}
        }
        AddKids(Document.DocumentNode);
        var stack=new Stack<BrowserDocument.Node>(Document.TemplateContents.SelectMany(f=>f.Children));
        var seen=new HashSet<string>(StringComparer.Ordinal){Document.DocumentNode.Id};
        foreach(var f in Document.TemplateContents)seen.Add(f.Id);
        var queue=new Queue<BrowserDocument.Node>();
        queue.Enqueue(Document.DocumentNode);
        foreach(var f in Document.TemplateContents)queue.Enqueue(f);
        while(queue.Count!=0)
        {
            var parent=queue.Dequeue();
            foreach(var child in parent.Children)
            {
                if(seen.Add(child.Id))queue.Enqueue(child);
                var content=Document.TemplateContentOf(child);
                if(content is not null&&seen.Add(content.Id))queue.Enqueue(content);
            }
        }
        foreach(var parentId in seen.ToList())
        {
            var node=Document.GetById(parentId);
            if(node is null)continue;
            var kids=node.Children.Select(n=>n.Id).ToList();
            deltaKids[parentId]=kids;
            for(int i=0;i<kids.Count;i++){deltaParentOf[kids[i]]=parentId;deltaIndex[kids[i]]=i;}
        }
        foreach(var kv in reverse)deltaNativeByManaged[kv.Key]=kv.Value;
        deltaMutationsSeen=Document.Mutations.Count;
    }
    void ReplayDeltaScriptMutations(HashSet<string> touchedParents)
    {
        var mutations=Document.Mutations;
        for(int i=deltaMutationsSeen;i<mutations.Count;i++)
        {
            var m=mutations[i];
            if(m.Kind=="move")
            {
                if(m.OldParentId is not null)RemoveFromDeltaIndex(m.OldParentId,m.NodeId);
                if(m.NewParentId is not null){InsertIntoDeltaIndex(m.NewParentId,m.NodeId,m.NewIndex);touchedParents.Add(m.NewParentId);if(m.OldParentId is not null)touchedParents.Add(m.OldParentId);}
            }
            else if(m.Kind=="detach")
            {
                if(m.OldParentId is not null){RemoveFromDeltaIndex(m.OldParentId,m.NodeId);touchedParents.Add(m.OldParentId);}
            }
        }
        deltaMutationsSeen=mutations.Count;
    }
    void RemoveFromDeltaIndex(string parentId,string childId)
    {
        if(!deltaKids.TryGetValue(parentId,out var list))return;
        int at;
        if(!deltaIndex.TryGetValue(childId,out at)||!deltaParentOf.TryGetValue(childId,out var home)||home!=parentId)
        {
            at=list.IndexOf(childId);
            if(at<0)return;
        }
        list.RemoveAt(at);
        deltaParentOf.Remove(childId);deltaIndex.Remove(childId);
        for(int i=at;i<list.Count;i++)deltaIndex[list[i]]=i;
    }
    void InsertIntoDeltaIndex(string parentId,string childId,int? index)
    {
        if(!deltaKids.TryGetValue(parentId,out var list))deltaKids[parentId]=list=[];
        if(deltaParentOf.TryGetValue(childId,out var old)&&old!=parentId)RemoveFromDeltaIndex(old,childId);
        int at=index??list.Count;
        if(at<0)at=0;if(at>list.Count)at=list.Count;
        if(deltaParentOf.TryGetValue(childId,out var same)&&same==parentId)
        {
            int from=deltaIndex[childId];
            if(from==at||from+1==at&&at==list.Count)return;
        }
        if(deltaIndex.TryGetValue(childId,out var existing)&&deltaParentOf.TryGetValue(childId,out var home2)&&home2==parentId)
        {
            list.RemoveAt(existing);
            if(existing<at)at--;
            for(int i=existing;i<list.Count;i++)deltaIndex[list[i]]=i;
        }
        list.Insert(at,childId);
        for(int i=at;i<list.Count;i++){deltaIndex[list[i]]=i;deltaParentOf[list[i]]=parentId;}
    }
    public void SetCompatMode(int mode){ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");Document.CompatMode=mode switch{1=>HtmlCompatMode.Quirks,2=>HtmlCompatMode.LimitedQuirks,_=>HtmlCompatMode.NoQuirks};}
    /// <summary>Reconciles an append-only checkpoint incrementally when
    /// its complete snapshot proves that all earlier nodes and ordering
    /// remain intact. Any non-append case falls back to full Sync for the
    /// rest of the import. The final post-EOF Sync is always full.</summary>
    public void SyncCheckpoint(IReadOnlyList<SnapshotRecord> records)
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");
        if(appendDisabled){Sync(records);return;}
        if(!appendAttempted)
        {
            appendAttempted=true;
            bool eligible=Document.Version==initialVersion&&map.Count==0&&AppendTreeIsValid(records);
            Sync(records);
            if(eligible){appendDisabled=false;appendCheckpoint=records.Select(Freeze).ToList();appendKinds=records.ToDictionary(r=>r.Id,r=>r.Kind);appendEpoch=Document.LayoutEpoch;journalReady=records.Count==1;journalRoot=records[0].Id;}
            else appendDisabled=true;
            return;
        }
        var previous=appendCheckpoint;
        if(previous is null||appendKinds is null||Document.LayoutEpoch!=appendEpoch||!CanAppend(previous,records,appendKinds))
        {appendDisabled=true;appendCheckpoint=null;appendKinds=null;Sync(records);return;}
        var saved=Document.BankScriptTombstones;Document.BankScriptTombstones=false;
        try
        {
            // Full Sync materializes all new nodes before applying any
            // attributes, text changes or placements; retain that order.
            for(int i=previous.Count;i<records.Count;i++)
            {
                var r=records[i];
                if(r.Kind==5)continue;
                map[r.Id]=r.Kind switch{
                    1=>Document.CreateElement(r.Ns==1?r.Name.ToLowerInvariant():r.Name,r.Ns switch{1=>HtmlNamespace,2=>SvgNamespace,3=>MathMlNamespace,_=>null}),
                    3=>Document.CreateText(r.Text),4=>Document.CreateComment(r.Text),
                    _=>throw new InvalidOperationException("Invalid append checkpoint node.")};
            }
            for(int i=0;i<previous.Count;i++)
            {
                var r=records[i];
                if(r.Kind is 3 or 4&&r.Text!=previous[i].Text)Document.SetText(map[r.Id],r.Text);
            }
            for(int i=previous.Count;i<records.Count;i++)
            {
                var r=records[i];if(r.Kind==5){doctypeSeen=true;continue;}
                var node=map[r.Id];
                if(r.Kind==1)foreach(var (name,value) in r.Attrs)Document.SetAttribute(node,name,value);
                var parent=r.Parent==records[0].Id?Document.DocumentNode:map[r.Parent];
                Document.Insert(parent,node);parents[r.Id]=r.Parent;
            }
            for(int i=0;i<previous.Count;i++)
                if(previous[i].Text!=records[i].Text)previous[i]=previous[i] with {Text=records[i].Text};
            for(int i=previous.Count;i<records.Count;i++){previous.Add(Freeze(records[i]));appendKinds.Add(records[i].Id,records[i].Kind);}
            appendEpoch=Document.LayoutEpoch;
        }
        catch{appendDisabled=true;appendCheckpoint=null;appendKinds=null;throw;}
        finally{Document.BankScriptTombstones=saved;}
    }
    /// <summary>Apply a proven append-only journal delta. Returns false
    /// without changing the document if the checkpoint or delta is not
    /// eligible; the caller must then use the full snapshot path. Records
    /// must be in snapshot order, and text changes in prior snapshot order.</summary>
    public bool TrySyncJournalAppend(ulong rootId,IReadOnlyList<SnapshotRecord> added,IReadOnlyList<SnapshotRecord> textChanged)
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");
        if(!journalReady||appendDisabled||appendKinds is null||rootId!=journalRoot||Document.LayoutEpoch!=appendEpoch||pendingPositions.Count!=0)
        {journalReady=false;return false;}
        var newKinds=new Dictionary<ulong,int>();
        foreach(var r in added)
        {
            if(r.Kind is not (1 or 3 or 4 or 5)||appendKinds.ContainsKey(r.Id)||newKinds.ContainsKey(r.Id))
            {journalReady=false;return false;}
            if(!appendKinds.TryGetValue(r.Parent,out var parentKind)&&!newKinds.TryGetValue(r.Parent,out parentKind))
            {journalReady=false;return false;}
            if(parentKind is not (0 or 1)||r.Kind==1&&!StableAttributes(r))
            {journalReady=false;return false;}
            newKinds.Add(r.Id,r.Kind);
        }
        var textIds=new HashSet<ulong>();
        foreach(var r in textChanged)
        {
            if(r.Kind is not (3 or 4)||!textIds.Add(r.Id)||!appendKinds.TryGetValue(r.Id,out var kind)||kind!=r.Kind||
               !parents.TryGetValue(r.Id,out var parent)||parent!=r.Parent||!map.ContainsKey(r.Id))
            {journalReady=false;return false;}
        }
        var saved=Document.BankScriptTombstones;Document.BankScriptTombstones=false;
        try
        {
            foreach(var r in added)
            {
                if(r.Kind==5)continue;
                map[r.Id]=r.Kind switch{
                    1=>Document.CreateElement(r.Ns==1?r.Name.ToLowerInvariant():r.Name,r.Ns switch{1=>HtmlNamespace,2=>SvgNamespace,3=>MathMlNamespace,_=>null}),
                    3=>Document.CreateText(r.Text),4=>Document.CreateComment(r.Text),
                    _=>throw new InvalidOperationException("Invalid journal append node.")};
            }
            foreach(var r in textChanged)
            {
                var node=map[r.Id];if(node.Text!=r.Text)Document.SetText(node,r.Text);
            }
            foreach(var r in added)
            {
                if(r.Kind==5){doctypeSeen=true;continue;}
                var node=map[r.Id];
                if(r.Kind==1)foreach(var (name,value) in r.Attrs)Document.SetAttribute(node,name,value);
                var parent=r.Parent==journalRoot?Document.DocumentNode:map[r.Parent];
                Document.Insert(parent,node);parents[r.Id]=r.Parent;
            }
            foreach(var r in added)appendKinds.Add(r.Id,r.Kind);
            appendCheckpoint=null; // A later full-snapshot checkpoint must re-enter via Sync.
            appendEpoch=Document.LayoutEpoch;
            return true;
        }
        catch{journalReady=false;throw;}
        finally{Document.BankScriptTombstones=saved;}
    }

    /// <summary>Apply a proven per-parent append delta, including template
    /// contents, in the same ordinary-record and template passes as Sync.
    /// The method declines without document mutations if its invariants do
    /// not hold. General moves and script-owned changes still use Sync.</summary>
    public bool TrySyncJournalParentAppend(ulong rootId,IStreamingSnapshotView view,IReadOnlyList<SnapshotRecord> added,IReadOnlyList<SnapshotRecord> textChanged)
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");
        if(!journalReady||appendDisabled||appendKinds is null||rootId!=journalRoot||Document.LayoutEpoch!=appendEpoch||pendingPositions.Count!=0)
        {journalReady=false;return false;}
        // A script can mutate inert template contents without changing the
        // layout epoch. Until script mutations have their own worklist,
        // allow detached allocations only and decline every other journalled
        // script mutation, even when it seems unrelated.
        if(Document.Mutations.Any(m=>m.Kind!="create")){journalReady=false;return false;}
        var newKinds=new Dictionary<ulong,int>();
        foreach(var r in added)
        {
            if(r.Kind is not (1 or 2 or 3 or 4 or 5 or 11)||appendKinds.ContainsKey(r.Id)||newKinds.ContainsKey(r.Id))
            {journalReady=false;return false;}
            if(!appendKinds.TryGetValue(r.Parent,out var parentKind)&&!newKinds.TryGetValue(r.Parent,out parentKind))
            {journalReady=false;return false;}
            if((r.Kind==11?parentKind!=2:parentKind is not (0 or 1 or 11))||
               ((r.Kind is 1 or 2)&&!StableAttributes(r)))
            {journalReady=false;return false;}
            newKinds.Add(r.Id,r.Kind);
        }
        var textIds=new HashSet<ulong>();
        foreach(var r in textChanged)
        {
            if(r.Kind is not (3 or 4)||!textIds.Add(r.Id)||!appendKinds.TryGetValue(r.Id,out var kind)||kind!=r.Kind||
               !parents.TryGetValue(r.Id,out var parent)||parent!=r.Parent||!map.ContainsKey(r.Id))
            {journalReady=false;return false;}
        }
        int ParentKind(ulong id)=>appendKinds.TryGetValue(id,out var k)?k:newKinds[id];
        BrowserDocument.Node ParentFor(ulong id)
        {
            if(id==journalRoot)return Document.DocumentNode;
            if(ParentKind(id)==11)
            {
                if(!view.TryGetRecord(id,out var fragment)||fragment.Kind!=11||!map.TryGetValue(fragment.Parent,out var host))
                    throw new InvalidOperationException("Journal template content has no materialized host.");
                return Document.TemplateContentOf(host)??throw new InvalidOperationException("Template element has no contents fragment.");
            }
            return map[id];
        }
        // Simulate only new siblings before modifying the document. Old
        // siblings form a stable prefix for the proven per-parent append.
        var simulated=new Dictionary<ulong,(int Prefix,List<ulong> Added)>();
        bool Simulate(SnapshotRecord r)
        {
            if(!view.TryGetReconciliationIndex(r.Id,out var target))return false;
            if(!simulated.TryGetValue(r.Parent,out var state))
            {
                int prefix;
                if(newKinds.ContainsKey(r.Parent))prefix=0;
                else if(ParentKind(r.Parent)==11)
                {
                    if(!view.TryGetRecord(r.Parent,out var fragment)||fragment.Kind!=11)return false;
                    prefix=newKinds.ContainsKey(fragment.Parent)?0:ParentFor(r.Parent).ChildCount;
                }
                else prefix=ParentFor(r.Parent).ChildCount;
                state=(prefix,[]);simulated.Add(r.Parent,state);
            }
            int safe=Math.Min(target,state.Prefix+state.Added.Count);
            if(safe<state.Prefix)return false;
            state.Added.Insert(safe-state.Prefix,r.Id);
            return true;
        }
        var pending=new HashSet<ulong>();
        var ordered=new List<(SnapshotRecord Record,bool Added)>(added.Count+textChanged.Count);
        try
        {
            foreach(var r in added)if(r.Kind is 1 or 3 or 4)if(!Simulate(r)){journalReady=false;return false;}
            foreach(var r in added)if(r.Kind==2)if(!Simulate(r)){journalReady=false;return false;}
            foreach(var state in simulated.Values)
                for(int i=0;i<state.Added.Count;i++)
                {
                    if(!view.TryGetReconciliationIndex(state.Added[i],out var target)){journalReady=false;return false;}
                    int safe=Math.Min(target,state.Prefix+state.Added.Count-1);
                    if(state.Prefix+i!=safe)pending.Add(state.Added[i]);
                }
            int a=0,t=0;
            while(a<added.Count||t<textChanged.Count)
            {
                bool takeAdded=t==textChanged.Count||(a<added.Count&&view.CompareSnapshotOrder(added[a].Id,textChanged[t].Id)<0);
                ordered.Add(takeAdded?(added[a++],true):(textChanged[t++],false));
            }
        }
        catch(Exception ex) when(ex is InvalidOperationException or KeyNotFoundException)
        {journalReady=false;return false;}
        var saved=Document.BankScriptTombstones;Document.BankScriptTombstones=false;
        try
        {
            // Match Sync's all-node materialization before its ordinary pass.
            foreach(var r in added)
            {
                if(r.Kind is 5 or 11)continue;
                map[r.Id]=r.Kind switch{
                    1 or 2=>Document.CreateElement(r.Ns==1?r.Name.ToLowerInvariant():r.Name,r.Ns switch{1=>HtmlNamespace,2=>SvgNamespace,3=>MathMlNamespace,_=>null}),
                    3=>Document.CreateText(r.Text),4=>Document.CreateComment(r.Text),
                    _=>throw new InvalidOperationException("Invalid journal parent-append node.")};
            }
            var counts=new Dictionary<ulong,int>();
            int Count(ulong id)
            {
                if(!counts.TryGetValue(id,out var count))counts[id]=count=simulated[id].Prefix;
                return count;
            }
            void Place(SnapshotRecord r)
            {
                if(!view.TryGetReconciliationIndex(r.Id,out var target))throw new InvalidOperationException("Journal target disappeared.");
                int safe=Math.Min(target,Count(r.Parent));
                Document.Insert(ParentFor(r.Parent),map[r.Id],safe);
                counts[r.Parent]++;parents[r.Id]=r.Parent;
            }
            foreach(var entry in ordered)
            {
                if(!entry.Added)
                {
                    var r=entry.Record;var node=map[r.Id];if(node.Text!=r.Text)Document.SetText(node,r.Text);continue;
                }
                var item=entry.Record;
                if(item.Kind==5){doctypeSeen=true;continue;}
                if(item.Kind==11)continue;
                var created=map[item.Id];
                if(item.Kind is 1 or 2)foreach(var (name,value) in item.Attrs)Document.SetAttribute(created,name,value);
                if(item.Kind!=2)Place(item);
            }
            foreach(var r in added)if(r.Kind==2)Place(r);
            foreach(var r in added)appendKinds.Add(r.Id,r.Kind);
            pendingPositions.Clear();pendingPositions.UnionWith(pending);
            appendCheckpoint=null;appendEpoch=Document.LayoutEpoch;
            return true;
        }
        catch{journalReady=false;throw;}
        finally{Document.BankScriptTombstones=saved;}
    }
    /// <summary>General delta-only reconciliation using the retained native
    /// shadow and mirror order index. Processes dirty, pending and displaced
    /// siblings in snapshot preorder with the same two passes, clamping,
    /// transient skips and script-ownership rules as full Sync. Returns false
    /// without mutating the document when the proof does not hold.</summary>
    public bool TrySyncJournalDelta(ulong rootId,IStreamingSnapshotView view,IReadOnlySet<ulong> dirtyNative)
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");
        if(!deltaReady||rootId!=deltaRoot)return false;
        var touchedManaged=new HashSet<string>(StringComparer.Ordinal);
        try{ReplayDeltaScriptMutations(touchedManaged);}catch{deltaReady=false;return false;}
        var touchedNative=new HashSet<ulong>();
        foreach(var p in touchedManaged){if(deltaNativeByManaged.TryGetValue(p,out var n))touchedNative.Add(n);}
        HashSet<ulong> pendingCopy;
        try
        {
            pendingCopy=new HashSet<ulong>(pendingPositions);
            var newIds=new List<ulong>();
            var orphanCandidates=new List<ulong>();
            var attrWork=new SortedSet<ulong>(Comparer<ulong>.Create((a,b)=>view.CompareSnapshotOrder(a,b)));
            var newSet=new HashSet<ulong>();
            foreach(var id in dirtyNative)
            {
                if(view.TryGetRecord(id,out var rec))
                {
                    if(map.ContainsKey(id))
                    {
                        if(rec.Kind is 1 or 2 or 3 or 4)attrWork.Add(id);
                        else if(rec.Kind==5)doctypeSeen=true;
                    }
                    else
                    {
                        if(rec.Kind is 1 or 2 or 3 or 4){newIds.Add(id);newSet.Add(id);}
                        else if(rec.Kind==5)doctypeSeen=true;
                    }
                }
                else if(map.ContainsKey(id))orphanCandidates.Add(id);
            }
            foreach(var pid in pendingCopy)
            {
                if(map.ContainsKey(pid)&&view.TryGetRecord(pid,out var prec)&&prec.Kind is 1 or 2 or 3 or 4)attrWork.Add(pid);
            }
            newIds.Sort((a,b)=>view.CompareSnapshotOrder(a,b));
            foreach(var nid in newIds)attrWork.Add(nid);
            var newRecords=new Dictionary<ulong,SnapshotRecord>();
            foreach(var id in newIds){view.TryGetRecord(id,out var r);newRecords[id]=r;}
            foreach(var id in newIds)
            {
                var r=newRecords[id];
                if(r.Parent==rootId)continue;
                if(!view.TryGetRecord(r.Parent,out var pr))return false;
                if(pr.Kind==11)
                {
                    if(!view.TryGetRecord(pr.Parent,out var host)||host.Kind!=2)return false;
                    if(!map.ContainsKey(host.Id)&&!newSet.Contains(host.Id))return false;
                }
                else if(r.Parent!=rootId&&!map.ContainsKey(r.Parent)&&!newSet.Contains(r.Parent))return false;
            }
            var saved=Document.BankScriptTombstones;Document.BankScriptTombstones=false;
            try
            {
                foreach(var id in newIds)
                {
                    var r=newRecords[id];
                    map[id]=r.Kind switch{
                        1 or 2=>Document.CreateElement(r.Ns==1?r.Name.ToLowerInvariant():r.Name,r.Ns switch{1=>HtmlNamespace,2=>SvgNamespace,3=>MathMlNamespace,_=>null}),
                        3=>Document.CreateText(r.Text),4=>Document.CreateComment(r.Text),
                        _=>throw new InvalidOperationException("Invalid journal delta node.")};
                    deltaNativeByManaged[map[id].Id]=id;
                }
                BrowserDocument.Node ParentForManaged(ulong snapshotParent)
                {
                    if(snapshotParent==rootId)return Document.DocumentNode;
                    if(!view.TryGetRecord(snapshotParent,out var p))throw new InvalidOperationException("Journal delta parent is missing.");
                    if(p.Kind==11)
                    {
                        if(!view.TryGetRecord(p.Parent,out var host)||!map.TryGetValue(host.Id,out var hostNode))throw new InvalidOperationException("Journal template content has no materialized host.");
                        return Document.TemplateContentOf(hostNode)??throw new InvalidOperationException("Template element has no contents fragment.");
                    }
                    return map[snapshotParent];
                }
                string ManagedParentOf(ulong snapshotParent)
                {
                    if(snapshotParent==rootId)return Document.DocumentNode.Id;
                    if(!view.TryGetRecord(snapshotParent,out var p))throw new InvalidOperationException("Journal delta parent is missing.");
                    if(p.Kind==11)
                    {
                        if(!view.TryGetRecord(p.Parent,out var host)||!map.TryGetValue(host.Id,out var hostNode))throw new InvalidOperationException("Journal template content has no materialized host.");
                        return (Document.TemplateContentOf(hostNode)??throw new InvalidOperationException("Template element has no contents fragment.")).Id;
                    }
                    return map[snapshotParent].Id;
                }
                bool ScriptOwned(BrowserDocument.Node node,string detail)=>Document.ImportScriptOwned.Contains((node.Id,detail));
                var processed=new HashSet<ulong>();
                var addedPending=new HashSet<ulong>();
                var templateQueue=new SortedSet<ulong>(Comparer<ulong>.Create((a,b)=>view.CompareSnapshotOrder(a,b)));
                foreach(var id in attrWork)if(view.TryGetRecord(id,out var rr)&&rr.Kind==2)templateQueue.Add(id);
                void NoteTouched(ulong nativeParent)
                {
                    try{touchedNative.Add(nativeParent);touchedManaged.Add(ManagedParentOf(nativeParent));}catch{}
                }
                void EnqueueDisplaced(string parentManaged,ulong parentNative,int from,int to,string excludeManaged)
                {
                    if(!deltaKids.TryGetValue(parentManaged,out var list))return;
                    int lo=Math.Min(from,to),hi=Math.Max(from,to);
                    for(int i=lo;i<=hi&&i<list.Count;i++)
                    {
                        var mid=list[i];
                        if(mid==excludeManaged)continue;
                        if(!deltaNativeByManaged.TryGetValue(mid,out var nid))continue;
                        if(!map.ContainsKey(nid)||!view.TryGetRecord(nid,out var nr)||nr.Kind is not (1 or 3 or 4))continue;
                        if(processed.Contains(nid))
                        {
                            if(view.TryGetReconciliationIndex(nid,out var at2))
                            {
                                int have2=deltaParentOf.TryGetValue(mid,out var hp)&&hp==parentManaged?deltaIndex[mid]:-1;
                                int room2=list.Count-(have2>=0?1:0);
                                int safe2=Math.Min(at2,room2);
                                if(have2!=safe2)
                                {
                                    if(map.TryGetValue(nid,out var nn)&&!ScriptOwned(nn,"#position"))addedPending.Add(nid);
                                }
                            }
                            continue;
                        }
                        attrWork.Add(nid);
                    }
                }
                void PlaceOrdinary(ulong id)
                {
                    if(!view.TryGetRecord(id,out var r))return;
                    if(!map.TryGetValue(id,out var node))return;
                    if(r.Kind is 1 or 2)
                    {
                        var want=r.Attrs.ToDictionary(a=>a.Name,a=>a.Value,StringComparer.Ordinal);
                        foreach(var existing in node.Attributes.Select(a=>a.Key).ToList())if(!want.ContainsKey(existing)&&!ScriptOwned(node,existing))Document.RemoveAttribute(node,existing);
                        foreach(var (name,value) in r.Attrs)if(!ScriptOwned(node,name))Document.SetAttribute(node,name,value);
                    }
                    else if(r.Kind is 3 or 4){if(node.Text!=r.Text&&!ScriptOwned(node,"#text"))Document.SetText(node,r.Text);}
                    if(r.Kind==2)return;
                    if(!view.TryGetReconciliationIndex(id,out _))return;
                    var parentManaged=ManagedParentOf(r.Parent);
                    var parentNode=ParentForManaged(r.Parent);
                    NoteTouched(r.Parent);
                    int have=deltaParentOf.TryGetValue(node.Id,out var hp)&&hp==parentManaged?deltaIndex[node.Id]:-1;
                    if(!deltaKids.TryGetValue(parentManaged,out var list))deltaKids[parentManaged]=list=[];
                    view.TryGetReconciliationIndex(id,out var at);
                    int room=list.Count-(have>=0?1:0);
                    int safe=Math.Min(at,room);
                    if(have!=safe&&!ScriptOwned(node,"#position"))
                    {
                        int oldCount=list.Count;
                        Document.Insert(parentNode,node,safe);
                        if(have>=0)
                        {
                            list.RemoveAt(have);
                            if(have<safe)safe--;
                            list.Insert(safe,node.Id);
                            for(int i=Math.Min(have,safe);i<list.Count;i++){deltaIndex[list[i]]=i;deltaParentOf[list[i]]=parentManaged;}
                            EnqueueDisplaced(parentManaged,r.Parent,have,safe,node.Id);
                        }
                        else
                        {
                            list.Insert(safe,node.Id);
                            for(int i=safe;i<list.Count;i++){deltaIndex[list[i]]=i;deltaParentOf[list[i]]=parentManaged;}
                            EnqueueDisplaced(parentManaged,r.Parent,safe,list.Count-1,node.Id);
                        }
                    }
                    else if(have<0)
                    {
                        // Node is not yet in the retained index (freshly materialized
                        // or re-anchored): record its position without moving it when
                        // it already sits at the expected slot.
                        if(safe>=0&&safe<=list.Count)
                        {
                            list.Insert(safe,node.Id);
                            for(int i=safe;i<list.Count;i++){deltaIndex[list[i]]=i;deltaParentOf[list[i]]=parentManaged;}
                        }
                    }
                    parents[id]=r.Parent;
                }
                var orderedAttr=attrWork.ToList();
                foreach(var id in orderedAttr)
                {
                    if(processed.Contains(id))continue;
                    if(!view.TryGetRecord(id,out var rr))continue;
                    if(rr.Kind==2)
                    {
                        if(map.TryGetValue(id,out var tn))
                        {
                            var want=rr.Attrs.ToDictionary(a=>a.Name,a=>a.Value,StringComparer.Ordinal);
                            foreach(var existing in tn.Attributes.Select(a=>a.Key).ToList())if(!want.ContainsKey(existing)&&!ScriptOwned(tn,existing))Document.RemoveAttribute(tn,existing);
                            foreach(var (name,value) in rr.Attrs)if(!ScriptOwned(tn,name))Document.SetAttribute(tn,name,value);
                        }
                        processed.Add(id);
                        continue;
                    }
                    PlaceOrdinary(id);
                    processed.Add(id);
                    while(true)
                    {
                        ulong? next=null;
                        foreach(var cand in attrWork)if(!processed.Contains(cand))
                        {
                            if(!view.TryGetRecord(cand,out var cr)||cr.Kind==2)continue;
                            next=cand;break;
                        }
                        if(next is null)break;
                        PlaceOrdinary(next.Value);
                        processed.Add(next.Value);
                    }
                }
                var orderedTemplates=templateQueue.ToList();
                var processedTemplates=new HashSet<ulong>();
                foreach(var id in orderedTemplates)
                {
                    if(processedTemplates.Contains(id))continue;
                    if(!view.TryGetRecord(id,out var r)||r.Kind!=2||!map.TryGetValue(id,out var node))continue;
                    if(!view.TryGetReconciliationIndex(id,out _))continue;
                    var parentManaged=ManagedParentOf(r.Parent);
                    var parentNode=ParentForManaged(r.Parent);
                    NoteTouched(r.Parent);
                    int have=deltaParentOf.TryGetValue(node.Id,out var hp)&&hp==parentManaged?deltaIndex[node.Id]:-1;
                    if(!deltaKids.TryGetValue(parentManaged,out var list))deltaKids[parentManaged]=list=[];
                    view.TryGetReconciliationIndex(id,out var at);
                    int room=list.Count-(have>=0?1:0);
                    int safe=Math.Min(at,room);
                    if(have!=safe&&!ScriptOwned(node,"#position"))
                    {
                        Document.Insert(parentNode,node,safe);
                        if(have>=0){list.RemoveAt(have);if(have<safe)safe--;list.Insert(safe,node.Id);for(int i=Math.Min(have,safe);i<list.Count;i++){deltaIndex[list[i]]=i;deltaParentOf[list[i]]=parentManaged;}}
                        else{list.Insert(safe,node.Id);for(int i=safe;i<list.Count;i++){deltaIndex[list[i]]=i;deltaParentOf[list[i]]=parentManaged;}}
                    }
                    else if(have<0&&safe>=0&&safe<=list.Count)
                    {
                        list.Insert(safe,node.Id);
                        for(int i=safe;i<list.Count;i++){deltaIndex[list[i]]=i;deltaParentOf[list[i]]=parentManaged;}
                    }
                    parents[id]=r.Parent;
                    processedTemplates.Add(id);
                }
                var orphanSet=new HashSet<ulong>(orphanCandidates);
                var queue2=new Queue<ulong>(orphanCandidates);
                while(queue2.Count!=0)
                {
                    var cur=queue2.Dequeue();
                    if(!map.TryGetValue(cur,out var mn))continue;
                    if(!deltaKids.TryGetValue(mn.Id,out var cl))continue;
                    foreach(var mid in cl.ToList())
                    {
                        if(deltaNativeByManaged.TryGetValue(mid,out var nid)&&map.ContainsKey(nid)&&orphanSet.Add(nid))queue2.Enqueue(nid);
                    }
                }
                var topLevel=new List<ulong>();
                foreach(var id in orphanSet)
                {
                    if(parents.TryGetValue(id,out var p)&&orphanSet.Contains(p))continue;
                    topLevel.Add(id);
                }
                topLevel.Sort((a,b)=>a.CompareTo(b));
                foreach(var id in topLevel)
                {
                    if(!map.TryGetValue(id,out var node))continue;
                    if(!parents.TryGetValue(id,out var p))continue;
                    try
                    {
                        BrowserDocument.Node parentNode=p==rootId?Document.DocumentNode:map[p];
                        Document.Remove(parentNode,node);
                        if(deltaParentOf.TryGetValue(node.Id,out var hp)&&deltaKids.TryGetValue(hp,out var list))
                        {
                            int at=list.IndexOf(node.Id);
                            if(at>=0){list.RemoveAt(at);for(int i=at;i<list.Count;i++)deltaIndex[list[i]]=i;}
                            deltaParentOf.Remove(node.Id);deltaIndex.Remove(node.Id);
                        }
                    }
                    catch(InvalidOperationException){}
                    map.Remove(id);parents.Remove(id);deltaNativeByManaged.Remove(node.Id);
                    pendingCopy.Remove(id);addedPending.Remove(id);
                }
                foreach(var id in orphanSet){map.Remove(id);parents.Remove(id);pendingCopy.Remove(id);addedPending.Remove(id);}
                foreach(var id in processed)
                {
                    if(!map.ContainsKey(id))continue;
                    if(!view.TryGetRecord(id,out var rr))continue;
                    if(rr.Kind==2)continue;
                    if(!view.TryGetReconciliationIndex(id,out var at))continue;
                    try
                    {
                        var pm=ManagedParentOf(rr.Parent);
                        if(!deltaKids.TryGetValue(pm,out var list))continue;
                        int have=deltaParentOf.TryGetValue(map[id].Id,out var hp)&&hp==pm?deltaIndex[map[id].Id]:-1;
                        int room=list.Count-(have>=0?1:0);
                        int safe=Math.Min(at,room);
                        if(have==safe)pendingCopy.Remove(id);
                    }
                    catch{}
                }
                foreach(var id in processedTemplates)pendingCopy.Remove(id);
                pendingPositions.Clear();
                foreach(var id in pendingCopy)if(map.ContainsKey(id)&&view.TryGetRecord(id,out _))pendingPositions.Add(id);
                foreach(var id in addedPending)if(map.ContainsKey(id))pendingPositions.Add(id);
                appendCheckpoint=null;appendEpoch=Document.LayoutEpoch;deltaMutationsSeen=Document.Mutations.Count;
                return true;
            }
            catch{deltaReady=false;throw;}
            finally{Document.BankScriptTombstones=saved;}
        }
        catch(Exception ex) when(ex is InvalidOperationException or KeyNotFoundException){return false;}
    }
    static SnapshotRecord Freeze(SnapshotRecord record)=>record with {Attrs=record.Attrs.ToArray()};
    static bool StableAttributes(SnapshotRecord record)
    {
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var (name,_) in record.Attrs)
        {
            // HTML and null-namespace attributes are ASCII-lowercased by
            // BrowserDocument. Noncanonical names can make full Sync
            // remove and re-add an unchanged attribute at every boundary.
            if(record.Ns is not (2 or 3)&&name.Any(c=>c is >= 'A' and <= 'Z'))return false;
            if(!names.Add(name))return false;
        }
        return true;
    }
    static bool AppendTreeIsValid(IReadOnlyList<SnapshotRecord> records)
    {
        if(records.Count==0||records[0].Kind!=0||records[0].Parent!=0)return false;
        var kinds=new Dictionary<ulong,int>{{records[0].Id,0}};
        for(int i=1;i<records.Count;i++)
        {
            var r=records[i];
            if(r.Kind is not (1 or 3 or 4 or 5)||!kinds.TryGetValue(r.Parent,out var parentKind)||parentKind is not (0 or 1)||!kinds.TryAdd(r.Id,r.Kind))return false;
            if(r.Kind==1&&!StableAttributes(r))return false;
        }
        return true;
    }
    static bool CanAppend(IReadOnlyList<SnapshotRecord> previous,IReadOnlyList<SnapshotRecord> records,IReadOnlyDictionary<ulong,int> knownKinds)
    {
        if(records.Count<previous.Count)return false;
        for(int i=0;i<previous.Count;i++)
        {
            var a=previous[i];var b=records[i];
            if(a.Id!=b.Id||a.Parent!=b.Parent||a.Kind!=b.Kind||a.Name!=b.Name||a.Ns!=b.Ns||
               (a.Kind is not (3 or 4)&&a.Text!=b.Text)||a.Attrs.Count!=b.Attrs.Count)return false;
            for(int j=0;j<a.Attrs.Count;j++)if(a.Attrs[j]!=b.Attrs[j])return false;
        }
        // Earlier ancestry and uniqueness were checked at the preceding
        // checkpoint; validate only the newly appended records.
        var added=new Dictionary<ulong,int>();
        for(int i=previous.Count;i<records.Count;i++)
        {
            var r=records[i];
            if(r.Kind is not (1 or 3 or 4 or 5)||knownKinds.ContainsKey(r.Id)||added.ContainsKey(r.Id))return false;
            if(!knownKinds.TryGetValue(r.Parent,out var parentKind)&&!added.TryGetValue(r.Parent,out parentKind))return false;
            if(parentKind is not (0 or 1))return false;
            if(r.Kind==1&&!StableAttributes(r))return false;
            added.Add(r.Id,r.Kind);
        }
        return true;
    }
    public void Sync(IEnumerable<SnapshotRecord> records)
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(finished)throw new InvalidOperationException("Import already finished.");
        appendDisabled=true;appendCheckpoint=null;appendKinds=null;journalReady=false;
        bool rebuildDelta=deltaReady;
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
        // A two-pass sync can leave an earlier record displaced by a later
        // template placement, even when the native snapshot is unchanged.
        // Re-read the actual post-orphan mirror order and retain candidates
        // for a further pass. Earlier moves may make some candidates moot.
        pendingPositions.Clear();mirrorMemo.Clear();shadowHome.Clear();
        foreach(var r in records)
        {
            if(r.Kind is 0 or 5 or 11)continue;
            var node=map[r.Id];var parent=ParentFor(r.Parent);
            var expected=ExpectedOrder(r.Parent);
            if(!expected.At.TryGetValue(r.Id,out var at))continue;
            var mirror=MirrorOrder(parent);
            int have=mirror.At.TryGetValue(node.Id,out var h)?h:-1;
            int room=mirror.Ids.Count-(have>=0?1:0);
            int safe=at>room?room:at;
            if(have!=safe&&!ScriptOwned(node,"#position"))pendingPositions.Add(r.Id);
        }
        if(rebuildDelta)RebuildDeltaIndex();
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
    public void Dispose(){disposed=true;map.Clear();parents.Clear();pendingPositions.Clear();}
}
/// <summary>Publishes a newly imported document only after the entire import succeeds.</summary>
public sealed class BrowserDocumentSlot
{
    public BrowserDocument? Current {get;private set;}
    public HtmlImportResult Load(IHtmlByteParser parser,ReadOnlyMemory<byte> bytes,string? encodingOverride=null)
    {var result=HtmlImport.Parse(parser,bytes,encodingOverride);Current=result.Document;return result;}
}
