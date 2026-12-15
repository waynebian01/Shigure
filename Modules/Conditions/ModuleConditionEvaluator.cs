using System.Globalization;
using System.Text.RegularExpressions;

namespace Core;

public static class ModuleConditionEvaluator
{
    private static readonly Regex InRegex = new(
        @"^\s*(?<field>.+?)\s+(?<op>not\s+in|in)(?:\s*\((?<value>.*?)\)|\s+(?<array>[^\s(),&|]+))\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ComparisonRegex = new(
        @"^\s*(?<field>.+?)\s*(?<op>==|!=|>=|<=|>|<)\s*(?<value>.+?)\s*$",
        RegexOptions.Compiled);

    private sealed record TermSyntax(string Text, Match In, Match Comparison, string InOperator, object? Literal,
        IReadOnlyList<object?> List, string? LeftFormula, string? RightFormula, bool LeftAnyTimeline, bool RightAnyTimeline);
    private sealed record NodeSyntax(ConditionNodeKind Kind, TermSyntax? Term, NodeSyntax[] Children);
    private sealed record ConditionSyntax(string[] References, NodeSyntax Root, bool AnyTimeline, string? Error);
    private static readonly BoundedCache<string, ConditionSyntax> Syntax = new(4096, CompileSyntax);
    private static readonly BoundedCache<(string Expression, int Slot), string> BoundCalculations = new(2048, key =>
        Regex.Replace(key.Expression, @"\btimeline\.any\.(spellID|remaining)\b", match =>
            match.Groups[1].Value.Equals("remaining", StringComparison.OrdinalIgnoreCase)
                ? EncounterTimelineStateLayout.RemainingField(key.Slot) : EncounterTimelineStateLayout.SpellIdField(key.Slot),
            RegexOptions.IgnoreCase));

    private static ConditionSyntax CompileSyntax(string expression)
    {
        if (!ConditionTree.TryParse(expression, out var tree, out var error))
            return new([], new(ConditionNodeKind.All, null, []), false, error);
        var terms = new List<TermSyntax>();
        NodeSyntax CompileNode(ConditionNode node)
        {
            if (node.Kind != ConditionNodeKind.Comparison)
                return new(node.Kind, null, node.Children.Select(CompileNode).ToArray());
            var text = node.OriginalText ?? ConditionTree.Build(node);
            var inMatch = InRegex.Match(text);
            var comparison = ComparisonRegex.Match(text);
            var leftFormula = comparison.Success && ConditionCalculation.TryUnwrap(comparison.Groups["field"].Value, out var left)
                ? left : null;
            var rightFormula = comparison.Success && ConditionCalculation.TryUnwrap(comparison.Groups["value"].Value, out var right)
                ? right : null;
            var term = new TermSyntax(text, inMatch, comparison,
                inMatch.Success ? NormalizeOperator(inMatch.Groups["op"].Value) : "",
                comparison.Success ? ParseLiteral(comparison.Groups["value"].Value.Trim()) : null,
                inMatch.Success && !inMatch.Groups["array"].Success
                    ? ParseListLiterals(inMatch.Groups["value"].Value) : [], leftFormula, rightFormula,
                leftFormula is not null && FormulaEvaluator.ReferencedFields(leftFormula).Any(EncounterTimelineStateLayout.IsAnyField),
                rightFormula is not null && FormulaEvaluator.ReferencedFields(rightFormula).Any(EncounterTimelineStateLayout.IsAnyField));
            terms.Add(term);
            return new(node.Kind, term, []);
        }
        var root = CompileNode(tree);
        var references = ReferencedFieldsUncached(terms).Distinct(StringComparer.Ordinal).ToArray();
        return new(references, root, references.Any(EncounterTimelineStateLayout.IsAnyField), null);
    }

    internal static void Prepare(string expression) => _ = Syntax.Get(expression);
    internal static IEnumerable<string> ReferencedFields(string? expression) => Syntax.Get(expression ?? "").References;

