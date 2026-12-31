using System.Drawing;

namespace Core;

public sealed partial class StatusForm
{
    private static bool IsLiveUnitCategory(string? category)
        => !string.IsNullOrEmpty(category) && ClassStateCatalog.IsUnitPrefixCategory(category);

    private void UpdateStateList(RenderSnapshot snapshot)
    {
        var items = new List<StatusRow>();
        if (snapshot.State is null)
        {
            items.Add(new StatusRow(new[] { "-", "-", "状态", "等待游戏状态" }));
        }
        else
        {
            var index = 0;
            if (!string.IsNullOrWhiteSpace(snapshot.ModuleName))
            {
                index++;
                items.Add(CreateStateRow(index, "匹配模块", snapshot.ModuleName));
            }

            foreach (var (key, value) in snapshot.State.Values)
            {
                if (key is "spells" or "auras" or "group" or "nameplates"
                    || key.StartsWith('$')
                    || EncounterTimelineStateLayout.IsField(key)
                    || EquippedItemLayout.IsField(key)
                    || TotemLayout.IsField(key)
                    || PlayerStatLayout.IsField(key)
                    || TraitsLayout.IsField(key)
                    || key.StartsWith("talent.", StringComparison.Ordinal)
                    || key.StartsWith(CurrentSpellLayout.Prefix, StringComparison.Ordinal)
                    || key.StartsWith(UsableSpellLayout.Prefix, StringComparison.Ordinal)
                    || key.StartsWith(OverrideSpellLayout.Prefix, StringComparison.Ordinal)
                    || snapshot.State.ItemIds.ContainsKey(key))
                {
                    continue;
                }

                var formatted = TimeValueEncoding.StateType(key) is { } timeType
                    ? TimeValueEncoding.Format(value, timeType == TimeValueEncoding.Centiseconds)
                    : UiTheme.FormatValue(value);
                var row = CreateStateRow(index + 1, key, formatted);
                if (IsLiveUnitCategory(row.Tag as string))
                {
                    continue;
                }

                index++;
                items.Add(row);
            }
        }

        var selectedCategory = string.IsNullOrEmpty(_selectedStateFilter) ? null : _selectedStateFilter;
        if (snapshot.State is not null && selectedCategory is not null)
        {
            items = items.Where(item => string.Equals(item.Tag as string, selectedCategory, StringComparison.Ordinal))
                .ToList();
        }
        ReplaceItems(_stateList, items);
    }

    private void UpdateUnitStateList(RenderSnapshot? snapshot)
    {
        var items = new List<StatusRow>();
        if (snapshot?.State is null)
        {
            items.Add(new StatusRow(new[] { "-", "-", "单位", "等待游戏状态" }));
        }
        else
        {
            var index = 0;
            foreach (var (key, value) in snapshot.State.Values)
            {
                if (key is "spells" or "auras" or "group" or "nameplates"
                    || key.StartsWith('$')
                    || EncounterTimelineStateLayout.IsField(key)
                    || EquippedItemLayout.IsField(key)
                    || TotemLayout.IsField(key)
                    || PlayerStatLayout.IsField(key)
                    || TraitsLayout.IsField(key)
                    || key.StartsWith(CurrentSpellLayout.Prefix, StringComparison.Ordinal)
                    || key.StartsWith(UsableSpellLayout.Prefix, StringComparison.Ordinal)
                    || key.StartsWith(OverrideSpellLayout.Prefix, StringComparison.Ordinal)
                    || key.StartsWith("talent.", StringComparison.Ordinal)
                    || snapshot.State.ItemIds.ContainsKey(key))
                {
                    continue;
                }

                var formatted = TimeValueEncoding.StateType(key) is { } timeType
                    ? TimeValueEncoding.Format(value, timeType == TimeValueEncoding.Centiseconds)
                    : UiTheme.FormatValue(value);
                var candidate = CreateStateRow(index + 1, key, formatted);
                var category = candidate.Tag as string;
                if (!IsLiveUnitCategory(category))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(_selectedUnitStateFilter)
                    && !string.Equals(category, _selectedUnitStateFilter, StringComparison.Ordinal))
                {
                    continue;
                }

                index++;
                items.Add(candidate);
            }
        }

