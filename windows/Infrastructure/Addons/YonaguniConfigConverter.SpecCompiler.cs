using System.Text.Json.Nodes;
using static Core.LuaLiteParser;

namespace Core;

internal static partial class YonaguniConfigConverter
{
    private static readonly HashSet<string> CommonStateNames = new(StringComparer.Ordinal)
    {
        "锚点", "职业", "专精"
    };

    private static readonly HashSet<string> BoolFieldNames = new(StringComparer.Ordinal)
    {
        "锚点", "死亡", "骑乘", "聊天输入", "饮水", "上马读条", "移动", "自动射击", "自动攻击"
    };

    private static (JsonObject Spec, List<string> Warnings) CompileSpec(
        TableValue spec, string label, bool supportsImprovedGarrote, bool supportsEncounterTimeline,
        bool rejectPixelOverflow = false, bool isForever = false)
    {
        var warnings = new List<string>();
        var result = new JsonObject();
        var index = 1;

        CompileStates(spec, result, ref index, isForever);
        var aurasObject = CompileAuras(spec, ref index, warnings, label);
        var spellsObject = CompileSpells(spec, ref index, warnings, label);
        CompileTalents(spec, result, ref index, label);
        CompileOverrides(spec, result, ref index);
        CompileCurrentSpells(spec, result, ref index, label);
        CompileUsableSpells(spec, result, ref index, label);
        CompileEncounterTimeline(spec, result, ref index, supportsEncounterTimeline);
        CompileItems(spec, result, ref index, warnings, label);
        CompileEquippedItems(spec, result, ref index);
        CompileTotems(spec, result, ref index);
        CompileStats(spec, result, ref index, isForever);
        CompileTraits(spec, result, ref index, isForever);

        if (aurasObject.Count > 0)
        {
            result["auras"] = aurasObject;
        }

        if (spellsObject.Count > 0)
        {
            result["spells"] = spellsObject;
        }

        if (rejectPixelOverflow && index - 1 > MainPixelLayout.MaxCapacity)
        {
            throw new PixelCapacityExceededException(label, "状态、光环、冷却、天赋、替换技、时间轴和装备", index - 1);
        }

        CompileNameplates(spec, result, warnings, label, supportsImprovedGarrote, rejectPixelOverflow);
        CompileGroup(spec, result, warnings, label, rejectPixelOverflow, isForever);

        return (result, warnings);
    }

    private static void CompileStates(TableValue spec, JsonObject result, ref int index, bool isForever)
    {
        if (spec.GetTable("states") is not { } states)
        {
            return;
        }

        var hasEnglish = ClassStateCatalog.TopCategories.Any(category =>
            ClassStateCatalog.GetLuaCategoryKey(category) is { } enCat
            && states.GetTable(enCat) is not null);
        var hasLegacyChinese = ClassStateCatalog.TopCategories.Any(category => states.GetTable(category) is not null);
        if (hasEnglish)
        {
            foreach (var category in ClassStateCatalog.TopCategories)
            {
                if (ClassStateCatalog.GetLuaCategoryKey(category) is not { } enCat
                    || states.GetTable(enCat) is not { } tbl)
                {
                    continue;
                }

                foreach (var stateName in ClassStateCatalog.GetOrderedNames(category))
                {
                    if (ClassStateCatalog.GetLuaFieldKey(category, stateName) is not { } enField
                        || tbl.GetBool(enField) != true)
                    {
                        continue;
                    }

                    var key = ClassStateCatalog.IsUnitPrefixCategory(category)
                        ? category + stateName
                        : stateName;
                    AddStateField(result, key, index, skipCommon: true, category);
                    if (IsRgbState(category, stateName) && result[key] is JsonObject rgbField)
                    {
                        if (!isForever && IsHealthRgbState(category, stateName))
                        {
                            rgbField["type"] = TimeValueEncoding.Health256ToThousands;
                        }
                        rgbField["pixelFormat"] = "rgb24";
                        rgbField["payloadStep"] = index + 1;
                        index += 2;
                    }
                    else
                    {
                        index++;
                    }
                }
            }
        }
        else if (hasLegacyChinese)
        {
            foreach (var category in ClassStateCatalog.TopCategories)
            {
                if (states.GetTable(category) is not { } list)
                {
                    continue;
                }

                foreach (var item in list.IPairs())
                {
                    if (item is not StringValue nameValue || string.IsNullOrWhiteSpace(nameValue.Value))
                    {
                        continue;
                    }

                    var stateName = NormalizeStateName(nameValue.Value);
                    var key = ClassStateCatalog.IsUnitPrefixCategory(category)
                        ? category + stateName
                        : stateName;
                    AddStateField(result, key, index, skipCommon: true, category);
                    if (IsRgbState(category, stateName) && result[key] is JsonObject rgbField)
                    {
                        if (!isForever && IsHealthRgbState(category, stateName))
                        {
                            rgbField["type"] = TimeValueEncoding.Health256ToThousands;
                        }
                        rgbField["pixelFormat"] = "rgb24";
                        rgbField["payloadStep"] = index + 1;
                        index += 2;
                    }
                    else
                    {
                        index++;
                    }
                }
            }
        }
        else
        {
            foreach (var item in states.IPairs())
            {
                if (item is not StringValue nameValue || string.IsNullOrWhiteSpace(nameValue.Value))
                {
                    continue;
                }

                var stateName = NormalizeStateName(nameValue.Value);
                AddStateField(
                    result,
                    stateName,
                    index,
                    skipCommon: true,
                    ClassStateCatalog.FindCategory(stateName) ?? ClassStateCatalog.CategoryState);
                if ((stateName is "目标NPCID" or "地图" or "首领战"
                        or "大秘境时间(秒)" or "首领战时间(秒)"
                        or "战斗时间" or "失控技能ID" or "计时器" or "循环计时器" or "战斗计时(秒)"
                        || IsPowerRegenState(stateName) || IsWeaponEnchantState(stateName)) && result[stateName] is JsonObject rgbField)
                {
                    if (stateName == "目标NPCID") rgbField["category"] = ClassStateCatalog.CategoryTarget;
                    rgbField["pixelFormat"] = "rgb24";
                    rgbField["payloadStep"] = index + 1;
                    index += 2;
                }
                else
                {
                    index++;
                }
            }
        }
    }

