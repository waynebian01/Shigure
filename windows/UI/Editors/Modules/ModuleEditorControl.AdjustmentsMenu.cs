using System.Drawing;
using System.Globalization;

namespace Core;

public sealed partial class ModuleEditorControl
{
    private static readonly string[] AdjustmentUnitClassifications =
    [
        ClassStateCatalog.CategoryTarget, ClassStateCatalog.CategoryFocus, ClassStateCatalog.CategoryMouseover,
        ClassStateCatalog.CategoryPet, ClassStateCatalog.CategoryBoss1, ClassStateCatalog.CategoryBoss2,
        ClassStateCatalog.CategoryBoss3, ClassStateCatalog.CategoryBoss4, ClassStateCatalog.CategoryBoss5
    ];

    private static readonly string[] AdjustmentPlayerStateClassifications =
    [
        ClassStateCatalog.CategoryState,
        ClassStateCatalog.CategorySpecial,
        ClassStateCatalog.CategoryResource,
        ClassStateCatalog.CategoryRegion,
        ClassStateCatalog.CategoryConfig
    ];

    private void ShowAdjustmentFieldMenu(
        DataGridView grid,
        DataGridViewRow row,
        DataGridViewCell cell,
        int rowIndex,
        int columnIndex)
    {
        var currentValue = cell.Value?.ToString() ?? string.Empty;
        var selectedCategory = ReadAdjustmentType(row);
        var stages = GetEditorStages();
        var stage = GetAdjustmentStage(grid);
        var availableFields = BuildAdjustmentFields()
            .Where(field => stages.IsAvailable(field.Name, stage))
            .Where(field => selectedCategory is null
                ? field.Category != ConditionFieldCategory.DynamicTeammate
                : field.Category == selectedCategory)
            .GroupBy(field => field.Name, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();

        void SelectField(string value)
        {
            cell.Value = value;
            grid.InvalidateCell(cell);
        }

        var menu = UiCascadingMenu.Create(grid);
        menu.SuspendLayout();
        try
        {
            menu.Items.Add(UiCascadingMenu.Header(grid, "字段"));

            if (selectedCategory is { } category)
            {
                AddAdjustmentCategoryContent(menu.Items, grid, row, category, availableFields, currentValue, SelectField);
            }
            else
            {
                var typeOptions = IsPostAdjustmentGrid(grid) ? PostAdjustmentTypeOptions : AdjustmentTypeOptions;
                foreach (var (text, categoryOption) in typeOptions)
                {
                    if (categoryOption == ConditionFieldCategory.DynamicTeammate) continue;
                    var categoryFields = availableFields.Where(field => field.Category == categoryOption).ToArray();
                    var root = UiCascadingMenu.LazyItem(grid, text, children =>
                        AddAdjustmentCategoryContent(children, grid, row, categoryOption, categoryFields, currentValue, SelectField));
                    root.Enabled = categoryFields.Length > 0;
                    menu.Items.Add(root);
                }
            }

            if (!string.IsNullOrEmpty(currentValue))
            {
                if (!availableFields.Any(field => string.Equals(field.Name, currentValue, StringComparison.Ordinal)))
                {
                    var customItem = UiCascadingMenu.Item(
                        grid,
                        IsTeammateAdjustmentRow(row) ? currentValue : FormatAdjustmentFieldForDisplay(currentValue),
                        () => SelectField(currentValue));
                    customItem.Checked = true;
                    menu.Items.Add(customItem);
                }

                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(UiCascadingMenu.Item(grid, "清空", () => SelectField(string.Empty)));
            }
        }
        finally
        {
            menu.ResumeLayout(performLayout: true);
        }

        _adjustmentComboDropDown = menu;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_adjustmentComboDropDown, menu))
            {
                _adjustmentComboDropDown = null;
            }
            if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)menu.Dispose);
            else menu.Dispose();
        };

        var bounds = grid.GetCellDisplayRectangle(columnIndex, rowIndex, cutOverflow: true);
        menu.Show(grid, new Point(bounds.Left, bounds.Bottom));
    }

    private void AddAdjustmentCategoryContent(
        ToolStripItemCollection items,
        DataGridView grid,
        DataGridViewRow row,
        ConditionFieldCategory category,
        ConditionField[] fields,
        string currentValue,
        Action<string> select)
    {
        switch (category)
        {
            case ConditionFieldCategory.State:
                AddAdjustmentStateGroups(items, grid, fields, currentValue, select);
                break;
            case ConditionFieldCategory.Aura:
                AddAdjustmentClassifiedAuraOrSpellGroups(items, grid, fields, ConditionFieldCategory.Aura, currentValue, select);
                break;
            case ConditionFieldCategory.Spell:
                AddAdjustmentClassifiedAuraOrSpellGroups(items, grid, fields, ConditionFieldCategory.Spell, currentValue, select);
                break;
            case ConditionFieldCategory.DynamicTeammate:
                AddAdjustmentTeammateGroups(items, grid, fields, currentValue, select);
                break;
            default:
                AddAdjustmentLeafFields(items, grid, fields, currentValue, isTeammate: false, select);
                break;
        }
    }

    private void AddAdjustmentStateGroups(
        ToolStripItemCollection items,
        DataGridView grid,
        ConditionField[] fields,
        string currentValue,
        Action<string> select)
    {
        static string Normalize(string? classification)
            => string.IsNullOrWhiteSpace(classification) ? ClassStateCatalog.CategoryState : classification;

        var used = new HashSet<string>(StringComparer.Ordinal);

        // 1. 玩家核心状态分组（玩家 / 特殊 / 能量 / 区域 / 配置开关）
        foreach (var classification in AdjustmentPlayerStateClassifications)
        {
            used.Add(classification);
            var groupFields = fields.Where(field => Normalize(field.Classification) == classification).ToArray();
            if (groupFields.Length == 0) continue;
            var display = ClassStateCatalog.GetCategoryDisplayName(classification);
            items.Add(UiCascadingMenu.LazyItem(grid, display,
                children => AddAdjustmentLeafFields(children, grid, groupFields, currentValue, isTeammate: false, select)));
        }

        // 2. 单位子菜单（目标 / 焦点 / 鼠标 / 宠物 / 首领1–5）
        var unitFields = fields.Where(field => AdjustmentUnitClassifications.Contains(Normalize(field.Classification), StringComparer.Ordinal)).ToArray();
        foreach (var unitClassification in AdjustmentUnitClassifications) used.Add(unitClassification);
        if (unitFields.Length > 0)
        {
            items.Add(UiCascadingMenu.LazyItem(grid, "单位", children =>
            {
                foreach (var unitClassification in AdjustmentUnitClassifications)
                {
                    var groupFields = unitFields.Where(field => Normalize(field.Classification) == unitClassification).ToArray();
                    if (groupFields.Length == 0) continue;
                    children.Add(UiCascadingMenu.LazyItem(grid, unitClassification,
                        entries => AddAdjustmentLeafFields(entries, grid, groupFields, currentValue, isTeammate: false, select)));
                }
            }));
        }

        // 3. 属性 / 装备 / 图腾 / 天赋 / 物品 / 时间轴 / 姓名板
        void AddTopClassification(string classification, Action<ToolStripItemCollection, ConditionField[]> populate)
        {
            used.Add(classification);
            var groupFields = fields.Where(field => Normalize(field.Classification) == classification).ToArray();
            if (groupFields.Length == 0) return;
            items.Add(UiCascadingMenu.LazyItem(grid, classification, children => populate(children, groupFields)));
        }

        AddTopClassification(PlayerStatLayout.Category, (children, groupFields) =>
            AddAdjustmentLeafFields(children, grid, groupFields, currentValue, isTeammate: false, select));
        AddTopClassification(EquippedItemLayout.Category, (children, groupFields) =>
            AddAdjustmentEquippedItemFields(children, grid, groupFields, currentValue, select));
        AddTopClassification(TotemLayout.Category, (children, groupFields) =>
            AddAdjustmentTotemFields(children, grid, groupFields, currentValue, select));
        AddTopClassification(TraitsLayout.Category, (children, groupFields) =>
            AddAdjustmentTalentFields(children, grid, groupFields, currentValue, select));
        AddTopClassification(CooldownConditionClassifications.Item, (children, groupFields) =>
            AddAdjustmentLeafFields(children, grid, groupFields, currentValue, isTeammate: false, select));

        var timelineClassifications = EncounterTimelineStateLayout.Classifications;
        foreach (var tc in timelineClassifications) used.Add(tc);
        used.Add("时间轴");
        var timelineFields = fields.Where(field =>
            timelineClassifications.Contains(Normalize(field.Classification), StringComparer.Ordinal)
            || Normalize(field.Classification) == "时间轴").ToArray();
        if (timelineFields.Length > 0)
        {
            items.Add(UiCascadingMenu.LazyItem(grid, "时间轴", children =>
            {
                foreach (var tc in timelineClassifications)
                {
                    var slotFields = timelineFields.Where(field => Normalize(field.Classification) == tc).ToArray();
                    if (slotFields.Length == 0) continue;
                    children.Add(UiCascadingMenu.LazyItem(grid, tc,
                        entries => AddAdjustmentLeafFields(entries, grid, slotFields, currentValue, isTeammate: false, select)));
                }
                var rest = timelineFields.Where(field => !timelineClassifications.Contains(Normalize(field.Classification), StringComparer.Ordinal)).ToArray();
                if (rest.Length > 0) AddAdjustmentLeafFields(children, grid, rest, currentValue, isTeammate: false, select);
            }));
        }

        AddTopClassification(NameplateStateLayout.MappingClassification, (children, groupFields) =>
            AddAdjustmentLeafFields(children, grid, groupFields, currentValue, isTeammate: false, select));

        // 4. 其余未归类分类（防止遗漏）
        foreach (var extra in fields.GroupBy(field => Normalize(field.Classification), StringComparer.Ordinal))
        {
            if (used.Contains(extra.Key)) continue;
            var extraFields = extra.ToArray();
            items.Add(UiCascadingMenu.LazyItem(grid, extra.Key,
                children => AddAdjustmentLeafFields(children, grid, extraFields, currentValue, isTeammate: false, select)));
        }
    }

    private void AddAdjustmentClassifiedAuraOrSpellGroups(
        ToolStripItemCollection items,
        DataGridView grid,
        ConditionField[] fields,
        ConditionFieldCategory category,
        string currentValue,
        Action<string> select)
    {
        var groups = fields
            .GroupBy(field => string.IsNullOrWhiteSpace(field.Classification) ? "未分类" : field.Classification, StringComparer.Ordinal)
            .ToArray();

        // 若只有一个分类（如“技能”冷却），直接展开各技能/光环条目，减少一层无意义嵌套。
        if (groups.Length == 1)
        {
            AddAdjustmentGroupedAuraOrSpellFields(items, grid, groups[0].ToArray(), category, currentValue, select);
            return;
        }

        foreach (var group in groups)
        {
            var groupFields = group.ToArray();
            items.Add(UiCascadingMenu.LazyItem(grid, group.Key,
                children => AddAdjustmentGroupedAuraOrSpellFields(children, grid, groupFields, category, currentValue, select)));
        }
    }

    private void AddAdjustmentGroupedAuraOrSpellFields(
        ToolStripItemCollection items,
        DataGridView grid,
        ConditionField[] fields,
        ConditionFieldCategory category,
        string currentValue,
        Action<string> select)
    {
        static string GroupKey(ConditionField field)
        {
            var name = field.Name;
            var dot = name.LastIndexOf('.');
            if (dot >= 0 && name[(dot + 1)..] is "value" or "exists" or "apps" or "cooldown" or "chargeCooldown" or "duration" or "count")
            {
                return name[..dot];
            }
            return name.EndsWith("层数", StringComparison.Ordinal) ? name[..^2] : name;
        }

        foreach (var group in fields.GroupBy(GroupKey, StringComparer.Ordinal))
        {
            var entries = group.ToArray();
            if (entries.Length == 1
                || (category == ConditionFieldCategory.Spell
                    && !entries.Any(field => field.Name.EndsWith(".chargeCooldown", StringComparison.Ordinal)
                        || field.Name.EndsWith(".duration", StringComparison.Ordinal))))
            {
                AddAdjustmentLeafFields(items, grid, entries, currentValue, isTeammate: false, select);
                continue;
            }

            var first = entries.FirstOrDefault(field => field.Name.EndsWith(".value", StringComparison.Ordinal)
                || field.Name.EndsWith(".cooldown", StringComparison.Ordinal)) ?? entries[0];
            var title = first.DisplayName.Replace(" / 存在 / ", " / ", StringComparison.Ordinal);
            var root = UiCascadingMenu.LazyItem(grid, title, children =>
            {
                foreach (var field in entries)
                {
                    var label = field.Name.EndsWith(".exists", StringComparison.Ordinal) ? "存在"
                        : field.Name.EndsWith(".apps", StringComparison.Ordinal) || field.Name.EndsWith("层数", StringComparison.Ordinal) ? "层数"
                        : field.Name.EndsWith(".chargeCooldown", StringComparison.Ordinal) ? "充能"
                        : field.Name.EndsWith(".duration", StringComparison.Ordinal) ? "总冷却"
                        : field.Name.EndsWith(".count", StringComparison.Ordinal)
                            ? entries.Any(entry => entry.Name.EndsWith(".chargeCooldown", StringComparison.Ordinal)) ? "充能层数" : "施法次数"
                        : "时间";
                    var item = UiCascadingMenu.Item(grid, label, () => select(field.Name));
                    item.Checked = string.Equals(currentValue, field.Name, StringComparison.Ordinal);
                    children.Add(item);
                }
            });
            root.Image = ResolveAdjustmentFieldIcon(first);
            items.Add(root);
        }
    }

    private void AddAdjustmentTeammateGroups(
        ToolStripItemCollection items,
        DataGridView grid,
        ConditionField[] fields,
        string currentValue,
        Action<string> select)
    {
        var auraFields = fields.Where(field => SpellFieldKey.TryParseAuraMember(field.Name, out _, out _)).ToArray();
        var debuffFields = fields.Where(field => !SpellFieldKey.TryParseAuraMember(field.Name, out _, out _)
            && field.Name.StartsWith("减益", StringComparison.Ordinal)).ToArray();
        var basicFields = fields.Where(field => !SpellFieldKey.TryParseAuraMember(field.Name, out _, out _)
            && !field.Name.StartsWith("减益", StringComparison.Ordinal)).ToArray();

        if (auraFields.Length == 0 && debuffFields.Length == 0)
        {
            AddAdjustmentLeafFields(items, grid, basicFields, currentValue, isTeammate: true, select);
            return;
        }

        if (basicFields.Length > 0)
        {
            items.Add(UiCascadingMenu.LazyItem(grid, "基础状态",
                children => AddAdjustmentLeafFields(children, grid, basicFields, currentValue, isTeammate: true, select)));
        }

        if (auraFields.Length > 0)
        {
            items.Add(UiCascadingMenu.LazyItem(grid, "队伍光环",
                children => AddAdjustmentGroupedAuraOrSpellFields(children, grid, auraFields, ConditionFieldCategory.Aura, currentValue, select)));
        }

        if (debuffFields.Length > 0)
        {
            items.Add(UiCascadingMenu.LazyItem(grid, "队伍减益",
                children => AddAdjustmentLeafFields(children, grid, debuffFields, currentValue, isTeammate: true, select)));
        }
    }

    private void AddAdjustmentEquippedItemFields(
        ToolStripItemCollection items,
        DataGridView grid,
        ConditionField[] fields,
        string currentValue,
        Action<string> select)
    {
        foreach (var group in fields
            .Select(field => (Field: field, Parsed: EquippedItemLayout.TryParseField(field.Name, out var slot, out var metric), Slot: slot, Metric: metric))
            .Where(item => item.Parsed)
            .GroupBy(item => item.Slot)
            .OrderBy(group => group.Key))
        {
            var entries = group.ToArray();
            items.Add(UiCascadingMenu.LazyItem(grid, EquippedItemLayout.SlotLabel(group.Key), children =>
            {
                foreach (var entry in entries)
                {
                    var item = UiCascadingMenu.Item(grid, EquippedItemLayout.MetricLabel(entry.Metric), () => select(entry.Field.Name));
                    item.Checked = string.Equals(currentValue, entry.Field.Name, StringComparison.Ordinal);
                    children.Add(item);
                }
            }));
        }
    }

    private void AddAdjustmentTotemFields(
        ToolStripItemCollection items,
        DataGridView grid,
        ConditionField[] fields,
        string currentValue,
        Action<string> select)
    {
        foreach (var group in fields
            .Select(field => (Field: field, Parsed: TotemLayout.TryParseField(field.Name, out var slot, out var metric), Slot: slot, Metric: metric))
            .Where(item => item.Parsed)
            .GroupBy(item => item.Slot)
            .OrderBy(group => group.Key))
        {
            var entries = group.ToArray();
            items.Add(UiCascadingMenu.LazyItem(grid, TotemLayout.SlotLabel(group.Key), children =>
            {
                foreach (var entry in entries)
                {
                    var item = UiCascadingMenu.Item(grid, TotemLayout.MetricLabel(entry.Metric), () => select(entry.Field.Name));
                    item.Checked = string.Equals(currentValue, entry.Field.Name, StringComparison.Ordinal);
                    children.Add(item);
                }
            }));
        }
    }

    private void AddAdjustmentTalentFields(
        ToolStripItemCollection items,
        DataGridView grid,
        ConditionField[] fields,
        string currentValue,
        Action<string> select)
    {
        var summaryFields = fields.Where(field => !TraitsLayout.TryParseRankField(field.Name, out _)).ToArray();
        var rankFields = fields.Where(field => TraitsLayout.TryParseRankField(field.Name, out _)).ToArray();
        if (summaryFields.Length > 0)
        {
            AddAdjustmentLeafFields(items, grid, summaryFields, currentValue, isTeammate: false, select);
        }
        if (rankFields.Length > 0)
        {
            items.Add(UiCascadingMenu.LazyItem(grid, "天赋点数",
                children => AddAdjustmentLeafFields(children, grid, rankFields, currentValue, isTeammate: false, select)));
        }
    }

    private void AddAdjustmentLeafFields(
        ToolStripItemCollection items,
        DataGridView grid,
        IEnumerable<ConditionField> fields,
        string currentValue,
        bool isTeammate,
        Action<string> select)
    {
        foreach (var field in fields)
        {
            var label = isTeammate
                ? field.DisplayName
                : field.Category is ConditionFieldCategory.DynamicUnit or ConditionFieldCategory.DynamicValue or ConditionFieldCategory.Custom
                    ? field.DisplayName
                    : FormatAdjustmentFieldForDisplay(field.Name);
            var item = UiCascadingMenu.Item(grid, label, () => select(field.Name), ResolveAdjustmentFieldIcon(field));
            item.Checked = string.Equals(currentValue, field.Name, StringComparison.Ordinal);
            items.Add(item);
        }
    }

    private Image? ResolveAdjustmentFieldIcon(ConditionField field)
    {
        var catalog = SpellIconCatalog.ForVersion(_resolveProfile().Version);
        if (field.Name.StartsWith("talent.", StringComparison.Ordinal)
            && long.TryParse(field.Name[7..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var talentId))
        {
            return catalog.Get(talentId);
        }
        if (TraitsLayout.TryParseRankField(field.Name, out var traitRankId))
        {
            return catalog.Get(traitRankId);
        }
        if (field.ItemId is > 0)
        {
            return catalog.GetItem(field.ItemId.Value);
        }
        if (SpellFieldKey.TryParseSpell(field.Name, out var spellId, out _)
            || SpellFieldKey.TryParseAura(field.Name, out _, out spellId, out _)
            || SpellFieldKey.TryParseAuraMember(field.Name, out spellId, out _))
        {
            return catalog.Get(spellId);
        }
        return null;
    }
}
