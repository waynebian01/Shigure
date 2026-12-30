using System.Drawing;
using System.Globalization;

namespace Core;

public sealed partial class ClassConfigEditorControl
{

    private void FillAllEditors()
    {
        _suppressUi = true;
        try
        {
            _lastStateCategory = _selectedStateCategory;
            FillStatesGrid();
            FillAurasGrid();
            FillSpellsGrid();
            FillTalentsGrid();
            FillOverridesGrid();
            FillCurrentGrid();
            FillUsableGrid();
            FillTimelineEditors();
            FillItemsGrid();
            FillEquippedItemsGrid();
            FillTotemsGrid();
            FillStatsGrid();
            FillGroupEditors();
            FillNameplateEditors();
        }
        finally
        {
            _suppressUi = false;
        }
    }

    private void FillStatesGrid()
    {
        CloseStateComboDropDown();
        _statesGrid.Rows.Clear();
        if (_currentSpec is null)
        {
            return;
        }

        var category = _selectedStateCategory;
        var storageCategory = ClassStateCatalog.GetStorageCategory(category);
        var enabledSet = (_currentSpec.NestedStates
                ? _currentSpec.CategorizedStates.GetValueOrDefault(storageCategory) ?? []
                : _currentSpec.FlatStates)
            .ToHashSet(StringComparer.Ordinal);
        var isForever = string.Equals(_resolveDataVersion(), "Forever", StringComparison.OrdinalIgnoreCase);

        foreach (var name in ClassStateCatalog.GetOrderedNames(category, _resolveDataVersion()))
        {
            if (isForever && string.Equals(name, "专精", StringComparison.Ordinal))
            {
                continue;
            }

            if (IsHiddenStateName(name))
            {
                continue;
            }

            var isFixed = string.Equals(category, ClassStateCatalog.CategoryState, StringComparison.Ordinal)
                && name is "锚点" or "职业" or "专精";
            var enabled = enabledSet.Contains(name);
            var luaKey = ClassStateCatalog.GetLuaFieldKey(category, name) ?? string.Empty;
            var row = UiEditorHelpers.AddRowByColumnNames(
                _statesGrid,
                ("Enabled", enabled),
                ("Name", name),
                ("LuaKey", luaKey));
            if (isFixed)
            {
                row.Cells["Enabled"].ReadOnly = true;
            }
        }
    }

    private void FillItemsGrid()
    {
        _itemsGrid.Rows.Clear();
        _itemsSearchBox.Clear();
        FillEquippedItemsGrid();
        FillTotemsGrid();
        FillStatsGrid();
        if (_currentSpec is null)
        {
            return;
        }

        foreach (var item in _currentSpec.Items.OrderBy(item => item.ItemId ?? long.MaxValue))
        {
            if (item.ItemId is { } itemId)
            {
                Catalog.RegisterItem(itemId, item.Name);
            }

            var rowIndex = _itemsGrid.Rows.Add(
                (item.ItemId is { } id ? Catalog.GetItem(id) : null)!,
                item.ItemId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                item.Name,
                item.HighPrecision,
                item.IsEquipped,
                "×");
            _itemsGrid.Rows[rowIndex].Tag = item;
        }

        ApplyItemsFilter();
    }

    private void UpdateItemGridIcon(DataGridViewRow row)
    {
        if (row.IsNewRow)
        {
            row.Cells["Icon"].Value = null;
            return;
        }

        var name = row.Cells["Name"].Value?.ToString();
        Image? icon = null;
        if (long.TryParse(
                row.Cells["ItemId"].Value?.ToString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var itemId)
            && itemId > 0)
        {
            Catalog.RegisterItem(itemId, name);
            icon = Catalog.GetItem(itemId);
        }

        row.Cells["Icon"].Value = icon;
    }

    private void ApplySpellsFilter()
    {
        var query = _spellsSearchBox.Text.Trim();
        _spellsGrid.ClearSelection();
        _spellsGrid.CurrentCell = null;

        foreach (DataGridViewRow row in _spellsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            row.Visible = string.IsNullOrEmpty(query) || SpellsRowMatches(row, query);
        }
    }

    private void ApplyTalentsFilter()
    {
        var query = _talentsSearchBox.Text.Trim();
        _talentsGrid.ClearSelection();
        _talentsGrid.CurrentCell = null;
        foreach (DataGridViewRow row in _talentsGrid.Rows)
            if (!row.IsNewRow)
                row.Visible = string.IsNullOrEmpty(query) || SpellsRowMatches(row, query);
    }