    private static IEnumerable<string> ReferencedFieldsUncached(IEnumerable<TermSyntax> terms)
    {
        foreach (var term in terms)
        {
            var inMatch = term.In;
            if (inMatch.Success)
            {
                var inField = inMatch.Groups["field"].Value.Trim();
                if (!ConditionOperand.TryNumber(inField, out _)) yield return inField;
                continue;
            }
            var comparison = term.Comparison;
            if (!comparison.Success)
            {
                var field = term.Text.Trim().TrimStart('!').Trim();
                if (field.Length > 0) yield return field;
                continue;
            }
            var left = comparison.Groups["field"].Value.Trim();
            if (ConditionCalculation.TryUnwrap(left, out var leftFormula))
            {
                foreach (var reference in FormulaEvaluator.ReferencedFields(leftFormula)) yield return reference;
            }
            else if (!ConditionOperand.TryNumber(left, out _)) yield return left;
            var right = comparison.Groups["value"].Value.Trim();
            if (ConditionCalculation.TryUnwrap(right, out var rightFormula))
            {
                foreach (var reference in FormulaEvaluator.ReferencedFields(rightFormula)) yield return reference;
                continue;
            }
            if (ConditionOperand.TryReference(right, out var explicitReference))
            {
                yield return explicitReference;
                continue;
            }
            if (!SpellIdConditionFields.Contains(left) && !ItemIdConditionFields.Contains(left)
                && left is not (BuiltinConditionFields.SoundRecognition or "state.声音识别")
                && !right.StartsWith('"') && !right.StartsWith('\'') && ParseLiteral(right) is string name)
                yield return name;
        }
    }

    public static bool TryEvaluate(
        string? expression,
        GameState state,
        out bool matched,
        out string? error,
        IReadOnlyDictionary<int, long>? failedSpells = null,
        IReadOnlyDictionary<long, int>? spellIndices = null,
        IReadOnlyDictionary<long, int>? itemIndices = null,
        IReadOnlyDictionary<int, long>? insertItems = null,
        Func<string, (bool Success, bool Matched, string? Error)>? ruleResolver = null)
    {
        if (!HasAnyTimelineReference(expression))
            return TryEvaluateBound(expression, state, out matched, out error,
                failedSpells, spellIndices, itemIndices, insertItems, null, ruleResolver);
        matched = false;
        error = null;
        foreach (var slot in TimelineCandidates(state))
        {
            if (!TryEvaluateBound(expression, state, out matched, out error,
                    failedSpells, spellIndices, itemIndices, insertItems, slot, ruleResolver)) return false;
            if (matched) return true;
        }
        return true;
    }

    private static bool TryEvaluateBound(
        string? expression,
        GameState state,
        out bool matched,
        out string? error,
        IReadOnlyDictionary<int, long>? failedSpells,
        IReadOnlyDictionary<long, int>? spellIndices,
        IReadOnlyDictionary<long, int>? itemIndices,
        IReadOnlyDictionary<int, long>? insertItems,
        int? timelineSlot, Func<string, (bool Success, bool Matched, string? Error)>? ruleResolver)
    {
        matched = false;
        error = null;

        if (string.IsNullOrWhiteSpace(expression))
        {
            matched = true;
            return true;
        }

        var syntax = Syntax.Get(expression);
        if (syntax.Error is { } syntaxError)
        {
            error = syntaxError;
            return false;
        }
        foreach (var reference in syntax.References)
        {
            if (ModuleDerivedComputation.UnavailableReference(state, reference) is not { } unavailable) continue;
            error = $"引用字段“{reference}”不可用：{unavailable}";
            return false;
        }

        return TryEvaluateNode(syntax.Root, state, out matched, out error,
            failedSpells, spellIndices, itemIndices, insertItems, timelineSlot, ruleResolver);
    }

