namespace Shigure;

// 最多一个待执行的 UI 回调；运行中的回调之外只保留最新显示值。
internal sealed class LatestValueDispatcher<T>(Action<Action> post, Action<T> apply)
{
    private readonly object _gate = new();
    private T? _latest;
    private bool _hasValue;
    private bool _scheduled;

    internal void Publish(T value)
    {
        lock (_gate)
        {
            _latest = value;
            _hasValue = true;
            if (_scheduled) return;
            _scheduled = true;
        }
        post(Drain);
    }

    private void Drain()
    {
        T value;
        lock (_gate)
        {
            _scheduled = false;
            if (!_hasValue) return;
            value = _latest!;
            _latest = default;
            _hasValue = false;
        }
        apply(value);
    }
}
