using System.Text.Json.Nodes;

namespace Core;

public enum ConditionFieldType
{
    Int,
    Bool,
    String,
    Number
}

public enum ConditionFieldCategory
{
    State,
    Builtin,
    Aura,
    Spell,
    DynamicUnit,
    DynamicValue,
    DynamicTeammate,
    Timeline,
    Custom
}

public static class BuiltinConditionFields
{
    public const string TotalCombatTimeSeconds = "总战斗时间(秒)";
    public const string SoundRecognition = "声音识别";
    public const string VolumeRecognition = "音量识别";

    // 仅供条件编辑器承载规则级配置，不会写入条件表达式参与状态求值。
    public const string Delay = "$rule.delay";
    public const string LogicDelay = "$rule.logicDelay";
    public const string HitDelay = "$rule.hitDelay";
    public const string MatchDelay = "$rule.matchDelay";
    public const string ContinueLogic = "$rule.continueLogic";

    public static bool IsRuleSetting(string? fieldName)
        => fieldName is Delay or LogicDelay or HitDelay or MatchDelay or ContinueLogic;
}

public sealed record ConditionField(
    string Name,
    string DisplayName,
    ConditionFieldType Type,
    ConditionFieldCategory Category = ConditionFieldCategory.State,
    string? Classification = null,
    long? ItemId = null,
    bool CustomAssignsOne = false,
    string? SubClassification = null)
{
    public override string ToString() => DisplayName;
}

public sealed record ConditionSpell(long SpellId, int Index, string Name)
{
    public string DisplayName => $"{Name} / {SpellId}";
}

public sealed record ConditionItem(long ItemId, int Index, string Name)
{
    public string DisplayName => $"{Name} / {ItemId}";
}

public static class CooldownConditionClassifications
{
    public const string Spell = "技能";
    public const string Item = "物品";
}

public static class SpellIdConditionFields
{
    public const string OneKeyAssist = "一键辅助";
    public const string InsertSpell = "插入法术";
    public const string CastingSpell = "施法技能";
    public const string PreviousSpell = "上个技能";

    private static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
        OneKeyAssist,
        InsertSpell,
        CastingSpell,
        PreviousSpell
    };

    public static bool Contains(string? fieldName)
    {
        var normalized = fieldName?.Trim() ?? string.Empty;
        if (normalized.StartsWith("state.", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["state.".Length..];
        }

        return Names.Contains(normalized);
    }
}

public static class ItemIdConditionFields
{
    public const string InsertItem = "插入物品";

    private static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
        InsertItem
    };

    public static bool Contains(string? fieldName)
    {
        var normalized = fieldName?.Trim() ?? string.Empty;
        if (normalized.StartsWith("state.", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["state.".Length..];
        }

        return Names.Contains(normalized);
    }
}

/// <summary>
/// 从 config 目录构建可在条件编辑器中选择的字段目录。
/// 字段按模块当前选中的职业/专精过滤；group 队伍字段暂不收录。
/// </summary>
public sealed class ConditionFieldCatalog
{
    private static readonly HashSet<string> RemovedCastFields = new(StringComparer.Ordinal)
    {
        "施法",
        "目标施法",
        "焦点施法",
        "首领1施法",
        "首领2施法",
        "首领3施法",
        "首领4施法",
        "首领5施法"
    };

    private readonly ConfigService? _config;
    private readonly string _baseDirectory;
    private readonly string _addonRoot;
    private readonly bool _isForever;

    private ConditionFieldCatalog(ConfigService? config, string baseDirectory, string addonRoot)
    {
        _config = config;
        _baseDirectory = baseDirectory;
        _addonRoot = addonRoot;
        _isForever = AddonConventions.IsForeverRuntimeDirectory(baseDirectory);
    }

    public static ConditionFieldCatalog Load(string baseDirectory, string? addonRoot = null)
    {
        addonRoot ??= Path.Combine(baseDirectory, "Yonaguni");
        try
        {
            return new ConditionFieldCatalog(ConfigService.LoadFromBaseDirectory(baseDirectory), baseDirectory, addonRoot);
        }
        catch
        {
            // config 缺失或损坏时返回空目录，编辑器降级为手动输入。
            return new ConditionFieldCatalog(null, baseDirectory, addonRoot);
        }
    }

