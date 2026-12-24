using Nct.Layout.Tree;

namespace Nct.Layout.Browser;

public enum BrowserNodeKind { Document, Element, Text, Comment }
public sealed record BrowserMutation(string Kind, string NodeId, string? OldParentId, int? OldIndex, string? NewParentId, int? NewIndex, long Version, long? TreeVersion, string? Attribute = null, string? OldValue = null);

/// <summary>A minimal managed document facade, not a complete web DOM.</summary>
public sealed class BrowserDocument
{
    private sealed class Data(BrowserNodeKind kind,string? name,string? ns,string text)
    {
        public BrowserNodeKind Kind=kind; public string? Name=name; public string? Namespace=ns; public string Text=text;
        // Serialization must preserve attribute insertion order; this dictionary is not that contract.
        public readonly Dictionary<string,string> Attributes=new(StringComparer.Ordinal);
    }
    public sealed class Node
    {
        internal readonly BrowserDocument owner; internal readonly string id;
        internal Node(BrowserDocument owner,string id){this.owner=owner;this.id=id;}
        public string Id=>id;
        public BrowserNodeKind Kind=>owner.Get(this).Value.Kind;
        public string? Name=>owner.Get(this).Value.Name;
        public string? Namespace=>owner.Get(this).Value.Namespace;
        public string Text=>owner.Get(this).Value.Text;
        public Node? Parent { get { var p=owner.Get(this).Parent;return p is null?null:owner.Wrap(p.Id); } }
        public IReadOnlyList<Node> Children=>owner.Get(this).Children.Select(n=>owner.Wrap(n.Id)).ToArray();
        /// <summary>Number of direct children without materializing a wrapper array.</summary>
        public int ChildCount=>owner.Get(this).Children.Count;
        public bool IsConnected=>owner.IsConnected(this);
        public string? GetAttribute(string name){var data=owner.Get(this).Value;return data.Attributes.TryGetValue(NormalizeAttribute(data,name),out var value)?value:owner.FindNsValueByQualifiedName(data,NormalizeAttribute(data,name));}
        // Snapshot for serialization (innerHTML). Order is the dictionary's, not a document-order contract.
        public IReadOnlyList<KeyValuePair<string,string>> Attributes=>owner.Get(this).Value.Attributes.Where(kv=>!kv.Key.StartsWith("\u0001",StringComparison.Ordinal)).ToArray();
    }
    private readonly TreeDocument<Data> tree=new();
    private readonly Dictionary<string,Node> wrappers=new(StringComparer.Ordinal);
    // Shadow roots (slice 109): host id -> shadow root id, and the
    // reverse. A shadow root is an Element node named "#shadow-root"
    // that lives in the same store but is NEVER a child of its host
    // (nor of any light-tree node), so Descendants(documentNode) and
    // every query built on it never reach shadow content.
    private readonly Dictionary<string,string> shadowByHost=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> hostByShadow=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> templateByHost=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> hostByTemplate=new(StringComparer.Ordinal);
    private readonly List<BrowserMutation> mutations=[];
    private long nextId;
    private bool importing;
    // Stage 4 Step 4: script-ownership tombstones. While the initial
    // import is in flight, boundary scripts mutate the mirror between
    // native-to-mirror syncs; the next sync must not revert those
    // mutations to the snapshot's older values. Banked per touched
    // node and detail (attribute name, "#text", or "#position");
    // StreamingImport.Sync consults them and leaves tombstoned
    // state alone. Entries live for the import; post-import syncs
    // never run, so they need no clearing.
    internal HashSet<(string NodeId, string Detail)> ImportScriptOwned { get; } = new();
    // Sync's own reconciliation must not bank tombstones for the
    // operations it performs; it clears this flag for its body.
    // Defaults to false so plain transactional loads stay silent
    // (Mutations empty, journal base pinned); the streaming script
    // pass sets it only around boundary-script evaluation, through
    // BankScriptMutations below (the flag stays internal).
    internal bool BankScriptTombstones { get; set; }
    // Stage 4 Step 4: banks script-ownership tombstones for mirror
    // mutations made while the scope lives (a boundary script at
    // the parser frontier). Parser and sync operations must not run
    // inside: they stay silent and unbanked. Nests; restores on
    // dispose, so nested document.write evaluation composes.
    public IDisposable BankScriptMutations() => new ScriptBanking(this, BankScriptTombstones);
    sealed class ScriptBanking : IDisposable
    {
        readonly BrowserDocument document;
        readonly bool saved;
        bool disposed;
        public ScriptBanking(BrowserDocument document, bool saved) { this.document = document; this.saved = saved; document.BankScriptTombstones = true; }
        public void Dispose() { if (!disposed) { disposed = true; document.BankScriptTombstones = saved; } }
    }
    public long JournalBaseVersion {get;private set;}
    public long JournalBaseStructuralVersion {get;private set;}
    public long Version {get;private set;}
    /// <summary>Bumps on every Record no subscriber observes (parser
    /// imports and sync internals stay silent by design). The
    /// tracked-invalidation cascade snapshots it alongside Version: a
    /// move it cannot see in the marks forces a full pass, because
    /// silent structure changes are indescribable to the dirty set.</summary>
    public long SilentVersion {get;private set;}
    /// <summary>Revision of the document tree and connected shadow trees used by layout.</summary>
    public long LayoutEpoch {get;private set;}
    // Counts all forest mutations, including creation of detached nodes.
    public long StructuralVersion=>tree.Version;
    public IReadOnlyList<BrowserMutation> Mutations=>mutations.AsReadOnly();
    public Node DocumentNode {get;}
    /// <summary>The document's compatibility mode, recorded by
    /// HtmlImport from the parser's doctype determination (a document
    /// built by hand is no-quirks). Read by the cascade's quirks-mode
    /// rules and surfaced to script as document.compatMode.</summary>
    public HtmlCompatMode CompatMode {get;internal set;}=HtmlCompatMode.NoQuirks;
    public BrowserDocument():this(false){}
    internal BrowserDocument(bool initialImport){importing=initialImport;var n=tree.Add(NewId(),new(BrowserNodeKind.Document,null,null,""));DocumentNode=Wrap(n.Id);Record("create",n.Id,null,null,null,null,true);}
    internal void FinishInitialImport(){if(!importing)throw new InvalidOperationException("No initial import in progress.");JournalBaseVersion=Version;JournalBaseStructuralVersion=StructuralVersion;importing=false;}
    private string NewId() => checked(++nextId).ToString(System.Globalization.CultureInfo.InvariantCulture);
    private Node Wrap(string id){if(!wrappers.TryGetValue(id,out var node))wrappers.Add(id,node=new Node(this,id));return node;}