    private static bool TryEvaluateNode(NodeSyntax node, GameState state, out bool matched, out string? error,
        IReadOnlyDictionary<int, long>? failedSpells, IReadOnlyDictionary<long, int>? spellIndices,
        IReadOnlyDictionary<long, int>? itemIndices, IReadOnlyDictionary<int, long>? insertItems, int? timelineSlot,
        Func<string, (bool Success, bool Matched, string? Error)>? ruleResolver)
    {
        if (node.Term is { } term)
            return TryEvaluateTerm(term, state, out matched, out error,
                failedSpells, spellIndices, itemIndices, insertItems, timelineSlot, ruleResolver);
        error = null;
        matched = node.Kind == ConditionNodeKind.All;
        foreach (var child in node.Children)
        {
            if (!TryEvaluateNode(child, state, out var childMatched, out error,
                    failedSpells, spellIndices, itemIndices, insertItems, timelineSlot, ruleResolver))
            {
                matched = false;
                return false;
            }
            if (node.Kind == ConditionNodeKind.Not) { matched = !childMatched; return true; }
            if (node.Kind == ConditionNodeKind.Any && childMatched) { matched = true; return true; }
            if (node.Kind == ConditionNodeKind.All && !childMatched) { matched = false; return true; }
        }
        return true;
    }

    // 完整规则条件由同一表达式求值，时间轴引用始终绑定同一事件。
    public static bool TryEvaluateRule(
        ModuleRule rule,
        GameState state,
        out bool matched,
        out string? error,
        IReadOnlyDictionary<int, long>? failedSpells = null,
        IReadOnlyDictionary<long, int>? spellIndices = null,
        IReadOnlyDictionary<long, int>? itemIndices = null,
        IReadOnlyDictionary<int, long>? insertItems = null, ModuleDefinition? module = null)
        => ModuleRuleReferences.Evaluate(rule, module, state, out matched, out error,
            failedSpells, spellIndices, itemIndices, insertItems);

    private static IEnumerable<int?> TimelineCandidates(GameState state)
    {
        var found = false;
        for (var slot = 1; slot <= EncounterTimelineStateLayout.SlotCount; slot++)
        {
            if (state.GetInt(EncounterTimelineStateLayout.SpellIdField(slot)) <= 0) continue;
            found = true;
            yield return slot;
        }
        // 无事件时仍求值一次：任意时间轴项不命中，普通「或」分支仍可成立。
        if (!found) yield return null;
    }

    private static bool HasAnyTimelineReference(string? expression) => Syntax.Get(expression ?? "").AnyTimeline;

    public static bool TryResolveInt(GameState state, string fieldName, out int value)
    {
        if (TryResolveDouble(state, fieldName, out var number))
        {
            value = (int)number;
            return true;
        }

        value = 0;
        return false;
    }

    public static bool TryResolveDouble(GameState state, string fieldName, out double value)
        => TryToDouble(ResolveValue(state, fieldName), out value);

    private static bool IsAbsentAuraValue(GameState state, string fieldName)
    {
        var key = fieldName.Trim();
        var presenceKey = key.EndsWith(".value", StringComparison.Ordinal)
            ? key[..^SpellFieldKey.AuraValue.Length] + SpellFieldKey.AuraExists
            : key.StartsWith("nameplates.", StringComparison.Ordinal) ? key + "存在" : "";
        return presenceKey.Length > 0 && ResolveValue(state, presenceKey) is int exists && exists == 0;
    }

