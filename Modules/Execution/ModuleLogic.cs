using System.Globalization;

namespace Shigure;

public static class ModuleLogic
{
    public static IReadOnlyList<LogicDecision> Run(ModuleDefinition module, GameState state, IKeymapResolver keymap,
        IReadOnlyDictionary<string, long>? sentKeyRules = null,
        IReadOnlyDictionary<int, bool>? ruleMatches = null,
        IReadOnlyDictionary<int, long>? ruleSoundEvents = null)
        => RunTracked(module, state, keymap, sentKeyRules, ruleMatches, ruleSoundEvents, null);

    internal static IReadOnlyList<LogicDecision> RunTracked(ModuleDefinition module, GameState state, IKeymapResolver keymap,
        IReadOnlyDictionary<string, long>? sentKeyRules,
        IReadOnlyDictionary<int, bool>? ruleMatches,
        IReadOnlyDictionary<int, long>? ruleSoundEvents,
        RuleHitDelayTracker? hitDelays,
        RuleMatchTracker? matchTracker = null)
    {
        var info = CreateInfo(module, state);
        var spellIndices = keymap.GetCurrentSpellIndices();
        var itemIndices = keymap.GetCurrentItemIndices();
        var unitSlots = ResolveDynamicFields(module, state, spellIndices, itemIndices);
        var failedSpells = keymap.GetCurrentFailedSpells();
        var oneKeySpells = keymap.GetCurrentOneKeySpells();
        var insertItems = keymap.GetCurrentInsertItems();
        var spellNames = keymap.GetCurrentSpellNames();
        var itemNames = keymap.GetCurrentItemNames();
        var decisions = new List<LogicDecision>();

        var entries = module.ExecutionPlan?.EntriesByPosition
            ?? ModuleApl.Entries(module).ToDictionary(entry => (entry.LogicId, entry.LocalIndex));
        var active = new HashSet<string>(StringComparer.Ordinal) { "" };
        EvaluateRules(module.Rules, "", "主逻辑");

        bool EvaluateRules(List<ModuleRule> rules, string logicId, string path)
        {
            for (var ruleIndex = 0; ruleIndex < rules.Count; ruleIndex++)
            {
                var rule = rules[ruleIndex];
                var entry = entries[(logicId, ruleIndex)];
                var rateLimitKey = entry.Key;
                var isCall = ModuleApl.IsInvocation(rule);
                info["所属逻辑"] = entry.LogicName;
                info["调用路径"] = path;
                if (!rule.Enabled || !isCall && hitDelays?.CanEvaluate(rateLimitKey) == false)
                {
                    continue;
                }
                // 已执行的持续命中规则独占后续轮次，上方规则也不能抢占。
                if (!isCall && matchTracker?.LockedRuleKey is { } lockedKey && lockedKey != rateLimitKey)
                    continue;

                if (!ModuleConditionEvaluator.TryEvaluateRule(
                        rule,
                        state,
                        out var conditionMatched,
                        out var error,
                        failedSpells,
                        spellIndices,
                        itemIndices,
                        insertItems, module))
                {
                    info["条件错误"] = error;
                    info["规则条件"] = rule.DescribeCondition();
                    AddRuleLogInfo(info, rule, ruleIndex, rateLimitKey, null);
                    hitDelays?.Clear();
                    decisions.Clear();
                    decisions.Add(new LogicDecision(null, $"{module.Name}: 条件错误", SnapshotInfo(info), module.Name));
                    return true;
                }

                if (ruleMatches is not null && ruleMatches.TryGetValue(entry.Index, out var trackedMatch))
                    conditionMatched = trackedMatch;
                if (!conditionMatched)
                {
                    hitDelays?.Forget(rateLimitKey);
                    continue;
                }

                if (isCall)
                {
                    var callError = module.ExecutionPlan is { } plan ? plan.CallError(logicId, rule.CallTargetId)
                        : ModuleApl.CallError(module, logicId, rule.CallTargetId);
                    if (callError is not null || active.Contains(rule.CallTargetId ?? ""))
                    {
                        info["调用错误"] = callError ?? "不允许循环调用";
                        info["动作技能"] = $"{(ModuleApl.IsRun(rule) ? "运行" : "调用")}：{rule.CallTargetName}";
                        AddRuleLogInfo(info, rule, ruleIndex, rateLimitKey, null);
                        decisions.Add(new LogicDecision(null, $"{module.Name}: 次逻辑调用错误", SnapshotInfo(info), module.Name));
                        info.Remove("调用错误");
                        continue;
                    }
                    var target = module.ExecutionPlan is { } targets ? targets.SubLogics[rule.CallTargetId!]
                        : module.SubLogics.First(logic => logic.Id == rule.CallTargetId);
                    active.Add(target.Id);
                    var stop = EvaluateRules(target.Rules, target.Id, $"{path} → {target.Name}");
                    active.Remove(target.Id);
                    // 运行列表耗尽也结束整轮，由下一轮从主逻辑顶部重新判断，避免原地空转。
                    if (stop || ModuleApl.IsRun(rule)) return true;
                    continue;
                }

                var soundEventId = SoundConditions.UsesSound(rule)
                    && state.Values.TryGetValue("$soundEventId", out var eventValue) && eventValue is long eventId
                        ? eventId : 0L;
                if (ruleSoundEvents is not null && ruleSoundEvents.TryGetValue(entry.Index, out var trackedEventId))
                    soundEventId = trackedEventId;
                var sendOnce = soundEventId > 0;
                if (sendOnce && sentKeyRules is not null
                    && sentKeyRules.TryGetValue(rateLimitKey, out var sentEventId) && sentEventId == soundEventId)
                {
                    hitDelays?.Forget(rateLimitKey);
                    if (rule.MatchDelayMs is > 0 && rule.ContinueLogic is not true)
                    {
                        LockMatchedRule();
                        AddRuleLogInfo(info, rule, ruleIndex, rateLimitKey, null);
                        info["命中条件"] = rule.DescribeCondition();
                        info["动作技能"] = rule.Spell;
                        decisions.Add(new LogicDecision(null, $"{module.Name}: 持续命中（已发送）",
                            SnapshotInfo(info), module.Name));
                        return true;
                    }
                    continue;
                }
                if (ModuleSpecialActions.IsKeyPress(rule.Spell) && string.IsNullOrWhiteSpace(rule.Hotkey)) continue;

                if (ModuleSpecialActions.IsPauseSpell(rule.Spell))
                {
                    LockMatchedRule();
                    if (AddHitDelayWait(null))
                    {
                        if (rule.ContinueLogic is not true) return true;
                        continue;
                    }
                    hitDelays?.Forget(rateLimitKey);
                    info["命中条件"] = string.IsNullOrWhiteSpace(rule.DescribeCondition()) ? "始终" : rule.DescribeCondition();
                    info["动作技能"] = ModuleSpecialActions.PauseSpell;
                    info["动作按键"] = "-";
                    info["动作单位"] = "-";
                    AddRuleLogInfo(info, rule, ruleIndex, rateLimitKey, null);
                    decisions.Add(new LogicDecision(null, $"{module.Name}: 暂停", SnapshotInfo(info), module.Name));
                    return true;
                }

                var resolvedUnit = rule.Unit;
                if (!string.IsNullOrWhiteSpace(rule.UnitName))
                {
                    // 动态目标: 选择器没选中任何单位时跳过该规则(等同条件未命中)。
                    var slot = unitSlots.TryGetValue(rule.UnitName, out var s) ? s : null;
                    if (slot is null)
                    {
                        hitDelays?.Forget(rateLimitKey);
                        continue;
                    }

                    resolvedUnit = int.TryParse(slot, out var slotUnit) ? slotUnit : 0;
                }

                long? actionSpellId = null;
                var actionSpellName = rule.Spell.Trim();
                var isOneKeySpell = false;
                var isFailedItem = false;
                if (ModuleSpecialActions.IsFailedSpell(rule.Spell))
                {
                    actionSpellId = ModuleSpecialActions.GetFailedSpell(state, failedSpells);
                    if (actionSpellId is null)
                    {
                        hitDelays?.Forget(rateLimitKey);
                        continue;
                    }
                    if (!spellNames.TryGetValue(actionSpellId.Value, out actionSpellName))
                    {
                        hitDelays?.Forget(rateLimitKey);
                        continue;
                    }
                }
                else if (ModuleSpecialActions.IsFailedItem(rule.Spell))
                {
                    isFailedItem = true;
                    actionSpellId = ModuleSpecialActions.GetFailedItem(state, insertItems);
                    if (actionSpellId is null)
                    {
                        hitDelays?.Forget(rateLimitKey);
                        continue;
                    }
                    if (!itemNames.TryGetValue(actionSpellId.Value, out actionSpellName))
                    {
                        hitDelays?.Forget(rateLimitKey);
                        continue;
                    }
                }
                else if (ModuleSpecialActions.IsOneKeySpell(rule.Spell))
                {
                    isOneKeySpell = true;
                    actionSpellId = ModuleSpecialActions.GetOneKeySpell(state, oneKeySpells);
                    if (actionSpellId is null)
                    {
                        hitDelays?.Forget(rateLimitKey);
                        continue;
                    }
                    if (!spellNames.TryGetValue(actionSpellId.Value, out actionSpellName))
                    {
                        hitDelays?.Forget(rateLimitKey);
                        continue;
                    }

                    resolvedUnit = 0;
                }

                var resolvedMacroCondition = rule.MacroCondition;
                var hotkey = string.IsNullOrWhiteSpace(rule.Hotkey)
                    ? actionSpellId is { } id && !isFailedItem
                        ? keymap.GetHotkey(resolvedUnit, id, resolvedMacroCondition)
                        : keymap.GetHotkey(resolvedUnit, actionSpellName, resolvedMacroCondition)
                    : rule.Hotkey.Trim();
                if (isOneKeySpell
                    && string.IsNullOrWhiteSpace(rule.Hotkey)
                    && string.IsNullOrWhiteSpace(hotkey)
                    && actionSpellId is not null)
                {
                    hotkey = keymap.GetHotkey(ReservedUnit.None, actionSpellId.Value, MacroConditionText.NoChanneling);
                    if (!string.IsNullOrWhiteSpace(hotkey))
                    {
                        resolvedUnit = ReservedUnit.None;
                        resolvedMacroCondition = MacroConditionText.NoChanneling;
                    }
                }

                if (string.IsNullOrWhiteSpace(hotkey) || !KeySender.IsValidHotkey(hotkey))
                {
                    hitDelays?.Forget(rateLimitKey);
                    continue;
                }
                else
                {
                    LockMatchedRule();
                    if (AddHitDelayWait(hotkey))
                    {
                        if (rule.ContinueLogic is not true) return true;
                        continue;
                    }
                }

                var step = BuildStep(module, rule, hotkey, actionSpellName);
                info["命中条件"] = string.IsNullOrWhiteSpace(rule.Condition) ? "始终" : rule.Condition;
                info["动作技能"] = string.IsNullOrWhiteSpace(actionSpellName)
                    ? "-"
                    : actionSpellId is null ? actionSpellName : $"{actionSpellName} / {actionSpellId}";
                info["宏条件"] = string.IsNullOrWhiteSpace(resolvedMacroCondition)
                    ? "-"
                    : MacroConditionText.ToDisplayText(resolvedMacroCondition);
                info["动作按键"] = string.IsNullOrWhiteSpace(hotkey) ? "-" : hotkey;
                info["动作单位"] = string.IsNullOrWhiteSpace(rule.UnitName)
                    ? resolvedUnit.GetValueOrDefault()
                    : $"{rule.UnitName} → {resolvedUnit.GetValueOrDefault()}";
                AddRuleLogInfo(info, rule, ruleIndex, rateLimitKey, hotkey);
                decisions.Add(new LogicDecision(
                    hotkey,
                    step,
                    SnapshotInfo(info),
                    module.Name,
                    rule.DelayMs.GetValueOrDefault(),
                    rateLimitKey,
                    rule.LogicDelayMs.GetValueOrDefault(),
                    sendOnce,
                    soundEventId));
                if (rule.ContinueLogic is not true)
                {
                    return true;
                }

                void LockMatchedRule()
                {
                    if (rule.MatchDelayMs is > 0 && rule.ContinueLogic is not true)
                        matchTracker?.Lock(rateLimitKey);
                }

                bool AddHitDelayWait(string? actionHotkey)
                {
                    var remaining = hitDelays?.WaitRemaining(rateLimitKey, rule.HitDelayMs, soundEventId) ?? 0;
                    if (remaining <= 0) return false;
                    AddRuleLogInfo(info, rule, ruleIndex, rateLimitKey, actionHotkey);
                    info["命中条件"] = string.IsNullOrWhiteSpace(rule.DescribeCondition()) ? "始终" : rule.DescribeCondition();
                    info["动作技能"] = rule.Spell;
                    info["动作单位"] = rule.UnitName ?? rule.Unit?.ToString(CultureInfo.InvariantCulture) ?? "-";
                    info["延迟命中剩余"] = $"{remaining} ms";
                    decisions.Add(new LogicDecision(null, $"{module.Name}: 等待延迟命中 {remaining} ms",
                        SnapshotInfo(info), module.Name));
                    info.Remove("延迟命中剩余");
                    return true;
                }
            }
            return false;
        }

        if (decisions.Count > 0)
        {
            return decisions;
        }

        info["命中条件"] = "-";
        if (state.Values.TryGetValue("音量识别错误", out var volumeError))
        {
            info["音量识别错误"] = volumeError;
            return [new LogicDecision(null, $"{module.Name}: {volumeError}", SnapshotInfo(info), module.Name)];
        }
        if (state.Values.TryGetValue("声音识别错误", out var soundError))
        {
            info["声音识别错误"] = soundError;
            return [new LogicDecision(null, $"{module.Name}: {soundError}", SnapshotInfo(info), module.Name)];
        }
        return [new LogicDecision(null, $"{module.Name}: 无匹配规则", SnapshotInfo(info), module.Name)];
    }