    // Sibling positions for the structural pseudo-classes
    // (:first-child, :nth-of-type, ...), computed from the tree
    // store directly: one pass over a parent's children fills the
    // positions of every element child, and the result is cached
    // until the tree's structural version moves. Selector matching
    // asks for a position per candidate element; computing it from
    // Node.Children instead re-materialized the parent's whole
    // child list (a wrapper dictionary lookup per child plus a
    // fresh array) on every single ask, which made the cascade's
    // matched-set pass scale as elements x siblings -- the WHATWG
    // HTML spec page (342k elements, a 20,726-child body) held the
    // pre-script layout checkpoint in the cascade for hundreds of
    // CPU-seconds (front-info capture diagnosis, 2026-12-06).
    // Positions depend only on tree structure, so
    // StructuralVersion is the exact invalidation key: attribute
    // and text changes cannot move a position.
    private long siblingPositionVersion=-1;
    private readonly Dictionary<string,(int Index,int Count,int TypeIndex,int TypeCount)> siblingPositions=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string[]> elementSiblingsByParent=new(StringComparer.Ordinal);

    /// <summary>The 1-based position of a node among its element
    /// siblings, with the element sibling count -- or, with
    /// ofType, among its same-name element siblings, with that
    /// count: the values the structural pseudo-classes test.
    /// Semantics mirror the per-call computation this replaces: a
    /// node with no parent is (1, 1), and a node that is not an
    /// element child of its parent reports index 1 against the
    /// counted siblings.</summary>
    internal (int Index,int Count) SiblingPositionOf(Node node,bool ofType)
    {
        if(siblingPositionVersion!=StructuralVersion){siblingPositions.Clear();elementSiblingsByParent.Clear();siblingPositionVersion=StructuralVersion;}
        if(siblingPositions.TryGetValue(node.id,out var cached))return ofType?(cached.TypeIndex,cached.TypeCount):(cached.Index,cached.Count);
        var entry=Get(node);
        var parent=entry.Parent;
        if(parent is null)return(1,1);
        var (count,typeCounts)=FillSiblingData(parent);
        if(siblingPositions.TryGetValue(node.id,out var filled))return ofType?(filled.TypeIndex,filled.TypeCount):(filled.Index,filled.Count);
        var selfCount=ofType?(typeCounts.TryGetValue((entry.Value.Name,entry.Value.Namespace),out var sc)?sc:0):count;
        return(1,Math.Max(selfCount,1));
    }
    /// <summary>One pass over a parent's tree children filling
    /// the sibling position cache and the element-sibling id list
    /// for every element child; returns the counts the position
    /// fallback reads. Reads the tree store's child data directly
    /// (no facade materialization).</summary>
    private (int Count,Dictionary<(string? Name,string? Namespace),int> TypeCounts) FillSiblingData(TreeDocument<Data>.Node parent)
    {
        int count=0;
        var typeCounts=new Dictionary<(string? Name,string? Namespace),int>();
        var elementChildren=new List<(string Id,string? Name,string? Namespace)>();
        foreach(var child in parent.Children)
        {
            var data=child.Value;
            if(data.Kind!=BrowserNodeKind.Element)continue;
            count++;
            var key=(data.Name,data.Namespace);
            typeCounts[key]=typeCounts.TryGetValue(key,out var tc)?tc+1:1;
            elementChildren.Add((child.Id,data.Name,data.Namespace));
        }
        var runningTypes=new Dictionary<(string? Name,string? Namespace),int>();
        int index=0;
        var ids=new string[elementChildren.Count];
        foreach(var (childId,name,ns) in elementChildren)
        {
            index++;
            var key=(name,ns);
            var typeIndex=(runningTypes.TryGetValue(key,out var rt)?rt:0)+1;
            runningTypes[key]=typeIndex;
            siblingPositions[childId]=(index,count,typeIndex,typeCounts[key]);
            ids[index-1]=childId;
        }
        elementSiblingsByParent[parent.Id]=ids;
        return (count,typeCounts);
    }

