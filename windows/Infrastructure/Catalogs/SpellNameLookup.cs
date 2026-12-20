namespace Core;

/// <summary>
/// 供下层目录解耦查询法术名称的只读回调注册点，由应用组合根接入图标包目录。
/// </summary>
internal static class SpellNameLookup
{
    private static Func<string, long, string?>? _resolver;

    public static void Register(Func<string, long, string?> resolver)
    {
        _resolver = resolver;
    }

    public static string? Resolve(string version, long spellId)
        => _resolver?.Invoke(version, spellId);
}
