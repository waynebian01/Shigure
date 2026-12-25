using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Core;

/// <summary>
/// 条件可视化编辑弹窗：嵌套的全部满足、任意满足、非与比较节点。
/// 字段通过类别、分类、字段级联选择，支持两侧字段比较和数值常数。
/// </summary>
public sealed partial class ConditionEditorForm : UiFluentDialogForm
{
    private VersionedSpellIconCatalog Catalog => SpellIconCatalog.ForVersion(_dataVersion);
    private readonly string _dataVersion;
    private readonly NumberCatalog _dungeonCatalog;
    private readonly NumberCatalog _raidCatalog;
    private const string ConnectorColumn = "Connector";
    private const string TypeColumn = "Type";
    private const string ClassificationColumn = "Classification";
    private const string FieldColumn = "Field";
    private const string OperatorColumn = "Operator";
    private const string ValueColumn = "Value";
    private const string DeleteColumn = "Delete";
    private const string Unclassified = "未分类";
    private const int ConditionRowHeight = 46;

    private static readonly string[] AllOperators = ["==", "!=", ">", ">=", "<", "<=", "in", "not in"];
    private static readonly string[] TextOperators = ["==", "!=", "in", "not in"];
    private static readonly string[] BoolOperators = ["==", "!="];
    private static readonly string[] SpellOperators = ["==", "!=", "in", "not in"];
    private static readonly string[] DelayOperators = ["=="];
    private static readonly CategoryItem[] CategoryItems =
    [
        new("状态", ConditionFieldCategory.State),
        new(AppInfo.AppName, ConditionFieldCategory.Builtin),
        new("光环", ConditionFieldCategory.Aura),
        new("冷却", ConditionFieldCategory.Spell),
        new("时间轴", ConditionFieldCategory.Timeline),
        new("动态单位", ConditionFieldCategory.DynamicUnit),
        new("动态数值", ConditionFieldCategory.DynamicValue),
        new("自定义", ConditionFieldCategory.Custom)
    ];

    private readonly IReadOnlyList<ConditionField> _fields;
    // 「值」侧可直接引用的动态数值字段(动态单位的数量/生命值、动态数值), 与手动数字二选一。
    private readonly IReadOnlyList<ConditionField> _valueReferenceFields;
    private readonly IReadOnlyList<ConditionSpell> _spells;
    private readonly IReadOnlyList<ConditionItem> _items;
    private readonly IReadOnlyList<string> _numberArrayNames;
    private readonly Func<IReadOnlyList<ConditionField>>? _conditionFieldsProvider;
    private readonly Func<IReadOnlyList<ConditionSpell>>? _conditionSpellsProvider;
    private readonly Func<IReadOnlyList<ConditionItem>>? _conditionItemsProvider;
    private readonly string _originalCondition;
    private readonly bool _allowRuleSettings;
    private readonly bool _allowRuleReferences;
    private readonly DataGridView _conditionsGrid = new UiThemedDataGridView();
    private readonly Label _previewLabel = new();
    private readonly ToolTip _previewToolTip = new();
    private ToolStripDropDown? _conditionComboDropDown;
    private bool _updatingGrid;
    private string? _advancedConditionText;

    public string ConditionText { get; private set; } = string.Empty;
    public int? DelayMs { get; private set; }
    public int? LogicDelayMs { get; private set; }
    public int? HitDelayMs { get; private set; }
    public int? MatchDelayMs { get; private set; }
    public bool? ContinueLogic { get; private set; }

    public ConditionEditorForm(
        IReadOnlyList<ConditionField> fields,
        string? condition,
        int? delayMs = null,
        int? logicDelayMs = null,
        bool? continueLogic = null,
        bool allowRuleSettings = false,
        Func<IReadOnlyList<ConditionField>>? conditionFieldsProvider = null,
        IReadOnlyList<ConditionSpell>? spells = null,
        Func<IReadOnlyList<ConditionSpell>>? conditionSpellsProvider = null,
        IReadOnlyList<ConditionItem>? items = null,
        Func<IReadOnlyList<ConditionItem>>? conditionItemsProvider = null,
        IReadOnlyList<string>? numberArrayNames = null,
        string dataVersion = "Retail",
        int? matchDelayMs = null,
        int? hitDelayMs = null,
        bool allowRuleReferences = false)
    {
        _allowRuleReferences = allowRuleReferences;
        _dataVersion = dataVersion;
        _dungeonCatalog = NumberCatalog.LoadDungeons(dataVersion);
        _raidCatalog = NumberCatalog.LoadRaids(dataVersion);
        // 保存独立快照，避免父级字段集合后续刷新时影响当前弹窗；子弹窗则通过 provider 取得最新目录。
        _fields = fields.Where(field => field.Name != "始终命中")
            .Append(new ConditionField("始终命中", "始终命中", ConditionFieldType.Bool,
                ConditionFieldCategory.State, "常量"))
            .ToArray();
        _valueReferenceFields = _fields
            .Where(field => field.Type is ConditionFieldType.Int or ConditionFieldType.Number
                && (field.Category is ConditionFieldCategory.DynamicValue or ConditionFieldCategory.DynamicUnit
                    || (field.Category == ConditionFieldCategory.Builtin
                        && !BuiltinConditionFields.IsRuleSetting(field.Name))))
            .ToArray();
        _spells = (spells ?? []).ToArray();
        _items = (items ?? []).ToArray();
        _numberArrayNames = (numberArrayNames ?? []).ToArray();
        _conditionFieldsProvider = conditionFieldsProvider;
        _conditionSpellsProvider = conditionSpellsProvider;
        _conditionItemsProvider = conditionItemsProvider;
        _originalCondition = condition ?? string.Empty;
        _allowRuleSettings = allowRuleSettings;
        InitializeComponent();
        SpellIconCatalog.CatalogChanged += OnSpellIconCatalogChanged;

        LoadConditionTree(condition);

        if (_allowRuleSettings && delayMs is > 0)
        {
            AddRow(new ConditionTerm(
                OrWithPrevious: false,
                BuiltinConditionFields.Delay,
                "==",
                delayMs.Value.ToString(CultureInfo.InvariantCulture)));
        }

        if (_allowRuleSettings && logicDelayMs is > 0)
        {
            AddRow(new ConditionTerm(
                OrWithPrevious: false,
                BuiltinConditionFields.LogicDelay,
                "==",
                logicDelayMs.Value.ToString(CultureInfo.InvariantCulture)));
        }

        if (_allowRuleSettings && hitDelayMs is > 0)
        {
            AddRow(new ConditionTerm(false, BuiltinConditionFields.HitDelay, "==",
                hitDelayMs.Value.ToString(CultureInfo.InvariantCulture)));
        }

        if (_allowRuleSettings && matchDelayMs is > 0)
        {
            AddRow(new ConditionTerm(false, BuiltinConditionFields.MatchDelay, "==",
                matchDelayMs.Value.ToString(CultureInfo.InvariantCulture)));
        }

        if (_allowRuleSettings && continueLogic is true)
        {
            AddRow(new ConditionTerm(
                OrWithPrevious: false,
                BuiltinConditionFields.ContinueLogic,
                "==",
                "true"));
        }

        // 空条件直接落在一条可填行上, 无需先去找"添加条件"。
        RefreshConnectors();
        RenderConditionTree();
        UpdatePreview();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiTheme.ApplyDarkTitleBar(this);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var cache = UiCacheStore.Load();
        UiTheme.RestoreCachedDialogPlacement(
            this,
            cache.ConditionEditorWindowSize,
            cache.ConditionEditorWindowLocation);
        RenderConditionTree();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // 重建控件时 WinForms 可能滚动到自动获得焦点的输入框，首次展示固定从根分组开始。
        _treeScroll.AutoScrollPosition = Point.Empty;
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        UiTheme.SaveCachedDialogPlacement(
            this,
            (c, size) => c.ConditionEditorWindowSize = size,
            (c, location) => c.ConditionEditorWindowLocation = location);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        SpellIconCatalog.CatalogChanged -= OnSpellIconCatalogChanged;
        CloseConditionComboDropDown();
        _previewToolTip.Dispose();
        UiTheme.SaveCachedDialogPlacement(
            this,
            (c, size) => c.ConditionEditorWindowSize = size,
            (c, location) => c.ConditionEditorWindowLocation = location);
        base.OnFormClosed(e);
    }