    // auras：按 player → target → focus → boss1–5 排列；层数格紧接对应的光环格。
    private static JsonObject CompileAuras(TableValue spec, ref int index, List<string> warnings, string label)
    {
        var aurasObject = new JsonObject();
        if (spec.GetTable("auras") is not { } auras)
        {
            return aurasObject;
        }

        var nested = auras.GetTable("player") is not null
            || auras.GetTable("target") is not null
            || auras.GetTable("focus") is not null
            || Enumerable.Range(1, 5).Any(bossIndex => auras.GetTable($"boss{bossIndex}") is not null);

        if (nested)
        {
            if (auras.GetTable("player") is { } player)
            {
                var helpful = player.GetTable("helpful");
                var harmful = player.GetTable("harmful");
                AppendAuraList(helpful ?? (harmful is null ? player : null), "player", "玩家", aurasObject, ref index, warnings, label);
                foreach (var (rank, slot) in PlayerDebuffLayout.Read(harmful).OrderBy(pair => pair.Key))
                {
                    if (slot.RemainingDuration)
                        AddPlayerDebuffField(aurasObject, rank, PlayerDebuffLayout.RemainingDuration, index++);
                    if (slot.TotalDurationTime)
                        AddPlayerDebuffField(aurasObject, rank, PlayerDebuffLayout.TotalDuration, index++);
                    if (PlayerDebuffLayout.HasEnabledDuration(slot))
                    {
                        AddPlayerDebuffIconField(aurasObject, rank, index);
                        index += 2;
                    }
                }
            }
            if (auras.GetTable("target") is { } target)
            {
                AppendAuraList(target.GetTable("harmful"), "target", "目标减益", aurasObject, ref index, warnings, label);
                AppendAuraList(target.GetTable("helpful"), "target", "目标增益", aurasObject, ref index, warnings, label);
            }

            if (auras.GetTable("focus") is { } focus)
            {
                AppendAuraList(focus.GetTable("harmful"), "focus", "焦点减益", aurasObject, ref index, warnings, label);
                AppendAuraList(focus.GetTable("helpful"), "focus", "焦点增益", aurasObject, ref index, warnings, label);
            }

            for (var bossIndex = 1; bossIndex <= 5; bossIndex++)
            {
                if (auras.GetTable($"boss{bossIndex}") is { } boss)
                {
                    AppendAuraList(boss.GetTable("harmful"), $"boss{bossIndex}", $"首领{bossIndex}减益",
                        aurasObject, ref index, warnings, label);
                }
            }
        }
        else
        {
            AppendAuraList(auras, "player", "玩家", aurasObject, ref index, warnings, label);
        }

        return aurasObject;
    }

