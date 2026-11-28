using System.Collections;

namespace Shigure;

// 有界滑动窗口；移除前缀只移动索引，不搬移整段采样或频谱。
internal sealed class SlidingBuffer<T>(int capacity) : IReadOnlyList<T>
{
    private readonly T[] _values = new T[capacity];
    private int _start;
    public int Count { get; private set; }
    public T this[int index] => index >= 0 && index < Count
        ? _values[(_start + index) % _values.Length] : throw new ArgumentOutOfRangeException(nameof(index));
    public void Add(T value)
    {
        if (Count == _values.Length) RemoveFirst(1);
        _values[(_start + Count++) % _values.Length] = value;
    }
    public void RemoveFirst(int count)
    {
        if (count < 0 || count > Count) throw new ArgumentOutOfRangeException(nameof(count));
        for (var i = 0; i < count; i++) _values[(_start + i) % _values.Length] = default!;
        _start = (_start + count) % _values.Length;
        Count -= count;
    }
    public void CopyTo(Span<T> target)
    {
        if (target.Length < Count) throw new ArgumentException("目标窗口过小。", nameof(target));
        for (var i = 0; i < Count; i++) target[i] = this[i];
    }
    public void Clear() { Array.Clear(_values); Count = 0; _start = 0; }
    public IEnumerator<T> GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
