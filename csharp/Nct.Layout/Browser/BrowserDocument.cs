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
    public long JournalBaseVersion {get;private set;}
    public long JournalBaseStructuralVersion {get;private set;}
    public long Version {get;private set;}
    // Counts all forest mutations, including creation of detached nodes.
    public long StructuralVersion=>tree.Version;
    public IReadOnlyList<BrowserMutation> Mutations=>mutations.AsReadOnly();
    public Node DocumentNode {get;}
    public BrowserDocument():this(false){}
    internal BrowserDocument(bool initialImport){importing=initialImport;var n=tree.Add(NewId(),new(BrowserNodeKind.Document,null,null,""));DocumentNode=Wrap(n.Id);Record("create",n.Id,null,null,null,null,true);}
    internal void FinishInitialImport(){if(!importing)throw new InvalidOperationException("No initial import in progress.");JournalBaseVersion=Version;JournalBaseStructuralVersion=StructuralVersion;importing=false;}
    private string NewId() => checked(++nextId).ToString(System.Globalization.CultureInfo.InvariantCulture);
    private Node Wrap(string id){if(!wrappers.TryGetValue(id,out var node))wrappers.Add(id,node=new Node(this,id));return node;}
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
    private void Record(string kind,string id,string? oldParent,int? oldIndex,string? newParent,int? newIndex,bool structural,string? attribute=null,string? oldValue=null)
    { Version++;if(!importing){var entry=new BrowserMutation(kind,id,oldParent,oldIndex,newParent,newIndex,Version,structural?tree.Version:null,attribute,oldValue);mutations.Add(entry);Mutated?.Invoke(entry);} }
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
    public bool IsConnected(Node node){var n=Get(node);while(n.Parent is not null)n=n.Parent;return n.Id==DocumentNode.Id;}
    /// <summary>Walk descendants in document order, excluding the scope itself.</summary>
    public IReadOnlyList<Node> Descendants(Node scope)
    {var root=Get(scope);var result=new List<Node>();void Walk(TreeDocument<Data>.Node n){foreach(var c in n.Children){result.Add(Wrap(c.Id));Walk(c);}}Walk(root);return result;}
    public Node? GetElementById(string id)=>Descendants(DocumentNode).FirstOrDefault(n=>n.Kind==BrowserNodeKind.Element&&n.GetAttribute("id")==id);
    /// <summary>Final release of a detached branch. Existing wrappers become invalid.</summary>
    public void ReleaseDetached(Node node)
    {var n=Get(node);if(n.Parent is not null||ReferenceEquals(node,DocumentNode))throw new InvalidOperationException("Only detached roots can be released.");var removed=tree.RemoveSubtree(n);foreach(var entry in removed){wrappers.Remove(entry.Id);if(hostByShadow.Remove(entry.Id,out var hostId))shadowByHost.Remove(hostId);if(shadowByHost.Remove(entry.Id,out var shadowId))hostByShadow.Remove(shadowId);if(hostByTemplate.Remove(entry.Id,out var templateHostId))templateByHost.Remove(templateHostId);if(templateByHost.Remove(entry.Id,out var templateContentId))hostByTemplate.Remove(templateContentId);}Record("release",n.Id,null,null,null,null,true);}
    private static int IndexOf(IReadOnlyList<TreeDocument<Data>.Node> nodes,TreeDocument<Data>.Node item){for(int i=0;i<nodes.Count;i++)if(ReferenceEquals(nodes[i],item))return i;throw new InvalidOperationException("Inconsistent tree.");}
}
