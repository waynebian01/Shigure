using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Core;

public sealed partial class ModuleEditorControl
{
    private Control BuildAdjustmentsPanel()
        => CreateEditorCardPage("初次调整", BuildAdjustmentsGrid());

    private Control BuildAdjustmentsGrid(bool postAdjustment = false)
    {
        var grid = postAdjustment ? _postAdjustmentsGrid : _adjustmentsGrid;
        var fieldColumn = new DataGridViewTextBoxColumn();
        var typeColumn = new DataGridViewComboBoxColumn();
        UiTheme.StyleDataGridView(grid);
        grid.AllowUserToAddRows = true;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeColumns = true;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;

        grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Enabled",
            HeaderText = "启用",
            Width = 68,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        });

        fieldColumn.Name = "Field";
        fieldColumn.HeaderText = "字段";
        fieldColumn.ReadOnly = true;
        fieldColumn.Width = 260;
        fieldColumn.MinimumWidth = 200;
        fieldColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        grid.Columns.Add(fieldColumn);

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Value",
            HeaderText = "调整",
            CellTemplate = new AdjustmentValueCell(),
            Width = 110,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Condition",
            HeaderText = "条件 (点击编辑)",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            ReadOnly = true
        });
        AddDeleteColumn(grid);

        // 新列加在集合末尾以保留 Rows.Add 的位置参数(启用/字段/调整/条件), 再用 DisplayIndex 排序。
        typeColumn.Name = "Type";
        typeColumn.HeaderText = "类型";
        typeColumn.Width = 140;
        typeColumn.MinimumWidth = 100;
        typeColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        typeColumn.FlatStyle = FlatStyle.Flat;
        typeColumn.DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton;
        typeColumn.ReadOnly = true;
        foreach (var option in postAdjustment ? PostAdjustmentTypeOptions : AdjustmentTypeOptions)
        {
            typeColumn.Items.Add(option.Text);
        }
        grid.Columns.Add(typeColumn);
        typeColumn.DisplayIndex = 1;
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Operation",
            HeaderText = "调整方式",
            Width = 110,
            ReadOnly = true,
            DefaultCellStyle = new DataGridViewCellStyle { NullValue = "+" },
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        });
        grid.Columns["Operation"]!.DisplayIndex = 3;
        // 继续保留前四列的集合索引，目标只改变显示位置。
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Target",
            HeaderText = "目标",
            Width = 160,
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        });
        grid.Columns["Target"]!.DisplayIndex = 2;

        grid.CellClick += OnAdjustmentsGridCellClick;
        grid.CellFormatting += OnAdjustmentsGridCellFormatting;
        grid.CellPainting += OnAdjustmentsGridCellPainting;
        grid.CellValueChanged += OnAdjustmentsGridCellValueChanged;
        grid.CellEndEdit += (_, _) => RefreshAdjustmentFieldColumn();
        grid.DefaultValuesNeeded += (_, e) =>
        {
            e.Row.Cells["Enabled"].Value = true;
            e.Row.Cells["Operation"].Value = "+";
            e.Row.Cells["Value"].Value = "0";
        };
        grid.DataError += (_, e) => e.ThrowException = false;
        grid.EditingControlShowing += OnAdjustmentsGridEditingControlShowing;
        grid.KeyDown += OnAdjustmentsGridKeyDown;
        grid.CellBeginEdit += (_, _) => CloseAdjustmentComboDropDown();
        grid.Disposed += (_, _) => CloseAdjustmentComboDropDown();
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell)
            {
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        RefreshAdjustmentFieldColumn();
        UiTheme.CacheDataGridViewColumnWidths(grid, postAdjustment ? "module-post-adjustments" : "module-adjustments");
        return grid;
    }

    private Control BuildFormulaAdjustmentsGrid()
    {
        UiTheme.StyleDataGridView(_formulaAdjustmentsGrid);
        _formulaAdjustmentsGrid.AllowUserToAddRows = true;
        _formulaAdjustmentsGrid.AllowUserToDeleteRows = false;
        _formulaAdjustmentsGrid.AllowUserToResizeColumns = true;
        _formulaAdjustmentsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;

        _formulaAdjustmentsGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Enabled",
            HeaderText = "启用",
            Width = 68,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        });

        _formulaAdjustmentsGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Field",
            HeaderText = "数值名称",
            Width = 180,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        });

        _formulaAdjustmentsGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Formula",
            HeaderText = "公式 (点击编辑)",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            ReadOnly = true
        });
        AddDeleteColumn(_formulaAdjustmentsGrid);
        _formulaAdjustmentsGrid.CellClick += OnFormulaAdjustmentsGridCellClick;
        _formulaAdjustmentsGrid.CellPainting += OnFormulaAdjustmentsGridCellPainting;
        _formulaAdjustmentsGrid.CellEndEdit += OnFormulaAdjustmentsGridCellEndEdit;
        _formulaAdjustmentsGrid.DataError += (_, e) => e.ThrowException = false;
        _formulaAdjustmentsGrid.UserDeletedRow += (_, _) => RefreshAdjustmentFieldColumn();
        _formulaAdjustmentsGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_formulaAdjustmentsGrid.IsCurrentCellDirty
                && _formulaAdjustmentsGrid.CurrentCell is DataGridViewCheckBoxCell)
            {
                _formulaAdjustmentsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        RefreshAdjustmentFieldColumn();
        UiTheme.CacheDataGridViewColumnWidths(_formulaAdjustmentsGrid, "module-formula-adjustments");
        return _formulaAdjustmentsGrid;
    }

    private void RefreshAdjustmentFieldColumn()
    {
        foreach (var row in AdjustmentRows())
        {
            if (!row.IsNewRow)
            {
                // 字段集合可能因职业/专精/动态单位变化, 按该行"类型"重新校验现值。
                RebuildAdjustmentFieldCell(row, row.Cells["Field"].Value?.ToString(), keepCustom: true);
            }
        }

        // 动态数值也是可用于条件的字段；新增、改名或删除后立即刷新规则行的缺失字段提示。
        InvalidateConditionFieldValidation();
        RefreshAdjustmentValidation();
        RefreshUnitsList();
    }

    private void RefreshAdjustmentValidation()
    {
        var structuredFields = BuildStructuredFieldSet();
        var stages = GetEditorStages();
        foreach (var row in AdjustmentRows().Concat(_customConditionsGrid.Rows.Cast<DataGridViewRow>()))
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var messages = new List<string>();
            if (IsTeammateAdjustmentRow(row))
            {
                ValidateTeammateAdjustmentRow(row, messages);
            }
            else AddMissingStructuredField(CellText(row, "Field"), "调整目标", structuredFields, messages);
            AddMissingConditionReferences(CellText(row, "Condition"), structuredFields, messages);
            if (stages.AdjustmentError(ReadComputationRow(row)) is { } stageError) messages.Add(stageError);
            ApplyAdjustmentValidationStyle(row, messages);
        }

        foreach (DataGridViewRow row in _formulaAdjustmentsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var messages = new List<string>();
            foreach (Match match in Regex.Matches(
                         FormulaEvaluator.NormalizeExpression(CellText(row, "Formula")),
                         @"\b(?:auras|aura|spells|spell)\.[_$\p{L}\p{N}.]+",
                         RegexOptions.IgnoreCase))
            {
                AddMissingStructuredField(match.Value, "公式字段", structuredFields, messages);
            }
            if (stages.AdjustmentError(ReadComputationRow(row)) is { } stageError) messages.Add(stageError);
            ApplyAdjustmentValidationStyle(row, messages);
        }
    }

    private void ValidateTeammateAdjustmentRow(DataGridViewRow row, ICollection<string> messages)
    {
        var target = CellText(row, "Target");
        if (!GetTeammateTargetOptions(IsPostAdjustmentRow(row)).Any(option => string.Equals(option.Value?.ToString(), target, StringComparison.Ordinal)))
            AddUnique(messages, string.IsNullOrWhiteSpace(target) ? "请选择队友目标" : $"队友目标不存在：{FormatTeammateTarget(target)}");
        var field = CellText(row, "Field");
        if (!GetTeammateAdjustmentFields().Any(candidate => candidate.Name == field))
            AddUnique(messages, string.IsNullOrWhiteSpace(field) ? "请选择队伍字段" : $"队伍字段未配置：{field}");
    }

    private HashSet<string> BuildStructuredFieldSet()
    {
        var classId = ReadMatchCombo(_classBox);
        var specId = ReadMatchCombo(_specBox);
        var fields = new HashSet<string>(
            _fieldCatalog.GetFields(classId, specId)
                .Where(field => field.Category is ConditionFieldCategory.Aura or ConditionFieldCategory.Spell)
                .Select(field => NormalizeConditionFieldName(field.Name)),
            StringComparer.Ordinal);
        fields.UnionWith(_fieldCatalog.GetAuraAliasFieldNames(classId, specId, groupOnly: false));
        var groupFields = _fieldCatalog.GetGroupFields(classId, specId)
            .Where(field => SpellFieldKey.TryParseAuraMember(field.Name, out _, out _))
            .Select(field => field.Name)
            .ToList();
        groupFields.AddRange(_fieldCatalog.GetAuraAliasFieldNames(classId, specId, groupOnly: true));
        fields.UnionWith(groupFields);
        foreach (var unit in _units.Where(unit => !string.IsNullOrWhiteSpace(unit.Name)))
        {
            fields.UnionWith(groupFields.Select(field => $"{unit.Name}.{field}"));
        }
        return fields;
    }

    private void AddMissingConditionReferences(
        string expression,
        IReadOnlySet<string> structuredFields,
        ICollection<string> messages)
    {
        var availableSpellIds = _currentClassConditionSpells.Select(spell => spell.SpellId).ToHashSet();
        foreach (var term in ConditionExpression.Parse(expression))
        {
            if (term.NamedArray && !_numberArrays.Any(array => string.Equals(array.Name, term.Value, StringComparison.Ordinal)))
            {
                AddUnique(messages, $"数组“{term.Value}”不存在");
                continue;
            }
            if (SpellIdConditionFields.Contains(term.Field))
            {
                if (ConditionExpression.IsInOperator(term.Op)) continue;
                if (!long.TryParse(term.Value.Trim(), out var spellId)
                    || spellId <= 0
                    || !availableSpellIds.Contains(spellId))
                {
                    AddUnique(messages, $"{term.Field}不存在 spellId 为 {term.Value.Trim()} 的法术");
                }
                continue;
            }

            if (ItemIdConditionFields.Contains(term.Field))
            {
                if (!long.TryParse(term.Value.Trim(), out var itemId)
                    || itemId <= 0
                    || !_currentClassConditionItems.Any(item => item.ItemId == itemId))
                {
                    AddUnique(messages, $"{term.Field}不存在 itemId 为 {term.Value.Trim()} 的物品");
                }
                continue;
            }

            foreach (var reference in ConditionCalculation.References(term))
                AddMissingStructuredField(reference, "条件字段", structuredFields, messages);
        }
    }

    private static void AddMissingStructuredField(
        string field,
        string source,
        IReadOnlySet<string> available,
        ICollection<string> messages)
    {
        var normalized = NormalizeConditionFieldName(field);
        var isStructured = normalized.StartsWith("auras.", StringComparison.Ordinal)
            || normalized.StartsWith("spells.", StringComparison.Ordinal)
            || normalized.Contains(".auras.", StringComparison.Ordinal);
        if (!isStructured || available.Contains(normalized))
        {
            return;
        }

        var spellId = normalized.Split('.', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(part => long.TryParse(part, out var id) && id > 0);
        AddUnique(messages, spellId is null
            ? $"{source}不存在：{field}"
            : $"{source}不存在 spellId 为 {spellId} 的字段：{field}");
    }

    private static void AddUnique(ICollection<string> values, string value)
    {
        if (!values.Contains(value))
        {
            values.Add(value);
        }
    }

    private static void ApplyAdjustmentValidationStyle(DataGridViewRow row, IReadOnlyCollection<string> messages)
    {
        var text = string.Join('\n', messages);
        row.ErrorText = text;
        row.DefaultCellStyle.BackColor = messages.Count == 0 ? Color.Empty : UiTheme.DangerSoft;
        row.DefaultCellStyle.ForeColor = messages.Count == 0 ? Color.Empty : UiTheme.Danger;
        row.DefaultCellStyle.SelectionBackColor = messages.Count == 0 ? Color.Empty : UiTheme.Danger;
        row.DefaultCellStyle.SelectionForeColor = messages.Count == 0 ? Color.Empty : UiTheme.Background;
        foreach (DataGridViewCell cell in row.Cells)
        {
            cell.ToolTipText = text;
        }
    }

    // 按该行选中的"类型"重建字段选项；自建行使用可编辑文本单元格。
    // desiredValue 为 null 时取单元格现值; 命中过滤后选项则保留, 否则: keepCustom 时补录为自定义项(载入旧数据), 反之清空(用户切换类型)。
    private void RebuildAdjustmentFieldCell(DataGridViewRow row, string? desiredValue, bool keepCustom)
    {
        if (row.IsNewRow)
        {
            return;
        }

        var cell = row.Cells["Field"];
        row.Cells["Target"].ReadOnly = true;
        cell.ReadOnly = !IsCustomAdjustmentRow(row);
        if (IsCustomAdjustmentRow(row))
        {
            row.Cells["Operation"].Value = "=";
        }
        desiredValue ??= cell.Value?.ToString();
        var category = ReadAdjustmentType(row);
        var stages = GetEditorStages();
        var isAvailable = !string.IsNullOrEmpty(desiredValue)
            && BuildAdjustmentFields().Any(field =>
                stages.IsAvailable(field.Name, GetAdjustmentStage(row.DataGridView!)) && (category is null ? field.Category != ConditionFieldCategory.DynamicTeammate : field.Category == category)
                && string.Equals(field.Name, desiredValue, StringComparison.Ordinal));
        if (string.IsNullOrEmpty(desiredValue) || isAvailable || keepCustom)
        {
            cell.Value = desiredValue ?? string.Empty;
        }
        else
        {
            cell.Value = string.Empty;
        }
        NormalizePostBooleanTarget(row);
    }

    private static bool IsCustomAdjustmentRow(DataGridViewRow? row)
        => row?.DataGridView?.Name == "CustomConditions";

    private static bool IsTeammateAdjustmentRow(DataGridViewRow? row)
        => row is not null && !IsCustomAdjustmentRow(row) && CellText(row, "Type") == "动态队友";

    private IReadOnlyList<ConditionField> GetTeammateAdjustmentFields()
        => _fieldCatalog.GetGroupFields(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox), includeDerived: false)
            .Where(field => field.Type is ConditionFieldType.Int or ConditionFieldType.Number or ConditionFieldType.Bool).ToArray();

    private List<UiDropDownOption> GetTeammateTargetOptions(bool includeDynamicUnits = false)
        => Enumerable.Range(1, GroupStateLayout.SlotCount)
            .Select(slot => new UiDropDownOption($"slot:{slot}", slot.ToString(CultureInfo.InvariantCulture)))
            .Concat(new[] { "施法目标", "队伍类型" }.Select(field => new UiDropDownOption($"state:{field}", field)))
            .Concat(includeDynamicUnits ? _units.Where(unit => !string.IsNullOrWhiteSpace(unit.Name))
                .Select(unit => new UiDropDownOption($"unit:{unit.Name}", unit.Name)) : [])
            .ToList();

    private static string FormatTeammateTarget(string value)
        => value.StartsWith("slot:", StringComparison.Ordinal) || value.StartsWith("unit:", StringComparison.Ordinal)
            ? value[5..] : value.StartsWith("state:", StringComparison.Ordinal) ? value[6..] : value;

    private static string ReadAdjustmentOperation(DataGridViewRow row)
        => IsCustomAdjustmentRow(row) ? "="
            : string.IsNullOrWhiteSpace(CellText(row, "Operation")) ? "+" : CellText(row, "Operation");

    private static bool CanSelectAdjustmentBoolean(DataGridViewRow? row)
        => row is not null && ReadAdjustmentOperation(row) == "=";

    private static bool IsNumericCustomValue(string value)
        => !string.Equals(value.Trim(), ModuleValueAdjustment.ConditionBooleanValue, StringComparison.Ordinal);

    internal static bool TryParseCustomAssignment(string value, out bool isNumeric)
    {
        isNumeric = IsNumericCustomValue(value);
        return !isNumeric || int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
    }

    private IEnumerable<ConditionField> GetCustomAdjustmentFields()
    {
        foreach (var group in _customConditionsGrid.Rows.Cast<DataGridViewRow>()
                     .Where(row => !row.IsNewRow && !string.IsNullOrWhiteSpace(CellText(row, "Field")))
                     .GroupBy(row => CellText(row, "Field"), StringComparer.Ordinal))
        {
            var row = group.FirstOrDefault(item => CellBool(item, "Enabled", defaultValue: true)) ?? group.First();
            var name = CellText(row, "Field");
            yield return new ConditionField(name, name,
                IsNumericCustomValue(CellText(row, "Value")) ? ConditionFieldType.Int : ConditionFieldType.Bool,
                ConditionFieldCategory.Custom,
                CustomAssignsOne: group.Any(item => CellBool(item, "Enabled", defaultValue: true)
                    && int.TryParse(CellText(item, "Value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                    && value == 1));
        }
    }

    // 载入旧数据时: 由字段名推断类别, 写入"类型"单元格并重建字段选项(保留原值)。
    private void ApplyAdjustmentRowType(DataGridViewRow row, string field)
    {
        _suppressAdjustmentTypeChange = true;
        try
        {
            row.Cells["Type"].Value = AdjustmentTypeText(ResolveAdjustmentCategory(field));
        }
        finally
        {
            _suppressAdjustmentTypeChange = false;
        }

        RebuildAdjustmentFieldCell(row, field, keepCustom: true);
    }

    private static ConditionFieldCategory? ReadAdjustmentType(DataGridViewRow row)
    {
        var text = CellText(row, "Type");
        foreach (var option in PostAdjustmentTypeOptions)
        {
            if (string.Equals(option.Text, text, StringComparison.Ordinal))
            {
                return option.Category;
            }
        }

        // 未选类型 = 不过滤, 显示全部字段。
        return null;
    }

    private static string AdjustmentTypeText(ConditionFieldCategory category)
    {
        foreach (var option in PostAdjustmentTypeOptions)
        {
            if (option.Category == category)
            {
                return option.Text;
            }
        }

        return AdjustmentTypeOptions[0].Text;
    }

    // 优先按目录里的字段类别判定; 目录外的自定义字段按 auras./spells. 前缀兜底, 其余归为动态数值。
    private ConditionFieldCategory ResolveAdjustmentCategory(string field)
    {
        var name = field?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            return ConditionFieldCategory.State;
        }

        var match = BuildAdjustmentFields()
            .FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
        if (match is not null)
        {
            return match.Category;
        }

        if (name.StartsWith("auras.", StringComparison.OrdinalIgnoreCase))
        {
            return ConditionFieldCategory.Aura;
        }

        if (name.StartsWith("spells.", StringComparison.OrdinalIgnoreCase))
        {
            return ConditionFieldCategory.Spell;
        }

        return ConditionFieldCategory.DynamicValue;
    }

    private void OnAdjustmentsGridCellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (sender is not DataGridView grid) return;
        if (_suppressAdjustmentTypeChange || e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        // 用户切换"类型": 重建字段选项, 仅保留仍属于该类型的现值, 否则清空让其重选。
        if (grid.Columns[e.ColumnIndex].Name == "Type")
        {
            var row = grid.Rows[e.RowIndex];
            if (!IsTeammateAdjustmentRow(row)) row.Cells["Target"].Value = string.Empty;
            RebuildAdjustmentFieldCell(row, null, keepCustom: false);
            grid.InvalidateRow(e.RowIndex);
        }

        if (grid.Columns[e.ColumnIndex].Name == "Operation")
        {
            var row = grid.Rows[e.RowIndex];
            var value = CellText(row, "Value");
            if (!CanSelectAdjustmentBoolean(row)
                && (value == ModuleValueAdjustment.ConditionBooleanValue || bool.TryParse(value, out _)))
            {
                row.Cells["Value"].Value = "0";
            }
            grid.InvalidateCell(row.Cells["Value"]);
        }

        if (grid.Columns[e.ColumnIndex].Name is "Field" or "Value" or "Type")
        {
            if (grid.Columns[e.ColumnIndex].Name is "Field" or "Type") NormalizePostBooleanTarget(grid.Rows[e.RowIndex]);
            InvalidateConditionFieldValidation();
        }

        RefreshAdjustmentValidation();
    }

    private void OnAdjustmentsGridCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (sender is not DataGridView grid) return;
        if (e.RowIndex < 0
            || e.ColumnIndex < 0
            || grid.Rows[e.RowIndex].IsNewRow)
        {
            return;
        }

        var columnName = grid.Columns[e.ColumnIndex].Name;
        if (columnName == "Field")
        {
            // 调整目标只显示字段名称；单元格底层继续保存结构化 spellId 键。
            e.Value = IsTeammateAdjustmentRow(grid.Rows[e.RowIndex])
                ? GetTeammateAdjustmentFields().FirstOrDefault(field => field.Name == e.Value?.ToString())?.DisplayName
                    ?? e.Value?.ToString()
                : FormatAdjustmentFieldForDisplay(e.Value?.ToString());
            e.FormattingApplied = true;
        }
        else if (columnName == "Target")
        {
            e.Value = IsTeammateAdjustmentRow(grid.Rows[e.RowIndex])
                ? FormatTeammateTarget(e.Value?.ToString() ?? string.Empty) : string.Empty;
            e.FormattingApplied = true;
        }
        else if (columnName == "Condition")
        {
            // 动态数值条件沿用规则表的名称化显示；单元格底层仍保留 spellId 表达式供保存和运行。
            e.Value = FormatConditionExpressionForDisplay(e.Value?.ToString());
            e.FormattingApplied = true;
        }
    }

    private string FormatAdjustmentFieldForDisplay(string? field)
    {
        var source = field?.Trim() ?? string.Empty;
        var normalized = NormalizeConditionFieldName(source);
        var isSpellReference = SpellFieldKey.TryParseSpell(normalized, out var spellId, out _);
        var isAuraReference = !isSpellReference
            && (SpellFieldKey.TryParseAura(normalized, out _, out spellId, out _)
                || SpellFieldKey.TryParseAuraMember(normalized, out spellId, out _));
        if (!isSpellReference && !isAuraReference)
        {
            return source;
        }

        return ResolveConditionFieldDisplayName(normalized, spellId)
               ?? ResolveConditionSpellName(spellId, normalized)
               ?? source;
    }

    private IReadOnlyList<ConditionField> BuildAdjustmentFields()
    {
        var fields = new List<ConditionField>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in _fieldCatalog.GetFields(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)))
        {
            // 数值调整沿用整数操作数，时间字段保留当前秒数的小数部分。
            if (field.Category is ConditionFieldCategory.State or ConditionFieldCategory.Timeline
                && !EncounterTimelineStateLayout.IsAnyField(field.Name)
                && field.Type is ConditionFieldType.Int or ConditionFieldType.Number or ConditionFieldType.Bool)
            {
                // 固定槽保留原有数值调整能力；任意事件只在条件求值期间有绑定。
                AddAdjustmentField(fields, seen, field.Name,
                    field.Category == ConditionFieldCategory.Timeline ? field.Name : field.DisplayName,
                    ConditionFieldCategory.State, field.Type);
            }
            else if (field.Category == ConditionFieldCategory.Spell
                     && string.Equals(
                         field.Classification,
                         CooldownConditionClassifications.Item,
                         StringComparison.Ordinal)
                     && field.Type is ConditionFieldType.Int or ConditionFieldType.Number)
            {
                AddAdjustmentField(fields, seen, field.Name, field.DisplayName, ConditionFieldCategory.State, field.Type);
            }
            else if (field.Category is ConditionFieldCategory.Spell or ConditionFieldCategory.Aura)
            {
                AddAdjustmentField(fields, seen, field.Name, field.DisplayName, field.Category, field.Type);
            }
        }

        // 已定义的动态单位生命值和数量拥有明确类别，必须先于动态数值目标加入；
        // 否则同名目标会被 seen 抢先登记成错误类别，载入时无法正确回填“类型”。
        foreach (var unit in _units)
        {
            if (!string.IsNullOrWhiteSpace(unit.ValueName))
            {
                var fieldLabel = UnitSummary.DescribeTargetField(unit.TargetField);
                AddAdjustmentField(
                    fields,
                    seen,
                    unit.ValueName,
                    $"{unit.ValueName} ({fieldLabel})",
                    ConditionFieldCategory.DynamicUnit, GetUnitValueType(unit));
            }
        }

        foreach (var count in _counts)
        {
            if (!string.IsNullOrWhiteSpace(count.Name))
            {
                AddAdjustmentField(fields, seen, count.Name, $"人数: {count.Name}", ConditionFieldCategory.DynamicValue);
            }
        }

        foreach (var count in _enemyCounts)
        {
            if (!string.IsNullOrWhiteSpace(count.Name))
            {
                AddAdjustmentField(fields, seen, count.Name, $"敌人数: {count.Name}", ConditionFieldCategory.DynamicValue);
            }
        }

        foreach (var field in _averageHealthFields)
        {
            if (!string.IsNullOrWhiteSpace(field.Name))
            {
                AddAdjustmentField(fields, seen, field.Name, $"平均血量: {field.Name}", ConditionFieldCategory.DynamicValue);
            }
        }

        foreach (var custom in GetCustomAdjustmentFields())
        {
            AddAdjustmentField(fields, seen, custom.Name, custom.DisplayName, custom.Category, custom.Type);
        }

        // 公式结果和其它不属于状态/技能/光环/动态单位的命名目标都是动态数值。
        foreach (var fieldName in GetAdjustmentTargetFields())
        {
            AddAdjustmentField(fields, seen, fieldName, $"{fieldName} (动态数值)", ConditionFieldCategory.DynamicValue);
        }

        fields.AddRange(GetTeammateAdjustmentFields().Select(field => field with { Category = ConditionFieldCategory.DynamicTeammate }));
        return fields;
    }

    private IEnumerable<string> GetAdjustmentTargetFields()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in AdjustmentRows().Concat(_customConditionsGrid.Rows.Cast<DataGridViewRow>()))
        {
            if (row.IsNewRow || IsTeammateAdjustmentRow(row))
            {
                continue;
            }

            if (TryGetAdjustmentField(CellText(row, "Field"), null, out var field) && seen.Add(field))
            {
                yield return field;
            }
        }

        foreach (DataGridViewRow row in _formulaAdjustmentsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            if (TryGetAdjustmentField(CellText(row, "Field"), CellText(row, "Formula"), out var field) && seen.Add(field))
            {
                yield return field;
            }
        }
    }

    private static bool TryGetAdjustmentField(string? fieldText, string? formulaText, out string field)
    {
        field = fieldText?.Trim() ?? string.Empty;
        if (field.Length > 0)
        {
            return true;
        }

        return FormulaEvaluator.TrySplitAssignment(formulaText, out field, out _);
    }

    private static void AddAdjustmentField(
        List<ConditionField> fields,
        HashSet<string> seen,
        string name,
        string displayName,
        ConditionFieldCategory category,
        ConditionFieldType type = ConditionFieldType.Int)
    {
        if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
        {
            return;
        }

        fields.Add(new ConditionField(name, displayName, type, category));
    }

    private void OnAdjustmentsGridCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (sender is not DataGridView grid) return;
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        var columnName = grid.Columns[e.ColumnIndex].Name;
        if (columnName == "Type"
            || (columnName == "Target" && IsTeammateAdjustmentRow(grid.Rows[e.RowIndex]))
            || (columnName == "Value" && CanSelectAdjustmentBoolean(grid.Rows[e.RowIndex]))
            || (columnName == "Operation" && !IsCustomAdjustmentRow(grid.Rows[e.RowIndex]))
            || (columnName == "Field" && !IsCustomAdjustmentRow(grid.Rows[e.RowIndex])))
        {
            UiTheme.PaintDataGridViewComboBoxCell(grid, e);
            return;
        }

        if (columnName != "Delete")
        {
            return;
        }

        PaintGridIconCell(e, "Delete", UiTheme.Danger);
    }

    private void OnFormulaAdjustmentsGridCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        if (_formulaAdjustmentsGrid.Columns[e.ColumnIndex].Name != "Delete")
        {
            return;
        }

        PaintGridIconCell(e, "Delete", UiTheme.Danger);
    }

    private void OnAdjustmentsGridCellClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (sender is not DataGridView grid) return;
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        var columnName = grid.Columns[e.ColumnIndex].Name;
        var row = grid.Rows[e.RowIndex];
        if (columnName == "Type"
            || (columnName == "Target" && IsTeammateAdjustmentRow(row))
            || (columnName == "Operation" && !IsCustomAdjustmentRow(row))
            || (columnName == "Field" && !IsCustomAdjustmentRow(row)))
        {
            ShowAdjustmentComboDropDown(grid, e.RowIndex, e.ColumnIndex);
            return;
        }

        if (columnName == "Value" && CanSelectAdjustmentBoolean(row))
        {
            var bounds = grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, true);
            var button = UiTheme.GetDropDownButtonBounds(grid, bounds);
            if (button.Contains(grid.PointToClient(Cursor.Position)))
            {
                ShowAdjustmentComboDropDown(grid, e.RowIndex, e.ColumnIndex);
                return;
            }
        }

        CloseAdjustmentComboDropDown();
        if (IsCustomAdjustmentRow(row) && columnName is "Field" or "Value")
        {
            grid.CurrentCell = row.Cells[e.ColumnIndex];
            grid.BeginEdit(selectAll: columnName == "Value"
                && CellText(row, "Value") == ModuleValueAdjustment.ConditionBooleanValue);
            return;
        }
        if (columnName == "Delete")
        {
            if (!row.IsNewRow)
            {
                grid.Rows.RemoveAt(e.RowIndex);
                RefreshAdjustmentFieldColumn();
            }

            return;
        }

        if (columnName == "Condition")
        {
            if (IsCustomAdjustmentRow(row)) OpenCustomConditionEditor(row);
            else OpenAdjustmentConditionEditor(grid, e.RowIndex);
        }
    }

    private void OnAdjustmentsGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not DataGridView grid) return;
        var cell = grid.CurrentCell;
        if (cell is null
            || cell.OwningColumn?.Name is not ("Type" or "Field" or "Operation" or "Value" or "Target")
            || (cell.OwningColumn.Name == "Target" && !IsTeammateAdjustmentRow(cell.OwningRow))
            || (cell.OwningColumn.Name == "Field" && IsCustomAdjustmentRow(cell.OwningRow))
            || (cell.OwningColumn.Name == "Operation" && IsCustomAdjustmentRow(cell.OwningRow))
            || (cell.OwningColumn.Name == "Value" && !CanSelectAdjustmentBoolean(cell.OwningRow))
            || (cell.OwningColumn.Name == "Value" && !(e.KeyCode == Keys.F4 || (e.KeyCode == Keys.Down && e.Alt)))
            || e.KeyCode is not (Keys.Enter or Keys.Space or Keys.F4 or Keys.Down))
        {
            return;
        }

        if (e.KeyCode == Keys.Down && !e.Alt)
        {
            return;
        }

        e.Handled = true;
        e.SuppressKeyPress = true;
        ShowAdjustmentComboDropDown(grid, cell.RowIndex, cell.ColumnIndex);
    }

    private void ShowAdjustmentComboDropDown(DataGridView grid, int rowIndex, int columnIndex)
    {
        CloseAdjustmentComboDropDown();
        grid.EndEdit();
        if (rowIndex < 0 || rowIndex >= grid.Rows.Count)
        {
            return;
        }

        var row = grid.Rows[rowIndex];
        if (row.IsNewRow)
        {
            row = UiEditorHelpers.AddRowByColumnNames(grid,
                ("Enabled", true),
                ("Field", string.Empty),
                ("Value", 0),
                ("Condition", string.Empty));
            rowIndex = row.Index;
        }

        var cell = row.Cells[columnIndex];
        var columnName = cell.OwningColumn?.Name;
        if (columnName is not ("Type" or "Field" or "Operation" or "Value" or "Target")
            || (columnName == "Target" && !IsTeammateAdjustmentRow(row))
            || (columnName == "Value" && !CanSelectAdjustmentBoolean(row))
            || (columnName == "Operation" && IsCustomAdjustmentRow(row))
            || (columnName == "Field" && IsCustomAdjustmentRow(row)))
        {
            return;
        }

        grid.CurrentCell = cell;
        var currentValue = cell.Value?.ToString() ?? string.Empty;
        List<UiDropDownOption> options;
        if (columnName == "Type")
        {
            options = (IsPostAdjustmentGrid(grid) ? PostAdjustmentTypeOptions : AdjustmentTypeOptions)
                .Select(option => new UiDropDownOption(option.Text, option.Text))
                .ToList();
        }
        else if (columnName == "Target")
        {
            options = GetTeammateTargetOptions(IsPostAdjustmentGrid(grid));
            if (currentValue.Length > 0 && !options.Any(option => option.Value?.ToString() == currentValue))
                options.Insert(0, new UiDropDownOption(currentValue, FormatTeammateTarget(currentValue)));
        }
        else if (columnName == "Operation")
        {
            options = (IsCustomBooleanTarget(row) ? new[] { "=" } : new[] { "+", "-", "=" })
                .Select(value => new UiDropDownOption(value, value)).ToList();
        }
        else if (columnName == "Value")
        {
            options = [new UiDropDownOption(ModuleValueAdjustment.ConditionBooleanValue,
                ModuleValueAdjustment.ConditionBooleanValue)];
        }
        else
        {
            var category = ReadAdjustmentType(row);
            var stages = GetEditorStages();
            var fields = BuildAdjustmentFields()
                .Where(field => stages.IsAvailable(field.Name, GetAdjustmentStage(grid)))
                .Where(field => category is null ? field.Category != ConditionFieldCategory.DynamicTeammate : field.Category == category)
                .GroupBy(field => field.Name, StringComparer.Ordinal)
                .Select(group => group.First())
                .ToList();
            options = fields
                .Select(field => new UiDropDownOption(
                    field.Name,
                    IsTeammateAdjustmentRow(row) ? field.DisplayName : FormatAdjustmentFieldForDisplay(field.Name)))
                .Prepend(new UiDropDownOption(string.Empty, string.Empty))
                .ToList();
            if (!string.IsNullOrEmpty(currentValue)
                && !fields.Any(field => string.Equals(field.Name, currentValue, StringComparison.Ordinal)))
            {
                options.Insert(0, new UiDropDownOption(
                    currentValue,
                    FormatAdjustmentFieldForDisplay(currentValue)));
            }
        }

        var cellBounds = grid.GetCellDisplayRectangle(columnIndex, rowIndex, cutOverflow: true);
        ToolStripDropDown? dropDown = null;
        dropDown = UiDropDownPopup.Show(
            grid,
            cellBounds,
            options,
            currentValue,
            selected =>
            {
                cell.Value = selected.Value?.ToString() ?? string.Empty;
                grid.InvalidateCell(cell);
            },
            minimumWidth: columnName == "Type" ? 120 : 180,
            closed: () =>
            {
                if (ReferenceEquals(_adjustmentComboDropDown, dropDown))
                {
                    _adjustmentComboDropDown = null;
                }
            });
        _adjustmentComboDropDown = dropDown;
    }

    private void CloseAdjustmentComboDropDown()
    {
        var dropDown = _adjustmentComboDropDown;
        _adjustmentComboDropDown = null;
        dropDown?.Close(ToolStripDropDownCloseReason.AppClicked);
    }

    private void OnFormulaAdjustmentsGridCellClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        var columnName = _formulaAdjustmentsGrid.Columns[e.ColumnIndex].Name;
        if (columnName == "Delete")
        {
            var row = _formulaAdjustmentsGrid.Rows[e.RowIndex];
            if (!row.IsNewRow)
            {
                _formulaAdjustmentsGrid.Rows.RemoveAt(e.RowIndex);
                RefreshAdjustmentFieldColumn();
            }

            return;
        }

        if (columnName == "Formula")
        {
            OpenFormulaEditor(e.RowIndex);
        }
    }

    private void OnFormulaAdjustmentsGridCellEndEdit(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        if (_formulaAdjustmentsGrid.Columns[e.ColumnIndex].Name == "Field")
        {
            RefreshAdjustmentFieldColumn();
        }
    }

    private void OnAdjustmentsGridEditingControlShowing(object? sender, DataGridViewEditingControlShowingEventArgs e)
    {
        if (sender is not DataGridView grid) return;
        if (grid.CurrentCell?.OwningColumn?.Name is not ("Field" or "Value")
            || e.Control is not TextBox textBox)
        {
            return;
        }

        textBox.BackColor = UiTheme.Field;
        textBox.ForeColor = UiTheme.Text;
        textBox.BorderStyle = BorderStyle.None;
    }

    private void OpenAdjustmentConditionEditor(DataGridView grid, int rowIndex)
    {
        var row = grid.Rows[rowIndex];
        var current = row.IsNewRow ? string.Empty : CellText(row, "Condition");

        using var editor = new ConditionEditorForm(
            GetStageConditionFields(GetAdjustmentStage(grid)),
            current,
            conditionFieldsProvider: () => GetStageConditionFields(GetAdjustmentStage(grid)),
            spells: RefreshAndBuildConditionSpells(),
            conditionSpellsProvider: () => RefreshAndBuildConditionSpells(),
            items: RefreshAndBuildConditionItems(),
            conditionItemsProvider: () => RefreshAndBuildConditionItems(),
            numberArrayNames: _numberArrays.Select(array => array.Name).ToArray(), dataVersion: _resolveProfile().Version,
            allowRuleReferences: true);
        if (editor.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        if (row.IsNewRow)
        {
            if (!string.IsNullOrWhiteSpace(editor.ConditionText))
            {
                UiEditorHelpers.AddRowByColumnNames(grid,
                    ("Enabled", true),
                    ("Field", string.Empty),
                    ("Value", 0),
                    ("Condition", editor.ConditionText));
                RefreshAdjustmentFieldColumn();
            }

            return;
        }

        row.Cells["Condition"].Value = editor.ConditionText;
        RefreshAdjustmentValidation();
    }

    private void OpenFormulaEditor(int rowIndex)
    {
        var row = _formulaAdjustmentsGrid.Rows[rowIndex];
        var current = row.IsNewRow ? string.Empty : CellText(row, "Formula");

        using var editor = new FormulaEditorForm(current);
        if (editor.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        var field = row.IsNewRow ? string.Empty : CellText(row, "Field");
        var formula = editor.FormulaText;
        if (FormulaEvaluator.TrySplitAssignment(formula, out var formulaField, out var normalizedFormula))
        {
            if (string.IsNullOrWhiteSpace(field))
            {
                field = formulaField;
            }

            formula = normalizedFormula;
        }
        else
        {
            formula = FormulaEvaluator.NormalizeExpression(formula);
        }

        if (string.IsNullOrWhiteSpace(field) && !string.IsNullOrWhiteSpace(formula))
        {
            UiContentDialog.Show(
                "请先填写公式动态数值的“数值名称”，或在公式中写成“名称 = 表达式”。",
                AppInfo.AppName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        if (row.IsNewRow)
        {
            if (!string.IsNullOrWhiteSpace(field) || !string.IsNullOrWhiteSpace(formula))
            {
                UiEditorHelpers.AddRowByColumnNames(_formulaAdjustmentsGrid,
                    ("Enabled", true),
                    ("Field", field),
                    ("Formula", formula));
                RefreshAdjustmentFieldColumn();
            }

            return;
        }

        if (!string.IsNullOrWhiteSpace(field))
        {
            row.Cells["Field"].Value = field;
        }

        row.Cells["Formula"].Value = formula;
        RefreshAdjustmentFieldColumn();
    }

    private bool TryReadValueAdjustments(out List<ModuleValueAdjustment> adjustments, out string error)
    {
        adjustments = new List<ModuleValueAdjustment>();
        var adjustmentRowNumbers = new Dictionary<ModuleValueAdjustment, int>();
        error = string.Empty;

        foreach (var row in AdjustmentRows().Concat(_customConditionsGrid.Rows.Cast<DataGridViewRow>()))
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var field = CellText(row, "Field");
            var condition = CellText(row, "Condition");
            var value = CellText(row, "Value");
            if (string.IsNullOrWhiteSpace(field)
                && string.IsNullOrWhiteSpace(condition)
                && (string.IsNullOrWhiteSpace(value) || value == "0")
                && !IsCustomAdjustmentRow(row) && !IsTeammateAdjustmentRow(row))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(field))
            {
                error = $"{AdjustmentPageLabel(row)}第 {row.Index + 1} 行缺少字段。";
                return false;
            }

            if (IsCustomAdjustmentRow(row) && !TryParseCustomAssignment(value, out _))
            {
                error = $"自定义第 {row.Index + 1} 行：赋值必须是整数或“布尔值”。";
                return false;
            }

            var adjustment = new ModuleValueAdjustment
            {
                Enabled = CellBool(row, "Enabled", defaultValue: true),
                Field = field,
                Operation = ReadAdjustmentOperation(row),
                Value = value,
                IsCustom = IsCustomAdjustmentRow(row),
                IsCustomNumeric = IsCustomAdjustmentRow(row) && IsNumericCustomValue(value),
                IsPostAdjustment = IsPostAdjustmentRow(row),
                TeammateTarget = IsTeammateAdjustmentRow(row)
                    ? ModuleTeammateTarget.ParseSelectionValue(CellText(row, "Target")) : null,
                Formula = string.Empty,
                Condition = condition
            };
            if (IsTeammateAdjustmentRow(row))
            {
                var messages = new List<string>();
                ValidateTeammateAdjustmentRow(row, messages);
                if (adjustment.TeammateTarget is null || messages.Count > 0)
                {
                    error = $"{AdjustmentPageLabel(row)}第 {row.Index + 1} 行：{string.Join("；", messages)}";
                    return false;
                }
            }
            if (!adjustment.TryGetOperand(out var operand))
            {
                error = $"{AdjustmentPageLabel(row)}第 {row.Index + 1} 行：调整必须是整数或布尔值，布尔值只能使用“=”。";
                return false;
            }
            if (adjustment.TeammateTarget is null && operand is bool && (_counts.Any(count => count.Name == field)
                                    || _enemyCounts.Any(count => count.Name == field)
                                    || _averageHealthFields.Any(item => item.Name == field)))
            {
                error = $"{AdjustmentPageLabel(row)}第 {row.Index + 1} 行：数量和平均血量字段只能赋整数。";
                return false;
            }
            adjustment.Value = adjustment.IsConditionBoolean ? ModuleValueAdjustment.ConditionBooleanValue
                : operand is bool boolean ? (boolean ? "true" : "false")
                : ((int)operand!).ToString(System.Globalization.CultureInfo.InvariantCulture);
            adjustments.Add(adjustment);
            adjustmentRowNumbers[adjustment] = row.Index + 1;
        }

        foreach (DataGridViewRow row in _formulaAdjustmentsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var field = CellText(row, "Field");
            var formula = CellText(row, "Formula");
            if (string.IsNullOrWhiteSpace(field)
                && FormulaEvaluator.TrySplitAssignment(formula, out var formulaField, out var normalizedFormula))
            {
                field = formulaField;
                formula = normalizedFormula;
            }
            else
            {
                formula = FormulaEvaluator.NormalizeExpression(formula);
            }

            if (string.IsNullOrWhiteSpace(field) && string.IsNullOrWhiteSpace(formula))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(field) || string.IsNullOrWhiteSpace(formula))
            {
                var rowNumber = row.Index + 1;
                error = string.IsNullOrWhiteSpace(field)
                    ? $"公式动态数值第 {rowNumber} 行缺少数值名称。请在“数值名称”里输入名称，或把公式写成“名称 = 表达式”。"
                    : $"公式动态数值第 {rowNumber} 行缺少公式。";
                return false;
            }

            adjustments.Add(new ModuleValueAdjustment
            {
                Enabled = CellBool(row, "Enabled", defaultValue: true),
                Field = field,
                Formula = formula,
                Condition = string.Empty
            });
        }

        var reserved = new HashSet<string>(
            _fieldCatalog.GetFields(ReadMatchCombo(_classBox), ReadMatchCombo(_specBox)).Select(field => field.Name),
            StringComparer.OrdinalIgnoreCase);
        reserved.UnionWith(_units.SelectMany(unit => new[] { unit.Name, unit.ValueName ?? string.Empty }));
        reserved.UnionWith(_counts.Select(count => count.Name));
        reserved.UnionWith(_enemyCounts.Select(count => count.Name));
        reserved.UnionWith(_averageHealthFields.Select(field => field.Name));
        reserved.UnionWith(_numberArrays.Select(array => array.Name));
        reserved.UnionWith(adjustments.Where(adjustment => !string.IsNullOrWhiteSpace(adjustment.Formula))
            .Select(adjustment => adjustment.Field));
        reserved.UnionWith(new[] { BuiltinConditionFields.Delay, BuiltinConditionFields.LogicDelay,
            BuiltinConditionFields.HitDelay, BuiltinConditionFields.MatchDelay,
            BuiltinConditionFields.ContinueLogic, BuiltinConditionFields.TotalCombatTimeSeconds,
            "延迟 (ms)", "逻辑延迟 (ms)", "延迟命中 (ms)", "持续命中 (ms)", "继续逻辑", "true", "false", "null", "nil" });
        var customNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var customTypes = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var adjustment in adjustments.Where(adjustment => adjustment.IsCustom))
        {
            var rowNumber = adjustmentRowNumbers[adjustment];
            var name = adjustment.Field;
            if (name.Contains('.') || name.Contains('$') || double.TryParse(name, out _) || reserved.Contains(name))
            {
                error = $"自定义第 {rowNumber} 行：自定义字段名称“{name}”无效或已被其它字段占用。";
                return false;
            }
            if (customTypes.TryGetValue(name, out var numeric) && numeric != adjustment.IsCustomNumeric)
            {
                error = $"自定义第 {rowNumber} 行：字段“{name}”不能同时使用布尔值和数值赋值。";
                return false;
            }
            customTypes[name] = adjustment.IsCustomNumeric;
            customNames.Add(name);
        }
        foreach (var adjustment in adjustments.Where(adjustment => !adjustment.IsCustom && !adjustment.IsPostAdjustment
                     && adjustment.TeammateTarget is null
                     && string.IsNullOrWhiteSpace(adjustment.Formula) && customNames.Contains(adjustment.Field)))
        {
            error = $"自定义字段“{adjustment.Field}”只能在“自定义”页赋值。";
            return false;
        }
        var stages = GetEditorStages();
        foreach (var adjustment in adjustments)
        {
            if (stages.AdjustmentError(adjustment) is not { } stageError) continue;
            error = $"字段“{adjustment.Field}”：{stageError}";
            return false;
        }
        return true;
    }

    // 赋值时给布尔值下拉预留空间，加减时使用完整的整数输入区域。
    private sealed class AdjustmentValueCell : DataGridViewTextBoxCell
    {
        public override void PositionEditingControl(bool setLocation, bool setSize, Rectangle cellBounds,
            Rectangle cellClip, DataGridViewCellStyle cellStyle, bool singleVerticalBorderAdded,
            bool singleHorizontalBorderAdded, bool isFirstDisplayedColumn, bool isFirstDisplayedRow)
        {
            if (DataGridView is { } grid && cellBounds.Width > 0 && CanSelectAdjustmentBoolean(OwningRow))
            {
                var button = UiTheme.GetDropDownButtonBounds(grid, new Rectangle(Point.Empty, cellBounds.Size));
                cellBounds.Width = Math.Max(1, button.Left - UiTheme.Scale(grid, 4));
                cellClip = Rectangle.Intersect(cellClip, cellBounds);
            }
            base.PositionEditingControl(setLocation, setSize, cellBounds, cellClip, cellStyle,
                singleVerticalBorderAdded, singleHorizontalBorderAdded, isFirstDisplayedColumn, isFirstDisplayedRow);
        }
    }
}