    private static void AddRuleLogInfo(
        IDictionary<string, object?> info,
        ModuleRule rule,
        int ruleIndex,
        string rateLimitKey,
        string? hotkey)
    {
        info["动作按键"] = string.IsNullOrWhiteSpace(hotkey) ? "-" : hotkey;
        info["动作延迟"] = rule.DelayMs is > 0 ? $"{rule.DelayMs.Value} ms" : "-";
        info["逻辑延迟"] = rule.LogicDelayMs is > 0 ? $"{rule.LogicDelayMs.Value} ms" : "-";
        info["延迟命中"] = rule.HitDelayMs is > 0 ? $"{rule.HitDelayMs.Value} ms" : "-";
        info["持续命中"] = rule.MatchDelayMs is > 0 ? $"{rule.MatchDelayMs.Value} ms" : "-";
        info["继续逻辑"] = rule.ContinueLogic is true ? "是" : "-";
        info["规则编号"] = ruleIndex + 1;
        info["限流键"] = rateLimitKey;
    }

    private static Dictionary<string, object?> SnapshotInfo(IReadOnlyDictionary<string, object?> info)
        => new(info, StringComparer.Ordinal);

    // 把模块定义的动态单位/数量各解析一次, 写入当前帧 state.Values 供条件求值与目标解析使用。
    public static Dictionary<string, string?> ResolveDynamicFields(
        ModuleDefinition module,
        GameState state,
        IReadOnlyDictionary<long, int>? spellIndices = null,
        IReadOnlyDictionary<long, int>? itemIndices = null)
    {
        using var measurement = RuntimeMetrics.Measure("dynamic");
        if (IsDynamicFieldsResolved(module, state)
            && state.Values.TryGetValue("$units", out var existingUnitsObj)
            && existingUnitsObj is Dictionary<string, string?> existingUnits)
        {
            return existingUnits;
        }

        state.Values["$numberArrays"] = module.GetNumberArrays();
        var stages = module.ExecutionPlan?.Stages ?? new ModuleComputationStages(module);
        ApplyValueAdjustments(module, state, spellIndices, itemIndices,
            value => !value.IsCustom && !value.IsPostAdjustment && string.IsNullOrWhiteSpace(value.Formula), stages);
        var unitSlots = (module.ExecutionPlan?.Derived ?? new ModuleDerivedComputation(module)).Resolve(state, spellIndices, itemIndices);
        ApplyValueAdjustments(module, state, spellIndices, itemIndices,
            value => value.IsPostAdjustment && !value.IsCustom && string.IsNullOrWhiteSpace(value.Formula), stages);
        state.Values["$dynamicModuleId"] = module.Id;
        return unitSlots;
    }

