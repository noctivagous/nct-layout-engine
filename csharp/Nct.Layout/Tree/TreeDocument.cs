namespace Nct.Layout.Tree;

public enum TreeChangeKind { Added, Moved, Removed }
public sealed record TreeChange(TreeChangeKind Kind, string NodeId, string? OldParentId, string? NewParentId, long Version);

/// <summary>A document-owned, ordered forest. Payload and deletion policy belong to the caller.</summary>
public sealed class TreeDocument<T>
{
    public sealed class Node
    {
        internal readonly List<Node> MutableChildren = [];
        internal Node(TreeDocument<T> owner, string id, T value) { Owner=owner; Id=id; Value=value; }
        internal TreeDocument<T> Owner { get; }
        public string Id { get; }
        public T Value { get; set; }
        public Node? Parent { get; internal set; }
        public IReadOnlyList<Node> Children => MutableChildren.AsReadOnly();
    }

    private readonly Dictionary<string,Node> nodes = new(StringComparer.Ordinal);
    private readonly List<Node> roots = [];
    public IReadOnlyList<Node> Roots => roots.AsReadOnly();
    public long Version { get; private set; }
    public event Action<TreeChange>? Changed;
    public bool TryGet(string id, out Node? node) => nodes.TryGetValue(id, out node);

    private void Require(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Owner != this || !nodes.TryGetValue(node.Id, out var existing) || !ReferenceEquals(node,existing)) throw new ArgumentException("Node is not in this document.");
    }
    private void Publish(TreeChangeKind kind, Node node, string? oldParent, string? newParent)
    {
        Version++; Changed?.Invoke(new(kind,node.Id,oldParent,newParent,Version));
    }
    public Node Add(string id,T value,Node? parent=null,int? index=null)
    {
        if(string.IsNullOrWhiteSpace(id)||nodes.ContainsKey(id)) throw new ArgumentException("Node ID must be nonempty and unique.");
        if(parent is not null) Require(parent);
        var siblings=parent?.MutableChildren??roots;int position=index??siblings.Count;
        if(position<0||position>siblings.Count) throw new ArgumentOutOfRangeException(nameof(index));
        var node=new Node(this,id,value){Parent=parent};nodes.Add(id,node);siblings.Insert(position,node);Publish(TreeChangeKind.Added,node,null,parent?.Id);return node;
    }
    /// <summary>Move to an index in the destination after removal; null parent means root.</summary>
    public void Move(Node node,Node? parent,int? index=null)
    {
        Require(node);if(parent is not null)Require(parent);
        for(var p=parent;p is not null;p=p.Parent)if(ReferenceEquals(p,node))throw new InvalidOperationException("Move would create a cycle.");
        var source=node.Parent?.MutableChildren??roots;var destination=parent?.MutableChildren??roots;
        int countAfterRemoval=destination.Count-(ReferenceEquals(source,destination)?1:0);int position=index??countAfterRemoval;
        if(position<0||position>countAfterRemoval)throw new ArgumentOutOfRangeException(nameof(index));
        var old=node.Parent;source.Remove(node);destination.Insert(position,node);node.Parent=parent;Publish(TreeChangeKind.Moved,node,old?.Id,parent?.Id);
    }
    public void Detach(Node node) { Require(node); if(node.Parent is not null) Move(node,null); }
    /// <summary>Remove a branch from this document and return its nodes in preorder.</summary>
    public IReadOnlyList<Node> RemoveSubtree(Node node)
    {
        Require(node);var removed=new List<Node>();
        void Visit(Node n){removed.Add(n);foreach(var child in n.MutableChildren)Visit(child);}
        Visit(node);var old=node.Parent;(old?.MutableChildren??roots).Remove(node);node.Parent=null;
        foreach(var n in removed) nodes.Remove(n.Id);
        Publish(TreeChangeKind.Removed,node,old?.Id,null);return removed.AsReadOnly();
    }
}