    private void OnSpellIconCatalogChanged()
        => UiEditorHelpers.RunOnUiThreadIfAlive(this, RenderConditionTree);

    private void InitializeComponent()
    {
        Text = "编辑条件";
        Font = UiTheme.CreateUiFont(9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        // 默认高度相对原 650/460 翻倍；宽高均可调并缓存。
        var baseHeight = _allowRuleSettings ? 650 : 460;
        UiTheme.ConfigureResizableDialog(this, 1080, baseHeight * 2, 980, baseHeight);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Padding = new Padding(UiTheme.CardPadding, 10, UiTheme.CardPadding, 10),
            ColumnCount = 1
        };
        Controls.Add(root);

        ConfigureConditionsGrid();

        var rowIndex = 0;
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(BuildConditionsCard(), 0, rowIndex++);

        _previewLabel.Dock = DockStyle.Fill;
        _previewLabel.ForeColor = UiTheme.Muted;
        _previewLabel.Font = UiTheme.CreateMonoFont(8.75F);
        _previewLabel.TextAlign = ContentAlignment.MiddleLeft;
        _previewLabel.AutoEllipsis = true;
        _previewLabel.Margin = new Padding(0);
        var previewCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(UiTheme.CardPadding, 6, UiTheme.CardPadding, 6),
            Margin = new Padding(0, 0, 0, UiTheme.PageGap),
            ColumnCount = 1,
            RowCount = 1
        };
        previewCard.Controls.Add(_previewLabel, 0, 0);
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.Controls.Add(previewCard, 0, rowIndex++);

        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        root.Controls.Add(BuildActionRow(), 0, rowIndex++);
        root.RowCount = rowIndex;
        InstallFluentChrome(resizable: true, allowMaximize: true);
    }

    private Control BuildConditionsCard()
    {
        // 表格仅保存成熟的字段/值适配信息，树中每个比较节点绑定独立行。
        _conditionsGrid.Visible = false;
        Controls.Add(_conditionsGrid);
        return BuildConditionTreeCard();
    }

    private void ConfigureConditionsGrid()
    {
        UiTheme.StyleDataGridView(_conditionsGrid);
        _conditionsGrid.Dock = DockStyle.Fill;
        _conditionsGrid.Margin = new Padding(0, 4, 0, 6);
        _conditionsGrid.AllowUserToAddRows = false;
        _conditionsGrid.AllowUserToDeleteRows = false;
        _conditionsGrid.AllowUserToResizeColumns = true;
        _conditionsGrid.AllowUserToResizeRows = false;
        _conditionsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _conditionsGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        _conditionsGrid.RowHeadersVisible = false;
        _conditionsGrid.RowTemplate.Height = UiTheme.Scale(_conditionsGrid, ConditionRowHeight);
        _conditionsGrid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _conditionsGrid.MultiSelect = false;
        // 下拉单元格由深色受控列表处理；文本值单元格在 CellClick 中显式进入编辑态。
        _conditionsGrid.EditMode = DataGridViewEditMode.EditProgrammatically;

        _conditionsGrid.Columns.Add(CreateComboColumn(ConnectorColumn, "连接", 82, 64));
        _conditionsGrid.Columns.Add(CreateComboColumn(TypeColumn, "类型", 118, 90));
        _conditionsGrid.Columns.Add(CreateComboColumn(ClassificationColumn, "分类", 130, 100));
        // 保留分类元数据供旧条件往返读取，界面统一通过字段级联菜单选择。
        _conditionsGrid.Columns[TypeColumn]!.Visible = false;
        _conditionsGrid.Columns[ClassificationColumn]!.Visible = false;

        var fieldColumn = CreateComboColumn(FieldColumn, "字段", 260, 260);
        // 窗口宽度变化时由字段列占用剩余空间，便于显示完整字段名称。
        fieldColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        fieldColumn.FillWeight = 50;
        // 字段列始终保存唯一字段名，显示名称只负责界面文本。
        // 避免 DataGridView 在对象值与格式化字符串之间切换，导致预览丢行或跨行串值。
        fieldColumn.DisplayMember = nameof(FieldItem.Display);
        fieldColumn.ValueMember = nameof(FieldItem.Name);
        fieldColumn.ValueType = typeof(string);
        _conditionsGrid.Columns.Add(fieldColumn);

        _conditionsGrid.Columns.Add(CreateComboColumn(OperatorColumn, "判断", 88, 70));
        _conditionsGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = ValueColumn,
            HeaderText = "字段",
            Width = 260,
            MinimumWidth = 180,
            FillWeight = 50,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _conditionsGrid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = DeleteColumn,
            HeaderText = string.Empty,
            Text = "✕",
            UseColumnTextForButtonValue = true,
            Width = 42,
            MinimumWidth = 42,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Resizable = DataGridViewTriState.False,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            FlatStyle = FlatStyle.Flat
        });
        _conditionsGrid.Columns[DeleteColumn]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _conditionsGrid.Columns[DeleteColumn]!.DefaultCellStyle.ForeColor = UiTheme.Danger;

        if (_conditionsGrid.Columns[TypeColumn] is DataGridViewComboBoxColumn typeColumn)
        {
            typeColumn.Items.AddRange(CategoryItems
                .Where(item => item.Category != ConditionFieldCategory.Builtin
                    || _allowRuleSettings
                    || _fields.Any(field => field.Category == ConditionFieldCategory.Builtin
                        && !BuiltinConditionFields.IsRuleSetting(field.Name)))
                .Select(item => item.Display)
                .ToArray());
        }

        if (_conditionsGrid.Columns[ConnectorColumn] is DataGridViewComboBoxColumn connectorColumn)
        {
            connectorColumn.Items.AddRange([string.Empty, "且", "或"]);
        }

        _conditionsGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_conditionsGrid.IsCurrentCellDirty
                && _conditionsGrid.CurrentCell is DataGridViewComboBoxCell)
            {
                _conditionsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _conditionsGrid.CellValueChanged += OnGridCellValueChanged;
        _conditionsGrid.DataError += (_, e) => e.ThrowException = false;
    }

    private static DataGridViewComboBoxColumn CreateComboColumn(
        string name,
        string headerText,
        int width,
        int minimumWidth)
        => new()
        {
            Name = name,
            HeaderText = headerText,
            Width = width,
            MinimumWidth = minimumWidth,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
            FlatStyle = FlatStyle.Flat,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };

    private Image? ResolveFieldIcon(FieldItem field)
    {
        if (field.Name.StartsWith("talent.", StringComparison.Ordinal)
            && long.TryParse(field.Name[7..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var talentId))
            return Catalog.Get(talentId);
        if (TraitsLayout.TryParseRankField(field.Name, out var traitRankId))
            return Catalog.Get(traitRankId);

        if (field.ItemId is > 0)
        {
            return Catalog.GetItem(field.ItemId.Value);
        }

        if (field.IsCustom
            || field.Category is not (ConditionFieldCategory.Spell or ConditionFieldCategory.Aura))
        {
            return null;
        }

        if (SpellFieldKey.TryParseSpell(field.Name, out var spellId, out _)
            || SpellFieldKey.TryParseAura(field.Name, out _, out spellId, out _)
            || SpellFieldKey.TryParseAuraMember(field.Name, out spellId, out _))
        {
            return Catalog.Get(spellId);
        }

        return null;
    }

    private void CloseConditionComboDropDown()
    {
        _conditionComboDropDown?.Close(ToolStripDropDownCloseReason.AppClicked);
        _conditionComboDropDown = null;
    }

    private Control BuildActionRow()
    {
        var row = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(UiTheme.CardPadding, 10, UiTheme.CardPadding, 10),
            ColumnCount = 2,
            RowCount = 1
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 184));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var rightButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };

        var okButton = UiTheme.CreateButton("确定", UiTheme.ButtonKind.Primary);
        UiTheme.StyleActionButton(okButton, 80);
        okButton.Margin = new Padding(8, 0, 0, 0);
        okButton.Click += (_, _) => TryConfirm();

        var cancelButton = UiTheme.CreateButton("取消", UiTheme.ButtonKind.Secondary);
        UiTheme.StyleActionButton(cancelButton, 80);
        cancelButton.Margin = new Padding(8, 0, 0, 0);
        cancelButton.Click += (_, _) => DialogResult = DialogResult.Cancel;

        rightButtons.Controls.Add(okButton);
        rightButtons.Controls.Add(cancelButton);
        var advancedButton = UiTheme.CreateButton("高级编辑", UiTheme.ButtonKind.Secondary);
        UiTheme.StyleActionButton(advancedButton, 144);
        void FitAdvancedButton()
        {
            var textSize = TextRenderer.MeasureText(
                advancedButton.Text,
                advancedButton.Font,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            advancedButton.Width = Math.Max(
                UiTheme.Scale(advancedButton, 144),
                textSize.Width + advancedButton.Padding.Horizontal + UiTheme.Scale(advancedButton, 32));
            advancedButton.Height = Math.Max(
                advancedButton.Height,
                textSize.Height + advancedButton.Padding.Vertical + UiTheme.Scale(advancedButton, 8));
        }
        advancedButton.HandleCreated += (_, _) => FitAdvancedButton();
        advancedButton.FontChanged += (_, _) => FitAdvancedButton();
        FitAdvancedButton();
        advancedButton.Margin = Padding.Empty;
        advancedButton.Click += (_, _) => EditConditionText();
        row.Controls.Add(advancedButton, 0, 0);
        row.Controls.Add(rightButtons, 1, 0);

        AcceptButton = okButton;
        CancelButton = cancelButton;
        return row;
    }

    private string CurrentConditionText()
    {
        if (_advancedConditionText is not null) return _advancedConditionText;
        SynchronizeTreeTerms();
        return ConditionTree.Build(_conditionRoot);
    }

    private void EditConditionText()
    {
        CloseConditionComboDropDown();
        _conditionsGrid.EndEdit();
        using var editor = new ConditionTextEditorForm(CurrentConditionText());
        if (editor.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var settingTerms = _conditionsGrid.Rows.Cast<DataGridViewRow>()
            .Select(row => (Field: SelectedField(row), Value: ReadRowValue(row)))
            .Where(item => IsRuleSettingField(item.Field))
            .Select(item => new ConditionTerm(false, item.Field!.Name, "==", item.Value))
            .ToArray();

        _conditionsGrid.Rows.Clear();
        LoadConditionTree(editor.ConditionText);

        foreach (var setting in settingTerms)
        {
            AddRow(setting);
        }

        RefreshConnectors();
        RenderConditionTree();
        UpdatePreview();
    }

    // 提交前对两类静默丢失给出确认: 不完整行被忽略、或结果为空会把条件清成"始终命中"。
    private void TryConfirm()
    {
        _conditionsGrid.EndEdit();
        if (!ValidateConditionTree()) return;
        if (!TryValidateConstants()) return;
        var text = CurrentConditionText();
        var incomplete = _advancedConditionText is null
            ? _conditionsGrid.Rows.Cast<DataGridViewRow>().Count(IsRowIncomplete)
            : 0;
        if (incomplete > 0
            && UiContentDialog.Show(
                $"有 {incomplete} 行不完整(字段或值为空), 将被忽略。继续？",
                AppInfo.AppName,
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning) != DialogResult.OK)
        {
            return;
        }

        if (!TryReadDelay(out var delayMs))
        {
            return;
        }

        if (!TryReadLogicDelay(out var logicDelayMs))
        {
            return;
        }

        if (!TryReadHitDelay(out var hitDelayMs))
        {
            return;
        }

        if (!TryReadMatchDelay(out var matchDelayMs))
        {
            return;
        }

        if (!TryReadContinueLogic(out var continueLogic))
        {
            return;
        }

        // 仅当原本有条件、现在条件为空时才提醒(避免把已有规则误清成"始终命中")。
        if (text.Length == 0
            && !string.IsNullOrWhiteSpace(_originalCondition)
            && UiContentDialog.Show(
                "当前条件为空, 将清除该规则的条件(始终命中)。继续？",
                AppInfo.AppName,
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning) != DialogResult.OK)
        {
            return;
        }

        ConditionText = text;
        DelayMs = delayMs;
        LogicDelayMs = logicDelayMs;
        HitDelayMs = hitDelayMs;
        MatchDelayMs = matchDelayMs;
        ContinueLogic = continueLogic;
        DialogResult = DialogResult.OK;
    }

    // 恰好字段与值一空一非空 → 不完整; 两者都空只是空行(静默忽略, 不算不完整)。
    private static bool IsRowIncomplete(DataGridViewRow row)
    {
        if (IsRuleSettingField(SelectedField(row)))
        {
            return false;
        }

        var field = SelectedField(row)?.Name.Trim() ?? string.Empty;
        var value = ReadRowValue(row);
        return (field.Length == 0) ^ (value.Length == 0);
    }

    private DataGridViewRow AddRow(ConditionTerm? term)
    {
        if (term is not null && EncounterTimelineStateLayout.TryParseField(term.Field, out var slot, out var remaining))
        {
            term = term with { Field = slot == 0
                ? remaining ? EncounterTimelineStateLayout.AnyRemainingField : EncounterTimelineStateLayout.AnySpellIdField
                : remaining ? EncounterTimelineStateLayout.RemainingField(slot) : EncounterTimelineStateLayout.SpellIdField(slot) };
        }
        var index = _conditionsGrid.Rows.Add();
        var row = _conditionsGrid.Rows[index];
        row.Height = _conditionsGrid.RowTemplate.Height;
        row.Cells[ConnectorColumn].Value = term?.OrWithPrevious == true ? "或" : "且";

        var category = ResolveCategory(term?.Field);
        var classification = ResolveClassification(term?.Field, category);
        _updatingGrid = true;
        try
        {
            row.Cells[TypeColumn].Value = CategoryItems.First(item => item.Category == category).Display;
            ConfigureType(row, term?.Field, classification, term?.Op, term?.Value, preserveRaw: true);
        }
        finally
        {
            _updatingGrid = false;
        }

        RefreshConnectors();
        return row;
    }

    private void OnGridCellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (_updatingGrid || e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        var row = _conditionsGrid.Rows[e.RowIndex];
        var columnName = _conditionsGrid.Columns[e.ColumnIndex].Name;
        _updatingGrid = true;
        try
        {
            if (columnName == TypeColumn)
            {
                ConfigureType(row, null, null, null, null, preserveRaw: false);
            }
            else if (columnName == ClassificationColumn)
            {
                ConfigureFields(row, null);
                ConfigureField(row, null, null, preserveRaw: false);
            }
            else if (columnName == FieldColumn)
            {
                ConfigureField(
                    row,
                    row.Cells[OperatorColumn].Value?.ToString(),
                    ReadRowValue(row),
                    preserveRaw: false);
            }
            else if (columnName == OperatorColumn)
            {
                ConfigureValueCell(row, ReadRowValue(row), preserveRaw: true);
            }
        }
        finally
        {
            _updatingGrid = false;
        }

        RefreshConnectors();
        UpdatePreview();
        _conditionsGrid.InvalidateRow(e.RowIndex);
    }

    private void RefreshConnectors()
    {
        var wasUpdating = _updatingGrid;
        _updatingGrid = true;
        try
        {
            for (var i = 0; i < _conditionsGrid.Rows.Count; i++)
            {
                var cell = (DataGridViewComboBoxCell)_conditionsGrid.Rows[i].Cells[ConnectorColumn];
                var visible = i > 0 && !IsRuleSettingField(SelectedField(_conditionsGrid.Rows[i]));
                cell.ReadOnly = !visible;
                cell.DisplayStyle = visible
                    ? DataGridViewComboBoxDisplayStyle.DropDownButton
                    : DataGridViewComboBoxDisplayStyle.Nothing;
                var desiredValue = visible && cell.Value?.ToString() is ("且" or "或")
                    ? cell.Value?.ToString()
                    : visible ? "且" : string.Empty;
                if (!string.Equals(cell.Value?.ToString(), desiredValue, StringComparison.Ordinal))
                {
                    cell.Value = desiredValue;
                }
            }
        }
        finally
        {
            _updatingGrid = wasUpdating;
        }
    }

    private void ConfigureType(
        DataGridViewRow row,
        string? currentField,
        string? desiredClassification,
        string? desiredOp,
        string? rawValue,
        bool preserveRaw)
    {
        var category = SelectedCategory(row);
        ConfigureClassification(row, category, currentField, desiredClassification);
        ConfigureFields(row, currentField);
        ConfigureField(row, desiredOp, rawValue, preserveRaw);
    }

    private void ConfigureClassification(
        DataGridViewRow row,
        ConditionFieldCategory category,
        string? currentField,
        string? desiredClassification)
    {
        var cell = (DataGridViewComboBoxCell)row.Cells[ClassificationColumn];
        cell.Items.Clear();
        var enabled = category is ConditionFieldCategory.State
            or ConditionFieldCategory.Timeline
            or ConditionFieldCategory.Aura
            or ConditionFieldCategory.Spell;
        cell.ReadOnly = !enabled;
        cell.DisplayStyle = enabled
            ? DataGridViewComboBoxDisplayStyle.DropDownButton
            : DataGridViewComboBoxDisplayStyle.Nothing;
        if (!enabled)
        {
            cell.Value = null;
            return;
        }

        var options = ClassificationOptions(category);

        cell.Items.AddRange(options
            .Select(option => GetClassificationDisplayName(category, option))
            .Cast<object>()
            .ToArray());
        var currentDefinition = FindField(currentField);
        var selected = desiredClassification
            ?? currentDefinition?.Classification;
        selected = string.IsNullOrWhiteSpace(selected)
            ? options[0]
            : NormalizeClassification(selected);
        if (!options.Contains(selected, StringComparer.Ordinal))
        {
            cell.Items.Add(selected);
        }

        cell.Value = GetClassificationDisplayName(category, selected);
    }

    private void ConfigureFields(DataGridViewRow row, string? currentField)
    {
        var category = SelectedCategory(row);
        var classification = GetClassificationStorageName(
            category,
            row.Cells[ClassificationColumn].Value?.ToString());
        if (ConditionCalculation.TryUnwrap(currentField, out _))
        {
            row.Cells[FieldColumn] = new ReferenceValueCell { Value = currentField };
            return;
        }
        if (ConditionOperand.TryNumber(currentField, out _))
        {
            row.Cells[FieldColumn] = new ConstantOperandCell { Value = currentField };
            return;
        }
        if (row.Cells[FieldColumn] is not DataGridViewComboBoxCell)
            row.Cells[FieldColumn] = new DataGridViewComboBoxCell
            {
                FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                DisplayMember = nameof(FieldItem.Display), ValueMember = nameof(FieldItem.Name), ValueType = typeof(string)
            };
        var cell = (DataGridViewComboBoxCell)row.Cells[FieldColumn];
        cell.Items.Clear();

        foreach (var field in _fields.Where(field =>
                     field.Category == category
                     && (_allowRuleSettings || !BuiltinConditionFields.IsRuleSetting(field.Name))
                     && (category is not (ConditionFieldCategory.State
                             or ConditionFieldCategory.Timeline
                             or ConditionFieldCategory.Aura
                             or ConditionFieldCategory.Spell)
                         || string.Equals(
                             NormalizeClassification(field.Classification),
                             classification,
                             StringComparison.Ordinal)))
                     .OrderBy(field => category == ConditionFieldCategory.Builtin ? field.Name switch
                     {
                         BuiltinConditionFields.Delay => 0,
                         BuiltinConditionFields.LogicDelay => 1,
                         BuiltinConditionFields.HitDelay => 2,
                         BuiltinConditionFields.MatchDelay => 3,
                         BuiltinConditionFields.ContinueLogic => 4,
                         BuiltinConditionFields.VolumeRecognition => 5,
                         BuiltinConditionFields.SoundRecognition => 6,
                         _ => 7
                     } : 0))
        {
            cell.Items.Add(new FieldItem(
                field.Name,
                field.DisplayName,
                field.Type,
                field.Category,
                field.Classification,
                IsCustom: false,
                field.ItemId));
        }

        FieldItem? selected = null;
        if (!string.IsNullOrWhiteSpace(currentField))
        {
            selected = cell.Items.Cast<FieldItem>().FirstOrDefault(item =>
                string.Equals(item.Name, currentField, StringComparison.OrdinalIgnoreCase));
            if (selected is null)
            {
                var displayName = TraitsLayout.TryParseRankField(currentField, out var rankSpellId)
                    ? TraitsLayout.RankDisplayName(rankSpellId, Catalog.ResolveSuggestionName(rankSpellId, null))
                    : $"{currentField} (自定义)";
                selected = new FieldItem(
                    currentField,
                    displayName,
                    ConditionFieldType.Int,
                    category,
                    classification,
                    IsCustom: !TraitsLayout.IsField(currentField));
                cell.Items.Add(selected);
            }
        }

        selected ??= cell.Items.Cast<FieldItem>().FirstOrDefault();
        cell.Value = selected?.Name;
    }

    private void ConfigureField(
        DataGridViewRow row,
        string? desiredOp,
        string? rawValue,
        bool preserveRaw)
    {
        PopulateOps(row, desiredOp);
        ConfigureValueCell(row, rawValue, preserveRaw);
    }

    private ConditionFieldCategory ResolveCategory(string? fieldName)
    {
        if (ConditionOperand.TryNumber(fieldName, out _)) return ConditionFieldCategory.Custom;
        if (EncounterTimelineStateLayout.TryParseField(fieldName, out _, out _)) return ConditionFieldCategory.Timeline;
        if (string.IsNullOrWhiteSpace(fieldName))
        {
            return ConditionFieldCategory.State;
        }

        var field = _fields.FirstOrDefault(field =>
            string.Equals(field.Name, fieldName, StringComparison.OrdinalIgnoreCase));
        if (field is not null)
        {
            return field.Category;
        }

        if (fieldName.StartsWith("auras.", StringComparison.OrdinalIgnoreCase))
        {
            return ConditionFieldCategory.Aura;
        }

        if (fieldName.StartsWith("spells.", StringComparison.OrdinalIgnoreCase))
        {
            return ConditionFieldCategory.Spell;
        }

        return ConditionFieldCategory.State;
    }

    private string? ResolveClassification(string? fieldName, ConditionFieldCategory category)
    {
        if (EncounterTimelineStateLayout.TryParseField(fieldName, out var slot, out _))
            return EncounterTimelineStateLayout.Classification(slot);
        if (EquippedItemLayout.IsField(fieldName))
            return EquippedItemLayout.Category;
        if (TotemLayout.IsField(fieldName))
            return TotemLayout.Category;
        if (PlayerStatLayout.IsField(fieldName))
            return PlayerStatLayout.Category;
        if (TraitsLayout.IsField(fieldName))
            return TraitsLayout.Category;
        var field = FindField(fieldName);
        return field?.Classification
            ?? (category == ConditionFieldCategory.Aura
                ? fieldName?.StartsWith("auras.目标", StringComparison.OrdinalIgnoreCase) == true
                    ? "目标光环"
                    : fieldName?.StartsWith("auras.焦点", StringComparison.OrdinalIgnoreCase) == true
                        ? "焦点光环"
                        : "玩家"
                : category == ConditionFieldCategory.Spell
                    ? fieldName?.StartsWith("spells.", StringComparison.OrdinalIgnoreCase) == true
                        ? CooldownConditionClassifications.Spell
                        : CooldownConditionClassifications.Item
                    : ClassStateCatalog.CategoryState);
    }

    private ConditionField? FindField(string? fieldName)
    {
        if (string.IsNullOrWhiteSpace(fieldName))
        {
            return null;
        }

        var found = _fields.FirstOrDefault(field =>
            string.Equals(field.Name, fieldName, StringComparison.OrdinalIgnoreCase));
        if (found is not null)
        {
            return found;
        }

        if (TraitsLayout.TryParseRankField(fieldName, out var traitSpellId))
        {
            return new ConditionField(
                TraitsLayout.RankField(traitSpellId),
                TraitsLayout.RankDisplayName(traitSpellId, Catalog.ResolveSuggestionName(traitSpellId, null)),
                ConditionFieldType.Int,
                ConditionFieldCategory.State,
                TraitsLayout.Category);
        }

        return null;
    }

    private static void PopulateOps(DataGridViewRow row, string? desiredOp)
    {
        var field = SelectedField(row);
        var isRuleSetting = IsRuleSettingField(field);
        var ops = isRuleSetting || field?.Name == BuiltinConditionFields.SoundRecognition
            ? DelayOperators
            : SpellIdConditionFields.Contains(field?.Name) || ItemIdConditionFields.Contains(field?.Name)
                ? SpellOperators
                : field is { IsCustom: false, Type: ConditionFieldType.Bool }
                    ? BoolOperators
                    : field is { IsCustom: false, Type: ConditionFieldType.String }
                        ? TextOperators
                        : AllOperators;

        var cell = (DataGridViewComboBoxCell)row.Cells[OperatorColumn];
        cell.Items.Clear();
        cell.Items.AddRange(ops);
        var normalizedOp = isRuleSetting ? "==" : ConditionExpression.NormalizeOperator(desiredOp);
        var index = normalizedOp.Length == 0 ? -1 : Array.IndexOf(ops, normalizedOp);
        cell.Value = ops[index >= 0 ? index : 0];
        cell.ReadOnly = isRuleSetting;
        cell.DisplayStyle = isRuleSetting
            ? DataGridViewComboBoxDisplayStyle.Nothing
            : DataGridViewComboBoxDisplayStyle.DropDownButton;
    }

    private void ConfigureValueCell(DataGridViewRow row, string? rawValue, bool preserveRaw)
    {
        var field = SelectedField(row);
        if (ConditionCalculation.TryUnwrap(rawValue, out _))
        {
            row.Cells[ValueColumn] = new ReferenceValueCell { Value = rawValue };
            return;
        }
        if (ConditionOperand.TryReference(rawValue, out _) && !IsRuleSettingField(field)
            && !ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString()))
        {
            row.Cells[ValueColumn] = new FieldReferenceValueCell { Value = rawValue };
            row.Cells[ValueColumn].ReadOnly = true;
            return;
        }
        if (field?.Name == BuiltinConditionFields.SoundRecognition)
        {
            // 音效直接显示文件名，留出下拉按钮和扩展名的空间。
            var valueColumn = _conditionsGrid.Columns[ValueColumn]!;
            valueColumn.Width = Math.Max(valueColumn.Width,
                Math.Min(TextRenderer.MeasureText(SoundCatalog.DefaultFileName, _conditionsGrid.Font).Width
                    + UiTheme.Scale(_conditionsGrid, 80), UiTheme.Scale(_conditionsGrid, 360)));
            var typeColumn = _conditionsGrid.Columns[TypeColumn]!;
            typeColumn.Width = Math.Max(typeColumn.Width,
                TextRenderer.MeasureText(AppInfo.AppName, _conditionsGrid.Font).Width
                    + UiTheme.Scale(_conditionsGrid, 70));
            var combo = new DataGridViewComboBoxCell
            {
                FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton
            };
            var names = SoundCatalog.GetNames();
            foreach (var name in names) combo.Items.Add(name);
            var selected = rawValue?.Trim().Trim('"', '\'') ?? string.Empty;
            if (selected.Length == 0) selected = names.FirstOrDefault() ?? string.Empty;
            if (!combo.Items.Contains(selected)) combo.Items.Add(selected);
            combo.Items.Add(SoundCatalog.ImportOption);
            combo.Value = selected;
            combo.ToolTipText = $"从 {SoundCatalog.UserDirectory} 读取音效，按完整文件名判断；支持不超过 5 秒的 WAV / OGG 文件。";
            row.Cells[ValueColumn] = combo;
            return;
        }
        if (SpellIdConditionFields.Contains(field?.Name)
            && !ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString()))
        {
            ConfigureSpellValueCell(row, rawValue, preserveRaw);
            return;
        }

        if (ItemIdConditionFields.Contains(field?.Name))
        {
            ConfigureItemValueCell(row, rawValue, preserveRaw);
            return;
        }

        if (field?.Name is "地下城" or "团队副本"
            && !ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString()))
        {
            var value = rawValue?.Trim() ?? string.Empty;
            row.Cells[ValueColumn] = new InstanceValueCell { Value = value.Length == 0 ? "0" : value };
            return;
        }

        if (string.Equals(field?.Name, "首领战", StringComparison.Ordinal))
        {
            var bossValue = rawValue?.Trim() ?? string.Empty;
            if (!preserveRaw && bossValue.Length == 0)
            {
                bossValue = "0";
            }
            row.Cells[ValueColumn] = new BossValueCell { Value = bossValue.Length == 0 ? "0" : bossValue };
            return;
        }

        if (field is { IsCustom: false, Type: ConditionFieldType.Bool })
        {
            var combo = new DataGridViewComboBoxCell
            {
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                FlatStyle = FlatStyle.Flat
            };
            combo.Items.AddRange(["成立", "不成立"]);
            combo.Value = IsFalseText(rawValue) ? "不成立" : "成立";
            row.Cells[ValueColumn] = combo;
            return;
        }

        var text = rawValue?.Trim() ?? string.Empty;
        if (ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString()))
        {
            text = ConditionExpression.NormalizeInValue(text);
        }
        else if (!preserveRaw && field is { IsCustom: false, Type: ConditionFieldType.Int })
        {
            text = TryParseIntegerText(text, out var number)
                ? number.ToString("0", CultureInfo.InvariantCulture)
                : "0";
        }
        else if (!preserveRaw && field is { IsCustom: false, Type: ConditionFieldType.Number })
        {
            text = decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                ? number.ToString(CultureInfo.InvariantCulture) : "0";
        }
        else if (text.Length == 0 && field is { IsCustom: false, Type: ConditionFieldType.Int or ConditionFieldType.Number })
        {
            text = "0";
        }

        row.Cells[ValueColumn] = !ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString())
            && ConditionOperand.TryNumber(text, out _)
                ? new ConstantOperandCell { Value = text }
                : new ReferenceValueCell { Value = text };
        if (field?.Name == BuiltinConditionFields.VolumeRecognition)
            row.Cells[ValueColumn].ToolTipText = "目标程序当前的音频峰值：0–100，支持小数；无声音时为 0。";
        if (ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString())
            && _numberArrayNames.Count > 0)
        {
            row.Cells[ValueColumn].ToolTipText = "可输入数组名：" + string.Join("、", _numberArrayNames) + "；或输入逗号分隔的数字";
        }
    }

    private void BeginEditValueCell(DataGridViewCell cell)
    {
        if (IsDisposed || Disposing || cell.DataGridView is null || cell.ReadOnly)
        {
            return;
        }

        FocusTreeOperand(cell);
    }

    private void ConfigureSpellValueCell(DataGridViewRow row, string? rawValue, bool preserveRaw)
    {
        var value = preserveRaw ? rawValue?.Trim() ?? string.Empty : string.Empty;
        var combo = new DataGridViewComboBoxCell
        {
            DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
            FlatStyle = FlatStyle.Flat,
            DisplayMember = nameof(SpellValueItem.Display),
            ValueMember = nameof(SpellValueItem.Value),
            ValueType = typeof(string)
        };
        foreach (var spell in _spells
                     .Where(spell => spell.SpellId > 0)
                     .DistinctBy(spell => spell.SpellId)
                     .OrderBy(spell => spell.Index)
                     .ThenBy(spell => spell.SpellId)
                     .GroupBy(spell => spell.Name, StringComparer.Ordinal)
                     // 已保存的其他等级 ID 继续作为该同名选项的值，避免改写条件或误报缺失。
                     .Select(group => group.FirstOrDefault(spell =>
                         string.Equals(spell.SpellId.ToString(CultureInfo.InvariantCulture), value, StringComparison.Ordinal))
                         ?? group.First())
                     .OrderBy(spell => spell.Index)
                     .ThenBy(spell => spell.SpellId))
        {
            combo.Items.Add(new SpellValueItem(
                spell.SpellId.ToString(CultureInfo.InvariantCulture),
                spell.DisplayName,
                spell.SpellId,
                spell.Index));
        }

        if (value.Length == 0 && combo.Items.Count > 0)
        {
            value = ((SpellValueItem)combo.Items[0]!).Value;
        }

        if (value.Length > 0
            && !combo.Items.Cast<SpellValueItem>().Any(item =>
                string.Equals(item.Value, value, StringComparison.Ordinal)))
        {
            var parsed = long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var spellId)
                ? spellId
                : 0;
            combo.Items.Insert(0, new SpellValueItem(
                value,
                $"spellId {value}（不存在）",
                parsed,
                Missing: true));
        }

        combo.Value = value;
        row.Cells[ValueColumn] = combo;
    }

    private void ConfigureItemValueCell(DataGridViewRow row, string? rawValue, bool preserveRaw)
    {
        var combo = new DataGridViewComboBoxCell
        {
            DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
            FlatStyle = FlatStyle.Flat,
            DisplayMember = nameof(ItemValueItem.Display),
            ValueMember = nameof(ItemValueItem.Value),
            ValueType = typeof(string)
        };
        foreach (var item in _items
                     .Where(item => item.ItemId > 0)
                     .DistinctBy(item => item.ItemId)
                     .OrderBy(item => item.Index)
                     .ThenBy(item => item.ItemId))
        {
            combo.Items.Add(new ItemValueItem(
                item.ItemId.ToString(CultureInfo.InvariantCulture),
                item.DisplayName,
                item.ItemId,
                item.Index));
        }

        var value = preserveRaw ? rawValue?.Trim() ?? string.Empty : string.Empty;
        if (value.Length == 0 && combo.Items.Count > 0)
        {
            value = ((ItemValueItem)combo.Items[0]!).Value;
        }

        if (value.Length > 0
            && !combo.Items.Cast<ItemValueItem>().Any(item =>
                string.Equals(item.Value, value, StringComparison.Ordinal)))
        {
            var parsed = long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var itemId)
                ? itemId
                : 0;
            combo.Items.Insert(0, new ItemValueItem(
                value,
                $"itemId {value}（不存在）",
                parsed,
                Missing: true));
        }

        combo.Value = value;
        row.Cells[ValueColumn] = combo;
    }

    private string? GetMissingSpellMessage(DataGridViewRow row)
    {
        var field = SelectedField(row)?.Name;
        if (!SpellIdConditionFields.Contains(field)
            || ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString()))
        {
            return null;
        }

        var value = row.Cells[ValueColumn].Value?.ToString()?.Trim() ?? string.Empty;
        if (ConditionOperand.TryReference(value, out _)) return null;
        if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var spellId)
            || spellId <= 0
            || !_spells.Any(spell => spell.SpellId == spellId))
        {
            return $"{field}不存在 spellId 为 {value} 的法术";
        }

        return null;
    }

    private string? GetMissingItemMessage(DataGridViewRow row)
    {
        var field = SelectedField(row)?.Name;
        if (!ItemIdConditionFields.Contains(field))
        {
            return null;
        }

        var value = row.Cells[ValueColumn].Value?.ToString()?.Trim() ?? string.Empty;
        if (ConditionOperand.TryReference(value, out _)) return null;
        if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var itemId)
            || itemId <= 0
            || !_items.Any(item => item.ItemId == itemId))
        {
            return $"{field}不存在 itemId 为 {value} 的物品";
        }

        return null;
    }

    private List<ConditionTerm> CollectTerms()
    {
        var terms = new List<ConditionTerm>();
        for (var i = 0; i < _conditionsGrid.Rows.Count; i++)
        {
            var row = _conditionsGrid.Rows[i];
            var fieldItem = SelectedField(row);
            if (IsRuleSettingField(fieldItem))
            {
                continue;
            }

            var field = fieldItem?.Name.Trim() ?? string.Empty;
            var op = row.Cells[OperatorColumn].Value?.ToString() ?? "==";
            var value = ReadRowValue(row);
            if (field.Length == 0 || value.Length == 0)
            {
                continue;
            }

            terms.Add(new ConditionTerm(
                OrWithPrevious: i > 0 && row.Cells[ConnectorColumn].Value?.ToString() == "或",
                field,
                op,
                value,
                NamedArray: ConditionExpression.IsInOperator(op)
                    && _numberArrayNames.Contains(value, StringComparer.Ordinal)));
        }

        return terms;
    }

    private static string ReadRowValue(DataGridViewRow row)
    {
        var cell = row.Cells[ValueColumn];
        var value = cell.Value?.ToString() ?? string.Empty;
        if (cell is FieldReferenceValueCell or ConstantOperandCell) return value.Trim();
        if (SelectedField(row)?.Name == BuiltinConditionFields.SoundRecognition)
            return "\"" + value.Trim().Trim('"', '\'') + "\"";
        return cell is DataGridViewComboBoxCell && SelectedField(row) is { IsCustom: false, Type: ConditionFieldType.Bool }
            ? value is "不成立" or "否 (false)" ? "0" : "1"
            : ConditionExpression.IsInOperator(row.Cells[OperatorColumn].Value?.ToString())
                ? ConditionExpression.NormalizeInValue(value)
                : value.Trim();
    }

    private static FieldItem? SelectedField(DataGridViewRow row)
    {
        var cell = row.Cells[FieldColumn];
        if (cell is ReferenceValueCell)
            return new FieldItem(cell.Value?.ToString()?.Trim() ?? "", "原始表达式", ConditionFieldType.Number,
                ConditionFieldCategory.Custom, null, IsCustom: true);
        if (cell is ConstantOperandCell)
            return new FieldItem(cell.Value?.ToString()?.Trim() ?? "", "常数", ConditionFieldType.Number,
                ConditionFieldCategory.Custom, null, IsCustom: false);
        if (cell.Value is FieldItem selected)
        {
            return selected;
        }

        // 新表格统一保存字段名；同时兼容已创建单元格或 WinForms 回写的显示文字。
        var text = cell.Value?.ToString()?.Trim();

        if (string.IsNullOrWhiteSpace(text) || cell is not DataGridViewComboBoxCell combo)
        {
            return null;
        }

        return combo.Items
            .OfType<FieldItem>()
            .FirstOrDefault(item =>
                string.Equals(item.Name, text, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Display, text, StringComparison.Ordinal));
    }

    private static ConditionFieldCategory SelectedCategory(DataGridViewRow row)
    {
        var display = row.Cells[TypeColumn].Value?.ToString();
        return CategoryItems.FirstOrDefault(item =>
            string.Equals(item.Display, display, StringComparison.Ordinal))?.Category
            ?? ConditionFieldCategory.State;
    }

    private static string NormalizeClassification(string? value)
        => string.IsNullOrWhiteSpace(value) ? Unclassified : value.Trim();

    private static string GetClassificationDisplayName(
        ConditionFieldCategory category,
        string classification)
        => category == ConditionFieldCategory.State
            ? ClassStateCatalog.GetCategoryDisplayName(classification)
            : classification;

    private static string GetClassificationStorageName(
        ConditionFieldCategory category,
        string? displayName)
    {
        var normalized = NormalizeClassification(displayName);
        return category == ConditionFieldCategory.State
            ? ClassStateCatalog.GetStorageCategoryFromDisplay(normalized)
            : normalized;
    }

    private void UpdatePreview()
    {
        _ = TryReadDelay(out var delayMs, showWarning: false);
        _ = TryReadLogicDelay(out var logicDelayMs, showWarning: false);
        _ = TryReadContinueLogic(out var continueLogic, showWarning: false);
        _ = TryReadHitDelay(out var hitDelayMs, showWarning: false);
        _ = TryReadMatchDelay(out var matchDelayMs, showWarning: false);
        var full = ComposePreview(CurrentConditionText(), delayMs, logicDelayMs, continueLogic, matchDelayMs, hitDelayMs);
        _previewLabel.Text = full.Length == 0 ? "预览: (无条件, 始终命中)" : $"预览: {full}";
        // 单行预览会被省略号截断, 悬停看完整表达式。
        _previewToolTip.SetToolTip(_previewLabel, full.Length == 0 ? string.Empty : full);
    }

    // 把条件表达式与规则设置合成为可读文本。
    private string ComposePreview(string mainText, int? delayMs, int? logicDelayMs, bool? continueLogic, int? matchDelayMs, int? hitDelayMs)
    {
        var conditionText = mainText;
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

    private bool TryReadDelay(out int? delayMs, bool showWarning = true)
    {
        return TryReadRuleSettingDelay(
            BuiltinConditionFields.Delay,
            "延迟",
            out delayMs,
            showWarning);
    }

    private bool TryReadLogicDelay(out int? delayMs, bool showWarning = true)
    {
        return TryReadRuleSettingDelay(
            BuiltinConditionFields.LogicDelay,
            "逻辑延迟",
            out delayMs,
            showWarning);
    }

    private bool TryReadHitDelay(out int? delayMs, bool showWarning = true)
        => TryReadRuleSettingDelay(BuiltinConditionFields.HitDelay, "延迟命中", out delayMs, showWarning);

    private bool TryReadMatchDelay(out int? delayMs, bool showWarning = true)
        => TryReadRuleSettingDelay(BuiltinConditionFields.MatchDelay, "持续命中", out delayMs, showWarning);

    private bool TryReadContinueLogic(out bool? continueLogic, bool showWarning = true)
    {
        continueLogic = null;
        var rows = _conditionsGrid.Rows
            .Cast<DataGridViewRow>()
            .Where(row => IsRuleSettingField(SelectedField(row), BuiltinConditionFields.ContinueLogic))
            .ToList();
        if (rows.Count > 1)
        {
            if (showWarning)
            {
                UiContentDialog.Show(
                    $"每条规则只能设置一个“继续逻辑”。请删除多余的 {AppInfo.AppName} 继续逻辑行。",
                    AppInfo.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            return false;
        }

        if (rows.Count == 0)
        {
            return true;
        }

        continueLogic = IsFalseText(ReadRowValue(rows[0])) ? null : true;
        return true;
    }

    private bool TryReadRuleSettingDelay(
        string fieldName,
        string displayName,
        out int? delayMs,
        bool showWarning)
    {
        delayMs = null;
        var delayRows = _conditionsGrid.Rows
            .Cast<DataGridViewRow>()
            .Where(row => IsRuleSettingField(SelectedField(row), fieldName))
            .ToList();
        if (delayRows.Count > 1)
        {
            if (showWarning)
            {
                UiContentDialog.Show(
                    $"每条规则只能设置一个“{displayName}”。请删除多余的 {AppInfo.AppName} {displayName}行。",
                    AppInfo.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            return false;
        }

        if (delayRows.Count == 0)
        {
            return true;
        }

        var value = ReadRowValue(delayRows[0]);
        if (!TryParseDelayText(value, out var parsed))
        {
            if (showWarning)
            {
                UiContentDialog.Show(
                    $"{displayName}必须是 0 到 2147483647 之间的整数，单位为 ms。",
                    AppInfo.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            return false;
        }

        delayMs = parsed > 0 ? parsed : null;
        return true;
    }

    private static bool IsRuleSettingField(FieldItem? field)
    {
        return field?.Category == ConditionFieldCategory.Builtin
            && BuiltinConditionFields.IsRuleSetting(field.Name);
    }

    private static bool IsRuleSettingField(FieldItem? field, string fieldName)
    {
        return field is not null
            && field.Category == ConditionFieldCategory.Builtin
            && string.Equals(field.Name, fieldName, StringComparison.Ordinal);
    }

    private static bool TryParseDelayText(string? text, out int value)
    {
        return int.TryParse(
            text?.Trim(),
            NumberStyles.Integer | NumberStyles.AllowThousands,
            CultureInfo.InvariantCulture,
            out value)
            && value >= 0;
    }

    private static bool IsFalseText(string? value)
    {
        return value?.Trim().ToLowerInvariant() is "false" or "no" or "否" or "0";
    }

    private static bool TryParseIntegerText(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (!decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            || parsed != decimal.Truncate(parsed)
            || parsed < -1000000
            || parsed > 1000000)
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private sealed record CategoryItem(string Display, ConditionFieldCategory Category)
    {
        public override string ToString() => Display;
    }

    private sealed record FieldItem(
        string Name,
        string Display,
        ConditionFieldType Type,
        ConditionFieldCategory Category,
        string? Classification,
        bool IsCustom,
        long? ItemId = null)
    {
        public override string ToString() => Display;
    }

    private sealed record SpellValueItem(
        string Value,
        string Display,
        long SpellId,
        int? Index = null,
        bool Missing = false)
    {
        public override string ToString() => Display;
    }

    private sealed record ItemValueItem(
        string Value,
        string Display,
        long ItemId,
        int? Index = null,
        bool Missing = false)
    {
        public override string ToString() => Display;
    }

    private sealed class BossValueCell : DataGridViewTextBoxCell;
    private sealed class InstanceValueCell : DataGridViewTextBoxCell;

    // 值列: 可手填数字, 也可从动态数值字段中选一个作为引用。
    private class ReferenceValueCell : DataGridViewTextBoxCell;
    private sealed class RawOperandCell : ReferenceValueCell;
}
