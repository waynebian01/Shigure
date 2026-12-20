using System.Globalization;
using System.Text.RegularExpressions;

namespace Core;

public static class ModuleConditionEvaluator
{
    private static readonly Regex MemberAuraRegex = new(
        @"(?:^|\.)auras\.\d+\.(?:value|apps)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private sealed record TermSyntax(
        string Text,
        bool IsIn,
        bool IsComparison,
        string Field,
        string Op,
        string RawValue,
        string? ArrayName,
        bool IsRuleRef,
        bool IsItemIdField,
        bool IsSpellIdField,
        bool IsSoundField,
        bool IsMissingFalseField,
        bool IsPowerRegenTenths,
        string AbsentAuraPresenceKey,
        bool HasFieldNumber,
        double FieldNumber,
        string? ExplicitRightField,
        bool RightAnyTimelineField,
        bool Invert,
        object? Literal,
        IReadOnlyList<object?> List,
        string? LeftFormula,
        string? RightFormula,
        bool LeftAnyTimeline,
        bool RightAnyTimeline);
    private sealed record NodeSyntax(ConditionNodeKind Kind, TermSyntax? Term, NodeSyntax[] Children);
    private sealed record ConditionSyntax(string[] References, NodeSyntax Root, bool AnyTimeline, bool HasRuleReferences, string? Error);
    private static readonly BoundedCache<string, ConditionSyntax> Syntax = new(4096, CompileSyntax);
    private static readonly BoundedCache<(string Expression, int Slot), string> BoundCalculations = new(2048, key =>
        Regex.Replace(key.Expression, @"\btimeline\.any\.(spellID|remaining)\b", match =>
            match.Groups[1].Value.Equals("remaining", StringComparison.OrdinalIgnoreCase)
                ? EncounterTimelineStateLayout.RemainingField(key.Slot) : EncounterTimelineStateLayout.SpellIdField(key.Slot),
            RegexOptions.IgnoreCase));

    private static string ComputeAbsentAuraPresenceKey(string fieldName)
    {
        var key = fieldName.Trim();
        return key.EndsWith(".value", StringComparison.Ordinal)
            ? key[..^SpellFieldKey.AuraValue.Length] + SpellFieldKey.AuraExists
            : key.StartsWith("nameplates.", StringComparison.Ordinal) ? key + "存在" : string.Empty;
    }

    private static bool ComputeIsMissingFalseField(string fieldName)
        => fieldName is BuiltinConditionFields.VolumeRecognition or "state.音量识别"
            || IsStructuredSpellReference(fieldName)
            || NameplateStateLayout.IsComputedTtdField(fieldName)
            || NameplateStateLayout.IsCastCountdownField(fieldName)
            || EncounterTimelineStateLayout.IsAnyField(fieldName);

