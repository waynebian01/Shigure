namespace Core;

// 仅接收存储层发布的私有副本；编辑器永远拿不到该实例。
internal sealed class ModuleExecutionPlan
{
    internal ModuleDefinition Definition { get; }
    internal ModuleRuleEntry[] Entries { get; }
    internal IReadOnlyDictionary<(string, int), ModuleRuleEntry> EntriesByPosition { get; }
    internal IReadOnlyDictionary<string, ModuleSubLogic> SubLogics { get; }
    internal IReadOnlyDictionary<string, ModuleRule> RulesById { get; }
    internal ModuleComputationStages Stages { get; }
    internal ModuleDerivedComputation Derived { get; }
    internal IReadOnlyList<string> Sounds { get; }
    internal bool RequiresVolume { get; }
    internal IReadOnlyDictionary<ModuleValueAdjustment, string?> AdjustmentErrors { get; }
    private readonly Dictionary<(string, string?), string?> _callErrors = new();

    internal ModuleExecutionPlan(ModuleDefinition definition)
    {
        Definition = definition;
        Entries = ModuleApl.Entries(definition).ToArray();
        EntriesByPosition = Entries.ToDictionary(entry => (entry.LogicId, entry.LocalIndex));
        RulesById = Entries.GroupBy(entry => entry.Rule.Id ?? "", StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Rule, StringComparer.Ordinal);
        // 损坏模块仍交给原有错误路径处理，不因重复 ID 中断整个存储发布。
        SubLogics = definition.SubLogics.GroupBy(logic => logic.Id).ToDictionary(group => group.Key, group => group.First());
        Derived = new(definition);
        Stages = new(definition, Derived);
        AdjustmentErrors = definition.ValueAdjustments.ToDictionary(value => value, value => Stages.AdjustmentError(value));
        var conditions = Entries.Where(entry => entry.Rule.Enabled)
            .Select(entry => entry.Rule.Condition)
            .Concat(definition.ValueAdjustments.Where(value => value.Enabled).Select(value => value.Condition))
            .Where(expression => !string.IsNullOrWhiteSpace(expression))
            .ToList();
        foreach (var condition in conditions) ModuleConditionEvaluator.Prepare(condition);
        var formulas = definition.ValueAdjustments
            .Where(value => value.Enabled && !string.IsNullOrWhiteSpace(value.Formula))
            .Select(value => value.Formula)
            .ToList();
        foreach (var formula in formulas) FormulaEvaluator.Prepare(formula);
        // 过滤器、公式和动态数值字段名也可引用音量识别，不能仅扫描规则条件。
        RequiresVolume = conditions.Any(ContainsVolumeRecognition)
            || formulas.Any(ContainsVolumeRecognition)
            || definition.ValueAdjustments.Any(value => value.Enabled && ContainsVolumeRecognition(value.Field))
            || definition.Units.Select(unit => unit.FilterGroups)
                .Concat(definition.Counts.Select(count => count.FilterGroups))
                .Concat(definition.EnemyCounts.Select(count => count.FilterGroups))
                .Concat(definition.AverageHealthFields.Select(field => field.FilterGroups))
                .SelectMany(groups => groups)
                .SelectMany(group => group.Conditions)
                .Any(value => value.Enabled && ContainsVolumeRecognition(value.ValueField));
        Sounds = SoundConditions.GetNames(conditions);
        foreach (var entry in Entries.Where(entry => ModuleApl.IsInvocation(entry.Rule)))
            _callErrors.TryAdd((entry.LogicId, entry.Rule.CallTargetId), ModuleApl.CallError(definition, entry.LogicId, entry.Rule.CallTargetId));
        definition.ExecutionPlan = this;
    }

    private static bool ContainsVolumeRecognition(string? text)
        => !string.IsNullOrEmpty(text) && text.Contains(BuiltinConditionFields.VolumeRecognition, StringComparison.Ordinal);

    internal string? CallError(string source, string? target)
        => _callErrors.TryGetValue((source, target), out var error) ? error : ModuleApl.CallError(Definition, source, target);
}
