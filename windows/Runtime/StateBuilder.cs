using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Core;

public sealed class StateBuilder : IRuntimeStateBuilder
{
    private enum PixelRowKind
    {
        Main,
        Nameplate,
        Group
    }

    private static PixelRowKind ParseRowKind(string? rowName) => rowName switch
    {
        MainPixelLayout.NameplateRowName => PixelRowKind.Nameplate,
        MainPixelLayout.GroupRowName => PixelRowKind.Group,
        _ => PixelRowKind.Main
    };

    private static readonly string[] SlotKeys = Enumerable.Range(0, Math.Max(GroupStateLayout.SlotCount, NameplateStateLayout.SlotCount) + 1)
        .Select(static i => i.ToString(CultureInfo.InvariantCulture))
        .ToArray();
    private static readonly ConcurrentDictionary<long, string> TraitRankFieldCache = new();
    private static string SlotKey(int slot)
        => (uint)slot < (uint)SlotKeys.Length ? SlotKeys[slot] : slot.ToString(CultureInfo.InvariantCulture);

    private readonly ConfigService _config;
    private readonly BoundedCache<(int Class, int Spec), DecodeLayout> _layouts;
    private sealed record FieldLayout(string Name, int? Step, bool Bar, string? Type, string[] Aliases, bool AuraValue,
        string? ExistsKey, string[] AliasExistsKeys, PixelRowKind Row);
    private sealed record TraitsDecodeLayout(int Start, bool Spent, bool Ranks, int TreeCount, bool HasClassCount)
    {
        public int ClassCountStep => Start + TraitsLayout.CountPixels + (Spent ? TreeCount : 0);
        public int RanksStart => ClassCountStep + (HasClassCount && Ranks ? TraitsLayout.ClassCountPixels : 0);
    }
    private sealed record GroupHealthRowLayout(bool Health, bool HealthMax, bool IncomingHeals, bool HealAbsorbs, string Type);
    private sealed record GroupLayout(int Start, int Stride, FieldLayout[] Fields, GroupHealthRowLayout? HealthRow, PixelRowKind Row);
    private sealed record DecodeLayout(FieldLayout[] Fields, FieldLayout[] Spells, FieldLayout[] Auras,
        TraitsDecodeLayout? Traits, GroupLayout? Group, NameplateLayout? Nameplates, bool HasSpells, bool HasAuras, IReadOnlyDictionary<string, long> ItemIds,
        IReadOnlyDictionary<string, string> OverrideNames, IReadOnlyDictionary<string, string> SpellTypes,
        IReadOnlyDictionary<string, IReadOnlyList<long>> AuraIds, IReadOnlyDictionary<string, string[]> GroupAliases);

    private sealed record PlateAura(string Key, string ExistsKey, string AppsKey, int Offset, int? AppsOffset, string? Type,
        string? Name, string? NameExistsKey, string? NameAppsKey, string[] Values, string[] Applications, string[] Exists);
    private sealed record NameplateLayout(int Start, int Count, int? Garrote, int? Threat, int? Cast, int? Countdown, int? Target, PlateAura[] Auras, PixelRowKind Row);