    private static JsonObject CompileSpells(TableValue spec, ref int index, List<string> warnings, string label)
    {
        var spellsObject = new JsonObject();
        var countSpellIds = new HashSet<long>();
        if (spec.GetTable("spells") is not { } spells)
        {
            return spellsObject;
        }

        foreach (var item in spells.IPairs())
        {
            if (item is not TableValue spell)
            {
                continue;
            }

            var spellId = spell.GetNumber("spellId");
            if (spellId is null)
            {
                warnings.Add($"{label}: spell 缺少 spellId，已跳过");
                continue;
            }

            var name = spell.GetString("name")?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                name = ((long)spellId.Value).ToString();
            }

            // 主色块顺序与 LoadPlayerBlocks 一致：
            // 所有法术先占一个冷却格；充能法术再紧接着占一个充能冷却格。
            var id = (long)spellId.Value;
            spellsObject[$"{id}.{SpellFieldKey.SpellCooldown}"] = SpellField(
                index,
                name,
                id,
                SpellFieldKey.SpellCooldown,
                "冷却", spell.GetBool("highPrecision") == true);
            index++;

            var charge = spell.GetBool("charge") == true;
            if (charge)
            {
                spellsObject[$"{id}.{SpellFieldKey.SpellChargeCooldown}"] = SpellField(
                    index,
                    EnsureSuffix(name, "充能"),
                    id,
                    SpellFieldKey.SpellChargeCooldown,
                    "充能", spell.GetBool("highPrecision") == true);
                index++;
            }

            var castCount = ReadEnabledFlag(spell, "castCount");
            if (charge)
            {
                if (countSpellIds.Add(id))
                {
                    spellsObject[$"{id}.{SpellFieldKey.SpellCount}"] = SpellField(
                        index++,
                        EnsureSuffix(name, "层数"),
                        id,
                        SpellFieldKey.SpellCount,
                        "充能层数");
                }
            }
            else if (castCount)
            {
                if (countSpellIds.Add(id))
                {
                    spellsObject[$"{id}.{SpellFieldKey.SpellCount}"] = SpellField(
                        index++,
                        EnsureSuffix(name, "层数"),
                        id,
                        SpellFieldKey.SpellCount,
                        "施法次数");
                }
            }
            if (spell.GetBool("showDuration") == true)
            {
                spellsObject[$"{id}.{SpellFieldKey.SpellDuration}"] = SpellField(
                    index++, EnsureSuffix(name, "总冷却"), id, SpellFieldKey.SpellDuration,
                    "总冷却", spell.GetBool("highPrecision") == true);
            }
        }

