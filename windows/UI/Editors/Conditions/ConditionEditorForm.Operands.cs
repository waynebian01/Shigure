using System.Globalization;

namespace Core;

public sealed partial class ConditionEditorForm
{
    private void ShowOperandMenu(int rowIndex, int columnIndex)
    {
        CloseConditionComboDropDown();
        _conditionsGrid.EndEdit();
        if (rowIndex < 0 || rowIndex >= _conditionsGrid.Rows.Count) return;
        _conditionsGrid.CurrentCell = _conditionsGrid.Rows[rowIndex].Cells[columnIndex];
        var menu = CreateOperandMenu(rowIndex, columnIndex);
        _conditionComboDropDown = menu;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_conditionComboDropDown, menu)) _conditionComboDropDown = null;
            // 原生菜单在 Closed 返回后还会访问句柄，退出本次消息再释放。
            if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)menu.Dispose);
            else menu.Dispose();
        };
        var anchor = _conditionsGrid.GetCellDisplayRectangle(columnIndex, rowIndex, cutOverflow: true);
        menu.Show(_conditionsGrid, new Point(anchor.Left, anchor.Bottom));
    }

    private ContextMenuStrip CreateOperandMenu(int rowIndex, int columnIndex)
    {
        var menu = UiCascadingMenu.Create(_conditionsGrid);
        var row = _conditionsGrid.Rows[rowIndex];
        var right = _conditionsGrid.Columns[columnIndex].Name == ValueColumn;
        var inOperator = ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString());
        var selectedField = SelectedField(row);
        menu.SuspendLayout();
        try
        {
            menu.Items.Add(UiCascadingMenu.Header(_conditionsGrid, "字段"));
            foreach (var category in CategoryItems)
            {
                var fields = _fields.Where(field => field.Category == category.Category
                    && (_allowRuleSettings || !BuiltinConditionFields.IsRuleSetting(field.Name))
                    && (!_treeRows.ContainsValue(row) || !BuiltinConditionFields.IsRuleSetting(field.Name))
                    && (!right || !BuiltinConditionFields.IsRuleSetting(field.Name))).ToArray();
                var classified = category.Category is ConditionFieldCategory.State or ConditionFieldCategory.Aura
                    or ConditionFieldCategory.Spell or ConditionFieldCategory.Timeline;
                var root = UiCascadingMenu.LazyItem(_conditionsGrid, category.Display, children =>
                {
                    if (classified)
                    {
                        foreach (var classification in ClassificationOptions(category.Category))
                        {
                            if (category.Category == ConditionFieldCategory.State
                                && (UnitClassifications.Contains(classification, StringComparer.Ordinal)
                                    || classification is "天赋" or "姓名板" or EquippedItemLayout.Category or TotemLayout.Category or PlayerStatLayout.Category)) continue;
                            var groupFields = fields.Where(field => NormalizeClassification(field.Classification) == classification).ToArray();
                            var group = UiCascadingMenu.LazyItem(_conditionsGrid,
                                GetClassificationDisplayName(category.Category, classification),
                                entries => AddGroupedOperandFields(entries, groupFields, row, columnIndex, category.Category));
                            group.Enabled = groupFields.Length > 0;
                            children.Add(group);
                        }
                    }
                    else AddOperandFields(children, fields, row, columnIndex);
                });
                root.Enabled = (classified || fields.Length > 0) && (!right || !inOperator
                    && !IsRuleSettingField(selectedField) && selectedField?.Name != BuiltinConditionFields.SoundRecognition);
                menu.Items.Add(root);
                if (category.Category == ConditionFieldCategory.State)
                {
                    var enabled = !right || !inOperator
                        && !IsRuleSettingField(selectedField) && selectedField?.Name != BuiltinConditionFields.SoundRecognition;
                    var units = UiCascadingMenu.LazyItem(_conditionsGrid, "单位", children =>
                    {
                        foreach (var classification in UnitClassifications)
                        {
                            var groupFields = fields.Where(field => NormalizeClassification(field.Classification) == classification).ToArray();
                            var group = UiCascadingMenu.LazyItem(_conditionsGrid, classification,
                                entries => AddOperandFields(entries, groupFields, row, columnIndex));
                            group.Enabled = groupFields.Length > 0;
                            children.Add(group);
                        }
                    });
                    units.Enabled = enabled;
                    menu.Items.Add(units);
                    foreach (var classification in new[] { "天赋", "姓名板", EquippedItemLayout.Category, TotemLayout.Category, PlayerStatLayout.Category })
                    {
                        var groupFields = fields.Where(field => NormalizeClassification(field.Classification) == classification).ToArray();
                        var group = UiCascadingMenu.LazyItem(_conditionsGrid, classification, entries =>
                        {
                            if (classification == EquippedItemLayout.Category)
                            {
                                AddEquippedItemFields(entries, groupFields, row, columnIndex);
                            }
                            else if (classification == TotemLayout.Category)
                            {
                                AddTotemFields(entries, groupFields, row, columnIndex);
                            }
                            else if (classification == TraitsLayout.Category)
                            {
                                AddTalentFields(entries, groupFields, row, columnIndex);
                            }
                            else
                            {
                                AddOperandFields(entries, groupFields, row, columnIndex);
                            }
                        });
                        group.Enabled = enabled && groupFields.Length > 0;
                        menu.Items.Add(group);
                    }
                }
            }
            var order = new[] { "状态", "单位", "属性", "装备", "图腾", "冷却", "光环", "天赋", "时间轴", "动态单位", "动态数值", "自定义", "姓名板", AppInfo.AppName };
            for (var index = 0; index < order.Length; index++)
            {
                var item = menu.Items.OfType<ToolStripMenuItem>().First(item => item.Text == order[index]);
                menu.Items.Remove(item);
                menu.Items.Insert(index + 1, item);
            }
            menu.Items.Add(UiCascadingMenu.Item(_conditionsGrid, "常数", () => SelectConstant(row, columnIndex)));
            if (right) AddLiteralChoices(menu.Items, row, columnIndex);
        }
        finally { menu.ResumeLayout(performLayout: true); }
        return menu;
    }

    private static readonly string[] UnitClassifications =
    [
        ClassStateCatalog.CategoryTarget, ClassStateCatalog.CategoryFocus, ClassStateCatalog.CategoryMouseover,
        ClassStateCatalog.CategoryPet, ClassStateCatalog.CategoryBoss1, ClassStateCatalog.CategoryBoss2,
        ClassStateCatalog.CategoryBoss3, ClassStateCatalog.CategoryBoss4, ClassStateCatalog.CategoryBoss5
    ];

    private void AddGroupedOperandFields(ToolStripItemCollection items, ConditionField[] fields,
        DataGridViewRow row, int columnIndex, ConditionFieldCategory category)
    {
        if (category is not (ConditionFieldCategory.Aura or ConditionFieldCategory.Spell))
        {
            AddOperandFields(items, fields, row, columnIndex);
            return;
        }
        static string Key(ConditionField field)
        {
            var name = field.Name;
            var dot = name.LastIndexOf('.');
            if (dot >= 0 && name[(dot + 1)..] is "value" or "exists" or "apps" or "cooldown" or "chargeCooldown" or "duration" or "count")
                return name[..dot];
            return name.EndsWith("层数", StringComparison.Ordinal) ? name[..^2] : name;
        }
        foreach (var group in fields.GroupBy(Key, StringComparer.Ordinal))
        {
            // 未配置充能时直接列出冷却；若另有施法次数，也单独保留入口。
            if (category == ConditionFieldCategory.Spell
                && !group.Any(field => field.Name.EndsWith(".chargeCooldown", StringComparison.Ordinal)
                    || field.Name.EndsWith(".duration", StringComparison.Ordinal)))
            {
                AddOperandFields(items, group, row, columnIndex);
                continue;
            }
            var first = group.FirstOrDefault(field => field.Name.EndsWith(".value", StringComparison.Ordinal)
                || field.Name.EndsWith(".cooldown", StringComparison.Ordinal)) ?? group.First();
            var title = first.DisplayName.Replace(" / 存在 / ", " / ", StringComparison.Ordinal);
            var root = UiCascadingMenu.LazyItem(_conditionsGrid, title, children =>
            {
                foreach (var field in group)
                {
                    var label = field.Name.EndsWith(".exists", StringComparison.Ordinal) ? "存在"
                        : field.Name.EndsWith(".apps", StringComparison.Ordinal) || field.Name.EndsWith("层数", StringComparison.Ordinal) ? "层数"
                        : field.Name.EndsWith(".chargeCooldown", StringComparison.Ordinal) ? "充能"
                        : field.Name.EndsWith(".duration", StringComparison.Ordinal) ? "总冷却"
                        : field.Name.EndsWith(".count", StringComparison.Ordinal)
                            ? group.Any(entry => entry.Name.EndsWith(".chargeCooldown", StringComparison.Ordinal)) ? "充能层数" : "施法次数"
                        : "时间";
                    children.Add(UiCascadingMenu.Item(_conditionsGrid, label, () => SelectOperandField(row, columnIndex, field)));
                }
            });
            var value = new FieldItem(first.Name, first.DisplayName, first.Type, first.Category, first.Classification, IsCustom: false, first.ItemId);
            root.Image = ResolveFieldIcon(value);
            items.Add(root);
        }
    }

    private void AddEquippedItemFields(ToolStripItemCollection items, ConditionField[] fields,
        DataGridViewRow row, int columnIndex)
    {
        var current = _conditionsGrid.Columns[columnIndex].Name == FieldColumn ? SelectedField(row)?.Name
            : ConditionOperand.TryReference(ReadRowValue(row), out var reference) ? reference : ReadRowValue(row);
        foreach (var group in fields
            .Select(field => (Field: field, Parsed: EquippedItemLayout.TryParseField(field.Name, out var slot, out var metric), Slot: slot, Metric: metric))
            .Where(item => item.Parsed)
            .GroupBy(item => item.Slot)
            .OrderBy(group => group.Key))
        {
            var slot = group.Key;
            var entries = group.ToArray();
            var slotMenu = UiCascadingMenu.LazyItem(_conditionsGrid, EquippedItemLayout.SlotLabel(slot), children =>
            {
                foreach (var entry in entries)
                {
                    var item = UiCascadingMenu.Item(_conditionsGrid, EquippedItemLayout.MetricLabel(entry.Metric),
                        () => SelectOperandField(row, columnIndex, entry.Field));
                    item.Checked = string.Equals(current, entry.Field.Name, StringComparison.Ordinal);
                    children.Add(item);
                }
            });
            items.Add(slotMenu);
        }
    }

    private void AddTotemFields(ToolStripItemCollection items, ConditionField[] fields,
        DataGridViewRow row, int columnIndex)
    {
        var current = _conditionsGrid.Columns[columnIndex].Name == FieldColumn ? SelectedField(row)?.Name
            : ConditionOperand.TryReference(ReadRowValue(row), out var reference) ? reference : ReadRowValue(row);
        foreach (var group in fields
            .Select(field => (Field: field, Parsed: TotemLayout.TryParseField(field.Name, out var slot, out var metric), Slot: slot, Metric: metric))
            .Where(item => item.Parsed)
            .GroupBy(item => item.Slot)
            .OrderBy(group => group.Key))
        {
            var slot = group.Key;
            var entries = group.ToArray();
            var slotMenu = UiCascadingMenu.LazyItem(_conditionsGrid, TotemLayout.SlotLabel(slot), children =>
            {
                foreach (var entry in entries)
                {
                    var item = UiCascadingMenu.Item(_conditionsGrid, TotemLayout.MetricLabel(entry.Metric),
                        () => SelectOperandField(row, columnIndex, entry.Field));
                    item.Checked = string.Equals(current, entry.Field.Name, StringComparison.Ordinal);
                    children.Add(item);
                }
            });
            items.Add(slotMenu);
        }
    }

    private void AddTalentFields(ToolStripItemCollection items, ConditionField[] fields,
        DataGridViewRow row, int columnIndex)
    {
        var current = _conditionsGrid.Columns[columnIndex].Name == FieldColumn ? SelectedField(row)?.Name
            : ConditionOperand.TryReference(ReadRowValue(row), out var reference) ? reference : ReadRowValue(row);
        var summaryFields = fields.Where(field => !TraitsLayout.TryParseRankField(field.Name, out _)).ToArray();
        var rankFields = fields.Where(field => TraitsLayout.TryParseRankField(field.Name, out _)).ToArray();

        if (summaryFields.Length > 0)
        {
            AddOperandFields(items, summaryFields, row, columnIndex);
        }

        if (rankFields.Length > 0)
        {
            if (items.Count > 0)
            {
                items.Add(new ToolStripSeparator());
            }

            var grouped = rankFields
                .Where(field => !string.IsNullOrWhiteSpace(field.SubClassification))
                .GroupBy(field => field.SubClassification!, StringComparer.Ordinal)
                .ToArray();
            var ungrouped = rankFields
                .Where(field => string.IsNullOrWhiteSpace(field.SubClassification))
                .ToArray();

            foreach (var group in grouped)
            {
                var treeEntries = group.ToArray();
                var treeMenu = UiCascadingMenu.LazyItem(_conditionsGrid, group.Key,
                    children => AddOperandFields(children, treeEntries, row, columnIndex));
                treeMenu.Checked = treeEntries.Any(field => string.Equals(current, field.Name, StringComparison.Ordinal));
                items.Add(treeMenu);
            }

            if (ungrouped.Length > 0)
            {
                if (grouped.Length > 0)
                {
                    var extraMenu = UiCascadingMenu.LazyItem(_conditionsGrid, "其他天赋",
                        children => AddOperandFields(children, ungrouped, row, columnIndex));
                    extraMenu.Checked = ungrouped.Any(field => string.Equals(current, field.Name, StringComparison.Ordinal));
                    items.Add(extraMenu);
                }
                else
                {
                    AddOperandFields(items, ungrouped, row, columnIndex);
                }
            }
        }

        if (_fields.Any(field => field.Name == TraitsLayout.CountField))
        {
            if (items.Count > 0)
            {
                items.Add(new ToolStripSeparator());
            }
            items.Add(UiCascadingMenu.Item(_conditionsGrid, "按法术 ID 输入天赋点数...",
                () => PromptTraitRankField(row, columnIndex)));
        }
    }

    private void AddOperandFields(ToolStripItemCollection items, IEnumerable<ConditionField> fields,
        DataGridViewRow row, int columnIndex)
    {
        var current = _conditionsGrid.Columns[columnIndex].Name == FieldColumn ? SelectedField(row)?.Name
            : ConditionOperand.TryReference(ReadRowValue(row), out var reference) ? reference : ReadRowValue(row);
        var entries = new List<ToolStripItem>();
        foreach (var field in fields.OrderBy(field => field.Category == ConditionFieldCategory.Builtin ? field.Name switch
        {
            BuiltinConditionFields.Delay => 0, BuiltinConditionFields.LogicDelay => 1,
            BuiltinConditionFields.HitDelay => 2, BuiltinConditionFields.MatchDelay => 3,
            BuiltinConditionFields.ContinueLogic => 4, _ => 5
        } : 0))
        {
            var value = new FieldItem(field.Name, field.DisplayName, field.Type, field.Category,
                field.Classification, IsCustom: false, field.ItemId);
            var item = UiCascadingMenu.Item(_conditionsGrid, field.DisplayName,
                () => SelectOperandField(row, columnIndex, field), ResolveFieldIcon(value));
            item.Checked = string.Equals(current, field.Name, StringComparison.Ordinal);
            entries.Add(item);
        }
        items.AddRange(entries.ToArray());
    }

    private IReadOnlyList<string> ClassificationOptions(ConditionFieldCategory category)
    {
        var options = category switch
        {
            ConditionFieldCategory.State => ClassStateCatalog.TopCategories.ToList(),
            ConditionFieldCategory.Timeline => EncounterTimelineStateLayout.Classifications.ToList(),
            ConditionFieldCategory.Spell => new List<string>
                { CooldownConditionClassifications.Spell, CooldownConditionClassifications.Item },
            _ => new List<string>()
        };
        foreach (var field in _fields.Where(field => field.Category == category))
        {
            var name = NormalizeClassification(field.Classification);
            if (!options.Contains(name, StringComparer.Ordinal)) options.Add(name);
        }
        if (options.Count == 0) options.Add(Unclassified);
        return options;
    }

    private void SelectOperandField(DataGridViewRow row, int columnIndex, ConditionField field)
    {
        var previousUpdating = _updatingGrid;
        _updatingGrid = true;
        try
        {
            if (_conditionsGrid.Columns[columnIndex].Name == FieldColumn)
            {
                var value = ReadRowValue(row);
                var op = row.Cells[OperatorColumn].Value?.ToString();
                if (BuiltinConditionFields.IsRuleSetting(field.Name))
                    value = field.Type == ConditionFieldType.Bool ? "true" : "0";
                row.Cells[TypeColumn].Value = CategoryItems.First(item => item.Category == field.Category).Display;
                ConfigureType(row, field.Name, field.Classification, op, value, preserveRaw: true);
            }
            else
            {
                row.Cells[columnIndex] = new FieldReferenceValueCell
                {
                    Value = ConditionOperand.Reference(field.Name),
                    ToolTipText = $"{CategoryItems.First(item => item.Category == field.Category).Display} / {field.DisplayName}"
                };
                row.Cells[columnIndex].ReadOnly = true;
            }
        }
        finally { _updatingGrid = previousUpdating; }
        _conditionsGrid.CurrentCell = row.Cells[columnIndex];
        RefreshConnectors();
        UpdatePreview();
        _conditionsGrid.InvalidateRow(row.Index);
    }

    private void SelectConstant(DataGridViewRow row, int columnIndex)
    {
        var current = _conditionsGrid.Columns[columnIndex].Name == FieldColumn
            ? SelectedField(row)?.Name : ReadRowValue(row);
        var value = ConditionOperand.TryNumber(current, out _) ? current : "0";
        var previousUpdating = _updatingGrid;
        _updatingGrid = true;
        try
        {
            row.Cells[columnIndex] = new ConstantOperandCell { Value = value };
            if (_conditionsGrid.Columns[columnIndex].Name == FieldColumn)
            {
                row.Cells[TypeColumn].Value = "自定义";
                PopulateOps(row, row.Cells[OperatorColumn].Value?.ToString());
            }
        }
        finally { _updatingGrid = previousUpdating; }
        UpdatePreview();
        var cell = row.Cells[columnIndex];
        BeginInvoke(() => { if (!IsDisposed && cell.DataGridView is not null) BeginEditValueCell(cell); });
    }

    private void AddLiteralChoices(ToolStripItemCollection items, DataGridViewRow row, int columnIndex)
    {
        // 布尔、技能、物品、声音、副本与数组沿用原来的值及 ID，不改变已有条件。
        var field = SelectedField(row);
        Func<IEnumerable<UiDropDownOption>>? choices = null;
        var title = "固定值";
        if (SpellIdConditionFields.Contains(field?.Name))
        {
            title = "法术";
            if (_spells.Count > 0)
                choices = () => _spells.Select(spell => new UiDropDownOption(spell.SpellId.ToString(CultureInfo.InvariantCulture),
                    spell.DisplayName, Catalog.Get(spell.SpellId)));
        }
        else if (ItemIdConditionFields.Contains(field?.Name))
        {
            title = "物品";
            if (_items.Count > 0)
                choices = () => _items.Select(item => new UiDropDownOption(item.ItemId.ToString(CultureInfo.InvariantCulture),
                    item.DisplayName, Catalog.GetItem(item.ItemId)));
        }
        else if (field?.Name == BuiltinConditionFields.SoundRecognition)
        {
            title = "音效";
            choices = () => SoundCatalog.GetNames().Select(name => new UiDropDownOption(name, name))
                .Append(new UiDropDownOption(SoundCatalog.ImportOption, SoundCatalog.ImportOption));
        }
        else if (field is { IsCustom: false, Type: ConditionFieldType.Bool })
        {
            choices = () => [new UiDropDownOption("1", "成立"), new UiDropDownOption("0", "不成立")];
        }
        if (choices is not null)
        {
            var group = UiCascadingMenu.LazyItem(_conditionsGrid, title, children =>
            {
                var entries = choices().Select(choice => UiCascadingMenu.Item(_conditionsGrid, choice.Display, () =>
                {
                    var stored = choice.Value?.ToString() ?? "";
                    if (stored == SoundCatalog.ImportOption) { ImportOperandSound(row); return; }
                    ConfigureValueCell(row, stored, preserveRaw: true);
                    UpdatePreview();
                }, choice.Icon)).ToArray();
                children.AddRange(entries);
            });
            items.Add(group);
        }
        if (ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString()))
        {
            var arrays = UiCascadingMenu.LazyItem(_conditionsGrid, "数组", children =>
                children.AddRange(_numberArrayNames.Select(name => UiCascadingMenu.Item(_conditionsGrid, name, () =>
                {
                    row.Cells[ValueColumn] = new ReferenceValueCell { Value = name };
                    UpdatePreview();
                })).ToArray()));
            arrays.Enabled = _numberArrayNames.Count > 0;
            items.Add(arrays);
            items.Add(UiCascadingMenu.Item(_conditionsGrid, "手动输入列表", () =>
            {
                row.Cells[ValueColumn] = new ReferenceValueCell { Value = ReadRowValue(row) };
                BeginInvoke(() => BeginEditValueCell(row.Cells[ValueColumn]));
            }));
        }
        if (field?.Name == "首领战")
            AddBossNumberChoices(items, row, columnIndex);
        else if (EquippedItemLayout.TryParseField(field?.Name, out var equipSlot, out var equipMetric)
            && equipMetric == EquippedItemLayout.ItemType)
            items.Add(UiCascadingMenu.LazyItem(_conditionsGrid, "选择类型…", children =>
            {
                foreach (var (id, name) in EquippedItemLayout.GetItemTypeOptions())
                {
                    var value = id.ToString(CultureInfo.InvariantCulture);
                    children.Add(UiCascadingMenu.Item(_conditionsGrid, $"{name}({value})", () =>
                    {
                        ConfigureValueCell(row, value, preserveRaw: true);
                        UpdatePreview();
                    }));
                }
                children.Add(UiCascadingMenu.Item(_conditionsGrid, "空槽位(255)", () =>
                {
                    ConfigureValueCell(row, "255", preserveRaw: true);
                    UpdatePreview();
                }));
            }));
        else if (EquippedItemLayout.TryParseField(field?.Name, out equipSlot, out equipMetric)
            && equipMetric == EquippedItemLayout.ItemSubType)
            items.Add(UiCascadingMenu.LazyItem(_conditionsGrid, "选择子类型…", children =>
            {
                void AddChoices(ToolStripItemCollection target, int classId)
                {
                    foreach (var (id, name) in EquippedItemLayout.GetSubTypeOptionsByClass(classId))
                    {
                        var value = id.ToString(CultureInfo.InvariantCulture);
                        target.Add(UiCascadingMenu.Item(_conditionsGrid, $"{name}({value})", () =>
                        {
                            ConfigureValueCell(row, value, preserveRaw: true);
                            UpdatePreview();
                        }));
                    }
                }
                if (EquippedItemLayout.IsWeaponSlot(equipSlot))
                {
                    children.Add(UiCascadingMenu.LazyItem(_conditionsGrid, "武器子类", c => AddChoices(c, EquippedItemLayout.WeaponClassId)));
                    children.Add(UiCascadingMenu.LazyItem(_conditionsGrid, "护甲子类", c => AddChoices(c, EquippedItemLayout.ArmorClassId)));
                }
                else
                {
                    AddChoices(children, EquippedItemLayout.ArmorClassId);
                }
                children.Add(UiCascadingMenu.Item(_conditionsGrid, "空槽位(255)", () =>
                {
                    ConfigureValueCell(row, "255", preserveRaw: true);
                    UpdatePreview();
                }));
            }));
        else if (field?.Name is "地下城" or "团队副本")
            items.Add(UiCascadingMenu.LazyItem(_conditionsGrid, "选择编号…", children =>
            {
                var catalog = field.Name == "地下城" ? _dungeonCatalog : _raidCatalog;
                children.Add(UiCascadingMenu.Item(_conditionsGrid, $"非{field.Name}（0）", () => Choose("0")));
                foreach (var entry in catalog.Entries)
                {
                    var value = entry.Id.ToString(CultureInfo.InvariantCulture);
                    children.Add(UiCascadingMenu.Item(_conditionsGrid, entry.DisplayName, () => Choose(value)));
                }
                void Choose(string value)
                {
                    ConfigureValueCell(row, value, preserveRaw: true);
                    UpdatePreview();
                }
            }));
        if (field?.Type == ConditionFieldType.String && field.Name != BuiltinConditionFields.SoundRecognition)
            items.Add(UiCascadingMenu.Item(_conditionsGrid, "文本常量", () =>
            {
                row.Cells[ValueColumn] = new ReferenceValueCell { Value = "" };
                BeginInvoke(() => BeginEditValueCell(row.Cells[ValueColumn]));
            }));
    }

    private void AddBossNumberChoices(ToolStripItemCollection items, DataGridViewRow row, int columnIndex)
    {
        var root = UiCascadingMenu.LazyItem(_conditionsGrid, "选择编号…", children =>
        {
            children.Add(Choice("非首领战（0）", 0));
            var catalog = BossCatalog.Load(_dataVersion);
            if (catalog.Error is { } error)
            {
                var unavailable = UiCascadingMenu.Item(_conditionsGrid, error);
                unavailable.Enabled = false;
                children.Add(unavailable);
                return;
            }

            var instanceId = BossCatalog.ResolveInstance(_dataVersion, CollectTerms());
            var expansions = catalog.Entries.Where(entry => instanceId is null || entry.InstanceId == instanceId)
                .GroupBy(entry => entry.ExpansionName ?? "未分类")
                .OrderBy(group => group.Min(entry => entry.Expansion ?? int.MaxValue))
                .ThenBy(group => group.Key, StringComparer.Ordinal);
            foreach (var expansion in expansions)
                children.Add(UiCascadingMenu.LazyItem(_conditionsGrid, expansion.Key, instancesMenu =>
                {
                    var instances = expansion.GroupBy(entry => entry.InstanceId).ToArray();
                    foreach (var instance in instances)
                    {
                        var first = instance.First();
                        var name = $"{first.InstanceName}（{first.InstanceType}）";
                        if (instances.Count(group => group.First().InstanceName == first.InstanceName
                            && group.First().InstanceType == first.InstanceType) > 1)
                            name += $" · {first.InstanceId}";
                        instancesMenu.Add(UiCascadingMenu.LazyItem(_conditionsGrid, name, bossesMenu =>
                            bossesMenu.AddRange(instance.OrderBy(entry => entry.Id)
                                .SelectMany(boss => boss.GetEncounterIds().Select(id => Choice($"{boss.Name}（{id}）", id)))
                                .ToArray())));
                    }
                }));
        });
        items.Add(root);

        ToolStripMenuItem Choice(string title, int id)
        {
            var value = id.ToString(CultureInfo.InvariantCulture);
            var choice = UiCascadingMenu.Item(_conditionsGrid, title, () =>
            {
                ConfigureValueCell(row, value, preserveRaw: true);
                _conditionsGrid.CurrentCell = row.Cells[columnIndex];
                _conditionsGrid.InvalidateCell(row.Cells[columnIndex]);
                UpdatePreview();
            });
            choice.Checked = string.Equals(ReadRowValue(row).Trim(), value, StringComparison.Ordinal);
            return choice;
        }
    }

    private void ImportOperandSound(DataGridViewRow row)
    {
        using var picker = new OpenFileDialog
        {
            Title = "导入声音识别音效", Filter = "音效文件 (*.wav;*.ogg)|*.wav;*.ogg", CheckFileExists = true
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var name = SoundCatalog.Import(picker.FileName);
            ConfigureValueCell(row, name, preserveRaw: true);
            UpdatePreview();
        }
        catch (Exception ex) { UiContentDialog.Show(this, ex.Message, "导入音效", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private bool TryValidateConstants()
    {
        foreach (DataGridViewRow row in _conditionsGrid.Rows)
            foreach (var column in new[] { FieldColumn, ValueColumn })
                if (row.Cells[column] is ConstantOperandCell cell && !ConditionOperand.TryNumber(cell.Value?.ToString(), out _))
                {
                    UiContentDialog.Show(this, $"第 {row.Index + 1} 行的常数必须为有效的整数或小数。",
                        "编辑条件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _conditionsGrid.CurrentCell = cell;
                    _conditionsGrid.BeginEdit(selectAll: true);
                    return false;
                }
        return true;
    }

    private void PromptTraitRankField(DataGridViewRow row, int columnIndex)
    {
        using var dialog = new Form
        {
            Text = "选择天赋点数",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(340, 146),
            BackColor = UiTheme.Background,
            ForeColor = UiTheme.Text,
            Font = Font
        };
        dialog.HandleCreated += (_, _) => UiTheme.ApplyDarkTitleBar(dialog);

        var label = new Label
        {
            Text = "输入天赋对应的法术 ID（用于 traits.rank.<spellId>）：",
            AutoSize = false,
            Bounds = new Rectangle(16, 16, 308, 22),
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent
        };
        var input = new UiThemedTextBox { Bounds = new Rectangle(16, 44, 308, 30) };
        UiTheme.StyleTextBox(input);

        var okButton = UiTheme.CreateButton("确定", UiTheme.ButtonKind.Primary);
        okButton.Bounds = new Rectangle(164, 94, 76, 34);
        okButton.DialogResult = DialogResult.OK;
        var cancelButton = UiTheme.CreateButton("取消", UiTheme.ButtonKind.Secondary);
        cancelButton.Bounds = new Rectangle(248, 94, 76, 34);
        cancelButton.DialogResult = DialogResult.Cancel;

        dialog.Controls.AddRange([label, input, okButton, cancelButton]);
        dialog.AcceptButton = okButton;
        dialog.CancelButton = cancelButton;

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var text = input.Text.Trim();
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var spellId) || spellId <= 0)
        {
            UiContentDialog.Show(this, "法术 ID 必须是正整数。", "选择天赋点数", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var rankFieldName = TraitsLayout.RankField(spellId);
        var field = _fields.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, rankFieldName, StringComparison.Ordinal))
            ?? new ConditionField(
                rankFieldName,
                TraitsLayout.RankDisplayName(spellId, Catalog.ResolveSuggestionName(spellId, null)),
                ConditionFieldType.Int,
                ConditionFieldCategory.State,
                TraitsLayout.Category);
        SelectOperandField(row, columnIndex, field);
    }

    private sealed class ConstantOperandCell : DataGridViewTextBoxCell;
    private sealed class FieldReferenceValueCell : DataGridViewTextBoxCell;
}
