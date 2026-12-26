using System.Drawing;
using System.Globalization;

namespace Core;

public sealed partial class ClassConfigEditorControl
{

    private void CommitCurrentSpecFromUi()
    {
        if (_currentSpec is null || _currentDocument is null || !_currentDocument.IsModernFormat)
        {
            return;
        }

        _itemsGrid.EndEdit();
        _equippedItemsGrid.EndEdit();
        _totemsGrid.EndEdit();
        _statsGrid.EndEdit();
        _spellsGrid.EndEdit();
        _aurasGrid.EndEdit();
        NormalizeFixedStateNames(_currentSpec);
        WriteBackStatesCategory(_lastStateCategory);

        WriteBackAuras(_lastAuraBucket);
        WriteBackSpells();
        WriteBackItems();
        WriteBackEquippedItems();
        WriteBackTotems();
        WriteBackStats();
        WriteBackGroup();
        WriteBackNameplates();
    }

    private void SynchronizeSpellGroup(int rowIndex, int columnIndex)
    {
        if (!IsForever || columnIndex < 0) return;
        var row = _spellsListGrid.Rows[rowIndex];
        if (row.Tag is not ClassBlocksStore.SpellsListEntry entry) return;
        var columnName = _spellsListGrid.Columns[columnIndex].Name;
        if (columnName is not ("Index" or "Name")) return;
        var text = row.Cells[columnName].Value?.ToString()?.Trim() ?? "";
        var newIndex = entry.Index;
        if (columnName == "Index" && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out newIndex)
            || newIndex < 1 || newIndex > MaxEditableSpellIndex)) return;
        if (columnName == "Name" && text.Length == 0) return;
        var groupIndex = entry.Index;
        var groupName = entry.Name;
        if (columnName == "Index" && _spellsListGrid.Rows.Cast<DataGridViewRow>().Any(peer =>
                peer.Tag is ClassBlocksStore.SpellsListEntry item && item.Index != groupIndex
                && int.TryParse(peer.Cells["Index"].Value?.ToString(), out var peerIndex)
                && peerIndex == newIndex)) return;
        _synchronizingSpellGroup = true;
        try
        {
            foreach (DataGridViewRow peer in _spellsListGrid.Rows)
            {
                if (peer.Tag is not ClassBlocksStore.SpellsListEntry item
                    || item.Index != groupIndex || item.Name != groupName) continue;
                peer.Cells[columnName].Value = text;
                if (columnName == "Index") item.Index = newIndex;
                else item.Name = text;
                UpdateSpellGridIcon(peer);
            }
        }
        finally { _synchronizingSpellGroup = false; }
    }

    private void WriteBackSpellsList()
    {
        if (_currentDocument is null)
        {
            return;
        }

        foreach (DataGridViewRow row in _spellsListGrid.Rows)
        {
            if (row.Tag is not ClassBlocksStore.SpellsListEntry entry)
            {
                continue;
            }

            entry.SpellId = long.Parse(
                row.Cells["SpellId"].Value?.ToString()?.Trim() ?? "",
                NumberStyles.None,
                CultureInfo.InvariantCulture);
            entry.Index = int.Parse(
                row.Cells["Index"].Value?.ToString()?.Trim() ?? "",
                NumberStyles.None,
                CultureInfo.InvariantCulture);
            entry.Name = row.Cells["Name"].Value?.ToString()?.Trim() ?? "";
        }
    }

    private void WriteBackItemsList()
    {
        if (_currentDocument is null)
        {
            return;
        }

        foreach (DataGridViewRow row in _itemsListGrid.Rows)
        {
            if (row.IsNewRow || row.Tag is not ClassBlocksStore.ItemsListEntry entry)
            {
                continue;
            }

            if (!long.TryParse(
                    row.Cells["ItemId"].Value?.ToString()?.Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var itemId))
            {
                continue;
            }

            entry.ItemId = itemId;
            if (int.TryParse(
                    row.Cells["Index"].Value?.ToString()?.Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var index))
            {
                entry.Index = index;
            }

            entry.Name = row.Cells["Name"].Value?.ToString()?.Trim() ?? "";
        }
    }



    private bool TryValidateSpellsList(out string error)
    {
        error = string.Empty;
        if (_currentDocument is null)
        {
            return true;
        }

        var editedIds = new HashSet<long>();
        foreach (DataGridViewRow row in _spellsListGrid.Rows)
        {
            var rowNumber = row.Index + 1;
            if (!long.TryParse(row.Cells["SpellId"].Value?.ToString()?.Trim(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var spellId)
                || spellId <= 0)
            {
                error = $"技能列表第 {rowNumber} 行的法术 ID 必须是正整数。";
                return false;
            }

            if (!int.TryParse(row.Cells["Index"].Value?.ToString()?.Trim(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var index)
                || index < 1 || index > MaxEditableSpellIndex)
            {
                error = $"技能列表第 {rowNumber} 行的索引必须是 1–{MaxEditableSpellIndex} 的整数。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(row.Cells["Name"].Value?.ToString()))
            {
                error = $"技能列表第 {rowNumber} 行的名称不能为空。";
                return false;
            }

            if (!editedIds.Add(spellId))
            {
                error = $"技能列表中的法术 ID {spellId} 重复。";
                return false;
            }
        }

        var hiddenIds = _currentDocument.SpellsList
            .Where(entry => entry.Index < 1 || entry.Index > MaxEditableSpellIndex)
            .Select(entry => entry.SpellId)
            .ToHashSet();
        var conflictId = editedIds.FirstOrDefault(hiddenIds.Contains);
        if (conflictId != 0)
        {
            error = $"法术 ID {conflictId} 已被技能列表中不可编辑索引的条目使用。";
            return false;
        }

        if (IsForever)
        {
            var conflict = _spellsListGrid.Rows.Cast<DataGridViewRow>()
                .GroupBy(row => int.Parse(row.Cells["Index"].Value!.ToString()!, CultureInfo.InvariantCulture))
                .FirstOrDefault(group => group.Select(row => row.Cells["Name"].Value?.ToString()?.Trim())
                    .Distinct(StringComparer.Ordinal).Count() > 1);
            if (conflict is not null)
            {
                error = $"索引 {conflict.Key} 已被不同技能使用，请为技能组选择空闲索引。";
                return false;
            }
        }

        return true;
    }

    private bool TryValidateItemsList(out string error)
    {
        error = string.Empty;
        if (_currentDocument is null)
        {
            return true;
        }

        var itemIds = new HashSet<long>();
        var indices = new HashSet<int>();
        foreach (DataGridViewRow row in _itemsListGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var rowNumber = row.Index + 1;
            if (!long.TryParse(row.Cells["ItemId"].Value?.ToString()?.Trim(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var itemId)
                || itemId <= 0)
            {
                error = $"物品列表第 {rowNumber} 行 itemId 必须是正整数。";
                return false;
            }

            if (!int.TryParse(row.Cells["Index"].Value?.ToString()?.Trim(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var index)
                || index <= 0)
            {
                error = $"物品列表第 {rowNumber} 行的索引必须是正整数。";
                return false;
            }

            var name = row.Cells["Name"].Value?.ToString()?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                error = $"物品列表第 {rowNumber} 行名称不能为空。";
                return false;
            }

            if (!itemIds.Add(itemId))
            {
                error = $"物品列表 itemId {itemId} 重复。";
                return false;
            }

            if (!indices.Add(index))
            {
                error = $"物品列表索引 {index} 重复。";
                return false;
            }
        }

        return true;
    }

    private bool TryValidateNameplates(out string error)
    {
        error = string.Empty;
        if (_currentDocument is null)
        {
            return true;
        }

        foreach (var (specId, spec) in _currentDocument.Specs.OrderBy(pair => pair.Key))
        {
            if (spec.Nameplates is not { } nameplates)
            {
                continue;
            }

            for (var index = 0; index < nameplates.Auras.Count; index++)
            {
                var aura = nameplates.Auras[index];
                if (aura.SpellId is not > 0 && aura.SpellIds.Count == 0)
                {
                    error = $"专精 {specId} 的姓名板光环第 {index + 1} 行缺少有效 spellId。";
                    return false;
                }
            }
        }

        return true;
    }

    private bool TryValidateSpellNames(out string error)
    {
        error = string.Empty;
        if (_currentDocument is null) return true;
        foreach (var (specId, spec) in _currentDocument.Specs.OrderBy(pair => pair.Key))
        {
            for (var i = 0; i < spec.Spells.Count; i++)
            {
                var spell = spec.Spells[i];
                if (spell.UseSpellName && string.IsNullOrWhiteSpace(spell.Name))
                {
                    error = $"专精 {specId} 的技能冷却第 {i + 1} 行已启用使用名称，请填写技能名称。";
                    return false;
                }
            }
        }
        return true;
    }

    private bool TryValidateItems(out string error)
    {
        error = string.Empty;
        if (_currentDocument is null)
        {
            return true;
        }

        foreach (var (specId, spec) in _currentDocument.Specs.OrderBy(pair => pair.Key))
        {
            if (spec.Items.Count == 0)
            {
                continue;
            }

            var itemIds = new HashSet<long>();
            var itemNames = new HashSet<string>(StringComparer.Ordinal);
            var bareNames = new HashSet<string>(StringComparer.Ordinal);
            if (spec.NestedStates)
            {
                foreach (var category in new[]
                         {
                             ClassStateCatalog.CategoryState,
                             ClassStateCatalog.CategorySpecial,
                             ClassStateCatalog.CategoryResource,
                             ClassStateCatalog.CategoryRegion,
                             ClassStateCatalog.CategoryConfig
                         })
                {
                    foreach (var name in spec.CategorizedStates.GetValueOrDefault(category) ?? [])
                    {
                        bareNames.Add(name);
                    }
                }
            }
            else
            {
                bareNames.UnionWith(spec.FlatStates);
            }

            for (var index = 0; index < spec.Items.Count; index++)
            {
                var item = spec.Items[index];
                var rowNumber = index + 1;
                if (item.ItemId is not { } itemId || itemId <= 0)
                {
                    error = $"专精 {specId} 的物品第 {rowNumber} 行 itemId 必须是正整数。";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(item.Name))
                {
                    error = $"专精 {specId} 的物品第 {rowNumber} 行名称不能为空。";
                    return false;
                }

                if (!itemIds.Add(itemId))
                {
                    error = $"专精 {specId} 的物品 itemId {itemId} 重复。";
                    return false;
                }

                if (!itemNames.Add(item.Name))
                {
                    error = $"专精 {specId} 的物品名称“{item.Name}”重复。";
                    return false;
                }

                if (bareNames.Contains(item.Name))
                {
                    error = $"专精 {specId} 的物品名称“{item.Name}”与状态、特殊、能量、区域或配置开关字段重名。";
                    return false;
                }
            }
        }

        return true;
    }

    private void WriteBackStatesCategory(string category)
    {
        if (_currentSpec is null)
        {
            return;
        }

        var storageCategory = ClassStateCatalog.GetStorageCategory(category);
        List<string> list;
        if (_currentSpec.NestedStates)
        {
            if (!_currentSpec.CategorizedStates.TryGetValue(storageCategory, out list!))
            {
                list = new List<string>();
                _currentSpec.CategorizedStates[storageCategory] = list;
            }
        }
        else
        {
            list = _currentSpec.FlatStates;
        }

        var enabledNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (DataGridViewRow row in _statesGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var name = row.Cells["Name"].Value?.ToString()?.Trim();
            var isChecked = row.Cells["Enabled"].Value is true;
            if (!string.IsNullOrWhiteSpace(name) && isChecked)
            {
                enabledNames.Add(name);
            }
        }

        // 保留当前分类下已有的固定隐藏字段（如锚点/职业/无限服专精）以及固定顺序
        foreach (var existing in list)
        {
            if (IsHiddenStateName(existing)
                || (string.Equals(category, ClassStateCatalog.CategoryState, StringComparison.Ordinal)
                    && existing is "锚点" or "职业" or "专精"))
            {
                enabledNames.Add(existing);
            }
        }

        var ordered = ClassStateCatalog.GetOrderedNames(category)
            .Where(enabledNames.Contains)
            .ToList();

        if (_currentSpec.NestedStates)
        {
            list.Clear();
            list.AddRange(ordered);
        }
        else
        {
            var insertIndex = list.FindIndex(name =>
                ClassStateCatalog.IsInCategory(name, category)
                && !IsHiddenStateName(name));
            if (insertIndex < 0)
            {
                var anchorIndex = string.Equals(category, ClassStateCatalog.CategoryState, StringComparison.Ordinal)
                    ? list.FindLastIndex(IsHiddenStateName)
                    : -1;
                insertIndex = anchorIndex >= 0 ? anchorIndex + 1 : list.Count;
            }

            list.RemoveAll(name =>
                ClassStateCatalog.IsInCategory(name, category)
                && !IsHiddenStateName(name));
            list.InsertRange(Math.Min(insertIndex, list.Count), ordered);
        }
    }

    private void WriteBackAuras(string bucketKey)
    {
        if (_currentSpec is null)
        {
            return;
        }

        if (bucketKey == PlayerHarmfulBucket)
        {
            var slots = _currentSpec.PlayerDebuffs;
            slots.Clear();
            for (var i = 0; i < _playerDebuffBoxes.Length; i++)
            {
                var (remaining, total, player) = _playerDebuffBoxes[i];
                var slot = new PlayerDebuffSlot(remaining.Checked, total.Checked, player.Checked);
                if (slot != default) slots.Add(i + 1, slot);
            }
            return;
        }

        var list = ResolveAuraList(bucketKey);
        list.Clear();
        foreach (DataGridViewRow row in _aurasGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var name = row.Cells["Name"].Value?.ToString()?.Trim() ?? "";
            var spellIdsText = row.Cells["SpellIds"].Value?.ToString()?.Trim() ?? "";
            var spellIdText = row.Cells["SpellId"].Value?.ToString()?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(spellIdText) && string.IsNullOrWhiteSpace(spellIdsText))
            {
                continue;
            }

            var entry = new ClassBlocksStore.AuraEntry
            {
                HighPrecision = row.Cells["HighPrecision"].Value is true,
                Name = name,
                IsPlayer = row.Cells["IsPlayer"].Value is true
            };
            foreach (var id in ParseIdList(spellIdsText))
            {
                entry.SpellIds.Add(id);
            }

            if (long.TryParse(spellIdText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sid))
            {
                entry.SpellId = sid;
            }

            entry.MaxApps = ReadEnabledNumber(row, "MaxApps");

            list.Add(entry);
        }
    }

    // 内部快照仍用 1 表示启用；写回 Lua 时统一序列化为 true。
    private static int? ReadEnabledNumber(DataGridViewRow row, string columnName)
    {
        var cell = row.Cells[columnName];
        if (cell.Value is not true)
        {
            return null;
        }

        return cell.Tag is int original && original > 0 ? original : 1;
    }

    private void WriteBackItems()
    {
        if (_currentSpec is null)
        {
            return;
        }

        _currentSpec.Items.Clear();
        foreach (DataGridViewRow row in _itemsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var idText = row.Cells["ItemId"].Value?.ToString()?.Trim();
            var name = row.Cells["Name"].Value?.ToString()?.Trim() ?? string.Empty;
            long? itemId = long.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedId)
                ? parsedId
                : null;
            if (itemId is not null || name.Length > 0)
            {
                _currentSpec.Items.Add(new ClassBlocksStore.ItemEntry
                {
                    HighPrecision = row.Cells["HighPrecision"].Value is true,
                    ItemId = itemId,
                    Name = name,
                    IsEquipped = row.Cells["IsEquipped"].Value is true
                });
            }
        }
    }

    private void WriteBackSpells()
    {
        if (_currentSpec is null)
        {
            return;
        }

        _currentSpec.Spells.Clear();
        foreach (DataGridViewRow row in _spellsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var spellIdText = row.Cells["SpellId"].Value?.ToString()?.Trim() ?? "";
            if (!long.TryParse(spellIdText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var spellId))
            {
                continue;
            }

            var entry = new ClassBlocksStore.SpellEntry
            {
                HighPrecision = row.Cells["HighPrecision"].Value is true,
                SpellId = spellId,
                Name = row.Cells["Name"].Value?.ToString()?.Trim() ?? "",
                Charge = row.Cells["Charge"].Value is true,
                ShowDuration = row.Cells["ShowDuration"].Value is true,
                ForcedKnown = row.Cells["ForcedKnown"].Value is true,
                InSpellBook = row.Cells["InSpellBook"].Value is true,
                UseSpellName = row.Cells["UseSpellName"].Value is true
            };
            entry.CastCount = ReadEnabledNumber(row, "CastCount");

            _currentSpec.Spells.Add(entry);
        }
    }

    private void WriteBackGroup()
    {
        if (_currentSpec is null)
        {
            return;
        }

        if (!_groupEnabledBox.Checked)
        {
            if (_currentSpec.Group is { } existingGroup)
            {
                existingGroup.GroupSwitch = false;
            }
            return;
        }

        var group = new ClassBlocksStore.GroupBlocks { GroupSwitch = true };
        var enabledFields = new Dictionary<string, bool>
        {
            ["health"] = true,
            ["healthMax"] = true,
            ["incomingHeals"] = true,
            ["healAbsorbs"] = true,
            ["role"] = true,
            ["class"] = _groupHasClassBox.Checked
        };
        foreach (var (field, box) in _groupDispelBoxes) enabledFields[field] = box.Checked;
        // 保留配置中的 state 顺序；新启用的字段追加到末尾。
        foreach (var field in (_currentSpec.Group?.State ?? []).Concat(GroupStateLayout.SupportedFields).Distinct())
        {
            if (enabledFields.TryGetValue(field, out var enabled) && enabled) group.State.Add(field);
        }
        for (var i = 0; i < _groupDebuffBoxes.Length; i++)
        {
            var (remaining, total, icon, player) = _groupDebuffBoxes[i];
            var slot = new GroupDebuffSlot(remaining.Checked, total.Checked, icon.Checked, player.Checked);
            if (slot != default) group.Debuffs.Add(i + 1, slot);
        }

        foreach (DataGridViewRow row in _groupAurasGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var entry = new ClassBlocksStore.GroupAuraEntry
            {
                HighPrecision = row.Cells["HighPrecision"].Value is true,
                Name = row.Cells["Name"].Value?.ToString()?.Trim() ?? "",
                MaxApps = ReadEnabledNumber(row, "MaxApps")
            };
            var spellIdsText = row.Cells["SpellIds"].Value?.ToString()?.Trim() ?? "";
            foreach (var id in ParseIdList(spellIdsText))
            {
                entry.SpellIds.Add(id);
            }

            if (long.TryParse(row.Cells["SpellId"].Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sid))
            {
                entry.SpellId = sid;
            }

            if (entry.SpellId is > 0 || entry.SpellIds.Count > 0)
            {
                group.Auras.Add(entry);
            }
        }

        _currentSpec.Group = group;
    }

    private void WriteBackNameplates()
    {
        if (_currentSpec is null)
        {
            return;
        }

        if (!_nameplateEnabledBox.Checked)
        {
            _currentSpec.Nameplates = null;
            return;
        }

        // 保留其他专精的原配置，奇袭按独立卡片写回类型开关。
        var nameplates = new ClassBlocksStore.NameplateBlocks
        {
            ImprovedGarrote = SupportsNameplateImprovedGarrote
                ? _nameplateImprovedGarroteBox.Checked
                : _currentSpec.Nameplates?.ImprovedGarrote,
            Threat = _nameplateThreatBox.Checked,
            CastSpell = _nameplateCastSpellBox.Checked,
            CastCountdown = _nameplateCastCountdownBox.Checked,
            Target = _nameplateTargetBox.Checked
        };
        foreach (DataGridViewRow row in _nameplateAurasGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var name = row.Cells["Name"].Value?.ToString()?.Trim() ?? string.Empty;
            var spellIdsText = row.Cells["SpellIds"].Value?.ToString()?.Trim() ?? string.Empty;
            var entry = new ClassBlocksStore.AuraEntry
            {
                HighPrecision = row.Cells["HighPrecision"].Value is true,
                Name = name,
                IsPlayer = row.Cells["IsPlayer"].Value is true,
                MaxApps = ReadEnabledNumber(row, "MaxApps")
            };
            foreach (var id in ParseIdList(spellIdsText))
            {
                entry.SpellIds.Add(id);
            }

            if (long.TryParse(row.Cells["SpellId"].Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var spellId)
                && spellId > 0)
            {
                entry.SpellId = spellId;
            }

            if (entry.SpellId is not > 0 && entry.SpellIds.Count == 0)
            {
                continue;
            }

            nameplates.Auras.Add(entry);
        }

        _currentSpec.Nameplates = nameplates;
    }

    private async Task SaveAndUpdateAsync()
    {
        if (_currentDocument is null || _currentClassId is null)
        {
            UiContentDialog.Show("请先选择一个职业文件。", "配置", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!_currentDocument.IsModernFormat)
        {
            UiContentDialog.Show("旧版稀疏索引格式暂不支持保存。", "配置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var localSaved = false;
        try
        {
            _spellsListGrid.EndEdit();
            _itemsListGrid.EndEdit();
            _statesGrid.EndEdit();
            _spellsGrid.EndEdit();
            _itemsGrid.EndEdit();
            _equippedItemsGrid.EndEdit();
            _totemsGrid.EndEdit();
            _statsGrid.EndEdit();
            if (!TryCommitTalents() || !TryCommitOverrides() || !TryCommitCurrent()) return;
            if (!TryValidateSpellsList(out var validationError))
            {
                UiContentDialog.Show(validationError, "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _statusLabel.Text = validationError;
                return;
            }

            if (!TryValidateItemsList(out validationError))
            {
                UiContentDialog.Show(validationError, "物品列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _statusLabel.Text = validationError;
                return;
            }

            // 切换分类前把当前状态表写回。
            CommitCurrentSpecFromUi();
            if (!TryValidateSpellNames(out validationError))
            {
                UiContentDialog.Show(validationError, "技能冷却", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _statusLabel.Text = validationError;
                return;
            }
            if (!TryValidateNameplates(out validationError))
            {
                UiContentDialog.Show(validationError, "姓名板", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _statusLabel.Text = validationError;
                return;
            }
            if (!TryValidateItems(out validationError))
            {
                UiContentDialog.Show(validationError, "物品冷却", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _statusLabel.Text = validationError;
                return;
            }

            WriteBackSpellsList();
            WriteBackItemsList();
            ClassBlocksStore.Save(_currentDocument);
            localSaved = true;
            SetDirty(false);
            _statusLabel.Text = "本地 Lua 已保存，正在更新配置并同步游戏…";
            var updateResult = await _updateConfigAsync(_currentDocument.FilePath, _currentClassId.Value);
            if (IsDisposed)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(updateResult.AddonSyncIssue))
            {
                _statusLabel.Text = "本地已保存并更新配置，但游戏同步失败";
                UiContentDialog.Show(
                    $"本地 Lua、该职业的 {updateResult.SavedModuleCount} 个模块及 config/keymap 已保存，"
                    + $"但游戏插件同步未完成：\n{updateResult.AddonSyncIssue}",
                    "游戏同步失败",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            _statusLabel.Text = $"已保存配置及该职业的 {updateResult.SavedModuleCount} 个模块";
            if (updateResult.ModuleWarnings.Count > 0)
            {
                var warningText = $"\n\n有 {updateResult.ModuleWarnings.Count} 个模块未携带依赖，详情见日志。";
                UiContentDialog.Show(
                    $"已一并保存该职业的 {updateResult.SavedModuleCount} 个模块。{warningText}\n\n请在游戏内重载界面,  /reload",
                    "保存成功",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            else
            {
                ToastRequested?.Invoke(
                    $"已保存配置及 {updateResult.SavedModuleCount} 个模块，请在游戏内 /reload",
                    UiToastKind.Success);
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                var title = localSaved ? "保存后的更新失败" : "保存失败";
                var message = localSaved
                    ? $"本地 Lua 已保存，但后续更新失败：\n{ex.Message}"
                    : ex.Message;
                UiContentDialog.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                _statusLabel.Text = localSaved
                    ? $"本地已保存，后续更新失败: {ex.Message}"
                    : $"保存失败: {ex.Message}";
            }
        }
    }

}

