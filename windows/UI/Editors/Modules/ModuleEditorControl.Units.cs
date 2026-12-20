using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Core;

public sealed partial class ModuleEditorControl
{
    private Control BuildNumberArraysPanel()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.SurfaceRaised,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        UiTheme.ConfigureListViewColumns(
            _numberArraysList,
            Font,
            "module-number-arrays",
            new UiTheme.ListColumn("名称", 140, 420),
            new UiTheme.ListColumn("数组", 240, 2000, FillRemaining: true));
        _numberArraysList.MultiSelect = false;
        _numberArraysList.DoubleClick += (_, _) => EditSelectedNumberArray();
        panel.Controls.Add(_numberArraysList, 0, 0);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = UiTheme.SurfaceRaised,
            Margin = new Padding(8, 0, 0, 0)
        };
        buttons.Resize += (_, _) => LayoutUnitActionButtons(buttons);
        var add = CreateUnitActionButton("添加", UiTheme.Field, UiTheme.Text, bottomGap: true);
        add.Click += (_, _) => AddNumberArray();
        var edit = CreateUnitActionButton("编辑", UiTheme.Field, UiTheme.Text, bottomGap: true);
        edit.Click += (_, _) => EditSelectedNumberArray();
        var delete = CreateUnitActionButton("删除", UiTheme.Field, UiTheme.Danger, bottomGap: false);
        delete.Click += (_, _) => DeleteSelectedNumberArray();
        buttons.Controls.Add(add);
        buttons.Controls.Add(edit);
        buttons.Controls.Add(delete);
        panel.Controls.Add(buttons, 1, 0);
        return panel;
    }

    private void RefreshNumberArraysList(int selectIndex = -1)
    {
        _numberArraysList.BeginUpdate();
        _numberArraysList.Items.Clear();
        foreach (var array in _numberArrays)
        {
            var values = string.Join(", ", array.Numbers);
            _numberArraysList.Items.Add(new ListViewItem([array.Name, values])
            {
                ToolTipText = values
            });
        }
        _numberArraysList.EndUpdate();
        if (selectIndex >= 0 && selectIndex < _numberArraysList.Items.Count)
        {
            _numberArraysList.Items[selectIndex].Selected = true;
        }
    }

    private void AddNumberArray()
    {
        if (_editing.Module is null) return;
        using var editor = new ModuleNumberArrayEditorForm(null, _numberArrays.Select(array => array.Name), _resolveProfile().Version);
        if (editor.ShowDialog(FindForm()) != DialogResult.OK || editor.Result is null) return;
        _numberArrays.Add(editor.Result);
        RefreshNumberArraysList(_numberArrays.Count - 1);
    }

    private void EditSelectedNumberArray()
    {
        if (_editing.Module is null || _numberArraysList.SelectedIndices.Count == 0) return;
        var index = _numberArraysList.SelectedIndices[0];
        using var editor = new ModuleNumberArrayEditorForm(
            _numberArrays[index],
            _numberArrays.Where((_, i) => i != index).Select(array => array.Name), _resolveProfile().Version);
        if (editor.ShowDialog(FindForm()) != DialogResult.OK || editor.Result is null) return;
        _numberArrays[index] = editor.Result;
        RefreshNumberArraysList(index);
    }

    private void DeleteSelectedNumberArray()
    {
        if (_editing.Module is null || _numberArraysList.SelectedIndices.Count == 0) return;
        _numberArrays.RemoveAt(_numberArraysList.SelectedIndices[0]);
        RefreshNumberArraysList();
    }

    private Control BuildUnitsPanel()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.SurfaceRaised,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        UiTheme.ConfigureListViewColumns(
            _unitsList,
            Font,
            "module-units",
            new UiTheme.ListColumn("名称", 210, 420),
            new UiTheme.ListColumn("类型", 80, 240),
            new UiTheme.ListColumn("摘要", 160, 2000, FillRemaining: true));
        _unitsList.MultiSelect = false;
        _unitsList.DoubleClick += (_, _) => EditSelectedUnit();
        _unitsList.KeyDown += OnUnitsListKeyDown;

        _unitsEmptyHint.Text = "暂无动态单位 / 数量\n点击右侧「添加」创建";
        _unitsEmptyHint.Dock = DockStyle.Fill;
        _unitsEmptyHint.TextAlign = ContentAlignment.MiddleCenter;
        _unitsEmptyHint.ForeColor = UiTheme.Muted;
        _unitsEmptyHint.BackColor = UiTheme.Surface;
        _unitsEmptyHint.Visible = false;

        // 列表与空状态提示叠放在同一宿主里, 列表为空时显示提示。
        var listHost = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Margin = new Padding(0) };
        listHost.Controls.Add(_unitsEmptyHint);
        listHost.Controls.Add(_unitsList);
        _unitsEmptyHint.BringToFront();
        panel.Controls.Add(listHost, 0, 0);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = UiTheme.SurfaceRaised,
            Margin = new Padding(8, 0, 0, 0),
            Padding = new Padding(0)
        };
        buttons.Resize += (_, _) => LayoutUnitActionButtons(buttons);

        var addButton = CreateUnitActionButton("添加", UiTheme.Field, UiTheme.Text, bottomGap: true);
        addButton.Click += (_, _) => AddUnit();

        var editButton = CreateUnitActionButton("编辑", UiTheme.Field, UiTheme.Text, bottomGap: true);
        editButton.Click += (_, _) => EditSelectedUnit();

        var deleteButton = CreateUnitActionButton("删除", UiTheme.Field, UiTheme.Danger, bottomGap: false);
        deleteButton.Click += (_, _) => DeleteSelectedUnit();

        buttons.Controls.Add(addButton);
        buttons.Controls.Add(editButton);
        buttons.Controls.Add(deleteButton);
        panel.Controls.Add(buttons, 1, 0);

        return CreateEditorCardPage("动态数值", panel);
    }

    private void AddUnit()
    {
        using var editor = new UnitEditorForm(
            GetAuraFields(),
            GetNameplateAuraFields(),
            GetThresholdFields(),
            GetThresholdFields(),
            CollectTakenNames(),
            null,
            null,
            null,
            hasNameplateImprovedGarrote: _fieldCatalog.HasNameplateImprovedGarrote(
                ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)),
            hasNameplateThreat: _fieldCatalog.HasNameplateThreat(
                ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)),
            hasNameplateCastSpell: _fieldCatalog.HasNameplateCastSpell(
                ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)),
            numberArrayNames: _numberArrays.Select(array => array.Name).ToArray(),
            hasNameplateCastCountdown: _fieldCatalog.HasNameplateCastCountdown(
                ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)),
            groupDispelFields: GetGroupDispelFields(),
            hasNameplateTarget: _fieldCatalog.HasNameplateTarget(
                ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)));
        if (editor.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        if (editor.ResultUnit is { } unit)
        {
            _units.Add(unit);
        }
        else if (editor.ResultCount is { } count)
        {
            _counts.Add(count);
        }
        else if (editor.ResultEnemyCount is { } enemyCount)
        {
            _enemyCounts.Add(enemyCount);
        }
        else if (editor.ResultAverageHealth is { } averageHealth)
        {
            _averageHealthFields.Add(averageHealth);
        }

        RefreshUnitsList();
        RefreshUnitDependentUi();
        RefreshAdjustmentFieldColumn();
    }

    private void EditSelectedUnit()
    {
        var (kind, index) = GetSelectedUnitRef();
        if (kind == UnitRowKind.None)
        {
            return;
        }

        var existingUnit = kind == UnitRowKind.Unit ? _units[index] : null;
        var existingCount = kind == UnitRowKind.Count ? _counts[index] : null;
        var existingEnemyCount = kind == UnitRowKind.EnemyCount ? _enemyCounts[index] : null;
        var existingAverageHealth = kind == UnitRowKind.AverageHealth ? _averageHealthFields[index] : null;
        var ownName = existingUnit?.Name ?? existingCount?.Name ?? existingEnemyCount?.Name ?? existingAverageHealth?.Name;
        var ownValueName = existingUnit?.ValueName;

        using var editor = new UnitEditorForm(
            GetAuraFields(),
            GetNameplateAuraFields(),
            GetThresholdFields(),
            GetThresholdFields(),
            CollectTakenNames(ownName, ownValueName),
            existingUnit,
            existingCount,
            existingEnemyCount,
            existingAverageHealth,
            _fieldCatalog.HasNameplateImprovedGarrote(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)),
            _fieldCatalog.HasNameplateThreat(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)),
            _fieldCatalog.HasNameplateCastSpell(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)),
            _numberArrays.Select(array => array.Name).ToArray(),
            _fieldCatalog.HasNameplateCastCountdown(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)),
            GetGroupDispelFields(),
            _fieldCatalog.HasNameplateTarget(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)));
        if (editor.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        // 类别可能在编辑中改变(单位↔数量↔敌人数量), 先移除原项再按结果加入。
        RemoveUnitRow(kind, index);

        if (existingUnit is not null && editor.ResultUnit is { } renamedUnit && ownName != renamedUnit.Name)
            foreach (var row in AdjustmentRows())
                if (!row.IsNewRow && IsTeammateAdjustmentRow(row) && CellText(row, "Target") == $"unit:{ownName}")
                    row.Cells["Target"].Value = $"unit:{renamedUnit.Name}";

        if (editor.ResultUnit is { } unit)
        {
            _units.Add(unit);
        }
        else if (editor.ResultCount is { } count)
        {
            _counts.Add(count);
        }
        else if (editor.ResultEnemyCount is { } enemyCount)
        {
            _enemyCounts.Add(enemyCount);
        }
        else if (editor.ResultAverageHealth is { } averageHealth)
        {
            _averageHealthFields.Add(averageHealth);
        }

        RefreshUnitsList();
        RefreshUnitDependentUi();
        RefreshAdjustmentFieldColumn();
    }

    private void DeleteSelectedUnit()
    {
        var (kind, index) = GetSelectedUnitRef();
        if (kind == UnitRowKind.None)
        {
            return;
        }

        RemoveUnitRow(kind, index);

        RefreshUnitsList();
        RefreshUnitDependentUi();
        RefreshAdjustmentFieldColumn();
    }

    private void RemoveUnitRow(UnitRowKind kind, int index)
    {
        switch (kind)
        {
            case UnitRowKind.Unit:
                _units.RemoveAt(index);
                break;
            case UnitRowKind.Count:
                _counts.RemoveAt(index);
                break;
            case UnitRowKind.EnemyCount:
                _enemyCounts.RemoveAt(index);
                break;
            case UnitRowKind.AverageHealth:
                _averageHealthFields.RemoveAt(index);
                break;
        }
    }

    // ListView 行顺序: 队友单位、队友数量、敌人数量、平均血量。把选中行映射回对应列表索引。
    private (UnitRowKind Kind, int Index) GetSelectedUnitRef()
    {
        if (_unitsList.SelectedIndices.Count == 0)
        {
            return (UnitRowKind.None, -1);
        }

        var row = _unitsList.SelectedIndices[0];
        if (row < _units.Count)
        {
            return (UnitRowKind.Unit, row);
        }

        var countIndex = row - _units.Count;
        if (countIndex < _counts.Count)
        {
            return (UnitRowKind.Count, countIndex);
        }

        var enemyIndex = countIndex - _counts.Count;
        if (enemyIndex < _enemyCounts.Count)
        {
            return (UnitRowKind.EnemyCount, enemyIndex);
        }

        var averageIndex = enemyIndex - _enemyCounts.Count;
        return averageIndex < _averageHealthFields.Count
            ? (UnitRowKind.AverageHealth, averageIndex)
            : (UnitRowKind.None, -1);
    }

    private void RefreshUnitsList()
    {
        var availableAuraIds = GetAuraFields()
            .SelectMany(field => field.Name.Split('.', StringSplitOptions.RemoveEmptyEntries))
            .Where(part => long.TryParse(part, out _))
            .Select(long.Parse)
            .ToHashSet();
        _unitsList.BeginUpdate();
        _unitsList.Items.Clear();
        foreach (var unit in _units)
        {
            var name = string.IsNullOrWhiteSpace(unit.ValueName) ? unit.Name : $"{unit.Name} / {unit.ValueName}";
            var summary = UnitSummary.Describe(unit, ResolveGroupAuraName);
            var item = new ListViewItem([name, "队友单位", summary]) { ToolTipText = $"{name}\n{summary}" };
            var referencedAuraIds = (unit.FilterGroups ?? [])
                .SelectMany(group => group.Conditions ?? [])
                .Where(condition => condition.Field == CountConditionFieldKind.Aura)
                .Select(condition => condition.AuraSpellId.GetValueOrDefault())
                .Concat(unit.TargetAuraSpellId is { } targetAuraId ? [targetAuraId] : [])
                .Where(id => id > 0)
                .Distinct();
            var missing = referencedAuraIds.Where(id => !availableAuraIds.Contains(id)).ToArray();
            if (missing.Length > 0)
            {
                item.BackColor = UiTheme.DangerSoft;
                item.ForeColor = UiTheme.Danger;
                item.ToolTipText += $"\n队伍不存在 spellId 为 {string.Join("、", missing)} 的光环";
            }
            _unitsList.Items.Add(item);
        }

        foreach (var count in _counts)
        {
            var summary = UnitSummary.Describe(count, ResolveGroupAuraName);
            var item = new ListViewItem([count.Name, "队友数量", summary]) { ToolTipText = $"{count.Name}\n{summary}" };
            var referencedAuraIds = count.FilterGroups
                .SelectMany(group => group.Conditions)
                .Where(condition => condition.Field == CountConditionFieldKind.Aura)
                .Select(condition => condition.AuraSpellId.GetValueOrDefault())
                .Where(id => id > 0)
                .Distinct();
            var missing = referencedAuraIds.Where(id => !availableAuraIds.Contains(id)).ToArray();
            if (missing.Length > 0)
            {
                item.BackColor = UiTheme.DangerSoft;
                item.ForeColor = UiTheme.Danger;
                item.ToolTipText += $"\n队伍不存在 spellId 为 {string.Join("、", missing)} 的光环";
            }
            _unitsList.Items.Add(item);
        }

        var availableNameplateAuraIds = GetNameplateAuraFields()
            .SelectMany(field => field.Name.Split('.', StringSplitOptions.RemoveEmptyEntries))
            .Where(part => long.TryParse(part, out _))
            .Select(long.Parse)
            .ToHashSet();
        foreach (var count in _enemyCounts)
        {
            var summary = UnitSummary.Describe(count, ResolveNameplateAuraName);
            var item = new ListViewItem([count.Name, "敌人数量", summary]) { ToolTipText = $"{count.Name}\n{summary}" };
            var referencedAuraIds = count.FilterGroups
                .SelectMany(group => group.Conditions)
                .Where(condition => condition.Field == CountConditionFieldKind.Aura)
                .Select(condition => condition.AuraSpellId.GetValueOrDefault())
                .Where(id => id > 0)
                .Distinct();
            var missing = referencedAuraIds.Where(id => !availableNameplateAuraIds.Contains(id)).ToArray();
            if (missing.Length > 0)
            {
                item.BackColor = UiTheme.DangerSoft;
                item.ForeColor = UiTheme.Danger;
                item.ToolTipText += $"\n姓名板不存在 spellId 为 {string.Join("、", missing)} 的光环";
            }

            _unitsList.Items.Add(item);
        }

        foreach (var field in _averageHealthFields)
        {
            var enemyTarget = field.Target == AverageHealthTargetKind.Enemies;
            var summary = UnitSummary.Describe(
                field,
                enemyTarget ? ResolveNameplateAuraName : ResolveGroupAuraName);
            var item = new ListViewItem([field.Name, "平均血量", summary])
            {
                ToolTipText = $"{field.Name}\n{summary}"
            };
            var availableIds = enemyTarget ? availableNameplateAuraIds : availableAuraIds;
            var referencedAuraIds = (field.FilterGroups ?? [])
                .SelectMany(group => group.Conditions ?? [])
                .Where(condition => condition.Field == CountConditionFieldKind.Aura)
                .Select(condition => condition.AuraSpellId.GetValueOrDefault())
                .Where(id => id > 0)
                .Distinct();
            var missing = referencedAuraIds.Where(id => !availableIds.Contains(id)).ToArray();
            if (missing.Length > 0)
            {
                item.BackColor = UiTheme.DangerSoft;
                item.ForeColor = UiTheme.Danger;
                item.ToolTipText += $"\n{(enemyTarget ? "姓名板" : "队伍")}不存在 spellId 为 {string.Join("、", missing)} 的光环";
            }

            _unitsList.Items.Add(item);
        }

        var stages = GetEditorStages();
        var filters = GetDynamicFilters(GetEditorComputationModule()).ToList();
        for (var index = 0; index < filters.Count && index < _unitsList.Items.Count; index++)
        {
            if (stages.FilterError(filters[index].Groups) is not { } stageError) continue;
            var item = _unitsList.Items[index];
            item.BackColor = UiTheme.DangerSoft;
            item.ForeColor = UiTheme.Danger;
            item.ToolTipText += $"\n{stageError}";
        }
        _unitsList.EndUpdate();
        _unitsEmptyHint.Visible = _unitsList.Items.Count == 0;
    }

    // 单位/数量增删改后, 刷新各规则行"目标"下拉以反映最新的动态单位名。
    private void RefreshUnitDependentUi()
    {
        foreach (DataGridViewRow row in _rulesGrid.Rows)
        {
            if (!row.IsNewRow)
            {
                UpdateUnitCellItems(row);
            }
        }

        // 动态单位名、生命值名和数量名都会参与条件字段校验。
        InvalidateConditionFieldValidation();
    }

    private IReadOnlyList<string> GetGroupDispelFields()
        => _fieldCatalog.GetGroupFields(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox))
            .Where(field => GroupDispelCatalog.Entries.Any(entry => entry.FieldName == field.Name))
            .Select(field => field.Name).ToArray();

    private ConditionFieldType GetUnitValueType(ModuleUnit unit)
        => unit.TargetField == UnitTargetFieldKind.Aura
            ? GetAuraFields().FirstOrDefault(field => field.Name == SpellFieldKey.AuraMember(unit.TargetAuraSpellId ?? 0))?.Type
                ?? ConditionFieldType.Number
            : ConditionFieldType.Int;

    private IReadOnlyList<ConditionField> GetAuraFields()
    {
        return _fieldCatalog
            .GetGroupFields(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox))
            .Where(field => SpellFieldKey.TryParseAuraMember(field.Name, out _, out _))
            .ToList();
    }

    private IReadOnlyList<ConditionField> GetNameplateAuraFields()
        => _fieldCatalog.GetNameplateAuraFields(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox));

    private string? ResolveNameplateAuraName(long spellId)
    {
        foreach (var field in GetNameplateAuraFields())
        {
            if (field.Name.Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Any(part => long.TryParse(part, out var id) && id == spellId))
            {
                return field.DisplayName.Split(" / ", 2, StringSplitOptions.TrimEntries)[0];
            }
        }

        return null;
    }

    private string? ResolveGroupAuraName(long spellId)
    {
        foreach (var field in GetAuraFields())
        {
            if (field.Name.Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Any(part => long.TryParse(part, out var id) && id == spellId))
            {
                return field.DisplayName.Split(" / ", 2, StringSplitOptions.TrimEntries)[0];
            }
        }

        return null;
    }

    private IReadOnlyList<string> GetThresholdFields()
    {
        // 三类计算字段可互相引用；布尔自定义作为数值阈值时按 true=1 / false=0。
        var stages = GetEditorStages();
        return BuildAdjustmentFields()
            .Where(field => stages.IsAvailable(field.Name, ModuleComputationStage.DynamicValue))
            .Where(field => (field.Type is ConditionFieldType.Int or ConditionFieldType.Number
                    || field.Type == ConditionFieldType.Bool && field.Category == ConditionFieldCategory.Custom)
                && field.Category is ConditionFieldCategory.State or ConditionFieldCategory.DynamicUnit
                    or ConditionFieldCategory.DynamicValue or ConditionFieldCategory.Builtin or ConditionFieldCategory.Custom)
            .Select(field => field.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList();
    }

    // 名称查重集合: 其它单位/数量(含生命值名) + 当前职业/专精的状态字段与 group 字段; 排除正在编辑项自身的名称。
    private IReadOnlyCollection<string> CollectTakenNames(params string?[] ownNames)
    {
        var classId = ReadMatchCombo(_classBox);
        var specId = ReadMatchCombo(_specBox);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var unit in _units)
        {
            taken.Add(unit.Name);
            if (!string.IsNullOrWhiteSpace(unit.ValueName))
            {
                taken.Add(unit.ValueName);
            }
        }

        foreach (var count in _counts)
        {
            taken.Add(count.Name);
        }

        foreach (var count in _enemyCounts)
        {
            taken.Add(count.Name);
        }

        foreach (var field in _averageHealthFields)
        {
            taken.Add(field.Name);
        }

        foreach (var field in _fieldCatalog.GetFields(classId, specId))
        {
            taken.Add(field.Name);
        }

        foreach (var field in _fieldCatalog.GetGroupFields(classId, specId))
        {
            taken.Add(field.Name);
        }

        taken.UnionWith(GetAdjustmentTargetFields());

        foreach (var ownName in ownNames)
        {
            if (!string.IsNullOrEmpty(ownName))
            {
                taken.Remove(ownName);
            }
        }

        return taken;
    }

    private void OnUnitsListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            EditSelectedUnit();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Delete)
        {
            DeleteSelectedUnit();
            e.Handled = true;
        }
    }

    private enum UnitRowKind
    {
        None,
        Unit,
        Count,
        EnemyCount,
        AverageHealth
    }

    private static Button CreateUnitActionButton(string text, Color backColor, Color foreColor, bool bottomGap)
    {
        var button = UiTheme.CreateButton(text, backColor, foreColor);
        button.AutoSize = false;
        button.Height = ModuleFooterButtonHeight;
        button.Margin = new Padding(0, 0, 0, bottomGap ? 8 : 0);
        button.Padding = new Padding(0);
        button.TextAlign = ContentAlignment.MiddleCenter;
        return button;
    }

    private static void LayoutUnitActionButtons(FlowLayoutPanel panel)
    {
        var width = Math.Max(0, panel.ClientSize.Width);
        foreach (Control control in panel.Controls)
        {
            if (control is Button button)
            {
                button.Width = width;
            }
        }
    }
}