    private static bool TryEvaluateTerm(
        TermSyntax term,
        GameState state,
        out bool matched,
        out string? error,
        IReadOnlyDictionary<int, long>? failedSpells,
        IReadOnlyDictionary<long, int>? spellIndices,
        IReadOnlyDictionary<long, int>? itemIndices,
        IReadOnlyDictionary<int, long>? insertItems,
        int? timelineSlot, Func<string, (bool Success, bool Matched, string? Error)>? ruleResolver)
    {
        matched = false;
        error = null;
        if (term.Comparison.Success && ModuleRuleReferences.IsReference(term.Comparison.Groups["field"].Value.Trim()))
        {
            var field = term.Comparison.Groups["field"].Value.Trim();
            if (ruleResolver is null) { error = $"规则引用“{field}”不可用。"; return false; }
            var result = ruleResolver(field);
            if (!result.Success) { error = result.Error; return false; }
            var ruleOp = term.Comparison.Groups["op"].Value;
            var value = term.Comparison.Groups["value"].Value.Trim();
            if (ruleOp != "==" || value is not ("0" or "1"))
            { error = "规则引用仅支持 == 0 或 == 1。"; return false; }
            matched = result.Matched == (value == "1");
            return true;
        }
        var trimmed = term.Text;
        if (trimmed.Length == 0)
        {
            matched = true;
            return true;
        }

        var inMatch = term.In;
        if (inMatch.Success)
        {
            var inField = inMatch.Groups["field"].Value.Trim();
            if (ItemIdConditionFields.Contains(inField))
            {
                error = $"{inField} 仅支持 == 或 != 判断。";
                return false;
            }

            var inLeft = ConditionOperand.TryNumber(inField, out var inNumber) ? inNumber
                : ResolveValue(state, inField, failedSpells, insertItems, timelineSlot);
            if (inLeft is null && IsAbsentAuraValue(state, inField)) inLeft = 0;
            if (inLeft is null && (inField is BuiltinConditionFields.VolumeRecognition or "state.音量识别"
                || IsStructuredSpellReference(inField)
                || NameplateStateLayout.IsComputedTtdField(inField)
                || NameplateStateLayout.IsCastCountdownField(inField)
                || EncounterTimelineStateLayout.IsAnyField(inField)))
            {
                matched = false;
                return true;
            }
            var inOp = term.InOperator;
            IReadOnlyList<object?> values;
            if (inMatch.Groups["array"].Success)
            {
                var arrayName = inMatch.Groups["array"].Value;
                if (!state.Values.TryGetValue("$numberArrays", out var arraysValue)
                    || arraysValue is not IReadOnlyDictionary<string, IReadOnlySet<long>> arrays
                    || !arrays.TryGetValue(arrayName, out var numbers))
                {
                    error = $"数组“{arrayName}”不存在。";
                    return false;
                }

                values = numbers.Select(number => (object?)number).ToArray();
            }
            else
            {
                values = term.List;
            }

            if (SpellIdConditionFields.Contains(inField))
            {
                // 玩家施法技能等字段保留本地索引协议；数组里存的仍是原始 spellID。
                if (spellIndices is null)
                {
                    matched = false;
                    return true;
                }
                var localIndices = new List<object?>();
                foreach (var value in values)
                {
                    if (TryToInt64(value, out var spellId)
                        && spellIndices.TryGetValue(spellId, out var localIndex))
                    {
                        localIndices.Add(localIndex);
                    }
                }
                values = localIndices;
            }
            return TryCompareIn(inLeft, inOp, values, out matched, out error);
        }

        var comparison = term.Comparison;
        if (!comparison.Success)
        {
            var invert = trimmed.StartsWith('!');
            var fieldName = invert ? trimmed[1..].Trim() : trimmed;
            var value = ResolveValue(state, fieldName, failedSpells, insertItems, timelineSlot);
            if (value is null && !IsAbsentAuraValue(state, fieldName)
                && (fieldName is BuiltinConditionFields.VolumeRecognition or "state.音量识别"
                || IsStructuredSpellReference(fieldName)
                || NameplateStateLayout.IsComputedTtdField(fieldName)
                || NameplateStateLayout.IsCastCountdownField(fieldName)
                || EncounterTimelineStateLayout.IsAnyField(fieldName)))
            {
                matched = false;
                return true;
            }
            matched = invert ? !IsTruthy(value) : IsTruthy(value);
            return true;
        }

        var comparisonField = comparison.Groups["field"].Value.Trim();
        var left = ConditionOperand.TryNumber(comparisonField, out var constant) ? constant
            : ResolveValue(state, comparisonField, failedSpells, insertItems, timelineSlot);
        if (term.LeftFormula is { } leftFormula)
        {
            if (timelineSlot is null && term.LeftAnyTimeline) return true;
            if (!TryEvaluateCalculation(leftFormula, state, term.LeftAnyTimeline ? timelineSlot : null, out var result, out error)) return false;
            left = result;
        }
        if (left is null && !IsAbsentAuraValue(state, comparisonField)
            && (comparisonField is BuiltinConditionFields.VolumeRecognition or "state.音量识别"
            || TimeValueEncoding.StateType(comparisonField) == TimeValueEncoding.PowerRegenTenths && term.Literal is not null
            || IsStructuredSpellReference(comparisonField)
            || NameplateStateLayout.IsComputedTtdField(comparisonField)
            || NameplateStateLayout.IsCastCountdownField(comparisonField)
            || EncounterTimelineStateLayout.IsAnyField(comparisonField)))
        {
            matched = false;
            return true;
        }
        var op = comparison.Groups["op"].Value;
        var rawRight = comparison.Groups["value"].Value.Trim();
        if (term.RightFormula is { } rightFormula)
        {
            if (timelineSlot is null && term.RightAnyTimeline) return true;
            if (!TryEvaluateCalculation(rightFormula, state, term.RightAnyTimeline ? timelineSlot : null, out var result, out error)) return false;
            if (left is null && IsAbsentAuraValue(state, comparisonField)) left = 0;
            return TryCompare(left, op, result, out matched, out error);
        }
        if (EncounterTimelineStateLayout.IsAnyField(rawRight)
            && ResolveValue(state, rawRight, failedSpells, insertItems, timelineSlot) is null) return true;
        if (ConditionOperand.TryReference(rawRight, out var rightField))
        {
            var fieldValue = ResolveValue(state, rightField, failedSpells, insertItems, timelineSlot);
            // 技能列表索引与目标施法的原始 ID 先统一，避免相同法术因编码不同而不相等。
            var comparableLeft = ComparableFieldValue(comparisonField, left, spellIndices, itemIndices);
            fieldValue = ComparableFieldValue(rightField, fieldValue, spellIndices, itemIndices);
            if (comparableLeft is null && IsAbsentAuraValue(state, comparisonField)) comparableLeft = 0;
            if (fieldValue is null && IsAbsentAuraValue(state, rightField)) fieldValue = 0;
            // 任一字段缺失时不命中，避免 null != 数值 意外放行。
            if (comparableLeft is null || fieldValue is null) return true;
            return TryCompare(comparableLeft, op, fieldValue, out matched, out error);
        }
        var right = term.Literal;
        // 光环数值比较把未命中视为 0；显式 null 比较仍能观察真实缺失状态。
        if (left is null && TryToDouble(right, out _) && IsAbsentAuraValue(state, comparisonField)) left = 0;
        if (comparisonField is BuiltinConditionFields.SoundRecognition or "state.声音识别")
        {
            if (op != "==")
            {
                error = "声音识别仅支持 == 音效名称。";
                return false;
            }
            matched = left is string detected && detected.Length > 0
                && string.Equals(detected, right?.ToString(), StringComparison.Ordinal);
            return true;
        }
        if (SpellIdConditionFields.Contains(comparisonField))
        {
            if (op is not ("==" or "!="))
            {
                error = $"{comparisonField} 仅支持 == 或 != 判断。";
                return false;
            }

            if (!TryToInt64(right, out var spellId)
                || spellIndices is null
                || !spellIndices.TryGetValue(spellId, out var localIndex))
            {
                matched = false;
                return true;
            }

            right = localIndex;
        }
        else if (ItemIdConditionFields.Contains(comparisonField))
        {
            if (op is not ("==" or "!="))
            {
                error = $"{comparisonField} 仅支持 == 或 != 判断。";
                return false;
            }

            if (!TryToInt64(right, out var itemId)
                || itemIndices is null
                || !itemIndices.TryGetValue(itemId, out var localItemIndex))
            {
                matched = false;
                return true;
            }

            right = localItemIndex;
        }
        else if (TryResolveValueReference(state, left, rawRight, right, failedSpells, insertItems, timelineSlot, out var referenced))
        {
            right = referenced;
        }

        return TryCompare(left, op, right, out matched, out error);
    }