    private static NameplateLayout? PlateLayout(JsonObject? config)
    {
        if (config is null) return null;
        var auras = (config["auras"] as JsonArray)?.Select((node, index) =>
        {
            var aura = node as JsonObject;
            string[] Aliases(string metric)
            {
                var aliases = new Dictionary<string, object?>();
                if (aura is not null) AddNameplateAuraIds(aliases, aura, null, metric);
                return aliases.Keys.ToArray();
            }
            var key = $"光环{index + 1}";
            var name = JsonHelpers.GetString(aura?["name"]);
            var hasName = !string.IsNullOrWhiteSpace(name);
            return new PlateAura(key, key + "存在", key + "层数",
                JsonHelpers.GetInt(aura?["valueOffset"]) ?? NameplateStateLayout.AuraStartOffset + index,
                JsonHelpers.GetInt(aura?["appsOffset"]), JsonHelpers.GetString(aura?["type"]),
                hasName ? name : null, hasName ? name + "存在" : null, hasName ? name + "层数" : null,
                Aliases(SpellFieldKey.AuraValue), Aliases(SpellFieldKey.AuraApplications), Aliases(SpellFieldKey.AuraExists));
        }).ToArray() ?? [];
        return new(JsonHelpers.GetInt(config["start"]) ?? 0, JsonHelpers.GetInt(config["num"]) ?? 0,
            JsonHelpers.GetInt(config["improvedGarroteOffset"]), JsonHelpers.GetInt(config["threatOffset"]),
            JsonHelpers.GetInt(config["castSpellOffset"]), JsonHelpers.GetInt(config["castCountdownOffset"]),
            JsonHelpers.GetInt(config["targetOffset"]), auras, ParseRowKind(JsonHelpers.GetString(config["row"])));
    }

    private static FieldLayout[] Fields(JsonObject? config, bool scope = true)
        => config is null ? [] : config.Where(pair => pair.Value is JsonObject field && field.ContainsKey("step"))
            .Select(pair =>
            {
                var field = (JsonObject)pair.Value!;
                var bar = JsonHelpers.GetString(field["step"]) == "bar";
                var aliases = new Dictionary<string, object?>();
                AddAuraAliases(aliases, field, null, scope);
                var aliasKeys = aliases.Keys.ToArray();
                var name = scope ? pair.Key : GroupDispelCatalog.NormalizeFieldName(pair.Key);
                var isAuraValue = JsonHelpers.GetString(field["metric"]) == SpellFieldKey.AuraValue
                    && pair.Key.EndsWith(".value", StringComparison.Ordinal);
                var existsKey = isAuraValue ? name[..^SpellFieldKey.AuraValue.Length] + SpellFieldKey.AuraExists : null;
                var aliasExistsKeys = isAuraValue && aliasKeys.Length > 0
                    ? aliasKeys.Select(alias => alias[..^SpellFieldKey.AuraValue.Length] + SpellFieldKey.AuraExists).ToArray()
                    : [];
                return new FieldLayout(name,
                    JsonHelpers.GetInt(field[bar ? "bar" : "step"]), bar, JsonHelpers.GetString(field["type"]), aliasKeys,
                    isAuraValue, existsKey, aliasExistsKeys,
                    ParseRowKind(JsonHelpers.GetString(field["row"])));
            }).ToArray();

