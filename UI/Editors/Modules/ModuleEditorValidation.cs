namespace Shigure;

internal static class ModuleEditorValidation
{
    internal static bool TryValidateNumberArrayReferences(ModuleDefinition module, out string error)
    {
        error = string.Empty;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var array in module.NumberArrays)
        {
            if (!ConditionExpression.IsArrayName(array.Name) || !names.Add(array.Name))
            {
                error = $"数组名称“{array.Name}”无效或重复。";
                return false;
            }
        }

        static string? MissingName(string? expression, HashSet<string> names)
        {
            foreach (var term in ConditionExpression.Parse(expression))
            {
                if (term.NamedArray && !names.Contains(term.Value))
                    return term.Value;
            }
            return null;
        }

        foreach (var entry in ModuleApl.Entries(module))
        {
            var rowLabel = $"{entry.LogicName}第 {entry.LocalIndex + 1} 行";
            if (MissingName(entry.Rule.Condition, names) is { } missing)
            {
                error = $"{rowLabel}引用的数组“{missing}”不存在。";
                return false;
            }
        }
        for (var i = 0; i < module.ValueAdjustments.Count; i++)
        {
            if (MissingName(module.ValueAdjustments[i].Condition, names) is not { } missing) continue;
            error = $"动态数值第 {i + 1} 行引用的数组“{missing}”不存在。";
            return false;
        }
        var filters = module.Units.Select(unit => (unit.Name, unit.FilterGroups))
            .Concat(module.Counts.Select(count => (count.Name, count.FilterGroups)))
            .Concat(module.EnemyCounts.Select(count => (count.Name, count.FilterGroups)))
            .Concat(module.AverageHealthFields.Select(field => (field.Name, field.FilterGroups)));
        foreach (var (fieldName, groups) in filters)
        {
            foreach (var condition in groups.SelectMany(group => group.Conditions))
            {
                if (condition.ValueKind != CountConditionValueKind.NumberArray) continue;
                if (condition.ValueField is { } arrayName && names.Contains(arrayName)) continue;
                error = $"动态字段“{fieldName}”引用的数组“{condition.ValueField}”不存在。";
                return false;
            }
        }
        return true;
    }

}
