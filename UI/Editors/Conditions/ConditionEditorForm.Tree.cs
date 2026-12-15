using System.Drawing.Drawing2D;

namespace Core;

public sealed partial class ConditionEditorForm
{
    private ConditionNode _conditionRoot = new();
    private readonly Dictionary<ConditionNode, DataGridViewRow> _treeRows = [];
    private readonly Dictionary<(DataGridViewRow Row, string Column), TextBox> _treeInputs = [];
    private readonly Panel _treeScroll = new() { AutoScroll = true, Dock = DockStyle.Fill };
    private readonly ConditionBranchPanel _treeContent = new();
    private readonly Label _treeError = new();
    private bool _renderingTree;
    private bool _treeRenderPending;

    private Control BuildConditionTreeCard()
    {
        var card = new UiCardPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(14),
            Margin = new Padding(0, 0, 0, UiTheme.PageGap), ColumnCount = 1, RowCount = 2
        };
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _treeError.AutoSize = false;
        _treeError.Dock = DockStyle.Fill;
        _treeError.ForeColor = UiTheme.Muted;
        _treeError.Text = "按分组逐层添加条件；全部满足为“且”，任意满足为“或”，“非”反转整个分组。";
        card.Controls.Add(_treeError, 0, 0);
        _treeScroll.Name = "ConditionTree";
        _treeScroll.BackColor = UiTheme.Surface;
        _treeContent.BackColor = UiTheme.Surface;
        _treeScroll.Controls.Add(_treeContent);
        card.Controls.Add(_treeScroll, 0, 1);
        return card;
    }

    private void LoadConditionTree(string? expression)
    {
        _treeRows.Clear();
        _expandedTreeLeaves.Clear();
        _advancedConditionText = null;
        var combined = expression?.Trim() ?? "";
        if (!ConditionTree.TryParse(combined, out _conditionRoot, out var error))
        {
            // 无法解析的高级文本保留原文，禁止用空树覆盖已有逻辑。
            _advancedConditionText = combined;
            _treeError.Text = "条件文本暂不能可视化，请在“高级编辑”中修正：" + error;
            _treeError.ForeColor = UiTheme.Danger;
            return;
        }
        if (_conditionRoot.Kind == ConditionNodeKind.Comparison)
        {
            var leaf = _conditionRoot;
            _conditionRoot = new ConditionNode();
            _conditionRoot.Children.Add(leaf);
        }
        AddRows(_conditionRoot);
        _treeError.Text = "按分组逐层添加条件；全部满足为“且”，任意满足为“或”，“非”反转整个分组。";
        _treeError.ForeColor = UiTheme.Muted;

        void AddRows(ConditionNode node)
        {
            if (node.Kind == ConditionNodeKind.Comparison) _treeRows[node] = AddRow(node.Term);
            foreach (var child in node.Children) AddRows(child);
        }
    }

    private void SynchronizeTreeTerms()
    {
        foreach (var (node, row) in _treeRows)
        {
            var op = row.Cells[OperatorColumn].Value?.ToString() ?? "==";
            var value = ReadRowValue(row);
            // 简写采用真值语义，字段缺失时 !字段 与 字段 == 0 并不等价。
            if (node.OriginalShorthandTerm is { } shorthand && shorthand.Field == SelectedField(row)?.Name
                && shorthand.Op == op && (shorthand.Value, value) is ("true", "1") or ("false", "0"))
            {
                node.Term = shorthand;
                continue;
            }
            if (SelectedField(row)?.Type == ConditionFieldType.Bool && value is "true" or "false")
                value = value == "true" ? "1" : "0";
            node.Term = new ConditionTerm(false, SelectedField(row)?.Name ?? "", op, value,
                NamedArray: ConditionExpression.IsInOperator(op)
                    && (_numberArrayNames.Contains(value, StringComparer.Ordinal)
                        || node.Term is { NamedArray: true } previous && previous.Value == value));
        }
    }

    private int TreeScale(int value) => UiTheme.Scale(this, value);

    private void RenderConditionTree()
    {
        if (_renderingTree || IsDisposed) return;
        _renderingTree = true;
        var position = _treeScroll.AutoScrollPosition;
        using var redraw = new UiRedrawScope(_treeScroll);
        _treeScroll.SuspendLayout();
        _treeContent.SuspendLayout();
        try
        {
            foreach (var control in _treeContent.Controls.Cast<Control>().ToArray()) control.Dispose();
            _treeContent.Controls.Clear();
            _treeContent.Branches.Clear();
            _treeContent.Links.Clear();
            _treeInputs.Clear();
            var y = TreeScale(4);
            var maximumRight = TreeScale(760);
            if (_advancedConditionText is null) DrawNode(_conditionRoot, null, 0, ref y);
            if (_allowRuleSettings) DrawSettings(ref y);
            _treeContent.Size = new Size(maximumRight + TreeScale(16), y + TreeScale(16));
            _treeContent.Invalidate();

            void DrawNode(ConditionNode node, ConditionNode? parent, int depth, ref int top)
            {
                var x = TreeScale(10 + depth * 36);
                var header = NewTreeRow(x, top, 760);
                header.Name = "ConditionNode";
                header.Tag = node;
                if (parent is not null)
                {
                    var remove = TreeButton("×", 0, 30);
                    remove.Name = "RemoveCondition";
                    remove.ForeColor = UiTheme.Muted;
                    remove.AccessibleName = "删除条件或分组";
                    remove.Click += (_, _) =>
                    {
                        RemoveNodeRows(node);
                        parent.Children.Remove(node);
                        TreeChanged();
                    };
                    header.Controls.Add(remove);
                }
                var offset = parent is null ? 0 : 38;
                if (node.Kind == ConditionNodeKind.Comparison)
                {
                    var row = _treeRows[node];
                    var compact = IsCompactTreeCondition(row);
                    var kind = TreeButton(compact ? CompactTreeTitle(row) + "  ▾" : "比较  ▾", offset, 200);
                    kind.Name = "ConditionKind";
                    kind.AccessibleName = "条件类型";
                    kind.Click += (_, _) => ShowLeafKindMenu(kind, node, parent);
                    header.Controls.Add(kind);
                    if (compact)
                    {
                        AddTreeOperand(header, row, FieldColumn, offset + 210, showInput: false);
                        var value = new UiDropDown
                        {
                            Name = "ConditionBooleanValue", AccessibleName = "条件布尔值",
                            Location = new Point(TreeScale(offset + 470), 0),
                            Size = new Size(TreeScale(130), TreeScale(36))
                        };
                        UiTheme.StyleComboBox(value);
                        UiTheme.ApplyControlRoundedRegion(value, UiTheme.ControlCornerRadius);
                        value.Items.Add("成立");
                        value.Items.Add("不成立");
                        value.SelectedIndex = ReadRowValue(row) is "true" or "1" ? 0 : 1;
                        value.SelectedIndexChanged += (_, _) =>
                        {
                            var enabled = value.SelectedIndex == 0;
                            ConfigureValueCell(row, enabled ? "1" : "0", preserveRaw: true);
                            TreeChanged();
                        };
                        header.Controls.Add(value);
                        top += TreeScale(46);
                    }
                    else
                    {
                        var op = new UiDropDown { Name = "ConditionOperator", AccessibleName = "比较运算符",
                            Location = new Point(TreeScale(offset + 210), 0), Size = new Size(TreeScale(90), TreeScale(36)) };
                        UiTheme.StyleComboBox(op);
                        UiTheme.ApplyControlRoundedRegion(op, UiTheme.ControlCornerRadius);
                        var options = row.Cells[OperatorColumn] is DataGridViewComboBoxCell combo
                            ? combo.Items.Cast<object>().Select(item => item.ToString() ?? "==").ToArray() : AllOperators;
                        foreach (var option in options) op.Items.Add(option);
                        op.SelectedIndex = Array.IndexOf(options, row.Cells[OperatorColumn].Value?.ToString() ?? "==");
                        op.SelectedIndexChanged += (_, _) =>
                        {
                            row.Cells[OperatorColumn].Value = op.SelectedItem?.ToString();
                            QueueTreeRender();
                        };
                        header.Controls.Add(op);
                        top += TreeScale(44);
                        var start = top;
                        var left = NewTreeRow(x + TreeScale(38), top, 720);
                        _treeContent.Links.Add((new Point(x + TreeScale(28), top + TreeScale(18)),
                            new Point(left.Left, top + TreeScale(18))));
                        left.Controls.Add(TreeLabel("左", 0, 28));
                        AddTreeOperand(left, row, FieldColumn, 34, highlight: true);
                        top += TreeScale(42);
                        var right = NewTreeRow(x + TreeScale(38), top, 720);
                        _treeContent.Links.Add((new Point(x + TreeScale(28), top + TreeScale(18)),
                            new Point(right.Left, top + TreeScale(18))));
                        right.Controls.Add(TreeLabel("右", 0, 28));
                        AddTreeOperand(right, row, ValueColumn, 34, highlight: true);
                        top += TreeScale(50);
                        _treeContent.Branches.Add(new Rectangle(x + TreeScale(28), start, 0, top - start - TreeScale(12)));
                    }
                }
                else
                {
                    var kind = new UiDropDown { Name = "ConditionGroupKind", AccessibleName = "分组类型",
                        Location = new Point(TreeScale(offset), 0), Size = new Size(TreeScale(200), TreeScale(36)) };
                    UiTheme.StyleComboBox(kind);
                    UiTheme.ApplyControlRoundedRegion(kind, UiTheme.ControlCornerRadius);
                    kind.Items.Add("全部满足"); kind.Items.Add("任意满足"); kind.Items.Add("非");
                    kind.SelectedIndex = node.Kind == ConditionNodeKind.All ? 0 : node.Kind == ConditionNodeKind.Any ? 1 : 2;
                    kind.SelectedIndexChanged += (_, _) =>
                    {
                        var next = kind.SelectedIndex == 0 ? ConditionNodeKind.All
                            : kind.SelectedIndex == 1 ? ConditionNodeKind.Any : ConditionNodeKind.Not;
                        if (next == ConditionNodeKind.Not && node.Children.Count > 1)
                        {
                            var group = new ConditionNode { Kind = node.Kind };
                            group.Children.AddRange(node.Children);
                            node.Children.Clear(); node.Children.Add(group);
                        }
                        node.Kind = next;
                        TreeChanged();
                    };
                    header.Controls.Add(kind);
                    top += TreeScale(44);
                    var start = top;
                    foreach (var child in node.Children)
                    {
                        var childTop = top;
                        _treeContent.Links.Add((new Point(x + TreeScale(22), childTop + TreeScale(18)),
                            new Point(x + TreeScale(36), childTop + TreeScale(18))));
                        DrawNode(child, node, depth + 1, ref top);
                    }
                    if (node.Kind != ConditionNodeKind.Not || node.Children.Count == 0)
                    {
                        var add = TreeButton("＋ 添加", 0, 620);
                        add.Name = "AddCondition";
                        add.AccessibleName = "在此分组添加条件";
                        add.ForeColor = UiTheme.Muted;
                        add.TextAlign = ContentAlignment.MiddleLeft;
                        var addRow = NewTreeRow(x + TreeScale(36), top, 660);
                        _treeContent.Links.Add((new Point(x + TreeScale(22), top + TreeScale(18)),
                            new Point(addRow.Left, top + TreeScale(18))));
                        addRow.Controls.Add(add);
                        add.Click += (_, _) => ShowTreeAddMenu(add, node);
                        top += TreeScale(46);
                    }
                    _treeContent.Branches.Add(new Rectangle(x + TreeScale(22), start, 0, Math.Max(0, top - start - TreeScale(8))));
                    top += TreeScale(4);
                }
                maximumRight = Math.Max(maximumRight, header.Right);
            }
        }
        finally
        {
            _treeContent.ResumeLayout();
            _treeScroll.ResumeLayout();
            _treeScroll.AutoScrollPosition = new Point(-position.X, -position.Y);
            _renderingTree = false;
        }
    }

    private Panel NewTreeRow(int x, int y, int width)
    {
        // 控件采用绝对横向布局，深层条件超出窗口时由外层提供横向滚动。
        var row = new Panel
        {
            Location = new Point(x, y), Size = new Size(TreeScale(width), TreeScale(38)),
            BackColor = UiTheme.Surface, Margin = Padding.Empty
        };
        _treeContent.Controls.Add(row);
        return row;
    }

    private Button TreeButton(string text, int x, int width, Color? background = null)
    {
        var button = background is { } color ? UiTheme.CreateButton(text, color, UiTheme.Text)
            : UiTheme.CreateButton(text, UiTheme.ButtonKind.Secondary);
        if (button is UiButton themed) themed.ShowLeadingContent = width > 42;
        button.AutoSize = false;
        button.SetBounds(TreeScale(x), 0, TreeScale(width), TreeScale(36));
        button.Margin = Padding.Empty;
        button.Tag = x;
        button.TextAlign = ContentAlignment.MiddleLeft;
        return button;
    }

    private Label TreeLabel(string text, int x, int width) => new()
    {
        Text = text, Location = new Point(TreeScale(x), 0), Size = new Size(TreeScale(width), TreeScale(36)),
        ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty, Tag = x
    };

    private void AddTreeOperand(Control host, DataGridViewRow row, string column, int x, bool showInput = true, bool highlight = false)
    {
        var left = column == FieldColumn;
        var cell = row.Cells[column];
        var reference = !left && ConditionOperand.TryReference(ReadRowValue(row), out var name)
            ? FindField(name) : null;
        var field = left ? SelectedField(row) : reference is null ? null
            : new FieldItem(reference.Name, reference.DisplayName, reference.Type, reference.Category,
                reference.Classification, false, reference.ItemId);
        var storedOperand = left ? SelectedField(row)?.Name ?? "" : ReadRowValue(row);
        var calculation = "";
        var isCalculation = cell is not RawOperandCell && ConditionCalculation.TryUnwrap(storedOperand, out calculation);
        var title = isCalculation ? "计算" : cell is ReferenceValueCell ? "原始表达式" : field?.Display ?? (cell is ConstantOperandCell || ConditionOperand.TryNumber(cell.Value?.ToString(), out _)
            ? "常数" : left ? "原始表达式" : "固定值 / 原始表达式");
        var select = TreeButton(title + "  ▾", x, 250, highlight ? UiTheme.ConditionOperandField : null);
        select.Name = left ? "LeftOperand" : "RightOperand";
        select.AccessibleName = left ? "选择左值" : "选择右值";
        select.Image = field is null ? null : ResolveFieldIcon(field);
        select.ImageAlign = ContentAlignment.MiddleLeft;
        select.TextImageRelation = TextImageRelation.ImageBeforeText;
        var missing = GetMissingSpellMessage(row) ?? GetMissingItemMessage(row);
        if (missing is not null || field?.IsCustom == true && cell is DataGridViewComboBoxCell)
            select.ForeColor = UiTheme.Danger;
        select.Click += (_, _) =>
        {
            if (left && !showInput) ShowFlagFieldMenu(select, row);
            else ShowTreeOperandMenu(select, row, column);
        };
        host.Controls.Add(select);
        _previewToolTip.SetToolTip(select, missing ?? field?.Name ?? cell.Value?.ToString());
        if (!showInput) return;
        var value = isCalculation ? calculation : storedOperand;
        var input = new TextBox
        {
            Name = left ? "LeftOperandText" : "RightOperandText", AccessibleName = left ? "左值" : "右值",
            Text = value, ReadOnly = isCalculation || (left ? cell is DataGridViewComboBoxCell : cell is FieldReferenceValueCell),
            Tag = x + 260
        };
        var inputFrame = new UiRoundedTextField(input, highlight ? UiTheme.ConditionOperandField : null)
        {
            Location = new Point(TreeScale(x + 260), 0), Size = new Size(TreeScale(250), TreeScale(36))
        };
        if (field is not null) input.ForeColor = UiTheme.Accent;
        _treeInputs[(row, column)] = input;
        input.TextChanged += (_, _) =>
        {
            if (_renderingTree || input.ReadOnly) return;
            _updatingGrid = true;
            try
            {
                if (row.Cells[column] is DataGridViewComboBoxCell)
                    row.Cells[column] = new ReferenceValueCell();
                row.Cells[column].Value = input.Text;
            }
            finally { _updatingGrid = false; }
            UpdatePreview();
        };
        host.Controls.Add(inputFrame);
    }

    private void ShowTreeOperandMenu(Control anchor, DataGridViewRow row, string column)
    {
        CloseConditionComboDropDown();
        var menu = CreateOperandMenu(row.Index, _conditionsGrid.Columns[column]!.Index);
        _conditionComboDropDown = menu;
        // 使常用的常数、原始值和计算始终出现在菜单首屏。
        var constant = menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(item => item.Text == "常数");
        if (constant is not null) { menu.Items.Remove(constant); menu.Items.Insert(0, constant); }
        var expression = UiCascadingMenu.LazyItem(anchor, "表达式", children =>
        {
            children.Add(UiCascadingMenu.Item(anchor, "原始表达式", () =>
            {
                var value = column == FieldColumn ? SelectedField(row)?.Name ?? "" : ReadRowValue(row);
                _updatingGrid = true;
                try { row.Cells[column] = new RawOperandCell { Value = value }; }
                finally { _updatingGrid = false; }
                FocusTreeOperand(row.Cells[column]);
            }));
            var selectedName = SelectedField(row)?.Name;
            if (!IsRuleSettingField(SelectedField(row)) && !SpellIdConditionFields.Contains(selectedName)
            && !ItemIdConditionFields.Contains(selectedName)
            && selectedName is not (BuiltinConditionFields.SoundRecognition or "state.声音识别")
            && !ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString()))
        {
            foreach (var kind in new[] { "计算", "最大值", "最小值", "取整", "向上取整" })
            {
                var choice = kind;
                var item = UiCascadingMenu.Item(anchor, choice + "…", () =>
                {
                    var current = column == FieldColumn ? SelectedField(row)?.Name ?? "" : ReadRowValue(row);
                    // 在菜单完成关闭和树重绘后再打开模态窗口，避免锚点控件被重绘销毁。
                    BeginInvoke(() => OpenCalculationEditor(row, column, choice, current));
                });
                children.Add(item);
            }
            }
        });
        menu.Items.Insert(0, expression);
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_conditionComboDropDown, menu)) _conditionComboDropDown = null;
            QueueTreeRender();
            if (IsHandleCreated) BeginInvoke((Action)menu.Dispose); else menu.Dispose();
        };
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private void OpenCalculationEditor(DataGridViewRow row, string column, string kind, string current)
    {
        if (IsDisposed || row.DataGridView is null) return;
        using var editor = new ConditionCalculationEditorForm(_fields, current, kind);
        if (editor.ShowDialog(this) != DialogResult.OK || row.DataGridView is null) return;
        _updatingGrid = true;
        try
        {
            row.Cells[column] = new ReferenceValueCell { Value = ConditionCalculation.Wrap(editor.Expression) };
            if (column == FieldColumn) PopulateOps(row, row.Cells[OperatorColumn].Value?.ToString());
        }
        finally { _updatingGrid = false; }
        TreeChanged();
    }

    private void ShowLeafKindMenu(Control anchor, ConditionNode node, ConditionNode? parent)
    {
        var menu = UiCascadingMenu.Create(anchor);
        var row = _treeRows[node];
        menu.Items.Add(UiCascadingMenu.Item(anchor, "比较", () =>
        {
            _expandedTreeLeaves.Add(node);
            TreeChanged();
        }));
        foreach (var enabled in new[] { true, false })
        {
            if (!IsCompactTreeCondition(row))
            {
                var flag = UiCascadingMenu.LazyItem(anchor, enabled ? "条件成立 / 已启用" : "条件不成立 / 未启用", children =>
                    AddFlagFieldChoices(children, anchor, field =>
                    {
                        _expandedTreeLeaves.Remove(node);
                        var value = enabled ? "1" : "0";
                        row.Cells[TypeColumn].Value = CategoryItems.First(item => item.Category == field.Category).Display;
                        ConfigureType(row, field.Name, field.Classification, "==", value, preserveRaw: true);
                        TreeChanged();
                    }));
                flag.Enabled = _fields.Any(IsFlagField);
                menu.Items.Add(flag);
                continue;
            }
            var item = UiCascadingMenu.Item(anchor, enabled ? "条件成立 / 已启用" : "条件不成立 / 未启用", () =>
            {
                _expandedTreeLeaves.Remove(node);
                row.Cells[OperatorColumn].Value = "==";
                ConfigureValueCell(row, enabled ? "1" : "0", preserveRaw: true);
                TreeChanged();
            });
            item.Enabled = IsFlagField(SelectedField(row));
            menu.Items.Add(item);
        }
        if (parent is not null)
            foreach (var kind in new[] { ConditionNodeKind.Not, ConditionNodeKind.All, ConditionNodeKind.Any })
                menu.Items.Add(UiCascadingMenu.Item(anchor, "包裹为“" + TreeKindTitle(kind) + "”", () =>
                {
                    var index = parent.Children.IndexOf(node);
                    var group = new ConditionNode { Kind = kind };
                    group.Children.Add(node);
                    parent.Children[index] = group;
                    TreeChanged();
                }));
        ShowTreeMenu(anchor, menu);
    }

    private readonly HashSet<ConditionNode> _expandedTreeLeaves = [];

    private bool IsCompactTreeCondition(DataGridViewRow row)
    {
        var node = _treeRows.FirstOrDefault(pair => pair.Value == row).Key;
        if (node is not null && _expandedTreeLeaves.Contains(node)) return false;
        var field = SelectedField(row);
        var value = ReadRowValue(row);
        return row.Cells[OperatorColumn].Value?.ToString() == "=="
            && (field?.Type == ConditionFieldType.Bool && value is "true" or "false" or "1" or "0"
                || IsNumericFlag(field) && value is "0" or "1");
    }

    private static bool IsAuraPresence(FieldItem? field)
        => field?.Category == ConditionFieldCategory.Aura
            && (field.Name.EndsWith(".exists", StringComparison.Ordinal)
                || field.Name.StartsWith("nameplates.", StringComparison.Ordinal) && field.Name.EndsWith("存在", StringComparison.Ordinal));

    private bool IsNumericFlag(FieldItem? field)
        => field?.Name.StartsWith("talent.", StringComparison.Ordinal) == true || IsAuraPresence(field)
            || IsNumericStateFlag(field)
            || field?.Category == ConditionFieldCategory.Custom && field.Type == ConditionFieldType.Int
                && _fields.Any(candidate => candidate.Name == field.Name && candidate.Category == ConditionFieldCategory.Custom && candidate.CustomAssignsOne);

    private static bool IsNumericStateFlag(FieldItem? field)
    {
        if (field?.Category != ConditionFieldCategory.State || field.Type != ConditionFieldType.Int) return false;
        var name = field.Name.StartsWith("state.", StringComparison.OrdinalIgnoreCase) ? field.Name[6..] : field.Name;
        return name is "爆发开关" or "次要爆发" or "爆发药水开关" or "收割者战刃"
            || ClassStateCatalog.IsUnitPrefixCategory(field.Classification ?? "")
                && (name == field.Classification + "施法可打断" || name == field.Classification + "引导可打断");
    }

    private bool IsFlagField(FieldItem? field)
        => field is not null && (IsNumericFlag(field)
            || field.Category == ConditionFieldCategory.Custom && field.Type == ConditionFieldType.Bool
            || field.Category == ConditionFieldCategory.State && field.Type == ConditionFieldType.Bool);

    private bool IsFlagField(ConditionField field)
        => IsFlagField(new FieldItem(field.Name, field.DisplayName, field.Type, field.Category,
            field.Classification, false, field.ItemId));

    private void AddFlagFieldChoices(ToolStripItemCollection items, Control anchor, Action<ConditionField> select)
    {
        var always = _fields.First(field => field.Name == "始终命中");
        items.Add(UiCascadingMenu.Item(anchor, "始终命中", () => select(always)));
        foreach (var category in new[] { "光环", "天赋", "玩家", "单位", "配置开关", "自定义" }
                     .Concat(_allowRuleReferences || _fields.Any(field => field.Classification == "规则") ? new[] { "规则" } : []))
        {
            var fields = _fields.Where(field => IsFlagField(field) && (category switch
            {
                "光环" => field.Category == ConditionFieldCategory.Aura
                    && !field.Name.StartsWith("nameplates.", StringComparison.OrdinalIgnoreCase),
                "天赋" => field.Name.StartsWith("talent.", StringComparison.Ordinal),
                "配置开关" => field.Category == ConditionFieldCategory.State && field.Classification == ClassStateCatalog.CategoryConfig,
                "玩家" => field.Category == ConditionFieldCategory.State
                    && field.Name != "始终命中"
                    && field.Classification is not (ClassStateCatalog.CategoryConfig or "天赋" or "规则" or "规则失效")
                    && !field.Name.StartsWith("nameplates.", StringComparison.OrdinalIgnoreCase)
                    && FlagUnitName(field) == "玩家",
                "单位" => field.Category == ConditionFieldCategory.State
                    && field.Classification is not (ClassStateCatalog.CategoryConfig or "天赋" or "规则" or "规则失效")
                    && !field.Name.StartsWith("nameplates.", StringComparison.OrdinalIgnoreCase)
                    && FlagUnitName(field) != "玩家",
                "自定义" => field.Category == ConditionFieldCategory.Custom,
                "规则" => field.Classification == "规则",
                _ => false
            })).ToArray();
            var group = UiCascadingMenu.LazyItem(anchor, category, children =>
            {
                if (category == "光环")
                {
                    foreach (var classification in fields.GroupBy(field => NormalizeClassification(field.Classification)))
                        children.Add(UiCascadingMenu.LazyItem(anchor, classification.Key, entries => AddFields(entries, classification)));
                }
                else if (category == "单位")
                {
                    foreach (var unit in fields.GroupBy(FlagUnitName)
                                 .OrderBy(group => FlagUnitOrder(group.Key)).ThenBy(group => group.Key, StringComparer.Ordinal))
                        children.Add(UiCascadingMenu.LazyItem(anchor, unit.Key, entries => AddFields(entries, unit)));
                }
                else AddFields(children, fields);
            });
            group.Enabled = fields.Length > 0;
            items.Add(group);
        }

        void AddFields(ToolStripItemCollection entries, IEnumerable<ConditionField> fields)
        {
            foreach (var field in fields)
            {
                var item = new FieldItem(field.Name, field.DisplayName, field.Type, field.Category, field.Classification, false, field.ItemId);
                entries.Add(UiCascadingMenu.Item(anchor, field.DisplayName, () => select(field), ResolveFieldIcon(item)));
            }
        }
    }

    private static string FlagUnitName(ConditionField field)
        => ClassStateCatalog.IsUnitPrefixCategory(field.Classification ?? "")
            ? field.Classification! : "玩家";

    private static int FlagUnitOrder(string name) => name switch
    {
        "目标" => 1, "焦点" => 2, "鼠标" => 3, "宠物" => 4,
        "首领1" => 5, "首领2" => 6, "首领3" => 7, "首领4" => 8, "首领5" => 9,
        _ => int.MaxValue
    };

    private void ShowFlagFieldMenu(Control anchor, DataGridViewRow row)
    {
        var menu = UiCascadingMenu.Create(anchor);
        AddFlagFieldChoices(menu.Items, anchor, field =>
        {
            var active = ReadRowValue(row) is "true" or "1";
            row.Cells[TypeColumn].Value = CategoryItems.First(item => item.Category == field.Category).Display;
            ConfigureType(row, field.Name, field.Classification, "==", active ? "1" : "0", preserveRaw: true);
            TreeChanged();
        });
        ShowTreeMenu(anchor, menu);
    }

    private static string CompactTreeTitle(DataGridViewRow row)
    {
        var active = ReadRowValue(row) is "true" or "1";
        return SelectedField(row)?.Classification == "天赋" ? active ? "天赋已启用" : "天赋未启用"
            : SelectedField(row)?.Category == ConditionFieldCategory.Aura ? active ? "光环已启用" : "光环未启用"
            : active ? "条件成立" : "条件不成立";
    }

    private void ShowTreeAddMenu(Control anchor, ConditionNode parent)
    {
        var menu = UiCascadingMenu.Create(anchor);
        foreach (var enabled in new[] { true, false })
        {
            var flag = UiCascadingMenu.LazyItem(anchor, enabled ? "条件成立 / 已启用" : "条件不成立 / 未启用", children =>
                AddFlagFieldChoices(children, anchor, field =>
                {
                    var value = enabled ? "1" : "0";
                    var child = new ConditionNode { Kind = ConditionNodeKind.Comparison };
                    _treeRows[child] = AddRow(new ConditionTerm(false, field.Name, "==", value));
                    parent.Children.Add(child);
                    TreeChanged();
                }));
            flag.Enabled = _fields.Any(IsFlagField);
            menu.Items.Add(flag);
        }
        foreach (var kind in new[] { ConditionNodeKind.Comparison, ConditionNodeKind.All, ConditionNodeKind.Any, ConditionNodeKind.Not })
            menu.Items.Add(UiCascadingMenu.Item(anchor, TreeKindTitle(kind), () =>
            {
                var child = new ConditionNode { Kind = kind };
                if (kind == ConditionNodeKind.Comparison) _treeRows[child] = AddRow(null);
                parent.Children.Add(child);
                TreeChanged();
            }));
        ShowTreeMenu(anchor, menu);
    }

    private void ShowTreeMenu(Control anchor, ContextMenuStrip menu)
    {
        CloseConditionComboDropDown();
        _conditionComboDropDown = menu;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_conditionComboDropDown, menu)) _conditionComboDropDown = null;
            if (IsHandleCreated) BeginInvoke((Action)menu.Dispose); else menu.Dispose();
        };
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private static string TreeKindTitle(ConditionNodeKind kind) => kind switch
    {
        ConditionNodeKind.All => "全部满足", ConditionNodeKind.Any => "任意满足",
        ConditionNodeKind.Not => "非", _ => "比较"
    };

    private void RemoveNodeRows(ConditionNode node)
    {
        if (_treeRows.Remove(node, out var row)) _conditionsGrid.Rows.Remove(row);
        _expandedTreeLeaves.Remove(node);
        foreach (var child in node.Children) RemoveNodeRows(child);
    }

    private void TreeChanged()
    {
        UpdatePreview();
        QueueTreeRender();
    }

    private void QueueTreeRender()
    {
        if (_treeRenderPending || IsDisposed || !IsHandleCreated) return;
        _treeRenderPending = true;
        BeginInvoke(() =>
        {
            _treeRenderPending = false;
            if (!IsDisposed) RenderConditionTree();
        });
    }

    private void FocusTreeOperand(DataGridViewCell cell)
    {
        QueueTreeRender();
        BeginInvoke(() =>
        {
            if (IsDisposed) return;
            if (cell.OwningRow is { } row && cell.OwningColumn is { } column
                && _treeInputs.TryGetValue((row, column.Name), out var input))
            {
                _treeScroll.ScrollControlIntoView(input.Parent!);
                input.Focus(); input.SelectAll();
            }
        });
    }

    private bool ValidateConditionTree()
    {
        if (_advancedConditionText is not null)
        {
            if (ConditionTree.TryParse(_advancedConditionText, out _, out var error)) return true;
            UiContentDialog.Show(this, error, "条件语法错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        var empty = FindEmpty(_conditionRoot);
        if (empty is null) return true;
        UiContentDialog.Show(this, "分组中还没有条件，请添加条件或删除空分组。", "编辑条件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;

        ConditionNode? FindEmpty(ConditionNode node)
        {
            if (node.Kind != ConditionNodeKind.Comparison && node.Children.Count == 0
                && (node != _conditionRoot || node.Kind != ConditionNodeKind.All)) return node;
            foreach (var child in node.Children)
                if (FindEmpty(child) is { } found) return found;
            return null;
        }
    }

    private void DrawSettings(ref int y)
    {
        y += TreeScale(12);
        var title = NewTreeRow(TreeScale(10), y, 760);
        title.Controls.Add(TreeLabel("规则设置（作用于整条规则）", 0, 400));
        y += TreeScale(42);
        foreach (var row in _conditionsGrid.Rows.Cast<DataGridViewRow>().Where(row => IsRuleSettingField(SelectedField(row))))
        {
            var setting = NewTreeRow(TreeScale(38), y, 730);
            var remove = TreeButton("×", 0, 30);
            remove.Click += (_, _) => { _conditionsGrid.Rows.Remove(row); TreeChanged(); };
            setting.Controls.Add(remove);
            setting.Controls.Add(TreeLabel(SelectedField(row)?.Display ?? "", 40, 130));
            AddTreeOperand(setting, row, ValueColumn, 180);
            y += TreeScale(42);
        }
        var addRow = NewTreeRow(TreeScale(38), y, 730);
        var add = TreeButton("＋ 添加规则设置", 0, 620);
        add.Name = "AddRuleSetting";
        addRow.Controls.Add(add);
        add.Click += (_, _) =>
        {
            var menu = UiCascadingMenu.Create(add);
            foreach (var field in _fields.Where(field => BuiltinConditionFields.IsRuleSetting(field.Name)))
            {
                var item = UiCascadingMenu.Item(add, field.DisplayName, () =>
                {
                    AddRow(new ConditionTerm(false, field.Name, "==", field.Type == ConditionFieldType.Bool ? "true" : "0"));
                    TreeChanged();
                });
                item.Enabled = !_conditionsGrid.Rows.Cast<DataGridViewRow>().Any(row => SelectedField(row)?.Name == field.Name);
                menu.Items.Add(item);
            }
            ShowTreeMenu(add, menu);
        };
        y += TreeScale(46);
    }

    private sealed class ConditionBranchPanel : Panel
    {
        internal List<Rectangle> Branches { get; } = [];
        internal List<(Point Start, Point End)> Links { get; } = [];
        internal ConditionBranchPanel() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.None;
            using var pen = new Pen(Color.FromArgb(170, UiTheme.Muted), Math.Max(1.5f, DeviceDpi / 96f));
            foreach (var branch in Branches)
                e.Graphics.DrawLine(pen, branch.X, branch.Y, branch.X, branch.Bottom);
            foreach (var link in Links)
                e.Graphics.DrawLine(pen, link.Start, link.End);
        }
    }
}
