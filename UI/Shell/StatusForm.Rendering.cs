using System.Drawing;

namespace Shigure;

public sealed partial class StatusForm
{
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
                    || snapshot.State.ItemIds.ContainsKey(key))
                {
                    continue;
                }

                index++;
                if (snapshot.State.Values.TryGetValue("$overrideDisplayNames", out var namesValue)
                    && namesValue is IReadOnlyDictionary<string, string> names
                    && names.TryGetValue(key, out var overrideName))
                {
                    var category = key.StartsWith("talent.", StringComparison.Ordinal) ? "天赋" : OverrideSpellLayout.Category;
                    items.Add(new StatusRow(new[] { index.ToString(), category,
                        overrideName, UiTheme.FormatValue(value) }) { Tag = category });
                    continue;
                }
                items.Add(CreateStateRow(index, key, TimeValueEncoding.StateType(key) is { } timeType
                    ? TimeValueEncoding.Format(value, timeType == TimeValueEncoding.Centiseconds) : UiTheme.FormatValue(value)));
            }
        }

        var selectedCategory = _stateCategoryFilter.SelectedIndex > 0
            ? _stateCategoryFilter.SelectedItem?.ToString() : null;
        if (snapshot.State is not null && selectedCategory is not null)
        {
            items = items.Where(item => string.Equals(item.Tag as string, selectedCategory, StringComparison.Ordinal))
                .ToList();
        }
        ReplaceItems(_stateList, items);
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

    private void UpdateAuraList(RenderSnapshot? snapshot)
    {
        var items = new List<StatusRow>();
        var index = 0;
        if (snapshot?.State is not null)
        {
            var displayIds = snapshot.State.AuraDisplayIds;
            foreach (var (key, value) in snapshot.State.Auras)
            {
                if (displayIds.Count > 0 && !displayIds.ContainsKey(key))
                {
                    continue;
                }

                index++;
                var display = DescribeAuraState(key);
                if (displayIds.TryGetValue(key, out var ids) && ids.Count > 0)
                {
                    display = display with { SpellId = string.Join(", ", ids) };
                }
                items.Add(CreateNamedStateRow(index, display, value));
            }
        }

        if (items.Count == 0)
        {
            items.Add(new StatusRow(new[] { "-", "光环", "-", "-", "无数据" }));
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

    internal static IReadOnlyList<BossNumberOption> GetBossNumberOptions(string version = "Retail", int? instanceId = null)
        => BossCatalog.Load(version).Entries
            .Where(entry => instanceId is null || entry.InstanceId == instanceId)
            .SelectMany(entry => entry.GetEncounterIds()
                .Select(id => new BossNumberOption(id, entry.InstanceName, entry.Name)))
            .DistinctBy(option => option.Number).ToArray();

    private StateFieldDisplay DescribeAuraState(string key)
    {
        if (!SpellFieldKey.TryParseAura($"auras.{key}", out _, out var spellId, out var metric))
        {
            return new StateFieldDisplay(key, "-", "-");
        }

        var type = metric switch
        {
            SpellFieldKey.AuraValue => "时间",
            SpellFieldKey.AuraApplications => "层数",
            _ => metric
        };
        return CreateStateFieldDisplay(spellId, type);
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
        var items = new List<StatusRow>();
        var partyCount = snapshot.State?.GetInt("队伍人数") ?? 0;
        if (snapshot.State is null || partyCount <= 0)
        {
            items.Add(CreateUnitStatusRow(_partyList, "队伍", null, false, "无队伍数据"));
        }
        else
        {
            for (var i = 1; i <= partyCount; i++)
            {
                var unitKey = i.ToString();
                snapshot.State.Group.TryGetValue(unitKey, out var unitData);
                items.Add(CreateUnitStatusRow(_partyList, $"Unit {unitKey}", unitData, false));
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

    private void UpdateNameplateList(RenderSnapshot snapshot)
    {
        // 字段由当前运行配置的像素布局决定；即使没有可见敌人，空槽位也保留配置字段。
        // 正式服奇袭且配置启用强化锁喉时才有该字段，不受编辑界面版本选择影响。
        var showImprovedGarrote = snapshot.State?.Nameplates.Values.Any(
            plate => plate.ContainsKey(NameplateStateLayout.ImprovedGarroteField)) == true;
        UiTheme.SetListViewColumnVisible(_nameplateList, NameplateStateLayout.ImprovedGarroteField, showImprovedGarrote);
        var items = new List<StatusRow>();
        for (var slot = 1; slot <= NameplateStateLayout.SlotCount; slot++)
        {
            var key = slot.ToString();
            IReadOnlyDictionary<string, object?>? data = null;
            if (snapshot.State?.Nameplates.TryGetValue(key, out var plate) == true
                && plate.TryGetValue("存在", out var presentValue) && presentValue is true)
            {
                data = plate;
            }
            items.Add(CreateUnitStatusRow(_nameplateList, $"nameplate{slot}", data, true));
        }

        ReplaceItems(_nameplateList, items);
    }

    private StatusRow CreateUnitStatusRow(
        ListView listView,
        string unit,
        IReadOnlyDictionary<string, object?>? data,
        bool isNameplate,
        string emptyText = "-")
    {
        var fields = listView.Columns.Cast<ColumnHeader>().Skip(1).SkipLast(1)
            .Select(column => isNameplate && column.Text == NameplateCastCountdownColumnTitle
                ? NameplateStateLayout.CastCountdownField : column.Text).ToArray();
        var cells = new List<string> { unit };
        foreach (var field in fields)
        {
            var value = data is not null && data.TryGetValue(field, out var found) ? found : null;
            cells.Add(field == "TTD"
                ? value is int seconds ? seconds.ToString() : "null"
                : DisplayPartyFieldValue(field, value));
        }

        // 固定状态逐列显示；同一姓名板光环的别名只保留名称那份。
        var details = data?.Where(pair => !fields.Contains(pair.Key, StringComparer.Ordinal)
            && pair.Key != "存在"
            && (!isNameplate || (!pair.Key.StartsWith("光环", StringComparison.Ordinal)
                && !SpellFieldKey.TryParseAuraMember(pair.Key, out _, out _))))
            .Select(pair => $"{DisplayPartyFieldName(pair.Key)}: {DisplayPartyFieldValue(pair.Key, pair.Value)}")
            .ToArray();
        cells.Add(details is { Length: > 0 } ? string.Join("  ", details) : emptyText);
        var row = new StatusRow(cells.ToArray()) { Key = unit };
        row.ToolTipText = string.Join("  ", listView.Columns.Cast<ColumnHeader>()
            .Where(column => column.Width > 0)
            .Select(column => isNameplate && column.Text == NameplateCastCountdownColumnTitle
                ? $"{NameplateStateLayout.CastCountdownField}: {cells[column.Index]}（单位：秒）"
                : $"{column.Text}: {cells[column.Index]}"));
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

    private void ReplaceItems(ListView view, IReadOnlyList<ListViewItem> rows)
        => ReplaceItems(view, rows.Select(row => new StatusRow(row.SubItems.Cast<ListViewItem.ListViewSubItem>()
            .Select(cell => cell.Text).ToArray()) { Tag = row.Tag, ToolTipText = row.ToolTipText }).ToArray());

    private void ReplaceItems(ListView view, IReadOnlyList<StatusRow> rows)
    {
        var sameShape = view.Items.Count == rows.Count;
        if (sameShape)
            for (var i = 0; i < rows.Count; i++)
                if (view.Items[i].Name != rows[i].Identity || view.Items[i].SubItems.Count != rows[i].Cells.Length)
                { sameShape = false; break; }
        var changed = false;
        view.BeginUpdate();
        try
        {
            if (!sameShape)
            {
                view.Items.Clear();
                view.Items.AddRange(rows.Select(row => new ListViewItem(row.Cells)
                    { Name = row.Identity, Tag = row.Tag, ToolTipText = row.Tooltip }).ToArray());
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
                        if (current.SubItems[column].Text != row.Cells[column])
                        { current.SubItems[column].Text = row.Cells[column]; changed = true; }
                }
            }
        }
        finally { view.EndUpdate(); }
        if (!changed) return;
        var placeholder = rows.Count == 1 && rows[0].Cells[0] is "-" or "队伍" or "逻辑信息";
        if (_listCounts.TryGetValue(view, out var label)) label.Text = $"{(placeholder ? 0 : rows.Count)} 项";
        UiTheme.FitListViewColumns(view);
    }

}
