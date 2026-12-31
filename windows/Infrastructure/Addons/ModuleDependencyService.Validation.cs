namespace Core;

internal sealed partial class ModuleDependencyService
{
    // “锚点”是配置协议使用但不在可编辑字段目录中展示的固定字段。
    private static readonly HashSet<string> HiddenFixedStateFields = new(StringComparer.Ordinal)
    {
        "锚点"
    };

    private void ValidateSnapshot(ModuleDefinition module, ModuleDependencySnapshot snapshot)
    {
        if (snapshot.SchemaVersion is < 1 or > ModuleDependencySnapshot.CurrentSchemaVersion)
        {
            throw new InvalidDataException($"不支持依赖快照版本 {snapshot.SchemaVersion}。");
        }

        OverrideSpellLayout.Validate((snapshot.Config.Spec.Overrides ?? []).Select(entry =>
            new ClassBlocksStore.OverrideEntry
            {
                Name = entry.Name,
                OriginalId = entry.OriginalId,
                TargetIds = entry.TargetIds ?? []
            }));

        CurrentSpellLayout.Validate(snapshot.Config.Spec.Current ?? []);
        UsableSpellLayout.Validate((snapshot.Config.Spec.Usable ?? [])
            .Select(entry => new UsableSpellLayout.Entry(entry?.Identifier ?? "", entry?.InsufficientPower == true)));
        var talentIds = new HashSet<long>();
        var talentNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var talent in snapshot.Config.Spec.Talents ?? [])
        {
            if (talent is null || talent.SpellId <= 0 || string.IsNullOrWhiteSpace(talent.Name)
                || !talentIds.Add(talent.SpellId) || !talentNames.Add(talent.Name.Trim()))
                throw new InvalidDataException("依赖快照中的天赋名称及法术 ID 必须有效且不能重复。");
        }

        if (module.Match.ClassId != snapshot.ClassId
            || (_classOnly ? 1 : module.Match.SpecId) != snapshot.SpecId)
        {
            throw new InvalidDataException(_classOnly
                ? "依赖快照的职业与模块匹配条件不一致。"
                : "依赖快照的职业/专精与模块匹配条件不一致。");
        }

        var unknownCategory = snapshot.Config.Spec.CategorizedStates.Keys
            .FirstOrDefault(key => !ClassStateCatalog.TopCategories.Contains(key, StringComparer.Ordinal));
        if (unknownCategory is not null)
        {
            throw new InvalidDataException($"依赖快照包含未知状态分类“{unknownCategory}”。");
        }

