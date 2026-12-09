namespace Nct.Layout.Browser;

/// <summary>Thread-safe fixed-capacity LRU for host-provided text-measurement keys.</summary>
public sealed class BoundedMeasurementCache<TKey, TValue> where TKey : notnull
{
    private readonly int capacity;
    private readonly object gate = new();
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> entries = new();
    private readonly LinkedList<(TKey Key, TValue Value)> recency = new();
    private long lookups, hits, evictions;

    public BoundedMeasurementCache(int capacity)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity = capacity;
    }

    public bool TryGet(TKey key, out TValue value)
    {
        lock (gate)
        {
            lookups++;
            if (entries.TryGetValue(key, out var node))
            {
                hits++;
                recency.Remove(node);
                recency.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
            value = default!;
            return false;
        }
    }

    public void Put(TKey key, TValue value)
    {
        lock (gate)
        {
            if (entries.TryGetValue(key, out var present))
            {
                present.Value = (key, value);
                recency.Remove(present);
                recency.AddFirst(present);
                return;
            }
            if (entries.Count == capacity)
            {
                var oldest = recency.Last!;
                recency.RemoveLast();
                entries.Remove(oldest.Value.Key);
                evictions++;
            }
            entries.Add(key, recency.AddFirst((key, value)));
        }
    }

    public void Clear()
    {
        lock (gate) { entries.Clear(); recency.Clear(); }
    }

    public (long Lookups, long Hits, long Evictions, int Count) Statistics
    {
        get { lock (gate) return (lookups, hits, evictions, entries.Count); }
    }
}
