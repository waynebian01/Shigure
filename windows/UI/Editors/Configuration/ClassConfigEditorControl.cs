using System.Drawing;
using System.Globalization;

namespace Core;

public sealed record ClassConfigPostSaveResult(
    string? AddonSyncIssue,
    int SavedModuleCount,
    IReadOnlyList<string> ModuleWarnings);

/// <summary>
/// 图形化编辑 Yonaguni class/*.lua 的 ClassBlocks（states / auras / spells / items / group），
/// 并编辑同文件中的 spellsList 与 itemsList。
/// </summary>
public sealed partial class ClassConfigEditorControl : UserControl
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
    private Label _traitsCaptionLabel = null!;
    private readonly DataGridView _overridesGrid = new UiThemedDataGridView();
    private readonly DataGridView _currentGrid = new UiThemedDataGridView();
    private readonly DataGridView _usableGrid = new UiThemedDataGridView();
    private readonly UiToggleSwitch _timelineEnabledBox = new();
    private readonly Label _timelineHint = new();
    private readonly TextBox _spellsSearchBox = new UiThemedTextBox();
    private readonly DataGridView _itemsGrid = new UiThemedDataGridView();
    private readonly TextBox _itemsSearchBox = new UiThemedTextBox();
    private readonly DataGridView _equippedItemsGrid = new UiThemedDataGridView();
    private readonly Label _equippedItemsPixelSummary = new() { AutoSize = true };
    private readonly DataGridView _totemsGrid = new UiThemedDataGridView();
    private readonly Label _totemsPixelSummary = new() { AutoSize = true };
    private readonly DataGridView _statsGrid = new UiThemedDataGridView();
    private readonly Label _statsPixelSummary = new() { AutoSize = true };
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
    private readonly CheckBox _groupHasAssistableBox = new();
    private readonly (CheckBox RemainingDuration, CheckBox TotalDuration, CheckBox Icon, CheckBox IsPlayer)[] _groupDebuffBoxes =
        new (CheckBox, CheckBox, CheckBox, CheckBox)[GroupStateLayout.DebuffSlotCount];
    private readonly DataGridView _groupAurasGrid = new UiThemedDataGridView();
    private readonly Label _nameplatePixelSummary = new() { AutoSize = true };
    private readonly UiToggleSwitch _nameplateEnabledBox = new();
    private readonly CheckBox _nameplateImprovedGarroteBox = new();
    private readonly CheckBox _nameplateThreatBox = new();
    private readonly CheckBox _nameplateCastSpellBox = new();
    private readonly CheckBox _nameplateCastCountdownBox = new();
    private readonly CheckBox _nameplateTargetBox = new();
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
            _toolTip.Dispose();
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
        => UiEditorHelpers.SyncFooterStatusPill(_statusPill, _dirty, _statusLabel.Text, "只读/未就绪", checkLegacyText: true);

    private const int PageStates = 0;
    private const int PageAuras = 1;
    private const int PageSpellCooldowns = 2;
    private const int PageItemCooldowns = 3;
    private const int PageEquippedItems = 4;
    private const int PageTotems = 5;
    private const int PageStats = 6;
    private const int PageTalents = 7;
    private const int PageOverrides = 8;
    private const int PageCurrentQueue = 9;
    private const int PageUsableSpells = 10;
    private const int PageTimeline = 11;
    private const int PageGroup = 12;
    private const int PageNameplates = 13;
    private const int PageSpellsList = 14;
    private const int PageItemsList = 15;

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
            new ConfigTreeNode($"page:{PageTotems}", TotemLayout.Category, tooltip: "玩家图腾槽位（1–6）像素监控"),
            new ConfigTreeNode($"page:{PageStats}", PlayerStatLayout.Category, tooltip: "玩家角色属性像素监控"),
            new ConfigTreeNode($"page:{PageTalents}", "天赋", tooltip: "天赋像素监控"),
            new ConfigTreeNode($"page:{PageOverrides}", "替换技", tooltip: "技能替换映射"),
            new ConfigTreeNode($"page:{PageCurrentQueue}", "技能列队", tooltip: "技能列队状态监控"),
            new ConfigTreeNode($"page:{PageUsableSpells}", "技能可用", tooltip: "技能可用状态监控（IsSpellUsable）"),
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
            WrapInDarkSectionCard(BuildTotemsPage()),
            WrapInDarkSectionCard(BuildStatsPage()),
            WrapInDarkSectionCard(BuildTalentsPage()),
            WrapInDarkSectionCard(BuildOverridesPage()),
            WrapInDarkSectionCard(BuildCurrentQueuePage()),
            WrapInDarkSectionCard(BuildUsableSpellsPage()),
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
            case PageTotems:
                _totemsGrid.EndEdit();
                WriteBackTotems();
                break;
            case PageStats:
                _statsGrid.EndEdit();
                WriteBackStats();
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
            case PageUsableSpells:
                _usableGrid.EndEdit();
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
                PageTotems => TotemLayout.Category,
                PageStats => PlayerStatLayout.Category,
                PageTalents => "天赋",
                PageOverrides => "替换技",
                PageCurrentQueue => "技能列队",
                PageUsableSpells => "技能可用",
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
                    count = _statesGrid.Rows.Cast<DataGridViewRow>()
                        .Count(row => !row.IsNewRow && row.Cells["Enabled"].Value is true);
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

            var totemsCount = _editorTabIndex == PageTotems
                ? CountEnabledTotemRows()
                : spec.Totems.Count;
            if (totemsCount > 0)
            {
                badges[$"page:{PageTotems}"] = (totemsCount.ToString(CultureInfo.InvariantCulture), false);
            }

            var statsCount = _editorTabIndex == PageStats
                ? CountEnabledStatRows()
                : PlayerStatLayout.GetSupportedStats(IsForever).Count(def => spec.Stats.Contains(def.Key));
            if (statsCount > 0)
            {
                badges[$"page:{PageStats}"] = (statsCount.ToString(CultureInfo.InvariantCulture), false);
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

            var usableSpellsCount = _editorTabIndex == PageUsableSpells
                ? CountNonEmptyGridRows(_usableGrid, "Identifier")
                : spec.Usable.Count;
            if (usableSpellsCount > 0)
            {
                badges[$"page:{PageUsableSpells}"] = (usableSpellsCount.ToString(CultureInfo.InvariantCulture), false);
            }

            if (!IsForever && (_editorTabIndex == PageTimeline ? _timelineEnabledBox.Checked : spec.Timeline == true))
            {
                badges[$"page:{PageTimeline}"] = ("开", true);
            }

            var groupEnabled = _editorTabIndex == PageGroup ? _groupEnabledBox.Checked : spec.Group?.GroupSwitch == true;
            if (groupEnabled)
            {
                var auraCount = _editorTabIndex == PageGroup
                    ? CountNonEmptyGridRows(_groupAurasGrid, "Name", "SpellId", "SpellIds")
                    : spec.Group?.Auras.Count ?? 0;
                badges[$"page:{PageGroup}"] = (auraCount > 0 ? $"开·{auraCount}" : "开", true);
            }

            var nameplateAuraCount = _editorTabIndex == PageNameplates
                ? CountNonEmptyGridRows(_nameplateAurasGrid, "Name", "SpellId", "SpellIds")
                : spec.Nameplates?.Auras.Count ?? 0;
            badges[$"page:{PageNameplates}"] = (nameplateAuraCount > 0 ? $"开·{nameplateAuraCount}" : "开", true);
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
                var path = Path.Combine(_classDirectory, AddonConventions.GetClassLuaFileName(classId, IsForever));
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
            var isForever = IsForever;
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
            if (!TryCommitTalents() || !TryCommitOverrides() || !TryCommitCurrent() || !TryCommitUsable())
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
            _traitsOptionsPanel.Visible = true;
            UpdateTraitsOptionsCopy();
        }
        _overridesGrid.Rows.Clear();
        _currentGrid.Rows.Clear();
        _usableGrid.Rows.Clear();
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



    private void MoveSelectedRow(DataGridView grid, int delta)
    {
        if (UiEditorHelpers.TryMoveSelectedRow(grid, delta))
        {
            MarkDirty();
        }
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

