using System.Drawing;
using System.Globalization;

namespace Core;

public sealed record ClassConfigPostSaveResult(
    string? AddonSyncIssue,
    int SavedModuleCount,
    IReadOnlyList<string> ModuleWarnings);

/// <summary>
/// 图形化编辑 Fuyutsui class/*.lua 的 ClassBlocks（states / auras / spells / items / group），
/// 并编辑同文件中的 spellsList 与 itemsList。
/// </summary>
public sealed class ClassConfigEditorControl : UserControl
{
    private VersionedSpellIconCatalog Catalog => SpellIconCatalog.ForVersion(_resolveDataVersion());
    private readonly Func<string> _resolveDataVersion;
    private readonly Func<string?> _resolveClassDirectory;
    private readonly Func<string, int, Task<ClassConfigPostSaveResult>> _updateConfigAsync;

    private readonly ClassIconStrip _classStrip = new();
    private readonly SpecIconStrip _specStrip = new();
    private readonly ConfigTreeSidebar _configTree = new();
    private readonly Label _sectionBreadcrumbLabel = new();
    private readonly Label _activeClassSpecLabel = new();
    private readonly Panel _macrosWorkspace = new();
    private Control _classConfigWorkspace = null!;
    private ClassMacrosEditorControl? _macrosEditor;
    private bool _showingMacros;
    private Action? _syncTopBarLayout;
    private Control[] _sectionPages = [];
    private readonly List<ClassListItem> _classItems = new();
    private readonly List<SpecOption> _specItems = new();
    private readonly Label _pathLabel = new();
    private readonly Label _statusLabel = new();
    private readonly UiStatusPill _statusPill = new() { AutoSize = true };
    private readonly ToolTip _toolTip = new();
    private readonly Button _reloadButton = null!;
    private readonly Button _saveButton = null!;

    private readonly DataGridView _statesGrid = new UiThemedDataGridView();
    private readonly DataGridViewComboBoxColumn _stateNameColumn = new();
    private ToolStripDropDown? _stateComboDropDown;
    private readonly DataGridView _aurasGrid = new UiThemedDataGridView();
    private readonly (CheckBox RemainingDuration, CheckBox TotalDuration, CheckBox IsPlayer)[] _playerDebuffBoxes =
        new (CheckBox, CheckBox, CheckBox)[PlayerDebuffLayout.SlotCount];
    private Control _playerDebuffPanel = null!;
    private Control _auraMoveButtons = null!;
    private readonly DataGridView _spellsGrid = new UiThemedDataGridView();
    private readonly DataGridView _talentsGrid = new UiThemedDataGridView();
    private readonly TextBox _talentsSearchBox = new UiThemedTextBox();
    private readonly CheckBox _traitsSpentBox = new();
    private readonly CheckBox _traitsRanksBox = new();
    private Control _traitsOptionsPanel = null!;
    private readonly DataGridView _overridesGrid = new UiThemedDataGridView();
    private readonly DataGridView _currentGrid = new UiThemedDataGridView();
    private readonly UiToggleSwitch _timelineEnabledBox = new();
    private readonly Label _timelineHint = new();
    private readonly TextBox _spellsSearchBox = new UiThemedTextBox();
    private readonly DataGridView _itemsGrid = new UiThemedDataGridView();
    private readonly TextBox _itemsSearchBox = new UiThemedTextBox();
    private readonly DataGridView _equippedItemsGrid = new UiThemedDataGridView();
    private readonly Label _equippedItemsPixelSummary = new() { AutoSize = true };
    private readonly DataGridView _itemsListGrid = new UiThemedDataGridView();
    private readonly TextBox _itemsListSearchBox = new UiThemedTextBox();
    private readonly DataGridView _itemDatabaseGrid = new UiThemedDataGridView();
    private readonly TextBox _itemDatabaseFilterBox = new UiThemedTextBox();
    private readonly Label _itemDatabaseStatusLabel = new();
    private readonly System.Windows.Forms.Timer _itemDatabaseFilterTimer = new() { Interval = 150 };
    private const int ItemDatabasePageSize = 20;
    private ItemDatabaseResultSet _itemDatabaseResults = ItemDatabaseResultSet.Empty;
    private int _itemDatabaseVisibleCount;
    private bool _expandingItemDatabaseRows;
    private CancellationTokenSource? _itemDatabaseFilterCancellation;
    private int _itemDatabaseFilterVersion;
    private readonly DataGridView _spellsListGrid = new UiThemedDataGridView();
    private readonly Label _spellsListHint = new();
    private bool _synchronizingSpellGroup;
    private bool IsForever => string.Equals(_resolveDataVersion(), "Forever", StringComparison.OrdinalIgnoreCase);
    private int MaxEditableSpellIndex => IsForever ? 255 : 100;
    private readonly TextBox _spellsListSearchBox = new UiThemedTextBox();
    private readonly DataGridView _spellDatabaseGrid = new UiThemedDataGridView();
    private readonly TextBox _spellDatabaseFilterBox = new UiThemedTextBox();
    private readonly Label _spellDatabaseStatusLabel = new();
    private readonly System.Windows.Forms.Timer _spellDatabaseFilterTimer = new() { Interval = 150 };
    private const int SpellDatabasePageSize = 20;
    private SpellDatabaseResultSet _spellDatabaseResults = SpellDatabaseResultSet.Empty;
    private int _spellDatabaseVisibleCount;
    private bool _expandingSpellDatabaseRows;
    private CancellationTokenSource? _spellDatabaseFilterCancellation;
    private int _spellDatabaseFilterVersion;
    private readonly Label _groupPixelSummary = new() { AutoSize = true };
    private readonly UiToggleSwitch _groupEnabledBox = new();
    private readonly CheckBox _groupHasHealthBox = new();
    private readonly CheckBox _groupHasRoleBox = new();
    private readonly Dictionary<string, CheckBox> _groupDispelBoxes = GroupDispelCatalog.Entries
        .ToDictionary(entry => entry.ConfigName, _ => new CheckBox());
    private readonly CheckBox _groupHasClassBox = new();
    private readonly (CheckBox RemainingDuration, CheckBox TotalDuration, CheckBox Icon, CheckBox IsPlayer)[] _groupDebuffBoxes =
        new (CheckBox, CheckBox, CheckBox, CheckBox)[GroupStateLayout.DebuffSlotCount];
    private readonly DataGridView _groupAurasGrid = new UiThemedDataGridView();
    private readonly Label _nameplatePixelSummary = new() { AutoSize = true };
    private readonly UiToggleSwitch _nameplateEnabledBox = new();
    private readonly CheckBox _nameplateImprovedGarroteBox = new();
    private readonly CheckBox _nameplateThreatBox = new();
    private readonly CheckBox _nameplateCastSpellBox = new();
    private readonly CheckBox _nameplateCastCountdownBox = new();
    private Control _nameplateImprovedGarroteCard = null!;
    private readonly DataGridView _nameplateAurasGrid = new UiThemedDataGridView();

    private string? _classDirectory;
    private readonly Dictionary<int, ClassBlocksStore.ClassFileDocument> _documents = new();
    private ClassBlocksStore.ClassFileDocument? _currentDocument;
    private ClassBlocksStore.SpecBlocks? _currentSpec;
    private int? _currentClassId;
    private int? _currentSpecId;
    private bool _suppressUi;
    private bool _dirty;
    private int _editorTabIndex = -1;

    internal event Action<bool>? DirtyStateChanged;
    internal event Action<string, UiToastKind>? ToastRequested;
    internal bool HasUnsavedChanges => _dirty;
    private string _selectedStateCategory = ClassStateCatalog.CategoryState;
    private string _lastStateCategory = ClassStateCatalog.CategoryState;
    private const string PlayerHelpfulBucket = "player.helpful";
    private const string PlayerHarmfulBucket = "player.harmful";
    private string _lastAuraBucket = PlayerHelpfulBucket;

    private static readonly string[] FixedStateNames = ["锚点", "职业", "专精"];

    private static readonly (string Key, string Text)[] AuraBuckets =
    [
        (PlayerHelpfulBucket, PlayerDebuffLayout.HelpfulCategory),
        (PlayerHarmfulBucket, PlayerDebuffLayout.HarmfulCategory),
        ("target.harmful", "目标·敌对"),
        ("target.helpful", "目标·友善"),
        ("focus.harmful", "焦点·敌对"),
        ("focus.helpful", "焦点·友善"),
        ("boss1.harmful", "首领1·敌对"),
        ("boss2.harmful", "首领2·敌对"),
        ("boss3.harmful", "首领3·敌对"),
        ("boss4.harmful", "首领4·敌对"),
        ("boss5.harmful", "首领5·敌对")
    ];

