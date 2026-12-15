using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Core.LuaLiteParser;

namespace Core;

/// <summary>
/// 将 Fuyutsui class/*.lua 的 ClassBlocks 编译为 config/*.json（对齐 LoadPlayerBlocks 占位顺序）。
/// </summary>
internal static class FuyutsuiConfigConverter
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly HashSet<string> CommonStateNames = new(StringComparer.Ordinal)
    {
        "锚点", "职业", "专精"
    };

    private static readonly HashSet<string> BoolFieldNames = new(StringComparer.Ordinal)
    {
        "锚点", "有效性", "移动", "自动射击", "自动攻击"
    };

    private static readonly string[] StateCategoryOrder =
    [
        ClassStateCatalog.CategoryState,
        ClassStateCatalog.CategorySpecial,
        ClassStateCatalog.CategoryResource,
        ClassStateCatalog.CategoryRegion,
        ClassStateCatalog.CategoryConfig,
        ClassStateCatalog.CategoryTarget,
        ClassStateCatalog.CategoryFocus,
        ClassStateCatalog.CategoryMouseover,
        ClassStateCatalog.CategoryPet,
        ClassStateCatalog.CategoryBoss1,
        ClassStateCatalog.CategoryBoss2,
        ClassStateCatalog.CategoryBoss3,
        ClassStateCatalog.CategoryBoss4,
        ClassStateCatalog.CategoryBoss5
    ];

    public sealed record UpdateResult(
        string ClassDirectory,
        IReadOnlyList<string> UpdatedFiles,
        IReadOnlyList<string> Warnings);

    public static UpdateResult UpdateFromClassDirectory(string classDirectory, string configDirectory, int? selectedClassId = null)
    {
        if (!Directory.Exists(classDirectory))
        {
            throw new DirectoryNotFoundException($"找不到 Fuyutsui class 目录: {classDirectory}");
        }

        var isForever = string.Equals(Path.GetFileName(Path.GetDirectoryName(classDirectory)),
            "Shingen", StringComparison.OrdinalIgnoreCase);
        var parsed = new Dictionary<int, (string Source, TableValue Blocks)>();
        // 全量转换先验证所有职业，避免旧驱散展开后超限而留下半次配置更新。
        foreach (var (classId, _) in ClassNames.GetClasses())
        {
            if (selectedClassId is not null && selectedClassId != classId) continue;
            var fileName = ClassNames.GetConfigFileName(classId);
            var luaPath = Path.Combine(classDirectory, fileName + ".lua");
            if (!File.Exists(luaPath)) continue;
            var source = File.ReadAllText(luaPath, Encoding.UTF8);
            var blocks = ExtractAssignedTable(source, AddonLuaNames.Assignment(source, "ClassBlocks"))
                ?? throw new InvalidDataException($"{fileName}.lua 中未找到 ClassBlocks");
            parsed[classId] = (source, blocks);
            for (var specId = 1; specId <= 4; specId++)
                if (blocks.Get((long)specId) is TableValue spec)
                    CompileSpec(spec, $"{fileName}[{specId}]",
                        NameplateStateLayout.SupportsImprovedGarrote(classDirectory, classId, specId),
                        EncounterTimelineStateLayout.IsSupported(classDirectory), rejectPixelOverflow: true, isForever: isForever);
        }

        Directory.CreateDirectory(configDirectory);
        EnsureCommonConfig(configDirectory);
        var updated = new List<string>();
        var converted = 0;
        var warnings = new List<string>();

        foreach (var (classId, _) in ClassNames.GetClasses())
        {
            if (selectedClassId is not null && selectedClassId != classId) continue;
            var fileName = ClassNames.GetConfigFileName(classId);
            var luaPath = Path.Combine(classDirectory, $"{fileName}.lua");
            if (!File.Exists(luaPath))
            {
                if (!isForever) warnings.Add($"跳过 {fileName}: 未找到 {luaPath}");
                continue;
            }

            var jsonPath = Path.Combine(configDirectory, $"{fileName}.json");
            var existing = File.Exists(jsonPath)
                ? JsonNode.Parse(File.ReadAllText(jsonPath)) as JsonObject ?? new JsonObject()
                : new JsonObject();

            var (lua, classBlocks) = parsed[classId];
            var spellsList = ExtractAssignedTable(lua, AddonLuaNames.Assignment(lua, "spellsList"));
            var itemsList = ExtractAssignedTable(lua, AddonLuaNames.Assignment(lua, "itemsList"));

            var root = new JsonObject();
            PreserveMeta(existing, root);
            root["keymap"] ??= fileName.ToLowerInvariant() + ".json";
            if (spellsList is null)
            {
                warnings.Add($"{fileName}: 未找到 Fuyutsui.spellsList，已保留现有一键法术");
            }
            else
            {
                CompileSpellMaps(spellsList, root, warnings, fileName,
                    AddonLuaNames.Assignment(lua, "spellsList").StartsWith("Shingen.", StringComparison.Ordinal));
            }

            if (itemsList is null)
            {
                warnings.Add($"{fileName}: 未找到 Fuyutsui.itemsList，已保留现有一键物品");
            }
            else
            {
                CompileItemMaps(itemsList, root, warnings, fileName);
            }

            for (var specId = 1; specId <= 4; specId++)
            {
                if (classBlocks.Get((long)specId) is not TableValue specTable)
                {
                    continue;
                }

                var (specJson, specWarnings) = CompileSpec(specTable, $"{fileName}[{specId}]",
                    NameplateStateLayout.SupportsImprovedGarrote(classDirectory, classId, specId),
                    EncounterTimelineStateLayout.IsSupported(classDirectory), isForever: isForever);
                warnings.AddRange(specWarnings);
                if (specJson.Count > 0)
                {
                    root[specId.ToString()] = specJson;
                }
            }

            if (AtomicFile.WriteAllTextIfChanged(jsonPath, root.ToJsonString(WriteOptions) + Environment.NewLine, Encoding.UTF8))
                updated.Add(jsonPath);
            converted++;
        }

        // 永久服只保留 class 目录中实际存在的职业，清除旧版遗留的职业配置。
        if (isForever && selectedClassId is null)
        {
            foreach (var (classId, _) in ClassNames.GetClasses())
            {
                var fileName = ClassNames.GetConfigFileName(classId);
                if (!File.Exists(Path.Combine(classDirectory, fileName + ".lua")))
                {
                    var stalePath = Path.Combine(configDirectory, fileName + ".json");
                    if (File.Exists(stalePath)) File.Delete(stalePath);
                }
            }
        }

        if (converted == 0)
        {
            throw new InvalidOperationException("未成功转换任何职业配置。");
        }

        return new UpdateResult(classDirectory, updated, warnings);
    }

    private static void EnsureCommonConfig(string configDirectory)
    {
        var commonPath = Path.Combine(configDirectory, ConfigService.CommonConfigFileName);
        if (File.Exists(commonPath))
        {
            return;
        }

        var root = new JsonObject
        {
            ["锚点"] = new JsonObject
            {
                ["step"] = 1,
                ["type"] = "bool"
            },
            ["职业"] = new JsonObject
            {
                ["step"] = 2,
                ["type"] = "int"
            },
            ["专精"] = new JsonObject
            {
                ["step"] = 3,
                ["type"] = "int"
            }
        };

        File.WriteAllText(commonPath, root.ToJsonString(WriteOptions) + Environment.NewLine, Encoding.UTF8);
    }

    private static void PreserveMeta(JsonObject existing, JsonObject target)
    {
        foreach (var key in new[] { "keymap", "一键法术", ModuleSpecialActions.OneKeyItem })
        {
            if (existing[key] is { } node)
            {
                target[key] = node.DeepClone();
            }
        }
    }

    private static void CompileSpellMaps(
        TableValue spellsList,
        JsonObject target,
        List<string> warnings,
        string label,
        bool supportsRankGroups)
    {
        var oneKeySpells = new SortedDictionary<int, long>();
        var representatives = new Dictionary<int, (long SpellId, int? Rank, string? Name)>();

        foreach (var (key, value) in spellsList.Entries)
        {
            if (value is not TableValue spell)
            {
                continue;
            }

            var indexValue = spell.GetNumber("index");
            var spellIdValue = key switch
            {
                long number => (double)number,
                int number => number,
                double number => number,
                NumberValue number => (double)number.AsInt(),
                _ => spell.GetNumber("spellId")
            };
            if (indexValue is null
                || indexValue.Value <= 0
                || indexValue.Value > int.MaxValue
                || indexValue.Value != Math.Truncate(indexValue.Value)
                || spellIdValue is null
                || spellIdValue.Value <= 0
                || spellIdValue.Value != Math.Truncate(spellIdValue.Value))
            {
                warnings.Add($"{label}: spellsList 条目缺少有效 index/spellId，已跳过");
                continue;
            }

            var index = (int)indexValue.Value;
            var spellId = (long)spellIdValue.Value;
            var rank = ClassBlocksStore.ReadSpellRank(spell);
            var name = spell.GetString("name");
            if (representatives.TryGetValue(index, out var existing)
                && (supportsRankGroups || (rank is not null && existing.Rank is not null))
                && string.Equals(name, existing.Name, StringComparison.Ordinal))
            {
                // 等级共享索引是合法技能组；用最低等级及最小 ID 稳定生成反向映射。
                var candidateRank = rank ?? int.MaxValue;
                var existingRank = existing.Rank ?? int.MaxValue;
                if (candidateRank < existingRank || (candidateRank == existingRank && spellId < existing.SpellId))
                {
                    oneKeySpells[index] = spellId;
                    representatives[index] = (spellId, rank, name);
                }
                continue;
            }
            AddSpellMapEntry(oneKeySpells, index, (long)spellIdValue.Value, "一键法术", warnings, label);
            representatives.TryAdd(index, (spellId, rank, name));
        }

        target[ModuleSpecialActions.OneKeySpell] = ToSpellMap(oneKeySpells);
    }

    private static void CompileItemMaps(
        TableValue itemsList,
        JsonObject target,
        List<string> warnings,
        string label)
    {
        var oneKeyItems = new SortedDictionary<int, long>();

        foreach (var (key, value) in itemsList.Entries)
        {
            if (value is not TableValue item)
            {
                continue;
            }

            var indexValue = item.GetNumber("index");
            var itemIdValue = key switch
            {
                long number => (double)number,
                int number => number,
                double number => number,
                NumberValue number => (double)number.AsInt(),
                _ => item.GetNumber("itemId")
            };
            if (indexValue is null
                || indexValue.Value <= 0
                || indexValue.Value > int.MaxValue
                || indexValue.Value != Math.Truncate(indexValue.Value)
                || itemIdValue is null
                || itemIdValue.Value <= 0
                || itemIdValue.Value != Math.Truncate(itemIdValue.Value))
            {
                warnings.Add($"{label}: itemsList 条目缺少有效 index/itemId，已跳过");
                continue;
            }

            var index = (int)indexValue.Value;
            AddSpellMapEntry(oneKeyItems, index, (long)itemIdValue.Value, ModuleSpecialActions.OneKeyItem, warnings, label);
        }

        target[ModuleSpecialActions.OneKeyItem] = ToSpellMap(oneKeyItems);
    }

    private static void AddSpellMapEntry(
        IDictionary<int, long> target,
        int index,
        long spellId,
        string mapName,
        List<string> warnings,
        string label)
    {
        if (!target.TryGetValue(index, out var existingName))
        {
            target[index] = spellId;
            return;
        }

        if (existingName != spellId)
        {
            warnings.Add(
                $"{label}: {mapName} index {index} 同时对应 id {existingName} 和 {spellId}，已保留前者");
        }
    }

    private static JsonObject ToSpellMap(IEnumerable<KeyValuePair<int, long>> spells)
    {
        var result = new JsonObject();
        foreach (var (index, spellId) in spells)
        {
            result[index.ToString()] = spellId;
        }

        return result;
    }

    internal sealed class PixelCapacityExceededException(string label, string region, int requiredPixels)
        : InvalidOperationException(
            $"布局校验失败：{label} 的{region}布局需要 {requiredPixels} 格，超过单像素行 {MainPixelLayout.MaxCapacity} 格上限；配置和宏均未写入。");

    public static void EnsurePixelCapacity(
        ClassBlocksStore.SpecBlocks spec, string label, bool supportsImprovedGarrote, bool supportsEncounterTimeline)
    {
        // 用实际保存格式走同一转换流程，避免容量检查与 config 的像素占位规则不一致。
        var source = "ClassBlocks = " + ClassBlocksStore.SerializeClassBlocks(
            new Dictionary<int, ClassBlocksStore.SpecBlocks> { [1] = spec });
        var blocks = ExtractAssignedTable(source, "ClassBlocks")
            ?? throw new InvalidDataException("无法解析合并后的职业配置。");
        var specTable = blocks.Get(1L) as TableValue
            ?? throw new InvalidDataException("无法解析合并后的专精配置。");
        CompileSpec(specTable, label, supportsImprovedGarrote, supportsEncounterTimeline, rejectPixelOverflow: true);
    }

    private static (JsonObject Spec, List<string> Warnings) CompileSpec(
        TableValue spec, string label, bool supportsImprovedGarrote, bool supportsEncounterTimeline,
        bool rejectPixelOverflow = false, bool isForever = false)
    {
        var warnings = new List<string>();
        var result = new JsonObject();
        var index = 1;

        // states
        if (spec.GetTable("states") is { } states)
        {
            var nested = StateCategoryOrder.Any(category => states.GetTable(category) is not null);

            if (nested)
            {
                foreach (var category in StateCategoryOrder)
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
                        var key = IsUnitStateCategory(category)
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

        var aurasObject = new JsonObject();
        // auras：按 player → target → focus → boss1–5 排列；层数格紧接对应的光环格。
        if (spec.GetTable("auras") is { } auras)
        {
            var nested = auras.GetTable("player") is not null
                || auras.GetTable("target") is not null
                || auras.GetTable("focus") is not null
                || Enumerable.Range(1, 5).Any(index => auras.GetTable($"boss{index}") is not null);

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
        }

        var spellsObject = new JsonObject();
        var countSpellIds = new HashSet<long>();

        if (spec.GetTable("spells") is { } spells)
        {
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

                var castCount = spell.GetBool("castCount") == true;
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
        }

        if (spec.GetTable("talents") is { } talents)
        {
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

        foreach (var entry in OverrideSpellLayout.Read(spec.GetTable("override")))
        {
            var field = Field(index++, "int", OverrideSpellLayout.Category);
            field["displayName"] = entry.Name;
            field["spellId"] = entry.OriginalId;
            result[OverrideSpellLayout.FieldKey(entry.OriginalId)] = field;
        }

        foreach (var identifier in CurrentSpellLayout.ReadSpec(spec))
        {
            var key = CurrentSpellLayout.Prefix + identifier;
            if (result.ContainsKey(key)) throw new InvalidDataException($"{label}: 技能列队字段“{key}”与已有状态重复。");
            result[key] = Field(index++, "bool", CurrentSpellLayout.Category);
        }

        if (supportsEncounterTimeline && spec.GetBool("timeline") == true)
        {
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

        if (spec.GetTable("items") is { } items)
        {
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

        if (spec.GetTable("equippedItems") is { } equippedItems)
        {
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

        if (TraitsLayout.Read(spec.GetTable("traits")) is { HasAny: true } traits)
        {
            var traitsStart = index;
            var countField = Field(index++, "int", TraitsLayout.Category);
            countField["displayName"] = TraitsLayout.CountDisplayName;
            result[TraitsLayout.CountField] = countField;

            if (traits.Spent)
            {
                for (var treeIndex = 1; treeIndex <= TraitsLayout.TreeCount; treeIndex++)
                {
                    var spentField = Field(index++, "int", TraitsLayout.Category);
                    spentField["displayName"] = TraitsLayout.SpentDisplayName(treeIndex);
                    result[TraitsLayout.SpentField(treeIndex)] = spentField;
                }
            }

            result["traits"] = new JsonObject
            {
                ["start"] = traitsStart,
                ["spent"] = traits.Spent,
                ["ranks"] = traits.Ranks
            };
        }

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

        // group：独立占用队伍像素行（Row 1，含前置 160 格生命 RGB24），成员偏移从 1 起算，start = 0。
        if (spec.GetTable("group") is { } group)
        {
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
                AddGroupOffset(groupJson, ++groupFieldCount, GroupStateLayout.DisplayName(field));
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
                    if (auraInfo.GetBool("maxApps") == true)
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

        if (spec.GetTable("nameplates") is { } nameplates)
        {
            // 姓名板位于主像素行（Row 0）尾部：先 7 格单位映射，再每槽生命值/距离/战斗及可选字段。
            var regionStart = index;
            var nameplateJson = new JsonObject
            {
                ["start"] = regionStart,
                ["mappingCount"] = NameplateStateLayout.MappingFieldCount,
                ["healthPercent"] = NameplateStateLayout.HealthPercentOffset,
                ["range"] = NameplateStateLayout.RangeOffset,
                ["combat"] = NameplateStateLayout.CombatOffset,
                ["auraStart"] = NameplateStateLayout.AuraStartOffset
            };
            var fieldCount = NameplateStateLayout.FixedFieldCount;
            if (nameplates.GetTable("auras") is { } nameplateAuras)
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
                    if (aura.GetBool("maxApps") == true)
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

            if (supportsImprovedGarrote && nameplates.GetBool("improvedGarrote") != false)
            {
                nameplateJson["improvedGarroteOffset"] = ++fieldCount;
            }
            if (nameplates.GetBool("threat") == true)
            {
                nameplateJson["threatOffset"] = ++fieldCount;
            }
            if (nameplates.GetBool("castSpell") == true)
            {
                nameplateJson["castSpellOffset"] = ++fieldCount;
                nameplateJson["castSpellPayloadOffset"] = ++fieldCount;
            }
            if (nameplates.GetBool("castCountdown") == true)
            {
                nameplateJson["castCountdownOffset"] = ++fieldCount;
            }
            nameplateJson["num"] = fieldCount;
            var totalPixels = NameplateStateLayout.TotalPixelCount(fieldCount);
            if (regionStart + totalPixels - 1 > MainPixelLayout.MaxCapacity)
            {
                if (rejectPixelOverflow)
                {
                    throw new PixelCapacityExceededException(label, "姓名板", regionStart + totalPixels - 1);
                }
                warnings.Add(
                    $"{label}: 姓名板需要 {totalPixels} 格（映射 {NameplateStateLayout.MappingFieldCount} + {NameplateStateLayout.SlotCount}×{fieldCount}），超过主像素行 {MainPixelLayout.MaxCapacity} 格上限，已停用姓名板");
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
                        ["category"] = NameplateStateLayout.MappingClassification
                    };
                }

                result["nameplates"] = nameplateJson;
            }
        }

        return (result, warnings);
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

            if (aura.GetBool("maxApps") == true)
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
                    NumberValue number => number.AsInt(),
                    _ => (long?)null
                };
                if (id is > 0 && !result.Contains(id.Value))
                {
                    result.Add(id.Value);
                }
            }
        }

        return result;
    }

    private static bool IsHealthRgbState(string category, string stateName)
        => stateName is "当前生命值" or "最大生命值" or "治疗预估" or "治疗吸收"
            && (category == ClassStateCatalog.CategoryState || IsUnitStateCategory(category));

    private static bool IsRgbState(string category, string stateName)
        => IsHealthRgbState(category, stateName)
           || (stateName is "当前法力值" or "最大法力值" && category == ClassStateCatalog.CategoryResource)
           || (category == ClassStateCatalog.CategorySpecial && IsWeaponEnchantState(stateName))
           || (category == ClassStateCatalog.CategoryResource && IsPowerRegenState(stateName))
           || (stateName is "地图" or "首领战" && category == ClassStateCatalog.CategoryRegion)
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

    private static void AddGroupOffset(JsonObject groupJson, double? offset, string name)
    {
        if (offset is null)
        {
            return;
        }

        groupJson[name] = Field((int)offset.Value, "int");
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

    private static bool IsUnitStateCategory(string category)
        => category is ClassStateCatalog.CategoryTarget
            or ClassStateCatalog.CategoryFocus
            or ClassStateCatalog.CategoryMouseover
            or ClassStateCatalog.CategoryPet
            or ClassStateCatalog.CategoryBoss1
            or ClassStateCatalog.CategoryBoss2
            or ClassStateCatalog.CategoryBoss3
            or ClassStateCatalog.CategoryBoss4
            or ClassStateCatalog.CategoryBoss5;
}
