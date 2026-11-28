namespace Shigure;

internal static class SoundConditions
{
    // 仅缓存表达式中的音效名称，声音事件及分支可达性仍由运行时逐次判断。
    private static readonly BoundedCache<string, string[]> Names = new(4096, expression =>
        ConditionTree.TryParse(expression, out var tree, out _)
            ? ConditionTree.EnumerateTerms(tree)
                .Where(term => term.Field is ShigureConditionFields.SoundRecognition or "state.声音识别"
                    && term.Op == "==")
                .Select(term => term.Value.Trim().Trim('"', '\''))
                .Where(name => name.Length > 0).Distinct(StringComparer.Ordinal).ToArray()
            : []);

    public static bool UsesSound(ModuleRule rule) => Names.Get(rule.Condition).Length > 0;

    public static IReadOnlyList<string> GetNames(IEnumerable<ModuleRule> rules) => rules
        .Where(rule => rule.Enabled).Select(rule => rule.Condition)
        .SelectMany(expression => Names.Get(expression))
        .Distinct(StringComparer.Ordinal).ToArray();
}
