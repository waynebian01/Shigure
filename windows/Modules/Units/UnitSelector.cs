namespace Core;

/// <summary>
/// 把 <see cref="ModuleUnit"/> / <see cref="ModuleCountField"/> 定义在当前 group 状态下解析为
/// 单位槽位或数量。
/// 队友单位：职责 != 0 且 可协助 != 0 → 条件组筛选 → 按目标字段唯一选取；并列取最小槽位。
/// </summary>
public static class UnitSelector
{
    private static readonly string[] SlotKeys = Enumerable.Range(0, Math.Max(GroupStateLayout.SlotCount, NameplateStateLayout.SlotCount) + 1)
        .Select(static i => i.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .ToArray();

    private static string SlotKey(int slot)
        => (uint)slot < (uint)SlotKeys.Length ? SlotKeys[slot] : slot.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>解析动态单位为 group 槽位("1".."40"), 无匹配返回 null。</summary>
    public static string? Resolve(ModuleUnit unit, GameState state)
    {
        if (!IsValidUnitSelection(unit)
            || !IsValidCountFilterConfiguration(unit.FilterGroups, enemy: false))
        {
            return null;
        }

        if (unit.TargetField == UnitTargetFieldKind.Aura
            && (unit.TargetAuraSpellId is not > 0
                || !GroupContainsAuraField(state.Group, unit.TargetAuraSpellId.Value)))
        {
            return null;
        }

        if (!AllReferencedAurasPresent(state.Group, unit.FilterGroups))
        {
            return null;
        }

        var candidates = new List<(string Key, IReadOnlyDictionary<string, object?> Data)>();
        for (var i = 1; i <= GroupStateLayout.SlotCount; i++)
        {
            var key = SlotKey(i);
            if (!state.Group.TryGetValue(key, out var data)
                || !IsValidTeammate(data)
                || !MatchesCountFilterGroups(data, state, unit.FilterGroups))
            {
                continue;
            }

            candidates.Add((key, data));
        }

        return SelectUniqueUnit(unit, candidates);
    }

    /// <summary>读取已解析单位的目标字段值；单位未解析时返回 null。</summary>
    public static object? ResolveValue(ModuleUnit unit, string? slot, GameState state)
    {
        if (slot is null
            || !state.Group.TryGetValue(slot, out var data)
            || !IsValidUnitSelection(unit))
        {
            return null;
        }

        if (GroupDispelCatalog.Find(unit.TargetField) is { } dispelField)
            return TryInt(GetField(data, dispelField.FieldName), out var duration) ? duration : null;

        return unit.TargetField switch
        {
            UnitTargetFieldKind.Health => TryInt(GetField(data, "生命值"), out var health) ? health : null,
            UnitTargetFieldKind.HealingAbsorb => TryInt(GetField(data, "治疗吸收"), out var absorb) ? absorb : null,
            UnitTargetFieldKind.Role => TryInt(GetField(data, "职责"), out var role) ? role : null,
            UnitTargetFieldKind.Aura => unit.TargetAuraSpellId is { } auraId
                ? GetAuraDuration(data, auraId)
                : null,
            _ => null
        };
    }

    private static bool IsValidUnitSelection(ModuleUnit unit)
    {
        if (GroupDispelCatalog.Find(unit.TargetField) is not null)
            return unit.SelectionMode is UnitSelectionMode.Longest or UnitSelectionMode.Shortest;

        return unit.TargetField switch
        {
            UnitTargetFieldKind.Health or UnitTargetFieldKind.HealingAbsorb
                => unit.SelectionMode is UnitSelectionMode.Lowest or UnitSelectionMode.Highest,
            UnitTargetFieldKind.Role
                => unit.SelectionMode is UnitSelectionMode.Ascending or UnitSelectionMode.Descending,
            UnitTargetFieldKind.Aura
                => (unit.SelectionMode is UnitSelectionMode.Longest or UnitSelectionMode.Shortest
                    or UnitSelectionMode.Ascending or UnitSelectionMode.Descending)
                    && unit.TargetAuraSpellId is > 0,
            _ => false
        };
    }

    private static string? SelectUniqueUnit(
        ModuleUnit unit,
        IReadOnlyList<(string Key, IReadOnlyDictionary<string, object?> Data)> candidates)
    {
        if (candidates.Count == 0)
        {
            return null;
        }

        if (GroupDispelCatalog.Find(unit.TargetField) is { } dispelField)
            return SelectByField(candidates, dispelField.FieldName,
                smallest: unit.SelectionMode == UnitSelectionMode.Shortest, positiveOnly: true);

        return unit.TargetField switch
        {
            UnitTargetFieldKind.Health => SelectByField(
                candidates,
                "生命值",
                smallest: unit.SelectionMode == UnitSelectionMode.Lowest),
            UnitTargetFieldKind.HealingAbsorb => SelectByField(
                candidates,
                "治疗吸收",
                smallest: unit.SelectionMode == UnitSelectionMode.Lowest),
            UnitTargetFieldKind.Role
                => unit.SelectionMode == UnitSelectionMode.Descending
                    ? candidates[^1].Key
                    : candidates[0].Key,
            UnitTargetFieldKind.Aura => unit.SelectionMode switch
            {
                UnitSelectionMode.Ascending => SelectByAuraSlot(candidates, unit.TargetAuraSpellId!.Value, descending: false),
                UnitSelectionMode.Descending => SelectByAuraSlot(candidates, unit.TargetAuraSpellId!.Value, descending: true),
                _ => SelectByAuraDuration(
                    candidates,
                    unit.TargetAuraSpellId!.Value,
                    shortest: unit.SelectionMode == UnitSelectionMode.Shortest)
            },
            _ => null
        };
    }

    private static string? SelectByField(
        IReadOnlyList<(string Key, IReadOnlyDictionary<string, object?> Data)> candidates,
        string field,
        bool smallest,
        bool positiveOnly = false)
    {
        string? bestKey = null;
        var bestValue = smallest ? int.MaxValue : int.MinValue;
        foreach (var candidate in candidates)
        {
            if (!TryInt(GetField(candidate.Data, field), out var value) || positiveOnly && value <= 0)
            {
                continue;
            }

            // 数值并列时保留先出现的最小槽位。
            if (bestKey is null || (smallest ? value < bestValue : value > bestValue))
            {
                bestKey = candidate.Key;
                bestValue = value;
            }
        }

        return bestKey;
    }

    private static string? SelectByAuraDuration(
        IReadOnlyList<(string Key, IReadOnlyDictionary<string, object?> Data)> candidates,
        long auraSpellId,
        bool shortest)
    {
        string? bestKey = null;
        var bestValue = shortest ? double.PositiveInfinity : double.NegativeInfinity;
        foreach (var candidate in candidates)
        {
            var duration = GetAuraDuration(candidate.Data, auraSpellId);
            if (duration <= 0)
            {
                continue;
            }

            if (bestKey is null || (shortest ? duration < bestValue : duration > bestValue))
            {
                bestKey = candidate.Key;
                bestValue = duration;
            }
        }

        return bestKey;
    }

    private static string? SelectByAuraSlot(
        IReadOnlyList<(string Key, IReadOnlyDictionary<string, object?> Data)> candidates,
        long auraSpellId,
        bool descending)
    {
        if (descending)
        {
            for (var i = candidates.Count - 1; i >= 0; i--)
            {
                if (GetAuraDuration(candidates[i].Data, auraSpellId) > 0)
                {
                    return candidates[i].Key;
                }
            }

            return null;
        }

        foreach (var candidate in candidates)
        {
            if (GetAuraDuration(candidate.Data, auraSpellId) > 0)
            {
                return candidate.Key;
            }
        }

        return null;
    }

    /// <summary>解析数量字段为整数。</summary>
    public static int Resolve(ModuleCountField count, GameState state)
    {
        return IsValidCountFilterConfiguration(count.FilterGroups, enemy: false)
            ? CountUnits(state.Group, data => MatchesCountFilterGroups(data, state, count.FilterGroups))
            : 0;
    }

    /// <summary>
    /// 解析敌人数量字段为整数: 统计姓名板中距离 &gt; 0 且满足全部已启用筛选的敌人。
    /// 姓名板未配置距离时该字段恒为 0, 结果也恒为 0。
    /// </summary>
    public static int Resolve(ModuleEnemyCountField count, GameState state)
    {
        if (!IsValidCountFilterConfiguration(count.FilterGroups, enemy: true))
        {
            return 0;
        }

        var nameplates = state.Nameplates;
        var result = 0;
        for (var i = 1; i <= NameplateStateLayout.SlotCount; i++)
        {
            if (!nameplates.TryGetValue(SlotKey(i), out var data))
            {
                continue;
            }

            // 默认基线: 只统计存在且距离 > 0 的敌人。
            if (GetField(data, "存在") is bool present && !present)
            {
                continue;
            }

            if (!TryInt(GetField(data, "距离"), out var range) || range <= 0)
            {
                continue;
            }

            if (!MatchesCountFilterGroups(data, state, count.FilterGroups))
            {
                continue;
            }

            result++;
        }

        return result;
    }

    /// <summary>解析经过条件组筛选后的平均生命值；无匹配单位时返回 0。</summary>
    public static int Resolve(ModuleAverageHealthField field, GameState state)
    {
        var enemy = field.Target == AverageHealthTargetKind.Enemies;
        if (!IsValidCountFilterConfiguration(field.FilterGroups, enemy))
        {
            return 0;
        }

        return enemy
            ? ResolveEnemyAverageHealth(field, state)
            : ResolveAllyAverageHealth(field, state);
    }

    private static int ResolveAllyAverageHealth(ModuleAverageHealthField field, GameState state)
    {
        if (!AllReferencedAurasPresent(state.Group, field.FilterGroups))
        {
            return 0;
        }

        long total = 0;
        var count = 0;
        for (var i = 1; i <= GroupStateLayout.SlotCount; i++)
        {
            if (!state.Group.TryGetValue(SlotKey(i), out var data)
                || !IsValidTeammate(data)
                || !MatchesCountFilterGroups(data, state, field.FilterGroups)
                || !TryInt(GetField(data, "生命值"), out var health))
            {
                continue;
            }

            total += health;
            count++;
        }

        return RoundedAverage(total, count);
    }

    private static int ResolveEnemyAverageHealth(ModuleAverageHealthField field, GameState state)
    {
        long total = 0;
        var count = 0;
        for (var i = 1; i <= NameplateStateLayout.SlotCount; i++)
        {
            if (!state.Nameplates.TryGetValue(SlotKey(i), out var data)
                || GetField(data, "存在") is bool present && !present
                || !TryInt(GetField(data, "距离"), out var range)
                || range <= 0
                || !MatchesCountFilterGroups(data, state, field.FilterGroups)
                || !TryInt(GetField(data, "生命值"), out var health))
            {
                continue;
            }

            total += health;
            count++;
        }

        return RoundedAverage(total, count);
    }

    private static int RoundedAverage(long total, int count)
        => count == 0
            ? 0
            : (int)Math.Round((double)total / count, MidpointRounding.AwayFromZero);

    private static bool AllReferencedAurasPresent(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> group,
        IReadOnlyList<ModuleCountConditionGroup>? groups)
    {
        if (groups is null) return true;
        for (var g = 0; g < groups.Count; g++)
        {
            var conditions = groups[g].Conditions;
            if (conditions is null) continue;
            for (var c = 0; c < conditions.Count; c++)
            {
                var condition = conditions[c];
                if (condition.Enabled && condition.Field == CountConditionFieldKind.Aura
                    && condition.AuraSpellId is { } id && id > 0
                    && !GroupContainsAuraField(group, id))
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>统计有效队友（职责 != 0 且 可协助 != 0）中满足 predicate 的单位数量。</summary>
    private static int CountUnits(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> group,
        Func<IReadOnlyDictionary<string, object?>, bool> predicate)
    {
        var count = 0;
        for (var i = 1; i <= GroupStateLayout.SlotCount; i++)
        {
            if (group.TryGetValue(SlotKey(i), out var data) && IsValidTeammate(data) && predicate(data))
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsValidCountFilterConfiguration(
        IReadOnlyList<ModuleCountConditionGroup>? groups,
        bool enemy)
    {
        foreach (var condition in (groups ?? []).SelectMany(group => group.Conditions ?? []).Where(condition => condition.Enabled))
        {
            var allowed = enemy
                ? condition.Field is CountConditionFieldKind.Health
                    or CountConditionFieldKind.Range
                    or CountConditionFieldKind.Threat
                    or CountConditionFieldKind.Combat
                    or CountConditionFieldKind.ImprovedGarrote
                    or CountConditionFieldKind.CastSpell
                    or CountConditionFieldKind.CastCountdown
                    or CountConditionFieldKind.Target
                    or CountConditionFieldKind.Aura
                : condition.Field is CountConditionFieldKind.Health
                    or CountConditionFieldKind.HealingAbsorb
                    or CountConditionFieldKind.Role
                    or CountConditionFieldKind.Class
                    or CountConditionFieldKind.Assistable
                    or CountConditionFieldKind.Aura
                    || GroupDispelCatalog.Find(condition.Field) is not null;
            if (condition.ValueKind == CountConditionValueKind.Constant
                && (!double.IsFinite(condition.Value)
                    || condition.Field is not (CountConditionFieldKind.Aura or CountConditionFieldKind.CastCountdown)
                        && condition.Value != Math.Truncate(condition.Value))) return false;
            if (!allowed
                || condition.Field == CountConditionFieldKind.Aura && condition.AuraSpellId is not > 0
                || condition.Field != CountConditionFieldKind.Aura && condition.AuraSpellId is not null
                || (condition.Comparison is CountConditionComparisonKind.In or CountConditionComparisonKind.NotIn)
                    && (condition.Field != CountConditionFieldKind.CastSpell
                        || condition.ValueKind != CountConditionValueKind.NumberArray
                        || string.IsNullOrWhiteSpace(condition.ValueField))
                || condition.ValueKind == CountConditionValueKind.NumberArray
                    && (condition.Field != CountConditionFieldKind.CastSpell
                        || condition.Comparison is not (CountConditionComparisonKind.In or CountConditionComparisonKind.NotIn)
                        || string.IsNullOrWhiteSpace(condition.ValueField))
                || condition.Field == CountConditionFieldKind.CastSpell
                    && condition.Comparison is not (CountConditionComparisonKind.Equal
                        or CountConditionComparisonKind.NotEqual
                        or CountConditionComparisonKind.In
                        or CountConditionComparisonKind.NotIn)
                || (condition.Field is CountConditionFieldKind.Role
                        or CountConditionFieldKind.Class
                        or CountConditionFieldKind.Assistable
                        or CountConditionFieldKind.ImprovedGarrote
                        or CountConditionFieldKind.Combat)
                    && condition.Comparison is not (CountConditionComparisonKind.Equal
                        or CountConditionComparisonKind.NotEqual)
                || condition.ValueKind == CountConditionValueKind.StateField
                    && (condition.Field is CountConditionFieldKind.Role
                            or CountConditionFieldKind.Class
                            or CountConditionFieldKind.Assistable
                            or CountConditionFieldKind.ImprovedGarrote
                            or CountConditionFieldKind.Combat
                        || string.IsNullOrWhiteSpace(condition.ValueField)))
            {
                return false;
            }
            if (condition.Field == CountConditionFieldKind.Threat
                && condition.ValueKind == CountConditionValueKind.Constant && condition.Value is < 0 or > 3)
            {
                return false;
            }
            if (condition.Field == CountConditionFieldKind.ImprovedGarrote && condition.Value is < 0 or > 2)
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchesCountFilterGroups(
        IReadOnlyDictionary<string, object?> data,
        GameState state,
        IReadOnlyList<ModuleCountConditionGroup>? groups)
    {
        if (groups is null) return true;
        for (var g = 0; g < groups.Count; g++)
        {
            var group = groups[g];
            var conditions = group.Conditions;
            if (conditions is null || conditions.Count == 0)
            {
                continue;
            }

            var hasEnabled = false;
            var anyMode = group.Mode == CountConditionGroupMode.Any;
            var matchedAny = false;
            for (var c = 0; c < conditions.Count; c++)
            {
                var condition = conditions[c];
                if (!condition.Enabled) continue;
                hasEnabled = true;
                var ok = MatchesCountCondition(data, state, condition);
                if (anyMode)
                {
                    if (ok) { matchedAny = true; break; }
                }
                else if (!ok)
                {
                    return false;
                }
            }

            if (hasEnabled && anyMode && !matchedAny)
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchesCountCondition(
        IReadOnlyDictionary<string, object?> data,
        GameState state,
        ModuleCountCondition condition)
    {
        if (!TryReadCountConditionValue(data, condition, out var actual))
        {
            return false;
        }

        if (condition.Comparison is CountConditionComparisonKind.In or CountConditionComparisonKind.NotIn)
        {
            if (!state.Values.TryGetValue("$numberArrays", out var arraysValue)
                || arraysValue is not IReadOnlyDictionary<string, IReadOnlySet<long>> arrays
                || !arrays.TryGetValue(condition.ValueField ?? string.Empty, out var numbers))
                return false;
            if (actual != Math.Truncate(actual) || actual < long.MinValue || actual >= (double)long.MaxValue) return false;
            var contains = numbers.Contains((long)actual);
            return condition.Comparison == CountConditionComparisonKind.In ? contains : !contains;
        }

        var expected = condition.Value;
        if (condition.ValueKind == CountConditionValueKind.StateField
            && !TryReadReferencedValue(state, condition.ValueField ?? string.Empty, out expected)) return false;
        if (condition.Field == CountConditionFieldKind.Aura && actual == 0)
        {
            return condition.Comparison == CountConditionComparisonKind.Equal && expected == 0;
        }

        return condition.Comparison switch
        {
            CountConditionComparisonKind.Equal => actual == expected,
            CountConditionComparisonKind.NotEqual => actual != expected,
            CountConditionComparisonKind.GreaterThan => actual > expected,
            CountConditionComparisonKind.LessThan => actual < expected,
            CountConditionComparisonKind.GreaterThanOrEqual => actual >= expected,
            CountConditionComparisonKind.LessThanOrEqual => actual <= expected,
            _ => false
        };
    }

    // 公式动态数值写在 $dynamicvalues；数量和单位值名称分别在 $counts / $unithealth。
    private static bool TryReadReferencedValue(GameState state, string field, out double number)
    {
        number = 0;
        if (ModuleDerivedComputation.UnavailableReference(state, field) is not null) return false;
        var key = field.Trim();
        if (TryReadNamedNumber(state, "$dynamicvalues", key, out number)
            || TryReadNamedNumber(state, "$counts", key, out number)
            || TryReadNamedNumber(state, "$unithealth", key, out number))
        {
            return true;
        }

        return ModuleConditionEvaluator.TryResolveDouble(state, key, out number);
    }

    private static bool TryReadNamedNumber(GameState state, string dictionaryKey, string field, out double value)
    {
        value = 0;
        if (field.Length == 0 || !state.Values.TryGetValue(dictionaryKey, out var obj))
        {
            return false;
        }

        if (obj is IReadOnlyDictionary<string, int> ints && ints.TryGetValue(field, out var count))
        {
            value = count;
            return true;
        }

        return obj is IReadOnlyDictionary<string, object?> values
            && values.TryGetValue(field, out var raw)
            && TryNumber(raw, out value);
    }

    private static bool TryReadCountConditionValue(
        IReadOnlyDictionary<string, object?> data,
        ModuleCountCondition condition,
        out double value)
    {
        if (GroupDispelCatalog.Find(condition.Field) is { } dispelField)
            return TryNumber(GetField(data, dispelField.FieldName), out value);

        if (condition.Field == CountConditionFieldKind.Aura)
        {
            value = condition.AuraSpellId is { } spellId ? GetAuraDuration(data, spellId) : 0;
            return condition.AuraSpellId is > 0;
        }

        if (condition.Field == CountConditionFieldKind.Combat)
        {
            value = GetField(data, "战斗") is bool inCombat && inCombat ? 1 : 0;
            return true;
        }

        if (condition.Field == CountConditionFieldKind.Assistable)
        {
            var rawAssistable = GetField(data, "可协助");
            if (rawAssistable is bool canAssist)
            {
                value = canAssist ? 1 : 0;
                return true;
            }
            if (TryNumber(rawAssistable, out var numericAssist))
            {
                value = numericAssist != 0 ? 1 : 0;
                return true;
            }
            value = 0;
            return false;
        }

        var field = condition.Field switch
        {
            CountConditionFieldKind.Health => "生命值",
            CountConditionFieldKind.HealingAbsorb => "治疗吸收",
            CountConditionFieldKind.Role => "职责",
            CountConditionFieldKind.Class => "职业",
            CountConditionFieldKind.Range => "距离",
            CountConditionFieldKind.ImprovedGarrote => NameplateStateLayout.ImprovedGarroteField,
            CountConditionFieldKind.Threat => NameplateStateLayout.ThreatField,
            CountConditionFieldKind.CastSpell => NameplateStateLayout.CastSpellField,
            CountConditionFieldKind.CastCountdown => NameplateStateLayout.CastCountdownField,
            CountConditionFieldKind.Target => NameplateStateLayout.TargetField,
            _ => string.Empty
        };
        if (field.Length == 0)
        {
            value = 0;
            return false;
        }

        if (TryNumber(GetField(data, field), out value))
        {
            return condition.Field switch
            {
                CountConditionFieldKind.Class => value is >= 1 and <= 13,
                CountConditionFieldKind.ImprovedGarrote => value is >= 0 and <= 2,
                CountConditionFieldKind.Threat => value is >= 0 and <= 3,
                _ => true
            };
        }

        // 未配置或无法解析的字段不参与匹配。
        value = 0;
        return false;
    }

    private static double GetAuraDuration(IReadOnlyDictionary<string, object?> data, long auraSpellId)
        => TryNumber(GetField(data, SpellFieldKey.AuraMember(auraSpellId)), out var duration) ? duration : 0;

    // 职责与可协助为 None/无法解析时视为不跳过(返回 true)；任一为 0/false 时跳过该队友。
    internal static bool IsValidTeammate(IReadOnlyDictionary<string, object?> data)
        => RoleNotZero(data) && AssistableNotZero(data);

    private static bool RoleNotZero(IReadOnlyDictionary<string, object?> data)
    {
        var role = GetField(data, "职责");
        if (role is null)
        {
            return true;
        }

        return !TryInt(role, out var r) || r != 0;
    }

    private static bool AssistableNotZero(IReadOnlyDictionary<string, object?> data)
    {
        var assistable = GetField(data, "可协助");
        if (assistable is null)
        {
            return true;
        }

        if (assistable is bool canAssist)
        {
            return canAssist;
        }

        return !TryInt(assistable, out var value) || value != 0;
    }

    private static bool GroupContainsAuraField(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> group,
        long spellId)
    {
        var key = SpellFieldKey.AuraMember(spellId);
        return group.Values.Any(member => member.ContainsKey(key));
    }


    private static object? GetField(IReadOnlyDictionary<string, object?> data, string field)
    {
        return data.TryGetValue(field, out var value) ? value : null;
    }

    private static bool TryNumber(object? value, out double result)
        => StateValueConverter.TryToDouble(value, out result);

    // 模仿 Python int() 的 try/except: null 或无法解析返回 false, 调用侧据此跳过。
    private static bool TryInt(object? value, out int result)
        => StateValueConverter.TryToInt(value, out result);
}