    private static ConditionSyntax CompileSyntax(string expression)
    {
        if (!ConditionTree.TryParse(expression, out var tree, out var error))
            return new([], new(ConditionNodeKind.All, null, []), false, false, error);
        var terms = new List<TermSyntax>();
        NodeSyntax CompileNode(ConditionNode node)
        {
            if (node.Kind != ConditionNodeKind.Comparison)
                return new(node.Kind, null, node.Children.Select(CompileNode).ToArray());
            var text = node.OriginalText ?? ConditionTree.Build(node);
            var inMatch = ConditionExpression.InRegex.Match(text);
            var comparison = inMatch.Success ? Match.Empty : ConditionExpression.ComparisonRegex.Match(text);
            string field;
            string op;
            string rawValue;
            string? arrayName = null;
            var invert = false;
            if (inMatch.Success)
            {
                field = inMatch.Groups["field"].Value.Trim();
                op = ConditionExpression.NormalizeOperator(inMatch.Groups["op"].Value);
                rawValue = inMatch.Groups["value"].Value;
                if (inMatch.Groups["array"].Success) arrayName = inMatch.Groups["array"].Value;
            }
            else if (comparison.Success)
            {
                field = comparison.Groups["field"].Value.Trim();
                op = comparison.Groups["op"].Value;
                rawValue = comparison.Groups["value"].Value.Trim();
            }
            else
            {
                invert = text.StartsWith('!');
                field = invert ? text[1..].Trim() : text.Trim();
                op = string.Empty;
                rawValue = string.Empty;
            }

            var leftFormula = comparison.Success && ConditionCalculation.TryUnwrap(field, out var left)
                ? left : null;
            var rightFormula = comparison.Success && ConditionCalculation.TryUnwrap(rawValue, out var right)
                ? right : null;
            var fieldNumber = 0d;
            var hasFieldNumber = (inMatch.Success || comparison.Success) && ConditionOperand.TryNumber(field, out fieldNumber);
            var explicitRightField = comparison.Success && rightFormula is null && ConditionOperand.TryReference(rawValue, out var rf)
                ? rf : null;
            var term = new TermSyntax(
                text,
                inMatch.Success,
                comparison.Success,
                field,
                op,
                rawValue,
                arrayName,
                comparison.Success && ModuleRuleReferences.IsReference(field),
                ItemIdConditionFields.Contains(field),
                SpellIdConditionFields.Contains(field),
                field is BuiltinConditionFields.SoundRecognition or "state.声音识别",
                ComputeIsMissingFalseField(field),
                comparison.Success && TimeValueEncoding.StateType(field) == TimeValueEncoding.PowerRegenTenths,
                ComputeAbsentAuraPresenceKey(field),
                hasFieldNumber,
                fieldNumber,
                explicitRightField,
                comparison.Success && EncounterTimelineStateLayout.IsAnyField(rawValue),
                invert,
                comparison.Success ? ParseLiteral(rawValue) : null,
                inMatch.Success && arrayName is null ? ParseListLiterals(rawValue) : [],
                leftFormula,
                rightFormula,
                leftFormula is not null && FormulaEvaluator.ReferencedFields(leftFormula).Any(EncounterTimelineStateLayout.IsAnyField),
                rightFormula is not null && FormulaEvaluator.ReferencedFields(rightFormula).Any(EncounterTimelineStateLayout.IsAnyField));
            terms.Add(term);
            return new(node.Kind, term, []);
        }
        var root = CompileNode(tree);
        var references = ReferencedFieldsUncached(terms).Distinct(StringComparer.Ordinal).ToArray();
        var anyTimeline = references.Any(EncounterTimelineStateLayout.IsAnyField);
        var hasRuleRefs = references.Any(ModuleRuleReferences.IsReference);
        return new(references, root, anyTimeline, hasRuleRefs, null);
    }

    internal static void Prepare(string expression) => _ = Syntax.Get(expression);
    internal static IEnumerable<string> ReferencedFields(string? expression) => Syntax.Get(expression ?? "").References;
    internal static bool HasRuleReferences(string? expression) => !string.IsNullOrWhiteSpace(expression) && Syntax.Get(expression).HasRuleReferences;
    internal static bool TryConvertToDouble(object? value, out double number) => TryToDouble(value, out number);

