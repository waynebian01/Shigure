using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Core;

public sealed partial class ModuleEditorControl : UserControl
{
    private VersionedSpellIconCatalog Catalog => SpellIconCatalog.ForVersion(_resolveProfile().Version);
    private const string ModuleWebsiteUrl = "https://www.shigure.club";
    // 使用独立列名避开旧版“注释”文字列缓存的较大宽度；新图标列从紧凑宽度重新开始缓存。
    private const string RuleCommentColumnName = "RuleComment";

    private ModuleStore _moduleStore;
    private readonly Func<Task> _runtimeRestartRequested;
    private readonly Func<ModuleDefinition, string?> _captureDependencies;
    private readonly Func<Task> _modulesReloadRequested;
    private readonly Func<GameProfile> _resolveProfile;
    private ConditionFieldCatalog _fieldCatalog;
    private KeymapCatalog _keymapCatalog;
    private readonly ModuleListBox _moduleList = new();
    private readonly TextBox _moduleSearchBox = new UiThemedTextBox();
    private readonly UiStatusPill _moduleCountPill = new() { AutoSize = true, ShowDot = false };
    private readonly TextBox _nameBox = new UiThemedTextBox();
    private readonly TextBox _authorBox = new UiThemedTextBox();
    private readonly TextBox _recommendedTalentBox = new UiThemedTextBox();
    private readonly UiDropDown _classBox = new();
    private readonly UiDropDown _specBox = new();
    private readonly UiDropDown _partyTypeBox = new();
    private readonly UiDropDown _heroTalentBox = new();
    private TableLayoutPanel? _matchRow;
    private Label? _specLabel;
    private Label? _heroTalentLabel;
    private readonly DataGridView _rulesGrid = new UiThemedDataGridView();
    private readonly DataGridView _adjustmentsGrid = new UiThemedDataGridView();
    private readonly DataGridView _formulaAdjustmentsGrid = new UiThemedDataGridView();
    private readonly DataGridViewComboBoxColumn _spellColumn = new();
    private readonly DataGridViewComboBoxColumn _unitColumn = new();
    private readonly DataGridViewComboBoxColumn _macroConditionColumn = new();
    private ToolStripDropDown? _rulesComboDropDown;
    private ToolStripDropDown? _adjustmentComboDropDown;
    private readonly ListView _unitsList = new UiThemedListView();
    private readonly ListView _numberArraysList = new UiThemedListView();
    private readonly Label _pathLabel = new();
    private readonly Label _unitsEmptyHint = new();
    private readonly Label _editorEmptyHint = new();
    private readonly ToolTip _pathToolTip = new();
    private Button _saveButton = null!;
    private Button _saveAllButton = null!;
    private Button _deleteButton = null!;
    private Button _addButton = null!;
    private Button _reloadButton = null!;
    private Button _ruleViewButton = null!;
    private bool _relaxedRuleView;
    private bool _suppressNextRulesCellClick;
    private bool _relaxedCommentSyncing;
    private bool _relaxedCommentSyncQueued;
    private readonly List<TextBox> _relaxedCommentBoxes = new();
    private readonly ToolTip _rulesGridToolTip = new()
    {
        InitialDelay = 300,
        ReshowDelay = 100,
        AutoPopDelay = 4000,
        ShowAlways = true
    };
    private readonly ClassIconStrip _classFilterStrip = new();
    private int _classFilterItemCount;
    private Action? _syncTopArea;
    private System.Windows.Forms.Timer? _topAreaResizeTimer;
    private List<ModuleDefinition> _allModules = new();
    private List<ModuleDefinition> _modules = new();
    private int? _filterClassId;
    private readonly ModuleEditorSession _editing = new();
    // 当前编辑中模块的动态单位/数量字段(含未保存的新增), 供目标下拉与条件字段使用。
    private readonly List<ModuleUnit> _units = new();
    private readonly List<ModuleCountField> _counts = new();
    private readonly List<ModuleEnemyCountField> _enemyCounts = new();
    private readonly List<ModuleAverageHealthField> _averageHealthFields = new();
    private readonly List<ModuleValueAdjustment> _valueAdjustments = new();
    private readonly List<ModuleNumberArray> _numberArrays = new();
    private readonly Dictionary<string, List<long>> _currentClassSpellIdsByName =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<long>> _currentSpecItemIdsByName =
        new(StringComparer.Ordinal);
    private readonly List<ConditionSpell> _currentClassConditionSpells = new();
    private readonly List<ConditionItem> _currentClassConditionItems = new();
    private HashSet<string>? _availableConditionFields;
    private HashSet<string>? _availableGroupConditionFields;
    private Dictionary<string, string>? _conditionFieldDisplayNames;
    private bool _hasTraitRanks;
    // 载入时程序化写入"类型"单元格会触发 CellValueChanged; 置真以跳过"按类型清空字段"的联动。
    private bool _suppressAdjustmentTypeChange;
    // 重建匹配选项时先恢复完整选择，再统一刷新依赖字段，避免职业联动清空专精和英雄天赋。
    private bool _suppressMatchSelectionChanged;
    private bool _moduleCommandInProgress;
    // 规则行拖拽重排: 拖动起始行, 以及拖动中的插入指示位置(显示一条强调线)。
    private int _dragSourceRow = -1;
    private int _dragIndicatorRow = -1;
    private static readonly PartyTypeOption[] PartyTypeOptions =
    [
        new("任意 (*)", null),
        new("单人 (0)", "0"),
        new("团队 (1-40)", "1-40"),
        new("队伍 (46)", "46")
    ];
    // 数值调整"类型"下拉: 决定"字段"可选项的过滤类别, 顺序与界面一致。
    private static readonly (string Text, ConditionFieldCategory Category)[] AdjustmentTypeOptions =
    [
        ("状态", ConditionFieldCategory.State),
        ("技能", ConditionFieldCategory.Spell),
        ("光环", ConditionFieldCategory.Aura),
        ("动态队友", ConditionFieldCategory.DynamicTeammate)
    ];

