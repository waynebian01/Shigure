using System.Text;
using System.Text.Json.Nodes;
using static Core.LuaLiteParser;

namespace Core;

/// <summary>
/// 将 Yonaguni class/*.lua 的 ClassBlocks 编译为 config/*.json（对齐 LoadPlayerBlocks 占位顺序）。
/// </summary>
internal static partial class YonaguniConfigConverter
{
    public sealed record UpdateResult(
        string ClassDirectory,
        IReadOnlyList<string> UpdatedFiles,
        IReadOnlyList<string> Warnings);

    public static UpdateResult UpdateFromClassDirectory(
        string classDirectory, string configDirectory, bool isForever, int? selectedClassId = null)
    {
        if (!Directory.Exists(classDirectory))
        {
            throw new DirectoryNotFoundException($"找不到 Yonaguni class 目录: {classDirectory}");
        }

        const string addonPrefix = AddonConventions.AddonName;
        var timelineSupported = EncounterTimelineStateLayout.IsSupported(isForever);
        var parsed = new Dictionary<int, (string Source, Dictionary<int, (JsonObject SpecJson, List<string> SpecWarnings)> CompiledSpecs)>();
        // 全量转换先验证并缓存所有职业的编译结果，避免超限留下半次更新，也避免通过校验后重复编译一遍。
        foreach (var (classId, _) in ClassNames.GetClasses())
        {
            if (selectedClassId is not null && selectedClassId != classId) continue;
            var fileName = ClassNames.GetConfigFileName(classId);
            var luaFileName = AddonConventions.GetClassLuaFileName(classId, isForever);
            var luaPath = Path.Combine(classDirectory, luaFileName);
            if (!File.Exists(luaPath)) continue;
            var source = File.ReadAllText(luaPath, Encoding.UTF8);
            var blocks = ExtractAssignedTable(source, AddonLuaNames.Assignment(source, "ClassBlocks"))
                ?? throw new InvalidDataException($"{luaFileName} 中未找到 ClassBlocks");
            var compiledSpecs = new Dictionary<int, (JsonObject SpecJson, List<string> SpecWarnings)>();
            for (var specId = 1; specId <= 4; specId++)
            {
                if (blocks.Get((long)specId) is TableValue spec)
                {
                    compiledSpecs[specId] = CompileSpec(spec, $"{fileName}[{specId}]",
                        NameplateStateLayout.SupportsImprovedGarrote(isForever, classId, specId),
                        timelineSupported, rejectPixelOverflow: true, isForever: isForever);
                }
            }
            parsed[classId] = (source, compiledSpecs);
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
            if (!parsed.TryGetValue(classId, out var compiled))
            {
                var luaPath = Path.Combine(classDirectory, AddonConventions.GetClassLuaFileName(classId, isForever));
                if (!isForever) warnings.Add($"跳过 {fileName}: 未找到 {luaPath}");
                continue;
            }

            var jsonPath = Path.Combine(configDirectory, $"{fileName}.json");
            var existing = File.Exists(jsonPath)
                ? JsonNode.Parse(File.ReadAllText(jsonPath)) as JsonObject ?? new JsonObject()
                : new JsonObject();

            var (lua, compiledSpecs) = compiled;
            var spellsList = ExtractAssignedTable(lua, AddonLuaNames.Assignment(lua, "spellsList"));
            var itemsList = ExtractAssignedTable(lua, AddonLuaNames.Assignment(lua, "itemsList"));

            var root = new JsonObject();
            PreserveMeta(existing, root);
            root["keymap"] ??= fileName.ToLowerInvariant() + ".json";
            if (spellsList is null)
            {
                warnings.Add($"{fileName}: 未找到 {addonPrefix}.spellsList，已保留现有一键法术");
            }
            else
            {
                CompileSpellMaps(spellsList, root, warnings, fileName, isForever);
            }

            if (itemsList is null)
            {
                warnings.Add($"{fileName}: 未找到 {addonPrefix}.itemsList，已保留现有一键物品");
            }
            else
            {
                CompileItemMaps(itemsList, root, warnings, fileName);
            }

            for (var specId = 1; specId <= 4; specId++)
            {
                if (!compiledSpecs.TryGetValue(specId, out var specResult))
                {
                    continue;
                }

                warnings.AddRange(specResult.SpecWarnings);
                if (specResult.SpecJson.Count > 0)
                {
                    root[specId.ToString()] = specResult.SpecJson;
                }
            }

            if (AtomicFile.WriteAllTextIfChanged(jsonPath, root.ToJsonString(AddonConventions.RelaxedJsonWriteOptions) + Environment.NewLine, Encoding.UTF8))
                updated.Add(jsonPath);
            converted++;
        }

        // 永久服只保留 class 目录中实际存在的职业，清除旧版遗留的职业配置。
        if (isForever && selectedClassId is null)
        {
            foreach (var (classId, _) in ClassNames.GetClasses())
            {
                var fileName = ClassNames.GetConfigFileName(classId);
                if (!File.Exists(Path.Combine(classDirectory, AddonConventions.GetClassLuaFileName(classId, isForever: true))))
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

        AtomicFile.WriteAllText(commonPath, root.ToJsonString(AddonConventions.RelaxedJsonWriteOptions) + Environment.NewLine, Encoding.UTF8);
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
}
