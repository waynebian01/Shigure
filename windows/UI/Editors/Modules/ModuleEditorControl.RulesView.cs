using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Core;

public sealed partial class ModuleEditorControl
{
    private Control BuildRulesGrid()
    {
        UiTheme.StyleDataGridView(_rulesGrid);
        _rulesGrid.AllowUserToAddRows = true;
        _rulesGrid.AllowUserToDeleteRows = false;
        _rulesGrid.AllowUserToResizeColumns = true;
        _rulesGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _rulesGrid.ShowCellToolTips = false;

        // 启用/技能/目标/宏条件列宽度固定可调并缓存; 条件列用 Fill 自动充满剩余窗口。
        _rulesGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Enabled",
            HeaderText = "启用",
            Width = 68,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        });
        _rulesGrid.Columns.Add(CreateSpellIconColumn());
        _spellColumn.Name = "Spell";
        _spellColumn.HeaderText = "技能";
        _spellColumn.Width = 150;
        _spellColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        _spellColumn.FlatStyle = FlatStyle.Flat;
        _spellColumn.DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton;
        _spellColumn.ReadOnly = true;
        _rulesGrid.Columns.Add(_spellColumn);
        _unitColumn.Name = "Unit";
        _unitColumn.HeaderText = "目标";
        _unitColumn.Width = 150;
        _unitColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        _unitColumn.FlatStyle = FlatStyle.Flat;
        _unitColumn.DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton;
        _unitColumn.ReadOnly = true;
        _rulesGrid.Columns.Add(_unitColumn);
        _macroConditionColumn.Name = "MacroCondition";
        _macroConditionColumn.HeaderText = "宏条件";
        _macroConditionColumn.Width = 150;
        _macroConditionColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        _macroConditionColumn.FlatStyle = FlatStyle.Flat;
        _macroConditionColumn.DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton;
        _macroConditionColumn.ReadOnly = true;
        _rulesGrid.Columns.Add(_macroConditionColumn);
        _rulesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Condition",
            HeaderText = "条件 (点击编辑)",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 220,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        // 注释存在单元格 Value 里。必须用文本列（或按钮列且 UseColumnTextForButtonValue=false）：
        // DataGridViewButtonCell.GetValue 在 UseColumnTextForButtonValue=true 时会返回列 Text（空串），
        // 导致编辑器写入后读回仍是空的，保存模块时注释也会丢失。
        _rulesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = RuleCommentColumnName,
            HeaderText = string.Empty,
            Width = 32,
            MinimumWidth = 32,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Resizable = DataGridViewTriState.False,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _rulesGrid.Columns[RuleCommentColumnName]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        AddRuleIconColumn("MoveUp", "▲", "上移 (Alt+↑)");
        AddRuleIconColumn("MoveDown", "▼", "下移 (Alt+↓)");
        AddRuleIconColumn("Copy", "⧉", "复制到下一行 (Ctrl+D)");
        AddRuleIconColumn("InsertBlank", "+", "在下一行添加空白条件");
        AddRuleIconColumn("Delete", "×", "删除", UiTheme.Danger);

        // 拖拽手柄列与序号列通过 DisplayIndex 展示在行首；所有行写入统一按列名赋值，避免依赖列索引顺序。
        _rulesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Drag",
            HeaderText = string.Empty,
            Width = 30,
            MinimumWidth = 30,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Resizable = DataGridViewTriState.False,
            ReadOnly = true
        });
        _rulesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "RuleNumber",
            HeaderText = "#",
            Width = 48,
            MinimumWidth = 48,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Resizable = DataGridViewTriState.False,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _rulesGrid.Columns["RuleNumber"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _rulesGrid.Columns["RuleNumber"]!.DefaultCellStyle.ForeColor = UiTheme.Muted;
        _rulesGrid.Columns["Drag"]!.DisplayIndex = 0;
        _rulesGrid.Columns["RuleNumber"]!.DisplayIndex = 1;

        _rulesGrid.AllowDrop = true;
        _rulesGrid.CellClick += OnRulesGridCellClick;
        _rulesGrid.CellFormatting += OnRulesGridCellFormatting;
        _rulesGrid.CellPainting += OnRulesGridCellPainting;
        _rulesGrid.RowPrePaint += OnRulesGridRowPrePaint;
        _rulesGrid.RowsAdded += OnRulesGridRowsAdded;
        _rulesGrid.RowsAdded += (_, _) => _aplValidationGraph = null;
        _rulesGrid.RowsRemoved += (_, _) => _aplValidationGraph = null;
        _rulesGrid.Scroll += (_, _) => QueueRelaxedCommentSync();
        _rulesGrid.CellMouseEnter += OnRulesGridCellMouseEnter;
        _rulesGrid.CellMouseLeave += OnRulesGridCellMouseLeave;
        _rulesGrid.MouseLeave += (_, _) =>
        {
            _rulesGridToolTip.Hide(_rulesGrid);
            if (_relaxedRuleView)
            {
                _rulesGrid.Cursor = Cursors.Default;
            }
        };
        _rulesGrid.MouseDown += OnRulesGridMouseDown;
        _rulesGrid.MouseMove += OnRulesGridMouseMove;
        _rulesGrid.DragOver += OnRulesGridDragOver;
        _rulesGrid.DragDrop += OnRulesGridDragDrop;
        _rulesGrid.DragLeave += (_, _) => ClearDragIndicator();
        _rulesGrid.Paint += OnRulesGridPaint;
        _rulesGrid.DataError += (_, e) => e.ThrowException = false;
        _rulesGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_rulesGrid.IsCurrentCellDirty && _rulesGrid.CurrentCell is DataGridViewCheckBoxCell)
            {
                _rulesGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _rulesGrid.CellValueChanged += OnRulesGridCellValueChanged;
        _rulesGrid.HandleCreated += (_, _) => SetCompactRulePrefixColumns();
        SetCompactRulePrefixColumns();
        RefreshKeymapColumns();
        UiTheme.CacheDataGridViewColumnWidths(_rulesGrid, "module-rules");

        return _rulesGrid;
    }

    // 规则表格最左侧的拖拽手柄和编号列只承载结构信息，宽度各缩短为原可读性保护宽度的一半。
    private void SetCompactRulePrefixColumns()
    {
        const int compactWidth = 36;
        foreach (var name in new[] { "Drag", "RuleNumber" })
        {
            var column = _rulesGrid.Columns[name];
            if (column is null)
            {
                continue;
            }

            var width = UiTheme.Scale(_rulesGrid, compactWidth);
            column.MinimumWidth = width;
            column.Width = width;
        }
    }

    private void AddRuleIconColumn(string name, string icon, string tooltip, Color? foreColor = null)
    {
        var column = new DataGridViewButtonColumn
        {
            Name = name,
            HeaderText = string.Empty,
            Text = icon,
            UseColumnTextForButtonValue = true,
            Width = 32,
            MinimumWidth = 32,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Resizable = DataGridViewTriState.False,
            FlatStyle = FlatStyle.Flat
        };
        column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        column.DefaultCellStyle.ForeColor = foreColor ?? UiTheme.Muted;
        column.DefaultCellStyle.SelectionForeColor = foreColor ?? UiTheme.Text;
        _rulesGrid.Columns.Add(column);
    }

    private static DataGridViewImageColumn CreateSpellIconColumn()
        => new()
        {
            Name = "SpellIcon",
            HeaderText = "图标",
            Width = 54,
            MinimumWidth = 54,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            ImageLayout = DataGridViewImageCellLayout.Zoom,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleCenter,
                NullValue = null,
                BackColor = UiTheme.Surface,
                Padding = new Padding(13, 6, 13, 6)
            }
        };

    // 两个动态数值表共用的红色 "×" 删除列。
    private static void AddDeleteColumn(DataGridView grid)
    {
        grid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = "Delete",
            HeaderText = string.Empty,
            Text = "×",
            ToolTipText = "删除",
            UseColumnTextForButtonValue = true,
            Width = 32,
            MinimumWidth = 32,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Resizable = DataGridViewTriState.False,
            FlatStyle = FlatStyle.Flat
        });

        grid.Columns["Delete"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        grid.Columns["Delete"]!.DefaultCellStyle.ForeColor = UiTheme.Danger;
    }

    /// <summary>
    /// 按当前选中职业的 keymap 重建“技能/目标/宏条件”下拉选项。
    /// 技能去重(同名技能只出现一次), unit 去重升序; 首项留空表示不填。
    /// 已有行里不在 keymap 中的旧值会补录为额外选项, 避免数据丢失。
    /// </summary>
    private void RefreshKeymapColumns()
    {
        var classId = ReadMatchCombo(_classBox);

        _spellColumn.Items.Clear();
        _spellColumn.Items.Add(string.Empty);
        _spellColumn.Items.Add(ModuleSpecialActions.PauseSpell);
        _spellColumn.Items.Add(ModuleSpecialActions.KeyPress);
        _spellColumn.Items.Add(ModuleSpecialActions.FailedSpell);
        _spellColumn.Items.Add(ModuleSpecialActions.FailedItem);
        _spellColumn.Items.Add(ModuleSpecialActions.OneKeySpell);
        var graph = AplGraph();
        foreach (var logic in _subLogics)
            if (ModuleApl.CallError(graph, _activeAplId, logic.Id) is null)
            {
                _spellColumn.Items.Add(AplCallPrefix + logic.Name);
                _spellColumn.Items.Add(AplRunPrefix + logic.Name);
            }
        foreach (var spell in _keymapCatalog.GetSpells(classId))
        {
            if (!_spellColumn.Items.Contains(spell))
            {
                _spellColumn.Items.Add(spell);
            }
        }

        // 列级 unit 选项作为新行(尚未选技能)的默认全集; 已有行用单元格级选项按技能联动。
        _unitColumn.Items.Clear();
        _unitColumn.Items.Add(string.Empty);
        foreach (var unit in _keymapCatalog.GetUnits(classId))
        {
            _unitColumn.Items.Add(ReservedUnit.ToDisplayText(unit));
        }

        _macroConditionColumn.Items.Clear();
        _macroConditionColumn.Items.Add(string.Empty);

        foreach (DataGridViewRow row in _rulesGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            EnsureComboItem(_spellColumn, row.Cells["Spell"].Value);
            UpdateUnitCellItems(row);
            UpdateMacroConditionCellItems(row);
        }
    }

    /// <summary>
    /// 按该行当前选中的技能, 把"目标"单元格的可选 unit 重建为该技能在 keymap 中实际配置过的值。
    /// 旧值若不在新选项内则补录保留; 若是技能切换导致的非法值则清空。
    /// </summary>
    private void UpdateUnitCellItems(DataGridViewRow row)
    {
        if (row.IsNewRow || row.Cells["Unit"] is not DataGridViewComboBoxCell cell)
        {
            return;
        }

        RebuildUnitCell(row, cell.Value?.ToString());
    }

    /// <summary>
    /// 重建"目标"单元格选项并写入目标值。选项 = 当前技能在 keymap 中的 unit 集合。
    /// desiredValue 合法则保留; 自定义技能(keymap 无该技能)保留旧值; 否则清空。
    /// </summary>
    private void RebuildUnitCell(DataGridViewRow row, string? desiredValue)
    {
        if (row.IsNewRow || row.Cells["Unit"] is not DataGridViewComboBoxCell cell)
        {
            return;
        }

        var spell = row.Cells["Spell"].Value?.ToString();
        cell.Items.Clear();
        cell.Items.Add(string.Empty);
        cell.ReadOnly = IsAplAction(spell);

        if (ModuleSpecialActions.IsKeyPress(spell))
        {
            var recorded = KeySender.IsValidHotkey(desiredValue) ? desiredValue! : "录制按键…";
            cell.Items.Add(recorded);
            cell.Value = recorded;
            cell.ToolTipText = "点击录制一个键盘按键、组合键或鼠标键；普通条件成立时可重复发送，声音条件按事件发送。";
            return;
        }
        cell.ToolTipText = string.Empty;

        if (ModuleSpecialActions.IsPauseSpell(spell) || cell.ReadOnly)
        {
            cell.Value = string.Empty;
            return;
        }

        if (ModuleSpecialActions.IsOneKeySpell(spell))
        {
            var noTarget = ReservedUnit.ToDisplayText(ReservedUnit.None);
            cell.Items.Add(noTarget);
            cell.Value = noTarget;
            return;
        }

        var classId = ReadMatchCombo(_classBox);
        var allowed = ModuleSpecialActions.IsFailedSpell(spell)
            ? _keymapCatalog.GetUnitsForSpells(classId, _keymapCatalog.GetFailedSpellNames(classId))
            : ModuleSpecialActions.IsFailedItem(spell)
                ? _keymapCatalog.GetUnitsForSpells(classId, _keymapCatalog.GetFailedItemNames(classId))
                : _keymapCatalog.GetUnitsForSpell(classId, spell);

        foreach (var unit in allowed)
        {
            cell.Items.Add(ReservedUnit.ToDisplayText(unit));
        }

        // 动态单位与技能无关, 始终可选; 放在 keymap 编号之后。
        foreach (var unit in _units)
        {
            if (!string.IsNullOrWhiteSpace(unit.Name) && !cell.Items.Contains(unit.Name))
            {
                cell.Items.Add(unit.Name);
            }
        }

        if (string.IsNullOrEmpty(desiredValue))
        {
            cell.Value = string.Empty;
        }
        else if (cell.Items.Contains(desiredValue))
        {
            // keymap 编号或动态单位名(已在上面加入), 直接保留。
            cell.Value = desiredValue;
        }
        else if (allowed.Count == 0)
        {
            // 该技能不在 keymap(自定义技能), 保留旧值不强制清空。
            cell.Items.Add(desiredValue);
            cell.Value = desiredValue;
        }
        else
        {
            // 技能切换导致旧目标非法, 清空。
            cell.Value = string.Empty;
        }
    }

    private void UpdateMacroConditionCellItems(DataGridViewRow row)
    {
        if (row.IsNewRow || row.Cells["MacroCondition"] is not DataGridViewComboBoxCell cell)
        {
            return;
        }

        RebuildMacroConditionCell(row, cell.Value?.ToString());
    }

    /// <summary>
    /// 按当前技能与目标重建“宏条件”选项。只有一个非空条件时自动选中；
    /// 自定义技能或动态单位没有 keymap 条目时保留已有值。
    /// </summary>
    private void RebuildMacroConditionCell(DataGridViewRow row, string? desiredValue)
    {
        if (row.IsNewRow || row.Cells["MacroCondition"] is not DataGridViewComboBoxCell cell)
        {
            return;
        }

        var desired = MacroConditionText.ToDisplayText(desiredValue);
        var spell = row.Cells["Spell"].Value?.ToString();
        var unitText = row.Cells["Unit"].Value?.ToString();
        cell.ReadOnly = ModuleSpecialActions.IsKeyPress(spell) || IsAplAction(spell);
        if (cell.ReadOnly)
        {
            cell.Items.Clear();
            cell.Items.Add(string.Empty);
            cell.Value = string.Empty;
            return;
        }
        var unit = ReservedUnit.ParseDisplayText(unitText);
        var allowed = unit is null || string.IsNullOrWhiteSpace(spell)
            ? (IReadOnlyList<string>)[]
            : _keymapCatalog.GetMacroConditions(ReadMatchCombo(_classBox), spell, unit);

        cell.Items.Clear();
        cell.Items.Add(string.Empty);
        foreach (var condition in allowed)
        {
            var displayCondition = MacroConditionText.ToDisplayText(condition);
            if (!cell.Items.Contains(displayCondition))
            {
                cell.Items.Add(displayCondition);
            }
        }

        if (desired.Length > 0 && cell.Items.Contains(desired))
        {
            cell.Value = desired;
        }
        else if (desired.Length > 0 && allowed.Count == 0)
        {
            cell.Items.Add(desired);
            cell.Value = desired;
        }
        else
        {
            var nonEmptyConditions = allowed
                .Select(MacroConditionText.ToDisplayText)
                .Where(condition => !string.IsNullOrWhiteSpace(condition))
                .ToList();
            cell.Value = nonEmptyConditions.Count == 1 && allowed.Count == 1
                ? nonEmptyConditions[0]
                : string.Empty;
        }
    }

    private void OnRulesGridCellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        _aplValidationGraph = null;
        var columnName = _rulesGrid.Columns[e.ColumnIndex].Name;
        // 技能改变时联动刷新该行"目标"，技能或目标改变时再刷新"宏条件"。
        if (columnName == "Spell")
        {
            UpdateAplAction(_rulesGrid.Rows[e.RowIndex]);
            _rulesGrid.Rows[e.RowIndex].Cells["SpellIcon"].Value =
                GetRuleSpellIcon(CellText(_rulesGrid.Rows[e.RowIndex], "Spell"));
            if (ModuleSpecialActions.IsKeyPress(CellText(_rulesGrid.Rows[e.RowIndex], "Spell")))
                RebuildUnitCell(_rulesGrid.Rows[e.RowIndex], null);
            UpdateUnitCellItems(_rulesGrid.Rows[e.RowIndex]);
            UpdateMacroConditionCellItems(_rulesGrid.Rows[e.RowIndex]);
        }
        else if (columnName == "Unit")
        {
            UpdateMacroConditionCellItems(_rulesGrid.Rows[e.RowIndex]);
        }
    }

    private void OnSpellIconCatalogChanged()
        => UiEditorHelpers.RunOnUiThreadIfAlive(this, () =>
        {
            RefreshRuleSpellIcons();
            _rulesGrid.Invalidate();
        });

    private void ReloadCurrentClassSpellIds()
    {
        _currentClassSpellIdsByName.Clear();
        _currentSpecItemIdsByName.Clear();
        _currentClassConditionSpells.Clear();
        _currentClassConditionItems.Clear();
        var classId = ReadMatchCombo(_classBox);
        if (classId is null)
        {
            return;
        }

        var classPath = _resolveProfile().GetClassLuaPath(classId.Value);
        try
        {
            var document = ClassBlocksStore.Load(classPath);
            foreach (var spell in document.SpellsList
                         .Where(spell => spell.SpellId > 0 && !string.IsNullOrWhiteSpace(spell.Name))
                         .OrderBy(spell => spell.Index)
                         .ThenBy(spell => spell.SpellId))
            {
                var name = spell.Name.Trim();
                if (_currentClassConditionSpells.All(item => item.SpellId != spell.SpellId))
                {
                    _currentClassConditionSpells.Add(new ConditionSpell(spell.SpellId, spell.Index, name));
                }

                if (!_currentClassSpellIdsByName.TryGetValue(name, out var spellIds))
                {
                    spellIds = [];
                    _currentClassSpellIdsByName[name] = spellIds;
                }

                if (!spellIds.Contains(spell.SpellId))
                {
                    spellIds.Add(spell.SpellId);
                }
            }

            foreach (var item in document.ItemsList
                         .Where(item => item.ItemId > 0 && !string.IsNullOrWhiteSpace(item.Name))
                         .OrderBy(item => item.Index)
                         .ThenBy(item => item.ItemId))
            {
                var name = item.Name.Trim();
                Catalog.RegisterItem(item.ItemId, name);
                if (_currentClassConditionItems.All(entry => entry.ItemId != item.ItemId))
                {
                    _currentClassConditionItems.Add(new ConditionItem(item.ItemId, item.Index, name));
                }

                if (!_currentSpecItemIdsByName.TryGetValue(name, out var classItemIds))
                {
                    classItemIds = [];
                    _currentSpecItemIdsByName[name] = classItemIds;
                }

                if (!classItemIds.Contains(item.ItemId))
                {
                    classItemIds.Add(item.ItemId);
                }
            }

            var specId = ReadMatchCombo(_specBox);
            if (specId is not null && document.Specs.TryGetValue(specId.Value, out var spec))
            {
                foreach (var item in spec.Items)
                {
                    if (item.ItemId is not { } itemId || itemId <= 0 || string.IsNullOrWhiteSpace(item.Name))
                    {
                        continue;
                    }

                    var name = item.Name.Trim();
                    Catalog.RegisterItem(itemId, name);
                    if (!_currentSpecItemIdsByName.TryGetValue(name, out var itemIds))
                    {
                        itemIds = [];
                        _currentSpecItemIdsByName[name] = itemIds;
                    }

                    if (!itemIds.Contains(itemId))
                    {
                        itemIds.Add(itemId);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException)
        {
            // 当前职业文件缺失或暂时不可读时，继续使用全局名称匹配。
        }
    }

    private Image? GetRuleSpellIcon(string? spellName)
    {
        var normalized = spellName?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        // 模块规则中的技能名来自当前职业 keymap；若与物品同名，优先使用职业技能列表的 spellId。
        if (_currentClassSpellIdsByName.TryGetValue(normalized, out var spellIds))
        {
            foreach (var spellId in spellIds)
            {
                var icon = Catalog.Get(spellId);
                if (icon is not null)
                {
                    return icon;
                }
            }
        }

        if (_currentSpecItemIdsByName.TryGetValue(normalized, out var itemIds))
        {
            foreach (var itemId in itemIds)
            {
                var icon = Catalog.GetItem(itemId);
                if (icon is not null)
                {
                    return icon;
                }
            }
        }

        if (Catalog.TryParseItemReference(normalized, out var explicitItemId))
        {
            var icon = Catalog.GetItem(explicitItemId);
            if (icon is not null)
            {
                return icon;
            }
        }

        var officialItemIcon = Catalog.GetItem(normalized);
        if (officialItemIcon is not null)
        {
            return officialItemIcon;
        }

        return Catalog.Get(normalized);
    }

    private void RefreshRuleSpellIcons()
    {
        foreach (DataGridViewRow row in _rulesGrid.Rows)
        {
            if (!row.IsNewRow)
            {
                row.Cells["SpellIcon"].Value = GetRuleSpellIcon(CellText(row, "Spell"));
            }
        }
    }

    private static void EnsureComboItem(DataGridViewComboBoxColumn column, object? value)
    {
        var text = value?.ToString();
        if (!string.IsNullOrEmpty(text) && !column.Items.Contains(text))
        {
            column.Items.Add(text);
        }
    }

    private sealed record RuleRowValues(
        bool Enabled,
        string Spell,
        string UnitText,
        string MacroCondition,
        string Condition,
        string Comment,
        int? DelayMs,
        int? LogicDelayMs,
        bool? ContinueLogic,
        int? MatchDelayMs = null,
        int? HitDelayMs = null,
        string? CallTargetId = null,
        string? CallTargetName = null,
        string? Id = null);

    private sealed class RuleRowMetadata(
        int? delayMs = null,
        int? logicDelayMs = null,
        bool? continueLogic = null,
        int? matchDelayMs = null,
        int? hitDelayMs = null,
        string? callTargetId = null,
        string? callTargetName = null,
        string? id = null)
    {
        public string Id { get; set; } = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N") : id;
        public string? CallTargetId { get; set; } = callTargetId;
        public string? CallTargetName { get; set; } = callTargetName;
        public int? DelayMs { get; set; } = delayMs;
        public int? LogicDelayMs { get; set; } = logicDelayMs;
        public int? HitDelayMs { get; set; } = hitDelayMs;
        public int? MatchDelayMs { get; set; } = matchDelayMs;
        public bool? ContinueLogic { get; set; } = continueLogic;
    }

    private void OnRulesGridCellClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (_suppressNextRulesCellClick)
        {
            _suppressNextRulesCellClick = false;
            return;
        }

        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        var columnName = _rulesGrid.Columns[e.ColumnIndex].Name;
        if (_rulesGrid.Rows[e.RowIndex].Cells[e.ColumnIndex] is DataGridViewComboBoxCell)
        {
            ShowRulesComboDropDown(e.RowIndex, e.ColumnIndex);
            return;
        }

        if (columnName == "MoveUp")
        {
            MoveRule(e.RowIndex, -1);
            return;
        }

        if (columnName == "MoveDown")
        {
            MoveRule(e.RowIndex, 1);
            return;
        }

        if (columnName == "Copy")
        {
            CopyRule(e.RowIndex);
            return;
        }

        if (columnName == "InsertBlank")
        {
            InsertBlankRule(e.RowIndex);
            return;
        }

        if (columnName == "Delete")
        {
            DeleteRule(e.RowIndex);
            return;
        }

        if (columnName == "Condition")
        {
            OpenConditionEditor(e.RowIndex);
            return;
        }

        if (columnName == RuleCommentColumnName && !_rulesGrid.Rows[e.RowIndex].IsNewRow)
        {
            OpenRuleTextEditor(e.RowIndex);
        }
    }

    // 不进入 WinForms 原生 ComboBox 编辑态，直接显示受控的深色列表，避免白边、尺寸跳变和按钮错位。
    private void ShowRulesComboDropDown(int rowIndex, int columnIndex)
    {
        CloseRulesComboDropDown();

        var row = _rulesGrid.Rows[rowIndex];
        if (row.IsNewRow)
        {
            row = UiEditorHelpers.AddRowByColumnNames(_rulesGrid,
                ("Enabled", true),
                ("SpellIcon", null),
                ("Spell", string.Empty),
                ("Unit", string.Empty),
                ("MacroCondition", string.Empty),
                ("Condition", string.Empty));
            rowIndex = row.Index;
        }

        if (row.Cells[columnIndex] is not DataGridViewComboBoxCell cell)
        {
            return;
        }

        if (IsAplAction(CellText(row, "Spell")) && _rulesGrid.Columns[columnIndex].Name is "Unit" or "MacroCondition") return;
        _rulesGrid.CurrentCell = cell;
        if (ModuleSpecialActions.IsKeyPress(CellText(row, "Spell")))
        {
            if (_rulesGrid.Columns[columnIndex].Name == "Unit")
            {
                using var recorder = new KeyRecordingForm(CellText(row, "Unit"));
                if (recorder.ShowDialog(FindForm()) == DialogResult.OK)
                {
                    RebuildUnitCell(row, recorder.Hotkey);
                    _rulesGrid.InvalidateRow(rowIndex);
                }
                return;
            }
            if (_rulesGrid.Columns[columnIndex].Name == "MacroCondition") return;
        }
        if (_relaxedRuleView)
        {
            _rulesGrid.HorizontalScrollingOffset = 0;
        }

        var values = cell.Items.Cast<object>()
            .Select(item => item?.ToString() ?? string.Empty)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (values.Count == 0 && cell.OwningColumn is DataGridViewComboBoxColumn column)
        {
            values.AddRange(column.Items.Cast<object>()
                .Select(item => item?.ToString() ?? string.Empty)
                .Distinct(StringComparer.Ordinal));
        }

        if (cell.OwningColumn?.Name == "Spell")
        {
            var graph = AplGraph();
            values.RemoveAll(IsAplAction);
            values.AddRange(_subLogics.Where(logic => ModuleApl.CallError(graph, _activeAplId, logic.Id) is null)
                .SelectMany(logic => new[] { AplCallPrefix + logic.Name, AplRunPrefix + logic.Name }));
        }
        var currentValue = cell.Value?.ToString() ?? string.Empty;
        if (!IsAplAction(currentValue) && !values.Contains(currentValue, StringComparer.Ordinal))
        {
            values.Insert(0, currentValue);
        }

        var cellBounds = GetRuleDropDownAnchor(rowIndex, _rulesGrid.Columns[columnIndex].Name);
        var options = values
            .Select(value => new UiDropDownOption(value, value,
                cell.OwningColumn?.Name == "Spell" ? GetRuleSpellIcon(value) : null))
            .ToList();
        ToolStripDropDown? dropDown = null;
        dropDown = UiDropDownPopup.Show(
            _rulesGrid,
            cellBounds,
            options,
            currentValue,
            selected =>
            {
                cell.Value = selected.Value?.ToString() ?? string.Empty;
                _rulesGrid.InvalidateCell(cell);
            },
            minimumWidth: 150,
            closed: () =>
            {
                if (ReferenceEquals(_rulesComboDropDown, dropDown))
                {
                    _rulesComboDropDown = null;
                }
            });
        _rulesComboDropDown = dropDown;
    }

    private void CloseRulesComboDropDown()
    {
        _rulesComboDropDown?.Close(ToolStripDropDownCloseReason.AppClicked);
        _rulesComboDropDown = null;
    }

    private void OnRulesGridCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        var columnName = _rulesGrid.Columns[e.ColumnIndex].Name;
        var row = _rulesGrid.Rows[e.RowIndex];
        if (columnName == "SpellIcon" && row.IsNewRow)
        {
            e.Value = Catalog.GetLastRuleRowIcon();
            e.FormattingApplied = true;
            return;
        }

        if (!row.IsNewRow
            && (AplRowError(row) is not null || GetMissingConditionFields(row).Count > 0
                || GetMissingRuleReferences(row).Count > 0
                || GetMissingConditionSpells(row).Count > 0
                || GetMissingConditionItems(row).Count > 0))
        {
            // 缺失字段或 spellId 会让条件不命中；用整行红色状态提醒用户修复配置。
            e.CellStyle.BackColor = UiTheme.DangerSoft;
            e.CellStyle.ForeColor = UiTheme.Danger;
            e.CellStyle.SelectionBackColor = UiTheme.Danger;
            e.CellStyle.SelectionForeColor = UiTheme.Background;
        }

        if (columnName == "RuleNumber")
        {
            e.Value = row.IsNewRow ? string.Empty : (e.RowIndex + 1).ToString();
            e.FormattingApplied = true;
            return;
        }

        // 「条件」列显示完整表达式及规则设置；底层值始终只保存条件表达式。
        if (columnName == "Condition" && !row.IsNewRow)
        {
            var metadata = GetRuleMetadata(row);
            e.Value = DecorateCondition(
                e.Value?.ToString() ?? string.Empty,
                metadata.DelayMs,
                metadata.LogicDelayMs,
                metadata.ContinueLogic,
                metadata.MatchDelayMs, metadata.HitDelayMs);
            e.FormattingApplied = true;
        }
    }

    // 返回完整条件中不属于当前职业/专精、动态单位或动态数值目录的字段。
    private IReadOnlyList<string> GetMissingConditionFields(DataGridViewRow row)
    {
        EnsureConditionFieldValidationCatalog();
        var available = _availableConditionFields!;
        var groupFields = _availableGroupConditionFields!;

        var missing = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var expression in new[] { CellText(row, "Condition") })
        {
            foreach (var term in ConditionExpression.Parse(expression))
            foreach (var operand in ConditionCalculation.References(term))
            {
                var original = operand.Trim();
                if (ConditionOperand.TryNumber(original, out _) || ModuleRuleReferences.IsReference(original)) continue;
                var normalized = NormalizeConditionFieldName(original);
                if (normalized.Length == 0 || available.Contains(normalized))
                {
                    continue;
                }

                // 无限服启用 ranks 后，traits.rank.<spellId> 按游戏天赋节点动态求值，允许手动输入任意正整数法术 ID。
                if (_hasTraitRanks && TraitsLayout.TryParseRankField(normalized, out _))
                {
                    continue;
                }

                // group.<槽位>.<字段> 是运行时支持的直接队伍引用；只需确认末段字段存在。
                var groupParts = normalized.Split('.', 3);
                if (groupParts.Length == 3
                    && string.Equals(groupParts[0], "group", StringComparison.OrdinalIgnoreCase)
                    && groupFields.Contains(groupParts[2]))
                {
                    continue;
                }

                if (seen.Add(original))
                {
                    missing.Add(original);
                }
            }
        }

        return missing;
    }

    // 规则引用来自模块草稿，而不是职业字段目录；当前表格的未保存改动也要立即生效。
    private IReadOnlyList<string> GetMissingRuleReferences(DataGridViewRow row)
    {
        var references = ModuleRuleReferences.References(CellText(row, "Condition"))
            .Distinct(StringComparer.Ordinal).ToArray();
        if (references.Length == 0) return [];
        var available = BuildRuleReferenceFields(null, string.Empty)
            .GroupBy(field => field.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        return references.Where(id => !available.TryGetValue(ModuleRuleReferences.Field(id), out var count) || count != 1)
            .Select(ModuleRuleReferences.Field).ToArray();
    }

    private IReadOnlyList<string> GetMissingConditionSpells(DataGridViewRow row)
    {
        var availableSpellIds = _currentClassConditionSpells
            .Select(spell => spell.SpellId)
            .ToHashSet();
        var missing = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var expression in new[] { CellText(row, "Condition") })
        {
            foreach (var term in ConditionExpression.Parse(expression))
            {
                if (!SpellIdConditionFields.Contains(term.Field))
                {
                    continue;
                }

                if (ConditionExpression.IsInOperator(term.Op)) continue;

                if (ConditionOperand.TryReference(term.Value, out _)) continue;
                var value = term.Value.Trim();
                if (long.TryParse(value, out var spellId)
                    && spellId > 0
                    && availableSpellIds.Contains(spellId))
                {
                    continue;
                }

                var message = $"{term.Field}不存在 spellId 为 {value} 的法术";
                if (seen.Add(message))
                {
                    missing.Add(message);
                }
            }
        }

        return missing;
    }

    private IReadOnlyList<string> GetMissingConditionItems(DataGridViewRow row)
    {
        var availableItemIds = _currentClassConditionItems
            .Select(item => item.ItemId)
            .ToHashSet();
        var missing = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var expression in new[] { CellText(row, "Condition") })
        {
            foreach (var term in ConditionExpression.Parse(expression))
            {
                if (!ItemIdConditionFields.Contains(term.Field))
                {
                    continue;
                }

                if (ConditionOperand.TryReference(term.Value, out _)) continue;
                var value = term.Value.Trim();
                if (long.TryParse(value, out var itemId)
                    && itemId > 0
                    && availableItemIds.Contains(itemId))
                {
                    continue;
                }

                var message = $"{term.Field}不存在 itemId 为 {value} 的物品";
                if (seen.Add(message))
                {
                    missing.Add(message);
                }
            }
        }

        return missing;
    }

    // 字段目录的构造会读取职业配置和动态数值表；缓存后避免每个可见单元格重复做同一份工作。
    private void EnsureConditionFieldValidationCatalog()
    {
        if (_availableConditionFields is not null
            && _availableGroupConditionFields is not null
            && _conditionFieldDisplayNames is not null)
        {
            return;
        }

        var conditionFields = BuildConditionFields(includeRuleSettings: true);
        _availableConditionFields = new HashSet<string>(
            conditionFields
                .Select(field => NormalizeConditionFieldName(field.Name)),
            StringComparer.Ordinal);
        _conditionFieldDisplayNames = conditionFields
            .GroupBy(field => NormalizeConditionFieldName(field.Name), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().DisplayName, StringComparer.Ordinal);

        var classId = ReadMatchCombo(_classBox);
        var specId = ReadMatchCombo(_specBox);
        _hasTraitRanks = _fieldCatalog.HasTraitRanks(classId, specId);
        _availableGroupConditionFields = new HashSet<string>(
            _fieldCatalog.GetGroupFields(classId, specId).Select(field => field.Name),
            StringComparer.Ordinal);
        _availableConditionFields.UnionWith(
            _fieldCatalog.GetAuraAliasFieldNames(classId, specId, groupOnly: false));
        _availableGroupConditionFields.UnionWith(
            _fieldCatalog.GetAuraAliasFieldNames(classId, specId, groupOnly: true));

        // 运行时也支持“动态单位名.队伍字段”；编辑器目录未展开这些组合，这里仍应判定为有效。
        foreach (var unit in _units.Where(unit => !string.IsNullOrWhiteSpace(unit.Name)))
        {
            foreach (var groupField in _availableGroupConditionFields)
            {
                _availableConditionFields.Add($"{unit.Name}.{groupField}");
            }
        }
    }

    private void InvalidateConditionFieldValidation()
    {
        _availableConditionFields = null;
        _availableGroupConditionFields = null;
        _conditionFieldDisplayNames = null;
        _hasTraitRanks = false;
        _rulesGrid.Invalidate();
    }

    // 状态可使用 state. 前缀，spells/auras 前缀不区分大小写；校验时归一化为目录名称。
    private static string NormalizeConditionFieldName(string? fieldName)
    {
        var name = fieldName?.Trim() ?? string.Empty;
        if (name.StartsWith("state.", StringComparison.OrdinalIgnoreCase))
        {
            return name["state.".Length..];
        }

        if (name.StartsWith("spells.", StringComparison.OrdinalIgnoreCase))
        {
            return $"spells.{name["spells.".Length..]}";
        }

        if (name.StartsWith("auras.", StringComparison.OrdinalIgnoreCase))
        {
            return $"auras.{name["auras.".Length..]}";
        }

        return name;
    }

    // 把条件和规则延迟合成可读文本；仅改显示，不改变底层条件表达式。
    private string DecorateCondition(
        string main,
        int? delayMs,
        int? logicDelayMs,
        bool? continueLogic,
        int? matchDelayMs = null,
        int? hitDelayMs = null)
    {
        var conditionText = FormatConditionExpressionForDisplay(main);
        if (delayMs is > 0)
        {
            conditionText = conditionText.Length == 0
                ? $"延迟 {delayMs.Value} ms"
                : $"{conditionText}；延迟 {delayMs.Value} ms";
        }

        if (logicDelayMs is > 0)
        {
            conditionText = conditionText.Length == 0
                ? $"逻辑延迟 {logicDelayMs.Value} ms"
                : $"{conditionText}；逻辑延迟 {logicDelayMs.Value} ms";
        }

        if (hitDelayMs is > 0)
        {
            conditionText = conditionText.Length == 0
                ? $"延迟命中 {hitDelayMs.Value} ms"
                : $"{conditionText}；延迟命中 {hitDelayMs.Value} ms";
        }

        if (matchDelayMs is > 0)
        {
            conditionText = conditionText.Length == 0
                ? $"持续命中 {matchDelayMs.Value} ms"
                : $"{conditionText}；持续命中 {matchDelayMs.Value} ms";
        }

        if (continueLogic is true)
        {
            conditionText = conditionText.Length == 0
                ? "继续逻辑"
                : $"{conditionText}；继续逻辑";
        }

        return conditionText;
    }

    private string FormatConditionExpressionForDisplay(string? expression)
    {
        var source = expression?.Trim() ?? string.Empty;
        if (source.Length == 0)
        {
            return string.Empty;
        }

        if (!ConditionTree.TryParse(source, out var root, out _))
        {
            return source;
        }

        FormatNode(root);
        return ConditionTree.Build(root);

        void FormatNode(ConditionNode node)
        {
            if (node.Term is { } term)
            {
                var field = FormatConditionFieldForDisplay(term.Field);
                var value = SpellIdConditionFields.Contains(term.Field)
                    && !ConditionExpression.IsInOperator(term.Op)
                    ? FormatConditionSpellValueForDisplay(term.Value)
                    : ItemIdConditionFields.Contains(term.Field)
                        ? FormatConditionItemValueForDisplay(term.Value)
                    : string.Equals(NormalizeConditionFieldName(term.Field), "首领战", StringComparison.Ordinal)
                        ? FormatBossValueForDisplay(term.Value)
                    : term.Value;
                node.Term = term with { Field = field, Value = value };
            }

            foreach (var child in node.Children)
            {
                FormatNode(child);
            }
        }
    }

    private string FormatConditionFieldForDisplay(string field)
    {
        if (ModuleRuleReferences.IsReference(field))
            return BuildRuleReferenceFields(null, field).First(item => item.Name == field).DisplayName;
        var normalized = NormalizeConditionFieldName(field);
        if (TraitsLayout.TryParseRankField(normalized, out var traitSpellId))
        {
            var traitName = TraitCatalog.Load(_resolveProfile().RuntimeDirectory)
                .TryResolveTalentName(ReadMatchCombo(_classBox), traitSpellId, out var catalogTraitName)
                ? catalogTraitName
                : Catalog.ResolveSuggestionName(traitSpellId, null);
            return string.IsNullOrWhiteSpace(traitName) ? field : $"天赋:{traitName}";
        }
        var isSpellReference = SpellFieldKey.TryParseSpell(normalized, out var spellId, out _);
        var isAuraReference = !isSpellReference
            && (SpellFieldKey.TryParseAura(normalized, out _, out spellId, out _)
                || SpellFieldKey.TryParseAuraMember(normalized, out spellId, out _));
        if (!isSpellReference && !isAuraReference)
        {
            return field;
        }

        var fieldDisplayName = ResolveConditionFieldDisplayName(normalized, spellId);
        if (!string.IsNullOrWhiteSpace(fieldDisplayName))
        {
            return $"{(isSpellReference ? "cd:" : "aura:")}{fieldDisplayName}";
        }

        var name = ResolveConditionSpellName(spellId, normalized);
        if (string.IsNullOrWhiteSpace(name))
        {
            return field;
        }

        return $"{(isSpellReference ? "cd:" : "aura:")}{name}";
    }

    private string FormatConditionSpellValueForDisplay(string value)
    {
        var normalized = value.Trim();
        if (!long.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var spellId)
            || spellId <= 0)
        {
            return value;
        }

        var name = ResolveConditionSpellName(spellId, null);
        return string.IsNullOrWhiteSpace(name) ? value : name;
    }

    private string FormatConditionItemValueForDisplay(string value)
    {
        var normalized = value.Trim();
        if (!long.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var itemId)
            || itemId <= 0)
        {
            return value;
        }

        var name = _currentClassConditionItems.FirstOrDefault(item => item.ItemId == itemId)?.Name;
        return string.IsNullOrWhiteSpace(name) ? value : name;
    }

    private string FormatBossValueForDisplay(string value)
    {
        var normalized = value.Trim();
        if (!int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bossNumber))
        {
            return value;
        }

        if (bossNumber == 0)
        {
            return "非首领战";
        }

        return BossCatalog.Load(_resolveProfile().Version).DescribeNumber(bossNumber);
    }

    private string? ResolveConditionSpellName(long spellId, string? normalizedField)
    {
        var localName = _currentClassConditionSpells
            .FirstOrDefault(spell => spell.SpellId == spellId)?.Name;
        if (!string.IsNullOrWhiteSpace(localName))
        {
            return localName;
        }

        var catalogName = Catalog.ResolveSuggestionName(spellId, null);
        if (!string.IsNullOrWhiteSpace(catalogName))
        {
            return catalogName;
        }

        if (!string.IsNullOrWhiteSpace(normalizedField))
        {
            return ResolveConditionFieldDisplayName(normalizedField, spellId);
        }

        return null;
    }

    private string? ResolveConditionFieldDisplayName(string normalizedField, long spellId)
    {
        EnsureConditionFieldValidationCatalog();
        if (!_conditionFieldDisplayNames!.TryGetValue(normalizedField, out var displayName))
        {
            return null;
        }

        var value = displayName;
        if (value.StartsWith("技能: ", StringComparison.Ordinal))
        {
            value = value["技能: ".Length..];
        }

        var idSuffix = $" / {spellId.ToString(CultureInfo.InvariantCulture)}";
        if (value.EndsWith(idSuffix, StringComparison.Ordinal))
        {
            value = value[..^idSuffix.Length];
        }

        return value.Trim();
    }

    private void OnRulesGridCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        var columnName = _rulesGrid.Columns[e.ColumnIndex].Name;
        if (columnName is "Spell" or "Unit" or "MacroCondition")
        {
            UiTheme.PaintDataGridViewComboBoxCell(_rulesGrid, e);
            return;
        }

        if (columnName == "Drag")
        {
            PaintRuleDragHandle(e);
            return;
        }

        if (columnName == RuleCommentColumnName)
        {
            PaintRuleCommentCell(e);
            return;
        }

        if (columnName is not ("MoveUp" or "MoveDown" or "Copy" or "InsertBlank" or "Delete"))
        {
            return;
        }

        var enabled = IsRuleIconEnabled(columnName, e.RowIndex);
        var color = columnName == "Delete" ? UiTheme.Danger : UiTheme.Muted;
        if (!enabled)
        {
            color = Color.FromArgb(70, color);
        }

        PaintGridIconCell(e, columnName, color);
    }

    private void PaintRuleCommentCell(DataGridViewCellPaintingEventArgs e)
    {
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
        if (e.Graphics is null || e.RowIndex < 0 || _rulesGrid.Rows[e.RowIndex].IsNewRow)
        {
            e.Handled = true;
            return;
        }

        var hasComment = !string.IsNullOrWhiteSpace(CellText(_rulesGrid.Rows[e.RowIndex], RuleCommentColumnName));
        var color = hasComment ? UiTheme.Accent : UiTheme.Muted;
        PaintGridNamedIcon(e, "Comment", color);
    }

    private void OnRulesGridCellMouseEnter(object? sender, DataGridViewCellEventArgs e)
    {
        if (_relaxedRuleView || e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        var columnName = _rulesGrid.Columns[e.ColumnIndex].Name;

        // 条件/注释列 → 手型; 拖拽手柄列 → 移动光标; 其它 → 默认。
        var isExisting = !_rulesGrid.Rows[e.RowIndex].IsNewRow;
        _rulesGrid.Cursor = columnName switch
        {
            "Condition" or RuleCommentColumnName when isExisting => Cursors.Hand,
            "Drag" when isExisting => Cursors.SizeAll,
            _ => Cursors.Default
        };

        var text = GetRuleCellToolTip(columnName, e.RowIndex, e.ColumnIndex);
        if (string.IsNullOrEmpty(text))
        {
            _rulesGridToolTip.Hide(_rulesGrid);
            return;
        }

        var cellBounds = _rulesGrid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, cutOverflow: true);
        _rulesGridToolTip.Show(text, _rulesGrid, cellBounds.Left + cellBounds.Width / 2, cellBounds.Bottom + 4);
    }

    private void OnRulesGridCellMouseLeave(object? sender, DataGridViewCellEventArgs e)
    {
        if (_relaxedRuleView)
        {
            return;
        }

        _rulesGrid.Cursor = Cursors.Default;
        _rulesGridToolTip.Hide(_rulesGrid);
    }

    // 图标列沿用原提示; 条件/技能/目标/宏条件列在文本被列宽截断或可点击时给出悬停提示。
    private string GetRuleCellToolTip(string columnName, int rowIndex, int columnIndex)
    {
        if (rowIndex >= _rulesGrid.Rows.Count || _rulesGrid.Rows[rowIndex].IsNewRow)
        {
            return string.Empty;
        }

        if (columnName == RuleCommentColumnName)
        {
            var comment = CellText(_rulesGrid.Rows[rowIndex], RuleCommentColumnName);
            return comment.Length == 0 ? "点击编辑注释" : comment;
        }

        if (AplRowError(_rulesGrid.Rows[rowIndex]) is { } callError) return callError;
        var missingFields = GetMissingConditionFields(_rulesGrid.Rows[rowIndex]);
        var missingRules = GetMissingRuleReferences(_rulesGrid.Rows[rowIndex]);
        var missingSpells = GetMissingConditionSpells(_rulesGrid.Rows[rowIndex]);
        var missingItems = GetMissingConditionItems(_rulesGrid.Rows[rowIndex]);
        if (missingFields.Count > 0 || missingRules.Count > 0 || missingSpells.Count > 0 || missingItems.Count > 0)
        {
            var messages = new List<string>();
            if (missingFields.Count > 0)
            {
                messages.Add($"条件字段不存在：{string.Join("、", missingFields)}");
                messages.Add("请先添加对应字段。");
            }

            if (missingRules.Count > 0)
                messages.Add($"引用的规则已删除、不存在或 ID 重复：{string.Join("、", missingRules)}");
            messages.AddRange(missingSpells);
            messages.AddRange(missingItems);
            return string.Join('\n', messages);
        }

        if (columnName is "MoveUp" or "MoveDown" or "Copy" or "InsertBlank" or "Delete")
        {
            return GetRuleIconToolTip(columnName, rowIndex);
        }

        if (columnName == "Drag")
        {
            return "拖动调整顺序";
        }

        if (columnName is not ("Condition" or "Spell" or "Unit" or "MacroCondition"))
        {
            return string.Empty;
        }

        var row = _rulesGrid.Rows[rowIndex];
        var text = CellText(row, columnName);
        if (columnName == "Condition")
        {
            // 提示与裁剪检测都用合成后的完整文本(含规则延迟), 与单元格显示一致。
            var metadata = GetRuleMetadata(row);
            text = DecorateCondition(
                text,
                metadata.DelayMs,
                metadata.LogicDelayMs,
                metadata.ContinueLogic,
                metadata.MatchDelayMs, metadata.HitDelayMs);
            if (text.Length == 0)
            {
                return "点击编辑条件 (当前: 始终命中)";
            }
        }

        return IsCellTextClipped(text, columnIndex) ? text : string.Empty;
    }

    private bool IsCellTextClipped(string text, int columnIndex)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var available = _rulesGrid.Columns[columnIndex].Width - 12;
        return TextRenderer.MeasureText(text, _rulesGrid.Font).Width > available;
    }

    private string GetRuleIconToolTip(string columnName, int rowIndex)
    {
        if (!IsRuleIconEnabled(columnName, rowIndex))
        {
            return string.Empty;
        }

        return columnName switch
        {
            "MoveUp" => "上移 (Alt+↑)",
            "MoveDown" => "下移 (Alt+↓)",
            "Copy" => "复制到下一行 (Ctrl+D)",
            "InsertBlank" => "在下一行添加空白条件",
            "Delete" => "删除",
            _ => string.Empty
        };
    }

    private static void PaintGridIconCell(DataGridViewCellPaintingEventArgs e, string iconName, Color color)
    {
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
        PaintGridNamedIcon(e, iconName, color);
    }

    private static void PaintGridNamedIcon(DataGridViewCellPaintingEventArgs e, string iconName, Color color)
    {
        if (e.Graphics is null)
        {
            e.Handled = true;
            return;
        }

        var size = (int)Math.Round(Math.Max(16, Math.Min(e.CellBounds.Width, e.CellBounds.Height) - 10) * 0.7f);
        UiIconCatalog.Draw(e.Graphics, iconName, new Rectangle(
            e.CellBounds.Left + (e.CellBounds.Width - size) / 2,
            e.CellBounds.Top + (e.CellBounds.Height - size) / 2,
            size,
            size), color);
        e.Handled = true;
    }

    // 新行不画拖拽抓手。
    private void PaintRuleDragHandle(DataGridViewCellPaintingEventArgs e)
    {
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
        if (e.Graphics is null || e.RowIndex < 0 || _rulesGrid.Rows[e.RowIndex].IsNewRow)
        {
            e.Handled = true;
            return;
        }

        var color = _rulesGrid.Rows[e.RowIndex].Selected ? UiTheme.Text : UiTheme.Muted;
        PaintGridNamedIcon(e, "Drag", color);
    }

    private bool IsRuleIconEnabled(string columnName, int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _rulesGrid.Rows.Count || _rulesGrid.Rows[rowIndex].IsNewRow)
        {
            return false;
        }

        return columnName switch
        {
            "MoveUp" => rowIndex > 0,
            "MoveDown" => rowIndex < LastRuleRowIndex(),
            "Copy" => true,
            "InsertBlank" => true,
            "Delete" => true,
            _ => false
        };
    }

    private void DeleteRule(int rowIndex)
    {
        _rulesGrid.EndEdit();
        var row = _rulesGrid.Rows[rowIndex];
        // 新行占位符无需删除。
        if (!row.IsNewRow)
        {
            _rulesGrid.Rows.RemoveAt(rowIndex);
        }
    }

    private void CopyRule(int rowIndex)
    {
        _rulesGrid.EndEdit();
        if (!IsExistingRuleRow(rowIndex))
        {
            return;
        }

        InsertRuleAfter(rowIndex, ReadRuleRow(_rulesGrid.Rows[rowIndex]) with { Id = Guid.NewGuid().ToString("N") });
    }

    private void InsertBlankRule(int rowIndex)
    {
        _rulesGrid.EndEdit();
        if (!IsExistingRuleRow(rowIndex))
        {
            return;
        }

        InsertRuleAfter(rowIndex, new RuleRowValues(
            true,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            null,
            null,
            null));
    }

    private void OpenConditionEditor(int rowIndex)
    {
        var row = _rulesGrid.Rows[rowIndex];
        var current = row.IsNewRow ? string.Empty : CellText(row, "Condition");
        var currentMetadata = row.IsNewRow ? new RuleRowMetadata() : GetRuleMetadata(row);
        var allowRuleSettings = !IsAplAction(CellText(row, "Spell"));
        var fields = RefreshAndBuildConditionFields(includeRuleSettings: allowRuleSettings).ToList();
        fields.AddRange(BuildRuleReferenceFields(currentMetadata.Id, current));
        var spells = RefreshAndBuildConditionSpells();
        var items = RefreshAndBuildConditionItems();

        using var editor = new ConditionEditorForm(
            fields,
            current,
            delayMs: currentMetadata.DelayMs,
            logicDelayMs: currentMetadata.LogicDelayMs,
            matchDelayMs: currentMetadata.MatchDelayMs,
            hitDelayMs: currentMetadata.HitDelayMs,
            continueLogic: currentMetadata.ContinueLogic,
            allowRuleSettings: allowRuleSettings,
            conditionFieldsProvider: () => RefreshAndBuildConditionFields(includeRuleSettings: allowRuleSettings)
                .Concat(BuildRuleReferenceFields(currentMetadata.Id, current)).ToArray(),
            spells: spells,
            conditionSpellsProvider: () => RefreshAndBuildConditionSpells(),
            items: items,
            conditionItemsProvider: () => RefreshAndBuildConditionItems(),
            numberArrayNames: _numberArrays.Select(array => array.Name).ToArray(), dataVersion: _resolveProfile().Version);
        if (editor.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        if (row.IsNewRow)
        {
            // 新行占位符不能直接赋值, 改为追加一行(条件或规则设置非空即可)。
            if (!string.IsNullOrWhiteSpace(editor.ConditionText)
                || editor.DelayMs is > 0
                || editor.LogicDelayMs is > 0
                || editor.HitDelayMs is > 0
                || editor.MatchDelayMs is > 0
                || editor.ContinueLogic is true)
            {
                var added = UiEditorHelpers.AddRowByColumnNames(_rulesGrid,
                    ("Enabled", true),
                    ("SpellIcon", null),
                    ("Spell", string.Empty),
                    ("Unit", string.Empty),
                    ("MacroCondition", string.Empty),
                    ("Condition", editor.ConditionText));
                added.Tag = new RuleRowMetadata(
                    editor.DelayMs,
                    editor.LogicDelayMs,
                    editor.ContinueLogic,
                    editor.MatchDelayMs, editor.HitDelayMs);
            }

            return;
        }

        row.Cells["Condition"].Value = editor.ConditionText;
        row.Tag = new RuleRowMetadata(editor.DelayMs, editor.LogicDelayMs, editor.ContinueLogic, editor.MatchDelayMs, editor.HitDelayMs, currentMetadata.CallTargetId, currentMetadata.CallTargetName, currentMetadata.Id);
        // 让「条件」列的表达式和规则设置立即刷新。
        _rulesGrid.InvalidateRow(rowIndex);
    }

    private void OpenRuleTextEditor(int rowIndex)
    {
        if (!IsExistingRuleRow(rowIndex))
        {
            return;
        }

        var row = _rulesGrid.Rows[rowIndex];
        using var editor = new RuleTextEditorForm(CellText(row, RuleCommentColumnName));
        if (editor.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        row.Cells[RuleCommentColumnName].Value = editor.CommentText;
        _rulesGrid.InvalidateRow(rowIndex);
    }

    // 条件字段 = 状态/技能字段 + 每个动态单位的裸名(存在)和值名称 + 动态数值。
    private IReadOnlyList<ConditionField> RefreshAndBuildConditionFields(bool includeRuleSettings = false)
    {
        // 配置可能由“更新配置”或外部文件同步在当前编辑会话中被重建；每次打开条件弹窗都读取最新目录。
        _fieldCatalog = ConditionFieldCatalog.Load(_resolveProfile().RuntimeDirectory, _resolveProfile().AddonRoot);
        InvalidateConditionFieldValidation();
        return BuildConditionFields(includeRuleSettings);
    }

    private IReadOnlyList<ConditionSpell> RefreshAndBuildConditionSpells()
    {
        ReloadCurrentClassSpellIds();
        return _currentClassConditionSpells.ToArray();
    }

    private IReadOnlyList<ConditionItem> RefreshAndBuildConditionItems()
    {
        ReloadCurrentClassSpellIds();
        return _currentClassConditionItems.ToArray();
    }

    private IReadOnlyList<ConditionField> BuildConditionFields(bool includeRuleSettings = false)
    {
        var classId = ReadMatchCombo(_classBox);
        var specId = ReadMatchCombo(_specBox);
        var fields = new List<ConditionField>(_fieldCatalog.GetFields(classId, specId));
        var seen = new HashSet<string>(fields.Select(field => field.Name), StringComparer.Ordinal);

        if (includeRuleSettings && seen.Add(BuiltinConditionFields.Delay))
        {
            fields.Add(new ConditionField(
                BuiltinConditionFields.Delay,
                "延迟 (ms)",
                ConditionFieldType.Int,
                ConditionFieldCategory.Builtin));
        }

        if (includeRuleSettings && seen.Add(BuiltinConditionFields.LogicDelay))
        {
            fields.Add(new ConditionField(
                BuiltinConditionFields.LogicDelay,
                "逻辑延迟 (ms)",
                ConditionFieldType.Int,
                ConditionFieldCategory.Builtin));
        }

        if (includeRuleSettings && seen.Add(BuiltinConditionFields.ContinueLogic))
        {
            fields.Add(new ConditionField(
                BuiltinConditionFields.ContinueLogic,
                "继续逻辑",
                ConditionFieldType.Bool,
                ConditionFieldCategory.Builtin));
        }

        if (includeRuleSettings && seen.Add(BuiltinConditionFields.HitDelay))
        {
            fields.Add(new ConditionField(BuiltinConditionFields.HitDelay, "延迟命中 (ms)",
                ConditionFieldType.Int, ConditionFieldCategory.Builtin));
        }

        if (includeRuleSettings && seen.Add(BuiltinConditionFields.MatchDelay))
        {
            fields.Add(new ConditionField(BuiltinConditionFields.MatchDelay, "持续命中 (ms)",
                ConditionFieldType.Int, ConditionFieldCategory.Builtin));
        }

        foreach (var unit in _units)
        {
            if (string.IsNullOrWhiteSpace(unit.Name))
            {
                continue;
            }

            // 裸单位名作为存在性布尔。
            if (seen.Add(unit.Name))
            {
                fields.Add(new ConditionField(unit.Name, $"{unit.Name} (存在)", ConditionFieldType.Bool, ConditionFieldCategory.DynamicUnit));
            }

            // 值名称: 导出所选单位目标字段的命名数值。
            if (!string.IsNullOrWhiteSpace(unit.ValueName) && seen.Add(unit.ValueName))
            {
                var fieldLabel = UnitSummary.DescribeTargetField(unit.TargetField);
                fields.Add(new ConditionField(
                    unit.ValueName,
                    $"{unit.ValueName} ({fieldLabel})",
                    GetUnitValueType(unit),
                    ConditionFieldCategory.DynamicUnit));
            }
        }

        foreach (var count in _counts)
        {
            if (!string.IsNullOrWhiteSpace(count.Name) && seen.Add(count.Name))
            {
                fields.Add(new ConditionField(count.Name, $"人数: {count.Name}", ConditionFieldType.Int, ConditionFieldCategory.DynamicValue));
            }
        }

        foreach (var count in _enemyCounts)
        {
            if (!string.IsNullOrWhiteSpace(count.Name) && seen.Add(count.Name))
            {
                fields.Add(new ConditionField(count.Name, $"敌人数: {count.Name}", ConditionFieldType.Int, ConditionFieldCategory.DynamicValue));
            }
        }

        foreach (var field in _averageHealthFields)
        {
            if (!string.IsNullOrWhiteSpace(field.Name) && seen.Add(field.Name))
            {
                fields.Add(new ConditionField(field.Name, $"平均血量: {field.Name}", ConditionFieldType.Int, ConditionFieldCategory.DynamicValue));
            }
        }

        foreach (var fieldName in GetAdjustmentTargetFields())
        {
            if (seen.Add(fieldName))
            {
                var custom = GetCustomAdjustmentFields().FirstOrDefault(field => field.Name == fieldName);
                fields.Add(new ConditionField(
                    fieldName,
                    custom?.DisplayName ?? $"{fieldName} (动态数值)",
                    custom?.Type ?? ConditionFieldType.Int,
                    custom?.Category ?? ConditionFieldCategory.DynamicValue,
                    CustomAssignsOne: custom?.CustomAssignsOne ?? false));
            }
        }

        return fields;
    }
}