    private static IEnumerable<string> ReferencedFieldsUncached(IEnumerable<TermSyntax> terms)
    {
        foreach (var term in terms)
        {
            if (term.IsIn)
            {
                if (!term.HasFieldNumber) yield return term.Field;
                continue;
            }
            if (!term.IsComparison)
            {
                if (term.Field.Length > 0) yield return term.Field;
                continue;
            }
            if (term.LeftFormula is { } leftFormula)
            {
                foreach (var reference in FormulaEvaluator.ReferencedFields(leftFormula)) yield return reference;
            }
            else if (!term.HasFieldNumber) yield return term.Field;
            if (term.RightFormula is { } rightFormula)
            {
                foreach (var reference in FormulaEvaluator.ReferencedFields(rightFormula)) yield return reference;
                continue;
            }
            if (term.ExplicitRightField is { } explicitReference)
            {
                yield return explicitReference;
                continue;
            }
            if (!term.IsSpellIdField && !term.IsItemIdField && !term.IsSoundField
                && !term.RawValue.StartsWith('"') && !term.RawValue.StartsWith('\'') && term.Literal is string name)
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
        if (string.IsNullOrWhiteSpace(expression))
        {
            matched = true;
            error = null;
            return true;
        }

        var syntax = Syntax.Get(expression);
        if (!syntax.AnyTimeline)
            return TryEvaluateBound(syntax, state, out matched, out error,
                failedSpells, spellIndices, itemIndices, insertItems, null, ruleResolver);
        matched = false;
        error = null;
        foreach (var slot in TimelineCandidates(state))
        {
            if (!TryEvaluateBound(syntax, state, out matched, out error,
                    failedSpells, spellIndices, itemIndices, insertItems, slot, ruleResolver)) return false;
            if (matched) return true;
        }
        return true;
    }

    private static bool TryEvaluateBound(
        ConditionSyntax syntax,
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

    public static bool TryResolveDouble(GameState state, string fieldName, out double value)
        => TryToDouble(ResolveValue(state, fieldName), out value);

    private static bool IsAbsentAuraPresence(GameState state, string presenceKey)
        => presenceKey.Length > 0 && ResolveValue(state, presenceKey) is int exists && exists == 0;

    private static bool IsAbsentAuraValue(GameState state, string fieldName)
        => IsAbsentAuraPresence(state, ComputeAbsentAuraPresenceKey(fieldName));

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
        if (term.IsRuleRef)
        {
            if (ruleResolver is null) { error = $"规则引用“{term.Field}”不可用。"; return false; }
            var result = ruleResolver(term.Field);
            if (!result.Success) { error = result.Error; return false; }
            if (term.Op != "==" || term.RawValue is not ("0" or "1"))
            { error = "规则引用仅支持 == 0 或 == 1。"; return false; }
            matched = result.Matched == (term.RawValue == "1");
            return true;
        }
        if (term.Text.Length == 0)
        {
            matched = true;
            return true;
        }

        if (term.IsIn)
        {
            if (term.IsItemIdField)
            {
                error = $"{term.Field} 仅支持 == 或 != 判断。";
                return false;
            }

            var inLeft = term.HasFieldNumber ? (object)term.FieldNumber
                : ResolveValue(state, term.Field, failedSpells, insertItems, timelineSlot);
            if (inLeft is null && IsAbsentAuraPresence(state, term.AbsentAuraPresenceKey)) inLeft = 0;
            if (inLeft is null && term.IsMissingFalseField)
            {
                matched = false;
                return true;
            }
            var inOp = term.Op;
            if (term.ArrayName is { } arrayName)
            {
                if (!state.Values.TryGetValue("$numberArrays", out var arraysValue)
                    || arraysValue is not IReadOnlyDictionary<string, IReadOnlySet<long>> arrays
                    || !arrays.TryGetValue(arrayName, out var numbers))
                {
                    error = $"数组“{arrayName}”不存在。";
                    return false;
                }

                if (inOp is not ("in" or "not in"))
                {
                    error = $"不支持的操作符: {inOp}";
                    return false;
                }

                bool contains;
                if (term.IsSpellIdField)
                {
                    if (spellIndices is null)
                    {
                        matched = false;
                        return true;
                    }

                    contains = false;
                    if (TryToInt64(inLeft, out var leftLocalIndex))
                    {
                        foreach (var spellId in numbers)
                        {
                            if (spellIndices.TryGetValue(spellId, out var localIndex) && localIndex == leftLocalIndex)
                            {
                                contains = true;
                                break;
                            }
                        }
                    }
                }
                else
                {
                    contains = TryToInt64(inLeft, out var leftInt) && numbers.Contains(leftInt);
                }

                matched = inOp == "in" ? contains : !contains;
                return true;
            }

            IReadOnlyList<object?> values = term.List;
            if (term.IsSpellIdField)
            {
                // 玩家施法技能等字段保留本地索引协议；数组里存的仍是原始 spellID。
                if (spellIndices is null)
                {
                    matched = false;
                    return true;
                }
                var localIndices = new List<object?>(values.Count);
                for (var i = 0; i < values.Count; i++)
                {
                    if (TryToInt64(values[i], out var spellId)
                        && spellIndices.TryGetValue(spellId, out var localIndex))
                    {
                        localIndices.Add(localIndex);
                    }
                }
                values = localIndices;
            }
            return TryCompareIn(inLeft, inOp, values, out matched, out error);
        }

        if (!term.IsComparison)
        {
            var value = ResolveValue(state, term.Field, failedSpells, insertItems, timelineSlot);
            if (value is null && !IsAbsentAuraPresence(state, term.AbsentAuraPresenceKey) && term.IsMissingFalseField)
            {
                matched = false;
                return true;
            }
            matched = term.Invert ? !IsTruthy(value) : IsTruthy(value);
            return true;
        }

        var comparisonField = term.Field;
        var left = term.HasFieldNumber ? (object)term.FieldNumber
            : ResolveValue(state, comparisonField, failedSpells, insertItems, timelineSlot);
        if (term.LeftFormula is { } leftFormula)
        {
            if (timelineSlot is null && term.LeftAnyTimeline) return true;
            if (!TryEvaluateCalculation(leftFormula, state, term.LeftAnyTimeline ? timelineSlot : null, out var result, out error)) return false;
            left = result;
        }
        if (left is null && !IsAbsentAuraPresence(state, term.AbsentAuraPresenceKey)
            && (term.IsMissingFalseField || (term.IsPowerRegenTenths && term.Literal is not null)))
        {
            matched = false;
            return true;
        }
        var op = term.Op;
        var rawRight = term.RawValue;
        if (term.RightFormula is { } rightFormula)
        {
            if (timelineSlot is null && term.RightAnyTimeline) return true;
            if (!TryEvaluateCalculation(rightFormula, state, term.RightAnyTimeline ? timelineSlot : null, out var result, out error)) return false;
            if (left is null && IsAbsentAuraPresence(state, term.AbsentAuraPresenceKey)) left = 0;
            return TryCompare(left, op, result, out matched, out error);
        }
        if (term.RightAnyTimelineField
            && ResolveValue(state, rawRight, failedSpells, insertItems, timelineSlot) is null) return true;
        if (term.ExplicitRightField is { } rightField)
        {
            var fieldValue = ResolveValue(state, rightField, failedSpells, insertItems, timelineSlot);
            // 技能列表索引与目标施法的原始 ID 先统一，避免相同法术因编码不同而不相等。
            var comparableLeft = ComparableFieldValue(comparisonField, left, spellIndices, itemIndices);
            fieldValue = ComparableFieldValue(rightField, fieldValue, spellIndices, itemIndices);
            if (comparableLeft is null && IsAbsentAuraPresence(state, term.AbsentAuraPresenceKey)) comparableLeft = 0;
            if (fieldValue is null && IsAbsentAuraValue(state, rightField)) fieldValue = 0;
            // 任一字段缺失时不命中，避免 null != 数值 意外放行。
            if (comparableLeft is null || fieldValue is null) return true;
            return TryCompare(comparableLeft, op, fieldValue, out matched, out error);
        }
        var right = term.Literal;
        // 光环数值比较把未命中视为 0；显式 null 比较仍能观察真实缺失状态。
        if (left is null && TryToDouble(right, out _) && IsAbsentAuraPresence(state, term.AbsentAuraPresenceKey)) left = 0;
        if (term.IsSoundField)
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
        if (term.IsSpellIdField)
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
        else if (term.IsItemIdField)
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
        return MemberAuraRegex.IsMatch(key);
    }

    private static bool TryToInt64(object? value, out long number)
        => StateValueConverter.TryToInt64(value, out number);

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
        => StateValueConverter.TryToDouble(value, out number, allowCurrentCulture: true);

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