    private static bool IsDynamicFieldsResolved(ModuleDefinition module, GameState state)
    {
        return state.Values.TryGetValue("$dynamicModuleId", out var value)
            && string.Equals(value?.ToString(), module.Id, StringComparison.OrdinalIgnoreCase);
    }

    private static void ApplyValueAdjustments(
        ModuleDefinition module,
        GameState state,
        IReadOnlyDictionary<long, int>? spellIndices,
        IReadOnlyDictionary<long, int>? itemIndices = null,
        Func<ModuleValueAdjustment, bool>? include = null,
        ModuleComputationStages? stages = null)
    {
        foreach (var adjustment in module.ValueAdjustments.Where(adjustment => adjustment.Enabled))
        {
            if (include is not null && !include(adjustment)) continue;
            if (string.IsNullOrWhiteSpace(adjustment.Field) || (module.ExecutionPlan is { } plan ? plan.AdjustmentErrors[adjustment] : stages?.AdjustmentError(adjustment)) is not null)
            {
                continue;
            }

            if (!ModuleConditionEvaluator.TryEvaluate(
                    adjustment.Condition,
                    state,
                    out var matched,
                    out _,
                    spellIndices: spellIndices,
                    itemIndices: itemIndices)
                || (!matched && !adjustment.IsConditionBoolean))
            {
                continue;
            }

            if (adjustment.TeammateTarget is not null)
                TeammateValueAdjustment.Apply(module, state, adjustment, matched);
            else
                ApplyValueAdjustment(state, adjustment, matched);
        }
    }