    private DecodeLayout CreateLayout(int classId, int specId)
    {
        var config = _config.BuildStateConfig(classId, specId);
        var spells = config["spells"] as JsonObject;
        var auras = config["auras"] as JsonObject;
        var group = config["group"] as JsonObject;
        var rootFields = Fields(config);
        var items = new Dictionary<string, long>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in rootFields)
        {
            var definition = (JsonObject)config[field.Name]!;
            if (JsonHelpers.GetLong(definition["itemId"]) is > 0 and var id) items[field.Name] = id;
            if (field.Name.StartsWith(OverrideSpellLayout.Prefix, StringComparison.Ordinal)
                || field.Name.StartsWith("talent.", StringComparison.Ordinal))
                names[field.Name] = $"{JsonHelpers.GetString(definition["displayName"]) ?? field.Name} / {JsonHelpers.GetLong(definition["spellId"])}";
        }
        TraitsDecodeLayout? traits = null;
        if (config["traits"] is JsonObject traitsJson && JsonHelpers.GetInt(traitsJson["start"]) is > 0 and var traitsStart)
        {
            var spent = traitsJson["spent"]?.GetValue<bool>() == true;
            var ranks = traitsJson["ranks"]?.GetValue<bool>() == true;
            var treeCount = JsonHelpers.GetInt(traitsJson["treeCount"]) is > 0 and var tc ? tc : TraitsLayout.ForeverTreeCount;
            var hasClassCount = traitsJson["hasClassCount"]?.GetValue<bool>() == true;
            if (spent || ranks) traits = new(traitsStart, spent, ranks, treeCount, hasClassCount);
        }
        GroupHealthRowLayout? groupHealthRow = null;
        if (group?["healthRow"] is JsonObject hr)
        {
            groupHealthRow = new(
                hr["health"]?.GetValue<bool>() == true,
                hr["healthMax"]?.GetValue<bool>() == true,
                hr["incomingHeals"]?.GetValue<bool>() == true,
                hr["healAbsorbs"]?.GetValue<bool>() == true,
                JsonHelpers.GetString(hr["type"]) ?? "int");
        }
        GroupLayout? groupLayout = null;
        if (group is not null)
        {
            var groupFields = Fields(group, false);
            var groupStride = JsonHelpers.GetInt(group["num"]) ?? groupFields.Length;
            groupLayout = new(JsonHelpers.GetInt(group["start"]) ?? 26, groupStride, groupFields, groupHealthRow,
                ParseRowKind(JsonHelpers.GetString(group["row"])));
        }
        // 静态元数据在构建布局后永不修改，冻结为不可变字典供渲染快照零拷贝复用。
        return new(rootFields, Fields(spells), Fields(auras),
            traits,
            groupLayout,
            PlateLayout(config["nameplates"] as JsonObject), spells is not null, auras is not null,
            items.ToFrozenDictionary(StringComparer.Ordinal),
            names.ToFrozenDictionary(StringComparer.Ordinal),
            spells is null ? FrozenDictionary<string, string>.Empty : BuildSpellDisplayTypes(spells).ToFrozenDictionary(StringComparer.Ordinal),
            auras is null ? FrozenDictionary<string, IReadOnlyList<long>>.Empty : BuildAuraDisplayIds(auras).ToFrozenDictionary(StringComparer.Ordinal),
            group is null ? FrozenDictionary<string, string[]>.Empty : BuildGroupFieldAliases(group).ToFrozenDictionary(StringComparer.Ordinal));
    }

    private static Dictionary<string, object?> DecodeFields(FieldLayout[] fields,
        IReadOnlyDictionary<int, int> row, IReadOnlyDictionary<int, int> bars, int offset = 0,
        int dynamicThreshold = int.MaxValue, int dynamicOffset = 0,
        IReadOnlyDictionary<int, int>? groupRow = null,
        IReadOnlyDictionary<int, int>? nameplateRow = null)
    {
        var values = new Dictionary<string, object?>(fields.Length, StringComparer.Ordinal);
        foreach (var field in fields)
        {
            var data = field.Bar
                ? bars
                : field.Row switch
                {
                    PixelRowKind.Group => groupRow ?? FrozenDictionary<int, int>.Empty,
                    PixelRowKind.Nameplate => nameplateRow ?? FrozenDictionary<int, int>.Empty,
                    _ => row
                };
            var applyDynamicOffset = !field.Bar && field.Row == PixelRowKind.Main && dynamicOffset > 0;
            int? raw = field.Step is { } step
                && data.TryGetValue(
                    step + (field.Bar ? 0 : offset + (applyDynamicOffset && step >= dynamicThreshold ? dynamicOffset : 0)),
                    out var number)
                ? number
                : null;
            var value = raw is null && (field.AuraValue || field.Type == TimeValueEncoding.PowerRegenTenths)
                ? null : ConvertRawValue(raw, field.Type);
            values[field.Name] = value;
            foreach (var alias in field.Aliases) values[alias] = value;
            if (field.ExistsKey is { } existsKey)
            {
                var exists = raw.HasValue ? 1 : 0;
                values[existsKey] = exists;
                foreach (var aliasExists in field.AliasExistsKeys)
                    values[aliasExists] = exists;
            }
        }
        return values;
    }

    public StateBuilder(ConfigService config)
    {
        _config = config;
        _layouts = new(64, key => CreateLayout(key.Class, key.Spec));
    }

    public GameState Build(
        IReadOnlyDictionary<int, int> rowData,
        IReadOnlyDictionary<int, int> barData,
        IReadOnlyDictionary<int, GroupMemberHealthRaw>? groupHealthData = null,
        IReadOnlyDictionary<int, int>? groupRowData = null,
        IReadOnlyDictionary<int, int>? nameplateRowData = null)
    {
        using var measurement = RuntimeMetrics.Measure("state");
        var classId = rowData.TryGetValue(2, out var cid) ? cid : 0;
        var specId = rowData.TryGetValue(3, out var sid) ? sid : 0;
        var layout = _layouts.Get((classId, specId));
        var dynamicOffset = 0;
        var dynamicThreshold = int.MaxValue;
        Dictionary<long, int>? traitRanks = null;
        Dictionary<long, int>? traitTrees = null;
        if (layout.Traits is { } traits)
        {
            var traitCount = rowData.TryGetValue(traits.Start, out var rawCount)
                ? Math.Clamp(rawCount, 0, TraitsLayout.MaxCount)
                : 0;
            if (traits.Ranks)
            {
                dynamicThreshold = traits.RanksStart;
                dynamicOffset = traitCount * TraitsLayout.PixelsPerRank;
                traitRanks = new Dictionary<long, int>(traitCount);
                var classCount = 0;
                if (traits.HasClassCount)
                {
                    classCount = rowData.TryGetValue(traits.ClassCountStep, out var rawClassCount)
                        ? Math.Clamp(rawClassCount, 0, traitCount)
                        : 0;
                    traitTrees = new Dictionary<long, int>(traitCount);
                }
                for (var i = 0; i < traitCount; i++)
                {
                    var baseStep = traits.RanksStart + i * TraitsLayout.PixelsPerRank;
                    var spellId = rowData.TryGetValue(baseStep, out var rawSpell) ? (long)rawSpell : 0L;
                    var rank = rowData.TryGetValue(baseStep + TraitsLayout.RankValueOffset, out var rawRank) ? rawRank : 0;
                    if (spellId > 0)
                    {
                        traitRanks[spellId] = rank;
                        if (traitTrees is not null)
                        {
                            traitTrees[spellId] = i < classCount ? 1 : 2;
                        }
                    }
                }
            }
        }
        var emptyRow = System.Collections.Frozen.FrozenDictionary<int, int>.Empty;
        var result = DecodeFields(layout.Fields, rowData, barData, 0, dynamicThreshold, dynamicOffset, groupRowData, nameplateRowData);
        if (traitRanks is not null)
        {
            result["$traitRanks"] = traitRanks;
            if (traitTrees is not null)
            {
                result["$traitTrees"] = traitTrees;
            }
            foreach (var (spellId, rank) in traitRanks)
            {
                result[TraitRankFieldCache.GetOrAdd(spellId, static id => TraitsLayout.RankField(id))] = rank;
            }
        }
        groupHealthData ??= System.Collections.Frozen.FrozenDictionary<int, GroupMemberHealthRaw>.Empty;
        if (layout.OverrideNames.Count > 0) result["$overrideDisplayNames"] = layout.OverrideNames;

        if (result.TryGetValue("战斗计时(秒)", out var combatSeconds)
            && combatSeconds is int seconds)
        {
            result[BuiltinConditionFields.TotalCombatTimeSeconds] = seconds;
        }

        if (layout.ItemIds.Count > 0) result["$itemIds"] = layout.ItemIds;
        if (layout.HasSpells)
        {
            result["spells"] = DecodeFields(layout.Spells, rowData, barData);
            result["$spellDisplayTypes"] = layout.SpellTypes;
        }
        if (layout.HasAuras)
        {
            result["auras"] = DecodeFields(layout.Auras, rowData, barData);
            result["$auraDisplayIds"] = layout.AuraIds;
        }
        if (layout.Group is { } group)
        {
            var groupSource = group.Row == PixelRowKind.Group ? (groupRowData ?? emptyRow) : rowData;
            var groupDynamicOffset = group.Row == PixelRowKind.Main ? dynamicOffset : 0;
            result["group"] = BuildGroup(group, groupSource, barData, groupHealthData, groupDynamicOffset);
            result["$groupFieldAliases"] = layout.GroupAliases;
        }
        if (layout.Nameplates is { } nameplates)
        {
            var nameplateSource = nameplates.Row == PixelRowKind.Nameplate
                ? (nameplateRowData ?? emptyRow)
                : rowData;
            var nameplateDynamicOffset = nameplates.Row == PixelRowKind.Main ? dynamicOffset : 0;
            result["nameplates"] = BuildNameplates(nameplates, nameplateSource, nameplateDynamicOffset);
        }

        return new GameState(result);
    }

    private static int ReadNameplateField(
        IReadOnlyDictionary<int, int> rowData, bool present, int regionStart, int count, int slot, int offset)
        => present && offset > 0 && offset <= count
           && rowData.TryGetValue(NameplateStateLayout.SlotPixelIndex(regionStart, count, slot, offset), out var value)
            ? value : 0;

    private static Dictionary<string, IReadOnlyDictionary<string, object?>> BuildNameplates(
        NameplateLayout layout, IReadOnlyDictionary<int, int> rowData, int dynamicOffset = 0)
    {
        var regionStart = layout.Start + dynamicOffset;
        var result = new Dictionary<string, IReadOnlyDictionary<string, object?>>(NameplateStateLayout.SlotCount);
        for (var slot = 1; slot <= NameplateStateLayout.SlotCount; slot++)
        {
            var firstPixel = NameplateStateLayout.SlotPixelIndex(regionStart, layout.Count, slot, 1);
            var present = regionStart > 0 && layout.Count > 0 && rowData.ContainsKey(firstPixel);
            var values = new Dictionary<string, object?>(8 + layout.Auras.Length * 4)
            {
                ["存在"] = present,
                ["生命值"] = ReadNameplateField(rowData, present, regionStart, layout.Count, slot, NameplateStateLayout.HealthPercentOffset),
                ["距离"] = ReadNameplateField(rowData, present, regionStart, layout.Count, slot, NameplateStateLayout.RangeOffset),
                ["战斗"] = ReadNameplateField(rowData, present, regionStart, layout.Count, slot, NameplateStateLayout.CombatOffset) != 0
            };
            if (layout.Garrote is > 0 and var garrote && garrote <= layout.Count)
                values[NameplateStateLayout.ImprovedGarroteField] = ReadNameplateField(rowData, present, regionStart, layout.Count, slot, garrote);
            if (layout.Threat is > 0 and var threat && threat <= layout.Count)
                values[NameplateStateLayout.ThreatField] = ReadNameplateField(rowData, present, regionStart, layout.Count, slot, threat);
            if (layout.Cast is > 0 and var cast && cast <= layout.Count)
                values[NameplateStateLayout.CastSpellField] = ReadNameplateField(rowData, present, regionStart, layout.Count, slot, cast);
            if (layout.Countdown is > 0 and var countdown && countdown <= layout.Count)
                values[NameplateStateLayout.CastCountdownField] = TimeValueEncoding.Decode(
                    ReadNameplateField(rowData, present, regionStart, layout.Count, slot, countdown), TimeValueEncoding.Deciseconds);
            if (layout.Target is > 0 and var target && target <= layout.Count)
                values[NameplateStateLayout.TargetField] = ReadNameplateField(rowData, present, regionStart, layout.Count, slot, target);
            foreach (var aura in layout.Auras)
            {
                var rawAura = 0;
                var hasAura = present && aura.Offset > 0 && aura.Offset <= layout.Count
                    && rowData.TryGetValue(NameplateStateLayout.SlotPixelIndex(regionStart, layout.Count, slot, aura.Offset), out rawAura);
                object? value = hasAura ? TimeValueEncoding.Decode(rawAura, aura.Type) : null;
                values[aura.Key] = value;
                if (aura.Name is not null) values.TryAdd(aura.Name, value);
                foreach (var alias in aura.Values) values[alias] = value;
                var exists = hasAura ? 1 : 0;
                values[aura.ExistsKey] = exists;
                if (aura.NameExistsKey is not null) values.TryAdd(aura.NameExistsKey, exists);
                foreach (var alias in aura.Exists) values[alias] = exists;
                if (aura.AppsOffset is > 0 and var apps)
                {
                    var applications = ReadNameplateField(rowData, present, regionStart, layout.Count, slot, apps);
                    values[aura.AppsKey] = applications;
                    if (aura.NameAppsKey is not null) values.TryAdd(aura.NameAppsKey, applications);
                    foreach (var alias in aura.Applications) values[alias] = applications;
                }
            }
            result[SlotKey(slot)] = values;
        }
        return result;
    }

    // 显示按配置字段保留一份 ID 列表；别名仍留在运行状态中供条件查询。
    private static Dictionary<string, IReadOnlyList<long>> BuildAuraDisplayIds(JsonObject fieldsConfig)
    {
        var result = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal);
        foreach (var (fieldName, node) in fieldsConfig)
        {
            if (node is not JsonObject field || !field.ContainsKey("step"))
            {
                continue;
            }

            var ids = new List<long>();
            if (SpellFieldKey.TryParseAura($"auras.{fieldName}", out _, out var spellId, out _))
            {
                ids.Add(spellId);
            }

            if (JsonHelpers.Get(field, "spellIds") is JsonArray aliases)
            {
                foreach (var alias in aliases)
                {
                    if (JsonHelpers.GetLong(alias) is > 0 and var id && !ids.Contains(id))
                    {
                        ids.Add(id);
                    }
                }
            }

            result[fieldName] = ids.ToArray();
        }

        return result;
    }

    private static Dictionary<string, string> BuildSpellDisplayTypes(JsonObject fieldsConfig)
    {
        var values = new Dictionary<string, string>();
        foreach (var (fieldName, node) in fieldsConfig)
        {
            if (node is not JsonObject field)
            {
                continue;
            }

            var displayType = JsonHelpers.GetString(JsonHelpers.Get(field, "displayType"));
            if (!string.IsNullOrWhiteSpace(displayType))
            {
                values[fieldName] = displayType;
            }
        }

        return values;
    }

    private static Dictionary<string, string[]> BuildGroupFieldAliases(JsonObject config)
    {
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (key, node) in config)
        {
            if (node is not JsonObject field || !field.ContainsKey("step")) continue;
            var id = JsonHelpers.GetLong(field["spellId"]);
            var metric = JsonHelpers.GetString(field["metric"]);
            if (id is not > 0 || string.IsNullOrWhiteSpace(metric) || field["spellIds"] is not JsonArray aliases) continue;
            result[key] = aliases.Select(JsonHelpers.GetLong)
                .Where(alias => alias is > 0 && alias != id)
                .Select(alias => SpellFieldKey.AuraMember(alias!.Value, metric)).ToArray();
        }
        return result;
    }

    private static Dictionary<string, IReadOnlyDictionary<string, object?>> BuildGroup(
        GroupLayout layout,
        IReadOnlyDictionary<int, int> rowData,
        IReadOnlyDictionary<int, int> barData,
        IReadOnlyDictionary<int, GroupMemberHealthRaw> groupHealthData,
        int dynamicOffset = 0)
    {
        var group = new Dictionary<string, IReadOnlyDictionary<string, object?>>(GroupStateLayout.SlotCount);
        for (var i = 1; i <= GroupStateLayout.SlotCount; i++)
        {
            var baseStep = layout.Start + dynamicOffset + (i - 1) * layout.Stride;
            var sub = DecodeFields(layout.Fields, rowData, barData, baseStep);

            if (layout.HealthRow is { } healthRow)
            {
                var raw = groupHealthData.TryGetValue(i, out var sample) ? sample : default;
                // 分子分母在正式服同除 256，直接用原始 RGB 计数算百分比可避免千单位舍入误差。
                // 保留 0、负数和 >100，供模块最低/最高生命值选择器精确排序。
                var healthPercent = raw.HealthMax > 0
                    ? (int)Math.Round(((double)raw.Health + raw.IncomingHeals - raw.HealAbsorbs) * 100.0 / raw.HealthMax)
                    : 0;
                sub["生命值"] = healthPercent;
                if (healthRow.Health) sub["当前生命值"] = ConvertRawValue(raw.Health, healthRow.Type);
                if (healthRow.HealthMax) sub["最大生命值"] = ConvertRawValue(raw.HealthMax, healthRow.Type);
                if (healthRow.IncomingHeals) sub["治疗预估"] = ConvertRawValue(raw.IncomingHeals, healthRow.Type);
                if (healthRow.HealAbsorbs) sub["治疗吸收"] = ConvertRawValue(raw.HealAbsorbs, healthRow.Type);
            }

            group[SlotKey(i)] = sub;
        }

        return group;
    }

    // 姓名板光环的规范 ID 与别名均写成 auras.{spellId}.{metric}。
    private static void AddNameplateAuraIds(
        IDictionary<string, object?> target,
        JsonObject aura,
        object? value,
        string metric)
    {
        var canonicalId = JsonHelpers.GetLong(JsonHelpers.Get(aura, "spellId"));
        if (canonicalId is > 0)
        {
            target[SpellFieldKey.AuraMember(canonicalId.Value, metric)] = value;
        }

        if (JsonHelpers.Get(aura, "spellIds") is not JsonArray aliases)
        {
            return;
        }

        foreach (var node in aliases)
        {
            var alias = JsonHelpers.GetLong(node);
            if (alias is > 0 && alias != canonicalId)
            {
                target[SpellFieldKey.AuraMember(alias.Value, metric)] = value;
            }
        }
    }

    private static void AddAuraAliases(
        IDictionary<string, object?> target,
        JsonObject field,
        object? value,
        bool includeScope)
    {
        var canonicalId = JsonHelpers.GetLong(JsonHelpers.Get(field, "spellId"));
        var metric = JsonHelpers.GetString(JsonHelpers.Get(field, "metric"));
        var scope = JsonHelpers.GetString(JsonHelpers.Get(field, "scope"));
        if (canonicalId is null || string.IsNullOrWhiteSpace(metric)
            || JsonHelpers.Get(field, "spellIds") is not JsonArray aliases)
        {
            return;
        }

        foreach (var node in aliases)
        {
            var alias = JsonHelpers.GetLong(node);
            if (alias is null || alias == canonicalId)
            {
                continue;
            }

            var key = includeScope
                ? $"{scope}.{alias}.{metric}"
                : $"auras.{alias}.{metric}";
            target[key] = value;
        }
    }

    private static object ConvertRawValue(int? raw, string? type)
    {
        return type switch
        {
            "bool" => raw.GetValueOrDefault() != 0,
            "string" => raw?.ToString() ?? string.Empty,
            TimeValueEncoding.Deciseconds or TimeValueEncoding.Centiseconds
                or TimeValueEncoding.PowerRegenTenths or TimeValueEncoding.Health256ToThousands
                => TimeValueEncoding.Decode(raw.GetValueOrDefault(), type),
            _ => raw.GetValueOrDefault()
        };
    }
}
