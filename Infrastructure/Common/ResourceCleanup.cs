namespace Shigure;

internal static class ResourceCleanup
{
    // 设备失效时单个 Dispose 也可能抛错，仍须尝试释放其它已拥有的资源。
    internal static Exception? TryDisposeAll(IEnumerable<IDisposable?> resources)
    {
        List<Exception>? failures = null;
        foreach (var resource in resources)
        {
            try { resource?.Dispose(); }
            catch (Exception ex) { (failures ??= []).Add(ex); }
        }
        return failures?.Count switch
        {
            null => null,
            1 => failures[0],
            _ => new AggregateException("部分资源释放失败。", failures)
        };
    }
}