    /// <summary>The node's element siblings (ids in document
    /// order) and the node's own 0-based place among them, or null
    /// when the node has no parent or is not an element child of
    /// it. Selector matching's sibling combinators walk this list:
    /// the facade Children array they used before is materialized
    /// fresh on every call -- every child wrapped through the
    /// registry -- so an A + B rule cost O(parent child count) of
    /// wrapper lookups per candidate before testing a single
    /// sibling (on the WHATWG spec document, whose body has
    /// 20,726 children, single sibling-combinator rules cost over
    /// ten seconds of the cascade; front-info capture diagnosis,
    /// 2026-12-06). Shares the structural-version-keyed fill with
    /// SiblingPositionOf.</summary>
    internal (string[] Siblings,int Index)? ElementSiblingContext(Node node)
    {
        if(siblingPositionVersion!=StructuralVersion){siblingPositions.Clear();elementSiblingsByParent.Clear();siblingPositionVersion=StructuralVersion;}
        var entry=Get(node);
        var parent=entry.Parent;
        if(parent is null)return null;
        if(!elementSiblingsByParent.TryGetValue(parent.Id,out var siblings))
        {
            FillSiblingData(parent);
            siblings=elementSiblingsByParent[parent.Id];
        }
        if(!siblingPositions.TryGetValue(node.id,out var position))return null;
        return (siblings,position.Index-1);
    }