    /// <summary>
    /// 返回指定职业/专精下可用的条件字段。classId/specId 为空时只返回公共 state 字段。
    /// </summary>
    public IReadOnlyList<ConditionField> GetFields(int? classId, int? specId)
    {
        var fields = new List<ConditionField>();
        fields.Add(new ConditionField("始终命中", "始终命中",
            ConditionFieldType.Bool, ConditionFieldCategory.State, "常量"));
        fields.Add(new ConditionField(BuiltinConditionFields.SoundRecognition, "声音识别",
            ConditionFieldType.String, ConditionFieldCategory.Builtin));
        fields.Add(new ConditionField(BuiltinConditionFields.VolumeRecognition, "音量识别",
            ConditionFieldType.Number, ConditionFieldCategory.Builtin));
        if (_config is null)
        {
            return fields;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var stateConfig = _config.BuildStateConfig(classId, specId);
        var traitCatalog = TraitCatalog.Load(_baseDirectory);
        var sourceClassifications = LoadSourceClassifications(classId, specId);

        foreach (var (key, node) in stateConfig)
        {
            if (key is "group" or "spells" or "auras" or "traits"
                || key == "锚点"
                || RemovedCastFields.Contains(key))
            {
                continue;
            }

            if (node is JsonObject field && field.ContainsKey("step"))
            {
                if (EquippedItemLayout.TryParseField(key, out var equipSlot, out var equipMetric))
                {
                    AddField(fields, seen, key, EquippedItemLayout.DisplayName(equipSlot, equipMetric),
                        ConditionFieldType.Int, ConditionFieldCategory.State, EquippedItemLayout.Category);
                    continue;
                }
                if (TotemLayout.TryParseField(key, out var totemSlot, out var totemMetric))
                {
                    AddField(fields, seen, key, TotemLayout.DisplayName(totemSlot, totemMetric),
                        totemMetric == TotemLayout.HaveTotem ? ConditionFieldType.Bool : ConditionFieldType.Int,
                        ConditionFieldCategory.State, TotemLayout.Category);
                    continue;
                }
                if (PlayerStatLayout.TryParseField(key, out var statDef))
                {
                    AddField(fields, seen, key, statDef.Label,
                        statDef.ValueType == TimeValueEncoding.Centiseconds ? ConditionFieldType.Number : ConditionFieldType.Int,
                        ConditionFieldCategory.State, PlayerStatLayout.Category);
                    continue;
                }
                if (TraitsLayout.TryGetDisplayName(key, _isForever, out var traitDisplayName))
                {
                    if (TraitsLayout.TryParseSpentField(key, out var spentTreeIndex)
                        && traitCatalog.TryGetTreeName(classId, spentTreeIndex, out var spentTreeName))
                    {
                        traitDisplayName = $"{traitDisplayName} · {spentTreeName}";
                    }
                    AddField(fields, seen, key, traitDisplayName,
                        ConditionFieldType.Int, ConditionFieldCategory.State, TraitsLayout.Category);
                    continue;
                }
                if (EncounterTimelineStateLayout.TryParseField(key, out var timelineSlot, out var remaining))
                {
                    AddField(fields, seen, key, remaining ? "剩余时间" : "spellID",
                        remaining ? ConditionFieldType.Number : ConditionFieldType.Int,
                        ConditionFieldCategory.Timeline, EncounterTimelineStateLayout.Classification(timelineSlot));
                    continue;
                }
                var classification = ReadClassification(field)
                    ?? sourceClassifications.GetValueOrDefault(key)
                    ?? InferStateClassification(key);
                var itemId = ReadItemId(field);
                if (IsItemCooldownField(itemId, classification))
                {
                    var displayName = ReadDisplayName(field) ?? key;
                    AddField(
                        fields,
                        seen,
                        key,
                        itemId is > 0 ? $"{displayName} / {itemId}" : displayName,
                        ReadType(field),
                        ConditionFieldCategory.Spell,
                        CooldownConditionClassifications.Item,
                        itemId);
                    continue;
                }

                AddField(
                    fields,
                    seen,
                    key,
                    key.StartsWith(OverrideSpellLayout.Prefix, StringComparison.Ordinal)
                        || key.StartsWith("talent.", StringComparison.Ordinal)
                        ? $"{ReadDisplayName(field) ?? key} / {ReadSpellId(field)}" : key,
                    ReadType(field),
                    ConditionFieldCategory.State,
                    classification,
                    itemId);
            }
        }

        if (HasTraitRanks(stateConfig))
        {
            foreach (var tree in traitCatalog.GetTrees(classId))
            {
                foreach (var talent in tree.Talents)
                {
                    AddField(
                        fields,
                        seen,
                        TraitsLayout.RankField(talent.SpellId),
                        TraitsLayout.RankDisplayName(talent.SpellId, talent.Name),
                        ConditionFieldType.Int,
                        ConditionFieldCategory.State,
                        TraitsLayout.Category,
                        subClassification: tree.Name);
                }
            }

            var version = _isForever ? AddonConventions.ForeverVersion : AddonConventions.RetailVersion;
            foreach (var observed in TraitCatalog.GetObservedTraits(version, classId, specId))
            {
                var fieldName = TraitsLayout.RankField(observed.SpellId);
                if (seen.Contains(fieldName))
                {
                    continue;
                }

                var spellName = SpellNameLookup.Resolve(version, observed.SpellId);
                var subClassification = !_isForever
                    ? TraitsLayout.GetRetailTreeName(observed.TreeIndex)
                    : null;
                AddField(
                    fields,
                    seen,
                    fieldName,
                    TraitsLayout.RankDisplayName(observed.SpellId, spellName),
                    ConditionFieldType.Int,
                    ConditionFieldCategory.State,
                    TraitsLayout.Category,
                    subClassification: subClassification);
            }
        }

        if (fields.Any(field => field.Category == ConditionFieldCategory.Timeline)
            || classId is > 0 && specId is > 0
                && EncounterTimelineStateLayout.IsSupported(_isForever))
        {
            // 开关关闭时仍允许编辑已有条件；运行时没有事件时「任意时间轴」自然不命中。
            for (var slot = 1; slot <= EncounterTimelineStateLayout.SlotCount; slot++)
            {
                AddField(fields, seen, EncounterTimelineStateLayout.SpellIdField(slot), "spellID", ConditionFieldType.Int,
                    ConditionFieldCategory.Timeline, EncounterTimelineStateLayout.Classification(slot));
                AddField(fields, seen, EncounterTimelineStateLayout.RemainingField(slot), "剩余时间", ConditionFieldType.Number,
                    ConditionFieldCategory.Timeline, EncounterTimelineStateLayout.Classification(slot));
            }
            AddField(fields, seen, EncounterTimelineStateLayout.AnySpellIdField, "spellID", ConditionFieldType.Int,
                ConditionFieldCategory.Timeline, EncounterTimelineStateLayout.AnyClassification);
            AddField(fields, seen, EncounterTimelineStateLayout.AnyRemainingField, "剩余时间", ConditionFieldType.Number,
                ConditionFieldCategory.Timeline, EncounterTimelineStateLayout.AnyClassification);
        }

        if (HasStateField(stateConfig, "战斗计时(分)")
            && HasStateField(stateConfig, "战斗计时(秒)"))
        {
            AddField(
                fields,
                seen,
                BuiltinConditionFields.TotalCombatTimeSeconds,
                BuiltinConditionFields.TotalCombatTimeSeconds,
                ConditionFieldType.Int,
                ConditionFieldCategory.Builtin);
        }

        if (JsonHelpers.Get(stateConfig, "auras") is JsonObject auras)
        {
            foreach (var (auraName, node) in auras)
            {
                if (node is JsonObject field && field.ContainsKey("step"))
                {
                    if (PlayerDebuffLayout.TryDescribe(auraName, out var slot, out var metric))
                    {
                        AddField(fields, seen, $"auras.{auraName}", $"{slot} {metric}",
                            ConditionFieldType.Int, ConditionFieldCategory.Aura, PlayerDebuffLayout.HarmfulCategory);
                        continue;
                    }

                    var displayName = ReadDisplayName(field) ?? auraName;
                    var classification = auraName.StartsWith("player.", StringComparison.Ordinal)
                        ? PlayerDebuffLayout.HelpfulCategory
                        : ReadClassification(field)
                            ?? sourceClassifications.GetValueOrDefault($"auras.{auraName}")
                            ?? InferAuraClassification(auraName);
                    AddField(
                        fields,
                        seen,
                        $"auras.{auraName}",
                        $"{displayName} / {ReadSpellId(field)?.ToString() ?? "?"}",
                        ReadType(field),
                        ConditionFieldCategory.Aura,
                        classification);
                    if (JsonHelpers.GetString(JsonHelpers.Get(field, "metric")) == SpellFieldKey.AuraValue
                        && auraName.EndsWith(".value", StringComparison.Ordinal))
                    {
                        var existsName = auraName[..^SpellFieldKey.AuraValue.Length] + SpellFieldKey.AuraExists;
                        AddField(fields, seen, $"auras.{existsName}",
                            $"{displayName} / 存在 / {ReadSpellId(field)?.ToString() ?? "?"}",
                            ConditionFieldType.Int, ConditionFieldCategory.Aura,
                            classification);
                    }
                }
            }
        }

        if (JsonHelpers.Get(stateConfig, "spells") is JsonObject spells)
        {
            foreach (var (spellName, node) in spells)
            {
                if (node is JsonObject field && field.ContainsKey("step"))
                {
                    var displayName = ReadDisplayName(field) ?? spellName;
                    AddField(
                        fields,
                        seen,
                        $"spells.{spellName}",
                        $"{displayName} / {ReadSpellId(field)?.ToString() ?? "?"}",
                        ReadType(field),
                        ConditionFieldCategory.Spell,
                        CooldownConditionClassifications.Spell);
                }
            }
        }

        if (JsonHelpers.Get(stateConfig, "nameplates") is JsonObject nameplates)
        {
            var auraCount = (JsonHelpers.Get(nameplates, "auras") as JsonArray)?.Count ?? 0;
            for (var slot = 1; slot <= NameplateStateLayout.SlotCount; slot++)
            {
                var prefix = $"nameplates.{slot}.";
                AddField(fields, seen, prefix + "存在", $"姓名板{slot} / 存在", ConditionFieldType.Bool, ConditionFieldCategory.State, "姓名板");
                // 生命值/距离/战斗是固定像素，启用姓名板即可用。
                AddField(fields, seen, prefix + "生命值", $"姓名板{slot} / 生命值", ConditionFieldType.Int, ConditionFieldCategory.State, "姓名板");
                AddField(fields, seen, prefix + "距离", $"姓名板{slot} / 距离", ConditionFieldType.Int, ConditionFieldCategory.State, "姓名板");
                AddField(fields, seen, prefix + "战斗", $"姓名板{slot} / 战斗", ConditionFieldType.Bool, ConditionFieldCategory.State, "姓名板");
                AddField(fields, seen, prefix + "TTD", $"姓名板{slot} / TTD", ConditionFieldType.Int, ConditionFieldCategory.State, "姓名板");
                if (JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "improvedGarroteOffset")) is > 0)
                {
                    AddField(fields, seen, prefix + NameplateStateLayout.ImprovedGarroteField,
                        $"姓名板{slot} / 强化锁喉", ConditionFieldType.Int, ConditionFieldCategory.State, "姓名板");
                }
                if (JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "threatOffset")) is > 0)
                {
                    AddField(fields, seen, prefix + NameplateStateLayout.ThreatField,
                        $"姓名板{slot} / 仇恨值", ConditionFieldType.Int, ConditionFieldCategory.State, "姓名板");
                }
                if (JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "castSpellOffset")) is > 0)
                {
                    AddField(fields, seen, prefix + NameplateStateLayout.CastSpellField,
                        $"姓名板{slot} / 施法技能", ConditionFieldType.Int, ConditionFieldCategory.State, "姓名板");
                }
                if (JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "castCountdownOffset")) is > 0)
                {
                    AddField(fields, seen, prefix + NameplateStateLayout.CastCountdownField,
                        $"姓名板{slot} / 施法(倒计时)", ConditionFieldType.Number, ConditionFieldCategory.State, "姓名板");
                }
                if (JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "targetOffset")) is > 0)
                {
                    AddField(fields, seen, prefix + NameplateStateLayout.TargetField,
                        $"姓名板{slot} / 目标", ConditionFieldType.Int, ConditionFieldCategory.State, "姓名板");
                }
                for (var auraIndex = 1; auraIndex <= auraCount; auraIndex++)
                {
                    var name = $"光环{auraIndex}";
                    var hasApplications = false;
                    var auraType = ConditionFieldType.Int;
                    long? configuredSpellId = null;
                    if (JsonHelpers.Get(nameplates, "auras") is JsonArray auraList
                        && auraIndex - 1 < auraList.Count
                        && auraList[auraIndex - 1] is JsonObject aura)
                    {
                        var configuredName = JsonHelpers.GetString(JsonHelpers.Get(aura, "name"));
                        if (!string.IsNullOrWhiteSpace(configuredName)) name = configuredName;
                        hasApplications = JsonHelpers.GetInt(JsonHelpers.Get(aura, "appsOffset")) is > 0;
                        auraType = ReadType(aura);
                        configuredSpellId = ReadSpellId(aura);
                    }

                    AddField(fields, seen, prefix + $"光环{auraIndex}", $"姓名板{slot} / {name}", auraType, ConditionFieldCategory.Aura, "姓名板");
                    AddField(fields, seen, prefix + $"光环{auraIndex}存在", $"姓名板{slot} / {name}存在", ConditionFieldType.Int, ConditionFieldCategory.Aura, "姓名板");
                    if (configuredSpellId is > 0)
                        AddField(fields, seen, prefix + SpellFieldKey.AuraMember(configuredSpellId.Value, SpellFieldKey.AuraExists),
                            $"姓名板{slot} / {name}存在 / {configuredSpellId}", ConditionFieldType.Int, ConditionFieldCategory.Aura, "姓名板");
                    if (hasApplications)
                    {
                        AddField(fields, seen, prefix + $"光环{auraIndex}层数", $"姓名板{slot} / {name}层数", ConditionFieldType.Int, ConditionFieldCategory.Aura, "姓名板");
                    }
                }
            }

            foreach (var alias in NameplateStateLayout.UnitTtdAliases)
            {
                AddField(
                    fields,
                    seen,
                    alias.TtdField,
                    alias.TtdField,
                    ConditionFieldType.Int,
                    ConditionFieldCategory.State,
                    alias.Classification);
            }
        }

        // 原始“插入法术”按 config 中的 int 状态保留；转换为技能名的特殊字段单独置底。
        AddField(
            fields,
            seen,
            ModuleSpecialActions.FailedSpell,
            ModuleSpecialActions.FailedSpell,
            ConditionFieldType.String,
            ConditionFieldCategory.State,
            ClassStateCatalog.CategoryState);

        AddField(
            fields,
            seen,
            ModuleSpecialActions.FailedItem,
            ModuleSpecialActions.FailedItem,
            ConditionFieldType.String,
            ConditionFieldCategory.State,
            ClassStateCatalog.CategoryState);

        return fields;
    }

    /// <summary>
    /// 返回指定职业/专精下 group 队伍成员的字段(生命值/职责/驱散 + 该专精光环字段), 带类型。
    /// 供动态单位编辑器选择光环、以及条件编辑器构造 单位.字段 选项使用。
    /// </summary>
    public IReadOnlyList<ConditionField> GetGroupFields(int? classId, int? specId, bool includeDerived = true)
    {
        var fields = new List<ConditionField>();
        if (_config is null)
        {
            return fields;
        }

        var stateConfig = _config.BuildStateConfig(classId, specId);
        if (JsonHelpers.Get(stateConfig, "group") is not JsonObject group)
        {
            return fields;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (group["healthRow"] is JsonObject healthRow)
        {
            if (seen.Add("生命值"))
            {
                fields.Add(new ConditionField("生命值", "生命值", ConditionFieldType.Int));
            }
            if (healthRow["health"]?.GetValue<bool>() == true && seen.Add("当前生命值"))
            {
                fields.Add(new ConditionField("当前生命值", "当前生命值", ConditionFieldType.Int));
            }
            if (healthRow["healthMax"]?.GetValue<bool>() == true && seen.Add("最大生命值"))
            {
                fields.Add(new ConditionField("最大生命值", "最大生命值", ConditionFieldType.Int));
            }
            if (healthRow["incomingHeals"]?.GetValue<bool>() == true && seen.Add("治疗预估"))
            {
                fields.Add(new ConditionField("治疗预估", "治疗预估", ConditionFieldType.Int));
            }
            if (healthRow["healAbsorbs"]?.GetValue<bool>() == true && seen.Add("治疗吸收"))
            {
                fields.Add(new ConditionField("治疗吸收", "治疗吸收", ConditionFieldType.Int));
            }
        }

        foreach (var (key, node) in group)
        {
            if (key is "start" or "num" or "healthRow" or "row")
            {
                continue;
            }

            var fieldName = GroupDispelCatalog.NormalizeFieldName(key);
            if (node is JsonObject field && field.ContainsKey("step") && seen.Add(fieldName))
            {
                var displayName = GroupDispelCatalog.Entries.Any(entry => entry.FieldName == fieldName)
                    ? fieldName : ReadDisplayName(field) ?? key;
                var spellId = ReadSpellId(field);
                fields.Add(new ConditionField(
                    fieldName,
                    spellId is null ? displayName : $"{displayName} / {spellId}",
                    ReadType(field)));
                if (JsonHelpers.GetString(JsonHelpers.Get(field, "metric")) == SpellFieldKey.AuraValue
                    && fieldName.EndsWith(".value", StringComparison.Ordinal))
                {
                    var existsName = fieldName[..^SpellFieldKey.AuraValue.Length] + SpellFieldKey.AuraExists;
                    if (seen.Add(existsName)) fields.Add(new ConditionField(existsName,
                        $"{displayName}存在 / {spellId}", ConditionFieldType.Int));
                }
            }
        }

        if (includeDerived && seen.Add("生命值"))
        {
            fields.Add(new ConditionField("生命值", "生命值", ConditionFieldType.Int));
        }

        if (includeDerived && seen.Add("治疗吸收"))
        {
            fields.Add(new ConditionField("治疗吸收", "治疗吸收", ConditionFieldType.Int));
        }

        return fields;
    }

    /// <summary>
    /// 姓名板是否配置了独立锁喉类型像素，供敌人筛选编辑器决定可用字段。
    /// </summary>
    public bool HasNameplateImprovedGarrote(int? classId, int? specId)
        => _config is not null
            && JsonHelpers.Get(_config.BuildStateConfig(classId, specId), "nameplates") is JsonObject nameplates
            && JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "improvedGarroteOffset")) is > 0;

    /// <summary>姓名板是否配置了可选仇恨像素。</summary>
    public bool HasNameplateThreat(int? classId, int? specId)
        => _config is not null
            && JsonHelpers.Get(_config.BuildStateConfig(classId, specId), "nameplates") is JsonObject nameplates
            && JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "threatOffset")) is > 0;

    /// <summary>姓名板是否配置了原始施法 spellID 像素。</summary>
    public bool HasNameplateCastSpell(int? classId, int? specId)
        => _config is not null
            && JsonHelpers.Get(_config.BuildStateConfig(classId, specId), "nameplates") is JsonObject nameplates
            && JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "castSpellOffset")) is > 0;

    /// <summary>姓名板是否配置了施法及引导剩余时间像素。</summary>
    public bool HasNameplateCastCountdown(int? classId, int? specId)
        => _config is not null
            && JsonHelpers.Get(_config.BuildStateConfig(classId, specId), "nameplates") is JsonObject nameplates
            && JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "castCountdownOffset")) is > 0;

    /// <summary>姓名板是否配置了目标单位像素。</summary>
    public bool HasNameplateTarget(int? classId, int? specId)
        => _config is not null
            && JsonHelpers.Get(_config.BuildStateConfig(classId, specId), "nameplates") is JsonObject nameplates
            && JsonHelpers.GetInt(JsonHelpers.Get(nameplates, "targetOffset")) is > 0;

    /// <summary>返回姓名板光环，字段名统一为 auras.{spellId}.value。</summary>
    public IReadOnlyList<ConditionField> GetNameplateAuraFields(int? classId, int? specId)
    {
        var fields = new List<ConditionField>();
        if (_config is null)
        {
            return fields;
        }

        var stateConfig = _config.BuildStateConfig(classId, specId);
        if (JsonHelpers.Get(stateConfig, "nameplates") is not JsonObject nameplates
            || JsonHelpers.Get(nameplates, "auras") is not JsonArray auras)
        {
            return fields;
        }

        var seen = new HashSet<long>();
        for (var index = 0; index < auras.Count; index++)
        {
            if (auras[index] is not JsonObject aura)
            {
                continue;
            }

            var spellId = ReadSpellId(aura);
            if (spellId is not > 0 || !seen.Add(spellId.Value))
            {
                continue;
            }

            var name = JsonHelpers.GetString(JsonHelpers.Get(aura, "name"));
            fields.Add(new ConditionField(
                SpellFieldKey.AuraMember(spellId.Value),
                $"{(string.IsNullOrWhiteSpace(name) ? $"光环{index + 1}" : name)} / {spellId.Value}",
                ReadType(aura),
                ConditionFieldCategory.Aura));
        }

        return fields;
    }

    /// <summary>
    /// 返回多 ID 光环除规范 ID 外仍可解析的字段名。别名不加入下拉，避免同一逻辑光环重复显示。
    /// </summary>
    public IReadOnlySet<string> GetAuraAliasFieldNames(int? classId, int? specId, bool groupOnly)
    {
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        if (_config is null)
        {
            return aliases;
        }

        var stateConfig = _config.BuildStateConfig(classId, specId);
        if (!groupOnly && JsonHelpers.Get(stateConfig, "auras") is JsonObject auras)
        {
            foreach (var (fieldName, node) in auras)
            {
                if (node is JsonObject field)
                {
                    AddAliases(aliases, $"auras.{fieldName}", field, includeScope: true);
                }
            }
        }

        if (!groupOnly && JsonHelpers.Get(stateConfig, "nameplates") is JsonObject plates
            && JsonHelpers.Get(plates, "auras") is JsonArray plateAuras)
        {
            foreach (var node in plateAuras)
            {
                if (node is not JsonObject aura || ReadSpellId(aura) is not > 0
                    || JsonHelpers.Get(aura, "spellIds") is not JsonArray ids) continue;
                var canonical = ReadSpellId(aura);
                foreach (var idNode in ids)
                {
                    var id = JsonHelpers.GetLong(idNode);
                    if (id is not > 0 || id == canonical) continue;
                    for (var slot = 1; slot <= NameplateStateLayout.SlotCount; slot++)
                    {
                        aliases.Add($"nameplates.{slot}.{SpellFieldKey.AuraMember(id.Value, SpellFieldKey.AuraExists)}");
                    }
                }
            }
        }

        if (groupOnly && JsonHelpers.Get(stateConfig, "group") is JsonObject group)
        {
            foreach (var (fieldName, node) in group)
            {
                if (node is JsonObject field && fieldName.StartsWith("auras.", StringComparison.Ordinal))
                {
                    AddAliases(aliases, fieldName, field, includeScope: false);
                }
            }
        }

        return aliases;

        static void AddAliases(ISet<string> target, string fieldName, JsonObject field, bool includeScope)
        {
            var canonicalId = ReadSpellId(field);
            var metric = JsonHelpers.GetString(JsonHelpers.Get(field, "metric"));
            var scope = JsonHelpers.GetString(JsonHelpers.Get(field, "scope"));
            if (canonicalId is null || string.IsNullOrWhiteSpace(metric)
                || JsonHelpers.Get(field, "spellIds") is not JsonArray spellIds)
            {
                return;
            }

            foreach (var node in spellIds)
            {
                var alias = JsonHelpers.GetLong(node);
                if (alias is null || alias <= 0 || alias == canonicalId)
                {
                    continue;
                }

                target.Add(includeScope
                    ? $"auras.{scope}.{alias}.{metric}"
                    : $"auras.{alias}.{metric}");
                if (metric == SpellFieldKey.AuraValue)
                    target.Add(includeScope ? $"auras.{scope}.{alias}.{SpellFieldKey.AuraExists}"
                        : $"auras.{alias}.{SpellFieldKey.AuraExists}");
            }
        }
    }

    private static bool IsItemCooldownField(long? itemId, string? classification)
        => itemId is > 0
           || string.Equals(classification, ClassStateCatalog.CategoryItem, StringComparison.Ordinal);

    public bool HasTraitRanks(int? classId, int? specId)
        => _config is not null && HasTraitRanks(_config.BuildStateConfig(classId, specId));

    private static bool HasTraitRanks(JsonObject stateConfig)
        => JsonHelpers.Get(stateConfig, "traits") is JsonObject traits
           && JsonHelpers.Get(traits, "ranks") is JsonValue value
           && value.TryGetValue<bool>(out var ranks)
           && ranks;

    private static bool HasStateField(JsonObject stateConfig, string name)
        => JsonHelpers.Get(stateConfig, name) is JsonObject field && field.ContainsKey("step");

    private static void AddField(
        List<ConditionField> fields,
        HashSet<string> seen,
        string name,
        string displayName,
        ConditionFieldType type,
        ConditionFieldCategory category = ConditionFieldCategory.State,
        string? classification = null,
        long? itemId = null,
        string? subClassification = null)
    {
        if (seen.Add(name))
        {
            fields.Add(new ConditionField(name, displayName, type, category, classification, itemId,
                SubClassification: subClassification));
        }
    }

    private Dictionary<string, string> LoadSourceClassifications(int? classId, int? specId)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (classId is null || specId is null)
        {
            return result;
        }

        try
        {
            var path = Path.Combine(_addonRoot, "class", AddonConventions.GetClassLuaFileName(classId.Value, _isForever));
            if (!File.Exists(path))
            {
                return result;
            }

            var document = ClassBlocksStore.Load(path);
            if (!document.Specs.TryGetValue(specId.Value, out var spec))
            {
                return result;
            }

            if (spec.NestedStates)
            {
                foreach (var (classification, names) in spec.CategorizedStates)
                {
                    foreach (var sourceName in names)
                    {
                        var name = NormalizeStateName(sourceName);
                        var key = IsUnitStateClassification(classification)
                            ? classification + name
                            : name;
                        result[key] = classification;
                    }
                }

                foreach (var item in spec.Items)
                {
                    if (!string.IsNullOrWhiteSpace(item.Name))
                    {
                        result[item.Name] = ClassStateCatalog.CategoryItem;
                    }
                }
            }
            else
            {
                foreach (var sourceName in spec.FlatStates)
                {
                    var name = NormalizeStateName(sourceName);
                    result[name] = InferStateClassification(name);
                }
            }

            AddAuraClassifications(result, spec.PlayerAuras, string.Empty, "玩家");
            AddAuraClassifications(result, spec.TargetHarmfulAuras, "目标", "目标减益");
            AddAuraClassifications(result, spec.TargetHelpfulAuras, "目标", "目标增益");
            AddAuraClassifications(result, spec.FocusHarmfulAuras, "焦点", "焦点减益");
            AddAuraClassifications(result, spec.FocusHelpfulAuras, "焦点", "焦点增益");
            AddAuraClassifications(result, spec.Boss1HarmfulAuras, "首领1", "首领1减益");
            AddAuraClassifications(result, spec.Boss2HarmfulAuras, "首领2", "首领2减益");
            AddAuraClassifications(result, spec.Boss3HarmfulAuras, "首领3", "首领3减益");
            AddAuraClassifications(result, spec.Boss4HarmfulAuras, "首领4", "首领4减益");
            AddAuraClassifications(result, spec.Boss5HarmfulAuras, "首领5", "首领5减益");
        }
        catch
        {
            // Lua 配置暂不可读时继续使用生成 config 内的分类或名称推断。
        }

        return result;
    }

    private static void AddAuraClassifications(
        Dictionary<string, string> target,
        IEnumerable<ClassBlocksStore.AuraEntry> auras,
        string namePrefix,
        string classification)
    {
        foreach (var aura in auras)
        {
            target[$"auras.{namePrefix}{aura.Name}"] = classification;
        }
    }

    private static string? ReadClassification(JsonObject field)
        => JsonHelpers.GetString(JsonHelpers.Get(field, "category"))?.Trim() is { Length: > 0 } value
            ? value
            : null;

    private static string? ReadDisplayName(JsonObject field)
        => JsonHelpers.GetString(JsonHelpers.Get(field, "displayName"))?.Trim() is { Length: > 0 } value
            ? value
            : null;

    private static long? ReadSpellId(JsonObject field)
        => JsonHelpers.GetLong(JsonHelpers.Get(field, "spellId"));

    private static long? ReadItemId(JsonObject field)
        => JsonHelpers.GetLong(JsonHelpers.Get(field, "itemId")) is > 0 and var itemId
            ? itemId
            : null;

    private static string InferStateClassification(string name)
        => ClassStateCatalog.ClassifyField(name);

    private static string InferAuraClassification(string name)
        => name.StartsWith("首领", StringComparison.Ordinal) && name.Length >= 3 && name[2] is >= '1' and <= '5'
            ? name[..3] + "减益"
            : name.StartsWith("目标", StringComparison.Ordinal)
            ? "目标光环"
            : name.StartsWith("焦点", StringComparison.Ordinal)
                ? "焦点光环"
                : "玩家";

    private static bool IsUnitStateClassification(string classification)
        => ClassStateCatalog.IsUnitPrefixCategory(classification);

    private static string NormalizeStateName(string name)
        => string.Equals(name, "法术失败", StringComparison.Ordinal)
            ? ModuleSpecialActions.InsertSpellState
            : ClassStateCatalog.NormalizeName(name);

    private static ConditionFieldType ReadType(JsonObject field)
    {
        return JsonHelpers.GetString(JsonHelpers.Get(field, "type")) switch
        {
            "bool" => ConditionFieldType.Bool,
            "string" => ConditionFieldType.String,
            TimeValueEncoding.Deciseconds or TimeValueEncoding.Centiseconds or TimeValueEncoding.PowerRegenTenths => ConditionFieldType.Number,
            _ => ConditionFieldType.Int
        };
    }
}