    private static bool ApplyValueAdjustment(GameState state, ModuleValueAdjustment adjustment, bool conditionMatched)
    {
        if (!string.IsNullOrWhiteSpace(adjustment.Formula))
        {
            if (!FormulaEvaluator.TryEvaluateInt(adjustment.Formula, state, out var value, out _))
            {
                return false;
            }

            SetDynamicValue(state, adjustment.Field, value);
            return true;
        }

        if (!adjustment.TryGetOperand(out var operand))
        {
            return false;
        }

        if (adjustment.EffectiveOperation == "=")
        {
            // “布尔值”直接保存本行条件的结果，未命中也必须覆盖为 false。
            return SetAdjustedValue(state, adjustment.Field,
                adjustment.IsConditionBoolean ? conditionMatched : operand, adjustment.IsCustom);
        }

        if (operand is not int number)
        {
            return false;
        }

        // 加减零无需写回状态，避免创建无变化的字段。
        if (number != 0)
        {
            var current = ModuleConditionEvaluator.ResolveValue(state, adjustment.Field);
            if (current is double seconds)
                return SetAdjustedValue(state, adjustment.Field,
                    adjustment.EffectiveOperation == "-" ? seconds - number : seconds + number, adjustment.IsCustom);
            var result = TryToInt(current, out var existing) ? existing : 0;
            result = adjustment.EffectiveOperation == "-" ? result - number : result + number;
            return SetAdjustedValue(state, adjustment.Field, result, adjustment.IsCustom);
        }
        return true;
    }