    /// <summary>The node with this internal id, or null when the
    /// id is not a live node of this document. O(1) through the
    /// tree store: the alternative -- a Descendants scan per
    /// lookup -- is what the host's control-metrics provider used
    /// before, which made box generation on the WHATWG spec
    /// document (1,207 form controls) pay a full 730k-node walk
    /// per control (front-info capture diagnosis, 2026-12-06).</summary>
    public Node? FindNodeById(string id)
    {
        if(!tree.TryGet(id,out var entry)||entry is null)return null;
        return Wrap(id);
    }

    private TreeDocument<Data>.Node Get(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if(!ReferenceEquals(node.owner,this)||!tree.TryGet(node.id,out var entry)||entry is null)throw new ArgumentException("Node is not active in this document.");return entry;
    }
    /// <summary>Raised synchronously for each recorded mutation
    /// (never during the initial import), after the tree change is
    /// in place — a subscriber sees post-mutation siblings, and the
    /// entry carries the attribute name and pre-change value for
    /// attribute/text changes. This is the seam MutationObserver
    /// (in the browser's bindings) is built on.</summary>
    public event Action<BrowserMutation>? Mutated;
    private bool AffectsLayout(string? id)
    {
        if(id is null||!tree.TryGet(id,out var node)||node is null)return false;
        while(true)
        {
            while(node.Parent is not null)node=node.Parent;
            if(node.Id==DocumentNode.Id)return true;
            if(!hostByShadow.TryGetValue(node.Id,out var host)||!tree.TryGet(host,out node)||node is null)return false;
        }
    }
    private void Record(string kind,string id,string? oldParent,int? oldIndex,string? newParent,int? newIndex,bool structural,string? attribute=null,string? oldValue=null)
    {
        Version++;
        bool changesLayout=kind switch
        {
            "create" or "release" or "template" => false,
            "move" => AffectsLayout(oldParent)||AffectsLayout(newParent),
            "detach" => AffectsLayout(oldParent),
            "shadow" => AffectsLayout(newParent),
            _ => AffectsLayout(id)
        };
        if(changesLayout)LayoutEpoch++;
        // Stage 4 Step 4: a boundary script mutates the mirror
        // between syncs (BankScriptTombstones is set). Its
        // subscribers -- MutationObserver, custom elements, the
        // script/stylesheet candidate collectors -- observe it
        // exactly like a post-import mutation; the tombstone is
        // still banked so the next sync does not revert it.
        // Sync's own body clears the banking flag and stays
        // silent, as does parser-side structure.
        if(!importing||BankScriptTombstones){var entry=new BrowserMutation(kind,id,oldParent,oldIndex,newParent,newIndex,Version,structural?tree.Version:null,attribute,oldValue);mutations.Add(entry);Mutated?.Invoke(entry);}else SilentVersion++;
        if(importing&&BankScriptTombstones)BankScriptTombstone(kind,id,attribute);
    }
    // Only script-reachable effects are banked; parser-side
    // structure (create/template/shadow/release) belongs to the
    // reconciler, and Sync suppresses banking for its own body.
    private void BankScriptTombstone(string kind,string id,string? attribute)
    {
        switch(kind)
        {
            case "attribute": ImportScriptOwned.Add((id,attribute??""));break;
            case "text": ImportScriptOwned.Add((id,"#text"));break;
            case "move":
            case "detach": ImportScriptOwned.Add((id,"#position"));break;
        }
    }
    private Node Create(BrowserNodeKind kind,string? name,string? ns,string text)
    {var n=tree.Add(NewId(),new(kind,name,ns,text));var result=Wrap(n.Id);Record("create",n.Id,null,null,null,null,true);return result;}
    public Node CreateElement(string name,string? namespaceUri=null){if(string.IsNullOrWhiteSpace(name))throw new ArgumentException("Element name is required.");var element=Create(BrowserNodeKind.Element,name,namespaceUri,"");if(IsTemplateElement(element))AttachTemplateContent(element);return element;}
    /// <summary>True for an HTML template element (the template
    /// element of the HTML namespace): the one element kind whose
    /// contents live outside its child list.</summary>
    public static bool IsTemplateElement(Node node){ArgumentNullException.ThrowIfNull(node);return node.Kind==BrowserNodeKind.Element&&string.Equals(node.Name,"template",StringComparison.OrdinalIgnoreCase)&&(node.Namespace is null||node.Namespace=="http://www.w3.org/1999/xhtml");}
    public Node CreateText(string text)=>Create(BrowserNodeKind.Text,null,null,text??throw new ArgumentNullException(nameof(text)));
    public Node CreateComment(string text)=>Create(BrowserNodeKind.Comment,null,null,text??throw new ArgumentNullException(nameof(text)));
    /// <summary>Attaches an open-addressed shadow root to an
    /// element host: a detached Element node named "#shadow-root"
    /// recorded in the host->shadow map (never in the host's
    /// Children). Shadow children join with the existing
    /// Insert(shadowRoot, child). Throws when the host is not an
    /// element or already has a shadow root.</summary>
    public Node AttachShadowRoot(Node host)
    {
        var h=Get(host);
        if(h.Value.Kind!=BrowserNodeKind.Element)throw new InvalidOperationException("Shadow host must be an element.");
        if(shadowByHost.ContainsKey(host.id))throw new InvalidOperationException("Host already has a shadow root.");
        var n=tree.Add(NewId(),new(BrowserNodeKind.Element,"#shadow-root",null,""));
        var shadow=Wrap(n.Id);
        shadowByHost[host.id]=shadow.id;hostByShadow[shadow.id]=host.id;
        Record("shadow",shadow.id,null,null,host.id,null,false);
        return shadow;
    }
    /// <summary>The shadow root attached to a host, or null.</summary>
    public Node? ShadowRootOf(Node host){ArgumentNullException.ThrowIfNull(host);return shadowByHost.TryGetValue(host.id,out var shadowId)?Wrap(shadowId):null;}
    /// <summary>The host of a shadow root, or null when the node is
    /// not a shadow root.</summary>
    public Node? HostOf(Node shadowRoot){ArgumentNullException.ThrowIfNull(shadowRoot);return hostByShadow.TryGetValue(shadowRoot.id,out var hostId)?Wrap(hostId):null;}
    /// <summary>Attaches the inert contents fragment to a
    /// template element: an element node named
    /// "#document-fragment" held in the host-to-content map,
    /// NEVER a child of the host (nor of any tree node), so
    /// Descendants(documentNode), the style/layout walks and
    /// script execution never reach template content - the
    /// same store discipline as shadow roots, with the
    /// opposite rendering rule (shadow content renders
    /// through its host; template content renders only when
    /// cloned or moved into the tree). Records a "template"
    /// mutation so subscribers can observe attachment.
    /// Throws when the host already has contents.</summary>
    public Node AttachTemplateContent(Node host)
    {
        var h=Get(host);
        if(h.Value.Kind!=BrowserNodeKind.Element)throw new InvalidOperationException("Template host must be an element.");
        if(templateByHost.ContainsKey(host.id))throw new InvalidOperationException("Template already has contents.");
        var n=tree.Add(NewId(),new(BrowserNodeKind.Element,"#document-fragment",null,""));
        var content=Wrap(n.Id);
        templateByHost[host.id]=content.id;hostByTemplate[content.id]=host.id;
        Record("template",content.id,null,null,host.id,null,false);
        return content;
    }
    /// <summary>The contents fragment of a template element,
    /// or null when the node is not a template with
    /// contents.</summary>
    public Node? TemplateContentOf(Node host){ArgumentNullException.ThrowIfNull(host);return templateByHost.TryGetValue(host.id,out var contentId)?Wrap(contentId):null;}
    /// <summary>The template element owning a contents
    /// fragment, or null when the node is not template
    /// contents.</summary>
    public Node? TemplateHostOf(Node content){ArgumentNullException.ThrowIfNull(content);return hostByTemplate.TryGetValue(content.id,out var hostId)?Wrap(hostId):null;}
    /// <summary>Every attached template contents fragment
    /// (template content is reachable no other way).</summary>
    public IReadOnlyList<Node> TemplateContents=>hostByTemplate.Keys.Select(Wrap).ToArray();
    /// <summary>Every attached shadow root (for scoped style
    /// collection and upgrade walks).</summary>
    public IReadOnlyList<Node> ShadowRoots=>hostByShadow.Keys.Select(Wrap).ToArray();
    public void Insert(Node parent,Node child,int? index=null)
    {
        var p=Get(parent);var c=Get(child);if(p.Value.Kind is not (BrowserNodeKind.Document or BrowserNodeKind.Element)||c.Value.Kind==BrowserNodeKind.Document)throw new InvalidOperationException("Invalid parent or child kind.");
        if(hostByShadow.ContainsKey(child.id))throw new InvalidOperationException("A shadow root cannot be inserted as a child.");
        if(hostByTemplate.ContainsKey(child.id))throw new InvalidOperationException("Template contents cannot be inserted as a child; insert its children instead.");
        var old=c.Parent;int? oldIndex=old is null?null:IndexOf(old.Children,c);int position=index??(p.Children.Count-(ReferenceEquals(old,p)?1:0));
        tree.Move(c,p,position);Record("move",c.Id,old?.Id,oldIndex,p.Id,position,true);
    }
    public void Remove(Node parent,Node child)
    {
        var p=Get(parent);var c=Get(child);if(!ReferenceEquals(c.Parent,p))throw new InvalidOperationException("Node is not a child of parent.");
        int index=IndexOf(p.Children,c);tree.Detach(c);Record("detach",c.Id,p.Id,index,null,null,true);
    }
    public void SetText(Node node,string text)
    {var n=Get(node);if(n.Value.Kind is not (BrowserNodeKind.Text or BrowserNodeKind.Comment))throw new InvalidOperationException("Node does not hold text.");ArgumentNullException.ThrowIfNull(text);if(n.Value.Text==text)return;var old=n.Value.Text;n.Value.Text=text;Record("text",n.Id,null,null,null,null,false,null,old);}
    private static string NormalizeAttribute(Data data,string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if(data.Namespace is not (null or "http://www.w3.org/1999/xhtml"))return name;
        return string.Create(name.Length,name,static (span,source)=>{for(int i=0;i<source.Length;i++){var c=source[i];span[i]=c is >= 'A' and <= 'Z'?(char)(c+32):c;}});
    }
    public void SetAttribute(Node node,string name,string value)
    {var n=Get(node);if(n.Value.Kind!=BrowserNodeKind.Element||string.IsNullOrWhiteSpace(name))throw new ArgumentException("Invalid element or attribute name.");ArgumentNullException.ThrowIfNull(value);name=NormalizeAttribute(n.Value,name);if(n.Value.Attributes.TryGetValue(name,out var old)&&old==value)return;n.Value.Attributes[name]=value;Record("attribute",n.Id,null,null,null,null,false,name,old);}
    public bool RemoveAttribute(Node node,string name)
    {var n=Get(node);if(n.Value.Kind!=BrowserNodeKind.Element)throw new ArgumentException("Not an element.");name=NormalizeAttribute(n.Value,name);if(!n.Value.Attributes.TryGetValue(name,out var old))return false;n.Value.Attributes.Remove(name);Record("attribute",n.Id,null,null,null,null,false,name,old);return true;}
    // ---- Namespaced attributes (tranche 3) -------------------------
    // The store's dictionary is keyed by qualified name for plain
    // attributes. A namespaced attribute lives under a
    // control-character key encoding (namespace, localName, prefix):
    // "\u0001" + ns + "\u0001" + localName + "\u0001" + prefix.
    // U+0001 cannot appear in a parsed or validated attribute name,
    // so the two key spaces never collide; the plain Attributes
    // snapshot filters the encoded keys out.
    private static string NsKey(string ns,string localName,string? prefix)=>"\u0001"+ns+"\u0001"+localName+"\u0001"+(prefix??"");
    private static bool TryParseNsKey(string key,out string ns,out string localName,out string? prefix)
    {
        ns="";localName="";prefix=null;
        if(!key.StartsWith("\u0001",StringComparison.Ordinal))return false;
        var parts=key.Split('\u0001');
        if(parts.Length!=4)return false;
        ns=parts[1];localName=parts[2];prefix=parts[3].Length==0?null:parts[3];
        return true;
    }
    private static string NsQualifiedName(string localName,string? prefix)=>prefix is null?localName:prefix+":"+localName;
    private string? FindNsKey(Data data,string ns,string localName)
    {
        foreach(var key in data.Attributes.Keys)
            if(TryParseNsKey(key,out var kNs,out var kLocal,out _)&&kNs==ns&&kLocal==localName)return key;
        return null;
    }
    private string? FindNsValueByQualifiedName(Data data,string qualifiedName)
    {
        foreach(var kv in data.Attributes)
            if(TryParseNsKey(kv.Key,out _,out var local,out var prefix)&&NsQualifiedName(local,prefix)==qualifiedName)return kv.Value;
        return null;
    }
    /// <summary>Sets a namespaced attribute (an existing attribute
    /// with the same namespace and local name is replaced, whatever
    /// its prefix). Records an attribute mutation under the
    /// qualified name, like the plain path.</summary>
    public void SetAttributeNS(Node node,string ns,string qualifiedName,string value)
    {
        var n=Get(node);
        if(n.Value.Kind!=BrowserNodeKind.Element||string.IsNullOrEmpty(ns))throw new ArgumentException("Invalid element, namespace or qualified name.");
        ArgumentNullException.ThrowIfNull(value);
        var colon=qualifiedName.IndexOf(':');
        var prefix=colon>0?qualifiedName[..colon]:null;
        var local=colon>0?qualifiedName[(colon+1)..]:qualifiedName;
        if(local.Length==0)throw new ArgumentException("Invalid qualified name.");
        string? old=null;
        var existing=FindNsKey(n.Value,ns,local);
        if(existing is not null){old=n.Value.Attributes[existing];n.Value.Attributes.Remove(existing);}
        var key=NsKey(ns,local,prefix);
        if(n.Value.Attributes.TryGetValue(key,out var exactOld))old=exactOld;
        if(old==value&&existing==key)return;
        n.Value.Attributes[key]=value;
        Record("attribute",n.Id,null,null,null,null,false,qualifiedName,old);
    }
    public string? GetAttributeNS(Node node,string ns,string localName)
    {
        var n=Get(node);
        var key=FindNsKey(n.Value,ns,localName);
        return key is null?null:n.Value.Attributes[key];
    }
    public bool RemoveAttributeNS(Node node,string ns,string localName)
    {
        var n=Get(node);
        if(n.Value.Kind!=BrowserNodeKind.Element)throw new ArgumentException("Not an element.");
        var key=FindNsKey(n.Value,ns,localName);
        if(key is null)return false;
        TryParseNsKey(key,out _,out _,out var prefix);
        var old=n.Value.Attributes[key];
        n.Value.Attributes.Remove(key);
        Record("attribute",n.Id,null,null,null,null,false,NsQualifiedName(localName,prefix),old);
        return true;
    }
    /// <summary>The (prefix, qualifiedName, value) of a namespaced
    /// attribute, or null when absent.</summary>
    public (string? Prefix,string QualifiedName,string Value)? GetAttributeNodeNS(Node node,string ns,string localName)
    {
        var n=Get(node);
        var key=FindNsKey(n.Value,ns,localName);
        if(key is null)return null;
        TryParseNsKey(key,out _,out _,out var prefix);
        return (prefix,NsQualifiedName(localName,prefix),n.Value.Attributes[key]);
    }
    /// <summary>Finds an attribute by qualified name across both
    /// key spaces: a plain attribute (namespace null) or a
    /// namespaced one whose qualified name matches. Returns
    /// (namespace, prefix, localName, value) or null.</summary>
    public (string? Namespace,string? Prefix,string LocalName,string Value)? FindAttribute(Node node,string qualifiedName)
    {
        var n=Get(node);
        var normalized=NormalizeAttribute(n.Value,qualifiedName);
        foreach(var kv in n.Value.Attributes)
            if(!kv.Key.StartsWith("\u0001",StringComparison.Ordinal)&&kv.Key==normalized)return (null,null,kv.Key,kv.Value);
        foreach(var kv in n.Value.Attributes)
            if(TryParseNsKey(kv.Key,out var ns,out var local,out var prefix)&&NsQualifiedName(local,prefix)==qualifiedName)return (ns,prefix,local,kv.Value);
        return null;
    }
    /// <summary>The live wrapper for a node id, or null when the id
    /// is unknown or its branch has been released. Journal entries
    /// are id-keyed; this is how a consumer resolves them.</summary>
    public Node? GetById(string id)=>wrappers.TryGetValue(id,out var node)?node:null;
    public bool IsConnected(Node node){var n=Get(node);while(true){while(n.Parent is not null)n=n.Parent;if(n.Id==DocumentNode.Id)return true;if(!hostByShadow.TryGetValue(n.Id,out var hostId)||!tree.TryGet(hostId,out var host)||host is null)return false;n=host;}}
    /// <summary>Walk descendants in document order, excluding the scope itself.</summary>
    public IReadOnlyList<Node> Descendants(Node scope)
    {var root=Get(scope);var result=new List<Node>();void Walk(TreeDocument<Data>.Node n){foreach(var c in n.Children){result.Add(Wrap(c.Id));Walk(c);}}Walk(root);return result;}
    /// <summary>Walk descendants in document order across light and
    /// shadow trees: for every element descendant, its attached
    /// shadow root's descendants follow it (recursively -- nested
    /// shadow content is reached through its own host the same
    /// way). Shadow roots are never tree children of their hosts,
    /// so the plain Descendants walk never reaches them; image and
    /// other whole-document collectors need this form.</summary>
    public IReadOnlyList<Node> DescendantsIncludingShadows(Node scope)
    {var result=new List<Node>();void Walk(Node n){foreach(var c in n.Children){result.Add(c);Walk(c);if(ShadowRootOf(c) is { } shadow)foreach(var s in shadow.Children){result.Add(s);Walk(s);}}}Walk(scope);return result;}
    public Node? GetElementById(string id)=>Descendants(DocumentNode).FirstOrDefault(n=>n.Kind==BrowserNodeKind.Element&&n.GetAttribute("id")==id);
    /// <summary>Final release of a detached branch. Existing wrappers become invalid.</summary>
    public void ReleaseDetached(Node node)
    {var n=Get(node);if(n.Parent is not null||ReferenceEquals(node,DocumentNode))throw new InvalidOperationException("Only detached roots can be released.");bool wasLayoutConnected=AffectsLayout(n.Id);var removed=tree.RemoveSubtree(n);foreach(var entry in removed){wrappers.Remove(entry.Id);if(hostByShadow.Remove(entry.Id,out var hostId))shadowByHost.Remove(hostId);if(shadowByHost.Remove(entry.Id,out var shadowId))hostByShadow.Remove(shadowId);if(hostByTemplate.Remove(entry.Id,out var templateHostId))templateByHost.Remove(templateHostId);if(templateByHost.Remove(entry.Id,out var templateContentId))hostByTemplate.Remove(templateContentId);}if(wasLayoutConnected)LayoutEpoch++;Record("release",n.Id,null,null,null,null,true);}
    private static int IndexOf(IReadOnlyList<TreeDocument<Data>.Node> nodes,TreeDocument<Data>.Node item){for(int i=0;i<nodes.Count;i++)if(ReferenceEquals(nodes[i],item))return i;throw new InvalidOperationException("Inconsistent tree.");}
}