        ReplaceItems(_unitStateList, items);
    }

    private void UpdateSkillStateList(RenderSnapshot? snapshot)
    {
        var items = new List<StatusRow>();
        if (snapshot?.State is null)
        {
            items.Add(new StatusRow(new[] { "-", "-", "技能", "等待游戏状态" }));
        }
        else
        {
            snapshot.State.Values.TryGetValue("$overrideDisplayNames", out var namesValue);
            var overrideNames = namesValue as IReadOnlyDictionary<string, string>;
            var index = 0;
            foreach (var (key, value) in snapshot.State.Values)
            {
                if (key.StartsWith(CurrentSpellLayout.Prefix, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(_selectedSkillStateFilter)
                        && !string.Equals(_selectedSkillStateFilter, LiveSkillQueueCategory, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var rawId = key[CurrentSpellLayout.Prefix.Length..];
                    var displayName = long.TryParse(rawId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var spellId)
                        && Catalog.ResolveSuggestionName(spellId, null) is { } resolvedName
                        ? $"{resolvedName} / {rawId}"
                        : rawId;
                    index++;
                    items.Add(new StatusRow(new[] { index.ToString(), LiveSkillQueueCategory, displayName, UiTheme.FormatValue(value) })
                    {
                        Key = key,
                        Tag = LiveSkillQueueCategory
                    });
                }
                else if (key.StartsWith(UsableSpellLayout.Prefix, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(_selectedSkillStateFilter)
                        && !string.Equals(_selectedSkillStateFilter, UsableSpellLayout.Category, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var rawId = key[UsableSpellLayout.Prefix.Length..];
                    var displayName = long.TryParse(rawId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var spellId)
                        && Catalog.ResolveSuggestionName(spellId, null) is { } resolvedName
                        ? $"{resolvedName} / {rawId}"
                        : rawId;
                    index++;
                    items.Add(new StatusRow(new[] { index.ToString(), UsableSpellLayout.Category, displayName, UiTheme.FormatValue(value) })
                    {
                        Key = key,
                        Tag = UsableSpellLayout.Category
                    });
                }
                else if (key.StartsWith(OverrideSpellLayout.Prefix, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(_selectedSkillStateFilter)
                        && !string.Equals(_selectedSkillStateFilter, OverrideSpellLayout.Category, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var displayName = overrideNames is not null && overrideNames.TryGetValue(key, out var mapped)
                        ? mapped
                        : key;
                    index++;
                    items.Add(new StatusRow(new[] { index.ToString(), OverrideSpellLayout.Category, displayName, UiTheme.FormatValue(value) })
                    {
                        Key = key,
                        Tag = OverrideSpellLayout.Category
                    });
                }
            }
        }

        ReplaceItems(_skillStateList, items);
    }

    private static StatusRow CreateStateRow(int index, string name, string value)
    {
        var category = string.Equals(name, "匹配模块", StringComparison.Ordinal)
            ? "模块"
            : NameplateStateLayout.IsMappingField(name)
                ? NameplateStateLayout.MappingClassification
                : NameplateStateLayout.UnitTtdAliases.Any(alias =>
                      string.Equals(alias.TtdField, name, StringComparison.Ordinal))
                    ? NameplateStateLayout.UnitTtdAliases
                        .First(alias => string.Equals(alias.TtdField, name, StringComparison.Ordinal))
                        .Classification
                    : ClassStateCatalog.GetCategoryDisplayName(ClassStateCatalog.ClassifyField(name));
        return new StatusRow(new[] { index.ToString(), category, name, value })
        {
            Key = name,
            Tag = category
        };
    }

    private sealed class AuraDisplayRow
    {
        public AuraDisplayRow(string rowKey, string name, string spellId, long iconId)
        {
            RowKey = rowKey;
            Name = name;
            SpellId = spellId;
            IconId = iconId;
        }

        public string RowKey { get; }
        public string Name { get; }
        public string SpellId { get; set; }
        public long IconId { get; }
        public string TimeText { get; set; } = "-";
        public string AppsText { get; set; } = "-";
    }

    private void UpdateAuraList(RenderSnapshot? snapshot)
    {
        var items = new List<StatusRow>();
        if (snapshot?.State is not null)
        {
            var displayIds = snapshot.State.AuraDisplayIds;
            var rows = new List<AuraDisplayRow>();
            var rowsByBaseKey = new Dictionary<string, AuraDisplayRow>(StringComparer.Ordinal);

            foreach (var (key, value) in snapshot.State.Auras)
            {
                if (displayIds.Count > 0 && !displayIds.ContainsKey(key))
                {
                    continue;
                }

                if (PlayerDebuffLayout.TryDescribe(key, out var slot, out var duration))
                {
                    rows.Add(new AuraDisplayRow(key, $"{slot}（{duration}）", "-", 0)
                    {
                        TimeText = TimeValueEncoding.Format(value),
                        AppsText = "-"
                    });
                    continue;
                }

                if (SpellFieldKey.TryParseAura($"auras.{key}", out var scope, out var spellId, out var metric))
                {
                    if (string.Equals(metric, SpellFieldKey.AuraExists, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var baseKey = $"{scope}.{spellId}";
                    if (!rowsByBaseKey.TryGetValue(baseKey, out var entry))
                    {
                        var name = Catalog.ResolveSuggestionName(spellId, null) ?? "未知法术";
                        var spellIdText = displayIds.TryGetValue(key, out var ids) && ids.Count > 0
                            ? string.Join(", ", ids)
                            : spellId.ToString();
                        entry = new AuraDisplayRow(baseKey, name, spellIdText, spellId);
                        rowsByBaseKey[baseKey] = entry;
                        rows.Add(entry);
                    }
                    else if (displayIds.TryGetValue(key, out var ids) && ids.Count > 0)
                    {
                        entry.SpellId = string.Join(", ", ids);
                    }

                    if (string.Equals(metric, SpellFieldKey.AuraApplications, StringComparison.Ordinal))
                    {
                        entry.AppsText = TimeValueEncoding.Format(value);
                    }
                    else
                    {
                        entry.TimeText = TimeValueEncoding.Format(value);
                    }
                    continue;
                }

                rows.Add(new AuraDisplayRow(key, key, "-", 0)
                {
                    TimeText = TimeValueEncoding.Format(value),
                    AppsText = "-"
                });
            }

            for (var i = 0; i < rows.Count; i++)
            {
                var entry = rows[i];
                var row = new StatusRow(new[]
                {
                    (i + 1).ToString(),
                    entry.Name,
                    entry.SpellId,
                    entry.TimeText,
                    entry.AppsText
                })
                {
                    Key = entry.RowKey,
                    Tag = new StatusListIcon(entry.IconId, IsItem: false)
                };
                items.Add(row);
            }
        }

        if (items.Count == 0)
        {
            items.Add(new StatusRow(new[] { "-", "光环", "-", "无数据", "-" }));
        }

        ReplaceItems(_auraList, items);
    }

    private void UpdateDynamicUnitList(RenderSnapshot snapshot)
    {
        var items = new List<StatusRow>();
        if (snapshot.State is null)
        {
            items.Add(new StatusRow(new[] { "-", "动态单位", "等待游戏状态" }));
        }
        else if (snapshot.DynamicValues.Count == 0)
        {
            items.Add(new StatusRow(new[] { "-", "动态单位", "无数据" }));
        }
        else
        {
            foreach (var value in snapshot.DynamicValues)
            {
                items.Add(new StatusRow(new[] { value.Kind, value.Name, value.Value }));
            }
        }

        ReplaceItems(_dynamicUnitList, items);
    }

    private void UpdateSpellList(RenderSnapshot snapshot)
    {
        var items = new List<StatusRow>();
        var index = 0;
        if (snapshot.State is not null)
        {
            foreach (var (key, value) in snapshot.State.Spells)
            {
                index++;
                items.Add(CreateNamedStateRow(index, DescribeSpellState(snapshot.State, key), value));
            }

            foreach (var (name, itemId) in snapshot.State.ItemIds)
            {
                if (!snapshot.State.Values.TryGetValue(name, out var value))
                {
                    continue;
                }

                index++;
                items.Add(CreateNamedStateRow(
                    index,
                    new StateFieldDisplay(name, itemId.ToString(), "冷却", itemId, IsItem: true),
                    value));
            }
        }

        if (items.Count == 0)
        {
            items.Add(new StatusRow(new[] { "-", "冷却", "-", "-", "无数据" }));
        }

        ReplaceItems(_spellList, items);
    }

    private StateFieldDisplay DescribeSpellState(GameState state, string key)
    {
        if (!SpellFieldKey.TryParseSpell($"spells.{key}", out var spellId, out var metric))
        {
            return new StateFieldDisplay(key, "-", "-");
        }

        string type;
        if (!state.SpellDisplayTypes.TryGetValue(key, out var configuredType)
            || string.IsNullOrWhiteSpace(configuredType))
        {
            type = metric switch
            {
                SpellFieldKey.SpellCooldown => "冷却",
                SpellFieldKey.SpellDuration => "总冷却",
                SpellFieldKey.SpellChargeCooldown => "充能",
                SpellFieldKey.SpellCount when state.Spells.ContainsKey($"{spellId}.{SpellFieldKey.SpellChargeCooldown}") => "充能层数",
                SpellFieldKey.SpellCount => "施法次数",
                _ => metric
            };
        }
        else
        {
            type = configuredType;
        }

        return CreateStateFieldDisplay(spellId, type);
    }

    private StateFieldDisplay CreateStateFieldDisplay(long spellId, string type)
    {
        var name = Catalog.ResolveSuggestionName(spellId, null) ?? "未知法术";
        return new StateFieldDisplay(name, spellId.ToString(), type, spellId);
    }

    private static StatusRow CreateNamedStateRow(int index, StateFieldDisplay display, object? value)
    {
        var row = new StatusRow(new[]
        {
            index.ToString(),
            display.Name,
            display.SpellId,
            display.Type,
            TimeValueEncoding.Format(value)
        });
        row.Key = display.SpellId + ":" + display.Type;
        row.Tag = new StatusListIcon(display.IconId, display.IsItem);
        return row;
    }

    private void UpdatePartyList(RenderSnapshot snapshot)
    {
        var columns = ExtractUnitColumnLayout(_partyList, isNameplate: false);
        var items = new List<StatusRow>();
        var partyCount = snapshot.State?.GetInt("队伍人数") ?? 0;
        if (snapshot.State is null || partyCount <= 0)
        {
            items.Add(CreateUnitStatusRow(columns, "队伍", null, false, "无队伍数据"));
        }
        else
        {
            for (var i = 1; i <= partyCount; i++)
            {
                var unitKey = i.ToString();
                snapshot.State.Group.TryGetValue(unitKey, out var unitData);
                items.Add(CreateUnitStatusRow(columns, $"Unit {unitKey}", unitData, false));
            }
        }

        ReplaceItems(_partyList, items);
    }

    private void UpdateTimelineList(RenderSnapshot? snapshot)
    {
        var items = new List<StatusRow>();
        for (var slot = 1; slot <= EncounterTimelineStateLayout.SlotCount; slot++)
        {
            var spellId = snapshot?.State?.GetInt($"时间轴{slot}技能ID") ?? 0;
            var remaining = snapshot?.State?.GetValue($"时间轴{slot}剩余时间") is double seconds ? seconds : 0;
            items.Add(new StatusRow([slot.ToString(), spellId.ToString(), remaining.ToString("0.0")]));
        }
        ReplaceItems(_timelineList, items);
    }

    private void UpdateEquippedItemsList(RenderSnapshot? snapshot)
    {
        var items = new List<StatusRow>();
        var values = snapshot?.State?.Values;
        if (values is not null)
        {
            for (var slot = 1; slot <= EquippedItemLayout.SlotCount; slot++)
            {
                var hasItemId = values.TryGetValue(EquippedItemLayout.FieldKey(slot, EquippedItemLayout.ItemId), out var itemId);
                var hasCooldown = values.TryGetValue(EquippedItemLayout.FieldKey(slot, EquippedItemLayout.Cooldown), out var cooldown);
                var hasItemType = values.TryGetValue(EquippedItemLayout.FieldKey(slot, EquippedItemLayout.ItemType), out var itemType);
                var hasSubType = values.TryGetValue(EquippedItemLayout.FieldKey(slot, EquippedItemLayout.ItemSubType), out var subType);
                var hasSetId = values.TryGetValue(EquippedItemLayout.FieldKey(slot, EquippedItemLayout.SetId), out var setId);
                object? enchantInfo = null;
                var hasEnchant = EquippedItemLayout.SupportsEnchantInfo(slot)
                    && values.TryGetValue(EquippedItemLayout.FieldKey(slot, EquippedItemLayout.EnchantInfo), out enchantInfo);

                if (!hasItemId && !hasCooldown && !hasItemType && !hasSubType && !hasSetId && !hasEnchant)
                {
                    continue;
                }

                items.Add(new StatusRow([
                    EquippedItemLayout.SlotLabel(slot),
                    hasItemId ? UiTheme.FormatValue(itemId) : "-",
                    hasCooldown ? UiTheme.FormatValue(cooldown) : "-",
                    hasItemType ? EquippedItemLayout.FormatItemType(itemType) : "-",
                    hasSubType ? EquippedItemLayout.FormatItemSubType(slot, subType, hasItemType ? itemType : null) : "-",
                    hasSetId ? UiTheme.FormatValue(setId) : "-",
                    hasEnchant ? UiTheme.FormatValue(enchantInfo) : "-"
                ]) { Key = $"slot:{slot}" });
            }
        }

        if (items.Count == 0)
        {
            items.Add(new StatusRow(["-", "无数据", "-", "-", "-", "-", "-"]));
        }

        ReplaceItems(_equippedItemsList, items);
    }

    private void UpdateTotemsList(RenderSnapshot? snapshot)
    {
        var items = new List<StatusRow>();
        var values = snapshot?.State?.Values;
        if (values is not null)
        {
            for (var slot = 1; slot <= TotemLayout.SlotCount; slot++)
            {
                var hasHaveTotem = values.TryGetValue(TotemLayout.FieldKey(slot, TotemLayout.HaveTotem), out var haveTotem);
                var hasSpellId = values.TryGetValue(TotemLayout.FieldKey(slot, TotemLayout.SpellId), out var spellId);
                var hasDuration = values.TryGetValue(TotemLayout.FieldKey(slot, TotemLayout.Duration), out var duration);

                if (!hasHaveTotem && !hasSpellId && !hasDuration)
                {
                    continue;
                }

                var spellText = hasSpellId ? UiTheme.FormatValue(spellId) : "-";
                if (hasSpellId && spellId is int sid and > 0 && Catalog.ResolveSuggestionName(sid, null) is { } spellName)
                {
                    spellText = $"{spellName} ({sid})";
                }

                items.Add(new StatusRow([
                    TotemLayout.SlotLabel(slot),
                    hasHaveTotem ? UiTheme.FormatValue(haveTotem) : "-",
                    spellText,
                    hasDuration ? UiTheme.FormatValue(duration) : "-"
                ]) { Key = $"totem:{slot}" });
            }
        }

        if (items.Count == 0)
        {
            items.Add(new StatusRow(["-", "无数据", "-", "-"]));
        }

        ReplaceItems(_totemsList, items);
    }

    private void UpdateStatsList(RenderSnapshot? snapshot)
    {
        var items = new List<StatusRow>();
        var values = snapshot?.State?.Values;
        if (values is not null)
        {
            var isForever = _resolveProfile().IsForever;
            var index = 0;
            foreach (var def in PlayerStatLayout.GetSupportedStats(isForever))
            {
                if (!values.TryGetValue(PlayerStatLayout.FieldKey(def.Key), out var value))
                {
                    continue;
                }

                index++;
                items.Add(new StatusRow([
                    index.ToString(),
                    def.Label,
                    PlayerStatLayout.FormatValue(def, value)
                ]) { Key = $"stat:{def.Key}" });
            }
        }

        if (items.Count == 0)
        {
            items.Add(new StatusRow(["-", "无数据", "-"]));
        }

        ReplaceItems(_statsList, items);
    }

    private void UpdateTalentList(RenderSnapshot? snapshot)
    {
        var items = new List<StatusRow>();
        if (snapshot?.State is null)
        {
            items.Add(new StatusRow(["-", "-", TraitsLayout.Category, "等待游戏状态"]));
        }
        else
        {
            var index = 0;
            var onlyLearned = string.Equals(_selectedTalentFilter, "已点", StringComparison.Ordinal);
            var onlyTrees = string.Equals(_selectedTalentFilter, "天赋树", StringComparison.Ordinal);

            var isForever = _resolveProfile().IsForever;
            foreach (var (key, value) in snapshot.State.Values)
            {
                if (TraitsLayout.TryGetDisplayName(key, isForever, out var traitDisplayName))
                {
                    index++;
                    items.Add(new StatusRow([index.ToString(), "天赋树", traitDisplayName, UiTheme.FormatValue(value)])
                    {
                        Key = key,
                        Tag = TraitsLayout.Category
                    });
                }
            }

            if (!onlyTrees)
            {
                snapshot.State.Values.TryGetValue("$overrideDisplayNames", out var namesValue);
                var displayNames = namesValue as IReadOnlyDictionary<string, string>;
                foreach (var (key, value) in snapshot.State.Values)
                {
                    if (!key.StartsWith("talent.", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (onlyLearned && (!int.TryParse(UiTheme.FormatValue(value), out var numeric) || numeric <= 0))
                    {
                        continue;
                    }

                    var label = displayNames is not null && displayNames.TryGetValue(key, out var mapped) ? mapped : key;
                    index++;
                    items.Add(new StatusRow([index.ToString(), TraitsLayout.Category, label, UiTheme.FormatValue(value)])
                    {
                        Key = key,
                        Tag = TraitsLayout.Category
                    });
                }

                var traitTrees = snapshot.State.TraitTrees;
                foreach (var (spellId, rank) in snapshot.State.TraitRanks)
                {
                    if (onlyLearned && rank <= 0)
                    {
                        continue;
                    }

                    index++;
                    var spellName = Catalog.ResolveSuggestionName(spellId, null);
                    var treeLabel = !isForever
                        && traitTrees.TryGetValue(spellId, out var treeIndex)
                        && TraitsLayout.GetRetailTreeName(treeIndex) is { } retailTreeName
                        ? retailTreeName
                        : TraitsLayout.Category;
                    items.Add(new StatusRow([
                        index.ToString(),
                        treeLabel,
                        TraitsLayout.RankDisplayName(spellId, spellName),
                        rank.ToString()
                    ])
                    {
                        Key = TraitsLayout.RankField(spellId),
                        Tag = TraitsLayout.Category
                    });
                }
            }

            if (items.Count == 0)
            {
                items.Add(new StatusRow(["-", "-", TraitsLayout.Category, "无数据"]));
            }
        }

        ReplaceItems(_talentList, items);
    }

    private void UpdateNameplateList(RenderSnapshot snapshot)
    {
        // 字段由当前运行配置的像素布局决定；即使没有可见敌人，空槽位也保留配置字段。
        // 正式服奇袭且配置启用强化锁喉时才有该字段，不受编辑界面版本选择影响。
        var showImprovedGarrote = snapshot.State?.Nameplates.Values.Any(
            plate => plate.ContainsKey(NameplateStateLayout.ImprovedGarroteField)) == true;
        UiTheme.SetListViewColumnVisible(_nameplateList, NameplateStateLayout.ImprovedGarroteField, showImprovedGarrote);
        var columns = ExtractUnitColumnLayout(_nameplateList, isNameplate: true);
        var items = new List<StatusRow>(NameplateStateLayout.SlotCount);
        for (var slot = 1; slot <= NameplateStateLayout.SlotCount; slot++)
        {
            var key = slot.ToString();
            IReadOnlyDictionary<string, object?>? data = null;
            if (snapshot.State?.Nameplates.TryGetValue(key, out var plate) == true
                && plate.TryGetValue("存在", out var presentValue) && presentValue is true)
            {
                data = plate;
            }
            items.Add(CreateUnitStatusRow(columns, $"nameplate{slot}", data, true));
        }

        ReplaceItems(_nameplateList, items);
    }

    private sealed record UnitColumnLayout(
        string[] Fields,
        HashSet<string> FieldSet,
        (int Index, string Label, bool IsCountdown)[] VisibleTooltipColumns);

    private static UnitColumnLayout ExtractUnitColumnLayout(ListView listView, bool isNameplate)
    {
        var columnCount = listView.Columns.Count;
        var fieldCount = Math.Max(0, columnCount - 2);
        var fields = new string[fieldCount];
        for (var i = 0; i < fieldCount; i++)
        {
            var text = listView.Columns[i + 1].Text;
            fields[i] = isNameplate && text == NameplateCastCountdownColumnTitle
                ? NameplateStateLayout.CastCountdownField
                : text;
        }

        var visibleTooltipColumns = new List<(int Index, string Label, bool IsCountdown)>(columnCount);
        for (var i = 0; i < columnCount; i++)
        {
            var column = listView.Columns[i];
            if (column.Width <= 0) continue;
            var isCountdown = isNameplate && column.Text == NameplateCastCountdownColumnTitle;
            visibleTooltipColumns.Add((i, isCountdown ? NameplateStateLayout.CastCountdownField : column.Text, isCountdown));
        }

        return new UnitColumnLayout(fields, new HashSet<string>(fields, StringComparer.Ordinal), visibleTooltipColumns.ToArray());
    }

    private StatusRow CreateUnitStatusRow(
        ListView listView,
        string unit,
        IReadOnlyDictionary<string, object?>? data,
        bool isNameplate,
        string emptyText = "-")
        => CreateUnitStatusRow(ExtractUnitColumnLayout(listView, isNameplate), unit, data, isNameplate, emptyText);

    private StatusRow CreateUnitStatusRow(
        UnitColumnLayout columns,
        string unit,
        IReadOnlyDictionary<string, object?>? data,
        bool isNameplate,
        string emptyText = "-")
    {
        var fields = columns.Fields;
        var cells = new string[fields.Length + 2];
        cells[0] = unit;
        for (var i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            var value = data is not null && data.TryGetValue(field, out var found) ? found : null;
            cells[i + 1] = field == "TTD"
                ? value is int seconds ? seconds.ToString() : "null"
                : DisplayPartyFieldValue(field, value);
        }

        // 固定状态逐列显示；同一姓名板光环的别名只保留名称那份。
        List<string>? details = null;
        if (data is not null)
        {
            foreach (var pair in data)
            {
                if (columns.FieldSet.Contains(pair.Key)
                    || pair.Key == "存在"
                    || (isNameplate && (pair.Key.StartsWith("光环", StringComparison.Ordinal)
                        || SpellFieldKey.TryParseAuraMember(pair.Key, out _, out _))))
                {
                    continue;
                }

                details ??= new List<string>(4);
                details.Add($"{DisplayPartyFieldName(pair.Key)}: {DisplayPartyFieldValue(pair.Key, pair.Value)}");
            }
        }
        cells[fields.Length + 1] = details is { Count: > 0 } ? string.Join("  ", details) : emptyText;
        var row = new StatusRow(cells) { Key = unit };
        if (columns.VisibleTooltipColumns.Length > 0)
        {
            var tipParts = new string[columns.VisibleTooltipColumns.Length];
            for (var i = 0; i < columns.VisibleTooltipColumns.Length; i++)
            {
                var col = columns.VisibleTooltipColumns[i];
                tipParts[i] = col.IsCountdown
                    ? $"{col.Label}: {cells[col.Index]}（单位：秒）"
                    : $"{col.Label}: {cells[col.Index]}";
            }
            row.ToolTipText = string.Join("  ", tipParts);
        }
        return row;
    }

    private string DisplayPartyFieldName(string key)
    {
        if (!SpellFieldKey.TryParseAuraMember(key, out var spellId, out var metric))
        {
            return key;
        }

        var name = Catalog.ResolveSuggestionName(spellId, null) ?? key;
        return metric == SpellFieldKey.AuraApplications ? name + "层数" : name;
    }

    private static string DisplayPartyFieldValue(string key, object? value)
    {
        if (key == "职业" && value is int classId && classId > 0)
        {
            var name = ClassNames.GetClassAndSpecName(classId, null).ClassName;
            return name is null ? classId.ToString() : $"{name} ({classId})";
        }

        return TimeValueEncoding.Format(value);
    }

    private void UpdateUnitInfoList(RenderSnapshot snapshot)
    {
        var items = new List<StatusRow>();
        if (snapshot.UnitInfo.Count == 0)
        {
            items.Add(new StatusRow(new[] { "逻辑信息", "无推荐目标" }));
        }
        else
        {
            foreach (var (key, value) in snapshot.UnitInfo.OrderBy(kv => kv.Key))
            {
                items.Add(new StatusRow(new[] { key, UiTheme.FormatValue(value) }));
            }
        }

        ReplaceItems(_unitInfoList, items);
    }

    private sealed class StatusRow(string[] cells)
    {
        internal string[] Cells { get; } = cells;
        internal string? Key { get; set; }
        internal object? Tag { get; set; }
        internal string ToolTipText { get; set; } = string.Empty;
        internal string Identity => Key ?? Cells[0];
        internal string Tooltip => ToolTipText.Length == 0 ? string.Join("  ", Cells) : ToolTipText;
    }

    private readonly Dictionary<ListView, int[]> _listFittedColumnCharLengths = new();

    private void ReplaceItems(ListView view, IReadOnlyList<StatusRow> rows)
    {
        var sameShape = view.Items.Count == rows.Count;
        if (sameShape)
            for (var i = 0; i < rows.Count; i++)
                if (view.Items[i].Name != rows[i].Identity || view.Items[i].SubItems.Count != rows[i].Cells.Length)
                { sameShape = false; break; }
        var changed = false;
        var needsFit = !sameShape;
        var columnCount = view.Columns.Count;
        if (!_listFittedColumnCharLengths.TryGetValue(view, out var fittedLengths) || fittedLengths.Length != columnCount)
        {
            fittedLengths = new int[columnCount];
            _listFittedColumnCharLengths[view] = fittedLengths;
            needsFit = true;
        }
        view.BeginUpdate();
        try
        {
            if (!sameShape)
            {
                Array.Clear(fittedLengths);
                view.Items.Clear();
                var listItems = new ListViewItem[rows.Count];
                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    listItems[i] = new ListViewItem(row.Cells)
                        { Name = row.Identity, Tag = row.Tag, ToolTipText = row.Tooltip };
                    for (var c = 0; c < row.Cells.Length && c < fittedLengths.Length; c++)
                    {
                        var len = row.Cells[c].Length;
                        if (len > fittedLengths[c]) fittedLengths[c] = len;
                    }
                }
                view.Items.AddRange(listItems);
                changed = true;
            }
            else
            {
                for (var i = 0; i < rows.Count; i++)
                {
                    var current = view.Items[i];
                    var row = rows[i];
                    if (!Equals(current.Tag, row.Tag)) { current.Tag = row.Tag; changed = true; }
                    var tooltip = row.Tooltip;
                    if (current.ToolTipText != tooltip) { current.ToolTipText = tooltip; changed = true; }
                    for (var column = 0; column < row.Cells.Length; column++)
                    {
                        var text = row.Cells[column];
                        if (current.SubItems[column].Text != text)
                        {
                            current.SubItems[column].Text = text;
                            changed = true;
                            if (column < fittedLengths.Length && text.Length > fittedLengths[column])
                            {
                                fittedLengths[column] = text.Length;
                                needsFit = true;
                            }
                        }
                    }
                }
            }
        }
        finally { view.EndUpdate(); }
        if (!changed) return;
        var placeholder = rows.Count == 1 && rows[0].Cells[0] is "-" or "队伍" or "逻辑信息";
        if (_listCounts.TryGetValue(view, out var label)) label.Text = $"{(placeholder ? 0 : rows.Count)} 项";
        if (needsFit) UiTheme.FitListViewColumns(view);
    }

}
