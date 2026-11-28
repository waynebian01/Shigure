using System.Text.Json.Nodes;

namespace Shigure;

public sealed class StateBuilder : IRuntimeStateBuilder
{
    private readonly ConfigService _config;
    private readonly BoundedCache<(int Class, int Spec), DecodeLayout> _layouts;
    private sealed record FieldLayout(string Name, int? Step, bool Bar, string? Type, string[] Aliases, bool AuraValue);
    private sealed record GroupLayout(int Start, FieldLayout[] Fields);
    private sealed record DecodeLayout(FieldLayout[] Fields, FieldLayout[] Spells, FieldLayout[] Auras,
        GroupLayout? Group, NameplateLayout? Nameplates, bool HasSpells, bool HasAuras, IReadOnlyDictionary<string, long> ItemIds,
        IReadOnlyDictionary<string, string> OverrideNames, IReadOnlyDictionary<string, string> SpellTypes,
        IReadOnlyDictionary<string, IReadOnlyList<long>> AuraIds, IReadOnlyDictionary<string, string[]> GroupAliases);

    private sealed record PlateAura(string Key, int Offset, int? AppsOffset, string? Type, string? Name, string[] Values, string[] Applications, string[] Exists);
    private sealed record NameplateLayout(int Start, int Count, int? Garrote, int? Threat, int? Cast, int? Countdown, PlateAura[] Auras);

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
            return new PlateAura($"光环{index + 1}", JsonHelpers.GetInt(aura?["valueOffset"]) ?? NameplateStateLayout.AuraStartOffset + index,
                JsonHelpers.GetInt(aura?["appsOffset"]), JsonHelpers.GetString(aura?["type"]), JsonHelpers.GetString(aura?["name"]),
                Aliases(SpellFieldKey.AuraValue), Aliases(SpellFieldKey.AuraApplications), Aliases(SpellFieldKey.AuraExists));
        }).ToArray() ?? [];
        return new(JsonHelpers.GetInt(config["start"]) ?? 0, JsonHelpers.GetInt(config["num"]) ?? 0,
            JsonHelpers.GetInt(config["improvedGarroteOffset"]), JsonHelpers.GetInt(config["threatOffset"]),
            JsonHelpers.GetInt(config["castSpellOffset"]), JsonHelpers.GetInt(config["castCountdownOffset"]), auras);
    }

    private static FieldLayout[] Fields(JsonObject? config, bool scope = true)
        => config is null ? [] : config.Where(pair => pair.Value is JsonObject field && field.ContainsKey("step"))
            .Select(pair =>
            {
                var field = (JsonObject)pair.Value!;
                var bar = JsonHelpers.GetString(field["step"]) == "bar";
                var aliases = new Dictionary<string, object?>();
                AddAuraAliases(aliases, field, null, scope);
                return new FieldLayout(scope ? pair.Key : GroupDispelCatalog.NormalizeFieldName(pair.Key),
                    JsonHelpers.GetInt(field[bar ? "bar" : "step"]), bar, JsonHelpers.GetString(field["type"]), aliases.Keys.ToArray(),
                    JsonHelpers.GetString(field["metric"]) == SpellFieldKey.AuraValue && pair.Key.EndsWith(".value", StringComparison.Ordinal));
            }).ToArray();

    private DecodeLayout CreateLayout(int classId, int specId)
    {
        var config = _config.BuildStateConfig(classId, specId);
        var spells = config["spells"] as JsonObject;
        var auras = config["auras"] as JsonObject;
        var group = config["group"] as JsonObject;
        var items = new Dictionary<string, long>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in Fields(config))
        {
            var definition = (JsonObject)config[field.Name]!;
            if (JsonHelpers.GetLong(definition["itemId"]) is > 0 and var id) items[field.Name] = id;
            if (field.Name.StartsWith(OverrideSpellLayout.Prefix, StringComparison.Ordinal)
                || field.Name.StartsWith("talent.", StringComparison.Ordinal))
                names[field.Name] = $"{JsonHelpers.GetString(definition["displayName"]) ?? field.Name} / {JsonHelpers.GetLong(definition["spellId"])}";
        }
        return new(Fields(config), Fields(spells), Fields(auras),
            group is null ? null : new(JsonHelpers.GetInt(group["start"]) ?? 26, Fields(group, false)),
            PlateLayout(config["nameplates"] as JsonObject), spells is not null, auras is not null, items, names,
            spells is null ? new Dictionary<string, string>() : BuildSpellDisplayTypes(spells),
            auras is null ? new Dictionary<string, IReadOnlyList<long>>() : BuildAuraDisplayIds(auras),
            group is null ? new Dictionary<string, string[]>() : BuildGroupFieldAliases(group));
    }

    private static Dictionary<string, object?> DecodeFields(FieldLayout[] fields,
        IReadOnlyDictionary<int, int> row, IReadOnlyDictionary<int, int> bars, int offset = 0)
    {
        var values = new Dictionary<string, object?>(fields.Length, StringComparer.Ordinal);
        foreach (var field in fields)
        {
            var data = field.Bar ? bars : row;
            int? raw = field.Step is { } step && data.TryGetValue(step + (field.Bar ? 0 : offset), out var number) ? number : null;
            var value = raw is null && (field.AuraValue || field.Type == TimeValueEncoding.PowerRegenTenths)
                ? null : ConvertRawValue(raw, field.Type);
            values[field.Name] = value;
            foreach (var alias in field.Aliases) values[alias] = value;
            if (field.AuraValue)
            {
                var exists = raw.HasValue ? 1 : 0;
                values[field.Name[..^SpellFieldKey.AuraValue.Length] + SpellFieldKey.AuraExists] = exists;
                foreach (var alias in field.Aliases)
                    values[alias[..^SpellFieldKey.AuraValue.Length] + SpellFieldKey.AuraExists] = exists;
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
        IReadOnlyDictionary<int, int>? healAbsorbData = null)
    {
        using var measurement = RuntimeMetrics.Measure("state");
        var classId = rowData.TryGetValue(2, out var cid) ? cid : 0;
        var specId = rowData.TryGetValue(3, out var sid) ? sid : 0;
        var layout = _layouts.Get((classId, specId));
        var result = DecodeFields(layout.Fields, rowData, barData);
        healAbsorbData ??= System.Collections.Frozen.FrozenDictionary<int, int>.Empty;
        if (layout.OverrideNames.Count > 0) result["$overrideDisplayNames"] = layout.OverrideNames;

        if (result.TryGetValue("战斗计时(分)", out var combatMinutes)
            && result.TryGetValue("战斗计时(秒)", out var combatSeconds)
            && combatMinutes is int minutes
            && combatSeconds is int seconds)
        {
            var totalSeconds = (long)minutes * 60 + seconds;
            result[ShigureConditionFields.TotalCombatTimeSeconds] = (int)Math.Clamp(
                totalSeconds,
                int.MinValue,
                int.MaxValue);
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
            result["group"] = BuildGroup(group, rowData, barData, healAbsorbData);
            result["$groupFieldAliases"] = layout.GroupAliases;
        }
        if (layout.Nameplates is { } nameplates) result["nameplates"] = BuildNameplates(nameplates, rowData);

        return new GameState(result);
    }

    private static Dictionary<string, IReadOnlyDictionary<string, object?>> BuildNameplates(
        NameplateLayout layout, IReadOnlyDictionary<int, int> rowData)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, object?>>(NameplateStateLayout.SlotCount);
        for (var slot = 1; slot <= NameplateStateLayout.SlotCount; slot++)
        {
            var firstPixel = NameplateStateLayout.SlotPixelIndex(layout.Start, layout.Count, slot, 1);
            var present = layout.Start > 0 && layout.Count > 0 && rowData.ContainsKey(firstPixel);
            int ReadField(int offset) => present && offset > 0 && offset <= layout.Count
                && rowData.TryGetValue(NameplateStateLayout.SlotPixelIndex(layout.Start, layout.Count, slot, offset), out var value) ? value : 0;
            var values = new Dictionary<string, object?>(8 + layout.Auras.Length * 4)
            {
                ["存在"] = present,
                ["生命值"] = ReadField(NameplateStateLayout.HealthPercentOffset),
                ["距离"] = ReadField(NameplateStateLayout.RangeOffset),
                ["战斗"] = ReadField(NameplateStateLayout.CombatOffset) != 0
            };
            void Optional(string key, int? offset)
            { if (offset is > 0 && offset <= layout.Count) values[key] = ReadField(offset.Value); }
            Optional(NameplateStateLayout.ImprovedGarroteField, layout.Garrote);
            Optional(NameplateStateLayout.ThreatField, layout.Threat);
            Optional(NameplateStateLayout.CastSpellField, layout.Cast);
            if (layout.Countdown is > 0 and var countdown && countdown <= layout.Count)
                values[NameplateStateLayout.CastCountdownField] = TimeValueEncoding.Decode(ReadField(countdown), TimeValueEncoding.Deciseconds);
            foreach (var aura in layout.Auras)
            {
                var rawAura = 0;
                var hasAura = present && aura.Offset > 0 && aura.Offset <= layout.Count
                    && rowData.TryGetValue(NameplateStateLayout.SlotPixelIndex(layout.Start, layout.Count, slot, aura.Offset), out rawAura);
                object? value = hasAura ? TimeValueEncoding.Decode(rawAura, aura.Type) : null;
                values[aura.Key] = value;
                if (!string.IsNullOrWhiteSpace(aura.Name)) values.TryAdd(aura.Name, value);
                foreach (var alias in aura.Values) values[alias] = value;
                values[aura.Key + "存在"] = hasAura ? 1 : 0;
                if (!string.IsNullOrWhiteSpace(aura.Name)) values.TryAdd(aura.Name + "存在", hasAura ? 1 : 0);
                foreach (var alias in aura.Exists) values[alias] = hasAura ? 1 : 0;
                if (aura.AppsOffset is > 0 and var apps)
                {
                    var applications = ReadField(apps);
                    values[aura.Key + "层数"] = applications;
                    if (!string.IsNullOrWhiteSpace(aura.Name)) values.TryAdd(aura.Name + "层数", applications);
                    foreach (var alias in aura.Applications) values[alias] = applications;
                }
            }
            result[slot.ToString()] = values;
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
        IReadOnlyDictionary<int, int> healAbsorbData)
    {
        var group = new Dictionary<string, IReadOnlyDictionary<string, object?>>(GroupStateLayout.SlotCount);
        for (var i = 1; i <= GroupStateLayout.SlotCount; i++)
        {
            var baseStep = layout.Start + (i - 1) * layout.Fields.Length;
            var sub = DecodeFields(layout.Fields, rowData, barData, baseStep);

            // 治疗吸收来自网格扫描：白块右侧像素的 B=单位编号，G-1=吸收值。
            // 插件像素里的生命值含吸收盾，这里折算为真实生命：生命值 -= 治疗吸收。
            // 保留 0 和负数，供最低生命值选择器比较治疗吸收后的有效生命值。
            var absorb = healAbsorbData.TryGetValue(i, out var absorbValue) ? absorbValue : 0;
            sub["治疗吸收"] = absorb;
            if (absorb != 0 && sub.TryGetValue("生命值", out var healthObj) && healthObj is int health)
            {
                sub["生命值"] = health - absorb;
            }

            group[i.ToString()] = sub;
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
            TimeValueEncoding.Deciseconds or TimeValueEncoding.Centiseconds or TimeValueEncoding.PowerRegenTenths
                => TimeValueEncoding.Decode(raw.GetValueOrDefault(), type),
            _ => raw.GetValueOrDefault()
        };
    }
}
