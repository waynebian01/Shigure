using System.Drawing;
using System.Globalization;

namespace Core;

/// <summary>
/// 图形化编辑 Fuyutsui core/classmacros.lua 的 ClassMacros
/// （dynamicSpells / staticSpells / specialSpells）。
/// </summary>
public sealed class ClassMacrosEditorControl : UserControl
{
    private VersionedSpellIconCatalog Catalog => SpellIconCatalog.ForVersion(_resolveDataVersion());
    private readonly Func<string> _resolveDataVersion;
    private readonly Func<string?> _resolveClassMacrosPath;
    private readonly Func<string, int, Task<ClassConfigPostSaveResult>> _updateConfigAsync;

    private readonly ClassIconStrip _classStrip = new();
    private readonly List<ClassListItem> _classItems = new();
    private readonly Label _pathLabel = new();
    private readonly Label _statusLabel = new();
    private readonly UiStatusPill _statusPill = new() { AutoSize = true };
    private readonly ToolTip _toolTip = new();
    private readonly UiStatusPill _dynamicSlotsPill = new() { AutoSize = true, ShowDot = false };
    private readonly UiStatusPill _staticSlotsPill = new() { AutoSize = true, ShowDot = false };
    private readonly UiStatusPill _specialSlotsPill = new() { AutoSize = true, ShowDot = false };
    private readonly UiStatusPill _totalSlotsPill = new() { AutoSize = true };
    private readonly MacroCapacityBar _capacityBar = new();
    private readonly Button _reloadButton;
    private readonly Button _saveButton;

    private readonly DataGridView _dynamicGrid = new UiThemedDataGridView();
    private readonly DataGridView _staticGrid = new UiThemedDataGridView();
    private readonly DataGridView _specialGrid = new UiThemedDataGridView();

    private IReadOnlyDictionary<string, string> _macroBodies =
        new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly Dictionary<string, List<long>> _classSpellIdsByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<long>> _classItemIdsByName = new(StringComparer.Ordinal);
    private ClassMacrosStore.MacrosDocument? _document;
    private ClassMacrosStore.ClassMacros? _currentMacros;
    private string? _currentClassFile;
    private int? _currentClassId;
    private bool _suppressUi;
    private bool _updatingDerivedColumns;
    private bool _dirty;

    private readonly bool _embeddedInConfig;
    private Action<int>? _selectSectionTab;
    private int? _preferredClassId;
    private int _lastDynamicCount;
    private int _lastStaticCount;
    private int _lastSpecialCount;
    private int _lastTotalSlots;

    internal event Action<bool>? DirtyStateChanged;
    internal event Action<string, UiToastKind>? ToastRequested;
    internal event Action? CountsChanged;
    internal bool HasUnsavedChanges => _dirty;

    public ClassMacrosEditorControl(
        Func<string?> resolveClassMacrosPath,
        Func<string, int, Task<ClassConfigPostSaveResult>> updateConfigAsync,
        Func<string>? resolveDataVersion = null,
        bool embeddedInConfig = false)
    {
        _resolveClassMacrosPath = resolveClassMacrosPath;
        _updateConfigAsync = updateConfigAsync;
        _resolveDataVersion = resolveDataVersion ?? (() => "Retail");
        _embeddedInConfig = embeddedInConfig;
        _reloadButton = UiTheme.CreateButton("刷新", UiTheme.ButtonKind.Secondary);
        _saveButton = UiTheme.CreateButton("保存", UiTheme.ButtonKind.Primary);
        InitializeComponent();
        SpellIconCatalog.CatalogChanged += OnSpellIconCatalogChanged;
        ReloadFromAddon();
    }

    internal void SelectMacroSection(int index)
        => _selectSectionTab?.Invoke(index);

    internal (int DynamicCount, int StaticCount, int SpecialCount, int TotalSlots) GetMacroCounts()
        => (_lastDynamicCount, _lastStaticCount, _lastSpecialCount, _lastTotalSlots);

    internal bool TrySelectClass(int classId)
    {
        _preferredClassId = classId;
        var index = _classItems.FindIndex(item => item.ClassId == classId);
        if (index < 0)
        {
            return true;
        }

        if (_currentClassId == classId)
        {
            return true;
        }

        var previousClassId = _currentClassId;
        _suppressUi = true;
        try
        {
            _classStrip.SelectIndex(index);
        }
        finally
        {
            _suppressUi = false;
        }

        SelectClassFromStrip();
        return _currentClassId == classId || previousClassId == classId;
    }

    internal void TriggerSave()
    {
        if (_saveButton.Enabled)
        {
            _saveButton.PerformClick();
        }
    }

