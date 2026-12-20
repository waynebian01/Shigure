using System.Text.RegularExpressions;

namespace Core;

// 规则引用只读取当前条件，不参与规则执行、保持或按键状态。
internal static class ModuleRuleReferences
{
    private static readonly Regex Reference = new(@"^rule\.[a-zA-Z0-9_-]+$", RegexOptions.Compiled);
    internal static string Field(string id) => "rule." + id;
    internal static bool IsReference(string field) => Reference.IsMatch(field);
    internal static IEnumerable<string> References(string condition)
        => ModuleConditionEvaluator.ReferencedFields(condition).Where(IsReference).Select(field => field[5..]);

    internal static string? CycleError(ModuleDefinition module)
    {
        var groups = ModuleApl.Entries(module).GroupBy(entry => entry.Rule.Id ?? "", StringComparer.Ordinal).ToArray();
        if (groups.Any(group => group.Count() > 1)) return "规则 ID 重复，无法确定引用目标。";
        var rules = groups.ToDictionary(group => group.Key, group => group.First().Rule, StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);
        bool Visit(string id)
        {
            if (done.Contains(id)) return false;
            if (!visiting.Add(id)) return true;
            if (rules.TryGetValue(id, out var rule))
                foreach (var target in References(rule.Condition))
                    if (rules.ContainsKey(target) && Visit(target)) return true;
            visiting.Remove(id);
            done.Add(id);
            return false;
        }
        return rules.Keys.Any(Visit) ? "规则引用存在循环，请检查相关条件。" : null;
    }

    internal static bool Evaluate(ModuleRule rule, ModuleDefinition? module, GameState state,
        out bool matched, out string? error, IReadOnlyDictionary<int, long>? failedSpells,
        IReadOnlyDictionary<long, int>? spellIndices, IReadOnlyDictionary<long, int>? itemIndices,
        IReadOnlyDictionary<int, long>? insertItems)
    {
        if (!ModuleConditionEvaluator.HasRuleReferences(rule.Condition))
            return ModuleConditionEvaluator.TryEvaluate(rule.Condition, state, out matched, out error,
                failedSpells, spellIndices, itemIndices, insertItems);
        var entries = module?.ExecutionPlan?.RulesById ?? (module is null ? new Dictionary<string, ModuleRule>(StringComparer.Ordinal)
            : ModuleApl.Entries(module).GroupBy(entry => entry.Rule.Id ?? "", StringComparer.Ordinal)
                .Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => group.First().Rule, StringComparer.Ordinal));
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        (bool Success, bool Matched, string? Error) ResolveRule(ModuleRule target)
        {
            if (!target.Enabled) return (true, false, null);
            if (!visiting.Add(target.Id)) return (false, false, "规则引用存在循环。");
            try
            {
                var ok = ModuleConditionEvaluator.TryEvaluate(target.Condition, state, out var result, out var failure,
                    failedSpells, spellIndices, itemIndices, insertItems, ResolveField);
                return (ok, result, failure);
            }
            finally { visiting.Remove(target.Id); }
        }
        (bool Success, bool Matched, string? Error) ResolveField(string field)
            => entries.TryGetValue(field[5..], out var target)
                ? ResolveRule(target) : (false, false, $"引用的规则已删除、不存在或 ID 重复：{field}。");
        var evaluated = ResolveRule(rule);
        matched = evaluated.Matched;
        error = evaluated.Error;
        return evaluated.Success;
    }
}