    private static bool SetAdjustedValue(GameState state, string field, object? value, bool isCustom)
    {
        var key = field.Trim();
        if (key.StartsWith("state.", StringComparison.OrdinalIgnoreCase))
        {
            key = key["state.".Length..];
        }
        // 对已有时间字段赋整数时也保留秒值类型，避免实时显示丢失精度标记。
        if (!isCustom && value is int wholeSeconds
            && ModuleConditionEvaluator.ResolveValue(state, field) is double)
            value = (double)wholeSeconds;
        if (isCustom)
        {
            GetOrCreateDynamicValues(state)[key] = value;
        }
        else if (key.StartsWith("auras.", StringComparison.OrdinalIgnoreCase))
        {
            GetOrCreateMutableDict(state, "auras")[key[(key.IndexOf('.') + 1)..]] = value;
        }
        else if (key.StartsWith("spells.", StringComparison.OrdinalIgnoreCase))
        {
            GetOrCreateMutableDict(state, "spells")[key[(key.IndexOf('.') + 1)..]] = value;
        }
        else if (state.Values.TryGetValue("$counts", out var countsObj)
                 && countsObj is Dictionary<string, int> counts && counts.ContainsKey(key))
        {
            if (value is int count)
            {
                counts[key] = count;
            }
            else
            {
                return false;
            }
        }
        else if (state.Values.TryGetValue("$unithealth", out var healthObj)
                 && healthObj is Dictionary<string, object?> health && health.ContainsKey(key))
        {
            health[key] = value;
        }
        else if (state.Values.TryGetValue("$dynamicvalues", out var dynamicObj)
                 && dynamicObj is Dictionary<string, object?> dynamicValues && dynamicValues.ContainsKey(key))
        {
            dynamicValues[key] = value;
        }
        else
        {
            state.Values[key] = value;
        }
        return true;
    }