    private static bool SpellsRowMatches(DataGridViewRow row, string query)
        => new[] { "SpellId", "Name" }
            .Select(columnName => row.Cells[columnName].Value?.ToString() ?? string.Empty)
            .Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase));

    private void ApplyItemsFilter()
    {
        var query = _itemsSearchBox.Text.Trim();
        _itemsGrid.ClearSelection();
        _itemsGrid.CurrentCell = null;

        foreach (DataGridViewRow row in _itemsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            row.Visible = string.IsNullOrEmpty(query) || ItemsRowMatches(row, query);
        }
    }

    private static bool ItemsRowMatches(DataGridViewRow row, string query)
        => new[] { "ItemId", "Name" }
            .Select(columnName => row.Cells[columnName].Value?.ToString() ?? string.Empty)
            .Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase));



    private void ReloadStatesGrid()
    {
        CloseStateComboDropDown();
        _suppressUi = true;
        try
        {
            FillStatesGrid();
        }
        finally
        {
            _suppressUi = false;
        }
    }

    private void BindStateNameColumn(IReadOnlyList<ClassStateCatalog.StateOption> options)
    {
        _stateNameColumn.DataSource = null;
        _stateNameColumn.DataSource = options.ToList();
        _stateNameColumn.DisplayMember = nameof(ClassStateCatalog.StateOption.Display);
        _stateNameColumn.ValueMember = nameof(ClassStateCatalog.StateOption.Name);
    }

    private void EnsureStateOptionAvailable(string category, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        if (_stateNameColumn.DataSource is IEnumerable<ClassStateCatalog.StateOption> current
            && current.Any(o => string.Equals(o.Name, name, StringComparison.Ordinal)))
        {
            return;
        }

        var options = ClassStateCatalog.GetAllOptions(category, _resolveDataVersion()).ToList();
        if (!options.Any(o => string.Equals(o.Name, name, StringComparison.Ordinal)))
        {
            var optionCategory = ClassStateCatalog.FindCategory(name) ?? "未识别";
            options.Add(new ClassStateCatalog.StateOption(optionCategory, name));
        }

        BindStateNameColumn(options);
    }

    private void OnStatesGridCellClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0
            || e.ColumnIndex < 0
            || _statesGrid.Columns[e.ColumnIndex].Name != "Name")
        {
            return;
        }

        ShowStateNameDropDown(e.RowIndex, e.ColumnIndex);
    }

    private void OnStatesGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (_statesGrid.CurrentCell is not DataGridViewComboBoxCell cell
            || cell.OwningColumn?.Name != "Name"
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
        ShowStateNameDropDown(cell.RowIndex, cell.ColumnIndex);
    }

    private void ShowStateNameDropDown(int rowIndex, int columnIndex)
    {
        CloseStateComboDropDown();
        if (rowIndex < 0
            || rowIndex >= _statesGrid.Rows.Count)
        {
            return;
        }

        var row = _statesGrid.Rows[rowIndex];
        if (row.Cells[columnIndex] is not DataGridViewComboBoxCell cell)
        {
            return;
        }

        _statesGrid.CurrentCell = cell;
        var category = _selectedStateCategory;
        var current = cell.Value?.ToString()?.Trim();
        var usedNames = GetUsedStateNames(category, rowIndex);
        var options = ClassStateCatalog.GetOptions(category, _resolveDataVersion())
            .Where(option => !usedNames.Contains(option.Name) && !IsHiddenStateName(option.Name))
            .ToList();
        if (!string.IsNullOrWhiteSpace(current)
            && !options.Any(o => string.Equals(o.Name, current, StringComparison.Ordinal)))
        {
            var optionCategory = ClassStateCatalog.FindCategory(current) ?? "未识别";
            options.Insert(0, new ClassStateCatalog.StateOption(optionCategory, current));
        }

        var popupOptions = options
            .Select(option => new UiDropDownOption(option.Name, option.Display))
            .ToList();
        var cellBounds = _statesGrid.GetCellDisplayRectangle(columnIndex, rowIndex, cutOverflow: true);
        ToolStripDropDown? dropDown = null;
        dropDown = UiDropDownPopup.Show(
            _statesGrid,
            cellBounds,
            popupOptions,
            current,
            selected =>
            {
                var selectedValue = selected.Value?.ToString() ?? string.Empty;
                if (row.IsNewRow)
                {
                    var addedRow = UiEditorHelpers.AddRowByColumnNames(_statesGrid, ("Name", selectedValue), ("Delete", "×"));
                    var addedCell = addedRow.Cells[columnIndex];
                    _statesGrid.CurrentCell = addedCell;
                    _statesGrid.InvalidateCell(addedCell);
                }
                else
                {
                    cell.Value = selectedValue;
                    _statesGrid.InvalidateCell(cell);
                }

                MarkDirty();
            },
            closed: () =>
            {
                if (ReferenceEquals(_stateComboDropDown, dropDown))
                {
                    _stateComboDropDown = null;
                }
            });
        _stateComboDropDown = dropDown;
    }

    private void CloseStateComboDropDown()
    {
        var dropDown = _stateComboDropDown;
        _stateComboDropDown = null;
        dropDown?.Close(ToolStripDropDownCloseReason.AppClicked);
    }

    private HashSet<string> GetUsedStateNames(string category, int excludedRowIndex)
    {
        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        if (_currentSpec is not null)
        {
            IEnumerable<string> storedNames;
            if (_currentSpec.NestedStates)
            {
                var storageCategory = ClassStateCatalog.GetStorageCategory(category);
                storedNames = _currentSpec.CategorizedStates.GetValueOrDefault(storageCategory) ?? [];
            }
            else
            {
                storedNames = _currentSpec.FlatStates;
            }

            foreach (var name in storedNames)
            {
                // 当前分类以表格中的未保存内容为准，其它分类仍以专精数据为准。
                if (!ClassStateCatalog.IsInCategory(name, category))
                {
                    usedNames.Add(name);
                }
            }
        }

        foreach (DataGridViewRow row in _statesGrid.Rows)
        {
            if (row.IsNewRow || row.Index == excludedRowIndex)
            {
                continue;
            }

            var name = row.Cells["Name"].Value?.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(name))
            {
                usedNames.Add(name);
            }
        }

        return usedNames;
    }

    private void FillAurasGrid()
    {
        var isPlayerHarmful = _lastAuraBucket == PlayerHarmfulBucket;
        _playerDebuffPanel.Visible = isPlayerHarmful;
        _playerDebuffPanel.Enabled = _currentSpec is not null && _currentDocument?.IsModernFormat == true;
        _aurasGrid.Visible = _auraMoveButtons.Visible = !isPlayerHarmful;
        _aurasGrid.Rows.Clear();
        if (isPlayerHarmful)
        {
            for (var i = 0; i < _playerDebuffBoxes.Length; i++)
            {
                var slot = _currentSpec?.PlayerDebuffs.GetValueOrDefault(i + 1) ?? default;
                var (remaining, total, player) = _playerDebuffBoxes[i];
                remaining.Checked = slot.RemainingDuration;
                total.Checked = slot.TotalDurationTime;
                player.Checked = slot.IsPlayer;
            }
            return;
        }

        if (_currentSpec is null)
        {
            return;
        }

        foreach (var aura in GetCurrentAuraList())
        {
            var icon = GetAuraIcon(aura.SpellId, aura.SpellIds, aura.Name);

            var rowIndex = _aurasGrid.Rows.Add(
                icon!,
                aura.Name,
                aura.SpellId?.ToString(CultureInfo.InvariantCulture) ?? "",
                string.Join(", ", aura.SpellIds),
                aura.HighPrecision,
                aura.IsPlayer,
                aura.MaxApps is > 0,
                "×");
            _aurasGrid.Rows[rowIndex].Cells["MaxApps"].Tag = aura.MaxApps;
        }
    }

    private void FillTalentsGrid()
    {
        _talentsGrid.Rows.Clear();
        _talentsSearchBox.Clear();
        _traitsSpentBox.Checked = _currentSpec?.Traits?.Spent == true;
        _traitsRanksBox.Checked = _currentSpec?.Traits?.Ranks == true;
        if (_traitsOptionsPanel is not null)
        {
            _traitsOptionsPanel.Visible = true;
            UpdateTraitsOptionsCopy();
        }
        if (_currentSpec is null) return;
        foreach (var entry in _currentSpec.Talents)
        {
            Catalog.Register(entry.SpellId, entry.Name);
            UiEditorHelpers.AddRowByColumnNames(_talentsGrid,
                ("Icon", Catalog.Get(entry.SpellId)),
                ("Name", entry.Name),
                ("SpellId", entry.SpellId.ToString(CultureInfo.InvariantCulture)),
                ("Delete", "×"));
        }
    }

    private bool TryCommitTalents()
    {
        if (_currentSpec is null || _currentDocument?.IsModernFormat != true) return true;
        _talentsGrid.EndEdit();
        var entries = new List<ClassBlocksStore.TalentEntry>();
        try
        {
            foreach (DataGridViewRow row in _talentsGrid.Rows)
            {
                if (row.IsNewRow) continue;
                var name = row.Cells["Name"].Value?.ToString()?.Trim() ?? string.Empty;
                var text = row.Cells["SpellId"].Value?.ToString()?.Trim() ?? string.Empty;
                if (name.Length == 0 && text.Length == 0) continue;
                if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                    throw new InvalidDataException($"天赋第 {row.Index + 1} 行的法术 ID 必须是正整数。");
                if (name.Length == 0)
                    throw new InvalidDataException($"天赋第 {row.Index + 1} 行的名称不能为空。");
                if (entries.Any(item => item.SpellId == id))
                    throw new InvalidDataException($"天赋第 {row.Index + 1} 行的法术 ID {id} 重复。");
                if (entries.Any(item => string.Equals(item.Name, name, StringComparison.Ordinal)))
                    throw new InvalidDataException($"天赋第 {row.Index + 1} 行的名称“{name}”重复。");
                entries.Add(new ClassBlocksStore.TalentEntry { SpellId = id, Name = name });
            }
        }
        catch (InvalidDataException ex)
        {
            _statusLabel.Text = ex.Message;
            UiContentDialog.Show(ex.Message, "天赋", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        _currentSpec.Talents.Clear();
        _currentSpec.Talents.AddRange(entries);
        _currentSpec.Traits = ReadTraitsConfig();
        return true;
    }

    private void FillCurrentGrid()
    {
        _currentGrid.Rows.Clear();
        if (_currentSpec is null) return;
        foreach (var identifier in CurrentSpellLayout.Validate(_currentSpec.Current))
            UiEditorHelpers.AddRowByColumnNames(_currentGrid, ("Identifier", identifier), ("Delete", "×"));
    }

    private bool TryCommitCurrent()
    {
        if (_currentSpec is null || _currentDocument?.IsModernFormat != true) return true;
        _currentGrid.EndEdit();
        try
        {
            var values = _currentGrid.Rows.Cast<DataGridViewRow>()
                .Where(row => !row.IsNewRow)
                .Select(row => row.Cells["Identifier"].Value?.ToString()?.Trim() ?? "")
                .Where(value => value.Length > 0);
            var entries = CurrentSpellLayout.Validate(values);
            _currentSpec.Current.Clear();
            _currentSpec.Current.AddRange(entries);
            return true;
        }
        catch (InvalidDataException ex)
        {
            _statusLabel.Text = ex.Message;
            UiContentDialog.Show(ex.Message, "技能列队", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private void FillUsableGrid()
    {
        _usableGrid.Rows.Clear();
        if (_currentSpec is null) return;
        foreach (var entry in UsableSpellLayout.Validate(_currentSpec.Usable))
        {
            UiEditorHelpers.AddRowByColumnNames(
                _usableGrid,
                ("Identifier", entry.Identifier),
                ("InsufficientPower", entry.InsufficientPower),
                ("Delete", "×"));
        }
    }

    private bool TryCommitUsable()
    {
        if (_currentSpec is null || _currentDocument?.IsModernFormat != true) return true;
        _usableGrid.EndEdit();
        try
        {
            var values = _usableGrid.Rows.Cast<DataGridViewRow>()
                .Where(row => !row.IsNewRow)
                .Select(row => new UsableSpellLayout.Entry(
                    row.Cells["Identifier"].Value?.ToString()?.Trim() ?? "",
                    row.Cells["InsufficientPower"].Value is true))
                .Where(entry => entry.Identifier.Length > 0);
            var entries = UsableSpellLayout.Validate(values);
            _currentSpec.Usable.Clear();
            _currentSpec.Usable.AddRange(entries);
            return true;
        }
        catch (InvalidDataException ex)
        {
            _statusLabel.Text = ex.Message;
            UiContentDialog.Show(ex.Message, "技能可用", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private void FillOverridesGrid()
    {
        _overridesGrid.Rows.Clear();
        if (_currentSpec is null) return;
        foreach (var entry in _currentSpec.Overrides.OrderBy(entry => entry.OriginalId))
        {
            var addedRow = UiEditorHelpers.AddRowByColumnNames(_overridesGrid,
                ("Name", entry.Name),
                ("OriginalId", entry.OriginalId.ToString(CultureInfo.InvariantCulture)),
                ("Delete", "×"));
            for (var slot = 0; slot < OverrideSpellLayout.TargetCount; slot++)
                addedRow.Cells[$"Target{slot + 1}"].Value = entry.TargetIds[slot]?.ToString(CultureInfo.InvariantCulture) ?? "";
        }
    }

    private bool TryCommitOverrides()
    {
        if (_currentSpec is null || _currentDocument?.IsModernFormat != true) return true;
        _overridesGrid.EndEdit();
        var entries = new List<ClassBlocksStore.OverrideEntry>();
        try
        {
            foreach (DataGridViewRow row in _overridesGrid.Rows)
            {
                if (row.IsNewRow) continue;
                string Text(string column) => row.Cells[column].Value?.ToString()?.Trim() ?? "";
                if (Text("Name").Length == 0 && Text("OriginalId").Length == 0
                    && Enumerable.Range(1, 5).All(slot => Text($"Target{slot}").Length == 0)) continue;
                if (!long.TryParse(Text("OriginalId"), NumberStyles.None, CultureInfo.InvariantCulture, out var originalId)
                    || originalId <= 0)
                    throw new InvalidDataException($"替换技第 {row.Index + 1} 行的原始 ID 必须是正整数。");
                var entry = new ClassBlocksStore.OverrideEntry { Name = Text("Name"), OriginalId = originalId };
                for (var slot = 1; slot <= OverrideSpellLayout.TargetCount; slot++)
                {
                    var text = Text($"Target{slot}");
                    if (text.Length == 0) continue;
                    if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var targetId) || targetId <= 0)
                        throw new InvalidDataException($"替换技第 {row.Index + 1} 行的目标ID({slot}) 必须是正整数或留空。");
                    entry.TargetIds[slot - 1] = targetId;
                }
                // 单行校验在跳过空白行后仍报告真实表格行号。
                try { OverrideSpellLayout.Validate([entry]); }
                catch (InvalidDataException ex)
                {
                    throw new InvalidDataException(ex.Message.Replace("第 1 行", $"第 {row.Index + 1} 行"));
                }
                if (entries.Any(item => item.OriginalId == originalId))
                    throw new InvalidDataException($"替换技第 {row.Index + 1} 行的原始 ID {originalId} 重复。");
                if (entries.Any(item => string.Equals(item.Name, entry.Name, StringComparison.Ordinal)))
                    throw new InvalidDataException($"替换技第 {row.Index + 1} 行的名称“{entry.Name}”重复。");
                entries.Add(entry);
            }
        }
        catch (InvalidDataException ex)
        {
            _statusLabel.Text = ex.Message;
            UiContentDialog.Show(ex.Message, "替换技", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        _currentSpec.Overrides.Clear();
        _currentSpec.Overrides.AddRange(entries);
        return true;
    }

    private void FillSpellsGrid()
    {
        _spellsGrid.Rows.Clear();
        _spellsSearchBox.Clear();
        if (_currentSpec is null)
        {
            return;
        }

        foreach (var spell in _currentSpec.Spells)
        {
            Catalog.Register(spell.SpellId, spell.Name);
            var rowIndex = _spellsGrid.Rows.Add(
                Catalog.Get(spell.SpellId)!,
                spell.Name,
                spell.SpellId.ToString(CultureInfo.InvariantCulture),
                spell.HighPrecision,
                spell.Charge,
                spell.CastCount is > 0,
                spell.ShowDuration,
                spell.ForcedKnown,
                spell.InSpellBook,
                spell.UseSpellName,
                "×");
            _spellsGrid.Rows[rowIndex].Cells["CastCount"].Tag = spell.CastCount;
        }
    }

    private void UpdateAuraGridIcon(DataGridViewRow row)
    {
        if (row.IsNewRow)
        {
            row.Cells["Icon"].Value = null;
            return;
        }

        var name = row.Cells["Name"].Value?.ToString();
        var spellId = long.TryParse(
            row.Cells["SpellId"].Value?.ToString(),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var parsedSpellId)
            ? parsedSpellId
            : (long?)null;
        row.Cells["Icon"].Value = GetAuraIcon(
            spellId,
            ParseIdList(row.Cells["SpellIds"].Value?.ToString() ?? ""),
            name);
    }

    private Image? GetAuraIcon(long? spellId, IEnumerable<long> spellIds, string? name)
    {
        if (spellId is > 0)
        {
            Catalog.Register(spellId.Value, name);
            var icon = Catalog.Get(spellId.Value);
            if (icon is not null)
            {
                return icon;
            }
        }

        foreach (var candidate in spellIds)
        {
            if (candidate <= 0 || candidate == spellId)
            {
                continue;
            }

            Catalog.Register(candidate, name);
            var icon = Catalog.Get(candidate);
            if (icon is not null)
            {
                return icon;
            }
        }

        return Catalog.Get(name);
    }

    private void UpdateSpellGridIcon(DataGridViewRow row)
    {
        if (row.IsNewRow)
        {
            row.Cells["Icon"].Value = null;
            return;
        }

        var name = row.Cells["Name"].Value?.ToString();
        var icon = long.TryParse(
            row.Cells["SpellId"].Value?.ToString(),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var spellId)
            ? Catalog.Get(spellId)
            : null;
        if (spellId > 0)
        {
            Catalog.Register(spellId, name);
        }

        row.Cells["Icon"].Value = icon ?? Catalog.Get(name);
    }

    private void FillSpellsListGrid()
    {
        _spellsListHint.Text = $"来自当前职业 Lua，可编辑索引 1–{MaxEditableSpellIndex}，等级只读。";
        _spellsListGrid.Rows.Clear();
        _spellsListSearchBox.Clear();
        if (_currentDocument is null)
        {
            return;
        }

        foreach (var spell in _currentDocument.SpellsList
                     .Where(spell => spell.Index >= 1 && spell.Index <= MaxEditableSpellIndex)
                     .OrderBy(spell => spell.Index).ThenBy(spell => spell.Rank ?? 0).ThenBy(spell => spell.SpellId))
        {
            Catalog.Register(spell.SpellId, spell.Name);
            var rowIndex = _spellsListGrid.Rows.Add(
                spell.SpellId.ToString(CultureInfo.InvariantCulture),
                spell.Index.ToString(CultureInfo.InvariantCulture),
                (Catalog.Get(spell.SpellId) ?? Catalog.Get(spell.Name))!,
                spell.Name);
            _spellsListGrid.Rows[rowIndex].Tag = spell;
            _spellsListGrid.Rows[rowIndex].Cells["Rank"].Value = spell.Rank?.ToString(CultureInfo.InvariantCulture) ?? "";
        }
    }

    private void FillItemsListGrid()
    {
        _itemsListGrid.Rows.Clear();
        _itemsListSearchBox.Clear();
        if (_currentDocument is null)
        {
            return;
        }

        foreach (var item in _currentDocument.ItemsList.OrderBy(entry => entry.Index).ThenBy(entry => entry.ItemId))
        {
            Catalog.RegisterItem(item.ItemId, item.Name);
            var rowIndex = _itemsListGrid.Rows.Add(
                item.ItemId.ToString(CultureInfo.InvariantCulture),
                item.Index.ToString(CultureInfo.InvariantCulture),
                Catalog.GetItem(item.ItemId)!,
                item.Name);
            _itemsListGrid.Rows[rowIndex].Tag = item;
        }
    }

    private void ApplyItemsListFilter()
    {
        var query = _itemsListSearchBox.Text.Trim();
        _itemsListGrid.ClearSelection();
        _itemsListGrid.CurrentCell = null;

        foreach (DataGridViewRow row in _itemsListGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            row.Visible = string.IsNullOrEmpty(query) || ItemsListRowMatches(row, query);
        }
    }

    private static bool ItemsListRowMatches(DataGridViewRow row, string query)
        => new[] { "ItemId", "Index", "Name" }
            .Select(columnName => row.Cells[columnName].Value?.ToString() ?? string.Empty)
            .Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase));

    private void ApplySpellsListFilter()
    {
        var query = _spellsListSearchBox.Text.Trim();
        _spellsListGrid.ClearSelection();
        _spellsListGrid.CurrentCell = null;

        foreach (DataGridViewRow row in _spellsListGrid.Rows)
        {
            row.Visible = string.IsNullOrEmpty(query)
                          || SpellsListRowMatches(row, query);
        }
    }

    private static bool SpellsListRowMatches(DataGridViewRow row, string query)
        => new[] { "SpellId", "Index", "Name", "Rank" }
            .Select(columnName => row.Cells[columnName].Value?.ToString() ?? string.Empty)
            .Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase));



    private void FillGroupEditors()
    {
        _groupAurasGrid.Rows.Clear();
        if (_currentSpec?.Group is { } group)
        {
            _groupEnabledBox.Checked = group.GroupSwitch;
            _groupHasHealthBox.Checked = true;
            _groupHasRoleBox.Checked = true;
            _groupHasAssistableBox.Checked = true;
            foreach (var (field, box) in _groupDispelBoxes)
                box.Checked = group.State.Contains(field);
            _groupHasClassBox.Checked = group.State.Contains("class");
            for (var i = 0; i < _groupDebuffBoxes.Length; i++)
            {
                var slot = group.Debuffs.GetValueOrDefault(i + 1);
                var (remaining, total, icon, player) = _groupDebuffBoxes[i];
                remaining.Checked = slot.RemainingDuration;
                total.Checked = slot.TotalDurationTime;
                icon.Checked = slot.Icon;
                player.Checked = slot.IsPlayer;
            }
            foreach (var aura in group.Auras)
            {
                var icon = GetAuraIcon(aura.SpellId, aura.SpellIds, aura.Name);
                var rowIndex = _groupAurasGrid.Rows.Add(
                    icon!,
                    aura.Name,
                    aura.SpellId?.ToString(CultureInfo.InvariantCulture) ?? "",
                    aura.HighPrecision,
                    aura.MaxApps is > 0,
                    string.Join(", ", aura.SpellIds),
                    "×");
                _groupAurasGrid.Rows[rowIndex].Cells["MaxApps"].Tag = aura.MaxApps;
            }
        }
        else
        {
            _groupEnabledBox.Checked = false;
            _groupHasHealthBox.Checked = false;
            _groupHasRoleBox.Checked = false;
            foreach (var box in _groupDispelBoxes.Values) box.Checked = false;
            _groupHasClassBox.Checked = false;
            _groupHasAssistableBox.Checked = false;
            foreach (var (remaining, total, icon, player) in _groupDebuffBoxes)
            {
                remaining.Checked = false;
                total.Checked = false;
                icon.Checked = false;
                player.Checked = false;
            }
        }

        UpdateGroupEditorsEnabled();
    }

    private void UpdateGroupEditorsEnabled()
    {
        var enabled = _groupEnabledBox.Checked;
        _groupHasHealthBox.Checked = enabled;
        _groupHasRoleBox.Checked = enabled;
        _groupHasAssistableBox.Checked = enabled;
        _groupHasHealthBox.Enabled = false;
        _groupHasRoleBox.Enabled = false;
        _groupHasAssistableBox.Enabled = false;
        foreach (var box in _groupDispelBoxes.Values) box.Enabled = enabled;
        _groupHasClassBox.Enabled = enabled;
        foreach (var (remaining, total, icon, player) in _groupDebuffBoxes)
        {
            remaining.Enabled = enabled;
            total.Enabled = enabled;
            icon.Enabled = enabled;
            player.Enabled = enabled;
        }
        _groupAurasGrid.Enabled = enabled;
        _groupAurasGrid.ReadOnly = !enabled;
        UpdateGroupPixelSummary();
    }

    private void UpdateGroupPixelSummary()
    {
        if (!_groupEnabledBox.Checked)
        {
            _groupPixelSummary.Text = "未启用";
            return;
        }
        var fields = (_groupHasRoleBox.Checked ? 1 : 0)
            + _groupDispelBoxes.Values.Count(box => box.Checked)
            + (_groupHasClassBox.Checked ? 1 : 0)
            + (_groupHasAssistableBox.Checked ? 1 : 0);
        foreach (var (remaining, total, icon, _) in _groupDebuffBoxes)
        {
            if (remaining.Checked) fields++;
            if (total.Checked) fields++;
            if (icon.Checked) fields += 2;
        }
        foreach (DataGridViewRow row in _groupAurasGrid.Rows)
        {
            if (!row.IsNewRow
                && ((long.TryParse(row.Cells["SpellId"].Value?.ToString(), out var id) && id > 0)
                    || ParseIdList(row.Cells["SpellIds"].Value?.ToString() ?? string.Empty).Any()))
            {
                fields++;
                if (row.Cells["MaxApps"].Value is true)
                {
                    fields++;
                }
            }
        }
        _groupPixelSummary.Text = $"独立队伍行（第 3 行 / Row 2）{Environment.NewLine}"
            + $"160 生命格 + 每人 {fields} 格{Environment.NewLine}"
            + $"{GroupStateLayout.SlotCount} 人共 {GroupStateLayout.SlotCount * fields} / {MainPixelLayout.MaxCapacity} 格";
    }

    private List<ClassBlocksStore.AuraEntry> GetCurrentAuraList()
        => ResolveAuraList(_lastAuraBucket);

    private List<ClassBlocksStore.AuraEntry> ResolveAuraList(string key)
    {
        if (_currentSpec is null)
        {
            return [];
        }

        return key switch
        {
            "target.harmful" => _currentSpec.TargetHarmfulAuras,
            "target.helpful" => _currentSpec.TargetHelpfulAuras,
            "focus.harmful" => _currentSpec.FocusHarmfulAuras,
            "focus.helpful" => _currentSpec.FocusHelpfulAuras,
            "boss1.harmful" => _currentSpec.Boss1HarmfulAuras,
            "boss2.harmful" => _currentSpec.Boss2HarmfulAuras,
            "boss3.harmful" => _currentSpec.Boss3HarmfulAuras,
            "boss4.harmful" => _currentSpec.Boss4HarmfulAuras,
            "boss5.harmful" => _currentSpec.Boss5HarmfulAuras,
            _ => _currentSpec.PlayerAuras
        };
    }



    private void HandleDeleteClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (sender is not DataGridView grid || e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        if (grid.Columns[e.ColumnIndex].Name != "Delete")
        {
            return;
        }

        if (grid.Rows[e.RowIndex].IsNewRow)
        {
            return;
        }

        grid.Rows.RemoveAt(e.RowIndex);
        MarkDirty();
    }

    private void HandleSpellsListCellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (sender is not DataGridView grid
            || e.RowIndex < 0
            || e.ColumnIndex < 0)
        {
            return;
        }

        var row = grid.Rows[e.RowIndex];
        if (row.IsNewRow || row.Tag is not ClassBlocksStore.SpellsListEntry entry)
        {
            return;
        }

        if (grid.Columns[e.ColumnIndex].Name == "AddToCooldown")
        {
            AddSpellListEntryToCooldown(row, entry);
            return;
        }

        if (grid.Columns[e.ColumnIndex].Name != "Delete")
        {
            return;
        }

        if (_currentDocument is not null)
        {
            if (entry.OriginalSpellId > 0)
            {
                _currentDocument.DeletedSpellsListOriginalIds.Add(entry.OriginalSpellId);
            }

            _currentDocument.SpellsList.Remove(entry);
        }

        grid.Rows.RemoveAt(e.RowIndex);
        MarkDirty();
    }

    private void HandleItemsListCellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (sender is not DataGridView grid
            || e.RowIndex < 0
            || e.ColumnIndex < 0)
        {
            return;
        }

        var row = grid.Rows[e.RowIndex];
        if (row.IsNewRow || row.Tag is not ClassBlocksStore.ItemsListEntry entry)
        {
            return;
        }

        if (grid.Columns[e.ColumnIndex].Name == "AddToCooldown")
        {
            AddItemsListEntryToCooldown(row, entry);
            return;
        }

        if (grid.Columns[e.ColumnIndex].Name != "Delete")
        {
            return;
        }

        if (_currentDocument is not null)
        {
            if (entry.OriginalItemId > 0)
            {
                _currentDocument.DeletedItemsListOriginalIds.Add(entry.OriginalItemId);
            }

            _currentDocument.ItemsList.Remove(entry);
        }

        grid.Rows.RemoveAt(e.RowIndex);
        MarkDirty();
    }

    private void AddSpellListEntryToCooldown(
        DataGridViewRow sourceRow,
        ClassBlocksStore.SpellsListEntry sourceEntry)
    {
        if (_currentSpec is null)
        {
            UiContentDialog.Show("请先选择一个专精。", "技能冷却", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _spellsListGrid.EndEdit();
        if (!TryValidateSpellsList(out var validationError))
        {
            UiContentDialog.Show(validationError, "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        WriteBackSpellsList();
        if (GridContainsId(_spellsGrid, "SpellId", sourceEntry.SpellId))
        {
            UiContentDialog.Show(
                $"该技能已存在于冷却列表：{sourceEntry.Name}（{sourceEntry.SpellId}）",
                "技能冷却",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        var entry = new ClassBlocksStore.SpellEntry
        {
            SpellId = sourceEntry.SpellId,
            Name = sourceEntry.Name
        };
        _currentSpec.Spells.Add(entry);

        _suppressUi = true;
        try
        {
            _spellsGrid.Rows.Add(
                (Catalog.Get(entry.SpellId) ?? Catalog.Get(entry.Name))!,
                entry.Name,
                entry.SpellId.ToString(CultureInfo.InvariantCulture),
                false,
                false,
                false,
                false,
                false,
                false,
                false,
                "×");
        }
        finally
        {
            _suppressUi = false;
        }

        sourceRow.Selected = true;
        MarkDirty();
    }

    private void AddItemsListEntryToCooldown(
        DataGridViewRow sourceRow,
        ClassBlocksStore.ItemsListEntry sourceEntry)
    {
        if (_currentSpec is null)
        {
            UiContentDialog.Show("请先选择一个专精。", "物品冷却", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _itemsListGrid.EndEdit();
        if (!TryValidateItemsList(out var validationError))
        {
            UiContentDialog.Show(validationError, "物品列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        WriteBackItemsList();
        if (GridContainsId(_itemsGrid, "ItemId", sourceEntry.ItemId))
        {
            UiContentDialog.Show(
                $"该物品已存在于冷却列表：{sourceEntry.Name}（{sourceEntry.ItemId}）",
                "物品冷却",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        _itemsGrid.EndEdit();
        WriteBackItems();
        var entry = new ClassBlocksStore.ItemEntry
        {
            ItemId = sourceEntry.ItemId,
            Name = sourceEntry.Name,
            IsEquipped = false
        };
        _currentSpec.Items.Add(entry);

        int rowIndex;
        _suppressUi = true;
        try
        {
            rowIndex = _itemsGrid.Rows.Add(
                Catalog.GetItem(sourceEntry.ItemId)!,
                sourceEntry.ItemId.ToString(CultureInfo.InvariantCulture),
                sourceEntry.Name,
                false,
                false,
                "×");
        }
        finally
        {
            _suppressUi = false;
        }

        if (!TryValidateItems(out validationError))
        {
            _currentSpec.Items.Remove(entry);
            _suppressUi = true;
            try
            {
                _itemsGrid.Rows.RemoveAt(rowIndex);
            }
            finally
            {
                _suppressUi = false;
            }

            UiContentDialog.Show(validationError, "物品冷却", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        sourceRow.Selected = true;
        MarkDirty();
    }

    private static bool GridContainsId(DataGridView grid, string columnName, long id)
    {
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (!row.IsNewRow
                && long.TryParse(
                    row.Cells[columnName].Value?.ToString()?.Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var candidate)
                && candidate == id)
            {
                return true;
            }
        }

        return false;
    }

}

