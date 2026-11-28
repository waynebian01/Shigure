namespace Shigure;

// 编辑器允许任意文本输入，解析缓存必须有界；缓存只保存不可变语法，不保存求值结果。
internal sealed class BoundedCache<TKey, TValue>(int capacity, Func<TKey, TValue> factory) where TKey : notnull
{
    private readonly object _gate = new();
    private readonly Dictionary<TKey, TValue> _values = new();
    private readonly Queue<TKey> _order = new();

    public TValue Get(TKey key)
    {
        lock (_gate)
        {
            if (_values.TryGetValue(key, out var value)) return value;
            value = factory(key);
            if (_values.Count >= capacity) _values.Remove(_order.Dequeue());
            _values.Add(key, value);
            _order.Enqueue(key);
            return value;
        }
    }
}