    internal void TriggerReload()
    {
        if (_reloadButton.Enabled)
        {
            _reloadButton.PerformClick();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SpellIconCatalog.CatalogChanged -= OnSpellIconCatalogChanged;
        }

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        Dock = DockStyle.Fill;
        BackColor = _embeddedInConfig ? UiTheme.SurfaceRaised : UiTheme.Surface;
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateUiFont(9F);

        if (_embeddedInConfig)
        {
            var embeddedEditor = BuildEditor();
            embeddedEditor.Dock = DockStyle.Fill;
            Controls.Add(embeddedEditor);
            return;
        }

        _classStrip.SelectionChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                SelectClassFromStrip();
            }
        };

        var iconStack = UiTheme.CreateIconStripStack(_classStrip);
        iconStack.Dock = DockStyle.None;
        iconStack.Margin = Padding.Empty;
        var iconViewport = new UiThemedPanel
        {
            AutoScroll = true,
            Margin = Padding.Empty
        };
        iconViewport.Controls.Add(iconStack);
        var iconCard = UiTheme.CreateIconStripCard(iconViewport);
        var iconArea = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        iconArea.Controls.Add(iconCard);
        var editor = BuildEditor();
        editor.Dock = DockStyle.Fill;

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
            ClassIconStrip.StripHeight + UiTheme.IconStripCardPadding * 2 + UiTheme.PageGap));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(iconArea, 0, 0);
        page.Controls.Add(editor, 0, 1);

        Controls.Add(UiTheme.CreateFixedWidthPageHost(page, UiTheme.EditorPageWidth));

        void SyncIconStackRow()
        {
            var stripHeight = _classStrip.ScaledHeight;
            var iconCount = _classStrip.Controls.Count;
            var iconWidth = UiTheme.Scale(this, ClassIconStrip.StripPadding * 2
                + iconCount * ClassIconStrip.CellSize
                + Math.Max(0, iconCount - 1) * ClassIconStrip.CellGap);
            var cardWidth = Math.Min(iconArea.ClientSize.Width,
                iconWidth + iconCard.Padding.Horizontal);
            var needsScroll = iconWidth > Math.Max(0, cardWidth - iconCard.Padding.Horizontal);
            var cardHeight = stripHeight + iconCard.Padding.Vertical
                + (needsScroll ? SystemInformation.HorizontalScrollBarHeight : 0);
            var rowHeight = cardHeight + UiTheme.PageGap;
            if (Math.Abs(page.RowStyles[0].Height - rowHeight) > 0.5F)
            {
                page.RowStyles[0].Height = rowHeight;
            }
            if (iconCard.Bounds != new Rectangle(0, 0, cardWidth, cardHeight))
            {
                iconCard.SetBounds(0, 0, cardWidth, cardHeight);
            }
            if (iconStack.Bounds != new Rectangle(0, 0, iconWidth, stripHeight))
            {
                iconStack.SetBounds(0, 0, iconWidth, stripHeight);
            }
            if (iconStack.RowStyles.Count >= 1)
            {
                if (Math.Abs(iconStack.RowStyles[0].Height - stripHeight) > 0.5F)
                {
                    iconStack.RowStyles[0] = new RowStyle(SizeType.Absolute, stripHeight);
                }
            }
        }

        HandleCreated += (_, _) => BeginInvoke(SyncIconStackRow);
        _classStrip.HandleCreated += (_, _) => SyncIconStackRow();
        iconArea.Resize += (_, _) => SyncIconStackRow();
        iconViewport.Resize += (_, _) => SyncIconStackRow();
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

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static void StyleActionButton(Button button)
    {
        UiTheme.StyleActionButton(button);
        button.Margin = new Padding(0, 0, 0, 8);
    }

    private Control BuildEditor()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = _embeddedInConfig ? UiTheme.SurfaceRaised : UiTheme.Surface,
            ColumnCount = 1,
            RowCount = 3,
            Margin = new Padding(0)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(BuildCapacityStrip(), 0, 0);
        root.Controls.Add(BuildSectionTabs(), 0, 1);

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
            ToastRequested?.Invoke("已从项目插件重新加载职业宏", UiToastKind.Info);
        };
        _saveButton.Click += async (_, _) => await SaveAndUpdateAsync();
        _toolTip.SetToolTip(_reloadButton, "从当前项目插件重新加载宏 (F5)");
        _toolTip.SetToolTip(_saveButton, "保存宏并同步游戏 (Ctrl+S)");
        actions.Controls.Add(_reloadButton);
        actions.Controls.Add(_saveButton);
        actionRow.Controls.Add(BuildFooterInfo(), 0, 0);
        actionRow.Controls.Add(actions, 1, 0);
        root.Controls.Add(actionRow, 0, 2);
        return root;
    }

    private Control BuildCapacityStrip()
    {
        var strip = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(14, 0, 14, 0)
        };
        strip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        strip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        strip.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var pills = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        _dynamicSlotsPill.Margin = new Padding(0, 0, 6, 0);
        _staticSlotsPill.Margin = new Padding(0, 0, 6, 0);
        _specialSlotsPill.Margin = new Padding(0);
        _dynamicSlotsPill.UpdateState("动态宏 0 槽", StatusPillTone.Info, showDot: false);
        _staticSlotsPill.UpdateState("静态宏 0", StatusPillTone.Neutral, showDot: false);
        _specialSlotsPill.UpdateState("特殊宏 0", StatusPillTone.Neutral, showDot: false);
        _toolTip.SetToolTip(_dynamicSlotsPill, "职业动态宏每项占用 40 个团队点名槽位");
        _toolTip.SetToolTip(_staticSlotsPill, "静态宏每项占 1 槽；空字符串保留槽位");
        _toolTip.SetToolTip(_specialSlotsPill, "特殊宏每项占 1 槽；空字符串保留槽位");
        pills.Controls.Add(_dynamicSlotsPill);
        pills.Controls.Add(_staticSlotsPill);
        pills.Controls.Add(_specialSlotsPill);

        _capacityBar.Dock = DockStyle.Fill;
        _capacityBar.Margin = new Padding(16, 0, 14, 0);

        _totalSlotsPill.Anchor = AnchorStyles.Right;
        _totalSlotsPill.Font = UiTheme.CreateMonoFont(8.5F, FontStyle.Bold);
        _totalSlotsPill.UpdateState($"0 / {FuyutsuiKeymapConverter.MacroSlotCapacity}", StatusPillTone.Accent);
        _toolTip.SetToolTip(_totalSlotsPill, "创建顺序：动态宏（每项 40 槽）→ 静态宏 → 特殊宏；空字符串保留槽位");

        strip.Controls.Add(pills, 0, 0);
        strip.Controls.Add(_capacityBar, 1, 0);
        strip.Controls.Add(_totalSlotsPill, 2, 0);
        return strip;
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
        _statusLabel.Text = "点击刷新以加载项目插件的 core\\classmacros.lua";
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
        else if (text.Contains("未找到", StringComparison.Ordinal))
        {
            _statusPill.UpdateState("未就绪", StatusPillTone.Warning);
        }
        else
        {
            _statusPill.UpdateState("可编辑", StatusPillTone.Accent);
        }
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

        var pages = new Control[]
        {
            BuildDynamicPage(),
            BuildArrayPage(_staticGrid, "class-macros-static", "完整宏", "注释", showParsedMacro: true),
            BuildArrayPage(
                _specialGrid,
                "class-macros-special",
                "完整宏",
                "注释",
                showParsedMacro: false,
                editSpecialSpell: true)
        };
        foreach (var page in pages)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            page.BackColor = UiTheme.SurfaceRaised;
            page.Padding = new Padding(UiTheme.CardPadding);
            contentHost.Controls.Add(page);
        }

        var tabs = _embeddedInConfig ? [] : new UiPillTab[3];
        var selectedIndex = -1;
        void SelectTab(int index)
        {
            if (index < 0 || index >= pages.Length || selectedIndex == index)
            {
                return;
            }

            selectedIndex = index;
            for (var i = 0; i < pages.Length; i++)
            {
                var selected = i == index;
                if (i < tabs.Length)
                {
                    tabs[i].Selected = selected;
                }
                pages[i].Visible = selected;
                if (selected)
                {
                    pages[i].BringToFront();
                    pages[i].PerformLayout();
                }
            }
        }

        _selectSectionTab = SelectTab;

        if (_embeddedInConfig)
        {
            SelectTab(0);
            return contentCard;
        }

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.TabBarHeight));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(0)
        };
        for (var i = 0; i < 3; i++)
        {
            tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        }

        var titles = new[] { "动态宏", "静态宏", "特殊宏" };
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

    private Control BuildDynamicPage()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            BackColor = UiTheme.SurfaceRaised,
            Margin = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var editor = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.SurfaceRaised,
            Margin = new Padding(0)
        };
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        ConfigureGrid(_dynamicGrid, "class-macros-dynamic");
        _dynamicGrid.Columns.Add(CreateMacroIconColumn());
        _dynamicGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "法术名（每项占 40 个团队点名槽）",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        _dynamicGrid.Columns.Add(CreateDeleteColumn());
        WireGrid(_dynamicGrid);
        editor.Controls.Add(_dynamicGrid, 0, 0);
        editor.Controls.Add(BuildMoveButtons(_dynamicGrid), 0, 1);
        root.Controls.Add(editor, 0, 0);
        return root;
    }

    private Control BuildArrayPage(
        DataGridView grid,
        string cacheKey,
        string textHeader,
        string commentHeader,
        bool showParsedMacro,
        bool editSpecialSpell = false)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.SurfaceRaised
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        ConfigureGrid(grid, cacheKey);
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Index",
            HeaderText = "顺序",
            Width = 72,
            ReadOnly = true
        });
        grid.Columns.Add(CreateMacroIconColumn());
        if (showParsedMacro)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Unit",
                HeaderText = "单位",
                Width = 72,
                ReadOnly = true
            });
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Condition",
                HeaderText = "条件",
                Width = 180,
                ReadOnly = true
            });
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Spell",
                HeaderText = "技能",
                Width = 180,
                ReadOnly = true
            });
        }
        else if (editSpecialSpell)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Spell",
                HeaderText = "技能",
                Width = 180
            });
        }

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Text",
            HeaderText = textHeader,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        if (!editSpecialSpell)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Comment", HeaderText = commentHeader, Width = 180 });
        }
        grid.Columns.Add(CreateDeleteColumn());
        WireGrid(grid);
        panel.Controls.Add(grid, 0, 0);
        panel.Controls.Add(BuildMoveButtons(grid), 0, 1);
        return panel;
    }

    private void WireGrid(DataGridView grid)
    {
        grid.CellContentClick += HandleDeleteClick;
        grid.CellFormatting += (_, e) => FormatMacroLineBreaks(grid, e);
        grid.CellParsing += (_, e) => ParseMacroLineBreaks(grid, e);
        grid.CellValueChanged += (_, e) =>
        {
            if (_updatingDerivedColumns)
            {
                return;
            }

            if (grid == _staticGrid
                && e.RowIndex >= 0
                && e.ColumnIndex >= 0
                && grid.Columns[e.ColumnIndex].Name is "Text" or "Comment")
            {
                UpdateMacroDisplay(grid, grid.Rows[e.RowIndex]);
            }

            if (e.RowIndex >= 0 && e.RowIndex < grid.Rows.Count)
            {
                UpdateMacroIcon(grid, grid.Rows[e.RowIndex]);
            }

            MarkDirty();
            UpdateOffsetHint();
        };
        grid.UserAddedRow += (_, _) =>
        {
            RenumberArrayRows(grid);
            MarkDirty();
            UpdateOffsetHint();
        };
        grid.RowsRemoved += (_, _) =>
        {
            if (!_suppressUi)
            {
                RenumberArrayRows(grid);
                MarkDirty();
                UpdateOffsetHint();
            }
        };
    }

    private Control BuildMoveButtons(DataGridView grid)
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = UiTheme.SurfaceRaised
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
    }

    // 宏文本底层保留真实换行（供解析及保存），表格中以字面量 \n 单行显示。
    private void FormatMacroLineBreaks(DataGridView grid, DataGridViewCellFormattingEventArgs e)
    {
        if ((grid != _staticGrid && grid != _specialGrid)
            || e.RowIndex < 0
            || e.ColumnIndex < 0
            || grid.Columns[e.ColumnIndex].Name != "Text"
            || e.Value is not string text)
        {
            return;
        }

        e.Value = text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Replace("\n", "\\n", StringComparison.Ordinal);
        e.FormattingApplied = true;
    }

    private void ParseMacroLineBreaks(DataGridView grid, DataGridViewCellParsingEventArgs e)
    {
        if ((grid != _staticGrid && grid != _specialGrid)
            || e.RowIndex < 0
            || e.ColumnIndex < 0
            || grid.Columns[e.ColumnIndex].Name != "Text"
            || e.Value is not string text)
        {
            return;
        }

        e.Value = text.Replace("\\n", "\n", StringComparison.Ordinal);
        e.ParsingApplied = true;
    }

    private static DataGridViewButtonColumn CreateDeleteColumn()
        => new()
        {
            Name = "Delete",
            HeaderText = "",
            Text = "×",
            UseColumnTextForButtonValue = true,
            Width = 44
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

    public void ReloadFromAddon()
    {
        if (_dirty && !ConfirmDiscard())
        {
            return;
        }

        _document = null;
        _currentMacros = null;
        _currentClassFile = null;
        _currentClassId = null;
        SetDirty(false);

        _suppressUi = true;
        try
        {
            _classItems.Clear();
            ClearGrids();

            var path = _resolveClassMacrosPath();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                _classStrip.SetItems([]);
                _pathLabel.Text = "未找到 core\\classmacros.lua";
                _statusLabel.Text = "请确认程序目录中包含当前插件的 core\\classmacros.lua 后点击刷新。";
                UpdateOffsetHint();
                return;
            }

            try
            {
                _document = ClassMacrosStore.Load(path);
                _macroBodies = ClassMacrosStore.LoadMacroBodies(path);
            }
            catch (Exception ex)
            {
                _classStrip.SetItems([]);
                _pathLabel.Text = path;
                _statusLabel.Text = $"加载失败: {ex.Message}";
                return;
            }

            _pathLabel.Text = path;
            foreach (var (classId, className) in ClassNames.GetClasses())
            {
                var classFile = ClassMacrosStore.ToClassFileKey(classId);
                var has = _document.Classes.ContainsKey(classFile);
                if (!has && path.Contains("Shingen", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                _classItems.Add(new ClassListItem(classId, className, classFile, has));
            }

            // 文件中有但 ClassNames 未覆盖的键
            foreach (var classFile in _document.ClassOrder)
            {
                if (_classItems.Any(x =>
                        x.ClassFile.Equals(classFile, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                _classItems.Add(new ClassListItem(0, classFile, classFile, true));
            }

            _classStrip.SetItems(_classItems
                .Select(item => (
                    (int?)item.ClassId,
                    item.HasData ? item.Name : $"{item.Name}（无数据）"))
                .ToList());
            _statusLabel.Text = $"已加载 {_document.Classes.Count} 个职业宏表";
            if (_classItems.Count > 0)
            {
                var preferredIndex = _preferredClassId is { } preferred
                    ? _classItems.FindIndex(item => item.ClassId == preferred)
                    : -1;
                _classStrip.SelectIndex(preferredIndex >= 0 ? preferredIndex : 0);
            }
        }
        finally
        {
            _suppressUi = false;
        }

        SelectClassFromStrip();
    }

    private void SelectClassFromStrip()
    {
        var index = _classStrip.SelectedIndex;
        if (index < 0 || index >= _classItems.Count)
        {
            return;
        }

        var item = _classItems[index];

        if (_dirty && _currentClassFile is not null
            && !_currentClassFile.Equals(item.ClassFile, StringComparison.OrdinalIgnoreCase)
            && !ConfirmDiscard())
        {
            _suppressUi = true;
            try
            {
                SelectClassInList(_currentClassFile);
            }
            finally
            {
                _suppressUi = false;
            }

            return;
        }

        var switching = _currentClassFile is not null
            && !_currentClassFile.Equals(item.ClassFile, StringComparison.OrdinalIgnoreCase);
        if (_dirty && switching)
        {
            // 丢弃：从源文本重新解析当前职业
            if (_document is not null)
            {
                try
                {
                    var reloaded = ClassMacrosStore.Load(_document.FilePath);
                    _document = reloaded;
                }
                catch
                {
                    // ignore
                }
            }

            SetDirty(false);
        }
        else if (switching)
        {
            CommitCurrentFromUi();
        }

        _currentClassFile = item.ClassFile;
        _currentClassId = item.ClassId > 0 ? item.ClassId : null;
        ReloadClassIconAliases();
        if (_document is null)
        {
            _currentMacros = null;
            ClearGrids();
            UpdateOffsetHint();
            return;
        }

        if (!_document.Classes.TryGetValue(item.ClassFile, out var macros))
        {
            macros = new ClassMacrosStore.ClassMacros();
            _document.Classes[item.ClassFile] = macros;
            if (!_document.ClassOrder.Contains(item.ClassFile, StringComparer.OrdinalIgnoreCase))
            {
                _document.ClassOrder.Add(item.ClassFile);
            }
        }

        _currentMacros = macros;
        _statusLabel.Text = _dirty ? "已修改（未保存）" : (item.HasData ? "可编辑" : "新建空表（保存后写入）");
        FillAllEditors();
    }

    private void FillAllEditors()
    {
        _suppressUi = true;
        try
        {
            _dynamicGrid.Rows.Clear();
            _staticGrid.Rows.Clear();
            _specialGrid.Rows.Clear();
            if (_currentMacros is null)
            {
                return;
            }

            AddArrayRows(_staticGrid, _currentMacros.StaticSpells);
            AddArrayRows(_specialGrid, _currentMacros.SpecialSpells);
            FillDynamicEditor();
        }
        finally
        {
            _suppressUi = false;
        }

        UpdateOffsetHint();
    }

    private void FillDynamicEditor()
    {
        var wasSuppressing = _suppressUi;
        _suppressUi = true;
        try
        {
            _dynamicGrid.Rows.Clear();
            if (_currentMacros is null)
            {
                return;
            }

            foreach (var name in _currentMacros.DynamicSpells)
            {
                var rowIndex = _dynamicGrid.Rows.Add(ResolveNamedMacroIcon(name)!, name, "×");
                UpdateMacroIcon(_dynamicGrid, _dynamicGrid.Rows[rowIndex]);
            }
        }
        finally
        {
            _suppressUi = wasSuppressing;
        }
    }

    private void UpdateOffsetHint()
    {
        var dynamicCount = 0;
        var staticCount = 0;
        var specialCount = 0;
        if (_currentMacros is not null)
        {
            // 数组中的空字符串同样占槽，所以按实际行数计算。
            staticCount = _staticGrid.Rows.Cast<DataGridViewRow>().Count(r => !r.IsNewRow);
            specialCount = _specialGrid.Rows.Cast<DataGridViewRow>().Count(r => !r.IsNewRow);
            var visibleDynamicCount = _dynamicGrid.Rows.Cast<DataGridViewRow>().Count(row => !row.IsNewRow);
            dynamicCount = visibleDynamicCount;
        }

        var dynamicSlots = dynamicCount * GroupStateLayout.SlotCount;
        var totalSlots = dynamicSlots + staticCount + specialCount;
        var capacity = FuyutsuiKeymapConverter.MacroSlotCapacity;
        var ratio = capacity > 0 ? totalSlots / (float)capacity : 0f;
        var tone = totalSlots > capacity
            ? StatusPillTone.Danger
            : ratio >= 0.85f
                ? StatusPillTone.Warning
                : StatusPillTone.Accent;

        _lastDynamicCount = dynamicCount;
        _lastStaticCount = staticCount;
        _lastSpecialCount = specialCount;
        _lastTotalSlots = totalSlots;

        _dynamicSlotsPill.UpdateState($"动态宏 {dynamicSlots} 槽 ({dynamicCount}×40)", StatusPillTone.Info, showDot: false);
        _staticSlotsPill.UpdateState($"静态宏 {staticCount}", StatusPillTone.Neutral, showDot: false);
        _specialSlotsPill.UpdateState($"特殊宏 {specialCount}", StatusPillTone.Neutral, showDot: false);
        _totalSlotsPill.UpdateState($"{totalSlots} / {capacity}", tone);
        _capacityBar.UpdateRatio(ratio, tone);
        CountsChanged?.Invoke();
    }

    private void CommitCurrentFromUi()
    {
        if (_currentMacros is null)
        {
            return;
        }

        CommitCurrentDynamicFromUi();
        WriteArrayGrid(_staticGrid, _currentMacros.StaticSpells);
        WriteArrayGrid(_specialGrid, _currentMacros.SpecialSpells);
    }

    private void CommitCurrentDynamicFromUi()
    {
        if (_currentMacros is null)
        {
            return;
        }

        var values = new List<string>();
        foreach (DataGridViewRow row in _dynamicGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            values.Add(row.Cells["Name"].Value?.ToString()?.Trim() ?? string.Empty);
        }

        _currentMacros.DynamicSpells.Clear();
        _currentMacros.DynamicSpells.AddRange(values);
    }

    private static void WriteArrayGrid(DataGridView grid, List<ClassMacrosStore.ArrayEntry> target)
    {
        target.Clear();
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            var text = row.Cells["Text"].Value?.ToString() ?? "";
            var metadataColumn = grid.Columns.Contains("Comment") ? "Comment" : "Spell";
            var comment = row.Cells[metadataColumn].Value?.ToString()?.Trim();
            target.Add(new ClassMacrosStore.ArrayEntry
            {
                Text = text.Replace("\r\n", "\n", StringComparison.Ordinal),
                Comment = string.IsNullOrWhiteSpace(comment) ? null : comment
            });
        }
    }

    private async Task SaveAndUpdateAsync()
    {
        if (_document is null)
        {
            UiContentDialog.Show("请先刷新并加载 classmacros.lua。", "宏", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_currentClassId is not { } classId)
        {
            UiContentDialog.Show("请先选择职业。", "宏", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var localSaved = false;
        try
        {
            CommitCurrentFromUi();
            ClassMacrosStore.Save(_document);
            localSaved = true;
            SetDirty(false);
            _statusLabel.Text = "本地 Lua 已保存，正在更新配置并同步游戏…";
            var updateResult = await _updateConfigAsync(_document.FilePath, classId);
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
                UpdateOffsetHint();
                return;
            }

            _statusLabel.Text = $"已保存宏及该职业的 {updateResult.SavedModuleCount} 个模块";
            UpdateOffsetHint();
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
                    $"已保存宏及 {updateResult.SavedModuleCount} 个模块，请在游戏内 /reload",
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

    private sealed class MacroCapacityBar : Control
    {
        private float _ratio;
        private StatusPillTone _tone = StatusPillTone.Accent;

        public MacroCapacityBar()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint
                | ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
        }

        public void UpdateRatio(float ratio, StatusPillTone tone)
        {
            var clamped = Math.Clamp(ratio, 0f, 1f);
            if (Math.Abs(_ratio - clamped) < 0.001f && _tone == tone)
            {
                return;
            }

            _ratio = clamped;
            _tone = tone;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(UiTheme.ResolveEffectiveBackColor(Parent));
            if (ClientSize.Width <= 8 || ClientSize.Height <= 4)
            {
                return;
            }

            var barH = Math.Max(6, UiTheme.Scale(this, 6));
            var y = (ClientSize.Height - barH) / 2;
            var trackRect = new Rectangle(0, y, ClientSize.Width - 1, barH);
            using (var trackPath = UiTheme.CreateRoundedRectanglePath(trackRect, barH / 2))
            using (var trackBrush = new SolidBrush(UiTheme.Background))
            using (var trackBorder = new Pen(UiTheme.CardBorder, 1f))
            {
                g.FillPath(trackBrush, trackPath);
                g.DrawPath(trackBorder, trackPath);
            }

            var fillW = (int)Math.Round((ClientSize.Width - 1) * _ratio);
            if (fillW > 2)
            {
                var fillRect = new Rectangle(0, y, Math.Max(barH, fillW), barH);
                var accent = _tone switch
                {
                    StatusPillTone.Danger => UiTheme.Danger,
                    StatusPillTone.Warning => UiTheme.Warning,
                    _ => UiTheme.Accent
                };
                using var fillPath = UiTheme.CreateRoundedRectanglePath(fillRect, barH / 2);
                using var fillBrush = new SolidBrush(accent);
                g.FillPath(fillBrush, fillPath);
            }
        }
    }

    private bool ConfirmDiscard()
        => UiContentDialog.Show("当前修改尚未保存，确定丢弃吗？", "宏", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
           == DialogResult.Yes;

    private void SelectClassInList(string? classFile)
    {
        for (var i = 0; i < _classItems.Count; i++)
        {
            if (_classItems[i].ClassFile.Equals(classFile, StringComparison.OrdinalIgnoreCase))
            {
                _classStrip.SelectIndex(i);
                return;
            }
        }
    }

    private void ClearGrids()
    {
        _dynamicGrid.Rows.Clear();
        _staticGrid.Rows.Clear();
        _specialGrid.Rows.Clear();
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
        RenumberArrayRows(grid);
        MarkDirty();
        UpdateOffsetHint();
    }

    private void MoveSelectedRow(DataGridView grid, int delta)
    {
        if (grid.CurrentRow is null || grid.CurrentRow.IsNewRow)
        {
            return;
        }

        var index = grid.CurrentRow.Index;
        var target = index + delta;
        if (target < 0 || target >= grid.Rows.Count || grid.Rows[target].IsNewRow)
        {
            return;
        }

        var values = new object[grid.Columns.Count];
        for (var i = 0; i < grid.Columns.Count; i++)
        {
            values[i] = grid.Rows[index].Cells[i].Value ?? DBNull.Value;
        }

        grid.Rows.RemoveAt(index);
        grid.Rows.Insert(target, values);
        grid.ClearSelection();
        grid.Rows[target].Selected = true;
        grid.CurrentCell = grid.Rows[target].Cells[0];
        RenumberArrayRows(grid);
        MarkDirty();
        UpdateOffsetHint();
    }

    private void AddArrayRows(DataGridView grid, List<ClassMacrosStore.ArrayEntry> entries)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var rowIndex = grid.Rows.Add();
            var row = grid.Rows[rowIndex];
            row.Cells["Index"].Value = (i + 1).ToString(CultureInfo.InvariantCulture);
            row.Cells["Text"].Value = entry.Text;
            if (grid == _specialGrid)
            {
                row.Cells["Spell"].Value = entry.Comment ?? "";
            }
            else
            {
                row.Cells["Comment"].Value = entry.Comment ?? "";
            }
            row.Cells["Delete"].Value = "×";
            if (grid == _staticGrid)
            {
                UpdateMacroDisplay(grid, row);
            }

            UpdateMacroIcon(grid, row);
        }
    }

    private void UpdateMacroDisplay(DataGridView grid, DataGridViewRow row)
    {
        if (!grid.Columns.Contains("Unit")
            || !grid.Columns.Contains("Spell")
            || !grid.Columns.Contains("Condition")
            || row.IsNewRow)
        {
            return;
        }

        var text = row.Cells["Text"].Value?.ToString() ?? "";
        var comment = row.Cells["Comment"].Value?.ToString();
        var parsed = FuyutsuiKeymapConverter.ParseStaticMacro(text, comment);

        _updatingDerivedColumns = true;
        try
        {
            row.Cells["Unit"].Value = parsed.Unit.ToString(CultureInfo.InvariantCulture);
            row.Cells["Spell"].Value = parsed.Spell;
            row.Cells["Condition"].Value = MacroConditionText.ToDisplayText(parsed.Condition);
            UpdateMacroIcon(grid, row);
        }
        finally
        {
            _updatingDerivedColumns = false;
        }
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

        ReloadClassIconAliases();
        RefreshAllMacroIcons();
    }

    private void RefreshAllMacroIcons()
    {
        foreach (var grid in new[] { _dynamicGrid, _staticGrid, _specialGrid })
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!row.IsNewRow)
                {
                    UpdateMacroIcon(grid, row);
                }
            }

            grid.Invalidate();
        }
    }

    private void ReloadClassIconAliases()
    {
        _classSpellIdsByName.Clear();
        _classItemIdsByName.Clear();
        if (_currentClassId is not { } classId || classId <= 0)
        {
            return;
        }

        var macrosPath = _resolveClassMacrosPath();
        if (string.IsNullOrWhiteSpace(macrosPath))
        {
            return;
        }

        var classDirectory = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(macrosPath)!, "..", "class"));
        var classPath = Path.Combine(classDirectory, $"{ClassNames.GetConfigFileName(classId)}.lua");
        if (!File.Exists(classPath))
        {
            return;
        }

        try
        {
            var document = ClassBlocksStore.Load(classPath);
            foreach (var spell in document.SpellsList)
            {
                if (spell.SpellId <= 0 || string.IsNullOrWhiteSpace(spell.Name))
                {
                    continue;
                }

                var name = spell.Name.Trim();
                AddNamedId(_classSpellIdsByName, name, spell.SpellId);
                Catalog.Register(spell.SpellId, name, overwriteIdName: true);
            }

            foreach (var spec in OrderedSpecsForIcons(document))
            {
                foreach (var item in spec.Items)
                {
                    if (item.ItemId is not { } itemId || itemId <= 0 || string.IsNullOrWhiteSpace(item.Name))
                    {
                        continue;
                    }

                    var name = item.Name.Trim();
                    AddNamedId(_classItemIdsByName, name, itemId);
                    Catalog.RegisterItem(itemId, name);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException)
        {
            // 当前职业配置缺失时仍可用数据包按名称匹配。
        }
    }

    private IEnumerable<ClassBlocksStore.SpecBlocks> OrderedSpecsForIcons(ClassBlocksStore.ClassFileDocument document)
    {
        foreach (var spec in document.Specs.Values)
        {
            yield return spec;
        }
    }

    private static void AddNamedId(Dictionary<string, List<long>> map, string name, long id)
    {
        if (!map.TryGetValue(name, out var ids))
        {
            ids = [];
            map[name] = ids;
        }

        if (!ids.Contains(id))
        {
            ids.Add(id);
        }
    }

    private void UpdateMacroIcon(DataGridView grid, DataGridViewRow row)
    {
        if (!grid.Columns.Contains("Icon") || row.IsNewRow)
        {
            return;
        }

        row.Cells["Icon"].Value = ResolveMacroItemIcon(grid, row);
    }

    private Image? ResolveMacroItemIcon(DataGridView grid, DataGridViewRow row)
    {
        if (grid.Columns.Contains("Spell"))
        {
            var icon = ResolveNamedMacroIcon(row.Cells["Spell"].Value?.ToString());
            if (icon is not null)
            {
                return icon;
            }
        }

        if (grid.Columns.Contains("Name"))
        {
            var icon = ResolveNamedMacroIcon(row.Cells["Name"].Value?.ToString());
            if (icon is not null)
            {
                return icon;
            }
        }

        if (grid.Columns.Contains("Text"))
        {
            return ResolveItemReferenceIcon(row.Cells["Text"].Value?.ToString());
        }

        return null;
    }

    private Image? ResolveNamedMacroIcon(string? name)
    {
        var normalized = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        var itemReferenceIcon = ResolveItemReferenceIcon(normalized);
        if (itemReferenceIcon is not null)
        {
            return itemReferenceIcon;
        }

        if (_classSpellIdsByName.TryGetValue(normalized, out var spellIds))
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

        if (_classItemIdsByName.TryGetValue(normalized, out var itemIds))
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

        return Catalog.Get(normalized) ?? Catalog.GetItem(normalized);
    }

    private Image? ResolveItemReferenceIcon(string? text)
    {
        var normalized = text?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        if (Catalog.TryParseItemReference(normalized, out var itemId))
        {
            return Catalog.GetItem(itemId);
        }

        if (_macroBodies.TryGetValue(normalized, out var body)
            && Catalog.TryParseItemReference(body, out itemId))
        {
            return Catalog.GetItem(itemId);
        }

        return null;
    }

    private static DataGridViewImageColumn CreateMacroIconColumn()
        => new()
        {
            Name = "Icon",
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
                BackColor = UiTheme.SurfaceRaised
            }
        };

    private static void RenumberArrayRows(DataGridView grid)
    {
        if (!grid.Columns.Contains("Index"))
        {
            return;
        }

        var index = 1;
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (!row.IsNewRow)
            {
                row.Cells["Index"].Value = index++.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    private sealed record ClassListItem(int ClassId, string Name, string ClassFile, bool HasData)
    {
        public override string ToString()
            => HasData ? Name : $"{Name}（无）";
    }
}