    private static object? ComparableFieldValue(string name, object? value,
        IReadOnlyDictionary<long, int>? spellIndices, IReadOnlyDictionary<long, int>? itemIndices)
    {
        if (!SpellIdConditionFields.Contains(name) && !ItemIdConditionFields.Contains(name)) return value;
        if (!TryToInt64(value, out var index)) return null;
        if (index == 0) return 0L;
        var indices = SpellIdConditionFields.Contains(name) ? spellIndices : itemIndices;
        if (indices is null) return null;
        foreach (var pair in indices)
            if (pair.Value == index) return pair.Key;
        return null;
    }

    private static bool TryEvaluateCalculation(string expression, GameState state, int? timelineSlot,
        out double result, out string? error)
    {
        // 任意时间轴的读取沿用整条规则当前绑定的同一个事件。
        var bound = timelineSlot is { } slot ? BoundCalculations.Get((expression, slot)) : expression;
        return FormulaEvaluator.TryEvaluateDouble(bound, state, out result, out error);
    }

    // 比较式右侧允许引用另一个数值字段(如动态单位的数量), 让 "无痛敌人 <= 有效敌人数量" 这类字段间比较可用。
    // 仅当右侧是未加引号、也未被解析成数字/布尔/空的裸名称, 且能解析出数值时才替换; 否则保持原有字面量语义。
    private static bool TryResolveValueReference(
        GameState state,
        object? left,
        string rawValue,
        object? literal,
        IReadOnlyDictionary<int, long>? failedSpells,
        IReadOnlyDictionary<int, long>? insertItems,
        int? timelineSlot,
        out object? value)
    {
        value = null;
        // 字符串状态和未解析字段保持字面量语义；数字/布尔可引用同类字段。
        if (left is null
            || !TryToDouble(left, out _)
            || literal is not string name
            || name.Length == 0
            || rawValue.StartsWith('"')
            || rawValue.StartsWith('\''))
        {
            return false;
        }

        var resolved = ResolveValue(state, name, failedSpells, insertItems, timelineSlot);
        // 布尔字段按 1/0 参与数值字段比较。
        if (resolved is null || !TryToDouble(resolved, out _))
        {
            return false;
        }

        value = resolved;
        return true;
    }