        return spellsObject;
    }

    private static void CompileTalents(TableValue spec, JsonObject result, ref int index, string label)
    {
        if (spec.GetTable("talents") is not { } talents)
        {
            return;
        }

        var entries = new List<ClassBlocksStore.TalentEntry>();
        foreach (var item in talents.IPairs())
        {
            if (item is not TableValue talent || talent.GetNumber("spellId") is not { } spellId
                || spellId <= 0 || spellId >= long.MaxValue || spellId != Math.Truncate(spellId))
                throw new InvalidDataException($"{label}: 天赋的法术 ID 必须是正整数。");
            entries.Add(new ClassBlocksStore.TalentEntry
            {
                SpellId = (long)spellId,
                Name = talent.GetString("name")?.Trim() ?? string.Empty
            });
        }
        ClassBlocksStore.ValidateTalents(entries);
        foreach (var entry in entries)
        {
            var field = Field(index++, "int", "天赋");
            field["displayName"] = entry.Name;
            field["spellId"] = entry.SpellId;
            result[$"talent.{entry.SpellId}"] = field;
        }
    }

    private static void CompileOverrides(TableValue spec, JsonObject result, ref int index)
    {
        foreach (var entry in OverrideSpellLayout.Read(spec.GetTable("override")))
        {
            var field = Field(index++, "int", OverrideSpellLayout.Category);
            field["displayName"] = entry.Name;
            field["spellId"] = entry.OriginalId;
            result[OverrideSpellLayout.FieldKey(entry.OriginalId)] = field;
        }
    }

    private static void CompileCurrentSpells(TableValue spec, JsonObject result, ref int index, string label)
    {
        foreach (var identifier in CurrentSpellLayout.ReadSpec(spec))
        {
            var key = CurrentSpellLayout.Prefix + identifier;
            if (result.ContainsKey(key)) throw new InvalidDataException($"{label}: 技能列队字段“{key}”与已有状态重复。");
            result[key] = Field(index++, "bool", CurrentSpellLayout.Category);
        }
    }

    private static void CompileUsableSpells(TableValue spec, JsonObject result, ref int index, string label)
    {
        foreach (var entry in UsableSpellLayout.ReadSpec(spec))
        {
            var key = UsableSpellLayout.Prefix + entry.Identifier;
            if (result.ContainsKey(key)) throw new InvalidDataException($"{label}: 技能可用字段“{key}”与已有状态重复。");
            result[key] = Field(index++, "bool", UsableSpellLayout.Category);
        }
    }

    private static void CompileEncounterTimeline(TableValue spec, JsonObject result, ref int index, bool supportsEncounterTimeline)
    {
        if (!supportsEncounterTimeline || spec.GetBool("timeline") != true)
        {
            return;
        }

        for (var slot = 1; slot <= EncounterTimelineStateLayout.SlotCount; slot++)
        {
            var spell = Field(index, "int", EncounterTimelineStateLayout.Category);
            spell["pixelFormat"] = "rgb24";
            spell["payloadStep"] = index + 1;
            result[$"时间轴{slot}技能ID"] = spell;
            result[$"时间轴{slot}剩余时间"] = Field(index + 2, "deciseconds", EncounterTimelineStateLayout.Category);
            index += EncounterTimelineStateLayout.PixelsPerSlot;
        }
    }

    private static void CompileItems(TableValue spec, JsonObject result, ref int index, List<string> warnings, string label)
    {
        if (spec.GetTable("items") is not { } items)
        {
            return;
        }

        foreach (var item in ReadItems(items, warnings, label))
        {
            if (result.ContainsKey(item.Name))
            {
                warnings.Add($"{label}: 物品名称“{item.Name}”与已有状态字段重复，已跳过该物品字段");
            }
            else
            {
                var field = Field(index, item.HighPrecision ? TimeValueEncoding.Deciseconds : "int", ClassStateCatalog.CategoryItem);
                field["itemId"] = item.ItemId;
                field["isEquipped"] = item.IsEquipped;
                result[item.Name] = field;
                index++;
            }
        }
    }

    private static void CompileEquippedItems(TableValue spec, JsonObject result, ref int index)
    {
        if (spec.GetTable("equippedItems") is not { } equippedItems)
        {
            return;
        }

        foreach (var (slot, slotConfig) in EquippedItemLayout.Read(equippedItems).OrderBy(pair => pair.Key))
        {
            foreach (var (metric, isRgb) in EquippedItemLayout.EnumerateEnabledMetrics(slot, slotConfig))
            {
                var key = EquippedItemLayout.FieldKey(slot, metric);
                var field = Field(index, "int", EquippedItemLayout.Category);
                field["displayName"] = EquippedItemLayout.DisplayName(slot, metric);
                if (isRgb)
                {
                    field["pixelFormat"] = "rgb24";
                    field["payloadStep"] = index + 1;
                    index += 2;
                }
                else
                {
                    index++;
                }

                result[key] = field;
            }
        }
    }

    private static void CompileTotems(TableValue spec, JsonObject result, ref int index)
    {
        if (spec.GetTable("totems") is not { } totems)
        {
            return;
        }

        foreach (var (slot, slotConfig) in TotemLayout.Read(totems).OrderBy(pair => pair.Key))
        {
            foreach (var (metric, type, isRgb) in TotemLayout.EnumerateEnabledMetrics(slotConfig))
            {
                var key = TotemLayout.FieldKey(slot, metric);
                var field = Field(index, type, TotemLayout.Category);
                field["displayName"] = TotemLayout.DisplayName(slot, metric);
                if (isRgb)
                {
                    field["pixelFormat"] = "rgb24";
                    field["payloadStep"] = index + 1;
                    index += 2;
                }
                else
                {
                    index++;
                }

                result[key] = field;
            }
        }
    }

    private static void CompileStats(TableValue spec, JsonObject result, ref int index, bool isForever)
    {
        if (spec.GetTable("stats") is not { } statsTable)
        {
            return;
        }

        var enabled = PlayerStatLayout.Read(statsTable);
        foreach (var def in PlayerStatLayout.GetSupportedStats(isForever))
        {
            if (!enabled.Contains(def.Key))
            {
                continue;
            }

            var key = PlayerStatLayout.FieldKey(def.Key);
            var field = Field(index, def.ValueType, PlayerStatLayout.Category);
            field["displayName"] = def.Label;
            field["pixelFormat"] = "rgb24";
            field["payloadStep"] = index + 1;
            index += PlayerStatLayout.PixelsPerStat;
            result[key] = field;
        }
    }

    private static void CompileTraits(TableValue spec, JsonObject result, ref int index, bool isForever)
    {
        if (TraitsLayout.Read(spec.GetTable("traits")) is not { HasAny: true } traits)
        {
            return;
        }

        var traitsStart = index;
        var treeCount = TraitsLayout.GetTreeCount(isForever);
        var countField = Field(index++, "int", TraitsLayout.Category);
        countField["displayName"] = TraitsLayout.CountDisplayName;
        result[TraitsLayout.CountField] = countField;

        if (traits.Spent)
        {
            for (var treeIndex = 1; treeIndex <= treeCount; treeIndex++)
            {
                var spentField = Field(index++, "int", TraitsLayout.Category);
                spentField["displayName"] = TraitsLayout.SpentDisplayName(treeIndex, isForever);
                result[TraitsLayout.SpentField(treeIndex)] = spentField;
            }
        }

        var hasClassCount = !isForever && traits.Ranks;
        if (hasClassCount)
        {
            // 正式服在 ranks 之前保留 1 格输出通用天赋项数，用于无静态目录时自动区分「通用天赋」与「专精天赋」。
            index++;
        }

        var traitsJson = new JsonObject
        {
            ["start"] = traitsStart,
            ["spent"] = traits.Spent,
            ["ranks"] = traits.Ranks
        };
        if (!isForever)
        {
            traitsJson["treeCount"] = treeCount;
            if (hasClassCount)
            {
                traitsJson["hasClassCount"] = true;
            }
        }

        result["traits"] = traitsJson;
    }

    // group：独立占用队伍像素行（Row 2，含前置 160 格生命 RGB24），成员偏移从 1 起算，start = 0。
    private static void CompileGroup(
        TableValue spec,
        JsonObject result,
        List<string> warnings,
        string label,
        bool rejectPixelOverflow,
        bool isForever)
    {
        if (spec.GetTable("group") is not { } group || group.GetBool("groupSwitch") == false)
        {
            return;
        }

        var groupJson = new JsonObject
        {
            ["start"] = 0,
            ["row"] = MainPixelLayout.GroupRowName
        };
        var groupFieldCount = 0;
        var healthRowFields = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in GroupStateLayout.Read(group))
        {
            if (GroupStateLayout.IsHealthRowField(field))
            {
                healthRowFields.Add(field);
                continue;
            }
            AddGroupOffset(groupJson, ++groupFieldCount, GroupStateLayout.DisplayName(field), GroupStateLayout.FieldType(field));
        }
        if (healthRowFields.Count > 0)
        {
            groupJson["healthRow"] = new JsonObject
            {
                ["health"] = healthRowFields.Contains("health"),
                ["healthMax"] = healthRowFields.Contains("healthMax"),
                ["incomingHeals"] = healthRowFields.Contains("incomingHeals"),
                ["healAbsorbs"] = healthRowFields.Contains("healAbsorbs"),
                ["type"] = isForever ? "int" : TimeValueEncoding.Health256ToThousands
            };
        }

        if (group.GetTable("aura") is { } auraOffsets)
        {
            foreach (var (key, value) in auraOffsets.Entries.OrderBy(pair => pair.Key is long n ? n : long.MaxValue))
            {
                var offset = key switch
                {
                    long l => l,
                    int i => i,
                    double d => (long)d,
                    NumberValue n => n.AsInt(),
                    _ => (long?)null
                };
                if (offset is null || value is not TableValue auraInfo)
                {
                    continue;
                }

                var auraName = auraInfo.GetString("name")?.Trim();
                if (string.IsNullOrWhiteSpace(auraName))
                {
                    auraName = $"光环{offset}";
                }

                var ids = ReadAuraIds(auraInfo);
                var canonicalId = SpellFieldKey.CanonicalAuraId(
                    auraInfo.GetNumber("spellId") is { } primary ? (long)primary : null,
                    ids);
                if (canonicalId is null)
                {
                    warnings.Add($"{label}: group aura“{auraName}”缺少有效 spellId，已跳过");
                    continue;
                }

                groupJson[$"auras.{canonicalId}.{SpellFieldKey.AuraValue}"] = AuraField(
                    ++groupFieldCount,
                    auraName,
                    canonicalId.Value,
                    "group",
                    SpellFieldKey.AuraValue,
                    ids, highPrecision: auraInfo.GetBool("highPrecision") == true);
                if (ReadEnabledFlag(auraInfo, "maxApps"))
                {
                    groupJson[$"auras.{canonicalId}.{SpellFieldKey.AuraApplications}"] = AuraField(
                        ++groupFieldCount,
                        EnsureSuffix(auraName, "层数"),
                        canonicalId.Value,
                        "group",
                        SpellFieldKey.AuraApplications,
                        ids);
                }
            }
        }

        foreach (var (rank, slot) in GroupStateLayout.ReadDebuffs(group).OrderBy(pair => pair.Key))
        {
            if (slot.RemainingDuration)
                AddGroupOffset(groupJson, ++groupFieldCount, GroupStateLayout.DebuffFieldName(rank, GroupStateLayout.DebuffRemainingDuration));
            if (slot.TotalDurationTime)
                AddGroupOffset(groupJson, ++groupFieldCount, GroupStateLayout.DebuffFieldName(rank, GroupStateLayout.DebuffTotalDuration));
            if (slot.Icon)
            {
                var offset = ++groupFieldCount;
                var iconField = new JsonObject
                {
                    ["step"] = offset,
                    ["type"] = "int",
                    ["pixelFormat"] = "rgb24",
                    ["payloadStep"] = ++groupFieldCount
                };
                groupJson[GroupStateLayout.DebuffFieldName(rank, GroupStateLayout.DebuffIcon)] = iconField;
            }
        }

        if (groupFieldCount > 0)
        {
            groupJson["num"] = groupFieldCount;
            // 队伍行独立预留插件处理的 40 个成员槽位，不占用主像素行容量。
            var groupRequired = GroupStateLayout.SlotCount * groupFieldCount;
            if (groupRequired > MainPixelLayout.MaxCapacity)
            {
                if (rejectPixelOverflow)
                {
                    throw new PixelCapacityExceededException(label, "队伍", groupRequired);
                }
                warnings.Add($"{label}: 队伍像素需要 {groupRequired} 格，超过单像素行 {MainPixelLayout.MaxCapacity} 格上限，已停用队伍");
            }
            else
            {
                result["group"] = groupJson;
            }
        }
    }

    // 姓名板强制开启并独立占用第二行（Row 1）：先 7 格单位映射，再每槽生命值/距离/战斗及可选字段，start = 1。
    private static void CompileNameplates(
        TableValue spec,
        JsonObject result,
        List<string> warnings,
        string label,
        bool supportsImprovedGarrote,
        bool rejectPixelOverflow)
    {
        var nameplates = spec.GetTable("nameplates");
        const int regionStart = 1;
        var nameplateJson = new JsonObject
        {
            ["start"] = regionStart,
            ["row"] = MainPixelLayout.NameplateRowName,
            ["mappingCount"] = NameplateStateLayout.MappingFieldCount,
            ["healthPercent"] = NameplateStateLayout.HealthPercentOffset,
            ["range"] = NameplateStateLayout.RangeOffset,
            ["combat"] = NameplateStateLayout.CombatOffset,
            ["auraStart"] = NameplateStateLayout.AuraStartOffset
        };
        var fieldCount = NameplateStateLayout.FixedFieldCount;
        if (nameplates?.GetTable("auras") is { } nameplateAuras)
        {
            var auraArray = new JsonArray();
            foreach (var item in nameplateAuras.IPairs())
            {
                if (item is not TableValue aura)
                {
                    continue;
                }

                var ids = ReadAuraIds(aura);
                if (ids.Count == 0)
                {
                    warnings.Add($"{label}: nameplates aura 缺少有效 spellId，已跳过");
                    continue;
                }

                var auraJson = new JsonObject
                {
                    ["name"] = aura.GetString("name")?.Trim() ?? string.Empty,
                    ["spellId"] = ids[0],
                    ["type"] = aura.GetBool("highPrecision") == true ? TimeValueEncoding.Deciseconds : "int",
                    ["valueOffset"] = ++fieldCount
                };
                if (ReadEnabledFlag(aura, "maxApps"))
                {
                    auraJson["appsOffset"] = ++fieldCount;
                }
                if (ids.Count > 1)
                {
                    var aliases = new JsonArray();
                    foreach (var id in ids.Skip(1))
                    {
                        aliases.Add(id);
                    }

                    auraJson["spellIds"] = aliases;
                }

                auraArray.Add(auraJson);
            }

            nameplateJson["auras"] = auraArray;
        }

        if (supportsImprovedGarrote && nameplates?.GetBool("improvedGarrote") != false)
        {
            nameplateJson["improvedGarroteOffset"] = ++fieldCount;
        }
        if (nameplates?.GetBool("threat") == true)
        {
            nameplateJson["threatOffset"] = ++fieldCount;
        }
        if (nameplates?.GetBool("castSpell") == true)
        {
            nameplateJson["castSpellOffset"] = ++fieldCount;
            nameplateJson["castSpellPayloadOffset"] = ++fieldCount;
        }
        if (nameplates?.GetBool("castCountdown") == true)
        {
            nameplateJson["castCountdownOffset"] = ++fieldCount;
        }
        if (nameplates?.GetBool("target") == true)
        {
            nameplateJson["targetOffset"] = ++fieldCount;
        }
        nameplateJson["num"] = fieldCount;
        var totalPixels = NameplateStateLayout.TotalPixelCount(fieldCount);
        if (totalPixels > MainPixelLayout.MaxCapacity)
        {
            if (rejectPixelOverflow)
            {
                throw new PixelCapacityExceededException(label, "姓名板", totalPixels);
            }
            warnings.Add(
                $"{label}: 姓名板需要 {totalPixels} 格（映射 {NameplateStateLayout.MappingFieldCount} + {NameplateStateLayout.SlotCount}×{fieldCount}），超过单像素行 {MainPixelLayout.MaxCapacity} 格上限，已停用姓名板");
        }
        else
        {
            for (var mappingIndex = 0; mappingIndex < NameplateStateLayout.MappingFieldNames.Length; mappingIndex++)
            {
                var mappingName = NameplateStateLayout.MappingFieldNames[mappingIndex];
                result[mappingName] = new JsonObject
                {
                    ["step"] = NameplateStateLayout.MappingPixelIndex(regionStart, mappingIndex + 1),
                    ["type"] = "int",
                    ["category"] = NameplateStateLayout.MappingClassification,
                    ["row"] = MainPixelLayout.NameplateRowName
                };
            }

            result["nameplates"] = nameplateJson;
        }
    }

    private static List<(long ItemId, string Name, bool IsEquipped, bool HighPrecision)> ReadItems(
        TableValue list,
        List<string> warnings,
        string label)
    {
        var result = new List<(long ItemId, string Name, bool IsEquipped, bool HighPrecision)>();
        var seenIds = new HashSet<long>();
        foreach (var (key, value) in list.Entries)
        {
            if (key is not long itemId
                || itemId <= 0
                || value is not TableValue itemTable
                || !seenIds.Add(itemId))
            {
                continue;
            }

            var name = itemTable.GetString("name")?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                seenIds.Remove(itemId);
                warnings.Add($"{label}: itemId {itemId} 缺少名称，已跳过");
                continue;
            }

            result.Add((
                itemId,
                name,
                itemTable.GetBool("isEquipped") == true,
                itemTable.GetBool("highPrecision") == true));
        }

        result.Sort((left, right) => left.ItemId.CompareTo(right.ItemId));
        return result;
    }

    private static void AddPlayerDebuffField(JsonObject auras, int rank, string metric, int index)
    {
        var key = PlayerDebuffLayout.FieldKey(rank, metric);
        auras[key] = Field(index, "int", PlayerDebuffLayout.HarmfulCategory);
    }

    private static void AddPlayerDebuffIconField(JsonObject auras, int rank, int index)
    {
        var key = PlayerDebuffLayout.FieldKey(rank, PlayerDebuffLayout.Icon);
        var field = Field(index, "int", PlayerDebuffLayout.HarmfulCategory);
        field["pixelFormat"] = "rgb24";
        field["payloadStep"] = index + 1;
        auras[key] = field;
    }

    private static void AppendAuraList(
        TableValue? list,
        string unit,
        string classification,
        JsonObject aurasObject,
        ref int index,
        List<string> warnings,
        string label)
    {
        if (list is null)
        {
            return;
        }

        foreach (var item in list.IPairs())
        {
            if (item is not TableValue aura)
            {
                continue;
            }

            if (aura.GetNumber("spellId") is null && aura.Get("spellIds") is null)
            {
                warnings.Add($"{label}: aura 缺少 spellId/spellIds，已跳过");
                continue;
            }

            var name = aura.GetString("name")?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                name = "未命名光环";
            }

            var ids = ReadAuraIds(aura);
            var canonicalId = SpellFieldKey.CanonicalAuraId(
                aura.GetNumber("spellId") is { } primary ? (long)primary : null,
                ids);
            if (canonicalId is null)
            {
                warnings.Add($"{label}: aura“{name}”缺少有效 spellId，已跳过");
                continue;
            }

            var scope = classification switch
            {
                "目标减益" => "target.harmful",
                "目标增益" => "target.helpful",
                "焦点减益" => "focus.harmful",
                "焦点增益" => "focus.helpful",
                "首领1减益" => "boss1.harmful",
                "首领2减益" => "boss2.harmful",
                "首领3减益" => "boss3.harmful",
                "首领4减益" => "boss4.harmful",
                "首领5减益" => "boss5.harmful",
                _ => "player"
            };
            var valueKey = $"{scope}.{canonicalId}.{SpellFieldKey.AuraValue}";
            aurasObject[valueKey] = AuraField(
                index,
                name,
                canonicalId.Value,
                scope,
                SpellFieldKey.AuraValue,
                ids,
                classification, aura.GetBool("highPrecision") == true);
            index++;

            if (ReadEnabledFlag(aura, "maxApps"))
            {
                var appsKey = $"{scope}.{canonicalId}.{SpellFieldKey.AuraApplications}";
                aurasObject[appsKey] = AuraField(
                    index,
                    EnsureSuffix(name, "层数"),
                    canonicalId.Value,
                    scope,
                    SpellFieldKey.AuraApplications,
                    ids,
                    classification);
                index++;
            }
        }
    }

    private static List<long> ReadAuraIds(TableValue aura)
    {
        var result = new List<long>();
        if (aura.GetNumber("spellId") is { } spellId && spellId > 0)
        {
            result.Add((long)spellId);
        }

        if (aura.GetTable("spellIds") is { } spellIds)
        {
            foreach (var item in spellIds.IPairs())
            {
                var id = item switch
                {
                    NumberValue number => (long?)number.Value,
                    _ => null
                };
                if (id is > 0 && !result.Contains(id.Value))
                {
                    result.Add(id.Value);
                }
            }
        }

        return result;
    }

    private static bool ReadEnabledFlag(TableValue table, string key)
        => table.GetBool(key) == true || table.GetNumber(key) is > 0;

    private static bool IsHealthRgbState(string category, string stateName)
        => stateName is "当前生命值" or "最大生命值" or "治疗预估" or "治疗吸收"
            && (category == ClassStateCatalog.CategoryState || ClassStateCatalog.IsUnitPrefixCategory(category));

    private static bool IsRgbState(string category, string stateName)
        => IsHealthRgbState(category, stateName)
           || (stateName is "战斗时间" or "失控技能ID" && category == ClassStateCatalog.CategoryState)
           || (stateName is "当前法力值" or "最大法力值" && category == ClassStateCatalog.CategoryResource)
           || (category == ClassStateCatalog.CategorySpecial && (IsWeaponEnchantState(stateName)
               || stateName is "计时器" or "循环计时器" or "战斗计时(秒)"))
           || (category == ClassStateCatalog.CategoryResource && IsPowerRegenState(stateName))
           || (stateName is "地图" or "首领战" or "大秘境时间(秒)" or "首领战时间(秒)" && category == ClassStateCatalog.CategoryRegion)
           || (stateName == "NPCID" && category == ClassStateCatalog.CategoryTarget)
           || (stateName == "施法技能" && category is
            ClassStateCatalog.CategoryTarget or ClassStateCatalog.CategoryFocus or
            ClassStateCatalog.CategoryBoss1 or ClassStateCatalog.CategoryBoss2 or
            ClassStateCatalog.CategoryBoss3 or ClassStateCatalog.CategoryBoss4 or
            ClassStateCatalog.CategoryBoss5);

    private static bool IsWeaponEnchantState(string name)
        => name is "主手临时附魔" or "副手临时附魔";

    private static bool IsPowerRegenState(string name)
        => name.EndsWith("基础恢复", StringComparison.Ordinal)
            || name.EndsWith("施法恢复", StringComparison.Ordinal);

    private static void AddStateField(
        JsonObject result,
        string name,
        int step,
        bool skipCommon,
        string classification)
    {
        if (skipCommon && CommonStateNames.Contains(name))
        {
            return;
        }

        var isUnitBoolean = ClassStateCatalog.IsUnitPrefixCategory(classification)
            && (name == classification + "可攻击"
                || name == classification + "可协助"
                || name == classification + "存活");
        result[name] = Field(step, BoolFieldNames.Contains(name) || isUnitBoolean
            ? "bool" : TimeValueEncoding.StateType(name) ?? "int", classification);
    }

    private static void AddGroupOffset(JsonObject groupJson, double? offset, string name, string type = "int")
    {
        if (offset is null)
        {
            return;
        }

        groupJson[name] = Field((int)offset.Value, type);
    }

    private static JsonObject Field(int step, string type, string? classification = null)
    {
        var field = new JsonObject
        {
            ["step"] = step,
            ["type"] = type
        };
        if (!string.IsNullOrWhiteSpace(classification))
        {
            field["category"] = classification;
        }

        return field;
    }

    private static JsonObject SpellField(
        int step,
        string displayName,
        long spellId,
        string metric,
        string displayType,
        bool highPrecision = false)
    {
        var field = Field(step, highPrecision ? TimeValueEncoding.Deciseconds : "int");
        AddSpellMetadata(field, displayName, spellId, metric, displayType);
        return field;
    }

    private static void AddSpellMetadata(
        JsonObject field,
        string displayName,
        long spellId,
        string metric,
        string displayType)
    {
        field["displayName"] = displayName;
        field["spellId"] = spellId;
        field["metric"] = metric;
        field["displayType"] = displayType;
    }

    private static JsonObject AuraField(
        int step,
        string displayName,
        long spellId,
        string scope,
        string metric,
        IEnumerable<long> aliases,
        string? classification = null,
        bool highPrecision = false)
    {
        var field = Field(step, highPrecision ? TimeValueEncoding.Deciseconds : "int", classification);
        field["displayName"] = displayName;
        field["spellId"] = spellId;
        field["scope"] = scope;
        field["metric"] = metric;
        field["spellIds"] = new JsonArray(aliases.Where(id => id > 0).Distinct().Select(id => JsonValue.Create(id)).ToArray());
        return field;
    }

    private static string EnsureSuffix(string name, string suffix)
        => name.EndsWith(suffix, StringComparison.Ordinal) ? name : name + suffix;

    private static string NormalizeStateName(string name)
        => string.Equals(name, "法术失败", StringComparison.Ordinal)
            ? ModuleSpecialActions.InsertSpellState
            : ClassStateCatalog.NormalizeName(name);
}