    internal static void SetDynamicValue(GameState state, string field, object? value)
    {
        var key = field.Trim();
        if (key.Length == 0)
        {
            return;
        }

        if (key.StartsWith("auras.", StringComparison.OrdinalIgnoreCase))
        {
            GetOrCreateMutableDict(state, "auras")[key["auras.".Length..]] = value;
            return;
        }

        if (key.StartsWith("spells.", StringComparison.OrdinalIgnoreCase))
        {
            GetOrCreateMutableDict(state, "spells")[key["spells.".Length..]] = value;
            return;
        }

        GetOrCreateDynamicValues(state)[key] = value;
    }

    private static Dictionary<string, object?> GetOrCreateDynamicValues(GameState state)
    {
        if (state.Values.TryGetValue("$dynamicvalues", out var dynamicObj))
        {
            if (dynamicObj is Dictionary<string, object?> dynamicValues)
            {
                return dynamicValues;
            }

            if (dynamicObj is IReadOnlyDictionary<string, object?> existingValues)
            {
                var copiedValues = new Dictionary<string, object?>(existingValues, StringComparer.Ordinal);
                state.Values["$dynamicvalues"] = copiedValues;
                return copiedValues;
            }
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        state.Values["$dynamicvalues"] = values;
        return values;
    }

    private static Dictionary<string, object?> GetOrCreateMutableDict(GameState state, string dictKey)
    {
        if (state.Values.TryGetValue(dictKey, out var obj))
        {
            if (obj is Dictionary<string, object?> mutable)
            {
                return mutable;
            }

            if (obj is IReadOnlyDictionary<string, object?> readOnly)
            {
                var copy = new Dictionary<string, object?>(readOnly, StringComparer.Ordinal);
                state.Values[dictKey] = copy;
                return copy;
            }
        }

        var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
        state.Values[dictKey] = dict;
        return dict;
    }

    private static Dictionary<string, object?> CreateInfo(ModuleDefinition module, GameState state)
    {
        return new Dictionary<string, object?>
        {
            ["模块"] = module.Name,
            ["职业"] = module.Match.ClassId?.ToString() ?? "*",
            ["专精"] = module.Match.SpecId?.ToString() ?? "*",
            ["队伍类型"] = state.GetInt("队伍类型"),
            ["英雄天赋"] = state.GetInt("英雄天赋"),
            ["规则数"] = ModuleApl.Entries(module).Count()
        };
    }

    private static bool TryToInt(object? value, out int number)
    {
        switch (value)
        {
            case int i:
                number = i;
                return true;
            case long l:
                number = (int)l;
                return true;
            case double d:
                number = (int)d;
                return true;
            case decimal m:
                number = (int)m;
                return true;
            case bool b:
                number = b ? 1 : 0;
                return true;
            case string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                || int.TryParse(s, NumberStyles.Integer, CultureInfo.CurrentCulture, out parsed):
                number = parsed;
                return true;
            default:
                number = 0;
                return false;
        }
    }

    private static string BuildStep(ModuleDefinition module, ModuleRule rule, string? hotkey, string? actionSpell)
    {
        if (!string.IsNullOrWhiteSpace(rule.Step))
        {
            return $"{module.Name}: {rule.Step.Trim()}";
        }

        if (!string.IsNullOrWhiteSpace(rule.Spell))
        {
            var spell = string.IsNullOrWhiteSpace(actionSpell) ? rule.Spell.Trim() : actionSpell.Trim();
            return string.IsNullOrWhiteSpace(hotkey)
                ? $"{module.Name}: 未找到按键 {spell}"
                : $"{module.Name}: 施放 {spell}";
        }

        return string.IsNullOrWhiteSpace(hotkey)
            ? $"{module.Name}: 命中规则"
            : $"{module.Name}: 发送 {hotkey}";
    }
}