    private static bool IsStructuredSpellReference(string fieldName)
    {
        if (SpellFieldKey.TryParseSpell(fieldName, out _, out _)
            || SpellFieldKey.TryParseAura(fieldName, out _, out _, out _))
        {
            return true;
        }

        var key = SpellFieldKey.StripRoot(fieldName);
        if (key.StartsWith("auras.", StringComparison.OrdinalIgnoreCase)
            && PlayerDebuffLayout.TryDescribe(key["auras.".Length..], out _, out _)) return true;
        return Regex.IsMatch(key, @"(?:^|\.)auras\.\d+\.(?:value|apps)$", RegexOptions.IgnoreCase);
    }

    private static bool TryToInt64(object? value, out long number)
    {
        switch (value)
        {
            case long longValue:
                number = longValue;
                return true;
            case int intValue:
                number = intValue;
                return true;
            case double doubleValue when doubleValue >= long.MinValue
                                         && doubleValue <= long.MaxValue
                                         && Math.Abs(doubleValue % 1) < double.Epsilon:
                number = (long)doubleValue;
                return true;
            case string text when long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed):
                number = parsed;
                return true;
            default:
                number = 0;
                return false;
        }
    }

    internal static object? ResolveValue(
        GameState state,
        string fieldName,
        IReadOnlyDictionary<int, long>? failedSpells = null,
        IReadOnlyDictionary<int, long>? insertItems = null,
        int? timelineSlot = null)
    {
        if (fieldName.Trim() is "始终命中" or "state.始终命中") return true;
        if (ModuleDerivedComputation.UnavailableReference(state, fieldName) is not null) return null;
        var key = fieldName.Trim();
        if (key.StartsWith("state.", StringComparison.OrdinalIgnoreCase))
        {
            key = key["state.".Length..];
        }

        if (EncounterTimelineStateLayout.IsAnyField(key))
        {
            if (timelineSlot is not { } slot) return null;
            EncounterTimelineStateLayout.TryParseField(key, out _, out var remaining);
            return state.GetValue(remaining ? EncounterTimelineStateLayout.RemainingField(slot)
                : EncounterTimelineStateLayout.SpellIdField(slot));
        }

        if (key.StartsWith("spells.", StringComparison.OrdinalIgnoreCase))
        {
            return state.Spells.TryGetValue(key["spells.".Length..], out var value) ? value : null;
        }

        if (key.StartsWith("auras.", StringComparison.OrdinalIgnoreCase))
        {
            return state.Auras.TryGetValue(key["auras.".Length..], out var value) ? value : null;
        }

        if (ModuleSpecialActions.IsFailedSpell(key))
        {
            return ModuleSpecialActions.GetFailedSpell(state, failedSpells);
        }

        if (ModuleSpecialActions.IsFailedItem(key))
        {
            return ModuleSpecialActions.GetFailedItem(state, insertItems);
        }

        if (key.StartsWith("group.", StringComparison.OrdinalIgnoreCase))
        {
            var parts = key.Split('.', 3);
            if (parts.Length == 3
                && state.Group.TryGetValue(parts[1], out var unit)
                && unit.TryGetValue(parts[2], out var value))
            {
                return value;
            }

            return null;
        }

        // 数量字段(整名匹配): 如 低血量人数。
        if (state.Values.TryGetValue("$counts", out var countsObj)
            && countsObj is Dictionary<string, int> counts
            && counts.TryGetValue(key, out var countValue))
        {
            return countValue;
        }

        // 生命值名(整名匹配): 动态单位的 生命值 直接命名, 如 最低血量 < 50。未解析返回 null。
        if (state.Values.TryGetValue("$unithealth", out var healthObj)
            && healthObj is Dictionary<string, object?> unitHealth
            && unitHealth.TryGetValue(key, out var healthValue))
        {
            return healthValue;
        }

        // 动态单位字段引用: <单位名>.<字段>, 解析槽位后读 group[槽位][字段]; 单位未解析返回 null。
        var dot = key.IndexOf('.');
        if (dot > 0
            && state.Values.TryGetValue("$units", out var unitsObj)
            && unitsObj is Dictionary<string, string?> units)
        {
            var unitName = key[..dot];
            if (units.TryGetValue(unitName, out var slot))
            {
                if (slot is null)
                {
                    return null;
                }

                var field = key[(dot + 1)..];
                return state.Group.TryGetValue(slot, out var member) && member.TryGetValue(field, out var value)
                    ? value
                    : null;
            }
        }

        // 裸单位名作为存在性布尔: 解析到槽位即 true。
        if (state.Values.TryGetValue("$units", out var unitsObj2)
            && unitsObj2 is Dictionary<string, string?> units2
            && units2.TryGetValue(key, out var bareSlot))
        {
            return bareSlot is not null;
        }

        if (state.Values.TryGetValue("$dynamicvalues", out var dynamicObj)
            && dynamicObj is IReadOnlyDictionary<string, object?> dynamicValues
            && dynamicValues.TryGetValue(key, out var dynamicValue))
        {
            return dynamicValue;
        }

        if (TraitsLayout.TryParseRankField(key, out var traitSpellId))
        {
            if (state.TraitRanks.TryGetValue(traitSpellId, out var rank))
            {
                return rank;
            }

            return state.Values.ContainsKey(TraitsLayout.CountField) ? 0 : null;
        }

        return state.GetValue(key);
    }

    private static object? ParseLiteral(string value)
    {
        var text = value.Trim();
        if ((text.StartsWith('"') && text.EndsWith('"')) || (text.StartsWith('\'') && text.EndsWith('\'')))
        {
            return text[1..^1];
        }

        return text.ToLowerInvariant() switch
        {
            "null" or "nil" or "空" => null,
            "true" or "yes" or "是" => true,
            "false" or "no" or "否" => false,
            _ => TryParseNumber(text, out var number) ? number : text
        };
    }

    private static bool TryCompare(object? left, string op, object? right, out bool matched, out string? error)
    {
        matched = false;
        error = null;

        if (TryToDouble(left, out var leftNumber) && TryToDouble(right, out var rightNumber))
        {
            matched = op switch
            {
                "==" => leftNumber == rightNumber,
                "!=" => leftNumber != rightNumber,
                ">" => leftNumber > rightNumber,
                ">=" => leftNumber >= rightNumber,
                "<" => leftNumber < rightNumber,
                "<=" => leftNumber <= rightNumber,
                _ => false
            };
            return true;
        }

        if (op is "==" or "!=")
        {
            var equals = string.Equals(FormatComparable(left), FormatComparable(right), StringComparison.OrdinalIgnoreCase);
            matched = op == "==" ? equals : !equals;
            return true;
        }

        // 关系比较(> < >= <=)遇到非数字/缺失值(如未解析的动态单位字段)时不报错, 视为不命中, 继续判断下一条规则。
        matched = false;
        return true;
    }

    private static bool TryCompareIn(object? left, string op, IReadOnlyList<object?> values, out bool matched, out string? error)
    {
        matched = false;
        error = null;

        foreach (var value in values)
        {
            if (!TryCompare(left, "==", value, out var equals, out error))
            {
                return false;
            }

            if (equals)
            {
                matched = op == "in";
                return true;
            }
        }

        matched = op == "not in";
        return true;
    }

    private static IReadOnlyList<object?> ParseListLiterals(string value)
    {
        var values = new List<object?>();
        foreach (var item in SplitList(value))
        {
            var trimmed = item.Trim();
            if (trimmed.Length > 0)
            {
                values.Add(ParseLiteral(trimmed));
            }
        }

        return values;
    }

    private static IEnumerable<string> SplitList(string value)
    {
        var start = 0;
        var quote = '\0';
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (quote != '\0')
            {
                if (ch == '\\' && i + 1 < value.Length) i++;
                else if (ch == quote && ConditionTree.IsQuoteEnd(value, i))
                {
                    quote = '\0';
                }

                continue;
            }

            if (ch is '"' or '\'' && ConditionTree.IsQuoteStart(value, i))
            {
                quote = ch;
                continue;
            }

            if (ch == ',')
            {
                yield return value[start..i];
                start = i + 1;
            }
        }

        yield return value[start..];
    }

    private static string NormalizeOperator(string op)
    {
        return Regex.Replace(op.Trim().ToLowerInvariant(), @"\s+", " ");
    }

    private static bool IsTruthy(object? value)
    {
        return value switch
        {
            null => false,
            bool b => b,
            int i => i != 0,
            long l => l != 0,
            double d => Math.Abs(d) > double.Epsilon,
            string s => !string.IsNullOrWhiteSpace(s)
                && !string.Equals(s, "0", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(s, "false", StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    private static bool TryParseNumber(string text, out double value)
    {
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
    }

    private static bool TryToDouble(object? value, out double number)
    {
        switch (value)
        {
            case int i:
                number = i;
                return true;
            case long l:
                number = l;
                return true;
            case double d:
                number = d;
                return true;
            case bool b:
                number = b ? 1 : 0;
                return true;
            case string s:
                return TryParseNumber(s, out number);
            default:
                number = 0;
                return false;
        }
    }

    private static string FormatComparable(object? value)
    {
        return value switch
        {
            null => string.Empty,
            bool b => b ? "true" : "false",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }
}
