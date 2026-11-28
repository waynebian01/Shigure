using System.Runtime.ExceptionServices;

namespace Shigure;

// 保留调用方同步上下文；配置任务的 UI 收尾仍在 WinForms 线程执行。
internal sealed class SerialTaskQueue
{
    private readonly object _gate = new();
    private Task _tail = Task.CompletedTask;
    internal Task Tail { get { lock (_gate) return _tail; } }

    internal Task<T> Enqueue<T>(Func<Task<T>> action)
    {
        lock (_gate)
        {
            var next = RunAfter(_tail, action);
            _tail = next;
            return next;
        }
    }

    private static async Task<T> RunAfter<T>(Task previous, Func<Task<T>> action)
    {
        await Task.Yield();
        try { await previous; }
        catch { /* 前一个调用方观察自身错误，队列继续处理后续任务。 */ }
        return await action();
    }

    internal async Task WhenIdleAsync()
    {
        while (true)
        {
            var pending = Tail;
            ExceptionDispatchInfo? failure = null;
            try { await pending; }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            lock (_gate)
            {
                // 等待期间可能又排入写盘任务，先前任务失败也不能跳过后续任务。
                if (!ReferenceEquals(pending, _tail)) continue;
                failure?.Throw();
                return;
            }
        }
    }
}