        var auraGroups = new[]
        {
            snapshot.Config.Spec.PlayerAuras,
            snapshot.Config.Spec.TargetHarmfulAuras,
            snapshot.Config.Spec.TargetHelpfulAuras,
            snapshot.Config.Spec.FocusHarmfulAuras,
            snapshot.Config.Spec.FocusHelpfulAuras,
            snapshot.Config.Spec.Boss1HarmfulAuras,
            snapshot.Config.Spec.Boss2HarmfulAuras,
            snapshot.Config.Spec.Boss3HarmfulAuras,
            snapshot.Config.Spec.Boss4HarmfulAuras,
            snapshot.Config.Spec.Boss5HarmfulAuras,
            snapshot.Config.Spec.Nameplates?.Auras ?? []
        };
        if (auraGroups.SelectMany(entries => entries ?? [])
            .Any(aura => !GetAuraSpellIds(aura.SpellId, aura.SpellIds).Any()))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 spellId 的光环。");
        }

        if (snapshot.Config.Spec.PlayerDebuffs?.Keys.Any(rank => rank is < 1 or > PlayerDebuffLayout.SlotCount) == true)
        {
            throw new InvalidDataException("依赖快照的玩家减益槽号必须为 1–3。");
        }

        if (snapshot.Config.Spec.EquippedItems?.Keys.Any(slot => !EquippedItemLayout.IsValidSlot(slot)) == true)
        {
            throw new InvalidDataException($"依赖快照的装备槽号必须为 1–{EquippedItemLayout.SlotCount}。");
        }

        if (snapshot.Config.Spec.Totems?.Keys.Any(slot => !TotemLayout.IsValidSlot(slot)) == true)
        {
            throw new InvalidDataException($"依赖快照的图腾槽号必须为 1–{TotemLayout.SlotCount}。");
        }

        if (snapshot.Config.Spec.Stats?.Any(key => !PlayerStatLayout.IsValidKey(key)) == true)
        {
            throw new InvalidDataException("依赖快照包含未知的属性字段。");
        }

        if ((snapshot.Config.Spec.Group?.Auras ?? [])
            .Any(aura => !GetAuraSpellIds(aura.SpellId, aura.SpellIds).Any()))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 spellId 的队伍光环。");
        }

        if (snapshot.Config.Spec.Group?.Debuffs?.Keys.Any(rank => rank is < 1 or > GroupStateLayout.DebuffSlotCount) == true)
        {
            throw new InvalidDataException("依赖快照的队伍减益槽号必须为 1–3。");
        }

        if ((snapshot.Config.Spec.Spells ?? []).Any(spell => !IsValidSpellId(spell.SpellId)))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 spellId 的法术。");
        }

        var items = snapshot.Config.Spec.Items ?? [];
        var itemReservedNames = new HashSet<string>(StringComparer.Ordinal);
        if (snapshot.Config.Spec.NestedStates)
        {
            foreach (var category in ClassStateCatalog.BareStateCategories)
            {
                itemReservedNames.UnionWith(
                    snapshot.Config.Spec.CategorizedStates.GetValueOrDefault(category) ?? []);
            }
        }
        else
        {
            itemReservedNames.UnionWith(snapshot.Config.Spec.FlatStates ?? []);
        }
        if (items.Any(item => item.ItemId <= 0 || string.IsNullOrWhiteSpace(item.Name))
            || items.Select(item => item.ItemId).Distinct().Count() != items.Count
            || items.Select(item => item.Name).Distinct(StringComparer.Ordinal).Count() != items.Count
            || items.Any(item => itemReservedNames.Contains(item.Name)))
        {
            throw new InvalidDataException("依赖快照包含无效或重复的物品 itemId/name。");
        }

        if ((snapshot.Config.SpellsList ?? []).Any(spell => !IsValidSpellId(spell.SpellId)))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 spellId 的技能列表条目。");
        }
        if ((snapshot.Config.SpellsList ?? []).Any(spell => spell.Index < 0
                || spell.Rank is { } rank && rank is < 1 or > 255))
        {
            throw new InvalidDataException("依赖快照中的技能等级必须为 1–255，技能组索引不能为负数。");
        }

        if ((snapshot.Config.ItemsList ?? []).Any(item => !IsValidItemId(item.ItemId)))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 itemId 的物品列表条目。");
        }
    }

    private static List<RemovedStateField> RemoveUnknownStateFields(ModuleSpecSnapshot spec)
    {
        var removed = new List<RemovedStateField>();
        if (spec.NestedStates)
        {
            foreach (var (category, fields) in spec.CategorizedStates)
            {
                if (fields is null)
                {
                    continue;
                }

                for (var index = fields.Count - 1; index >= 0; index--)
                {
                    var field = fields[index]?.Trim() ?? string.Empty;
                    if (IsRecognizedStateField(category, field))
                    {
                        continue;
                    }

                    fields.RemoveAt(index);
                    if (field.Length > 0)
                    {
                        removed.Add(new RemovedStateField(category, field));
                    }
                }
            }
        }
        else
        {
            for (var index = spec.FlatStates.Count - 1; index >= 0; index--)
            {
                var field = spec.FlatStates[index]?.Trim() ?? string.Empty;
                if (HiddenFixedStateFields.Contains(field) || ClassStateCatalog.FindCategory(field) is not null)
                {
                    continue;
                }

                spec.FlatStates.RemoveAt(index);
                if (field.Length > 0)
                {
                    removed.Add(new RemovedStateField(ClassStateCatalog.CategoryState, field));
                }
            }
        }

        removed.Reverse();
        return removed;
    }

    private static bool IsRecognizedStateField(string category, string field)
        => field.Length > 0
           && (ClassStateCatalog.IsKnown(category, field)
               || string.Equals(category, ClassStateCatalog.CategoryState, StringComparison.Ordinal)
               && HiddenFixedStateFields.Contains(field));

    private static bool AuraIdentityMatches(
        ClassBlocksStore.AuraEntry left,
        ClassBlocksStore.AuraEntry right)
    {
        return SpellIdentityMatches(
            GetAuraSpellIds(left.SpellId, left.SpellIds),
            left.Name,
            GetAuraSpellIds(right.SpellId, right.SpellIds),
            right.Name);
    }

    private static bool AuraIdentityMatches(
        ClassBlocksStore.AuraEntry left,
        ModuleAuraSnapshot right)
    {
        return SpellIdentityMatches(
            GetAuraSpellIds(left.SpellId, left.SpellIds),
            left.Name,
            GetAuraSpellIds(right.SpellId, right.SpellIds),
            right.Name);
    }

    private static bool SpellIdentityMatches(
        ClassBlocksStore.SpellEntry left,
        ClassBlocksStore.SpellEntry right)
    {
        return IsValidSpellId(left.SpellId) && left.SpellId == right.SpellId;
    }

    private static bool SpellIdentityMatches(
        ClassBlocksStore.SpellEntry left,
        ModuleSpellSnapshot right)
    {
        return IsValidSpellId(left.SpellId) && left.SpellId == right.SpellId;
    }

    private static bool SpellIdentityMatches(
        IEnumerable<long> leftIds,
        string? leftName,
        IEnumerable<long> rightIds,
        string? rightName)
    {
        var leftIdSet = leftIds.Where(IsValidSpellId).ToHashSet();
        var rightIdSet = rightIds.Where(IsValidSpellId).ToHashSet();
        return leftIdSet.Count > 0
            && rightIdSet.Count > 0
            && leftIdSet.Overlaps(rightIdSet);
    }

    private static IEnumerable<long> GetAuraSpellIds(long? spellId, IEnumerable<long>? spellIds)
    {
        var result = new HashSet<long>();
        if (spellId is { } primary && IsValidSpellId(primary))
        {
            result.Add(primary);
        }

        foreach (var id in spellIds ?? [])
        {
            if (IsValidSpellId(id))
            {
                result.Add(id);
            }
        }

        return result;
    }

    private static bool IsValidSpellId(long spellId) => spellId > 0;

    private static bool IsValidItemId(long itemId) => itemId > 0;

    private static string DisplayName(string? name, long? spellId)
        => string.IsNullOrWhiteSpace(name) ? spellId?.ToString() ?? "未命名" : name.Trim();

    private static MacroIdentity GetMacroIdentity(string text, string? comment, bool isSpecial)
    {
        var parsed = isSpecial
            ? YonaguniKeymapConverter.ParseSpecialMacro(text, comment)
            : YonaguniKeymapConverter.ParseStaticMacro(text, comment);
        var spell = parsed.Spell.Trim();
        return spell.Length > 0
            ? new MacroIdentity(isSpecial, parsed.Unit, spell, parsed.Condition)
            : new MacroIdentity(isSpecial, parsed.Unit, NormalizeMacroText(text), parsed.Condition);
    }

    private static string NormalizeMacroText(string? value)
        => (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

    private static void EnsureMacroCapacity(int classId, ClassMacrosStore.ClassMacros macros)
    {
        var slots = checked(macros.DynamicSpells.Count * GroupStateLayout.SlotCount
            + macros.StaticSpells.Count
            + macros.SpecialSpells.Count);
        if (slots > YonaguniKeymapConverter.MacroSlotCapacity)
        {
            var className = ClassNames.GetClassAndSpecName(classId, null).ClassName ?? $"职业{classId}";
            throw new InvalidOperationException(
                $"宏容量超限：{className} 合并后 {slots} 个槽位，最大 {YonaguniKeymapConverter.MacroSlotCapacity}。模块未导入。");
        }
    }

    // 仅用于冲突提示：静态宏按解析出的目标/技能/条件；特殊宏按手工技能名。
    private readonly record struct MacroIdentity(bool IsSpecial, int Unit, string Spell, string Condition);
}
