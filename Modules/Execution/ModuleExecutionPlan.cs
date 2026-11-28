namespace Shigure;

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
        Stages = new(definition);
        Derived = new(definition);
        AdjustmentErrors = definition.ValueAdjustments.ToDictionary(value => value, value => Stages.AdjustmentError(value));
        var expressions = Entries.Where(entry => entry.Rule.Enabled)
            .Select(entry => entry.Rule.Condition)
            .Concat(definition.ValueAdjustments.Where(value => value.Enabled).SelectMany(value => new[] { value.Condition, value.Formula, value.Field }))
            .ToList();
        // 过滤器可引用数值字段，不能仅扫描规则条件。
        foreach (var groups in definition.Units.Select(unit => unit.FilterGroups)
                     .Concat(definition.Counts.Select(count => count.FilterGroups))
                     .Concat(definition.EnemyCounts.Select(count => count.FilterGroups))
                     .Concat(definition.AverageHealthFields.Select(field => field.FilterGroups)))
            expressions.AddRange(groups.SelectMany(group => group.Conditions).Where(value => value.Enabled)
                .Select(value => value.ValueField ?? string.Empty));
        foreach (var expression in expressions) ModuleConditionEvaluator.Prepare(expression);
        foreach (var value in definition.ValueAdjustments.Where(value => value.Enabled && !string.IsNullOrWhiteSpace(value.Formula)))
            FormulaEvaluator.Prepare(value.Formula);
        RequiresVolume = expressions.Any(expression => expression.Contains(ShigureConditionFields.VolumeRecognition, StringComparison.Ordinal));
        Sounds = SoundConditions.GetNames(expressions.Select(expression => new ModuleRule { Condition = expression }));
        foreach (var entry in Entries.Where(entry => ModuleApl.IsInvocation(entry.Rule)))
            _callErrors.TryAdd((entry.LogicId, entry.Rule.CallTargetId), ModuleApl.CallError(definition, entry.LogicId, entry.Rule.CallTargetId));
        definition.ExecutionPlan = this;
    }

    internal string? CallError(string source, string? target)
        => _callErrors.TryGetValue((source, target), out var error) ? error : ModuleApl.CallError(Definition, source, target);
}