    internal ModuleEditorControl(
        ModuleStore moduleStore,
        Func<Task> runtimeRestartRequested,
        Func<ModuleDefinition, string?> captureDependencies,
        Func<Task> modulesReloadRequested,
        Func<GameProfile> resolveProfile)
    {
        _moduleStore = moduleStore;
        _runtimeRestartRequested = runtimeRestartRequested;
        _captureDependencies = captureDependencies;
        _modulesReloadRequested = modulesReloadRequested;
        _resolveProfile = resolveProfile;
        _fieldCatalog = ConditionFieldCatalog.Load(resolveProfile().RuntimeDirectory, resolveProfile().AddonRoot);
        _keymapCatalog = KeymapCatalog.Load(resolveProfile().RuntimeDirectory, resolveProfile().AddonRoot);
        InitializeComponent();
        SpellIconCatalog.CatalogChanged += OnSpellIconCatalogChanged;
        LoadModules(reloadStore: false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseRulesComboDropDown();
            CloseAdjustmentComboDropDown();
            SpellIconCatalog.CatalogChanged -= OnSpellIconCatalogChanged;
            _pathToolTip.Dispose();
            _rulesGridToolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    public void ReloadCatalogs()
    {
        var wasDirty = HasUnsavedChanges;
        _fieldCatalog = ConditionFieldCatalog.Load(_resolveProfile().RuntimeDirectory, _resolveProfile().AddonRoot);
        _keymapCatalog = KeymapCatalog.Load(_resolveProfile().RuntimeDirectory, _resolveProfile().AddonRoot);
        _suppressMatchSelectionChanged = true;
        try
        {
            UpdateMatchRowProfile();
            var selectedClassId = ReadMatchCombo(_classBox);
            var selectedSpecId = ReadMatchCombo(_specBox);
            var selectedHeroTalent = ReadMatchCombo(_heroTalentBox);
            ResetClassOptions(_classBox);
            SelectClass(selectedClassId);
            SelectSpec(selectedSpecId);
            SelectHeroTalent(selectedHeroTalent);
        }
        finally
        {
            _suppressMatchSelectionChanged = false;
        }
        var filterItems = new List<(int? ClassId, string Tooltip)> { (null, "全部") };
        filterItems.AddRange(GetAvailableClasses().Select(item => ((int?)item.Id, item.Name)));
        _classFilterItemCount = filterItems.Count;
        if (!filterItems.Any(item => item.ClassId == _filterClassId))
        {
            _filterClassId = null;
            ApplyModuleClassFilter(preserveSelection: true);
        }
        _classFilterStrip.SetItems(filterItems);
        _classFilterStrip.SelectClassId(_filterClassId);
        _syncTopArea?.Invoke();
        ReloadCurrentClassSpellIds();
        // “更新配置”可能刚重建了 keymap；立即刷新当前规则的技能/目标/宏条件下拉，
        // 避免必须切换职业或重启应用后才能看到新解析出的宏条件。
        RefreshKeymapColumns();
        RefreshAdjustmentFieldColumn();
        RefreshRuleSpellIcons();
        _rulesGrid.Invalidate();
        if (!wasDirty && _editing.Module is not null)
            _editing.Baseline = CaptureEditorFingerprint();
    }

    internal bool HasUnsavedChanges => _editing.Module is not null && _editing.HasChanges(CaptureEditorFingerprint());
    internal event Action<string, UiToastKind>? ToastRequested;

    internal void UseModuleStore(ModuleStore store)
    {
        if (ReferenceEquals(_moduleStore, store)) return;
        _moduleStore = store;
        ClearEditor();
        ReloadCatalogs();
        LoadModules(reloadStore: false);
    }

    private string CaptureEditorFingerprint()
    {
        static object[] GridRows(DataGridView grid) => grid.Rows.Cast<DataGridViewRow>()
            .Where(row => !row.IsNewRow)
            .Select(row => (object)new
            {
                Cells = row.Cells.Cast<DataGridViewCell>()
                    .Select(cell => ReferenceEquals(grid.CurrentCell, cell) && grid.IsCurrentCellInEditMode
                        ? cell.EditedFormattedValue?.ToString()
                        : cell.Value?.ToString()).ToArray(),
                Metadata = row.Tag is RuleRowMetadata metadata
                    ? (object)new
                    {
                        metadata.DelayMs,
                        metadata.LogicDelayMs,
                        metadata.HitDelayMs,
                        metadata.MatchDelayMs,
                        metadata.ContinueLogic
                    }
                    : row.Tag
            }).ToArray();

        return System.Text.Json.JsonSerializer.Serialize(new
        {
            Name = _nameBox.Text,
            Author = _authorBox.Text,
            RecommendedTalent = _recommendedTalentBox.Text,
            Class = _classBox.SelectedIndex,
            Spec = _specBox.SelectedIndex,
            Party = _partyTypeBox.SelectedIndex,
            Hero = _heroTalentBox.SelectedIndex,
            Units = _units,
            Counts = _counts,
            EnemyCounts = _enemyCounts,
            AverageHealthFields = _averageHealthFields,
            ValueAdjustments = _valueAdjustments,
            NumberArrays = _numberArrays,
            Apls = AplFingerprint(),
            Adjustments = GridRows(_adjustmentsGrid),
            PostAdjustments = GridRows(_postAdjustmentsGrid),
            CustomConditions = GridRows(_customConditionsGrid),
            FormulaAdjustments = GridRows(_formulaAdjustmentsGrid)
        });
    }

    private const int ModuleTopInset = 8;
    private const int ModuleFooterBarHeight = 64;
    private const int ModuleFooterButtonHeight = 40;

    private void InitializeComponent()
    {
        Dock = DockStyle.Fill;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateUiFont(9F);

        var filterItems = new List<(int? ClassId, string Tooltip)> { (null, "全部") };
        filterItems.AddRange(GetAvailableClasses().Select(item => ((int?)item.Id, item.Name)));
        _classFilterItemCount = filterItems.Count;
        _classFilterStrip.SetItems(filterItems);
        _classFilterStrip.SelectClassId(null);
        _classFilterStrip.SelectionChanged += (_, _) =>
        {
            _filterClassId = _classFilterStrip.SelectedClassId;
            ApplyModuleClassFilter(preserveSelection: true);
        };

        var iconStack = UiTheme.CreateIconStripStack(_classFilterStrip);
        iconStack.Dock = DockStyle.None;
        iconStack.Margin = Padding.Empty;
        var iconViewport = new UiThemedPanel
        {
            AutoScroll = true,
            Margin = Padding.Empty
        };
        iconViewport.Controls.Add(iconStack);
        var iconCard = UiTheme.CreateIconStripCard(iconViewport);
        var identityCard = BuildNameRow();
        identityCard.Dock = DockStyle.None;
        var topArea = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            // 子控件的位置由 SyncTopArea 按可用宽度计算。
        };
        topArea.Controls.Add(iconCard);
        topArea.Controls.Add(identityCard);
        identityCard.BringToFront();
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 2,
            RowCount = 2,
            Margin = new Padding(0)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ModuleSidebarWidth));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, ModuleFooterBarHeight));
        body.Controls.Add(BuildSidebar(), 0, 0);
        body.Controls.Add(BuildEditor(), 1, 0);
        var footer = BuildActionRow();
        body.Controls.Add(footer, 0, 1);
        body.SetColumnSpan(footer, 2);
        body.Resize += (_, _) =>
        {
            var desired = body.ClientSize.Width < UiTheme.Scale(this, 1000)
                ? 220
                : UiTheme.ModuleSidebarWidth;
            if (body.ColumnStyles[0].Width != desired)
            {
                body.ColumnStyles[0].Width = desired;
            }
        };

        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute,
            ModuleTopInset + ClassIconStrip.StripHeight + UiTheme.IconStripCardPadding * 2 + UiTheme.PageGap));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(topArea, 0, 0);
        page.Controls.Add(body, 0, 1);

        Controls.Add(UiTheme.CreateFixedWidthPageHost(page, UiTheme.EditorPageWidth, throttleResize: true));

        void SyncTopArea()
        {
            if (topArea.IsDisposed || !topArea.IsHandleCreated)
            {
                return;
            }

            var stripHeight = _classFilterStrip.ScaledHeight;
            var identityHeight = Math.Max(stripHeight, UiTheme.Scale(this, 48));
            var gap = UiTheme.Scale(this, UiTheme.PageGap);
            var topInset = UiTheme.Scale(this, ModuleTopInset);
            var iconWidthLogical = ClassIconStrip.StripPadding * 2
                + _classFilterItemCount * ClassIconStrip.CellSize
                + Math.Max(0, _classFilterItemCount - 1) * ClassIconStrip.CellGap;
            var iconWidth = UiTheme.Scale(this, iconWidthLogical);
            var preferredIdentity = UiTheme.Scale(this, UiTheme.ModuleIdentityCardWidth);
            var minimumIdentity = UiTheme.Scale(this, UiTheme.ModuleIdentityCardMinWidth);
            var availableWidth = topArea.ClientSize.Width;
            if (availableWidth <= 0)
            {
                return;
            }

            var preferredIconCardWidth = iconWidth + iconCard.Padding.Horizontal;
            // 先收窄名称/作者卡，再让职业图标卡在自身内部滚动；两张卡始终同排。
            var identityWidth = Math.Clamp(
                availableWidth - preferredIconCardWidth - gap,
                Math.Min(minimumIdentity, Math.Max(0, availableWidth - gap)),
                preferredIdentity);
            var iconCardWidth = Math.Max(0,
                Math.Min(preferredIconCardWidth, availableWidth - identityWidth - gap));
            var needsScroll = iconWidth > Math.Max(0, iconCardWidth - iconCard.Padding.Horizontal);
            var cardHeight = Math.Max(identityHeight,
                stripHeight + iconCard.Padding.Vertical
                    + (needsScroll ? SystemInformation.HorizontalScrollBarHeight : 0));
            var topHeight = topInset + cardHeight + gap;
            if (Math.Abs(page.RowStyles[0].Height - topHeight) > 0.5f)
            {
                page.RowStyles[0].Height = topHeight;
            }

            var identityLeft = availableWidth - identityWidth;
            var iconCardBounds = new Rectangle(0, topInset, iconCardWidth, cardHeight);
            var iconBounds = new Rectangle(0, 0, iconWidth, stripHeight);
            var identityBounds = new Rectangle(identityLeft, topInset, identityWidth, cardHeight);

            if (iconCard.Bounds == iconCardBounds
                && iconStack.Bounds == iconBounds
                && identityCard.Bounds == identityBounds)
            {
                return;
            }

            topArea.SuspendLayout();
            try
            {
                if (iconCard.Bounds != iconCardBounds)
                {
                    iconCard.Bounds = iconCardBounds;
                }

                if (iconStack.Bounds != iconBounds)
                {
                    iconStack.Bounds = iconBounds;
                }

                if (identityCard.Bounds != identityBounds)
                {
                    identityCard.Bounds = identityBounds;
                }

                if (iconStack.RowStyles.Count >= 1
                    && Math.Abs(iconStack.RowStyles[0].Height - stripHeight) > 0.5f)
                {
                    iconStack.RowStyles[0] = new RowStyle(SizeType.Absolute, stripHeight);
                }

                identityCard.BringToFront();
            }
            finally
            {
                topArea.ResumeLayout(false);
            }
        }

        _syncTopArea = SyncTopArea;
        _topAreaResizeTimer = new System.Windows.Forms.Timer
        {
            Interval = UiTheme.LayoutResizeDebounceMs
        };
        _topAreaResizeTimer.Tick += (_, _) =>
        {
            _topAreaResizeTimer.Stop();
            SyncTopArea();
        };

        topArea.Resize += (_, _) =>
        {
            _topAreaResizeTimer.Stop();
            _topAreaResizeTimer.Start();
        };
        HandleCreated += (_, _) => BeginInvoke(SyncTopArea);
        _classFilterStrip.HandleCreated += (_, _) => SyncTopArea();
        Disposed += (_, _) =>
        {
            _topAreaResizeTimer?.Stop();
            _topAreaResizeTimer?.Dispose();
            _topAreaResizeTimer = null;
        };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S))
        {
            if (_saveButton.Enabled)
            {
                _saveButton.PerformClick();
            }

            return true;
        }

        if (keyData == Keys.F5)
        {
            if (_reloadButton.Enabled)
            {
                _reloadButton.PerformClick();
            }

            return true;
        }

        if (keyData == (Keys.Control | Keys.N))
        {
            if (_addButton.Enabled)
            {
                _addButton.PerformClick();
            }

            return true;
        }

        if (_rulesGrid.ContainsFocus && TryHandleRulesGridShortcut(keyData))
        {
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool TryHandleRulesGridShortcut(Keys keyData)
    {
        var rowIndex = _rulesGrid.CurrentCell?.RowIndex ?? -1;
        if (keyData == (Keys.Control | Keys.D))
        {
            CopyRule(rowIndex);
            return true;
        }

        if (keyData == (Keys.Alt | Keys.Up))
        {
            MoveRule(rowIndex, -1);
            return true;
        }

        if (keyData == (Keys.Alt | Keys.Down))
        {
            MoveRule(rowIndex, 1);
            return true;
        }

        return false;
    }

    private Control BuildSidebar()
    {
        var sidebar = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Padding = new Padding(12),
            Margin = new Padding(0, 0, UiTheme.PageGap, UiTheme.PageGap),
            ColumnCount = 1,
            RowCount = 2
        };
        sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var searchHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        searchHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _moduleSearchBox.PlaceholderText = "搜索模块名称或作者…";
        _moduleSearchBox.TextChanged += (_, _) => ApplyModuleClassFilter(preserveSelection: true);
        var searchField = new UiRoundedTextField(_moduleSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 8, 0)
        };
        _moduleCountPill.Anchor = AnchorStyles.Right;
        _moduleCountPill.Font = UiTheme.CreateMonoFont(8.25F, FontStyle.Bold);
        _moduleCountPill.UpdateState("0", StatusPillTone.Neutral, showDot: false);
        searchHeader.Controls.Add(searchField, 0, 0);
        searchHeader.Controls.Add(_moduleCountPill, 1, 0);
        sidebar.Controls.Add(searchHeader, 0, 0);

        _moduleList.Dock = DockStyle.Fill;
        UiTheme.StyleListBox(
            _moduleList,
            Font,
            index => index >= 0 && index < _modules.Count
                ? (_modules[index].Match.ClassId, _modules[index].Match.SpecId)
                : (null, null),
            itemForeColorSelector: index => index >= 0
                                               && index < _modules.Count
                                               && _moduleStore.HasImportIssue(_modules[index].Id)
                ? UiTheme.Danger
                : null);
        _moduleList.BackColor = UiTheme.SurfaceRaised;
        _moduleList.SelectedIndexChanged += (_, _) => SelectModule(_moduleList.SelectedIndex);
        var hoveredModuleIndex = -1;
        _moduleList.MouseMove += (_, e) =>
        {
            var index = _moduleList.IndexFromPoint(e.Location);
            if (index == hoveredModuleIndex)
            {
                return;
            }

            hoveredModuleIndex = index;
            _pathToolTip.SetToolTip(
                _moduleList,
                index >= 0 && index < _moduleList.Items.Count
                    ? _moduleList.Items[index]?.ToString()
                    : null);
        };
        _moduleList.MouseLeave += (_, _) => hoveredModuleIndex = -1;
        sidebar.Controls.Add(_moduleList, 0, 1);
        return sidebar;
    }

    private Control BuildSidebarFooter(Color backgroundColor)
    {
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = backgroundColor,
            Padding = Padding.Empty,
            Margin = new Padding(0, 0, 8, 0),
            ColumnCount = 3,
            RowCount = 1
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _reloadButton = UiTheme.CreateButton("刷新", UiTheme.ButtonKind.Secondary);
        StyleModuleFooterButton(_reloadButton);
        _reloadButton.Dock = DockStyle.Fill;
        _reloadButton.Click += async (_, _) =>
        {
            await RunModuleCommandAsync(_modulesReloadRequested);
            ToastRequested?.Invoke("模块列表已刷新", UiToastKind.Info);
        };
        _pathToolTip.SetToolTip(_reloadButton, "重新加载模块列表 (F5)");

        var getModulesButton = UiTheme.CreateExternalYellowButton("获取模块");
        StyleModuleFooterButton(getModulesButton);
        getModulesButton.Dock = DockStyle.Fill;
        getModulesButton.Click += (_, _) => OpenModuleWebsite();

        footer.Controls.Add(_reloadButton, 0, 0);
        footer.Controls.Add(getModulesButton, 2, 0);
        return footer;
    }

    private static void OpenModuleWebsite()
    {
        try
        {
            Process.Start(new ProcessStartInfo(ModuleWebsiteUrl)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            UiContentDialog.Show(
                $"无法打开模块网站: {ex.Message}",
                AppInfo.AppName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private Control BuildEditor()
    {
        var editor = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Padding = new Padding(0),
            Margin = new Padding(0, 0, 0, UiTheme.PageGap),
            ColumnCount = 1,
            RowCount = 2
        };
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 120));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        editor.Controls.Add(BuildMatchRow(), 0, 0);
        editor.Controls.Add(BuildEditorTabs(), 0, 1);
        return editor;
    }

    private Control BuildEditorTabs()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, UiTheme.PageGap, 0, 0),
            Padding = new Padding(0),
            BackColor = UiTheme.Surface,
            ColumnCount = 1,
            RowCount = 2
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.TabBarHeight));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 7,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(0)
        };
        tabBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (var i = 0; i < 7; i++)
        {
            tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 7));
        }

        var contentCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            FillColor = UiTheme.Surface,
            ColumnCount = 1,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        contentCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        contentCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };
        contentCard.Controls.Add(contentHost, 0, 0);

        var pages = new[]
        {
            BuildRulesPanel(),
            CreateEditorCardPage("列表", BuildNumberArraysPanel()),
            BuildAdjustmentsPanel(),
            BuildUnitsPanel(),
            CreateEditorCardPage("公式", BuildFormulaAdjustmentsGrid()),
            CreateEditorCardPage("自定义", BuildCustomConditionsGrid()),
            CreateEditorCardPage("最终调整", BuildAdjustmentsGrid(postAdjustment: true)),
        };
        foreach (var page in pages)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            contentHost.Controls.Add(page);
        }

        _editorEmptyHint.Text = "请在左侧选择模块, 或点击「新建」创建";
        _editorEmptyHint.Dock = DockStyle.Fill;
        _editorEmptyHint.TextAlign = ContentAlignment.MiddleCenter;
        _editorEmptyHint.ForeColor = UiTheme.Muted;
        _editorEmptyHint.BackColor = UiTheme.Surface;
        _editorEmptyHint.Visible = false;
        contentHost.Controls.Add(_editorEmptyHint);
        _editorEmptyHint.BringToFront();

        var tabs = new UiPillTab[7];
        var selectedIndex = -1;

        void SelectTab(int index)
        {
            if (selectedIndex == index)
            {
                return;
            }

            selectedIndex = index;
            for (var i = 0; i < tabs.Length; i++)
            {
                var selected = i == index;
                tabs[i].Selected = selected;
                pages[i].Visible = selected;
                if (selected)
                {
                    pages[i].BringToFront();
                }
            }
        }

        var titles = new[] { "逻辑", "列表", "初次调整", "动态数值", "公式", "自定义", "最终调整" };
        for (var i = 0; i < titles.Length; i++)
        {
            var index = i;
            var tab = new UiPillTab(titles[i]);
            tab.Click += (_, _) => SelectTab(index);
            tabs[i] = tab;
            tabBar.Controls.Add(tab, i, 0);
        }

        root.Controls.Add(tabBar, 0, 0);
        root.Controls.Add(contentCard, 0, 1);
        SelectTab(0);
        return root;
    }

    private Control CreateEditorCardPage(string title, Control body)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 1,
            RowCount = 1,
            Padding = Padding.Empty,
            Margin = new Padding(0)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.Controls.Add(CreateEditorSectionCard(title, body), 0, 0);
        return panel;
    }

    private Control CreateEditorSectionCard(string title, Control body)
    {
        var card = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            FillColor = UiTheme.SurfaceRaised,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding, 10, UiTheme.CardPadding, UiTheme.CardPadding),
            Margin = new Padding(0)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.Controls.Add(UiTheme.CreateSectionTitle(Font, title), 0, 0);
        body.Margin = new Padding(0, 4, 0, 0);
        card.Controls.Add(body, 0, 1);
        return card;
    }

    private Control BuildRulesPanel()
    {
        var page = CreateEditorCardPage("逻辑规则", BuildAplRulesPanel());
        _rulesGrid.ScrollBars = ScrollBars.Both;
        return page;
    }

    private Control BuildNameRow()
    {
        var row = new UiCardPanel
        {
            BackColor = UiTheme.Surface,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding, 4, UiTheme.CardPadding, 4),
            Margin = Padding.Empty
        };
        // 卡片外壳贴合内容：标签 + 等宽输入，无弹性留白列；靠右由顶栏定位负责。
        row.ColumnStyles.Clear();
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Clear();
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        row.Controls.Add(CreateLabel("名称"), 0, 0);
        _nameBox.PlaceholderText = "输入模块名称";
        var nameField = new UiRoundedTextField(_nameBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 0, 3)
        };
        row.Controls.Add(nameField, 1, 0);

        row.Controls.Add(CreateLabel("作者"), 0, 1);
        _authorBox.PlaceholderText = "可选作者署名";
        var authorField = new UiRoundedTextField(_authorBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 0, 3)
        };
        row.Controls.Add(authorField, 1, 1);

        return row;
    }

    private Control BuildMatchRow()
    {
        var matchLabels = new[] { "职业:", "专精:", "英雄天赋:", "队伍类型:" };
        var matchBoxes = new[] { _classBox, _specBox, _heroTalentBox, _partyTypeBox };
        // 职业贴左、队伍类型贴右；组间等宽弹性间隙，四下拉等宽。
        var columnCount = matchLabels.Length * 2 + (matchLabels.Length - 1);
        var row = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = columnCount,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0)
        };

        row.ColumnStyles.Clear();
        for (var i = 0; i < matchLabels.Length; i++)
        {
            row.ColumnStyles.Add(new ColumnStyle(
                SizeType.Absolute,
                MeasureLabelColumnWidth(matchLabels[i], Font)));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ModuleMatchFieldWidth));
            if (i < matchLabels.Length - 1)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            }
        }

        row.RowStyles.Clear();
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        // 与匹配行同高，避免 Percent 撑高导致输入框比标签高出一截。
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

        ResetClassOptions(_classBox);
        ResetSpecOptions(_specBox, null);
        ResetHeroTalentOptions(_heroTalentBox, null, null);
        _classBox.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressMatchSelectionChanged) return;
            ResetSpecOptions(_specBox, ReadMatchCombo(_classBox));
            ResetHeroTalentOptions(_heroTalentBox, ReadMatchCombo(_classBox), ReadMatchCombo(_specBox));
            ReloadCurrentClassSpellIds();
            RefreshKeymapColumns();
            RefreshAdjustmentFieldColumn();
            RefreshRuleSpellIcons();
            InvalidateConditionFieldValidation();
            _rulesGrid.Invalidate();
        };
        _specBox.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressMatchSelectionChanged) return;
            ResetHeroTalentOptions(_heroTalentBox, ReadMatchCombo(_classBox), ReadMatchCombo(_specBox));
            ReloadCurrentClassSpellIds();
            RefreshRuleSpellIcons();
            RefreshAdjustmentFieldColumn();
            InvalidateConditionFieldValidation();
            _rulesGrid.Invalidate();
        };

        // 列：标签0 / 框1 / 隙2 / 标签3 / 框4 / …
        for (var i = 0; i < matchLabels.Length; i++)
        {
            var label = AddMatchField(row, matchLabels[i], matchBoxes[i], i * 3);
            if (i == 1) _specLabel = label;
            if (i == 2) _heroTalentLabel = label;
        }
        _matchRow = row;
        UpdateMatchRowProfile();

        var recommendedTalentRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 4, 0, 0),
            Padding = Padding.Empty
        };
        recommendedTalentRow.RowStyles.Clear();
        recommendedTalentRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        recommendedTalentRow.ColumnStyles.Clear();
        recommendedTalentRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        recommendedTalentRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var recommendedTalentLabel = CreateLabel("推荐天赋:");
        recommendedTalentLabel.AutoSize = false;
        recommendedTalentLabel.Dock = DockStyle.Fill;
        recommendedTalentLabel.TextAlign = ContentAlignment.MiddleLeft;
        recommendedTalentLabel.Margin = Padding.Empty;
        recommendedTalentRow.Controls.Add(recommendedTalentLabel, 0, 0);
        _recommendedTalentBox.PlaceholderText = "粘贴推荐天赋代码或说明（仅用于展示）";
        var talentField = new UiRoundedTextField(_recommendedTalentBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 2)
        };
        recommendedTalentRow.Controls.Add(talentField, 1, 0);
        row.Controls.Add(recommendedTalentRow, 0, 1);
        row.SetColumnSpan(recommendedTalentRow, columnCount);

        return row;
    }

    private Control BuildActionRow()
    {
        var row = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 5,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(UiTheme.CardPadding, 12, UiTheme.CardPadding, 12)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 472));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var openFolderButton = UiTheme.CreateButton("打开目录", UiTheme.ButtonKind.Secondary);
        StyleModuleFooterButton(openFolderButton);
        openFolderButton.Dock = DockStyle.Fill;
        openFolderButton.Margin = new Padding(0, 0, 8, 0);
        openFolderButton.Click += (_, _) => OpenModuleFolder();
        _pathToolTip.SetToolTip(
            openFolderButton,
            "在资源管理器中打开模块目录；若已选中已保存模块则打开其所在文件夹");

        _ruleViewButton = UiTheme.CreateButton("宽松视图", UiTheme.ButtonKind.Secondary);
        StyleModuleFooterButton(_ruleViewButton);
        _ruleViewButton.Dock = DockStyle.Fill;
        _ruleViewButton.Margin = new Padding(0, 0, 8, 0);
        _ruleViewButton.Click += (_, _) => ToggleRuleView();
        _pathToolTip.SetToolTip(_ruleViewButton, "当前为紧缩视图，点击切换为宽松视图");

        _pathLabel.Dock = DockStyle.None;
        _pathLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _pathLabel.Height = UiTheme.Scale(this, 24);
        _pathLabel.Margin = new Padding(0, 0, 16, 0);
        _pathLabel.ForeColor = UiTheme.Muted;
        _pathLabel.BackColor = row.FillColor;
        _pathLabel.Font = UiTheme.CreateMonoFont(8.5F);
        _pathLabel.TextAlign = ContentAlignment.MiddleLeft;
        _pathLabel.AutoEllipsis = true;
        _pathLabel.TextChanged += (_, _) => _pathToolTip.SetToolTip(_pathLabel, _pathLabel.Text);

        var buttons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = row.FillColor,
            ColumnCount = 7,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _addButton = UiTheme.CreateButton("新建", UiTheme.ButtonKind.Secondary);
        StyleModuleFooterButton(_addButton);
        _addButton.Dock = DockStyle.Fill;
        _addButton.Margin = Padding.Empty;
        _addButton.Click += async (_, _) => await RunModuleCommandAsync(AddModuleAsync);
        _pathToolTip.SetToolTip(_addButton, "新建模块 (Ctrl+N)");

        _deleteButton = UiTheme.CreateButton("删除", UiTheme.ButtonKind.Danger);
        StyleModuleFooterButton(_deleteButton);
        _deleteButton.Dock = DockStyle.Fill;
        _deleteButton.Margin = Padding.Empty;
        _deleteButton.Click += async (_, _) => await RunModuleCommandAsync(DeleteSelectedModuleAsync);

        _saveButton = UiTheme.CreateButton("保存", UiTheme.ButtonKind.Primary);
        StyleModuleFooterButton(_saveButton);
        _saveButton.Dock = DockStyle.Fill;
        _saveButton.Margin = new Padding(0);
        _saveButton.Click += async (_, _) => await RunModuleCommandAsync(SaveSelectedModuleAsync);
        _pathToolTip.SetToolTip(_saveButton, "保存当前模块 (Ctrl+S)");

        _saveAllButton = UiTheme.CreateButton("保存所有", UiTheme.ButtonKind.Secondary);
        StyleModuleFooterButton(_saveAllButton);
        _saveAllButton.Dock = DockStyle.Fill;
        _saveAllButton.Click += async (_, _) => await RunModuleCommandAsync(SaveAllModulesAsync);
        _pathToolTip.SetToolTip(_saveAllButton, "依次保存所有职业的模块，包含当前模块的未保存编辑");

        buttons.Controls.Add(_addButton, 0, 0);
        buttons.Controls.Add(_deleteButton, 2, 0);
        buttons.Controls.Add(_saveButton, 4, 0);
        buttons.Controls.Add(_saveAllButton, 6, 0);

        row.Controls.Add(_pathLabel, 0, 0);
        row.Controls.Add(BuildSidebarFooter(row.FillColor), 1, 0);
        row.Controls.Add(openFolderButton, 2, 0);
        row.Controls.Add(_ruleViewButton, 3, 0);
        row.Controls.Add(buttons, 4, 0);
        row.Resize += (_, _) =>
        {
            // 按钮集中靠右，左侧为路径预留空间；小窗口缩短按钮并省略长路径。
            var gap = UiTheme.Scale(row, 8);
            var width = Math.Clamp(
                (row.ClientSize.Width - row.Padding.Horizontal - gap * 7 - UiTheme.Scale(row, 160)) / 8,
                UiTheme.Scale(row, 72), UiTheme.Scale(row, 112));
            row.ColumnStyles[1].Width = width * 2 + gap * 3;
            row.ColumnStyles[2].Width = width + gap;
            row.ColumnStyles[3].Width = width + gap;
            row.ColumnStyles[4].Width = width * 4 + gap * 3;
        };
        return row;
    }

    private void OpenModuleFolder()
    {
        var moduleDirectory = _moduleStore.ModuleDirectory;
        var filePath = _editing.Module?.FilePath;
        try
        {
            if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            {
                moduleDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
            }

            if (!Directory.Exists(moduleDirectory))
            {
                Directory.CreateDirectory(moduleDirectory);
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{moduleDirectory}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            UiContentDialog.Show(
                $"无法打开模块文件夹：{ex.Message}",
                AppInfo.AppName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private static void StyleModuleFooterButton(Button button)
    {
        button.AutoSize = false;
        button.Height = ModuleFooterButtonHeight;
        button.Margin = new Padding(0);
        button.Padding = new Padding(10, 0, 10, 0);
        button.TextAlign = ContentAlignment.MiddleCenter;
    }

    public void ReloadModulesFromStore(bool reloadStore = true) => LoadModules(reloadStore);

    private void LoadModules(bool reloadStore = true)
    {
        if (reloadStore)
        {
            _moduleStore.Reload();
        }

        _allModules = _moduleStore.GetModulesForDisplay().ToList();
        ApplyModuleClassFilter(preserveSelection: false);
    }

    private void ApplyModuleClassFilter(bool preserveSelection)
    {
        var selectedId = preserveSelection ? _editing.Module?.Id : null;
        var query = _moduleSearchBox.Text.Trim();
        IEnumerable<ModuleDefinition> filtered = _filterClassId is { } classId
            ? _allModules.Where(module => module.Match.ClassId == classId)
            : _allModules;
        if (!string.IsNullOrEmpty(query))
        {
            filtered = filtered.Where(module =>
                module.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(module.Author)
                    && module.Author.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        _modules = filtered.ToList();
        var countText = string.IsNullOrEmpty(query) && _filterClassId is null
            ? $"{_modules.Count} 个"
            : $"{_modules.Count}/{_allModules.Count}";
        _moduleCountPill.UpdateState(
            countText,
            !string.IsNullOrEmpty(query) && _modules.Count == 0 ? StatusPillTone.Warning : StatusPillTone.Neutral,
            showDot: false);

        _moduleList.BeginUpdate();
        try
        {
            _moduleList.Items.Clear();
            foreach (var module in _modules)
            {
                _moduleList.Items.Add(ModuleDisplay.FormatListItem(module));
            }
        }
        finally
        {
            _moduleList.EndUpdate();
        }

        if (_modules.Count == 0)
        {
            ClearEditor();
            return;
        }

        var index = 0;
        if (selectedId is not null)
        {
            var matched = _modules.FindIndex(module => module.Id == selectedId);
            if (matched >= 0)
            {
                index = matched;
            }
        }

        if (_moduleList.SelectedIndex == index)
        {
            SelectModule(index);
        }
        else
        {
            _moduleList.SelectedIndex = index;
        }
    }

    private void SelectModule(int index)
    {
        if (index < 0 || index >= _modules.Count)
        {
            ClearEditor();
            return;
        }

        _editing.Module = _modules[index].Clone();
        FillEditor(_editing.Module);
    }

    private void FillEditor(ModuleDefinition module)
    {
        CloseRulesComboDropDown();
        CloseAdjustmentComboDropDown();
        _nameBox.Text = module.Name;
        _authorBox.Text = module.Author;
        _recommendedTalentBox.Text = module.RecommendedTalent;
        SetEditorEnabled(hasModule: true);
        // 先填充动态单位/数量, 后续目标下拉与条件字段都依赖它们。
        _units.Clear();
        _units.AddRange(module.Units.Select(unit => unit.Clone()));
        _counts.Clear();
        _counts.AddRange(module.Counts.Select(count => count.Clone()));
        _enemyCounts.Clear();
        _enemyCounts.AddRange(module.EnemyCounts.Select(count => count.Clone()));
        _averageHealthFields.Clear();
        _averageHealthFields.AddRange(module.AverageHealthFields.Select(field => field.Clone()));
        _valueAdjustments.Clear();
        _valueAdjustments.AddRange(module.ValueAdjustments.Select(adjustment => adjustment.Clone()));
        _numberArrays.Clear();
        _numberArrays.AddRange(module.NumberArrays.Select(array => array.Clone()));
        RefreshNumberArraysList();
        SelectClass(module.Match.ClassId);
        SelectSpec(module.Match.SpecId);
        SelectPartyType(module.Match.PartyType);
        SelectHeroTalent(module.Match.HeroTalent);
        RefreshUnitsList();
        _pathLabel.Text = module.FilePath ?? "尚未保存";
        _adjustmentsGrid.Rows.Clear();
        _postAdjustmentsGrid.Rows.Clear();
        _formulaAdjustmentsGrid.Rows.Clear();
        _customConditionsGrid.Rows.Clear();
        RefreshAdjustmentFieldColumn();
        foreach (var adjustment in _valueAdjustments)
        {
            if (adjustment.IsCustom && string.IsNullOrWhiteSpace(adjustment.Formula))
            {
                UiEditorHelpers.AddRowByColumnNames(_customConditionsGrid,
                    ("Enabled", adjustment.Enabled),
                    ("Field", adjustment.Field),
                    ("Value", adjustment.IsCustomNumeric ? adjustment.Value ?? "0" : ModuleValueAdjustment.ConditionBooleanValue),
                    ("Condition", adjustment.Condition));
            }
            else if (string.IsNullOrWhiteSpace(adjustment.Formula))
            {
                var grid = adjustment.IsPostAdjustment ? _postAdjustmentsGrid : _adjustmentsGrid;
                var addedRow = UiEditorHelpers.AddRowByColumnNames(grid,
                    ("Enabled", adjustment.Enabled),
                    ("Field", adjustment.Field),
                    ("Value", adjustment.Value ?? "0"),
                    ("Condition", adjustment.Condition),
                    ("Operation", adjustment.Operation));
                // 恢复调整目标的字段类型。
                if (adjustment.TeammateTarget is { } teammateTarget)
                {
                    _suppressAdjustmentTypeChange = true;
                    try
                    {
                        addedRow.Cells["Type"].Value = "动态队友";
                        addedRow.Cells["Target"].Value = teammateTarget.ToSelectionValue();
                    }
                    finally
                    {
                        _suppressAdjustmentTypeChange = false;
                    }
                    RebuildAdjustmentFieldCell(addedRow, adjustment.Field, keepCustom: true);
                }
                else
                {
                    ApplyAdjustmentRowType(addedRow, adjustment.Field);
                }
            }
            else
            {
                _formulaAdjustmentsGrid.Rows.Add(
                    adjustment.Enabled,
                    adjustment.Field,
                    FormulaEvaluator.NormalizeExpression(adjustment.Formula));
            }
        }

        RefreshAdjustmentFieldColumn();

        LoadAplEditor(module);
        _editing.Baseline = CaptureEditorFingerprint();
    }

    private void ClearEditor()
    {
        CloseRulesComboDropDown();
        CloseAdjustmentComboDropDown();
        _editing.Module = null;
        _subLogics.Clear();
        _aplDrafts.Clear();
        _activeAplId = "";
        RefreshAplCards();
        _nameBox.Clear();
        _authorBox.Clear();
        _recommendedTalentBox.Clear();
        _units.Clear();
        _counts.Clear();
        _enemyCounts.Clear();
        _averageHealthFields.Clear();
        _valueAdjustments.Clear();
        _numberArrays.Clear();
        RefreshNumberArraysList();
        RefreshUnitsList();
        SelectClass(null);
        SelectSpec(null);
        SelectPartyType(null);
        SelectHeroTalent(null);
        _pathLabel.Text = "无模块";
        _adjustmentsGrid.Rows.Clear();
        _postAdjustmentsGrid.Rows.Clear();
        _formulaAdjustmentsGrid.Rows.Clear();
        _customConditionsGrid.Rows.Clear();
        RefreshAdjustmentFieldColumn();
        HideRelaxedCommentEditors();
        _rulesGrid.Rows.Clear();
        SetEditorEnabled(hasModule: false);
        _editing.Baseline = null;
    }

    // 无选中模块时禁用保存/删除(否则点了静默无反应), 并在编辑区显示引导提示。
    private void SetEditorEnabled(bool hasModule)
    {
        _saveButton.Enabled = hasModule && !_moduleCommandInProgress;
        _saveAllButton.Enabled = _allModules.Count > 0 && !_moduleCommandInProgress;
        _reloadButton.Enabled = !_moduleCommandInProgress;
        _deleteButton.Enabled = hasModule && !_moduleCommandInProgress;
        _addButton.Enabled = !_moduleCommandInProgress;
        _editorEmptyHint.Visible = !hasModule;
        if (!hasModule)
        {
            _editorEmptyHint.BringToFront();
        }
    }

    private async Task RunModuleCommandAsync(Func<Task> command)
    {
        if (_moduleCommandInProgress)
        {
            return;
        }

        _moduleCommandInProgress = true;
        SetEditorEnabled(_editing.Module is not null);
        try
        {
            await command();
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                UiContentDialog.Show(ex.Message, "模块操作失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            _moduleCommandInProgress = false;
            if (!IsDisposed)
            {
                SetEditorEnabled(_editing.Module is not null);
            }
        }
    }

    private async Task AddModuleAsync()
    {
        var module = ModuleDefinition.CreateDefault(_moduleStore.CreateNextModuleName());
        try
        {
            _moduleStore.Save(module);
        }
        catch (InvalidOperationException ex)
        {
            UiContentDialog.Show(ex.Message, AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        LoadModules(reloadStore: false);
        var index = _modules.FindIndex(existing => string.Equals(existing.Id, module.Id, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            _moduleList.SelectedIndex = index;
        }

        ToastRequested?.Invoke($"已新建模块「{module.Name}」", UiToastKind.Success);
        await _runtimeRestartRequested();
    }

    private async Task SaveSelectedModuleAsync()
    {
        if (_editing.Module is null)
        {
            return;
        }

        if (!TryReadModule(out var module))
        {
            return;
        }

        ModuleDefinition saved;
        string? dependencyWarning;
        try
        {
            dependencyWarning = _captureDependencies(module);
            saved = _moduleStore.Save(module);
        }
        catch (InvalidOperationException ex)
        {
            UiContentDialog.Show(ex.Message, AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var viewState = CaptureEditorView();
        LoadModules(reloadStore: false);
        var index = _modules.FindIndex(existing => string.Equals(existing.Id, saved.Id, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            _moduleList.SelectedIndex = index;
            RestoreEditorView(viewState);
        }

        if (!string.IsNullOrWhiteSpace(dependencyWarning))
        {
            UiContentDialog.Show(dependencyWarning, "模块已保存", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else
        {
            ToastRequested?.Invoke($"已保存模块「{saved.Name}」", UiToastKind.Success);
        }

        await _runtimeRestartRequested();
    }

    private async Task SaveAllModulesAsync()
    {
        // 从完整列表取快照，职业筛选只影响显示，不影响批量保存范围。
        var modules = _moduleStore.GetModulesForDisplay().ToList();
        if (modules.Count == 0)
        {
            return;
        }

        var selectedId = _editing.Module?.Id;
        var editorBaseline = _editing.Baseline;
        ModuleDefinition? editedModule = null;
        if (_editing.Module is not null)
        {
            // 先提交当前单元格，再读取尚未保存的编辑，避免批量刷新时丢失。
            _rulesGrid.EndEdit();
            _adjustmentsGrid.EndEdit();
            _postAdjustmentsGrid.EndEdit();
            _customConditionsGrid.EndEdit();
            _formulaAdjustmentsGrid.EndEdit();
            if (!TryReadModule(out editedModule))
            {
                return;
            }

            var selectedIndex = modules.FindIndex(module =>
                string.Equals(module.Id, selectedId, StringComparison.OrdinalIgnoreCase));
            if (selectedIndex >= 0)
            {
                modules[selectedIndex] = editedModule;
            }
        }

        var warnings = new List<string>();
        var errors = new List<string>();
        var savedCount = 0;
        var selectedSaved = false;
        foreach (var module in modules)
        {
            try
            {
                if ((ModuleApl.ValidationError(module) ?? ModuleRuleReferences.CycleError(module)) is { } aplError)
                    throw new InvalidOperationException(aplError);
                if (!ModuleEditorValidation.TryValidateNumberArrayReferences(module, out var arrayError))
                {
                    throw new InvalidOperationException(arrayError);
                }

                module.Version = AppInfo.Version;
                var warning = _captureDependencies(module);
                _moduleStore.Save(module);
                savedCount++;
                selectedSaved |= string.Equals(module.Id, selectedId, StringComparison.OrdinalIgnoreCase);
                if (!string.IsNullOrWhiteSpace(warning))
                {
                    warnings.Add($"{module.Name}：{warning}");
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{module.Name}：{ex.Message}");
            }
        }

        var viewState = CaptureEditorView();
        LoadModules(reloadStore: false);
        var index = _modules.FindIndex(module =>
            string.Equals(module.Id, selectedId, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            _moduleList.SelectedIndex = index;
            if (!selectedSaved && editedModule is not null)
            {
                // 当前模块保存失败时保留其编辑内容和未保存标记。
                _editing.Module = editedModule;
                FillEditor(editedModule);
                _editing.Baseline = editorBaseline;
            }
            RestoreEditorView(viewState);
        }

        // 全部写盘完成后只重启一次运行时。
        if (savedCount > 0)
        {
            await _runtimeRestartRequested();
        }

        if (errors.Count == 0 && warnings.Count == 0)
        {
            ToastRequested?.Invoke($"已批量保存 {savedCount}/{modules.Count} 个模块", UiToastKind.Success);
            return;
        }

        var message = $"已保存 {savedCount}/{modules.Count} 个模块。";
        if (errors.Count > 0)
        {
            message += "\n\n保存失败：\n" + string.Join("\n", errors);
        }
        if (warnings.Count > 0)
        {
            message += "\n\n依赖提示：\n" + string.Join("\n", warnings);
        }
        UiContentDialog.Show(message, "保存所有模块", MessageBoxButtons.OK,
            errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }

    private async Task DeleteSelectedModuleAsync()
    {
        if (_editing.Module is null)
        {
            return;
        }

        var deletedName = _editing.Module.Name;
        var result = UiContentDialog.Show(
            $"删除模块“{deletedName}”？",
            AppInfo.AppName,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (result != DialogResult.Yes)
        {
            return;
        }

        _moduleStore.Delete(_editing.Module);
        LoadModules(reloadStore: false);
        ToastRequested?.Invoke($"已删除模块「{deletedName}」", UiToastKind.Info);
        await _runtimeRestartRequested();
    }

    private bool TryReadModule(out ModuleDefinition module)
    {
        _rulesGrid.EndEdit();
        _adjustmentsGrid.EndEdit();
        _postAdjustmentsGrid.EndEdit();
        _formulaAdjustmentsGrid.EndEdit();
        _customConditionsGrid.EndEdit();
        module = _editing.Module!.Clone();
        module.Name = string.IsNullOrWhiteSpace(_nameBox.Text) ? "新模块" : _nameBox.Text.Trim();
        module.Author = _authorBox.Text.Trim();
        module.RecommendedTalent = _recommendedTalentBox.Text.Trim();
        // 保存时记录当前程序版本。
        module.Version = AppInfo.Version;
        var profile = _resolveProfile();
        module.Match = new ModuleMatch
        {
            ClassId = ReadMatchCombo(_classBox),
            SpecId = profile.IsForever ? null : ReadMatchCombo(_specBox),
            PartyType = ReadPartyTypeCombo(),
            HeroTalent = profile.IsForever ? null : ReadMatchCombo(_heroTalentBox)
        };

        module.Units = _units.Select(unit => unit.Clone()).ToList();
        module.Counts = _counts.Select(count => count.Clone()).ToList();
        module.EnemyCounts = _enemyCounts.Select(count => count.Clone()).ToList();
        module.AverageHealthFields = _averageHealthFields.Select(field => field.Clone()).ToList();
        if (!TryReadValueAdjustments(out var valueAdjustments, out var adjustmentError))
        {
            UiContentDialog.Show(adjustmentError, AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        module.ValueAdjustments = valueAdjustments;
        module.NumberArrays = _numberArrays.Select(array => array.Clone()).ToList();
        var stages = new ModuleComputationStages(module);
        foreach (var (name, groups) in GetDynamicFilters(module))
        {
            if (stages.FilterError(groups) is not { } stageError) continue;
            UiContentDialog.Show($"动态数值“{name}”：{stageError}", AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (!TryReadAplRules(module, out var rulesError))
        {
            UiContentDialog.Show(rulesError, AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        if (!ModuleEditorValidation.TryValidateNumberArrayReferences(module, out var arrayError))
        {
            UiContentDialog.Show(arrayError, AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        return true;
    }

    private bool TryReadRules(IReadOnlyList<RuleRowValues> rows, out List<ModuleRule> rules, out string error)
    {
        error = string.Empty;
        var unitNames = new HashSet<string>(
            _units.Where(unit => !string.IsNullOrWhiteSpace(unit.Name)).Select(unit => unit.Name),
            StringComparer.Ordinal);
        rules = new List<ModuleRule>();
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            var condition = row.Condition;
            var comment = row.Comment;
            var spell = row.Spell;
            var unitText = row.UnitText;
            var macroCondition = row.MacroCondition;
            var metadata = row;
            var isKeyPress = ModuleSpecialActions.IsKeyPress(spell);
            if (isKeyPress && !KeySender.IsValidHotkey(unitText))
            {
                error = $"规则第 {rowIndex + 1} 行：请点击目标格录制按键。";
                return false;
            }
            if (string.IsNullOrWhiteSpace(condition)
                && string.IsNullOrWhiteSpace(comment)
                && string.IsNullOrWhiteSpace(spell)
                && string.IsNullOrWhiteSpace(unitText)
                && string.IsNullOrWhiteSpace(macroCondition)
                && metadata.DelayMs is not > 0
                && metadata.LogicDelayMs is not > 0
                && metadata.HitDelayMs is not > 0
                && metadata.MatchDelayMs is not > 0
                && metadata.ContinueLogic is not true)
            {
                continue;
            }

            // 目标文本命中已定义动态单位名 → UnitName；否则把中文保留单位或数字槽位还原为 Unit。
            var isDynamic = unitNames.Contains(unitText);
            rules.Add(new ModuleRule
            {
                Id = string.IsNullOrEmpty(row.Id) ? Guid.NewGuid().ToString("N") : row.Id,
                Enabled = row.Enabled,
                Condition = condition,
                Comment = comment,
                Unit = isKeyPress || isDynamic ? null : ReservedUnit.ParseDisplayText(unitText),
                UnitName = !isKeyPress && isDynamic ? unitText : null,
                Spell = IsAplAction(spell) ? AplStoredAction(spell) : spell,
                CallTargetId = row.CallTargetId,
                CallTargetName = row.CallTargetName,
                MacroCondition = MacroConditionText.ParseDisplayText(macroCondition),
                Hotkey = isKeyPress ? unitText : string.Empty,
                DelayMs = metadata.DelayMs,
                LogicDelayMs = metadata.LogicDelayMs,
                HitDelayMs = metadata.HitDelayMs,
                MatchDelayMs = metadata.MatchDelayMs,
                ContinueLogic = metadata.ContinueLogic
            });
            if (ModuleApl.IsInvocation(rules[^1])) ModuleApl.ClearCallSettings(rules[^1]);
        }

        return true;
    }

    private static string DisplayRuleSpell(string? persisted) => persisted?.Trim() ?? string.Empty;

    private static RuleRowMetadata GetRuleMetadata(DataGridViewRow row)
    {
        if (row.Tag is RuleRowMetadata metadata) return metadata;
        metadata = new RuleRowMetadata();
        row.Tag = metadata;
        return metadata;
    }

    private static Label AddMatchField(
        TableLayoutPanel row,
        string label,
        UiDropDown box,
        int column)
    {
        var fieldLabel = CreateLabel(label);
        fieldLabel.AutoSize = false;
        fieldLabel.Margin = Padding.Empty;
        row.Controls.Add(fieldLabel, column, 0);
        UiTheme.StyleComboBox(box);
        // 标签与下拉同处一行；固定列宽下 Dock.Fill 填满单元格。
        box.Dock = DockStyle.Fill;
        box.Margin = Padding.Empty;
        row.Controls.Add(box, column + 1, 0);
        return fieldLabel;
    }

    private void UpdateMatchRowProfile()
    {
        if (_matchRow is null) return;
        var forever = _resolveProfile().IsForever;
        if (forever)
        {
            _specBox.SelectedIndex = 0;
            _heroTalentBox.SelectedIndex = 0;
        }
        _specBox.Visible = !forever;
        _heroTalentBox.Visible = !forever;
        if (_specLabel is not null) _specLabel.Visible = !forever;
        if (_heroTalentLabel is not null) _heroTalentLabel.Visible = !forever;
        for (var i = 0; i < 11; i++)
        {
            if (i is 2 or 5 or 8)
            {
                _matchRow.ColumnStyles[i].SizeType = forever && i != 2
                    ? SizeType.Absolute : SizeType.Percent;
                _matchRow.ColumnStyles[i].Width = forever && i != 2 ? 0 : 100;
            }
            else if (forever && i is >= 3 and <= 7)
            {
                _matchRow.ColumnStyles[i].SizeType = SizeType.Absolute;
                _matchRow.ColumnStyles[i].Width = 0;
            }
            else if (!forever && (i is 3 or 6))
            {
                _matchRow.ColumnStyles[i].SizeType = SizeType.Absolute;
                _matchRow.ColumnStyles[i].Width = MeasureLabelColumnWidth(i == 3 ? "专精:" : "英雄天赋:", Font);
            }
            else if (!forever && (i is 4 or 7))
            {
                _matchRow.ColumnStyles[i].SizeType = SizeType.Absolute;
                _matchRow.ColumnStyles[i].Width = UiTheme.ModuleMatchFieldWidth;
            }
        }
    }

    private static Label CreateLabel(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = false,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
    }

    private static int MeasureLabelColumnWidth(string text, Font font)
    {
        return TextRenderer.MeasureText(text, font).Width + 18;
    }

    private void SelectClass(int? value)
    {
        var index = FindMatchOption(_classBox, value);
        if (index < 0 && value is not null)
        {
            _classBox.Items.Add(new MatchOption($"职业{value} ({value})", value));
            index = _classBox.Items.Count - 1;
        }

        _classBox.SelectedIndex = index >= 0 ? index : 0;
        ResetSpecOptions(_specBox, ReadMatchCombo(_classBox));
    }

    private void SelectSpec(int? value)
    {
        var index = FindMatchOption(_specBox, value);
        if (index < 0 && value is not null)
        {
            _specBox.Items.Add(new MatchOption($"专精{value} ({value})", value));
            index = _specBox.Items.Count - 1;
        }

        _specBox.SelectedIndex = index >= 0 ? index : 0;
        ResetHeroTalentOptions(_heroTalentBox, ReadMatchCombo(_classBox), ReadMatchCombo(_specBox));
    }

    private void SelectHeroTalent(int? value)
    {
        var index = FindMatchOption(_heroTalentBox, value);
        if (index < 0 && value is not null)
        {
            _heroTalentBox.Items.Add(new MatchOption($"英雄天赋{value} ({value})", value));
            index = _heroTalentBox.Items.Count - 1;
        }

        _heroTalentBox.SelectedIndex = index >= 0 ? index : 0;
    }

    private static int? ReadMatchCombo(UiDropDown comboBox)
    {
        return comboBox.SelectedItem is MatchOption option ? option.Value : null;
    }

    private void ResetClassOptions(UiDropDown comboBox)
    {
        comboBox.Items.Clear();
        comboBox.Items.AddRange(GetAvailableClasses()
            .Select(item => new MatchOption($"{item.Name} ({item.Id})", item.Id))
            .Prepend(new MatchOption("任意 (*)", null))
            .ToArray());
        comboBox.SelectedIndex = 0;
    }

    private static void ResetSpecOptions(UiDropDown comboBox, int? classId)
    {
        comboBox.Items.Clear();
        comboBox.Items.Add(new MatchOption("任意 (*)", null));
        if (classId is not null)
        {
            foreach (var spec in ClassNames.GetSpecs(classId.Value))
            {
                comboBox.Items.Add(new MatchOption($"{spec.Name} ({spec.Id})", spec.Id));
            }
        }

        comboBox.SelectedIndex = 0;
    }

    private static void ResetHeroTalentOptions(UiDropDown comboBox, int? classId, int? specId)
    {
        comboBox.Items.Clear();
        comboBox.Items.Add(new MatchOption("任意 (*)", null));
        if (classId is not null && specId is not null)
        {
            foreach (var heroTalent in ClassNames.GetHeroTalents(classId.Value, specId.Value))
            {
                comboBox.Items.Add(new MatchOption($"{heroTalent.Name} ({heroTalent.Id})", heroTalent.Id));
            }
        }

        comboBox.SelectedIndex = 0;
    }

    private static int FindMatchOption(UiDropDown comboBox, int? value)
    {
        for (var i = 0; i < comboBox.Items.Count; i++)
        {
            if (comboBox.Items[i] is MatchOption option && option.Value == value)
            {
                return i;
            }
        }

        return -1;
    }

    private IReadOnlyList<(int Id, string Name)> GetAvailableClasses()
    {
        var profile = _resolveProfile();
        return ClassNames.GetClasses()
            .Where(item => File.Exists(profile.GetClassLuaPath(item.Id)))
            .ToArray();
    }

    private void SelectPartyType(string? value)
    {
        ResetPartyTypeOptions(_partyTypeBox);
        var normalized = ModuleMatch.NormalizePartyTypeValue(value);
        var index = FindPartyTypeOption(normalized);
        if (index < 0 && !string.IsNullOrWhiteSpace(normalized))
        {
            _partyTypeBox.Items.Add(new PartyTypeOption($"自定义 ({normalized})", normalized));
            index = _partyTypeBox.Items.Count - 1;
        }

        _partyTypeBox.SelectedIndex = index >= 0 ? index : 0;
    }

    private string? ReadPartyTypeCombo()
    {
        return _partyTypeBox.SelectedItem is PartyTypeOption option ? option.Value : null;
    }

    private static void ResetPartyTypeOptions(UiDropDown comboBox)
    {
        comboBox.Items.Clear();
        comboBox.Items.AddRange(PartyTypeOptions);
        comboBox.SelectedIndex = 0;
    }

    private static int FindPartyTypeOption(string? value)
    {
        for (var i = 0; i < PartyTypeOptions.Length; i++)
        {
            if (string.Equals(PartyTypeOptions[i].Value, value, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static string CellText(DataGridViewRow row, string columnName)
    {
        var cell = row.Cells[columnName];
        var grid = row.DataGridView;
        var value = grid is not null && ReferenceEquals(grid.CurrentCell, cell) && grid.IsCurrentCellInEditMode
            ? cell.EditedFormattedValue : cell.Value;
        return value?.ToString()?.Trim() ?? string.Empty;
    }

    private static bool CellBool(DataGridViewRow row, string columnName, bool defaultValue)
    {
        var value = row.Cells[columnName].Value;
        return value switch
        {
            bool b => b,
            string s when bool.TryParse(s, out var parsed) => parsed,
            null => defaultValue,
            _ => defaultValue
        };
    }

    private sealed record PartyTypeOption(string Text, string? Value)
    {
        public override string ToString()
        {
            return Text;
        }
    }

    private sealed record MatchOption(string Text, int? Value)
    {
        public override string ToString()
        {
            return Text;
        }
    }
}