    public ClassConfigEditorControl(
        Func<string?> resolveClassDirectory,
        Func<string, int, Task<ClassConfigPostSaveResult>> updateConfigAsync,
        Func<string>? resolveDataVersion = null)
    {
        _resolveClassDirectory = resolveClassDirectory;
        _updateConfigAsync = updateConfigAsync;
        _resolveDataVersion = resolveDataVersion ?? (() => "Retail");
        _reloadButton = UiTheme.CreateButton("刷新", UiTheme.ButtonKind.Secondary);
        _saveButton = UiTheme.CreateButton("保存", UiTheme.ButtonKind.Primary);
        InitializeComponent();
        SpellIconCatalog.CatalogChanged += OnSpellIconCatalogChanged;
        ReloadFromAddon();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_macrosEditor is not null)
            {
                _macrosEditor.CountsChanged -= RefreshConfigTreeBadges;
            }
            CloseStateComboDropDown();
            _spellDatabaseFilterTimer.Stop();
            _spellDatabaseFilterTimer.Dispose();
            _spellDatabaseFilterCancellation?.Cancel();
            _spellDatabaseFilterCancellation?.Dispose();
            _itemDatabaseFilterTimer.Stop();
            _itemDatabaseFilterTimer.Dispose();
            _itemDatabaseFilterCancellation?.Cancel();
            _itemDatabaseFilterCancellation?.Dispose();
            SpellIconCatalog.CatalogChanged -= OnSpellIconCatalogChanged;
        }

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        Dock = DockStyle.Fill;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateUiFont(9F);

        _classStrip.SelectionChanged += (_, _) =>
        {
            if (_suppressUi)
            {
                return;
            }

            SelectClassFromStrip();
        };
        _specStrip.SelectionChanged += (_, _) =>
        {
            if (_suppressUi)
            {
                return;
            }

            SelectSpecFromStrip();
        };

        var specDivider = new Panel
        {
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Visible = false
        };
        specDivider.Paint += (_, e) =>
        {
            var x = specDivider.ClientSize.Width / 2;
            var padY = UiTheme.Scale(specDivider, 8);
            using var pen = new Pen(UiTheme.Divider, 1f);
            e.Graphics.DrawLine(pen, x, padY, x, Math.Max(padY, specDivider.ClientSize.Height - padY));
        };

        var topCanvas = new Panel
        {
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        topCanvas.Controls.Add(_classStrip);
        topCanvas.Controls.Add(specDivider);
        topCanvas.Controls.Add(_specStrip);

        var iconViewport = new UiThemedPanel
        {
            AutoScroll = true,
            Margin = Padding.Empty
        };
        iconViewport.Controls.Add(topCanvas);
        var iconCard = UiTheme.CreateIconStripCard(iconViewport);
        var iconArea = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        iconArea.Controls.Add(iconCard);

        _configTree.Dock = DockStyle.Fill;
        _configTree.Margin = Padding.Empty;
        _configTree.SetNodes(BuildConfigTreeNodes());
        _configTree.SelectionChanged += (_, _) =>
        {
            if (_suppressUi || string.IsNullOrWhiteSpace(_configTree.SelectedKey))
            {
                return;
            }

            NavigateConfigNode(_configTree.SelectedKey);
        };

        var sidebarCard = WrapInEditorCard(_configTree);
        var editorCard = WrapInEditorCard(BuildEditor());

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,
            UiTheme.ConfigSidebarWidth + sidebarCard.Padding.Horizontal));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.PageGap));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.Controls.Add(sidebarCard, 0, 0);
        body.Controls.Add(CreateSplitGap(), 1, 0);
        body.Controls.Add(editorCard, 2, 0);

        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0)
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute,
            ClassIconStrip.StripHeight + UiTheme.IconStripCardPadding * 2 + UiTheme.PageGap));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(iconArea, 0, 0);
        page.Controls.Add(body, 0, 1);

        Controls.Add(UiTheme.CreateFixedWidthPageHost(page, UiTheme.EditorPageWidth));

        void SyncTopBar()
        {
            var stripHeight = _classStrip.ScaledHeight;
            var classCount = _classStrip.Controls.Count;
            var classWidth = UiTheme.Scale(this, ClassIconStrip.StripPadding * 2
                + classCount * ClassIconStrip.CellSize
                + Math.Max(0, classCount - 1) * ClassIconStrip.CellGap);

            var showSpecs = !IsForever && _specStrip.Controls.Count > 1;
            var specCount = showSpecs ? _specStrip.Controls.Count : 0;
            var specWidth = showSpecs
                ? UiTheme.Scale(this, SpecIconStrip.StripPadding * 2
                    + specCount * SpecIconStrip.CellSize
                    + Math.Max(0, specCount - 1) * SpecIconStrip.CellGap)
                : 0;
            var dividerWidth = showSpecs ? UiTheme.Scale(this, 18) : 0;
            var rowGap = UiTheme.Scale(this, UiTheme.IconStripRowGap + 4);
            var availableInnerWidth = Math.Max(0, iconArea.ClientSize.Width - iconCard.Padding.Horizontal);

            var singleRowWithSpecs = showSpecs && (classWidth + dividerWidth + specWidth <= availableInnerWidth);
            int canvasWidth;
            int canvasHeight;
            if (!showSpecs)
            {
                _specStrip.Visible = false;
                specDivider.Visible = false;
                _classStrip.SetBounds(0, 0, Math.Max(1, classWidth), stripHeight);
                canvasWidth = Math.Max(1, classWidth);
                canvasHeight = stripHeight;
            }
            else if (singleRowWithSpecs)
            {
                _specStrip.Visible = true;
                specDivider.Visible = true;
                _classStrip.SetBounds(0, 0, Math.Max(1, classWidth), stripHeight);
                specDivider.SetBounds(classWidth, 0, dividerWidth, stripHeight);
                _specStrip.SetBounds(classWidth + dividerWidth, 0, Math.Max(1, specWidth), stripHeight);
                canvasWidth = Math.Max(1, classWidth + dividerWidth + specWidth);
                canvasHeight = stripHeight;
            }
            else
            {
                _specStrip.Visible = true;
                specDivider.Visible = false;
                _classStrip.SetBounds(0, 0, Math.Max(1, classWidth), stripHeight);
                _specStrip.SetBounds(0, stripHeight + rowGap, Math.Max(1, specWidth), stripHeight);
                canvasWidth = Math.Max(1, Math.Max(classWidth, specWidth));
                canvasHeight = stripHeight * 2 + rowGap;
            }

            var cardWidth = Math.Min(iconArea.ClientSize.Width, canvasWidth + iconCard.Padding.Horizontal);
            var needsScroll = canvasWidth > Math.Max(0, cardWidth - iconCard.Padding.Horizontal);
            var cardHeight = canvasHeight + iconCard.Padding.Vertical
                + (needsScroll ? SystemInformation.HorizontalScrollBarHeight : 0);
            var rowHeight = cardHeight + UiTheme.PageGap;
            if (Math.Abs(page.RowStyles[0].Height - rowHeight) > 0.5F)
            {
                page.RowStyles[0].Height = rowHeight;
            }

            if (iconCard.Bounds != new Rectangle(0, 0, Math.Max(0, cardWidth), cardHeight))
            {
                iconCard.SetBounds(0, 0, Math.Max(0, cardWidth), cardHeight);
            }

            if (topCanvas.Bounds != new Rectangle(0, 0, canvasWidth, canvasHeight))
            {
                topCanvas.SetBounds(0, 0, canvasWidth, canvasHeight);
            }
        }

        _syncTopBarLayout = SyncTopBar;
        HandleCreated += (_, _) => BeginInvoke(SyncTopBar);
        _classStrip.HandleCreated += (_, _) => SyncTopBar();
        iconArea.Resize += (_, _) => SyncTopBar();
        iconViewport.Resize += (_, _) => SyncTopBar();

        _configTree.SelectKey($"state:{_selectedStateCategory}", raiseEvent: false);
        NavigateConfigNode($"state:{_selectedStateCategory}");
    }

    private static Control CreateSplitGap()
        => new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            BackColor = UiTheme.Surface
        };

    private static UiCardPanel WrapInEditorCard(Control content)
    {
        var card = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(UiTheme.EditorShellPadding)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.Dock = DockStyle.Fill;
        content.Margin = Padding.Empty;
        card.Controls.Add(content, 0, 0);
        return card;
    }

    internal void AttachMacrosEditor(ClassMacrosEditorControl macrosEditor)
    {
        if (_macrosEditor is not null)
        {
            _macrosEditor.CountsChanged -= RefreshConfigTreeBadges;
        }

        _macrosEditor = macrosEditor;
        _macrosEditor.Dock = DockStyle.Fill;
        _macrosEditor.CountsChanged += RefreshConfigTreeBadges;
        _macrosWorkspace.Controls.Clear();
        _macrosWorkspace.Controls.Add(_macrosEditor);
        if (_currentClassId is { } classId)
        {
            _macrosEditor.TrySelectClass(classId);
        }

        RefreshConfigTreeBadges();
    }

    internal void SelectTreeNode(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        _configTree.SelectKey(key, raiseEvent: true);
    }

    internal void SyncMacrosClass()
    {
        if (_macrosEditor is not null && _currentClassId is { } classId)
        {
            _macrosEditor.TrySelectClass(classId);
            RefreshConfigTreeBadges();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S))
        {
            if (_showingMacros && _macrosEditor is not null)
            {
                _macrosEditor.TriggerSave();
                return true;
            }

            if (_saveButton.Enabled)
            {
                _saveButton.PerformClick();
            }

            return true;
        }

        if (keyData == Keys.F5)
        {
            if (_showingMacros && _macrosEditor is not null)
            {
                _macrosEditor.TriggerReload();
                return true;
            }

            if (_reloadButton.Enabled)
            {
                _reloadButton.PerformClick();
            }

            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static void StyleActionButton(Button button)
    {
        UiTheme.StyleActionButton(button);
        button.Margin = new Padding(0, 0, 0, 8);
    }

    private Control BuildEditor()
    {
        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.SurfaceRaised,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0)
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = UiTheme.SurfaceRaised,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(4, 2, 4, 2)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _sectionBreadcrumbLabel.AutoSize = true;
        _sectionBreadcrumbLabel.Anchor = AnchorStyles.Left;
        _sectionBreadcrumbLabel.ForeColor = UiTheme.Text;
        _sectionBreadcrumbLabel.BackColor = Color.Transparent;
        _sectionBreadcrumbLabel.Font = UiTheme.CreateUiFont(10F, FontStyle.Bold);
        _sectionBreadcrumbLabel.Margin = new Padding(0, 2, 8, 2);

        _activeClassSpecLabel.AutoSize = true;
        _activeClassSpecLabel.Anchor = AnchorStyles.Right;
        _activeClassSpecLabel.ForeColor = UiTheme.Accent;
        _activeClassSpecLabel.BackColor = Color.Transparent;
        _activeClassSpecLabel.Font = UiTheme.CreateUiFont(9F, FontStyle.Bold);
        _activeClassSpecLabel.Margin = new Padding(8, 2, 0, 2);

        header.Controls.Add(_sectionBreadcrumbLabel, 0, 0);
        header.Controls.Add(_activeClassSpecLabel, 1, 0);
        shell.Controls.Add(header, 0, 0);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.SurfaceRaised,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(BuildSectionTabs(), 0, 0);

        var actionRow = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 8, 0, 0),
            Padding = new Padding(14, 8, 14, 8)
        };
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(12, 0, 0, 0)
        };
        StyleActionButton(_reloadButton);
        StyleActionButton(_saveButton);
        _reloadButton.Margin = new Padding(0, 0, 8, 0);
        _saveButton.Margin = new Padding(0);
        _reloadButton.Click += (_, _) =>
        {
            ReloadFromAddon();
            ToastRequested?.Invoke("已从项目插件重新加载职业配置", UiToastKind.Info);
        };
        _saveButton.Click += async (_, _) => await SaveAndUpdateAsync();
        _toolTip.SetToolTip(_reloadButton, "从当前项目插件重新加载配置 (F5)");
        _toolTip.SetToolTip(_saveButton, "保存配置并同步游戏 (Ctrl+S)");
        actions.Controls.Add(_reloadButton);
        actions.Controls.Add(_saveButton);
        actionRow.Controls.Add(BuildFooterInfo(), 0, 0);
        actionRow.Controls.Add(actions, 1, 0);
        root.Controls.Add(actionRow, 0, 1);

        _classConfigWorkspace = root;
        _macrosWorkspace.Dock = DockStyle.Fill;
        _macrosWorkspace.BackColor = UiTheme.SurfaceRaised;
        _macrosWorkspace.Margin = Padding.Empty;
        _macrosWorkspace.Visible = false;

        var workspaceHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.SurfaceRaised,
            Margin = Padding.Empty
        };
        workspaceHost.Controls.Add(_classConfigWorkspace);
        workspaceHost.Controls.Add(_macrosWorkspace);
        shell.Controls.Add(workspaceHost, 0, 1);
        return shell;
    }

    private Control BuildFooterInfo()
    {
        var info = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty
        };
        info.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        info.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _statusPill.Anchor = AnchorStyles.Left;
        _statusPill.Margin = new Padding(0, 0, 12, 0);
        _statusPill.UpdateState("就绪", StatusPillTone.Neutral);
        _statusLabel.Text = "点击刷新以加载项目插件的 class 目录";
        _statusLabel.TextChanged += (_, _) =>
        {
            SyncFooterStatusPill();
            _toolTip.SetToolTip(_statusPill, _statusLabel.Text);
        };
        _toolTip.SetToolTip(_statusPill, _statusLabel.Text);

        _pathLabel.AutoSize = false;
        _pathLabel.Dock = DockStyle.None;
        _pathLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _pathLabel.Height = UiTheme.Scale(this, 22);
        _pathLabel.ForeColor = UiTheme.Muted;
        _pathLabel.BackColor = Color.Transparent;
        _pathLabel.Font = UiTheme.CreateMonoFont(8.5F);
        _pathLabel.TextAlign = ContentAlignment.MiddleLeft;
        _pathLabel.AutoEllipsis = true;
        _pathLabel.Margin = Padding.Empty;
        _pathLabel.Text = "未加载";
        _pathLabel.TextChanged += (_, _) => _toolTip.SetToolTip(_pathLabel, _pathLabel.Text);
        _toolTip.SetToolTip(_pathLabel, _pathLabel.Text);

        info.Controls.Add(_statusPill, 0, 0);
        info.Controls.Add(_pathLabel, 1, 0);
        return info;
    }

    private void SyncFooterStatusPill()
    {
        var text = _statusLabel.Text;
        if (_dirty || text.Contains("未保存", StringComparison.Ordinal))
        {
            _statusPill.UpdateState("未保存修改", StatusPillTone.Warning);
        }
        else if (text.Contains("失败", StringComparison.Ordinal))
        {
            _statusPill.UpdateState("同步/保存异常", StatusPillTone.Danger);
        }
        else if (text.Contains("已保存", StringComparison.Ordinal))
        {
            _statusPill.UpdateState("已保存", StatusPillTone.Success);
        }
        else if (text.Contains("正在", StringComparison.Ordinal))
        {
            _statusPill.UpdateState("同步中…", StatusPillTone.Info);
        }
        else if (text.Contains("旧版", StringComparison.Ordinal) || text.Contains("未找到", StringComparison.Ordinal))
        {
            _statusPill.UpdateState("只读/未就绪", StatusPillTone.Warning);
        }
        else
        {
            _statusPill.UpdateState("可编辑", StatusPillTone.Accent);
        }
    }

    private const int PageStates = 0;
    private const int PageAuras = 1;
    private const int PageSpellCooldowns = 2;
    private const int PageItemCooldowns = 3;
    private const int PageEquippedItems = 4;
    private const int PageTalents = 5;
    private const int PageOverrides = 6;
    private const int PageCurrentQueue = 7;
    private const int PageTimeline = 8;
    private const int PageGroup = 9;
    private const int PageNameplates = 10;
    private const int PageSpellsList = 11;
    private const int PageItemsList = 12;

    private static IReadOnlyList<ConfigTreeNode> BuildConfigTreeNodes()
    {
        var statesNode = new ConfigTreeNode("group:states", "状态", isExpanded: true, tooltip: "单位与玩家状态像素字段");
        foreach (var category in ClassStateCatalog.TopCategories)
        {
            var display = ClassStateCatalog.GetCategoryDisplayName(category);
            statesNode.Children.Add(new ConfigTreeNode($"state:{category}", display, tooltip: $"状态 · {display}"));
        }

        var aurasNode = new ConfigTreeNode("group:auras", "光环", isExpanded: false, tooltip: "玩家/目标/焦点/首领光环监控");
        foreach (var (key, text) in AuraBuckets)
        {
            aurasNode.Children.Add(new ConfigTreeNode($"aura:{key}", text, tooltip: $"光环 · {text}"));
        }

        return
        [
            new ConfigTreeNode("section:primary", "专精配置", isSectionHeader: true),
            statesNode,
            aurasNode,
            new ConfigTreeNode($"page:{PageSpellCooldowns}", "技能冷却", tooltip: "专精技能冷却监控"),
            new ConfigTreeNode($"page:{PageItemCooldowns}", "物品冷却", tooltip: "专精物品冷却监控"),
            new ConfigTreeNode($"page:{PageEquippedItems}", EquippedItemLayout.Category, tooltip: "玩家当前装备槽位像素监控"),
            new ConfigTreeNode($"page:{PageTalents}", "天赋", tooltip: "天赋像素监控"),
            new ConfigTreeNode($"page:{PageOverrides}", "替换技", tooltip: "技能替换映射"),
            new ConfigTreeNode($"page:{PageCurrentQueue}", "技能列队", tooltip: "技能列队状态监控"),
            new ConfigTreeNode($"page:{PageTimeline}", "时间轴", tooltip: "正式服时间轴开关"),
            new ConfigTreeNode($"page:{PageGroup}", "队伍", tooltip: "队伍状态与光环监控"),
            new ConfigTreeNode($"page:{PageNameplates}", "姓名板", tooltip: "姓名板状态与光环监控"),
            new ConfigTreeNode("section:shared", "职业共用", isSectionHeader: true),
            new ConfigTreeNode($"page:{PageSpellsList}", "技能列表", tooltip: "当前职业 Lua 的 spellsList"),
            new ConfigTreeNode($"page:{PageItemsList}", "物品列表", tooltip: "当前职业 Lua 的 itemsList"),
            new ConfigTreeNode("section:macros", "宏", isSectionHeader: true),
            new ConfigTreeNode("macro:1", "静态宏", tooltip: "职业静态宏（每项占 1 槽）"),
            new ConfigTreeNode("macro:0", "动态宏", tooltip: "职业动态宏（每项占用 40 个团队点名槽位）"),
            new ConfigTreeNode("macro:2", "特殊宏", tooltip: "职业特殊宏（每项占 1 槽）")
        ];
    }

    private Control BuildSectionTabs()
    {
        var contentCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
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
            BackColor = UiTheme.SurfaceRaised,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        contentCard.Controls.Add(contentHost, 0, 0);

        _sectionPages =
        [
            BuildStatesPage(),
            BuildAurasPage(),
            WrapInDarkSectionCard(BuildSpellCooldownsPage()),
            WrapInDarkSectionCard(BuildItemCooldownsPage()),
            WrapInDarkSectionCard(BuildEquippedItemsPage()),
            WrapInDarkSectionCard(BuildTalentsPage()),
            WrapInDarkSectionCard(BuildOverridesPage()),
            WrapInDarkSectionCard(BuildCurrentQueuePage()),
            WrapInDarkSectionCard(BuildTimelinePage()),
            WrapInDarkSectionCard(BuildGroupPage()),
            WrapInDarkSectionCard(BuildNameplatesPage()),
            WrapInDarkSectionCard(BuildSpellsListPage()),
            WrapInDarkSectionCard(BuildItemsPage())
        ];
        foreach (var page in _sectionPages)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            page.BackColor = UiTheme.SurfaceRaised;
            page.Padding = new Padding(UiTheme.CardPadding);
            contentHost.Controls.Add(page);
        }

        return contentCard;
    }

    private void CommitActiveSectionBeforeSwitch()
    {
        if (_suppressUi || _editorTabIndex < 0)
        {
            return;
        }

        switch (_editorTabIndex)
        {
            case PageStates:
                _statesGrid.EndEdit();
                WriteBackStatesCategory(_lastStateCategory);
                break;
            case PageAuras:
                _aurasGrid.EndEdit();
                WriteBackAuras(_lastAuraBucket);
                break;
            case PageSpellCooldowns:
                _spellsGrid.EndEdit();
                WriteBackSpells();
                break;
            case PageItemCooldowns:
                _itemsGrid.EndEdit();
                WriteBackItems();
                break;
            case PageEquippedItems:
                _equippedItemsGrid.EndEdit();
                WriteBackEquippedItems();
                break;
            case PageTalents:
                _talentsGrid.EndEdit();
                break;
            case PageOverrides:
                _overridesGrid.EndEdit();
                break;
            case PageCurrentQueue:
                _currentGrid.EndEdit();
                break;
            case PageGroup:
                _groupAurasGrid.EndEdit();
                WriteBackGroup();
                break;
            case PageNameplates:
                _nameplateAurasGrid.EndEdit();
                WriteBackNameplates();
                break;
            case PageSpellsList:
                _spellsListGrid.EndEdit();
                WriteBackSpellsList();
                break;
            case PageItemsList:
                _itemsListGrid.EndEdit();
                WriteBackItemsList();
                break;
        }
    }

    private void ShowSectionPage(int index)
    {
        if (index < 0 || index >= _sectionPages.Length)
        {
            return;
        }

        if (_editorTabIndex == index)
        {
            return;
        }

        _editorTabIndex = index;
        for (var i = 0; i < _sectionPages.Length; i++)
        {
            var selected = i == index;
            _sectionPages[i].Visible = selected;
            if (selected)
            {
                _sectionPages[i].BringToFront();
                _sectionPages[i].PerformLayout();
            }
        }
    }

    private void NavigateConfigNode(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || _sectionPages.Length == 0)
        {
            return;
        }

        CommitActiveSectionBeforeSwitch();

        if (key.StartsWith("macro:", StringComparison.Ordinal)
            && int.TryParse(key["macro:".Length..], CultureInfo.InvariantCulture, out var macroIndex)
            && macroIndex is >= 0 and <= 2)
        {
            _showingMacros = true;
            _classConfigWorkspace.Visible = false;
            _macrosWorkspace.Visible = true;
            _macrosWorkspace.BringToFront();
            _macrosEditor?.SelectMacroSection(macroIndex);
            _sectionBreadcrumbLabel.Text = macroIndex switch
            {
                0 => "动态宏",
                1 => "静态宏",
                2 => "特殊宏",
                _ => "宏"
            };
            UpdateActiveClassSpecLabel();
            RefreshConfigTreeBadges();
            return;
        }

        _showingMacros = false;
        _macrosWorkspace.Visible = false;
        _classConfigWorkspace.Visible = true;
        _classConfigWorkspace.BringToFront();

        if (key.StartsWith("state:", StringComparison.Ordinal))
        {
            var category = key["state:".Length..];
            ShowSectionPage(PageStates);
            if (!string.Equals(category, _selectedStateCategory, StringComparison.Ordinal))
            {
                _selectedStateCategory = category;
                _lastStateCategory = category;
                ReloadStatesGrid();
            }
            _sectionBreadcrumbLabel.Text = $"状态  ›  {ClassStateCatalog.GetCategoryDisplayName(category)}";
        }
        else if (key.StartsWith("aura:", StringComparison.Ordinal))
        {
            var bucketKey = key["aura:".Length..];
            ShowSectionPage(PageAuras);
            if (!string.Equals(bucketKey, _lastAuraBucket, StringComparison.Ordinal))
            {
                _lastAuraBucket = bucketKey;
                _suppressUi = true;
                try
                {
                    FillAurasGrid();
                }
                finally
                {
                    _suppressUi = false;
                }
            }
            var bucketTitle = AuraBuckets.FirstOrDefault(b => string.Equals(b.Key, bucketKey, StringComparison.Ordinal)).Text ?? bucketKey;
            _sectionBreadcrumbLabel.Text = $"光环  ›  {bucketTitle}";
        }
        else if (key.StartsWith("page:", StringComparison.Ordinal)
            && int.TryParse(key["page:".Length..], CultureInfo.InvariantCulture, out var pageIndex)
            && pageIndex >= 0 && pageIndex < _sectionPages.Length)
        {
            ShowSectionPage(pageIndex);
            _sectionBreadcrumbLabel.Text = pageIndex switch
            {
                PageSpellCooldowns => "技能冷却",
                PageItemCooldowns => "物品冷却",
                PageEquippedItems => EquippedItemLayout.Category,
                PageTalents => "天赋",
                PageOverrides => "替换技",
                PageCurrentQueue => "技能列队",
                PageTimeline => "时间轴",
                PageGroup => "队伍",
                PageNameplates => "姓名板",
                PageSpellsList => "技能列表",
                PageItemsList => "物品列表",
                _ => "配置"
            };
        }

        UpdateActiveClassSpecLabel();
        RefreshConfigTreeBadges();
    }

    private void UpdateActiveClassSpecLabel()
    {
        if (_currentClassId is not { } classId)
        {
            _activeClassSpecLabel.Text = string.Empty;
            return;
        }

        var className = _classItems.FirstOrDefault(x => x.ClassId == classId)?.Name ?? $"职业{classId}";
        if (_showingMacros)
        {
            _activeClassSpecLabel.Text = $"{className} · 职业宏";
            return;
        }

        var specName = _currentSpecId is { } specId
            ? _specItems.FirstOrDefault(x => x.Id == specId)?.Name
            : null;
        _activeClassSpecLabel.Text = string.IsNullOrWhiteSpace(specName)
            ? className
            : $"{className} · {specName}";
    }

    private void RefreshConfigTreeBadges()
    {
        var badges = new Dictionary<string, (string? Text, bool Accent)>(StringComparer.Ordinal);
        if (_currentSpec is { } spec)
        {
            var totalStates = 0;
            foreach (var category in ClassStateCatalog.TopCategories)
            {
                int count;
                if (_editorTabIndex == PageStates && string.Equals(category, _selectedStateCategory, StringComparison.Ordinal))
                {
                    count = CountNonEmptyGridRows(_statesGrid, "Name");
                }
                else
                {
                    var storageCategory = ClassStateCatalog.GetStorageCategory(category);
                    IEnumerable<string> names = spec.NestedStates
                        ? spec.CategorizedStates.GetValueOrDefault(storageCategory) ?? []
                        : spec.FlatStates;
                    count = names.Count(name => ClassStateCatalog.IsInCategory(name, category) && !IsHiddenStateName(name));
                }

                totalStates += count;
                if (count > 0)
                {
                    badges[$"state:{category}"] = (count.ToString(CultureInfo.InvariantCulture), false);
                }
            }

            if (totalStates > 0)
            {
                badges["group:states"] = (totalStates.ToString(CultureInfo.InvariantCulture), false);
            }

            var totalAuras = 0;
            foreach (var (bucketKey, _) in AuraBuckets)
            {
                int count;
                if (bucketKey == PlayerHarmfulBucket)
                {
                    count = _editorTabIndex == PageAuras && _lastAuraBucket == PlayerHarmfulBucket
                        ? _playerDebuffBoxes.Count(b => b.RemainingDuration.Checked || b.TotalDuration.Checked || b.IsPlayer.Checked)
                        : spec.PlayerDebuffs.Count;
                }
                else if (_editorTabIndex == PageAuras && string.Equals(bucketKey, _lastAuraBucket, StringComparison.Ordinal))
                {
                    count = CountNonEmptyAuraRows();
                }
                else
                {
                    count = ResolveAuraList(bucketKey).Count;
                }

                totalAuras += count;
                if (count > 0)
                {
                    badges[$"aura:{bucketKey}"] = (count.ToString(CultureInfo.InvariantCulture), false);
                }
            }

            if (totalAuras > 0)
            {
                badges["group:auras"] = (totalAuras.ToString(CultureInfo.InvariantCulture), false);
            }

            var spellCooldownCount = _editorTabIndex == PageSpellCooldowns
                ? CountNonEmptyGridRows(_spellsGrid, "SpellId", "Name")
                : spec.Spells.Count;
            if (spellCooldownCount > 0)
            {
                badges[$"page:{PageSpellCooldowns}"] = (spellCooldownCount.ToString(CultureInfo.InvariantCulture), false);
            }

            var itemCooldownCount = _editorTabIndex == PageItemCooldowns
                ? CountNonEmptyGridRows(_itemsGrid, "ItemId", "Name")
                : spec.Items.Count;
            if (itemCooldownCount > 0)
            {
                badges[$"page:{PageItemCooldowns}"] = (itemCooldownCount.ToString(CultureInfo.InvariantCulture), false);
            }

            var equippedCount = _editorTabIndex == PageEquippedItems
                ? CountEnabledEquippedItemRows()
                : spec.EquippedItems.Count;
            if (equippedCount > 0)
            {
                badges[$"page:{PageEquippedItems}"] = (equippedCount.ToString(CultureInfo.InvariantCulture), false);
            }

            var talentsCount = _editorTabIndex == PageTalents
                ? CountNonEmptyGridRows(_talentsGrid, "SpellId", "Name")
                : spec.Talents.Count;
            var hasTraits = _editorTabIndex == PageTalents
                ? (_traitsSpentBox.Checked || _traitsRanksBox.Checked)
                : spec.Traits is { HasAny: true };
            if (talentsCount > 0)
            {
                badges[$"page:{PageTalents}"] = (talentsCount.ToString(CultureInfo.InvariantCulture), false);
            }
            else if (hasTraits)
            {
                badges[$"page:{PageTalents}"] = ("开", true);
            }

            var overridesCount = _editorTabIndex == PageOverrides
                ? CountNonEmptyGridRows(_overridesGrid, "Name", "OriginalId")
                : spec.Overrides.Count;
            if (overridesCount > 0)
            {
                badges[$"page:{PageOverrides}"] = (overridesCount.ToString(CultureInfo.InvariantCulture), false);
            }

            var currentQueueCount = _editorTabIndex == PageCurrentQueue
                ? CountNonEmptyGridRows(_currentGrid, "Identifier")
                : spec.Current.Count;
            if (currentQueueCount > 0)
            {
                badges[$"page:{PageCurrentQueue}"] = (currentQueueCount.ToString(CultureInfo.InvariantCulture), false);
            }

            if (!IsForever && (_editorTabIndex == PageTimeline ? _timelineEnabledBox.Checked : spec.Timeline == true))
            {
                badges[$"page:{PageTimeline}"] = ("开", true);
            }

            var groupEnabled = _editorTabIndex == PageGroup ? _groupEnabledBox.Checked : spec.Group is not null;
            if (groupEnabled)
            {
                var auraCount = _editorTabIndex == PageGroup
                    ? CountNonEmptyGridRows(_groupAurasGrid, "Name", "SpellId", "SpellIds")
                    : spec.Group?.Auras.Count ?? 0;
                badges[$"page:{PageGroup}"] = (auraCount > 0 ? $"开·{auraCount}" : "开", true);
            }

            var nameplateEnabled = _editorTabIndex == PageNameplates ? _nameplateEnabledBox.Checked : spec.Nameplates is not null;
            if (nameplateEnabled)
            {
                var auraCount = _editorTabIndex == PageNameplates
                    ? CountNonEmptyGridRows(_nameplateAurasGrid, "Name", "SpellId", "SpellIds")
                    : spec.Nameplates?.Auras.Count ?? 0;
                badges[$"page:{PageNameplates}"] = (auraCount > 0 ? $"开·{auraCount}" : "开", true);
            }
        }

        if (_currentDocument is { } doc)
        {
            var spellsListCount = _editorTabIndex == PageSpellsList ? _spellsListGrid.Rows.Count : doc.SpellsList.Count;
            if (spellsListCount > 0)
            {
                badges[$"page:{PageSpellsList}"] = (spellsListCount.ToString(CultureInfo.InvariantCulture), false);
            }

            var itemsListCount = _editorTabIndex == PageItemsList ? _itemsListGrid.Rows.Count : doc.ItemsList.Count;
            if (itemsListCount > 0)
            {
                badges[$"page:{PageItemsList}"] = (itemsListCount.ToString(CultureInfo.InvariantCulture), false);
            }
        }

        if (_macrosEditor is not null)
        {
            var (dynamicCount, staticCount, specialCount, _) = _macrosEditor.GetMacroCounts();
            if (staticCount > 0)
            {
                badges["macro:1"] = (staticCount.ToString(CultureInfo.InvariantCulture), false);
            }
            if (dynamicCount > 0)
            {
                badges["macro:0"] = (dynamicCount.ToString(CultureInfo.InvariantCulture), false);
            }
            if (specialCount > 0)
            {
                badges["macro:2"] = (specialCount.ToString(CultureInfo.InvariantCulture), false);
            }
        }

        _configTree.UpdateBadges(badges);
    }

    private static int CountNonEmptyGridRows(DataGridView grid, params string[] columnNames)
    {
        var count = 0;
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            foreach (var col in columnNames)
            {
                if (grid.Columns.Contains(col) && !string.IsNullOrWhiteSpace(row.Cells[col].Value?.ToString()))
                {
                    count++;
                    break;
                }
            }
        }

        return count;
    }

    private int CountNonEmptyAuraRows()
        => CountNonEmptyGridRows(_aurasGrid, "Name", "SpellId", "SpellIds");

    private static UiCardPanel WrapInDarkSectionCard(Control content)
    {
        var card = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            FillColor = UiTheme.Surface
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.Dock = DockStyle.Fill;
        content.Margin = Padding.Empty;
        card.Controls.Add(content, 0, 0);
        return card;
    }

    private Control BuildTalentsPage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var traitsPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        var traitsRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _traitsSpentBox.Text = "天赋树花费 (spent，3 格)";
        _traitsSpentBox.AutoSize = true;
        _traitsSpentBox.Margin = new Padding(0, 4, 18, 4);
        UiTheme.StyleCheckBox(_traitsSpentBox, UiTheme.Surface);
        _traitsSpentBox.CheckedChanged += (_, _) => HandleTraitsOptionChanged();

        _traitsRanksBox.Text = "全部天赋点数 (ranks，每项 3 格)";
        _traitsRanksBox.AutoSize = true;
        _traitsRanksBox.Margin = new Padding(0, 4, 0, 4);
        UiTheme.StyleCheckBox(_traitsRanksBox, UiTheme.Surface);
        _traitsRanksBox.CheckedChanged += (_, _) => HandleTraitsOptionChanged();

        traitsRow.Controls.Add(_traitsSpentBox);
        traitsRow.Controls.Add(_traitsRanksBox);
        traitsPanel.Controls.Add(traitsRow, 0, 0);
        traitsPanel.Controls.Add(CreateFieldCaption("无限服 traits：启用后先占 1 格输出总天赋数用于定位像素；spent 占 3 格，ranks 按总天赋数×3 格输出（法术 ID 2 格 + 花费 1 格）。"), 0, 1);
        _traitsOptionsPanel = traitsPanel;
        panel.Controls.Add(traitsPanel, 0, 0);

        _talentsSearchBox.PlaceholderText = "搜索法术 ID 或名称";
        _talentsSearchBox.TextChanged += (_, _) => ApplyTalentsFilter();
        var talentsSearchField = new UiRoundedTextField(_talentsSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 4)
        };
        panel.Controls.Add(talentsSearchField, 0, 1);
        panel.Controls.Add(CreateFieldCaption("每个天赋占用一个像素，已学习为 1，未学习为 0。"), 0, 2);

        ConfigureGrid(_talentsGrid, "class-config-talents");
        _talentsGrid.Columns.Add(CreateSpellIconColumn(43));
        _talentsGrid.Columns.Add(CreateSpellTextColumn("Name", "名称", 180, fill: true));
        _talentsGrid.Columns.Add(CreateSpellTextColumn("SpellId", "法术 ID", 120));
        _talentsGrid.Columns.Add(CreateDeleteColumn());
        _talentsGrid.CellContentClick += HandleDeleteClick;
        _talentsGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _talentsGrid.Rows.Count)
                UpdateSpellGridIcon(_talentsGrid.Rows[e.RowIndex]);
        };
        _talentsGrid.UserAddedRow += (_, _) => MarkDirty();
        _talentsGrid.DataError += (_, e) => e.ThrowException = false;
        panel.Controls.Add(_talentsGrid, 0, 3);
        panel.Controls.Add(BuildMoveButtons(_talentsGrid, UiTheme.Surface), 0, 4);
        return panel;
    }

    private TraitsConfig? ReadTraitsConfig()
    {
        var config = new TraitsConfig(_traitsSpentBox.Checked, _traitsRanksBox.Checked);
        return config.HasAny ? config : null;
    }

    private void HandleTraitsOptionChanged()
    {
        if (_suppressUi || _currentSpec is null) return;
        _currentSpec.Traits = ReadTraitsConfig();
        MarkDirty();
    }

    private Control BuildOverridesPage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.Controls.Add(CreateFieldCaption("未替换或未命中时返回 0，命中目标返回对应列号 1–5；空位保留序号，名称和原始 ID 均不能重复。"), 0, 0);
        ConfigureGrid(_overridesGrid, "class-config-overrides");
        _overridesGrid.Columns.Add(CreateSpellTextColumn("Name", "名称", 180, fill: true));
        _overridesGrid.Columns.Add(CreateSpellTextColumn("OriginalId", "原始ID(0)", 120));
        for (var slot = 1; slot <= OverrideSpellLayout.TargetCount; slot++)
            _overridesGrid.Columns.Add(CreateSpellTextColumn($"Target{slot}", $"目标ID({slot})", 120));
        _overridesGrid.Columns.Add(CreateDeleteColumn());
        _overridesGrid.CellContentClick += HandleDeleteClick;
        _overridesGrid.CellValueChanged += (_, _) => MarkDirty();
        _overridesGrid.UserAddedRow += (_, _) => MarkDirty();
        _overridesGrid.DataError += (_, e) => e.ThrowException = false;
        _overridesGrid.Dock = DockStyle.Fill;
        panel.Controls.Add(_overridesGrid, 0, 1);
        return panel;
    }

    private Control BuildCurrentQueuePage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.Controls.Add(CreateFieldCaption("技能列队：输入技能 ID 或名称，列队中为 1。"), 0, 0);
        ConfigureGrid(_currentGrid, "class-config-current");
        _currentGrid.Columns.Add(CreateSpellTextColumn("Identifier", "技能 ID 或名称", 150, fill: true));
        _currentGrid.Columns.Add(CreateDeleteColumn());
        _currentGrid.CellContentClick += HandleDeleteClick;
        _currentGrid.CellValueChanged += (_, _) => MarkDirty();
        _currentGrid.UserAddedRow += (_, _) => MarkDirty();
        _currentGrid.DataError += (_, e) => e.ThrowException = false;
        _currentGrid.Dock = DockStyle.Fill;
        panel.Controls.Add(_currentGrid, 0, 1);
        return panel;
    }

    private Control BuildStatesPage()
    {
        var panel = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.SurfaceRaised,
            FillColor = UiTheme.Surface
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        ConfigureGrid(_statesGrid, "class-config-states");
        _statesGrid.EditMode = DataGridViewEditMode.EditProgrammatically;
        _stateNameColumn.Name = "Name";
        _stateNameColumn.HeaderText = "状态名";
        _stateNameColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        _stateNameColumn.DisplayMember = nameof(ClassStateCatalog.StateOption.Display);
        _stateNameColumn.ValueMember = nameof(ClassStateCatalog.StateOption.Name);
        _stateNameColumn.FlatStyle = FlatStyle.Flat;
        _stateNameColumn.DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton;
        _statesGrid.Columns.Add(_stateNameColumn);
        _statesGrid.Columns.Add(CreateDeleteColumn());
        _statesGrid.CellPainting += (_, e) =>
        {
            if (e.RowIndex >= 0
                && e.ColumnIndex >= 0
                && _statesGrid.Columns[e.ColumnIndex].Name == "Name")
            {
                UiTheme.PaintDataGridViewComboBoxCell(_statesGrid, e);
            }
        };
        _statesGrid.CellClick += OnStatesGridCellClick;
        _statesGrid.KeyDown += OnStatesGridKeyDown;
        _statesGrid.CellContentClick += HandleDeleteClick;
        _statesGrid.CellValueChanged += (_, _) => MarkDirty();
        _statesGrid.UserAddedRow += (_, _) => MarkDirty();
        _statesGrid.DataError += (_, e) => e.ThrowException = false;
        _statesGrid.Disposed += (_, _) => CloseStateComboDropDown();
        panel.Controls.Add(_statesGrid, 0, 0);
        panel.Controls.Add(BuildMoveButtons(_statesGrid, UiTheme.Surface), 0, 1);
        return panel;
    }

    private Control BuildItemsPage()
    {
        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var leftColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 5, 0),
            Padding = new Padding(0)
        };
        leftColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        leftColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var searchCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        searchCard.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "搜索",
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Bold, GraphicsUnit.Point),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            Padding = new Padding(8, 0, 0, 0)
        }, 0, 0);

        _itemsListSearchBox.PlaceholderText = "itemId、索引或名称";
        _itemsListSearchBox.TextChanged += (_, _) => ApplyItemsListFilter();
        searchCard.Controls.Add(new UiRoundedTextField(_itemsListSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        leftColumn.Controls.Add(searchCard, 0, 0);

        var currentListCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        currentListCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        currentListCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        currentListCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var currentListHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        currentListHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        currentListHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var currentListTitle = CreateCardTitle("物品列表");
        currentListTitle.AutoSize = true;
        currentListTitle.Dock = DockStyle.None;
        currentListTitle.Anchor = AnchorStyles.Left;
        currentListHeader.Controls.Add(currentListTitle, 0, 0);
        var hint = CreateFieldCaption("来自当前职业 Lua 的 itemsList。");
        hint.TextAlign = ContentAlignment.MiddleRight;
        currentListHeader.Controls.Add(hint, 1, 0);
        currentListCard.Controls.Add(currentListHeader, 0, 0);

        ConfigureGrid(_itemsListGrid, "class-config-items-list");
        _itemsListGrid.AllowUserToAddRows = false;
        _itemsListGrid.CellContentClick += HandleItemsListCellContentClick;
        _itemsListGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _itemsListGrid.Rows.Count)
            {
                UpdateItemGridIcon(_itemsListGrid.Rows[e.RowIndex]);
            }
        };
        _itemsListGrid.DataError += (_, e) => e.ThrowException = false;
        _itemsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ItemId",
            HeaderText = "itemId",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Index",
            HeaderText = "索引",
            Width = 72,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemsListGrid.Columns.Add(CreateSpellIconColumn());
        _itemsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "名称",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemsListGrid.Columns.Add(CreateAddToCooldownColumn());
        _itemsListGrid.Columns.Add(CreateDeleteColumn());
        currentListCard.Controls.Add(_itemsListGrid, 0, 1);
        leftColumn.Controls.Add(currentListCard, 0, 1);
        split.Controls.Add(leftColumn, 0, 0);

        var rightColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(5, 0, 0, 0),
            Padding = new Padding(0)
        };
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        filterCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        filterCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        filterCard.Controls.Add(CreateCardTitle("筛选", 8), 0, 0);
        _itemDatabaseFilterBox.PlaceholderText = "itemId 或名称";
        _itemDatabaseFilterBox.TextChanged += (_, _) => ScheduleItemDatabaseFilter();
        filterCard.Controls.Add(new UiRoundedTextField(_itemDatabaseFilterBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        rightColumn.Controls.Add(filterCard, 0, 0);

        var databaseListCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        databaseListCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        databaseListCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        databaseListCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var databaseHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        databaseHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        databaseHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        databaseHeader.Controls.Add(CreateCardTitle("物品数据库"), 0, 0);
        _itemDatabaseStatusLabel.Dock = DockStyle.Fill;
        _itemDatabaseStatusLabel.ForeColor = UiTheme.Muted;
        _itemDatabaseStatusLabel.BackColor = Color.Transparent;
        _itemDatabaseStatusLabel.TextAlign = ContentAlignment.MiddleRight;
        _itemDatabaseStatusLabel.Margin = new Padding(0);
        databaseHeader.Controls.Add(_itemDatabaseStatusLabel, 1, 0);
        databaseListCard.Controls.Add(databaseHeader, 0, 0);

        ConfigureGrid(_itemDatabaseGrid, "class-config-item-database");
        _itemDatabaseGrid.AllowUserToAddRows = false;
        _itemDatabaseGrid.ReadOnly = true;
        _itemDatabaseGrid.VirtualMode = true;
        _itemDatabaseGrid.EditMode = DataGridViewEditMode.EditProgrammatically;
        _itemDatabaseGrid.RowCount = 0;
        _itemDatabaseGrid.CellValueNeeded += OnItemDatabaseCellValueNeeded;
        _itemDatabaseGrid.CellContentClick += OnItemDatabaseCellContentClick;
        _itemDatabaseGrid.Scroll += OnItemDatabaseScroll;
        _itemDatabaseGrid.Columns.Add(CreateSpellIconColumn());
        _itemDatabaseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ItemId",
            HeaderText = "itemId",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemDatabaseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "名称",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemDatabaseGrid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = "Add",
            HeaderText = "添加至列表",
            Text = "添加至列表",
            UseColumnTextForButtonValue = true,
            Width = 134,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemDatabaseGrid.HandleCreated += (_, _) => RefreshItemDatabase();
        databaseListCard.Controls.Add(_itemDatabaseGrid, 0, 1);
        rightColumn.Controls.Add(databaseListCard, 0, 1);

        _itemDatabaseFilterTimer.Tick += async (_, _) =>
        {
            _itemDatabaseFilterTimer.Stop();
            await ApplyItemDatabaseFilterAsync();
        };

        split.Controls.Add(rightColumn, 1, 0);
        UiTheme.ConfigureResponsiveSplit(split);
        return split;
    }

    private Control BuildAurasPage()
    {
        var panel = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.SurfaceRaised,
            FillColor = UiTheme.Surface
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        ConfigureGrid(_aurasGrid, "class-config-auras");
        _aurasGrid.Columns.Add(CreateSpellIconColumn());
        _aurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "名称", Width = 160 });
        _aurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SpellId", HeaderText = "spellId", Width = 110 });
        _aurasGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellIds",
            HeaderText = "spellIds（逗号分隔）",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        _aurasGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _aurasGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "IsPlayer",
            HeaderText = "玩家施放",
            Width = 90
        });
        _aurasGrid.Columns.Add(CreateSpellCheckColumn("MaxApps", "显示层数", 90));
        _aurasGrid.Columns.Add(CreateDeleteColumn());
        _aurasGrid.CellContentClick += HandleDeleteClick;
        _aurasGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _aurasGrid.Rows.Count
                && e.ColumnIndex >= 0
                && _aurasGrid.Columns[e.ColumnIndex].Name is "Name" or "SpellId" or "SpellIds")
            {
                UpdateAuraGridIcon(_aurasGrid.Rows[e.RowIndex]);
            }
        };
        _aurasGrid.UserAddedRow += (_, _) => MarkDirty();
        var content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        _playerDebuffPanel = BuildPlayerDebuffPanel();
        _playerDebuffPanel.Visible = false;
        content.Controls.Add(_aurasGrid);
        content.Controls.Add(_playerDebuffPanel);
        panel.Controls.Add(content, 0, 0);
        _auraMoveButtons = BuildMoveButtons(_aurasGrid, UiTheme.Surface);
        panel.Controls.Add(_auraMoveButtons, 0, 1);
        return panel;
    }

    private Control BuildPlayerDebuffPanel()
    {
        var panel = new UiThemedFlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = UiTheme.Surface,
            Padding = new Padding(8),
            Margin = Padding.Empty
        };
        for (var i = 0; i < _playerDebuffBoxes.Length; i++)
        {
            var slotLabel = PlayerDebuffLayout.SlotLabel(i + 1);
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.Surface };
            row.Controls.Add(new Label
            {
                Text = slotLabel,
                AutoSize = true,
                ForeColor = UiTheme.Text,
                Margin = new Padding(4, 8, 12, 8)
            });
            CheckBox AddCheckBox(string label)
            {
                var box = new CheckBox
                {
                    Text = label,
                    AccessibleName = $"{slotLabel} {label}",
                    Margin = new Padding(4, 8, 12, 8)
                };
                UiTheme.StyleCheckBox(box, UiTheme.Surface);
                box.CheckedChanged += (_, _) => MarkDirty();
                row.Controls.Add(box);
                return box;
            }

            _playerDebuffBoxes[i] = (AddCheckBox(PlayerDebuffLayout.RemainingLabel),
                AddCheckBox(PlayerDebuffLayout.TotalLabel), AddCheckBox("是否玩家施放"));
            panel.Controls.Add(row);
        }
        panel.Controls.Add(new Label
        {
            Text = "启用剩余时间或最大时间时，自动附带输出该槽位图标顶部（两格 RGB24）。",
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            Margin = new Padding(4, 8, 4, 4)
        });
        return panel;
    }

    private Control BuildSpellCooldownsPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var spellSearchCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        spellSearchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        spellSearchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        spellSearchCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        spellSearchCard.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "搜索",
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Bold, GraphicsUnit.Point),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            Padding = new Padding(8, 0, 0, 0)
        }, 0, 0);

        _spellsSearchBox.PlaceholderText = "spellId 或名称";
        _spellsSearchBox.TextChanged += (_, _) => ApplySpellsFilter();
        spellSearchCard.Controls.Add(new UiRoundedTextField(_spellsSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        page.Controls.Add(spellSearchCard, 0, 0);

        var spellCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        spellCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        spellCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        spellCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var spellHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        spellHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        spellHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var spellTitle = CreateCardTitle("技能冷却");
        spellTitle.AutoSize = true;
        spellTitle.Dock = DockStyle.None;
        spellTitle.Anchor = AnchorStyles.Left;
        spellHeader.Controls.Add(spellTitle, 0, 0);
        var textureOrderHint = CreateFieldCaption(
            "显示充能时连续占 3 格：冷却 → 充能冷却 → 充能数。");
        textureOrderHint.TextAlign = ContentAlignment.MiddleRight;
        spellHeader.Controls.Add(textureOrderHint, 1, 0);
        spellCard.Controls.Add(spellHeader, 0, 0);

        ConfigureGrid(_spellsGrid, "class-config-spells");
        // 冷却技能表：图标 ×0.8，法术 ID/计数开关/强制已学/法术书中 ×0.9；名称仍为唯一 Fill。
        _spellsGrid.Columns.Add(CreateSpellIconColumn(43));
        _spellsGrid.Columns.Add(CreateSpellTextColumn("Name", "名称", 160, fill: true));
        _spellsGrid.Columns.Add(CreateSpellTextColumn("SpellId", "法术 ID", 108));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("Charge", "显示充能", 99));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("CastCount", "显示施法次数", 110));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("ShowDuration", "显示总冷却", 110));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("ForcedKnown", "强制已学", 99));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("InSpellBook", "法术书中", 99));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("UseSpellName", "使用名称", 99));
        _spellsGrid.Columns.Add(CreateDeleteColumn());
        _spellsGrid.CellContentClick += HandleDeleteClick;
        _spellsGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _spellsGrid.Rows.Count)
            {
                UpdateSpellGridIcon(_spellsGrid.Rows[e.RowIndex]);
            }
        };
        _spellsGrid.UserAddedRow += (_, _) => MarkDirty();
        _spellsGrid.DataError += (_, e) => e.ThrowException = false;
        spellCard.Controls.Add(_spellsGrid, 0, 1);
        page.Controls.Add(spellCard, 0, 1);
        page.Controls.Add(BuildMoveButtons(_spellsGrid, UiTheme.Surface), 0, 2);
        return page;
    }

    private Control BuildItemCooldownsPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var searchCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        searchCard.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "搜索",
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Bold, GraphicsUnit.Point),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            Padding = new Padding(8, 0, 0, 0)
        }, 0, 0);

        _itemsSearchBox.PlaceholderText = "itemId 或名称";
        _itemsSearchBox.TextChanged += (_, _) => ApplyItemsFilter();
        searchCard.Controls.Add(new UiRoundedTextField(_itemsSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        page.Controls.Add(searchCard, 0, 0);

        var itemCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        itemCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        itemCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        itemCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var itemHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        itemHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        itemHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var itemTitle = CreateCardTitle("物品冷却");
        itemTitle.AutoSize = true;
        itemTitle.Dock = DockStyle.None;
        itemTitle.Anchor = AnchorStyles.Left;
        itemHeader.Controls.Add(itemTitle, 0, 0);
        var itemHint = CreateFieldCaption("名称可改为业务别名；图标始终按 itemId 匹配。");
        itemHint.TextAlign = ContentAlignment.MiddleRight;
        itemHeader.Controls.Add(itemHint, 1, 0);
        itemCard.Controls.Add(itemHeader, 0, 0);

        ConfigureGrid(_itemsGrid, "class-config-items");
        _itemsGrid.CellContentClick += HandleDeleteClick;
        _itemsGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _itemsGrid.Rows.Count)
            {
                UpdateItemGridIcon(_itemsGrid.Rows[e.RowIndex]);
            }
        };
        _itemsGrid.UserAddedRow += (_, _) => MarkDirty();
        _itemsGrid.DataError += (_, e) => e.ThrowException = false;
        _itemsGrid.Columns.Add(CreateSpellIconColumn());
        _itemsGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ItemId",
            HeaderText = "itemId",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemsGrid.Columns.Add(CreateSpellTextColumn("Name", "名称", 160, fill: true));
        _itemsGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _itemsGrid.Columns.Add(CreateSpellCheckColumn("IsEquipped", "是否装备中", 110));
        _itemsGrid.Columns.Add(CreateDeleteColumn());
        itemCard.Controls.Add(_itemsGrid, 0, 1);
        page.Controls.Add(itemCard, 0, 1);
        return page;
    }

    private Control BuildEquippedItemsPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var card = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(12, 0, 12, 0)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = CreateCardTitle(EquippedItemLayout.Category);
        title.AutoSize = true;
        title.Dock = DockStyle.None;
        title.Anchor = AnchorStyles.Left;
        header.Controls.Add(title, 0, 0);

        _equippedItemsPixelSummary.Dock = DockStyle.Fill;
        _equippedItemsPixelSummary.ForeColor = UiTheme.Muted;
        _equippedItemsPixelSummary.BackColor = Color.Transparent;
        _equippedItemsPixelSummary.TextAlign = ContentAlignment.MiddleLeft;
        _equippedItemsPixelSummary.Padding = new Padding(12, 0, 12, 0);
        header.Controls.Add(_equippedItemsPixelSummary, 1, 0);

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(0, 8, 0, 8)
        };
        var selectAllButton = UiTheme.CreateButton("全选", UiTheme.ButtonKind.Secondary);
        var clearAllButton = UiTheme.CreateButton("全部取消", UiTheme.ButtonKind.Secondary);
        selectAllButton.Margin = new Padding(0, 0, 8, 0);
        clearAllButton.Margin = Padding.Empty;
        selectAllButton.Click += (_, _) => SetAllEquippedItems(true);
        clearAllButton.Click += (_, _) => SetAllEquippedItems(false);
        actions.Controls.Add(selectAllButton);
        actions.Controls.Add(clearAllButton);
        header.Controls.Add(actions, 2, 0);
        card.Controls.Add(header, 0, 0);

        ConfigureGrid(_equippedItemsGrid, "class-config-equipped-items");
        _equippedItemsGrid.AllowUserToAddRows = false;
        _equippedItemsGrid.AllowUserToDeleteRows = false;
        _equippedItemsGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_equippedItemsGrid.IsCurrentCellDirty)
            {
                _equippedItemsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _equippedItemsGrid.CellValueChanged += (_, e) =>
        {
            if (_suppressUi || e.RowIndex < 0 || e.RowIndex >= _equippedItemsGrid.Rows.Count)
            {
                return;
            }

            UpdateEquippedItemsPixelSummary();
            MarkDirty();
        };
        _equippedItemsGrid.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }

            if (_equippedItemsGrid.Columns[e.ColumnIndex].Name != "EnchantInfo")
            {
                return;
            }

            var slot = e.RowIndex + 1;
            if (EquippedItemLayout.SupportsEnchantInfo(slot))
            {
                return;
            }

            e.PaintBackground(e.CellBounds, true);
            TextRenderer.DrawText(
                e.Graphics!,
                "—",
                _equippedItemsGrid.Font,
                e.CellBounds,
                UiTheme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            e.Handled = true;
        };
        _equippedItemsGrid.DataError += (_, e) => e.ThrowException = false;

        var slotColumn = new DataGridViewTextBoxColumn
        {
            Name = "Slot",
            HeaderText = "槽位",
            Width = 64,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        slotColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _equippedItemsGrid.Columns.Add(slotColumn);

        var nameColumn = CreateSpellTextColumn("SlotName", "部位", 120, fill: true);
        nameColumn.ReadOnly = true;
        _equippedItemsGrid.Columns.Add(nameColumn);
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("ItemId", "物品ID (2格)", 104));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("Cooldown", "冷却 (1格)", 92));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("ItemType", "类型 (1格)", 92));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("ItemSubType", "子类型 (1格)", 104));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("SetId", "套装ID (2格)", 104));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("EnchantInfo", "临时附魔 (2格)", 114));

        card.Controls.Add(_equippedItemsGrid, 0, 1);
        page.Controls.Add(card, 0, 0);

        var hint = CreateFieldCaption(
            "物品ID / 套装ID / 临时附魔(秒) 各占 2 格 RGB24 像素；冷却占 1 格（不可使用或空槽为 255）；类型 / 子类型按 ItemType classID / subclassID 各占 1 格（空槽为 255）；临时附魔仅主手(16)/副手(17)可用。");
        hint.Dock = DockStyle.Fill;
        hint.Padding = new Padding(4, 8, 4, 2);
        page.Controls.Add(hint, 0, 1);

        return page;
    }

    private void FillEquippedItemsGrid()
    {
        var previousSuppress = _suppressUi;
        _suppressUi = true;
        try
        {
            _equippedItemsGrid.Rows.Clear();
            var slots = _currentSpec?.EquippedItems;
            for (var slot = 1; slot <= EquippedItemLayout.SlotCount; slot++)
            {
                var config = slots is not null && slots.TryGetValue(slot, out var existing)
                    ? EquippedItemLayout.Normalize(slot, existing)
                    : default;
                var rowIndex = _equippedItemsGrid.Rows.Add(
                    slot.ToString(CultureInfo.InvariantCulture),
                    EquippedItemLayout.SlotName(slot),
                    config.ItemId,
                    config.Cooldown,
                    config.ItemType,
                    config.ItemSubType,
                    config.SetId,
                    config.EnchantInfo);
                var row = _equippedItemsGrid.Rows[rowIndex];
                row.Tag = slot;
                if (!EquippedItemLayout.SupportsEnchantInfo(slot))
                {
                    row.Cells["EnchantInfo"].ReadOnly = true;
                    row.Cells["EnchantInfo"].Value = false;
                }
            }

            _equippedItemsGrid.Enabled = _currentSpec is not null;
            UpdateEquippedItemsPixelSummary();
        }
        finally
        {
            _suppressUi = previousSuppress;
        }
    }

    private void SetAllEquippedItems(bool enabled)
    {
        if (_currentSpec is null)
        {
            return;
        }

        var previousSuppress = _suppressUi;
        _suppressUi = true;
        try
        {
            foreach (DataGridViewRow row in _equippedItemsGrid.Rows)
            {
                var slot = row.Tag is int s ? s : row.Index + 1;
                row.Cells["ItemId"].Value = enabled;
                row.Cells["Cooldown"].Value = enabled;
                row.Cells["ItemType"].Value = enabled;
                row.Cells["ItemSubType"].Value = enabled;
                row.Cells["SetId"].Value = enabled;
                row.Cells["EnchantInfo"].Value = enabled && EquippedItemLayout.SupportsEnchantInfo(slot);
            }
            UpdateEquippedItemsPixelSummary();
        }
        finally
        {
            _suppressUi = previousSuppress;
        }

        MarkDirty();
    }

    private Dictionary<int, EquippedItemSlot> ReadEquippedItemsFromGrid()
    {
        var result = new Dictionary<int, EquippedItemSlot>();
        foreach (DataGridViewRow row in _equippedItemsGrid.Rows)
        {
            var slot = row.Tag is int s ? s : row.Index + 1;
            if (!EquippedItemLayout.IsValidSlot(slot))
            {
                continue;
            }

            var config = EquippedItemLayout.Normalize(slot, new EquippedItemSlot(
                ItemId: row.Cells["ItemId"].Value is true,
                Cooldown: row.Cells["Cooldown"].Value is true,
                ItemType: row.Cells["ItemType"].Value is true,
                ItemSubType: row.Cells["ItemSubType"].Value is true,
                SetId: row.Cells["SetId"].Value is true,
                EnchantInfo: row.Cells["EnchantInfo"].Value is true));
            if (!EquippedItemLayout.IsEmpty(config))
            {
                result[slot] = config;
            }
        }

        return result;
    }

    private int CountEnabledEquippedItemRows()
        => ReadEquippedItemsFromGrid().Count;

    private void UpdateEquippedItemsPixelSummary()
    {
        var slots = ReadEquippedItemsFromGrid();
        var pixels = EquippedItemLayout.TotalPixelCount(slots);
        _equippedItemsPixelSummary.Text = slots.Count == 0
            ? "未启用任何装备槽位"
            : $"已启用 {slots.Count} 个槽位 · 共占用 {pixels} 格像素";
    }

    private void WriteBackEquippedItems()
    {
        if (_currentSpec is null)
        {
            return;
        }

        _currentSpec.EquippedItems = ReadEquippedItemsFromGrid();
    }

    private Control BuildSpellsListPage()
    {
        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var leftColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 5, 0),
            Padding = new Padding(0)
        };
        leftColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        leftColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var searchCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        searchCard.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "搜索",
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Bold, GraphicsUnit.Point),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            Padding = new Padding(8, 0, 0, 0)
        }, 0, 0);

        _spellsListSearchBox.PlaceholderText = "法术 ID、索引或名称";
        _spellsListSearchBox.TextChanged += (_, _) => ApplySpellsListFilter();
        searchCard.Controls.Add(new UiRoundedTextField(_spellsListSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        leftColumn.Controls.Add(searchCard, 0, 0);

        var currentListCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        currentListCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        currentListCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        currentListCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var currentListHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        currentListHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        currentListHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var currentListTitle = CreateCardTitle("技能列表");
        currentListTitle.AutoSize = true;
        currentListTitle.Dock = DockStyle.None;
        currentListTitle.Anchor = AnchorStyles.Left;
        currentListHeader.Controls.Add(currentListTitle, 0, 0);
        _spellsListHint.ForeColor = UiTheme.Muted;
        _spellsListHint.AutoSize = true;
        _spellsListHint.Anchor = AnchorStyles.Right;
        _spellsListHint.TextAlign = ContentAlignment.MiddleRight;
        currentListHeader.Controls.Add(_spellsListHint, 1, 0);
        currentListCard.Controls.Add(currentListHeader, 0, 0);

        ConfigureGrid(_spellsListGrid, "class-config-spells-list");
        _spellsListGrid.AllowUserToAddRows = false;
        _spellsListGrid.CellContentClick += HandleSpellsListCellContentClick;
        _spellsListGrid.CellValueChanged += (_, e) =>
        {
            if (_suppressUi || _synchronizingSpellGroup) return;
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _spellsListGrid.Rows.Count)
            {
                SynchronizeSpellGroup(e.RowIndex, e.ColumnIndex);
                UpdateSpellGridIcon(_spellsListGrid.Rows[e.RowIndex]);
            }
        };
        _spellsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellId",
            HeaderText = "法术 ID",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Index",
            HeaderText = "索引",
            Width = 76,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellsListGrid.Columns.Add(CreateSpellIconColumn());
        _spellsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "名称",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellsListGrid.Columns.Add(CreateAddToCooldownColumn());
        _spellsListGrid.Columns.Add(CreateDeleteColumn());
        _spellsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Rank",
            HeaderText = "等级",
            ReadOnly = true,
            Width = 64,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DisplayIndex = 4
        });
        currentListCard.Controls.Add(_spellsListGrid, 0, 1);
        leftColumn.Controls.Add(currentListCard, 0, 1);
        split.Controls.Add(leftColumn, 0, 0);

        var rightColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(5, 0, 0, 0),
            Padding = new Padding(0)
        };
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        filterCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        filterCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        filterCard.Controls.Add(CreateCardTitle("筛选", 8), 0, 0);
        _spellDatabaseFilterBox.PlaceholderText = "spellId 或名称";
        _spellDatabaseFilterBox.TextChanged += (_, _) => ScheduleSpellDatabaseFilter();
        filterCard.Controls.Add(new UiRoundedTextField(_spellDatabaseFilterBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        rightColumn.Controls.Add(filterCard, 0, 0);

        var databaseListCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        databaseListCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        databaseListCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        databaseListCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var databaseHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        databaseHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        databaseHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        databaseHeader.Controls.Add(CreateCardTitle("技能列表"), 0, 0);
        _spellDatabaseStatusLabel.Dock = DockStyle.Fill;
        _spellDatabaseStatusLabel.ForeColor = UiTheme.Muted;
        _spellDatabaseStatusLabel.BackColor = Color.Transparent;
        _spellDatabaseStatusLabel.TextAlign = ContentAlignment.MiddleRight;
        _spellDatabaseStatusLabel.Margin = new Padding(0);
        databaseHeader.Controls.Add(_spellDatabaseStatusLabel, 1, 0);
        databaseListCard.Controls.Add(databaseHeader, 0, 0);

        ConfigureGrid(_spellDatabaseGrid, "class-config-spell-database");
        _spellDatabaseGrid.AllowUserToAddRows = false;
        _spellDatabaseGrid.ReadOnly = true;
        _spellDatabaseGrid.VirtualMode = true;
        _spellDatabaseGrid.EditMode = DataGridViewEditMode.EditProgrammatically;
        _spellDatabaseGrid.RowCount = 0;
        _spellDatabaseGrid.CellValueNeeded += OnSpellDatabaseCellValueNeeded;
        _spellDatabaseGrid.CellContentClick += OnSpellDatabaseCellContentClick;
        _spellDatabaseGrid.Scroll += OnSpellDatabaseScroll;
        _spellDatabaseGrid.Columns.Add(CreateSpellIconColumn());
        _spellDatabaseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellId",
            HeaderText = "spellId",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellDatabaseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "名称",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellDatabaseGrid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = "Add",
            HeaderText = "添加至列表",
            Text = "添加至列表",
            UseColumnTextForButtonValue = true,
            Width = 134,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellDatabaseGrid.HandleCreated += (_, _) => RefreshSpellDatabase();
        databaseListCard.Controls.Add(_spellDatabaseGrid, 0, 1);
        rightColumn.Controls.Add(databaseListCard, 0, 1);

        _spellDatabaseFilterTimer.Tick += async (_, _) =>
        {
            _spellDatabaseFilterTimer.Stop();
            await ApplySpellDatabaseFilterAsync();
        };

        split.Controls.Add(rightColumn, 1, 0);
        UiTheme.ConfigureResponsiveSplit(split);
        return split;
    }

    private Label CreateCardTitle(string text, int leftPadding = 0)
        => new()
        {
            Dock = DockStyle.Fill,
            Text = text,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Bold, GraphicsUnit.Point),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            Padding = new Padding(leftPadding, 0, 0, 0)
        };

    private Control BuildTimelinePage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _timelineEnabledBox.Text = "启用";
        _timelineEnabledBox.AutoSize = true;
        _timelineEnabledBox.ForeColor = UiTheme.Text;
        _timelineEnabledBox.CheckedChanged += (_, _) =>
        {
            if (_suppressUi || IsForever || _currentSpec is null) return;
            _currentSpec.Timeline = _timelineEnabledBox.Checked;
            MarkDirty();
        };
        var card = CreateGroupCard("TIMELINE", _timelineEnabledBox);
        card.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        panel.Controls.Add(card, 0, 0);
        _timelineHint.Dock = DockStyle.Fill;
        _timelineHint.ForeColor = UiTheme.Muted;
        _timelineHint.TextAlign = ContentAlignment.TopLeft;
        _timelineHint.Padding = new Padding(8);
        panel.Controls.Add(_timelineHint, 0, 1);
        return panel;
    }

    private void FillTimelineEditors()
    {
        _timelineEnabledBox.Enabled = !IsForever && _currentSpec is not null;
        _timelineEnabledBox.Checked = !IsForever && _currentSpec?.Timeline == true;
        _timelineHint.Text = IsForever
            ? "时间轴仅支持正式服。"
            : "按剩余时间从短到长显示 5 个事件：技能 ID、剩余时间。\n剩余时间精确到 0.1 秒，最大显示 25.5 秒；不足 5 个事件时补零。\n启用后占用 15 格像素，关闭后释放。";
    }

    private Control BuildGroupPage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = UiTheme.Surface
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var fields = new UiThemedFlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            BackColor = UiTheme.Surface,
            Padding = new Padding(4, 6, 4, 6),
            Margin = new Padding(0)
        };
        _groupEnabledBox.Text = "启用";
        _groupEnabledBox.ForeColor = UiTheme.Text;
        _groupEnabledBox.AutoSize = true;
        _groupEnabledBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateGroupEditorsEnabled();
            }
        };
        foreach (var box in new[] { _groupHasHealthBox, _groupHasRoleBox, _groupHasClassBox }.Concat(_groupDispelBoxes.Values))
        {
            box.Text = "启用";
            UiTheme.StyleCheckBox(box, UiTheme.SurfaceRaised);
            box.CheckedChanged += (_, _) => { MarkDirty(); UpdateGroupPixelSummary(); };
        }
        _groupHasHealthBox.Text = "必选";
        _groupHasRoleBox.Text = "必选";
        _groupPixelSummary.AutoSize = false;
        _groupPixelSummary.Dock = DockStyle.Fill;
        _groupPixelSummary.ForeColor = UiTheme.Text;
        _groupPixelSummary.BackColor = UiTheme.Surface;
        _groupPixelSummary.TextAlign = ContentAlignment.MiddleRight;
        _groupPixelSummary.Margin = Padding.Empty;
        _groupPixelSummary.Padding = new Padding(0, 0, 8, 0);
        var groupCards = new List<Control>
        {
            CreateGroupCard("GROUP", _groupEnabledBox),
            CreateGroupCard("生命值(4项)", _groupHasHealthBox),
            CreateGroupCard("职责", _groupHasRoleBox)
        };
        // 五种驱散各自占一张卡片，没有共用的“启用驱散”开关。
        foreach (var entry in GroupDispelCatalog.Entries)
            groupCards.Add(CreateGroupCard(entry.Name, _groupDispelBoxes[entry.ConfigName], 120));
        groupCards.Add(CreateGroupCard("职业", _groupHasClassBox));
        foreach (var card in groupCards)
        {
            fields.Controls.Add(card);
        }

        var groupHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        groupHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        groupHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, GroupCardWidth + 8));
        groupHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        groupHeader.Controls.Add(fields, 0, 0);
        groupHeader.Controls.Add(_groupPixelSummary, 1, 0);
        panel.Controls.Add(groupHeader, 0, 0);

        var debuffCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            Padding = new Padding(12, 6, 12, 6),
            Margin = new Padding(8, 0, 8, 6)
        };
        var debuffRows = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = UiTheme.SurfaceRaised,
            Margin = Padding.Empty
        };
        for (var i = 0; i < _groupDebuffBoxes.Length; i++)
        {
            var slotLabel = GroupStateLayout.DebuffSlotLabel(i + 1);
            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                BackColor = UiTheme.SurfaceRaised,
                Margin = new Padding(0, 1, 0, 1)
            };
            row.Controls.Add(new Label
            {
                Text = $"队友{slotLabel}",
                AutoSize = true,
                ForeColor = UiTheme.Text,
                BackColor = UiTheme.SurfaceRaised,
                Margin = new Padding(0, 4, 12, 2)
            });

            CheckBox AddDebuffCheckBox(string label)
            {
                var box = new CheckBox
                {
                    Text = label,
                    AccessibleName = $"队友{slotLabel} {label}",
                    Margin = new Padding(4, 2, 12, 2)
                };
                UiTheme.StyleCheckBox(box, UiTheme.SurfaceRaised);
                box.CheckedChanged += (_, _) => { MarkDirty(); UpdateGroupPixelSummary(); };
                row.Controls.Add(box);
                return box;
            }

            _groupDebuffBoxes[i] = (
                AddDebuffCheckBox(PlayerDebuffLayout.RemainingLabel),
                AddDebuffCheckBox(PlayerDebuffLayout.TotalLabel),
                AddDebuffCheckBox(PlayerDebuffLayout.IconLabel),
                AddDebuffCheckBox("是否玩家施放"));
            debuffRows.Controls.Add(row);
        }
        debuffCard.Controls.Add(debuffRows, 0, 0);
        _toolTip.SetToolTip(debuffCard, "按原生默认顺序显示队友前 3 个减益；剩余时间/最大时间每项占 40 格，图标顶部（RGB24）占 80 格，是否玩家施放不占格。");
        panel.Controls.Add(debuffCard, 0, 1);

        ConfigureGrid(_groupAurasGrid, "class-config-group-auras");
        _groupAurasGrid.Columns.Add(CreateSpellIconColumn());
        _groupAurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "名称", Width = 160 });
        _groupAurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SpellId", HeaderText = "spellId", Width = 110 });
        _groupAurasGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _groupAurasGrid.Columns.Add(CreateSpellCheckColumn("MaxApps", "显示层数", 90));
        _groupAurasGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellIds",
            HeaderText = "spellIds（逗号分隔）",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        _groupAurasGrid.Columns.Add(CreateDeleteColumn());
        _groupAurasGrid.CellContentClick += HandleDeleteClick;
        _groupAurasGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            UpdateGroupPixelSummary();
            if (e.RowIndex >= 0 && e.RowIndex < _groupAurasGrid.Rows.Count
                && e.ColumnIndex >= 0
                && _groupAurasGrid.Columns[e.ColumnIndex].Name is "Name" or "SpellId" or "SpellIds")
            {
                UpdateAuraGridIcon(_groupAurasGrid.Rows[e.RowIndex]);
            }
        };
        _groupAurasGrid.UserAddedRow += (_, _) => { MarkDirty(); UpdateGroupPixelSummary(); };
        _groupAurasGrid.RowsRemoved += (_, _) => UpdateGroupPixelSummary();
        panel.Controls.Add(_groupAurasGrid, 0, 2);
        panel.Controls.Add(BuildMoveButtons(_groupAurasGrid, UiTheme.Surface), 0, 3);
        return panel;
    }

    private Control BuildNameplatesPage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = UiTheme.Surface
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var fields = new UiThemedFlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            BackColor = UiTheme.Surface,
            Padding = new Padding(4, 6, 4, 6),
            Margin = new Padding(0)
        };

        _nameplateEnabledBox.Text = "启用";
        _nameplateEnabledBox.ForeColor = UiTheme.Text;
        _nameplateEnabledBox.AutoSize = true;
        _nameplateEnabledBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplateEditorsEnabled();
            }
        };
        _nameplatePixelSummary.AutoSize = true;
        _nameplatePixelSummary.Dock = DockStyle.Fill;
        _nameplatePixelSummary.ForeColor = UiTheme.Text;
        _nameplatePixelSummary.BackColor = UiTheme.Surface;
        _nameplatePixelSummary.TextAlign = ContentAlignment.MiddleRight;
        _nameplatePixelSummary.Margin = Padding.Empty;
        _nameplatePixelSummary.Padding = new Padding(0, 0, 8, 0);

        _nameplateImprovedGarroteBox.Text = "启用";
        _nameplateImprovedGarroteBox.AutoSize = true;
        _nameplateImprovedGarroteBox.ForeColor = UiTheme.Text;
        _nameplateImprovedGarroteBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplatePixelSummary();
            }
        };
        const string garroteHint = "0 无锁喉 / 1 强化 / 2 普通\n仅追踪自己施放的锁喉";
        _toolTip.SetToolTip(_nameplateImprovedGarroteBox, garroteHint);
        fields.Controls.Add(CreateGroupCard("NAMEPLATES", _nameplateEnabledBox));
        _nameplateImprovedGarroteCard = CreateGroupCard("强化锁喉", _nameplateImprovedGarroteBox);
        _toolTip.SetToolTip(_nameplateImprovedGarroteCard, garroteHint);
        fields.Controls.Add(_nameplateImprovedGarroteCard);
        _nameplateThreatBox.Text = "启用";
        _nameplateThreatBox.AutoSize = true;
        _nameplateThreatBox.ForeColor = UiTheme.Text;
        _nameplateThreatBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplatePixelSummary();
            }
        };
        const string threatHint = "UnitThreatSituation(玩家, 姓名板单位)\n0 未坦克 / 1 仇恨高但未坦克 / 2 坦克但仇恨不稳 / 3 稳定坦克\n无仇恨记录按 0 处理；启用后增加 40 格像素。";
        _toolTip.SetToolTip(_nameplateThreatBox, threatHint);
        var threatCard = CreateGroupCard("仇恨值", _nameplateThreatBox);
        _toolTip.SetToolTip(threatCard, threatHint);
        fields.Controls.Add(threatCard);
        _nameplateCastSpellBox.Text = "启用";
        _nameplateCastSpellBox.AutoSize = true;
        _nameplateCastSpellBox.ForeColor = UiTheme.Text;
        _nameplateCastSpellBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplatePixelSummary();
            }
        };
        const string castSpellHint = "为每个敌对姓名板槽位显示原始施法或引导 spellID；启用后增加 80 格像素。";
        _toolTip.SetToolTip(_nameplateCastSpellBox, castSpellHint);
        var castSpellCard = CreateGroupCard("施法技能", _nameplateCastSpellBox);
        _toolTip.SetToolTip(castSpellCard, castSpellHint);
        fields.Controls.Add(castSpellCard);
        _nameplateCastCountdownBox.Text = "启用";
        _nameplateCastCountdownBox.AutoSize = true;
        _nameplateCastCountdownBox.ForeColor = UiTheme.Text;
        _nameplateCastCountdownBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplatePixelSummary();
            }
        };
        const string castCountdownHint = "普通施法或引导的剩余时间；无施法时为 0。\n单位为秒，支持一位小数，最大 25.5 秒；启用后增加 40 格像素。";
        _toolTip.SetToolTip(_nameplateCastCountdownBox, castCountdownHint);
        var castCountdownCard = CreateGroupCard(NameplateStateLayout.CastCountdownField, _nameplateCastCountdownBox);
        _toolTip.SetToolTip(castCountdownCard, castCountdownHint);
        fields.Controls.Add(castCountdownCard);

        // 与队伍页共用固定尺寸卡片；统计文字独立占据右侧，不随可见卡片数量拉伸。
        var nameplateHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        nameplateHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        nameplateHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        nameplateHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        nameplateHeader.Controls.Add(fields, 0, 0);
        nameplateHeader.Controls.Add(_nameplatePixelSummary, 1, 0);
        panel.Controls.Add(nameplateHeader, 0, 0);

        ConfigureGrid(_nameplateAurasGrid, "class-config-nameplates");
        _nameplateAurasGrid.Columns.Add(CreateSpellIconColumn());
        _nameplateAurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "名称", Width = 220 });
        _nameplateAurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SpellId", HeaderText = "spellId", Width = 120 });
        _nameplateAurasGrid.Columns.Add(CreateSpellCheckColumn("MaxApps", "显示层数", 90));
        _nameplateAurasGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellIds",
            HeaderText = "spellIds（逗号分隔）",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        _nameplateAurasGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _nameplateAurasGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "IsPlayer",
            HeaderText = "玩家施放",
            Width = 90
        });
        _nameplateAurasGrid.Columns.Add(CreateDeleteColumn());
        _nameplateAurasGrid.CellContentClick += HandleDeleteClick;
        _nameplateAurasGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            UpdateNameplatePixelSummary();
            if (e.RowIndex >= 0 && e.RowIndex < _nameplateAurasGrid.Rows.Count
                && e.ColumnIndex >= 0
                && _nameplateAurasGrid.Columns[e.ColumnIndex].Name is "Name" or "SpellId" or "SpellIds")
            {
                UpdateAuraGridIcon(_nameplateAurasGrid.Rows[e.RowIndex]);
            }
        };
        _nameplateAurasGrid.UserAddedRow += (_, _) => { MarkDirty(); UpdateNameplatePixelSummary(); };
        _nameplateAurasGrid.RowsRemoved += (_, _) => UpdateNameplatePixelSummary();
        panel.Controls.Add(_nameplateAurasGrid, 0, 1);
        panel.Controls.Add(BuildMoveButtons(_nameplateAurasGrid, UiTheme.Surface), 0, 2);
        return panel;
    }

    private void FillNameplateEditors()
    {
        _nameplateAurasGrid.Rows.Clear();
        _nameplateThreatBox.Checked = _currentSpec?.Nameplates?.Threat == true;
        _nameplateCastSpellBox.Checked = _currentSpec?.Nameplates?.CastSpell == true;
        _nameplateCastCountdownBox.Checked = _currentSpec?.Nameplates?.CastCountdown == true;
        _nameplateImprovedGarroteCard.Visible = SupportsNameplateImprovedGarrote;
        _nameplateImprovedGarroteBox.Checked = SupportsNameplateImprovedGarrote
            && _currentSpec?.Nameplates?.ImprovedGarrote != false;
        if (_currentSpec?.Nameplates is { } nameplates)
        {
            _nameplateEnabledBox.Checked = true;
            foreach (var aura in nameplates.Auras)
            {
                var icon = GetAuraIcon(aura.SpellId, aura.SpellIds, aura.Name);
                var rowIndex = _nameplateAurasGrid.Rows.Add(
                    icon!,
                    aura.Name,
                    aura.SpellId?.ToString(CultureInfo.InvariantCulture) ?? "",
                    aura.MaxApps is > 0,
                    string.Join(", ", aura.SpellIds),
                    aura.HighPrecision,
                    aura.IsPlayer,
                    "×");
                _nameplateAurasGrid.Rows[rowIndex].Cells["MaxApps"].Tag = aura.MaxApps;
            }
        }
        else
        {
            _nameplateEnabledBox.Checked = false;
        }

        UpdateNameplateEditorsEnabled();
    }

    private void UpdateNameplateEditorsEnabled()
    {
        var enabled = _nameplateEnabledBox.Checked;
        _nameplateAurasGrid.Enabled = enabled;
        _nameplateAurasGrid.ReadOnly = !enabled;
        _nameplateImprovedGarroteBox.Enabled = enabled && SupportsNameplateImprovedGarrote;
        _nameplateThreatBox.Enabled = enabled;
        _nameplateCastSpellBox.Enabled = enabled;
        _nameplateCastCountdownBox.Enabled = enabled;
        UpdateNameplatePixelSummary();
    }

    private void UpdateNameplatePixelSummary()
    {
        var fields = NameplateStateLayout.FixedFieldCount;
        foreach (DataGridViewRow row in _nameplateAurasGrid.Rows)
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

        if (SupportsNameplateImprovedGarrote && _nameplateImprovedGarroteBox.Checked) fields++;
        if (_nameplateThreatBox.Checked) fields++;
        if (_nameplateCastSpellBox.Checked) fields += 2;
        if (_nameplateCastCountdownBox.Checked) fields++;
        var total = NameplateStateLayout.TotalPixelCount(fields);
        _nameplatePixelSummary.Text = _nameplateEnabledBox.Checked
            ? $"主像素（队伍后）\n映射 {NameplateStateLayout.MappingFieldCount} + {NameplateStateLayout.SlotCount} × {fields} = {total} 格\n固定 {NameplateStateLayout.FixedFieldCount} 格/槽：生命值/距离/战斗"
            : "未启用";
    }


    private const int GroupCardWidth = UiTheme.GroupCardFixedWidth;

    private bool SupportsNameplateImprovedGarrote
        => NameplateStateLayout.SupportsImprovedGarrote(_classDirectory, _currentClassId, _currentSpecId);

    private Control CreateGroupCard(string title, Control content, int width = GroupCardWidth)
    {
        var card = new UiCardPanel
        {
            AutoSize = false,
            Size = new Size(width, 88),
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(4, 0, 4, 0)
        };
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            AutoSize = false,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = Padding.Empty
        }, 0, 0);

        if (content is CheckBox checkBox)
        {
            UiTheme.StyleCheckBox(checkBox, card.FillColor);
            checkBox.Anchor = AnchorStyles.Left;
            checkBox.Margin = Padding.Empty;
        }
        else if (content is UiToggleSwitch toggle)
        {
            toggle.Anchor = AnchorStyles.Left;
            toggle.Margin = Padding.Empty;
            toggle.SizeToFit();
        }
        else if (content is NumericUpDown numeric)
        {
            numeric.Dock = DockStyle.None;
            numeric.Anchor = AnchorStyles.Left;
            numeric.Margin = Padding.Empty;
        }
        else
        {
            content.Dock = DockStyle.Fill;
            content.Margin = Padding.Empty;
        }

        card.Controls.Add(content, 0, 1);
        return card;
    }

    private Control BuildMoveButtons(DataGridView grid, Color? background = null)
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = background ?? UiTheme.SurfaceRaised
        };
        var up = UiTheme.CreateButton("▲", UiTheme.Field, UiTheme.Text);
        var down = UiTheme.CreateButton("▼", UiTheme.Field, UiTheme.Text);
        UiTheme.StyleActionButton(up, 48);
        UiTheme.StyleActionButton(down, 48);
        up.Margin = new Padding(0, 4, 8, 4);
        down.Margin = new Padding(0, 4, 0, 4);
        up.Click += (_, _) => MoveSelectedRow(grid, -1);
        down.Click += (_, _) => MoveSelectedRow(grid, 1);
        bar.Controls.Add(up);
        bar.Controls.Add(down);
        return bar;
    }

    private static void ConfigureGrid(DataGridView grid, string cacheKey)
    {
        UiTheme.StyleDataGridView(grid);
        UiTheme.CacheDataGridViewColumnWidths(grid, cacheKey);
        grid.AllowUserToAddRows = true;
        grid.AllowUserToDeleteRows = false;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;
        grid.EditMode = DataGridViewEditMode.EditOnEnter;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell)
            {
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
    }

    private static DataGridViewButtonColumn CreateDeleteColumn()
        => new()
        {
            Name = "Delete",
            HeaderText = "",
            Text = "×",
            UseColumnTextForButtonValue = true,
            Width = 44,
            MinimumWidth = 44,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        };

    private static DataGridViewButtonColumn CreateAddToCooldownColumn()
        => new()
        {
            Name = "AddToCooldown",
            HeaderText = "",
            Text = "添加至冷却",
            UseColumnTextForButtonValue = true,
            Width = 134,
            MinimumWidth = 134,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };

    private static DataGridViewTextBoxColumn CreateSpellTextColumn(
        string name,
        string headerText,
        int width,
        bool fill = false)
        => new()
        {
            Name = name,
            HeaderText = headerText,
            AutoSizeMode = fill
                ? DataGridViewAutoSizeColumnMode.Fill
                : DataGridViewAutoSizeColumnMode.None,
            Width = width,
            MinimumWidth = width,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };

    private static DataGridViewImageColumn CreateSpellIconColumn(int width = 54)
        => new()
        {
            Name = "Icon",
            HeaderText = "图标",
            Width = width,
            MinimumWidth = width,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            ImageLayout = DataGridViewImageCellLayout.Zoom,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleCenter,
                NullValue = null,
                BackColor = UiTheme.SurfaceRaised
            }
        };

    private static DataGridViewCheckBoxColumn CreateSpellCheckColumn(
        string name,
        string headerText,
        int width,
        bool fill = false)
        => new()
        {
            Name = name,
            HeaderText = headerText,
            AutoSizeMode = fill
                ? DataGridViewAutoSizeColumnMode.Fill
                : DataGridViewAutoSizeColumnMode.None,
            Width = width,
            MinimumWidth = width,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            TrueValue = true,
            FalseValue = false,
            IndeterminateValue = false,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleCenter,
                NullValue = false
            }
        };

    private Label CreateMutedLabel(string text)
        => new()
        {
            Text = text,
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            Margin = new Padding(0, 8, 8, 0),
            TextAlign = ContentAlignment.MiddleLeft
        };

    private static Label CreateFieldCaption(string text)
        => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSize = false,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            AutoEllipsis = true
        };

    public void ReloadFromAddon()
    {
        if (_dirty && !ConfirmDiscard())
        {
            return;
        }

        CancelSpellDatabaseFilter();
        CancelItemDatabaseFilter();
        _classDirectory = _resolveClassDirectory();
        _documents.Clear();
        _currentDocument = null;
        _currentSpec = null;
        _currentClassId = null;
        _currentSpecId = null;
        SetDirty(false);

        _suppressUi = true;
        try
        {
            _classItems.Clear();
            ClearSpecList();
            ClearGrids();

            if (string.IsNullOrWhiteSpace(_classDirectory) || !Directory.Exists(_classDirectory))
            {
                _classStrip.SetItems([]);
                _specStrip.Clear();
                _syncTopBarLayout?.Invoke();
                UpdateActiveClassSpecLabel();
                RefreshConfigTreeBadges();
                _pathLabel.Text = "未找到插件 class 目录";
                _statusLabel.Text = "请确认程序目录中包含当前插件的 class 目录后点击刷新。";
                return;
            }

            _pathLabel.Text = _classDirectory;
            foreach (var (classId, className) in ClassNames.GetClasses())
            {
                var fileName = ClassNames.GetConfigFileName(classId);
                var path = Path.Combine(_classDirectory, $"{fileName}.lua");
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    var doc = ClassBlocksStore.Load(path);
                    _documents[classId] = doc;
                    RegisterDocumentSpellNames(doc);
                    _classItems.Add(new ClassListItem(classId, className, fileName, doc.IsModernFormat));
                }
                catch (Exception ex)
                {
                    _classItems.Add(new ClassListItem(classId, className, fileName, false, ex.Message));
                }
            }

            _configTree.SetSectionHeaderTitle("section:primary", IsForever ? "职业配置" : "专精配置");
            _classStrip.SetItems(_classItems
                .Select(item => ((int?)item.ClassId, item.Name))
                .ToList());
            _statusLabel.Text = $"已加载 {_documents.Count} 个职业文件";
            if (_classItems.Count > 0)
            {
                _classStrip.SelectClassId(_classItems[0].ClassId);
            }
            _syncTopBarLayout?.Invoke();
        }
        finally
        {
            _suppressUi = false;
            RefreshSpellDatabase();
            RefreshItemDatabase();
        }

        SelectClassFromStrip();
    }

    private void RegisterDocumentSpellNames(ClassBlocksStore.ClassFileDocument document)
    {
        foreach (var spec in document.Specs.Values)
        {
            foreach (var spell in spec.Spells)
            {
                Catalog.Register(spell.SpellId, spell.Name);
            }

            IEnumerable<ClassBlocksStore.AuraEntry>[] auraLists =
            {
                spec.PlayerAuras,
                spec.TargetHarmfulAuras,
                spec.TargetHelpfulAuras,
                spec.FocusHarmfulAuras,
                spec.FocusHelpfulAuras,
                spec.Boss1HarmfulAuras,
                spec.Boss2HarmfulAuras,
                spec.Boss3HarmfulAuras,
                spec.Boss4HarmfulAuras,
                spec.Boss5HarmfulAuras
            };
            foreach (var auras in auraLists)
            {
                foreach (var aura in auras)
                {
                    if (aura.SpellId is { } spellId)
                    {
                        Catalog.Register(spellId, aura.Name);
                    }

                    foreach (var candidate in aura.SpellIds)
                    {
                        Catalog.Register(candidate, aura.Name);
                    }
                }
            }

            foreach (var item in spec.Items)
            {
                if (item.ItemId is { } itemId)
                {
                    Catalog.RegisterItem(itemId, item.Name);
                }
            }

            if (spec.Group is not { } group)
            {
                continue;
            }

            foreach (var aura in group.Auras)
            {
                if (aura.SpellId is { } spellId)
                {
                    Catalog.Register(spellId, aura.Name);
                }

                foreach (var candidate in aura.SpellIds)
                {
                    Catalog.Register(candidate, aura.Name);
                }
            }
        }

        // spellsList / itemsList 是用户实际添加/保存时使用的名称，优先级高于专精规则中的同 ID 别名。
        foreach (var spell in document.SpellsList)
        {
            Catalog.Register(spell.SpellId, spell.Name, overwriteIdName: true);
        }

        foreach (var item in document.ItemsList)
        {
            Catalog.RegisterItem(item.ItemId, item.Name);
        }
    }

    private void SelectClassFromStrip()
    {
        var classId = _classStrip.SelectedClassId;
        if (classId is null)
        {
            return;
        }

        var item = _classItems.FirstOrDefault(x => x.ClassId == classId);
        if (item is null)
        {
            return;
        }

        if (_currentClassId == item.ClassId)
        {
            return;
        }

        if (_dirty && !ConfirmDiscard())
        {
            _suppressUi = true;
            try
            {
                SelectClassInList(_currentClassId);
            }
            finally
            {
                _suppressUi = false;
            }

            return;
        }

        if (_macrosEditor is not null && !_macrosEditor.TrySelectClass(item.ClassId))
        {
            _suppressUi = true;
            try
            {
                SelectClassInList(_currentClassId);
            }
            finally
            {
                _suppressUi = false;
            }

            return;
        }

        var discarding = _dirty;

        if (discarding && _currentClassId is { } previousLoadedClassId && _documents.ContainsKey(previousLoadedClassId))
        {
            try
            {
                _documents[previousLoadedClassId] = ClassBlocksStore.Load(_documents[previousLoadedClassId].FilePath);
            }
            catch
            {
                // 丢弃失败时保留内存副本，避免阻断切换。
            }
        }

        SetDirty(false);
        _currentClassId = item.ClassId;
        _documents.TryGetValue(item.ClassId, out _currentDocument);
        _pathLabel.Text = _currentDocument?.FilePath ?? Path.Combine(_classDirectory ?? "", $"{item.FileName}.lua");

        if (_currentDocument is null)
        {
            _statusLabel.Text = string.IsNullOrWhiteSpace(item.Error)
                ? "无法加载该职业文件"
                : item.Error!;
            _currentSpec = null;
            _currentSpecId = null;
            _suppressUi = true;
            try
            {
                ClearSpecList();
                ClearGrids();
            }
            finally
            {
                _suppressUi = false;
            }

            UpdateActiveClassSpecLabel();
            RefreshConfigTreeBadges();
            return;
        }

        if (!_currentDocument.IsModernFormat)
        {
            _statusLabel.Text = "此文件仍是旧版稀疏索引格式，请先迁移到 states/auras/spells/items/group 后再编辑。";
        }
        else
        {
            _statusLabel.Text = _dirty ? "已修改（未保存）" : "可编辑";
        }

        _suppressUi = true;
        try
        {
            var options = new List<SpecOption>();
            var isForever = string.Equals(
                    Path.GetFileName(Path.GetDirectoryName(_currentDocument.FilePath)),
                    "class", StringComparison.OrdinalIgnoreCase)
                && string.Equals(
                    Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(_currentDocument.FilePath))),
                    "Shingen", StringComparison.OrdinalIgnoreCase);
            foreach (var spec in isForever ? [] : ClassNames.GetSpecs(item.ClassId))
            {
                if (_currentDocument.Specs.ContainsKey(spec.Id))
                {
                    options.Add(new SpecOption(item.ClassId, spec.Id, spec.Name));
                }
            }

            // 也显示文件中有但 ClassNames 未登记的专精。
            foreach (var specId in _currentDocument.Specs.Keys.OrderBy(x => x))
            {
                if (options.Any(x => x.Id == specId))
                {
                    continue;
                }

                options.Add(new SpecOption(item.ClassId, specId,
                    isForever && specId == 1 ? "职业技能" : $"专精{specId}"));
            }

            RebuildSpecList(options);
            _currentSpecId = null;
            _currentSpec = null;
        }
        finally
        {
            _suppressUi = false;
        }

        if (_specItems.Count > 0)
        {
            _suppressUi = true;
            try
            {
                _specStrip.SelectSpecId(_specItems[0].Id);
            }
            finally
            {
                _suppressUi = false;
            }

            SelectSpec(_specItems[0]);
        }
        else
        {
            SelectSpec(null);
        }

        _suppressUi = true;
        try
        {
            FillSpellsListGrid();
            FillItemsListGrid();
        }
        finally
        {
            _suppressUi = false;
        }

        UpdateActiveClassSpecLabel();
        RefreshConfigTreeBadges();
    }

    private void SelectSpecFromStrip()
    {
        if (_specStrip.SelectedSpec is not { } selected)
        {
            return;
        }

        if (_currentSpecId == selected.SpecId)
        {
            return;
        }

        SelectSpec(_specItems.FirstOrDefault(x => x.Id == selected.SpecId));
        UpdateActiveClassSpecLabel();
        RefreshConfigTreeBadges();
    }

    private void RebuildSpecList(IReadOnlyList<SpecOption> options)
    {
        _specItems.Clear();
        _specItems.AddRange(options);
        _specStrip.SetItems(options.Select(option => (option.ClassId, option.Id, option.Name)).ToList());
        _syncTopBarLayout?.Invoke();
    }

    private void ClearSpecList()
    {
        _specItems.Clear();
        _specStrip.Clear();
        _syncTopBarLayout?.Invoke();
    }

    private void SelectSpec(SpecOption? spec)
    {
        if (_currentDocument is null || spec is null)
        {
            _currentSpec = null;
            _currentSpecId = null;
            ClearGrids();
            return;
        }

        if (_dirty && _currentSpecId is not null && _currentSpecId != spec.Id)
        {
            if (!TryCommitTalents() || !TryCommitOverrides() || !TryCommitCurrent())
            {
                _suppressUi = true;
                try { SelectClassInList(_currentClassId); }
                finally { _suppressUi = false; }
                return;
            }
            CommitCurrentSpecFromUi();
        }

        _currentSpecId = spec.Id;
        if (!_currentDocument.Specs.TryGetValue(spec.Id, out var blocks))
        {
            blocks = new ClassBlocksStore.SpecBlocks { Timeline = IsForever ? null : true };
            _currentDocument.Specs[spec.Id] = blocks;
        }

        _currentSpec = blocks;
        FillAllEditors();
        UpdateActiveClassSpecLabel();
        RefreshConfigTreeBadges();
    }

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
            FillTimelineEditors();
            FillItemsGrid();
            FillEquippedItemsGrid();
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
        BindStateNameColumn(ClassStateCatalog.GetAllOptions(category, _resolveDataVersion()));
        var storageCategory = ClassStateCatalog.GetStorageCategory(category);
        IEnumerable<string> names = _currentSpec.NestedStates
            ? _currentSpec.CategorizedStates.GetValueOrDefault(storageCategory) ?? []
            : _currentSpec.FlatStates;
        names = names.Where(name =>
            ClassStateCatalog.IsInCategory(name, category)
            && !IsHiddenStateName(name));

        foreach (var name in names)
        {
            EnsureStateOptionAvailable(category, name);
            _statesGrid.Rows.Add(name, "×");
        }
    }

    private void FillItemsGrid()
    {
        _itemsGrid.Rows.Clear();
        _itemsSearchBox.Clear();
        FillEquippedItemsGrid();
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

    private void ScheduleItemDatabaseFilter()
    {
        _itemDatabaseFilterTimer.Stop();
        _itemDatabaseFilterVersion++;
        CancelItemDatabaseFilter();
        if (!_itemDatabaseGrid.IsHandleCreated || IsDisposed || Disposing)
        {
            return;
        }

        if (!Catalog.IsItemDatabaseAvailable)
        {
            ApplyItemDatabaseResults(ItemDatabaseResultSet.Empty, $"{Catalog.Version} 物品数据不可用，请更新数据包");
            return;
        }

        _itemDatabaseStatusLabel.Text = "正在筛选…";
        _itemDatabaseFilterTimer.Start();
    }

    private void RefreshItemDatabase()
    {
        if (IsDisposed || Disposing || !_itemDatabaseGrid.IsHandleCreated)
        {
            return;
        }

        _itemDatabaseFilterTimer.Stop();
        _itemDatabaseFilterVersion++;
        CancelItemDatabaseFilter();
        var packageAvailable = Catalog.IsItemDatabaseAvailable;
        _itemDatabaseFilterBox.Enabled = packageAvailable;
        if (!packageAvailable)
        {
            ApplyItemDatabaseResults(ItemDatabaseResultSet.Empty, $"{Catalog.Version} 物品数据不可用，请更新数据包");
            return;
        }

        if (string.IsNullOrWhiteSpace(_itemDatabaseFilterBox.Text))
        {
            var snapshot = Catalog.GetItemSuggestionsSnapshot();
            ApplyItemDatabaseResults(ItemDatabaseResultSet.FromAll(snapshot));
            return;
        }

        _itemDatabaseStatusLabel.Text = "正在筛选…";
        _ = ApplyItemDatabaseFilterAsync();
    }

    private async Task ApplyItemDatabaseFilterAsync()
    {
        if (IsDisposed || Disposing || !_itemDatabaseGrid.IsHandleCreated)
        {
            return;
        }

        var version = _itemDatabaseFilterVersion;
        var query = _itemDatabaseFilterBox.Text.Trim();
        var snapshot = Catalog.GetItemSuggestionsSnapshot();
        var registeredNames = Catalog.GetRegisteredItemNamesSnapshot();
        if (string.IsNullOrEmpty(query))
        {
            ApplyItemDatabaseResults(ItemDatabaseResultSet.FromAll(snapshot));
            return;
        }

        var cancellation = new CancellationTokenSource();
        _itemDatabaseFilterCancellation = cancellation;
        try
        {
            var results = await Task.Run(
                () => FilterItemDatabase(snapshot, registeredNames, query, cancellation.Token),
                cancellation.Token);
            if (cancellation.IsCancellationRequested
                || version != _itemDatabaseFilterVersion
                || IsDisposed
                || Disposing)
            {
                return;
            }

            ApplyItemDatabaseResults(results);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(_itemDatabaseFilterCancellation, cancellation))
            {
                _itemDatabaseFilterCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private static ItemDatabaseResultSet FilterItemDatabase(
        IReadOnlyList<ItemSuggestion> source,
        IReadOnlyDictionary<long, string> registeredNames,
        string query,
        CancellationToken cancellationToken)
    {
        var numeric = query.All(character => character is >= '0' and <= '9');
        if (numeric)
        {
            return FilterItemDatabaseByIdPrefix(source, query);
        }

        var indices = new List<int>();
        for (var index = 0; index < source.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var suggestion = source[index];
            var name = string.IsNullOrWhiteSpace(suggestion.Name)
                ? registeredNames.GetValueOrDefault(suggestion.ItemId) ?? string.Empty
                : suggestion.Name;
            if (name.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                indices.Add(index);
            }
        }

        return ItemDatabaseResultSet.FromIndices(source, indices.ToArray());
    }

    private static ItemDatabaseResultSet FilterItemDatabaseByIdPrefix(
        IReadOnlyList<ItemSuggestion> source,
        string query)
    {
        if (source.Count == 0
            || query.Length > 19
            || query[0] == '0'
            || !long.TryParse(query, NumberStyles.None, CultureInfo.InvariantCulture, out var prefix)
            || prefix <= 0)
        {
            return ItemDatabaseResultSet.Empty;
        }

        var ranges = new List<ItemDatabaseRange>(19);
        long scale = 1;
        while (prefix <= long.MaxValue / scale)
        {
            var startItemId = prefix * scale;
            var intervalLength = scale - 1;
            var endItemId = intervalLength > long.MaxValue - startItemId
                ? long.MaxValue
                : startItemId + intervalLength;
            var startIndex = LowerBoundItemSuggestion(source, startItemId);
            var endIndex = UpperBoundItemSuggestion(source, endItemId);
            if (endIndex > startIndex)
            {
                ranges.Add(new ItemDatabaseRange(startIndex, endIndex - startIndex));
            }

            if (scale > long.MaxValue / 10)
            {
                break;
            }

            scale *= 10;
        }

        return ItemDatabaseResultSet.FromRanges(source, ranges.ToArray());
    }

    private static int LowerBoundItemSuggestion(IReadOnlyList<ItemSuggestion> source, long itemId)
    {
        var low = 0;
        var high = source.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (source[middle].ItemId < itemId)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private static int UpperBoundItemSuggestion(IReadOnlyList<ItemSuggestion> source, long itemId)
    {
        var low = 0;
        var high = source.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (source[middle].ItemId <= itemId)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private void ApplyItemDatabaseResults(ItemDatabaseResultSet results, string? status = null)
    {
        _itemDatabaseGrid.ClearSelection();
        _itemDatabaseGrid.CurrentCell = null;
        _itemDatabaseResults = results;
        _itemDatabaseVisibleCount = Math.Min(ItemDatabasePageSize, results.Count);
        _itemDatabaseGrid.RowCount = _itemDatabaseVisibleCount;
        _itemDatabaseStatusLabel.Text = status ?? FormatItemDatabaseStatus();
        _itemDatabaseGrid.Invalidate();
    }

    private string FormatItemDatabaseStatus()
        => _itemDatabaseResults.Count == 0
            ? "匹配 0 个物品"
            : $"已显示 {_itemDatabaseVisibleCount:N0} / 共 {_itemDatabaseResults.Count:N0} 个物品";

    private void OnItemDatabaseScroll(object? sender, ScrollEventArgs e)
    {
        if (e.ScrollOrientation != ScrollOrientation.VerticalScroll
            || _expandingItemDatabaseRows
            || _itemDatabaseVisibleCount >= _itemDatabaseResults.Count
            || _itemDatabaseGrid.FirstDisplayedScrollingRowIndex < 0)
        {
            return;
        }

        var lastDisplayedRow = _itemDatabaseGrid.FirstDisplayedScrollingRowIndex
                               + _itemDatabaseGrid.DisplayedRowCount(includePartialRow: true);
        if (lastDisplayedRow < _itemDatabaseVisibleCount - 2)
        {
            return;
        }

        _expandingItemDatabaseRows = true;
        try
        {
            _itemDatabaseVisibleCount = Math.Min(
                _itemDatabaseVisibleCount + ItemDatabasePageSize,
                _itemDatabaseResults.Count);
            _itemDatabaseGrid.RowCount = _itemDatabaseVisibleCount;
            _itemDatabaseStatusLabel.Text = FormatItemDatabaseStatus();
        }
        finally
        {
            _expandingItemDatabaseRows = false;
        }
    }

    private void CancelItemDatabaseFilter()
    {
        var cancellation = _itemDatabaseFilterCancellation;
        _itemDatabaseFilterCancellation = null;
        if (cancellation is null)
        {
            return;
        }

        cancellation.Cancel();
    }

    private void OnItemDatabaseCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _itemDatabaseVisibleCount || e.ColumnIndex < 0)
        {
            return;
        }

        var suggestion = _itemDatabaseResults[e.RowIndex];
        var displayName = Catalog.ResolveItemSuggestionName(suggestion.ItemId, suggestion.Name)
                          ?? string.Empty;
        e.Value = _itemDatabaseGrid.Columns[e.ColumnIndex].Name switch
        {
            "Icon" => Catalog.GetItem(suggestion.ItemId),
            "ItemId" => suggestion.ItemId.ToString(CultureInfo.InvariantCulture),
            "Name" => displayName,
            "Add" => "添加至列表",
            _ => null
        };
    }

    private void OnItemDatabaseCellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0
            || e.RowIndex >= _itemDatabaseVisibleCount
            || e.ColumnIndex < 0
            || _itemDatabaseGrid.Columns[e.ColumnIndex].Name != "Add")
        {
            return;
        }

        var suggestion = _itemDatabaseResults[e.RowIndex];
        var name = Catalog.ResolveItemSuggestionName(suggestion.ItemId, suggestion.Name);
        if (string.IsNullOrWhiteSpace(name))
        {
            UiContentDialog.Show(
                $"当前物品数据库缺少 itemId {suggestion.ItemId} 的名称，请更新技能/物品数据包后再添加。",
                "物品列表",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        AddItemsListFromDatabase(new ItemSuggestion(suggestion.ItemId, name));
    }

    private void AddItemsListFromDatabase(ItemSuggestion suggestion)
    {
        if (_currentDocument is null)
        {
            UiContentDialog.Show("请先选择一个职业文件。", "物品列表", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!_currentDocument.IsModernFormat)
        {
            UiContentDialog.Show("旧版稀疏索引格式暂不支持添加物品。", "物品列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _itemsListGrid.EndEdit();
        if (!TryValidateItemsList(out var validationError))
        {
            UiContentDialog.Show(validationError, "物品列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        WriteBackItemsList();
        if (_currentDocument.ItemsList.Any(item => item.ItemId == suggestion.ItemId))
        {
            UiContentDialog.Show(
                $"已有此物品：{suggestion.Name}（{suggestion.ItemId}）",
                "物品列表",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var usedIndices = _currentDocument.ItemsList
            .Select(item => item.Index)
            .Where(index => index >= 1)
            .ToHashSet();
        var nextIndex = 1;
        while (usedIndices.Contains(nextIndex))
        {
            nextIndex++;
        }

        var entry = new ClassBlocksStore.ItemsListEntry
        {
            ItemId = suggestion.ItemId,
            Index = nextIndex,
            Name = suggestion.Name
        };
        _currentDocument.ItemsList.Add(entry);
        Catalog.RegisterItem(suggestion.ItemId, suggestion.Name);

        var rowIndex = _itemsListGrid.Rows.Add(
            suggestion.ItemId.ToString(CultureInfo.InvariantCulture),
            nextIndex.ToString(CultureInfo.InvariantCulture),
            Catalog.GetItem(suggestion.ItemId)!,
            suggestion.Name);
        var row = _itemsListGrid.Rows[rowIndex];
        row.Tag = entry;
        _itemsListSearchBox.Clear();
        ApplyItemsListFilter();
        row.Selected = true;
        _itemsListGrid.CurrentCell = row.Cells["ItemId"];
        _itemsListGrid.FirstDisplayedScrollingRowIndex = rowIndex;
        MarkDirty();
    }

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
                    var addedRowIndex = _statesGrid.Rows.Add(selectedValue, "×");
                    var addedCell = _statesGrid.Rows[addedRowIndex].Cells[columnIndex];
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
            _traitsOptionsPanel.Visible = IsForever || _currentSpec?.Traits is { HasAny: true };
        }
        if (_currentSpec is null) return;
        foreach (var entry in _currentSpec.Talents)
        {
            Catalog.Register(entry.SpellId, entry.Name);
            _talentsGrid.Rows.Add(Catalog.Get(entry.SpellId)!, entry.Name,
                entry.SpellId.ToString(CultureInfo.InvariantCulture), "×");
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
            _currentGrid.Rows.Add(identifier, "×");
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

    private void FillOverridesGrid()
    {
        _overridesGrid.Rows.Clear();
        if (_currentSpec is null) return;
        foreach (var entry in _currentSpec.Overrides.OrderBy(entry => entry.OriginalId))
        {
            var values = new object[8];
            values[0] = entry.Name;
            values[1] = entry.OriginalId.ToString(CultureInfo.InvariantCulture);
            for (var slot = 0; slot < OverrideSpellLayout.TargetCount; slot++)
                values[slot + 2] = entry.TargetIds[slot]?.ToString(CultureInfo.InvariantCulture) ?? "";
            values[7] = "×";
            _overridesGrid.Rows.Add(values);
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

    private void ScheduleSpellDatabaseFilter()
    {
        _spellDatabaseFilterTimer.Stop();
        _spellDatabaseFilterVersion++;
        CancelSpellDatabaseFilter();
        if (!_spellDatabaseGrid.IsHandleCreated || IsDisposed || Disposing)
        {
            return;
        }

        if (!Catalog.IsPackageAvailable)
        {
            ApplySpellDatabaseResults(SpellDatabaseResultSet.Empty, $"{Catalog.Version} 技能数据不可用，请更新数据包");
            return;
        }

        _spellDatabaseStatusLabel.Text = "正在筛选…";
        _spellDatabaseFilterTimer.Start();
    }

    private void RefreshSpellDatabase()
    {
        if (IsDisposed || Disposing || !_spellDatabaseGrid.IsHandleCreated)
        {
            return;
        }

        _spellDatabaseFilterTimer.Stop();
        _spellDatabaseFilterVersion++;
        CancelSpellDatabaseFilter();
        var packageAvailable = Catalog.IsPackageAvailable;
        _spellDatabaseFilterBox.Enabled = packageAvailable;
        if (!packageAvailable)
        {
            ApplySpellDatabaseResults(SpellDatabaseResultSet.Empty, $"{Catalog.Version} 技能数据不可用，请更新数据包");
            return;
        }

        if (string.IsNullOrWhiteSpace(_spellDatabaseFilterBox.Text))
        {
            var snapshot = Catalog.GetSuggestionsSnapshot();
            ApplySpellDatabaseResults(SpellDatabaseResultSet.FromAll(snapshot));
            return;
        }

        _spellDatabaseStatusLabel.Text = "正在筛选…";
        _ = ApplySpellDatabaseFilterAsync();
    }

    private async Task ApplySpellDatabaseFilterAsync()
    {
        if (IsDisposed || Disposing || !_spellDatabaseGrid.IsHandleCreated)
        {
            return;
        }

        var version = _spellDatabaseFilterVersion;
        var query = _spellDatabaseFilterBox.Text.Trim();
        var snapshot = Catalog.GetSuggestionsSnapshot();
        var registeredNames = Catalog.GetRegisteredSpellNamesSnapshot();
        if (string.IsNullOrEmpty(query))
        {
            ApplySpellDatabaseResults(SpellDatabaseResultSet.FromAll(snapshot));
            return;
        }

        var cancellation = new CancellationTokenSource();
        _spellDatabaseFilterCancellation = cancellation;
        try
        {
            var results = await Task.Run(
                () => SpellDatabaseQuery.Filter(snapshot, registeredNames, query, cancellation.Token),
                cancellation.Token);
            if (cancellation.IsCancellationRequested
                || version != _spellDatabaseFilterVersion
                || IsDisposed
                || Disposing)
            {
                return;
            }

            ApplySpellDatabaseResults(results);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(_spellDatabaseFilterCancellation, cancellation))
            {
                _spellDatabaseFilterCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private void ApplySpellDatabaseResults(SpellDatabaseResultSet results, string? status = null)
    {
        _spellDatabaseGrid.ClearSelection();
        _spellDatabaseGrid.CurrentCell = null;
        _spellDatabaseResults = results;
        _spellDatabaseVisibleCount = Math.Min(SpellDatabasePageSize, results.Count);
        _spellDatabaseGrid.RowCount = _spellDatabaseVisibleCount;
        _spellDatabaseStatusLabel.Text = status ?? FormatSpellDatabaseStatus();
        _spellDatabaseGrid.Invalidate();
    }

    private string FormatSpellDatabaseStatus()
        => _spellDatabaseResults.Count == 0
            ? "匹配 0 个技能"
            : $"已显示 {_spellDatabaseVisibleCount:N0} / 共 {_spellDatabaseResults.Count:N0} 个技能";

    private void OnSpellDatabaseScroll(object? sender, ScrollEventArgs e)
    {
        if (e.ScrollOrientation != ScrollOrientation.VerticalScroll
            || _expandingSpellDatabaseRows
            || _spellDatabaseVisibleCount >= _spellDatabaseResults.Count
            || _spellDatabaseGrid.FirstDisplayedScrollingRowIndex < 0)
        {
            return;
        }

        var lastDisplayedRow = _spellDatabaseGrid.FirstDisplayedScrollingRowIndex
                               + _spellDatabaseGrid.DisplayedRowCount(includePartialRow: true);
        if (lastDisplayedRow < _spellDatabaseVisibleCount - 2)
        {
            return;
        }

        _expandingSpellDatabaseRows = true;
        try
        {
            _spellDatabaseVisibleCount = Math.Min(
                _spellDatabaseVisibleCount + SpellDatabasePageSize,
                _spellDatabaseResults.Count);
            _spellDatabaseGrid.RowCount = _spellDatabaseVisibleCount;
            _spellDatabaseStatusLabel.Text = FormatSpellDatabaseStatus();
        }
        finally
        {
            _expandingSpellDatabaseRows = false;
        }
    }

    private void CancelSpellDatabaseFilter()
    {
        var cancellation = _spellDatabaseFilterCancellation;
        _spellDatabaseFilterCancellation = null;
        if (cancellation is null)
        {
            return;
        }

        cancellation.Cancel();
    }

    private void OnSpellDatabaseCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _spellDatabaseVisibleCount || e.ColumnIndex < 0)
        {
            return;
        }

        var suggestion = _spellDatabaseResults[e.RowIndex];
        var displayName = Catalog.ResolveSuggestionName(suggestion.SpellId, suggestion.Name) ?? string.Empty;
        e.Value = _spellDatabaseGrid.Columns[e.ColumnIndex].Name switch
        {
            "Icon" => Catalog.Get(suggestion.SpellId),
            "SpellId" => suggestion.SpellId.ToString(CultureInfo.InvariantCulture),
            "Name" => displayName,
            "Add" => "添加至列表",
            _ => null
        };
    }

    private void OnSpellDatabaseCellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0
            || e.RowIndex >= _spellDatabaseVisibleCount
            || e.ColumnIndex < 0
            || _spellDatabaseGrid.Columns[e.ColumnIndex].Name != "Add")
        {
            return;
        }

        var suggestion = _spellDatabaseResults[e.RowIndex];
        var name = Catalog.ResolveSuggestionName(suggestion.SpellId, suggestion.Name);
        if (string.IsNullOrWhiteSpace(name))
        {
            UiContentDialog.Show(
                $"当前技能数据库缺少 spellId {suggestion.SpellId} 的名称，请更新技能数据包后再添加。",
                "技能列表",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        AddSpellFromDatabase(new SpellSuggestion(suggestion.SpellId, name));
    }

    private void FillGroupEditors()
    {
        _groupAurasGrid.Rows.Clear();
        if (_currentSpec?.Group is { } group)
        {
            _groupEnabledBox.Checked = true;
            _groupHasHealthBox.Checked = true;
            _groupHasRoleBox.Checked = true;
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
        _groupHasHealthBox.Enabled = false;
        _groupHasRoleBox.Enabled = false;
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
            + _groupDispelBoxes.Values.Count(box => box.Checked) + (_groupHasClassBox.Checked ? 1 : 0);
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
        _groupPixelSummary.Text = $"自动分配（生命4项独立行）{Environment.NewLine}"
            + $"主行每人 {fields} 格{Environment.NewLine}"
            + $"{GroupStateLayout.SlotCount} 人共 {GroupStateLayout.SlotCount * fields} 格";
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

    private void CommitCurrentSpecFromUi()
    {
        if (_currentSpec is null || _currentDocument is null || !_currentDocument.IsModernFormat)
        {
            return;
        }

        _itemsGrid.EndEdit();
        _equippedItemsGrid.EndEdit();
        _spellsGrid.EndEdit();
        _aurasGrid.EndEdit();
        NormalizeFixedStateNames(_currentSpec);
        WriteBackStatesCategory(_lastStateCategory);

        WriteBackAuras(_lastAuraBucket);
        WriteBackSpells();
        WriteBackItems();
        WriteBackEquippedItems();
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

    private void AddSpellFromDatabase(SpellSuggestion suggestion)
    {
        if (_currentDocument is null)
        {
            UiContentDialog.Show("请先选择一个职业文件。", "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!_currentDocument.IsModernFormat)
        {
            UiContentDialog.Show("旧版稀疏索引格式暂不支持添加技能。", "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _spellsListGrid.EndEdit();
        if (!TryValidateSpellsList(out var validationError))
        {
            UiContentDialog.Show(validationError, "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        WriteBackSpellsList();
        if (_currentDocument.SpellsList.Any(entry => entry.SpellId == suggestion.SpellId))
        {
            UiContentDialog.Show(
                $"已有此技能：{suggestion.Name}（{suggestion.SpellId}）",
                "技能列表",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var usedIndices = _currentDocument.SpellsList
            .Select(entry => entry.Index)
            .Where(index => index >= 1 && index <= MaxEditableSpellIndex)
            .ToHashSet();
        var sameNameIndices = IsForever
            ? _currentDocument.SpellsList.Where(entry => entry.Name == suggestion.Name)
                .Select(entry => entry.Index).Distinct().ToArray() : [];
        var nextIndex = sameNameIndices.Length == 1 ? sameNameIndices[0]
            : Enumerable.Range(1, MaxEditableSpellIndex).FirstOrDefault(index => !usedIndices.Contains(index));
        if (nextIndex == 0)
        {
            UiContentDialog.Show($"索引 1–{MaxEditableSpellIndex} 已全部使用，无法继续添加技能。", "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var entry = new ClassBlocksStore.SpellsListEntry
        {
            SpellId = suggestion.SpellId,
            Index = nextIndex,
            Name = suggestion.Name
        };
        _currentDocument.SpellsList.Add(entry);
        Catalog.Register(suggestion.SpellId, suggestion.Name);

        FillSpellsListGrid();
        var row = _spellsListGrid.Rows.Cast<DataGridViewRow>().Single(item => ReferenceEquals(item.Tag, entry));
        _spellsListSearchBox.Clear();
        ApplySpellsListFilter();
        row.Selected = true;
        _spellsListGrid.CurrentCell = row.Cells["SpellId"];
        _spellsListGrid.FirstDisplayedScrollingRowIndex = row.Index;

        MarkDirty();
    }

    private void OnSpellIconCatalogChanged()
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(OnSpellIconCatalogChanged);
            return;
        }

        RefreshSpellDatabase();
        RefreshItemDatabase();
        foreach (var grid in new[] { _spellsGrid, _spellsListGrid })
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!row.IsNewRow)
                {
                    UpdateSpellGridIcon(row);
                }
            }

            grid.Invalidate();
        }

        foreach (var grid in new[] { _itemsGrid, _itemsListGrid })
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!row.IsNewRow)
                {
                    UpdateItemGridIcon(row);
                }
            }

            grid.Invalidate();
        }

        _itemDatabaseGrid.Invalidate();

        foreach (var grid in new[] { _aurasGrid, _groupAurasGrid })
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                UpdateAuraGridIcon(row);
            }

            grid.Invalidate();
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

        var editedNames = new List<string>();
        foreach (DataGridViewRow row in _statesGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var name = row.Cells["Name"].Value?.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(name))
            {
                editedNames.Add(name);
            }
        }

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
        list.InsertRange(Math.Min(insertIndex, list.Count), editedNames);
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
            _currentSpec.Group = null;
            return;
        }

        var group = new ClassBlocksStore.GroupBlocks();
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
            CastCountdown = _nameplateCastCountdownBox.Checked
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

    private void MarkDirty()
    {
        if (_suppressUi)
        {
            return;
        }

        SetDirty(true);
        if (_statusLabel.Text != "已修改（未保存）")
        {
            _statusLabel.Text = "已修改（未保存）";
        }

        RefreshConfigTreeBadges();
    }

    private void SetDirty(bool dirty)
    {
        if (_dirty == dirty)
        {
            _saveButton.Enabled = dirty;
            return;
        }

        _dirty = dirty;
        _saveButton.Enabled = dirty;
        SyncFooterStatusPill();
        DirtyStateChanged?.Invoke(dirty);
    }

    private bool ConfirmDiscard()
        => UiContentDialog.Show("当前修改尚未保存，确定丢弃吗？", "配置", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
           == DialogResult.Yes;

    private void SelectClassInList(int? classId)
    {
        if (classId is null || _classItems.All(item => item.ClassId != classId))
        {
            return;
        }

        _classStrip.SelectClassId(classId);
        if (_currentSpecId is { } specId)
        {
            _specStrip.SelectSpecId(specId);
        }
    }

    private void ClearGrids()
    {
        FillTimelineEditors();
        _statesGrid.Rows.Clear();
        FillAurasGrid();
        _spellsGrid.Rows.Clear();
        _talentsGrid.Rows.Clear();
        _talentsSearchBox.Clear();
        _traitsSpentBox.Checked = false;
        _traitsRanksBox.Checked = false;
        if (_traitsOptionsPanel is not null)
        {
            _traitsOptionsPanel.Visible = IsForever;
        }
        _overridesGrid.Rows.Clear();
        _currentGrid.Rows.Clear();
        _spellsSearchBox.Clear();
        _itemsGrid.Rows.Clear();
        _itemsSearchBox.Clear();
        FillEquippedItemsGrid();
        _itemsListGrid.Rows.Clear();
        _itemsListSearchBox.Clear();
        _spellsListGrid.Rows.Clear();
        _spellsListSearchBox.Clear();
        _groupAurasGrid.Rows.Clear();
        _nameplateAurasGrid.Rows.Clear();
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

    private void MoveSelectedRow(DataGridView grid, int delta)
    {
        if (grid.CurrentRow is null || grid.CurrentRow.IsNewRow)
        {
            return;
        }

        var index = grid.CurrentRow.Index;
        var target = index + delta;
        while (target >= 0 && target < grid.Rows.Count && !grid.Rows[target].IsNewRow && !grid.Rows[target].Visible)
        {
            target += delta;
        }

        if (target < 0 || target >= grid.Rows.Count || grid.Rows[target].IsNewRow)
        {
            return;
        }

        var values = new object[grid.Columns.Count];
        var tags = new object?[grid.Columns.Count];
        for (var i = 0; i < grid.Columns.Count; i++)
        {
            var cell = grid.Rows[index].Cells[i];
            values[i] = cell.Value ?? (cell is DataGridViewCheckBoxCell ? false : DBNull.Value);
            tags[i] = cell.Tag;
        }

        grid.Rows.RemoveAt(index);
        grid.Rows.Insert(target, values);
        for (var i = 0; i < grid.Columns.Count; i++)
        {
            grid.Rows[target].Cells[i].Tag = tags[i];
        }
        grid.ClearSelection();
        grid.Rows[target].Selected = true;
        grid.CurrentCell = grid.Rows[target].Cells[0];
        MarkDirty();
    }

    private static IEnumerable<long> ParseIdList(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            yield break;
        }

        foreach (var part in text.Split([',', ' ', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (long.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                yield return id;
            }
        }
    }

    private static decimal Clamp(NumericUpDown box, int value)
        => Math.Min(box.Maximum, Math.Max(box.Minimum, value));

    private static void NormalizeFixedStateNames(ClassBlocksStore.SpecBlocks spec)
    {
        var states = spec.NestedStates
            ? spec.CategorizedStates[ClassStateCatalog.CategoryState]
            : spec.FlatStates;
        states.RemoveAll(IsHiddenStateName);
        states.InsertRange(0, FixedStateNames);
    }

    private static bool IsHiddenStateName(string? name)
        => name is not null && FixedStateNames.Contains(name, StringComparer.Ordinal);

    private readonly record struct ItemDatabaseRange(int SourceIndex, int Count);

    private sealed class ItemDatabaseResultSet
    {
        private readonly IReadOnlyList<ItemSuggestion> _source;
        private readonly ItemDatabaseRange[]? _ranges;
        private readonly int[]? _indices;

        private ItemDatabaseResultSet(
            IReadOnlyList<ItemSuggestion> source,
            ItemDatabaseRange[]? ranges,
            int[]? indices,
            int count)
        {
            _source = source;
            _ranges = ranges;
            _indices = indices;
            Count = count;
        }

        public static ItemDatabaseResultSet Empty { get; } = new(
            Array.Empty<ItemSuggestion>(),
            Array.Empty<ItemDatabaseRange>(),
            null,
            0);

        public int Count { get; }

        public ItemSuggestion this[int index]
        {
            get
            {
                if (index < 0 || index >= Count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }

                if (_indices is not null)
                {
                    return _source[_indices[index]];
                }

                var remaining = index;
                foreach (var range in _ranges!)
                {
                    if (remaining < range.Count)
                    {
                        return _source[range.SourceIndex + remaining];
                    }

                    remaining -= range.Count;
                }

                throw new ArgumentOutOfRangeException(nameof(index));
            }
        }

        public static ItemDatabaseResultSet FromAll(IReadOnlyList<ItemSuggestion> source)
            => source.Count == 0
                ? Empty
                : new ItemDatabaseResultSet(
                    source,
                    [new ItemDatabaseRange(0, source.Count)],
                    null,
                    source.Count);

        public static ItemDatabaseResultSet FromRanges(
            IReadOnlyList<ItemSuggestion> source,
            ItemDatabaseRange[] ranges)
        {
            var count = ranges.Sum(range => range.Count);
            return count == 0
                ? Empty
                : new ItemDatabaseResultSet(source, ranges, null, count);
        }

        public static ItemDatabaseResultSet FromIndices(
            IReadOnlyList<ItemSuggestion> source,
            int[] indices)
            => indices.Length == 0
                ? Empty
                : new ItemDatabaseResultSet(source, null, indices, indices.Length);
    }

    private sealed record ClassListItem(int ClassId, string Name, string FileName, bool IsModern, string? Error = null)
    {
        public override string ToString()
            => Error is not null ? $"{Name}（错误）" : IsModern ? Name : $"{Name}（旧格式）";
    }

    private sealed record SpecOption(int ClassId, int Id, string Name)
    {
        public override string ToString() => Name;
    }
}
