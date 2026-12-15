using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace Core;

internal enum SettingsPage
{
    General,
    Config,
    Modules,
    Status,
    Units,
    Auras,
    Cooldowns,
    Skills,
    EquippedItems,
    Talents,
    DynamicUnits,
    Party,
    Nameplates,
    Timeline,
    Logic,
    Logs,
    BossNumbers,
    DungeonSpells,
    CommonFields,
    About
}

internal sealed record BossNumberOption(int Number, string Dungeon, string Name);
internal sealed record ReferenceFilterOption(string Display, string? Value)
{
    public override string ToString() => Display;
}

internal sealed record StateFieldDisplay(string Name, string SpellId, string Type, long IconId = 0, bool IsItem = false);
internal sealed record StatusListIcon(long Id, bool IsItem);

public sealed partial class StatusForm : Form
{
    private VersionedSpellIconCatalog Catalog => SpellIconCatalog.ForVersion(_resolveProfile().Version);
    private readonly Func<GameProfile> _resolveProfile;
    private const string AboutLogoResourcePath = "Assets.arasaka-icon-transparent.png";
    private const int SettingsContentWidth = 1200;
    private const string NameplateCastCountdownColumnTitle = "施法";
    private const int AboutLogoSize = 220;
    private const float AboutLogoOpacity = 0.55F;
    private const int AboutScaleIconSize = 18;
    private const int SidebarWidth = 236;
    private const int CompactSidebarWidth = 68;
    private const int MinExpandedSidebarWidth = 200;
    private const int MaxSidebarWidth = 340;
    private const int SidebarCompactThreshold = 132;
    private const int SidebarSplitterWidth = 5;
    private const int SidebarItemHeight = 38;
    private const int NavItemDirtyReserve = 22;
    private const int TitleBarHeight = 48;

    private static readonly string AboutDisclaimerText =
        $"""
        1. 合规责任

        {AppInfo.AppName} 仅供技术研究、学习交流和个人实验使用。下载、安装、复制、修改、分发或使用本软件前，用户应自行确认相关行为符合所在地法律法规，以及目标软件、游戏平台或服务提供商的用户协议、服务条款和社区规则。

        2. 账号与处罚风险

        本软件可能涉及窗口状态读取、按键发送或自动化辅助流程。此类行为可能被游戏运营商、反作弊系统或相关服务提供商认定为违规，并导致账号限制、角色封禁、数据丢失、收益回收或其他处罚。用户应充分了解并自行承担全部风险，开发者不对由此产生的任何后果负责。

        3. 无担保声明

        本项目基于 MIT License 开源发布。软件按“原样”（AS IS）提供，不对稳定性、准确性、完整性、安全性、兼容性、持续可用性或特定用途适用性作出任何明示或暗示保证。因使用或无法使用本软件导致的直接、间接、偶然、特殊或后续损失，均由用户自行承担。

        4. 商业使用与衍生版本

        MIT License 允许在遵守许可证条件的前提下复制、修改、分发和商业使用本软件。任何第三方对本软件或其衍生版本的运营、销售、推广、技术支持或其他商业利用，均由该第三方独立负责。开发者不代表、不授权或保证任何第三方产品、服务或运营活动，也不对第三方的违法行为、违反平台规则的行为或由此产生的后果负责。
        但本声明不限制适用法律所规定的责任，也不构成对任何具体行为合法性的保证。

        5. 使用即表示接受

        使用者应在使用前阅读并理解本免责声明及 MIT License。开始使用本软件，表示使用者已获得必要授权，并将自行承担使用本软件产生的风险；但仅通过使用行为是否构成法律上的合同接受，应以适用法律及实际使用场景为准。
        """;

    private const string AboutMitLicenseText =
        """
        MIT License

        Copyright (c) 2026 waynebian01

        Permission is hereby granted, free of charge, to any person obtaining a copy
        of this software and associated documentation files (the "Software"), to deal
        in the Software without restriction, including without limitation the rights
        to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
        copies of the Software, and to permit persons to whom the Software is
        furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all
        copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
        IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
        FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
        AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
        LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
        OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
        SOFTWARE.
        """;

    private const string AboutBootstrapIconsAttributionText =
        """
        Bootstrap Icons

        https://github.com/twbs/icons

        Copyright (c) 2019-2024 The Bootstrap Authors

        本软件的部分界面图标来自该项目，采用 MIT License。
        """;

    private const string AboutCleanIconsAttributionText =
        """
        Clean Icons - Mechagnome Edition

        https://github.com/AcidWeb/Clean-Icons-Mechagnome-Edition

        Upscaled icon pack for World of Warcraft.

        本软件的技能与物品图标来自该项目。
        """;

    private const string AboutWowListfileAttributionText =
        """
        wow-listfile

        https://github.com/wowdev/wow-listfile

        A listfile for WoW archived files.

        本软件的部分文件名与资源索引数据来自该项目。
        """;

    private readonly List<(SettingsNavButton Button, Control View, SettingsPage Page, string GroupTitle)> _navItems = new();
    private readonly List<Label> _sidebarGroups = new();
    private readonly Dictionary<ListView, Label> _listCounts = new();
    private readonly HashSet<SettingsPage> _dirtyPages = new();
    private readonly List<SettingsSearchEntry> _extraSearchEntries = new();
    private readonly ToolTip _toolTip = new();
    private RenderSnapshot? _lastSnapshot;
    private bool _hasKnownBounds;
    private bool _autoScrollLog = true;
    private bool _usesDwmRoundedCorners = true;
    private SettingsPage _selectedPage = SettingsPage.General;
    private BorderlessFormChrome.EdgeHitTransparentScope? _edgeHitScope;
    private UiToastHost? _toastHost;

    private Panel _titleBar = null!;
    private Label _breadcrumbLabel = null!;
    private UiSearchBox _searchBox = null!;
    private UiStatusPill _runtimeContextPill = null!;
    private UiStatusPill _editorContextPill = null!;
    private WindowCaptionButton _maximizeButton = null!;
    private Image? _titleBrandIcon;

    private ListView _stateList = null!;
    private string _selectedStateFilter = string.Empty;
    private ListView _unitStateList = null!;
    private string _selectedUnitStateFilter = string.Empty;
    private ListView _skillStateList = null!;
    private string _selectedSkillStateFilter = string.Empty;
    private ListView _auraList = null!;
    private ListView _dynamicUnitList = null!;
    private ListView _spellList = null!;

    private const string LiveSkillQueueCategory = "列队技能";
    private static readonly string[] LiveUnitCategories =
    [
        ClassStateCatalog.CategoryTarget,
        ClassStateCatalog.CategoryFocus,
        ClassStateCatalog.CategoryMouseover,
        ClassStateCatalog.CategoryPet,
        ClassStateCatalog.CategoryBoss1,
        ClassStateCatalog.CategoryBoss2,
        ClassStateCatalog.CategoryBoss3,
        ClassStateCatalog.CategoryBoss4,
        ClassStateCatalog.CategoryBoss5
    ];
    private ListView _equippedItemsList = null!;
    private ListView _talentList = null!;
    private string _selectedTalentFilter = string.Empty;
    private ListView _partyList = null!;
    private ListView _nameplateList = null!;
    private ListView _timelineList = null!;
    private ListView _unitInfoList = null!;
    private TextBox _logTextBox = null!;
    private Panel _contentHost = null!;
    private TableLayoutPanel _bodyLayout = null!;
    private FlowLayoutPanel _sidebarNav = null!;
    private Button _sidebarToggle = null!;
    private int _sidebarExpandedWidth = SidebarWidth;
    private bool _sidebarCollapsed;
    private bool _sidebarDragging;
    private int _sidebarDragStartX;
    private int _sidebarDragStartWidth;
    private Panel _settingsHost = null!;
    private Panel _configHost = null!;
    private Panel _moduleHost = null!;
    private Panel _aboutHost = null!;
    private Label _aboutModulePathLabel = null!;
    private Label _aboutConfigPathLabel = null!;

    internal bool ObservesVolume => Visible && _selectedPage == SettingsPage.Status;
    internal event EventHandler? ObservationChanged;
    internal event Action? RuntimeBadgeClicked;
    internal event Action? EditorBadgeClicked;

    internal string SelectedPageKey => _selectedPage.ToString();
    internal int SidebarExpandedWidth => _sidebarExpandedWidth;
    internal bool SidebarCollapsed => _sidebarCollapsed;
    internal event EventHandler? SidebarLayoutChanged;

    internal StatusForm(Func<GameProfile> resolveProfile)
    {
        _resolveProfile = resolveProfile;
        InitializeComponent();
        _edgeHitScope = BorderlessFormChrome.InstallEdgeHitTransparent(this);
        _toastHost = new UiToastHost(_contentHost);
        RebuildSearchIndex();
        UiTheme.SetListViewSubItemIconResolver(_stateList, ResolveStatusListIcon);
        UiTheme.SetListViewRowAccentResolver(_stateList, ResolveStateListAccent);
        UiTheme.SetListViewSubItemIconResolver(_unitStateList, ResolveStatusListIcon);
        UiTheme.SetListViewRowAccentResolver(_unitStateList, ResolveStateListAccent);
        UiTheme.SetListViewSubItemIconResolver(_skillStateList, ResolveStatusListIcon);
        UiTheme.SetListViewRowAccentResolver(_skillStateList, ResolveStateListAccent);
        UiTheme.SetListViewSubItemIconResolver(_talentList, ResolveStatusListIcon);
        UiTheme.SetListViewRowAccentResolver(_talentList, ResolveStateListAccent);
        UiTheme.SetListViewSubItemIconResolver(_auraList, ResolveStatusListIcon);
        UiTheme.SetListViewSubItemIconResolver(_spellList, ResolveStatusListIcon);
        UiTheme.SetListViewRowAccentResolver(_spellList, ResolveSpellListAccent);
        SpellIconCatalog.CatalogChanged += OnSpellIconCatalogChanged;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // 父控件销毁句柄前先清空虚拟列表，避免原生控件逐项清理造成长时间阻塞。
            foreach (var list in _listCounts.Keys.Where(list => !list.IsDisposed && list.VirtualMode).ToArray())
                list.VirtualListSize = 0;
            SpellIconCatalog.CatalogChanged -= OnSpellIconCatalogChanged;
            _toastHost?.Dispose();
            _edgeHitScope?.Dispose();
            _titleBrandIcon?.Dispose();
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiTheme.ApplyDarkTitleBar(this);
        _usesDwmRoundedCorners = UiTheme.ApplyRoundedCorners(this);
        UpdateChromeForWindowState();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!IsDisposed && IsHandleCreated)
        {
            UpdateChromeForWindowState();
            if (!_usesDwmRoundedCorners)
            {
                if (WindowState == FormWindowState.Maximized)
                {
                    var prev = Region;
                    Region = null;
                    prev?.Dispose();
                }
                else
                {
                    UiTheme.ApplyFallbackRoundedCorners(this);
                }
            }

            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (WindowState == FormWindowState.Normal && ClientSize.Width > 2 && ClientSize.Height > 2)
        {
            using var pen = new Pen(UiTheme.SettingsNavigationBorder, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == BorderlessFormChrome.WmGetMinMaxInfo)
        {
            base.WndProc(ref m);
            BorderlessFormChrome.TryHandleGetMinMaxInfo(this, ref m);
            return;
        }

        if (m.Msg == BorderlessFormChrome.WmNcHitTest)
        {
            base.WndProc(ref m);
            if (WindowState == FormWindowState.Normal)
            {
                BorderlessFormChrome.TryHandleNcHitTest(this, ref m);
            }

            return;
        }

        base.WndProc(ref m);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.K))
        {
            _searchBox.FocusSearch();
            return true;
        }

        if (keyData == Keys.Escape && _searchBox.IsPopupOpen)
        {
            _searchBox.ClosePopup();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    internal void NavigateToPage(SettingsPage page) => SelectView(page);

    internal void ShowToast(string message, UiToastKind kind = UiToastKind.Info, int durationMs = 3200)
        => _toastHost?.Show(message, kind, durationMs);

    internal void UpdateContextBadges(
        string runtimeText,
        StatusPillTone runtimeTone,
        string runtimeTooltip,
        string editorText,
        StatusPillTone editorTone,
        string editorTooltip)
    {
        if (IsDisposed || _runtimeContextPill is null || _editorContextPill is null)
        {
            return;
        }

        _runtimeContextPill.UpdateState(runtimeText, runtimeTone);
        _toolTip.SetToolTip(_runtimeContextPill, runtimeTooltip);
        _editorContextPill.UpdateState(editorText, editorTone);
        _toolTip.SetToolTip(_editorContextPill, editorTooltip);
        LayoutTitleBar();
    }

    internal void RegisterAdditionalSearchEntries(IEnumerable<SettingsSearchEntry> entries)
    {
        _extraSearchEntries.Clear();
        _extraSearchEntries.AddRange(entries);
        RebuildSearchIndex();
    }

    private void RebuildSearchIndex()
    {
        var entries = new List<SettingsSearchEntry>(_navItems.Count + _extraSearchEntries.Count);
        foreach (var (button, _, page, groupTitle) in _navItems)
        {
            var targetPage = page;
            entries.Add(new SettingsSearchEntry(
                button.Text,
                groupTitle,
                $"{button.Text} {targetPage} {groupTitle}",
                () => SelectView(targetPage)));
        }

        entries.AddRange(_extraSearchEntries);
        _searchBox.SetEntries(entries);
    }

    private void UpdateChromeForWindowState()
    {
        var maximized = WindowState == FormWindowState.Maximized;
        var targetPadding = maximized ? Padding.Empty : new Padding(1);
        if (Padding != targetPadding)
        {
            Padding = targetPadding;
        }

        if (_maximizeButton is not null)
        {
            _maximizeButton.Kind = maximized
                ? WindowCaptionButtonKind.Restore
                : WindowCaptionButtonKind.Maximize;
            _toolTip.SetToolTip(_maximizeButton, maximized ? "还原" : "最大化");
        }
    }

    private void BeginWindowDrag()
    {
        NativeMethods.ReleaseCapture();
        _ = NativeMethods.SendMessageW(Handle, NativeMethods.WmNcLButtonDown, NativeMethods.HtCaption, 0);
    }

    private void ToggleMaximizeWindow()
    {
        WindowState = WindowState == FormWindowState.Maximized
            ? FormWindowState.Normal
            : FormWindowState.Maximized;
        UpdateChromeForWindowState();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_hasKnownBounds)
        {
            return;
        }

        var workingArea = Screen.FromControl(this).WorkingArea;
        var targetWidth = Math.Min(1280, Math.Max(MinimumSize.Width, workingArea.Width - 80));
        var targetHeight = Math.Min(800, Math.Max(MinimumSize.Height, workingArea.Height - 80));
        Size = new Size(targetWidth, targetHeight);
        Location = new Point(
            workingArea.Left + Math.Max(0, (workingArea.Width - Width) / 2),
            workingArea.Top + Math.Max(0, (workingArea.Height - Height) / 2));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            _hasKnownBounds = true;
            e.Cancel = true;
            Hide();
        }

        base.OnFormClosing(e);
    }

    private Image? ResolveStatusListIcon(ListViewItem item, int columnIndex)
    {
        if (item.ListView is not { } list
            || columnIndex < 0
            || columnIndex >= list.Columns.Count
            || list.Columns[columnIndex].Text != "名称")
        {
            return null;
        }

        if (TraitsLayout.TryParseRankField(item.Name, out var traitSpellId))
        {
            return Catalog.Get(traitSpellId);
        }
        if (item.Name.StartsWith("talent.", StringComparison.Ordinal)
            && long.TryParse(item.Name[7..], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var talentSpellId))
        {
            return Catalog.Get(talentSpellId);
        }

        return item.Tag switch
        {
            StatusListIcon { IsItem: true, Id: var itemId } when itemId > 0 => Catalog.GetItem(itemId),
            StatusListIcon { Id: var spellId } when spellId > 0 => Catalog.Get(spellId),
            long itemId when itemId > 0 => Catalog.GetItem(itemId),
            _ => null
        };
    }

    private static Color? ResolveStateListAccent(ListViewItem item)
        => item.Tag is string category && category.Length > 0
            ? UiTheme.GetStateCategoryAccent(category)
            : null;

    private static Color? ResolveSpellListAccent(ListViewItem item)
        => item.Tag switch
        {
            StatusListIcon { IsItem: true } => UiTheme.GetStateCategoryAccent(ClassStateCatalog.CategoryItem),
            StatusListIcon => UiTheme.GetStateCategoryAccent(ClassStateCatalog.CategoryState),
            _ => null
        };

    private void OnSpellIconCatalogChanged()
    {
        if (IsDisposed || Disposing || !IsHandleCreated)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(OnSpellIconCatalogChanged);
            return;
        }

        _stateList.Invalidate();
        _unitStateList.Invalidate();
        _skillStateList.Invalidate();
        _talentList.Invalidate();
        _auraList.Invalidate();
        _spellList.Invalidate();
        _dungeonSpellList?.Invalidate();
        if (Visible && _lastSnapshot is not null) UpdateSelectedPage(_lastSnapshot);
    }

    private void InitializeComponent()
    {
        SuspendLayout();

        Text = AppInfo.AppName;
        using (var iconStream = typeof(StatusForm).Assembly.GetManifestResourceStream(GetEmbeddedResourceName("Assets.arasaka-icon.ico")))
        {
            if (iconStream is not null) Icon = new Icon(iconStream);
        }
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        MinimumSize = new Size(1040, 640);
        Size = new Size(1280, 800);
        BackColor = UiTheme.TitleBar;
        ForeColor = UiTheme.Text;
        ShowInTaskbar = true;
        TopMost = false;
        Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Dpi;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.TitleBar,
            Padding = new Padding(0),
            RowCount = 2,
            ColumnCount = 1,
            Margin = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, TitleBarHeight));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        _titleBar = BuildTitleBar();
        root.Controls.Add(_titleBar, 0, 0);

        _settingsHost = CreatePageHost();
        _configHost = CreatePageHost();
        _moduleHost = CreatePageHost();
        _aboutHost = CreatePageHost();

        // 序号列保持定宽；名称列保留原剩余宽度的一半，另一半由其余列均分。
        _stateList = UiTheme.CreateListView(Font, "status-state-v7",
            new UiTheme.ListColumn("#", 28, 28, FixedWidth: true),
            new UiTheme.ListColumn("分类", 56, 2000, FixedWidth: true, RemainingWidthWeight: 1),
            new UiTheme.ListColumn("名称", 40, 2000, FillRemaining: true, RemainingWidthWeight: 2),
            new UiTheme.ListColumn("值", 64, 2000, FixedWidth: true, RemainingWidthWeight: 1));
        _unitStateList = UiTheme.CreateListView(Font, "status-units-v1",
            new UiTheme.ListColumn("#", 28, 28, FixedWidth: true),
            new UiTheme.ListColumn("分类", 56, 2000, FixedWidth: true, RemainingWidthWeight: 1),
            new UiTheme.ListColumn("名称", 40, 2000, FillRemaining: true, RemainingWidthWeight: 2),
            new UiTheme.ListColumn("值", 64, 2000, FixedWidth: true, RemainingWidthWeight: 1));
        _skillStateList = UiTheme.CreateListView(Font, "status-skills-v1",
            new UiTheme.ListColumn("#", 28, 28, FixedWidth: true),
            new UiTheme.ListColumn("分类", 64, 2000, FixedWidth: true, RemainingWidthWeight: 1),
            new UiTheme.ListColumn("名称", 40, 2000, FillRemaining: true, RemainingWidthWeight: 2),
            new UiTheme.ListColumn("值", 64, 2000, FixedWidth: true, RemainingWidthWeight: 1));
        _auraList = UiTheme.CreateListView(Font, "status-aura-v8",
            new UiTheme.ListColumn("#", 28, 28, FixedWidth: true),
            new UiTheme.ListColumn("名称", 136, 2000, FixedWidth: true),
            new UiTheme.ListColumn("spellId", 96, 2000, FillRemaining: true),
            new UiTheme.ListColumn("时间", 60, 2000, FixedWidth: true),
            new UiTheme.ListColumn("层数", 60, 2000, FixedWidth: true));
        // 名称原有的弹性宽度按 60% / 40% 分配，值列保留基础宽度；不套用旧固定列宽缓存。
        _dynamicUnitList = UiTheme.CreateListView(Font,
            new UiTheme.ListColumn("类型", 72, 72, FixedWidth: true),
            new UiTheme.ListColumn("名称", 40, 2000, FillRemaining: true, RemainingWidthWeight: 3),
            new UiTheme.ListColumn("值", 64, 2000, FixedWidth: true, RemainingWidthWeight: 2));
        _spellList = UiTheme.CreateListView(Font, "status-spell-v6",
            new UiTheme.ListColumn("#", 28, 28, FixedWidth: true),
            new UiTheme.ListColumn("名称", 70, 2000, FillRemaining: true, RemainingWidthWeight: 3),
            new UiTheme.ListColumn("spellId", 64, 2000, FixedWidth: true, RemainingWidthWeight: 1),
            new UiTheme.ListColumn("类型", 58, 2000, FixedWidth: true, RemainingWidthWeight: 1),
            new UiTheme.ListColumn("值", 64, 2000, FixedWidth: true, RemainingWidthWeight: 1));

        // 基础信息列默认紧凑，允许拖动加宽并复用列宽缓存；光环占用剩余空间。
        _partyList = UiTheme.CreateListView(Font, "status-party-v6",
            new UiTheme.ListColumn("单位", 48, 2000, FixedWidth: true),
            new UiTheme.ListColumn("生命值", 48, 2000, FixedWidth: true),
            new UiTheme.ListColumn("当前生命值", 68, 2000, FixedWidth: true),
            new UiTheme.ListColumn("最大生命值", 68, 2000, FixedWidth: true),
            new UiTheme.ListColumn("治疗预估", 64, 2000, FixedWidth: true),
            new UiTheme.ListColumn("治疗吸收", 64, 2000, FixedWidth: true),
            new UiTheme.ListColumn("职责", 40, 2000, FixedWidth: true),
            new UiTheme.ListColumn("职业", 64, 2000, FixedWidth: true),
            new UiTheme.ListColumn("魔法", 40, 48),
            new UiTheme.ListColumn("诅咒", 40, 48),
            new UiTheme.ListColumn("疾病", 40, 48),
            new UiTheme.ListColumn("中毒", 40, 48),
            new UiTheme.ListColumn("流血", 40, 48),
            new UiTheme.ListColumn("光环 / 其他", 160, 1600, FillRemaining: true));
        _nameplateList = UiTheme.CreateListView(Font, "status-nameplates-v2",
            new UiTheme.ListColumn("单位", 88, 96, FixedWidth: true),
            new UiTheme.ListColumn("生命值", 56, 64),
            new UiTheme.ListColumn("距离", 40, 48),
            new UiTheme.ListColumn("战斗", 40, 48),
            new UiTheme.ListColumn("TTD", 40, 48),
            new UiTheme.ListColumn("仇恨值", 48, 56),
            new UiTheme.ListColumn("施法技能", 88, 120),
            new UiTheme.ListColumn(NameplateCastCountdownColumnTitle, 44, 48),
            new UiTheme.ListColumn("强化锁喉", 72, 80),
            new UiTheme.ListColumn("光环 / 其他", 96, 1600, FillRemaining: true));
        UiTheme.SetListViewColumnVisible(_nameplateList, NameplateStateLayout.ImprovedGarroteField, false);
        _timelineList = UiTheme.CreateListView(Font, "status-timeline-v1",
            new UiTheme.ListColumn("事件", 64, 80, FixedWidth: true),
            new UiTheme.ListColumn("spellID", 120, 2000, FillRemaining: true),
            new UiTheme.ListColumn("剩余时间（秒）", 140, 180, FixedWidth: true));
        _equippedItemsList = UiTheme.CreateListView(Font, "status-equipped-v2",
            new UiTheme.ListColumn("部位", 104, 160),
            new UiTheme.ListColumn("物品ID", 104, 180),
            new UiTheme.ListColumn("冷却", 84, 140),
            new UiTheme.ListColumn("类型", 96, 150),
            new UiTheme.ListColumn("子类型", 116, 180),
            new UiTheme.ListColumn("套装", 96, 160),
            new UiTheme.ListColumn("临时附魔", 96, 600, FillRemaining: true));
        _talentList = UiTheme.CreateListView(Font, "status-talents-v1",
            new UiTheme.ListColumn("#", 28, 28, FixedWidth: true),
            new UiTheme.ListColumn("分类", 64, 2000, FixedWidth: true, RemainingWidthWeight: 1),
            new UiTheme.ListColumn("名称", 40, 2000, FillRemaining: true, RemainingWidthWeight: 2),
            new UiTheme.ListColumn("值", 64, 2000, FixedWidth: true, RemainingWidthWeight: 1));
        _unitInfoList = UiTheme.CreateListView(Font, "status-unit-info",
            new UiTheme.ListColumn("名称", 180, 320),
            new UiTheme.ListColumn("值", 320, 1400, FillRemaining: true));
        _logTextBox = new UiThemedTextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = UiTheme.Surface,
            ForeColor = UiTheme.Text,
            BorderStyle = BorderStyle.None,
            Font = new Font("Cascadia Mono", 9.5F, FontStyle.Regular, GraphicsUnit.Point)
        };

        var sidebar = BuildSidebar(out var nav);

        _contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Padding = new Padding(22, 14, 22, 16),
            Margin = new Padding(0)
        };

        AddSidebarGroup(nav, "设置");
        AddNavItem(nav, SettingsPage.General, "通用", "General", _settingsHost, "设置");
        AddNavItem(nav, SettingsPage.Config, "配置", "Config", _configHost, "设置");
        AddNavItem(nav, SettingsPage.Modules, "模块", "Modules", _moduleHost, "设置");
        AddSidebarGroup(nav, "实时数据");
        AddNavItem(nav, SettingsPage.Status, "状态", "Status", BuildStatePage(), "实时数据");
        AddNavItem(nav, SettingsPage.Units, "单位", "person-gear", BuildUnitsStatePage(), "实时数据");
        AddNavItem(nav, SettingsPage.Auras, "光环", "capslock", BuildFixedWidthSectionPage("光环", _auraList, "时间与层数"), "实时数据");
        AddNavItem(nav, SettingsPage.Cooldowns, "冷却", "book", BuildFixedWidthSectionPage("冷却", _spellList, "冷却、充能与次数"), "实时数据");
        AddNavItem(nav, SettingsPage.Skills, "技能", "Macros", BuildSkillsStatePage(), "实时数据");
        AddNavItem(nav, SettingsPage.EquippedItems, "装备", "EquippedItems", BuildFixedWidthSectionPage("装备", _equippedItemsList, "玩家当前装备槽位信息"), "实时数据");
        AddNavItem(nav, SettingsPage.Talents, "天赋", "Talents", BuildTalentsStatePage(), "实时数据");
        AddNavItem(nav, SettingsPage.DynamicUnits, "动态单位", "person-gear", BuildFixedWidthSectionPage("动态单位", _dynamicUnitList, "模块运行时计算值"), "实时数据");
        AddNavItem(nav, SettingsPage.Party, "队伍", "Party", BuildFixedWidthSectionPage("队伍成员", _partyList, "实时队伍数据"), "实时数据");
        AddNavItem(nav, SettingsPage.Nameplates, "姓名板", "Nameplates", BuildFixedWidthSectionPage("姓名板", _nameplateList, "实时姓名板数据"), "实时数据");
        AddNavItem(nav, SettingsPage.Timeline, "时间轴", "Timeline", BuildFixedWidthSectionPage("时间轴", _timelineList, "按剩余时间排序 · 最多 5 个事件"), "实时数据");
        AddNavItem(nav, SettingsPage.Logic, "逻辑", "Logic", BuildFixedWidthSectionPage("逻辑信息", _unitInfoList, "当前模块的决策输出"), "实时数据");
        AddNavItem(nav, SettingsPage.Logs, "日志", "Logs", BuildLogPage(), "实时数据");
        AddSidebarGroup(nav, "参考");
        AddNavItem(nav, SettingsPage.BossNumbers, "首领", "BossNumbers", CreateLazyBossNumbersPage(), "参考");
        AddNavItem(nav, SettingsPage.DungeonSpells, "副本技能", "book", CreateLazyDungeonSpellsPage(), "参考");
        AddNavItem(nav, SettingsPage.CommonFields, "字段", "CommonFields", CreateLazyCommonFieldsPage(), "参考");
        AddSidebarGroup(nav, "其他");
        AddNavItem(nav, SettingsPage.About, "关于", "About", _aboutHost, "其他");
        _aboutHost.Controls.Add(BuildAboutPanel());

        _bodyLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _bodyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SidebarWidth));
        _bodyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SidebarSplitterWidth));
        _bodyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _bodyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _bodyLayout.Controls.Add(sidebar, 0, 0);
        _bodyLayout.Controls.Add(BuildSidebarSplitter(), 1, 0);
        _bodyLayout.Controls.Add(_contentHost, 2, 0);
        root.Controls.Add(_bodyLayout, 0, 1);

        InitializeEmptyLists();
        ResumeLayout(false);
        UpdateTimelineList(null);
        UpdateEquippedItemsList(null);
        UpdateTalentList(null);
        SelectView(SettingsPage.General);
    }

    private Panel BuildTitleBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.TitleBar,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        bar.Paint += (_, e) =>
        {
            if (bar.ClientSize.Width <= 0 || bar.ClientSize.Height <= 0)
            {
                return;
            }

            using var divider = new Pen(UiTheme.SettingsNavigationBorder, 1f);
            e.Graphics.DrawLine(divider, 0, bar.ClientSize.Height - 1, bar.ClientSize.Width, bar.ClientSize.Height - 1);
        };
        AttachTitleBarDrag(bar);

        using (var brandStream = typeof(StatusForm).Assembly.GetManifestResourceStream(GetEmbeddedResourceName(AboutLogoResourcePath)))
        {
            if (brandStream is not null)
            {
                using var loaded = Image.FromStream(brandStream);
                _titleBrandIcon = new Bitmap(loaded);
            }
        }

        var brandIcon = new PictureBox
        {
            Size = new Size(20, 20),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent,
            Image = _titleBrandIcon,
            Margin = Padding.Empty
        };
        AttachTitleBarDrag(brandIcon);

        var brandLabel = new Label
        {
            Text = AppInfo.AppName,
            AutoSize = true,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = UiTheme.CreateUiFont(10F, FontStyle.Bold),
            Margin = Padding.Empty
        };
        AttachTitleBarDrag(brandLabel);

        _breadcrumbLabel = new Label
        {
            Text = "设置  ›  通用",
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            Font = UiTheme.CreateUiFont(9F),
            Margin = Padding.Empty
        };
        AttachTitleBarDrag(_breadcrumbLabel);

        _searchBox = new UiSearchBox
        {
            Size = new Size(300, 26)
        };

        _runtimeContextPill = new UiStatusPill
        {
            AutoSize = true,
            Interactive = true
        };
        _runtimeContextPill.UpdateState("等待游戏", StatusPillTone.Neutral);
        _runtimeContextPill.Click += (_, _) => RuntimeBadgeClicked?.Invoke();

        _editorContextPill = new UiStatusPill
        {
            AutoSize = true,
            Interactive = true
        };
        _editorContextPill.UpdateState("编辑 · 自动", StatusPillTone.Info);
        _editorContextPill.Click += (_, _) => EditorBadgeClicked?.Invoke();

        var minimizeButton = new WindowCaptionButton(WindowCaptionButtonKind.Minimize);
        minimizeButton.Click += (_, _) => WindowState = FormWindowState.Minimized;
        _toolTip.SetToolTip(minimizeButton, "最小化");

        _maximizeButton = new WindowCaptionButton(WindowCaptionButtonKind.Maximize);
        _maximizeButton.Click += (_, _) => ToggleMaximizeWindow();
        _toolTip.SetToolTip(_maximizeButton, "最大化");

        var closeButton = new WindowCaptionButton(WindowCaptionButtonKind.Close);
        closeButton.Click += (_, _) => Close();
        _toolTip.SetToolTip(closeButton, "关闭设置窗口");

        bar.Controls.Add(brandIcon);
        bar.Controls.Add(brandLabel);
        bar.Controls.Add(_breadcrumbLabel);
        bar.Controls.Add(_searchBox);
        bar.Controls.Add(_runtimeContextPill);
        bar.Controls.Add(_editorContextPill);
        bar.Controls.Add(minimizeButton);
        bar.Controls.Add(_maximizeButton);
        bar.Controls.Add(closeButton);

        bar.Tag = (brandIcon, brandLabel, minimizeButton, closeButton);
        bar.Resize += (_, _) => LayoutTitleBar();
        LayoutTitleBar();
        return bar;
    }

    private void LayoutTitleBar()
    {
        if (_titleBar is null || _titleBar.IsDisposed || _titleBar.Tag is not ValueTuple<PictureBox, Label, WindowCaptionButton, WindowCaptionButton> parts)
        {
            return;
        }

        var (brandIcon, brandLabel, minimizeButton, closeButton) = parts;
        var w = _titleBar.ClientSize.Width;
        var h = _titleBar.ClientSize.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        var captionW = UiTheme.Scale(this, 44);
        var captionH = Math.Max(1, h - 1);
        closeButton.SetBounds(w - captionW, 0, captionW, captionH);
        _maximizeButton.SetBounds(w - captionW * 2, 0, captionW, captionH);
        minimizeButton.SetBounds(w - captionW * 3, 0, captionW, captionH);

        var rightEdge = minimizeButton.Left - UiTheme.Scale(this, 12);
        var pillGap = UiTheme.Scale(this, 8);
        var editorLeft = rightEdge - _editorContextPill.Width;
        _editorContextPill.Location = new Point(editorLeft, (h - _editorContextPill.Height) / 2);

        var runtimeLeft = editorLeft - pillGap - _runtimeContextPill.Width;
        _runtimeContextPill.Location = new Point(runtimeLeft, (h - _runtimeContextPill.Height) / 2);

        var leftPad = UiTheme.Scale(this, 16);
        var iconSide = UiTheme.Scale(this, 18);
        brandIcon.SetBounds(leftPad, (h - iconSide) / 2, iconSide, iconSide);
        var brandLeft = brandIcon.Right + UiTheme.Scale(this, 8);
        brandLabel.Location = new Point(brandLeft, (h - brandLabel.Height) / 2);

        var crumbLeft = brandLabel.Right + UiTheme.Scale(this, 12);
        _breadcrumbLabel.Location = new Point(crumbLeft, (h - _breadcrumbLabel.Height) / 2);

        var searchMinLeft = _breadcrumbLabel.Right + UiTheme.Scale(this, 16);
        var searchMaxRight = runtimeLeft - UiTheme.Scale(this, 16);
        var availableSearch = searchMaxRight - searchMinLeft;
        var showSearch = availableSearch >= UiTheme.Scale(this, 150);
        _searchBox.Visible = showSearch;
        if (showSearch)
        {
            var desiredSearchW = Math.Clamp(availableSearch, UiTheme.Scale(this, 150), UiTheme.Scale(this, 320));
            var centeredLeft = (w - desiredSearchW) / 2;
            var searchLeft = Math.Clamp(centeredLeft, searchMinLeft, Math.Max(searchMinLeft, searchMaxRight - desiredSearchW));
            var searchH = Math.Min(UiTheme.Scale(this, 26), Math.Max(26, h - 16));
            _searchBox.SetBounds(searchLeft, (h - searchH) / 2, desiredSearchW, searchH);
        }
    }

    private void AttachTitleBarDrag(Control control)
    {
        control.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            if (e.Clicks == 2)
            {
                ToggleMaximizeWindow();
                return;
            }

            BeginWindowDrag();
        };
    }

    private void InitializeEmptyLists()
    {
        ReplaceItems(_stateList, [new StatusRow(["-", "-", "状态", "等待游戏状态"])]);
        ReplaceItems(_unitStateList, [new StatusRow(["-", "-", "单位", "等待游戏状态"])]);
        ReplaceItems(_skillStateList, [new StatusRow(["-", "-", "技能", "等待游戏状态"])]);
        ReplaceItems(_auraList, [new StatusRow(["-", "光环", "-", "无数据", "-"])]);
        ReplaceItems(_spellList, [new StatusRow(["-", "冷却", "-", "-", "无数据"])]);
        ReplaceItems(_dynamicUnitList, [new StatusRow(["-", "动态单位", "等待游戏状态"])]);
        ReplaceItems(_partyList, [CreateUnitStatusRow(_partyList, "队伍", null, false, "无队伍数据")]);
        ReplaceItems(_nameplateList, Enumerable.Range(1, NameplateStateLayout.SlotCount)
            .Select(slot => CreateUnitStatusRow(_nameplateList, $"nameplate{slot}", null, true)).ToArray());
        UpdateTimelineList(null);
        UpdateEquippedItemsList(null);
        UpdateTalentList(null);
        ReplaceItems(_unitInfoList, [new StatusRow(["逻辑信息", "无推荐目标"])]);
    }

    private Control BuildSidebar(out FlowLayoutPanel nav)
    {
        // Fluent NavigationView 侧栏：与标题栏共用柔和画布底色，右侧以精致 1px 分隔线过渡到内容区。
        var sidebar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.SettingsNavigation,
            Padding = new Padding(0, 0, 1, 0),
            Margin = Padding.Empty
        };
        sidebar.Paint += (_, e) =>
        {
            if (sidebar.ClientSize.Width <= 0 || sidebar.ClientSize.Height <= 0)
            {
                return;
            }

            using var divider = new Pen(UiTheme.SettingsNavigationBorder, 1f);
            e.Graphics.DrawLine(divider, sidebar.ClientSize.Width - 1, 0, sidebar.ClientSize.Width - 1, sidebar.ClientSize.Height);
        };

        var viewport = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.SettingsNavigation,
            Margin = Padding.Empty
        };
        nav = new UiThemedFlowLayoutPanel
        {
            Dock = DockStyle.None,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = UiTheme.SettingsNavigation,
            Margin = Padding.Empty,
            Padding = new Padding(10, 6, 10, 14)
        };
        _sidebarNav = nav;
        var navPanel = nav;
        void FitItems()
        {
            var width = Math.Max(1, navPanel.ClientSize.Width - navPanel.Padding.Horizontal);
            foreach (Control item in navPanel.Controls)
            {
                if (item.Width != width)
                {
                    item.Width = width;
                }
            }
        }
        nav.Resize += (_, _) => FitItems();
        nav.Layout += (_, _) => FitItems();
        viewport.Controls.Add(nav);
        viewport.Resize += (_, _) => navPanel.SetBounds(
            0, 0,
            viewport.ClientSize.Width,
            viewport.ClientSize.Height);
        sidebar.Controls.Add(viewport);

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 42,
            BackColor = UiTheme.SettingsNavigation,
            Margin = Padding.Empty
        };
        _sidebarToggle = new UiButton
        {
            Size = new Size(34, 34),
            Text = string.Empty,
            AccessibleName = "收起侧栏",
            Cursor = Cursors.Hand,
            FlatStyle = FlatStyle.Flat,
            BackColor = UiTheme.SettingsNavigation,
            ForeColor = UiTheme.Muted,
            Margin = Padding.Empty
        };
        _sidebarToggle.FlatAppearance.BorderSize = 0;
        _sidebarToggle.FlatAppearance.MouseOverBackColor = UiTheme.Hover;
        _sidebarToggle.FlatAppearance.MouseDownBackColor = UiTheme.Pressed;
        var toggleHovered = false;
        var togglePressed = false;
        _sidebarToggle.MouseEnter += (_, _) => { toggleHovered = true; _sidebarToggle.Invalidate(); };
        _sidebarToggle.MouseLeave += (_, _) => { toggleHovered = false; togglePressed = false; _sidebarToggle.Invalidate(); };
        _sidebarToggle.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                togglePressed = true;
                _sidebarToggle.Invalidate();
            }
        };
        _sidebarToggle.MouseUp += (_, _) => { togglePressed = false; _sidebarToggle.Invalidate(); };
        _sidebarToggle.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(UiTheme.SettingsNavigation);
            if (toggleHovered || togglePressed)
            {
                var bgRect = new Rectangle(0, 0, _sidebarToggle.Width - 1, _sidebarToggle.Height - 1);
                using var bgPath = UiTheme.CreateRoundedRectanglePath(bgRect, UiTheme.Scale(_sidebarToggle, 6));
                using var bgBrush = new SolidBrush(togglePressed ? UiTheme.Pressed : UiTheme.Field);
                e.Graphics.FillPath(bgBrush, bgPath);
            }

            var iconSize = Math.Max(16, (int)Math.Round(17 * DeviceDpi / 96.0));
            UiIconCatalog.Draw(e.Graphics, "window-sidebar",
                new Rectangle((_sidebarToggle.Width - iconSize) / 2,
                    (_sidebarToggle.Height - iconSize) / 2, iconSize, iconSize),
                toggleHovered ? UiTheme.Text : UiTheme.Muted);
        };
        _sidebarToggle.Click += (_, _) =>
        {
            SetSidebarWidth(_sidebarCollapsed ? _sidebarExpandedWidth : CompactSidebarWidth);
            SidebarLayoutChanged?.Invoke(this, EventArgs.Empty);
        };
        _toolTip.SetToolTip(_sidebarToggle, "收起侧栏");
        header.Controls.Add(_sidebarToggle);
        header.Resize += (_, _) => PositionSidebarToggle();
        navPanel.Resize += (_, _) => PositionSidebarToggle();
        sidebar.Controls.Add(header);
        PositionSidebarToggle();

        return sidebar;
    }

    private Control BuildSidebarSplitter()
    {
        var splitter = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Cursor = Cursors.VSplit,
            Margin = Padding.Empty
        };
        var splitterHovered = false;
        splitter.Paint += (_, e) =>
        {
            if (!splitterHovered && !_sidebarDragging)
            {
                return;
            }

            using var divider = new Pen(UiTheme.Border);
            var x = splitter.ClientSize.Width / 2;
            e.Graphics.DrawLine(divider, x, 0, x, splitter.ClientSize.Height);
        };
        splitter.MouseEnter += (_, _) => { splitterHovered = true; splitter.Invalidate(); };
        splitter.MouseLeave += (_, _) => { splitterHovered = false; splitter.Invalidate(); };
        splitter.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            _sidebarDragging = true;
            splitter.Invalidate();
            _sidebarDragStartX = Cursor.Position.X;
            _sidebarDragStartWidth = (int)_bodyLayout.ColumnStyles[0].Width;
            splitter.Capture = true;
        };
        splitter.MouseMove += (_, _) =>
        {
            if (_sidebarDragging)
            {
                SetSidebarWidth(_sidebarDragStartWidth + Cursor.Position.X - _sidebarDragStartX);
            }
        };
        splitter.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && _sidebarDragging)
            {
                FinishSidebarDrag();
                splitter.Invalidate();
            }
        };
        splitter.MouseCaptureChanged += (_, _) =>
        {
            if (_sidebarDragging)
            {
                FinishSidebarDrag();
                splitter.Invalidate();
            }
        };
        return splitter;
    }

    private void FinishSidebarDrag()
    {
        _sidebarDragging = false;
        var width = (int)_bodyLayout.ColumnStyles[0].Width;
        SetSidebarWidth(width < SidebarCompactThreshold
            ? CompactSidebarWidth
            : Math.Max(MinExpandedSidebarWidth, width));
        SidebarLayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetSidebarWidth(int requestedWidth)
    {
        var width = Math.Clamp(requestedWidth, CompactSidebarWidth, MaxSidebarWidth);
        var collapsed = width < SidebarCompactThreshold;
        _bodyLayout.ColumnStyles[0].Width = width;
        _sidebarCollapsed = collapsed;
        if (!collapsed && width >= MinExpandedSidebarWidth)
        {
            _sidebarExpandedWidth = width;
        }

        _sidebarNav.Padding = collapsed
            ? new Padding(8, 6, 8, 14)
            : new Padding(10, 6, 10, 14);
        foreach (var group in _sidebarGroups)
        {
            group.Visible = !collapsed;
        }

        foreach (var (button, _, _, _) in _navItems)
        {
            button.IsCompact = collapsed;
        }

        _sidebarToggle.AccessibleName = collapsed ? "展开侧栏" : "收起侧栏";
        _toolTip.SetToolTip(_sidebarToggle, _sidebarToggle.AccessibleName);
        _sidebarNav.PerformLayout();
        PositionSidebarToggle();
    }

    private void PositionSidebarToggle()
    {
        if (_sidebarToggle is null || _sidebarNav is null || _sidebarToggle.Parent is not { } header)
        {
            return;
        }

        var scale = Math.Max(1f, _sidebarToggle.DeviceDpi / 96f);
        var iconSize = Math.Max(16, (int)Math.Round(18 * scale));
        var iconCenter = _sidebarCollapsed
            ? _sidebarNav.Padding.Left
                + Math.Max(1, _sidebarNav.ClientSize.Width - _sidebarNav.Padding.Horizontal) / 2
            : _sidebarNav.Padding.Left + (int)Math.Round(14 * scale) + iconSize / 2;
        _sidebarToggle.Left = Math.Clamp(iconCenter - _sidebarToggle.Width / 2,
            0, Math.Max(0, header.ClientSize.Width - _sidebarToggle.Width));
        _sidebarToggle.Top = (header.ClientSize.Height - _sidebarToggle.Height) / 2;
    }

    private static Panel CreatePageHost()
    {
        return new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };
    }

    private TableLayoutPanel BuildSection(
        string title,
        Control content,
        string subtitle,
        ListView? countListView = null,
        bool scaleHeader = false)
    {
        var section = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0)
        };
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, scaleHeader ? UiTheme.Scale(this, 28) : 28));
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, scaleHeader ? UiTheme.Scale(this, 22) : 22));
        section.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heading = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, scaleHeader ? UiTheme.Scale(this, 72) : 52));
        heading.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Text,
            Font = new Font(Font.FontFamily, 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0)
        }, 0, 0);
        countListView ??= content as ListView;
        if (countListView is { } listView)
        {
            var countLabel = new Label
            {
                Text = "0 项",
                Dock = DockStyle.Fill,
                ForeColor = UiTheme.Accent,
                BackColor = UiTheme.AccentSoft,
                Font = UiTheme.CreateMonoFont(8.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Margin = new Padding(4, 2, 0, 2)
            };
            UiTheme.ApplyControlRoundedRegion(countLabel, UiTheme.ControlCornerRadius);
            _listCounts[listView] = countLabel;
            heading.Controls.Add(countLabel, 1, 0);
        }
        section.Controls.Add(heading, 0, 0);
        section.Controls.Add(new Label
        {
            Text = subtitle,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0)
        }, 0, 1);

        content.Dock = DockStyle.Fill;
        content.Margin = new Padding(0, 8, 0, 0);
        section.Controls.Add(content, 0, 2);
        return section;
    }

    private static void SyncCenteredContentLayout(
        Panel scrollHost,
        Control content,
        int contentWidth,
        int? contentHeight = null)
    {
        var viewWidth = Math.Max(1, scrollHost.ClientSize.Width);
        var targetWidth = Math.Min(contentWidth, viewWidth);
        if (content.Width != targetWidth)
        {
            content.Width = targetWidth;
        }

        if (contentHeight is { } height && content.Height != height)
        {
            content.Height = height;
        }

        var left = viewWidth > targetWidth
            ? (viewWidth - targetWidth) / 2
            : 0;
        if (content.Left != left)
        {
            content.Left = left;
        }

        if (content.Top != 0)
        {
            content.Top = 0;
        }

        if (scrollHost.AutoScrollMinSize != Size.Empty)
        {
            scrollHost.AutoScrollMinSize = Size.Empty;
        }
    }

    private Control BuildFixedWidthSectionPage(
        string title,
        Control content,
        string subtitle,
        ListView? countListView = null,
        int? contentWidth = null,
        bool scaleHeader = false)
    {
        var pageWidth = contentWidth ?? SettingsContentWidth;
        var scrollHost = new UiThemedPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = false,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };

        var section = BuildSection(title, content, subtitle, countListView, scaleHeader);
        section.Dock = DockStyle.None;
        section.Location = Point.Empty;
        section.Width = pageWidth;

        void SyncScrollLayout()
        {
            var viewHeight = scrollHost.ClientSize.Height;
            var height = Math.Max(200, viewHeight);
            SyncCenteredContentLayout(scrollHost, section, pageWidth, height);
        }

        scrollHost.Controls.Add(section);
        scrollHost.Resize += (_, _) => SyncScrollLayout();
        scrollHost.HandleCreated += (_, _) => BeginInvoke(SyncScrollLayout);
        SyncScrollLayout();
        return scrollHost;
    }

    private Control BuildStatePage()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var categories = ClassStateCatalog.TopCategories
            .Where(c => !IsLiveUnitCategory(c))
            .Select(ClassStateCatalog.GetCategoryDisplayName)
            .Concat(new[] { "模块", NameplateStateLayout.MappingClassification })
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var filterEntries = new (string Filter, string Title, float Weight)[1 + categories.Length];
        filterEntries[0] = (string.Empty, "全部", 2.4F);
        for (var i = 0; i < categories.Length; i++)
        {
            var title = categories[i];
            filterEntries[i + 1] = (title, title, title.Length >= 4 ? 4.0F : title.Length >= 3 ? 3.2F : 2.4F);
        }

        var totalWeight = filterEntries.Sum(entry => entry.Weight);
        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = filterEntries.Length,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        filterBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabs = new UiPillTab[filterEntries.Length];
        void SelectStateFilter(string filter)
        {
            _selectedStateFilter = filter;
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i].Selected = string.Equals(filterEntries[i].Filter, filter, StringComparison.Ordinal);
            }

            if (Visible && _selectedPage == SettingsPage.Status && _lastSnapshot is { } snapshot)
            {
                UpdateStateList(snapshot);
            }
        }

        for (var i = 0; i < filterEntries.Length; i++)
        {
            var entry = filterEntries[i];
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, entry.Weight * 100F / totalWeight));
            var tab = new UiPillTab(entry.Title) { Margin = new Padding(2, 0, 2, 0) };
            tab.Click += (_, _) => SelectStateFilter(entry.Filter);
            tabs[i] = tab;
            filterBar.Controls.Add(tab, i, 0);
        }

        SelectStateFilter(string.Empty);
        content.Controls.Add(filterBar, 0, 0);
        content.Controls.Add(_stateList, 0, 1);
        return BuildFixedWidthSectionPage("状态", content, "基础字段与当前模块", _stateList);
    }

    private Control BuildUnitsStatePage()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterEntries = new (string Filter, string Title, float Weight)[1 + LiveUnitCategories.Length];
        filterEntries[0] = (string.Empty, "全部", 2.4F);
        for (var i = 0; i < LiveUnitCategories.Length; i++)
        {
            var category = LiveUnitCategories[i];
            var title = ClassStateCatalog.GetCategoryDisplayName(category);
            filterEntries[i + 1] = (category, title, title.Length >= 3 ? 3.0F : 2.4F);
        }

        var totalWeight = filterEntries.Sum(entry => entry.Weight);
        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = filterEntries.Length,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        filterBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabs = new UiPillTab[filterEntries.Length];
        void SelectUnitFilter(string filter)
        {
            _selectedUnitStateFilter = filter;
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i].Selected = string.Equals(filterEntries[i].Filter, filter, StringComparison.Ordinal);
            }

            if (_lastSnapshot is { } snapshot)
            {
                UpdateUnitStateList(snapshot);
            }
        }

        for (var i = 0; i < filterEntries.Length; i++)
        {
            var entry = filterEntries[i];
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, entry.Weight * 100F / totalWeight));
            var tab = new UiPillTab(entry.Title) { Margin = new Padding(2, 0, 2, 0) };
            tab.Click += (_, _) => SelectUnitFilter(entry.Filter);
            tabs[i] = tab;
            filterBar.Controls.Add(tab, i, 0);
        }

        SelectUnitFilter(string.Empty);
        content.Controls.Add(filterBar, 0, 0);
        content.Controls.Add(_unitStateList, 0, 1);
        return BuildFixedWidthSectionPage("单位", content, "目标、焦点、鼠标、宠物与首领 1–5 实时状态", _unitStateList);
    }

    private Control BuildSkillsStatePage()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterEntries = new (string Filter, string Title, int Width)[]
        {
            (string.Empty, "全部", 88),
            (LiveSkillQueueCategory, LiveSkillQueueCategory, 112),
            (OverrideSpellLayout.Category, OverrideSpellLayout.Category, 96)
        };

        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = filterEntries.Length + 1,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        filterBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabs = new UiPillTab[filterEntries.Length];
        void SelectSkillFilter(string filter)
        {
            _selectedSkillStateFilter = filter;
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i].Selected = string.Equals(filterEntries[i].Filter, filter, StringComparison.Ordinal);
            }

            if (_lastSnapshot is { } snapshot)
            {
                UpdateSkillStateList(snapshot);
            }
        }

        for (var i = 0; i < filterEntries.Length; i++)
        {
            var entry = filterEntries[i];
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, entry.Width));
            var tab = new UiPillTab(entry.Title) { Margin = new Padding(0, 0, 6, 0) };
            tab.Click += (_, _) => SelectSkillFilter(entry.Filter);
            tabs[i] = tab;
            filterBar.Controls.Add(tab, i, 0);
        }
        filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        SelectSkillFilter(string.Empty);
        content.Controls.Add(filterBar, 0, 0);
        content.Controls.Add(_skillStateList, 0, 1);
        return BuildFixedWidthSectionPage("技能", content, "列队技能与替换技实时状态", _skillStateList);
    }

    private Control BuildTalentsStatePage()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterEntries = new (string Filter, string Title, int Width)[]
        {
            (string.Empty, "全部", 88),
            ("已点", "已点", 88),
            ("天赋树", "天赋树", 96)
        };

        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = filterEntries.Length + 1,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        filterBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabs = new UiPillTab[filterEntries.Length];
        void SelectTalentFilter(string filter)
        {
            _selectedTalentFilter = filter;
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i].Selected = string.Equals(filterEntries[i].Filter, filter, StringComparison.Ordinal);
            }

            if (_lastSnapshot is { } snapshot)
            {
                UpdateTalentList(snapshot);
            }
        }

        for (var i = 0; i < filterEntries.Length; i++)
        {
            var entry = filterEntries[i];
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, entry.Width));
            var tab = new UiPillTab(entry.Title) { Margin = new Padding(0, 0, 6, 0) };
            tab.Click += (_, _) => SelectTalentFilter(entry.Filter);
            tabs[i] = tab;
            filterBar.Controls.Add(tab, i, 0);
        }
        filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        SelectTalentFilter(string.Empty);
        content.Controls.Add(filterBar, 0, 0);
        content.Controls.Add(_talentList, 0, 1);
        return BuildFixedWidthSectionPage("天赋", content, "天赋树花费与各天赋点数", _talentList);
    }

    private Control BuildLogPage()
    {
        var scrollHost = new UiThemedPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };

        var card = new UiCardPanel
        {
            Dock = DockStyle.None,
            Location = Point.Empty,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0),
            Width = SettingsContentWidth
        };
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        var copyButton = UiTheme.CreateButton("复制全部", UiTheme.ButtonKind.Secondary);
        UiTheme.StyleActionButton(copyButton, 108);
        copyButton.Margin = new Padding(0, 0, 8, 6);
        copyButton.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(_logTextBox.Text))
            {
                Clipboard.SetText(_logTextBox.Text);
                ShowToast("已复制全部日志到剪贴板", UiToastKind.Success);
            }
            else
            {
                ShowToast("当前没有可复制的日志", UiToastKind.Info);
            }
        };
        var clearButton = UiTheme.CreateButton("清空显示", UiTheme.ButtonKind.Danger);
        UiTheme.StyleActionButton(clearButton, 108);
        clearButton.Margin = new Padding(0, 0, 18, 6);
        clearButton.Click += (_, _) =>
        {
            _logTextBox.Clear();
            ShowToast("已清空日志显示", UiToastKind.Info);
        };
        var autoScroll = new UiToggleSwitch
        {
            Text = "自动滚动",
            Checked = true,
            Margin = new Padding(0, 2, 0, 0)
        };
        autoScroll.SizeToFit();
        autoScroll.CheckedChanged += (_, _) => _autoScrollLog = autoScroll.Checked;
        toolbar.Controls.Add(copyButton);
        toolbar.Controls.Add(clearButton);
        toolbar.Controls.Add(autoScroll);
        card.Controls.Add(toolbar, 0, 0);
        _logTextBox.Dock = DockStyle.Fill;
        _logTextBox.Margin = new Padding(0);
        card.Controls.Add(_logTextBox, 0, 1);

        void SyncScrollLayout()
        {
            var viewHeight = scrollHost.ClientSize.Height;
            var height = Math.Max(200, viewHeight);
            SyncCenteredContentLayout(scrollHost, card, SettingsContentWidth, height);
        }

        scrollHost.Controls.Add(card);
        scrollHost.Resize += (_, _) => SyncScrollLayout();
        scrollHost.HandleCreated += (_, _) => BeginInvoke(SyncScrollLayout);
        SyncScrollLayout();
        return scrollHost;
    }

    public void AttachSettingsPanel(Control panel)
    {
        panel.Dock = DockStyle.Fill;
        _settingsHost.Controls.Add(panel);
    }

    public void AttachConfigEditor(Control panel)
    {
        panel.Dock = DockStyle.Fill;
        _configHost.Controls.Add(panel);
    }

    public void AttachModuleEditor(Control panel)
    {
        panel.Dock = DockStyle.Fill;
        _moduleHost.Controls.Add(panel);
    }

    internal WindowBounds GetCachedBounds()
    {
        return new WindowBounds
        {
            X = Left,
            Y = Top,
            Width = Width,
            Height = Height
        };
    }

    internal void ApplyCachedBounds(WindowBounds? bounds)
    {
        if (bounds is null)
        {
            return;
        }

        var requestedBounds = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        if (!UiCacheStore.IsBoundsVisible(requestedBounds))
        {
            return;
        }

        var workingArea = Screen.FromRectangle(requestedBounds).WorkingArea;
        var width = Math.Min(Math.Max(MinimumSize.Width, bounds.Width), workingArea.Width);
        var height = Math.Min(Math.Max(MinimumSize.Height, bounds.Height), workingArea.Height);
        var restoredBounds = new Rectangle(
            Math.Clamp(bounds.X, workingArea.Left, workingArea.Right - width),
            Math.Clamp(bounds.Y, workingArea.Top, workingArea.Bottom - height),
            width,
            height);

        StartPosition = FormStartPosition.Manual;
        Bounds = restoredBounds;
        _hasKnownBounds = true;
    }

    internal bool HasKnownBounds => _hasKnownBounds || Visible;

    internal void ApplyCachedPage(string? pageKey)
    {
        var page = string.Equals(pageKey, "Macros", StringComparison.OrdinalIgnoreCase)
            ? SettingsPage.Config
            : Enum.TryParse<SettingsPage>(pageKey, ignoreCase: true, out var cachedPage)
              && _navItems.Any(item => item.Page == cachedPage)
                ? cachedPage
                : SettingsPage.General;
        SelectView(page);
    }

    internal void ApplyCachedSidebar(int? expandedWidth, bool? collapsed)
    {
        if (expandedWidth is { } width)
        {
            _sidebarExpandedWidth = Math.Clamp(width, MinExpandedSidebarWidth, MaxSidebarWidth);
        }

        SetSidebarWidth(collapsed == true ? CompactSidebarWidth : _sidebarExpandedWidth);
    }

    internal void SetPageDirty(SettingsPage page, bool dirty)
    {
        if (dirty)
        {
            _dirtyPages.Add(page);
        }
        else
        {
            _dirtyPages.Remove(page);
        }

        var navEntry = _navItems.FirstOrDefault(item => item.Page == page);
        if (navEntry.Button is not null)
        {
            navEntry.Button.IsDirty = dirty;
            _toolTip.SetToolTip(navEntry.Button, dirty ? $"{navEntry.Button.Text}（有未保存修改）" : navEntry.Button.Text);
        }
    }

    private void AddSidebarGroup(FlowLayoutPanel nav, string title)
    {
        var group = new Label
        {
            Text = title,
            AutoSize = false,
            Size = new Size(SidebarWidth - 20, 28),
            Margin = new Padding(10, nav.Controls.Count == 0 ? 4 : 14, 0, 2),
            Padding = Padding.Empty,
            ForeColor = Color.FromArgb(136, 141, 150),
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft
        };
        _sidebarGroups.Add(group);
        nav.Controls.Add(group);
    }

    private void AddNavItem(FlowLayoutPanel nav, SettingsPage page, string text, string iconName, Control view, string groupTitle)
    {
        view.Dock = DockStyle.Fill;
        view.Visible = false;
        _contentHost.Controls.Add(view);

        var button = new SettingsNavButton
        {
            Text = text,
            IconName = iconName,
            AutoSize = false,
            Size = new Size(SidebarWidth - 20, SidebarItemHeight),
            Font = new Font(Font.FontFamily, 9.25F, FontStyle.Regular),
            Margin = new Padding(0, 1, 0, 1),
            Cursor = Cursors.Hand,
            TabStop = true,
            AccessibleRole = AccessibleRole.PageTab,
            AccessibleName = text
        };

        button.Click += (_, _) => SelectView(page);
        _toolTip.SetToolTip(button, text);
        _navItems.Add((button, view, page, groupTitle));
        nav.Controls.Add(button);
    }

    private void SelectView(SettingsPage page)
    {
        _selectedPage = page;
        ObservationChanged?.Invoke(this, EventArgs.Empty);
        if (page == SettingsPage.About)
        {
            var profile = _resolveProfile();
            UpdateAboutPath(_aboutModulePathLabel, profile.ModuleDirectory);
            UpdateAboutPath(_aboutConfigPathLabel,
                ConfigService.ResolveConfigPath(profile.RuntimeDirectory));
        }

        string? activeGroup = null;
        string? activeTitle = null;
        _contentHost.SuspendLayout();
        try
        {
            foreach (var (button, view, itemPage, groupTitle) in _navItems)
            {
                var selected = itemPage == page;
                button.IsSelected = selected;
                SetPageVisible(view, selected);
                if (selected)
                {
                    activeGroup = groupTitle;
                    activeTitle = button.Text;
                    view.BringToFront();
                }
            }
        }
        finally
        {
            _contentHost.ResumeLayout(true);
        }

        if (_breadcrumbLabel is not null && activeTitle is not null)
        {
            _breadcrumbLabel.Text = $"{activeGroup}  ›  {activeTitle}";
            LayoutTitleBar();
        }

        _toastHost?.BringToFront();

        if (Visible && _lastSnapshot is { } snapshot)
        {
            UpdateSelectedPage(snapshot);
        }
    }

    private static void SetPageVisible(Control view, bool visible)
    {
        // 父容器隐藏时 Visible 恒为 false，仍须写入每页自身的显隐状态。
        if (view.Parent is { Visible: true } && view.Visible == visible)
        {
            return;
        }

        // 显隐会逐层触发自动布局；先暂停整个控件树，避免每个子控件都重算上层页面。
        var controls = new List<Control>();
        void Suspend(Control control)
        {
            control.SuspendLayout();
            controls.Add(control);
            foreach (Control child in control.Controls)
            {
                Suspend(child);
            }
        }

        Suspend(view);
        try
        {
            view.Visible = visible;
        }
        finally
        {
            for (var i = controls.Count - 1; i >= 0; i--)
            {
                controls[i].ResumeLayout(visible);
            }
        }
    }

    /// <summary>
    /// 首领页首次点开时再构建（避免启动/进设置就创建大量控件）。
    /// </summary>
    private Control CreateLazyBossNumbersPage()
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };
        string? builtVersion = null;
        host.VisibleChanged += (_, _) =>
        {
            var version = _resolveProfile().Version;
            if (!host.Visible || builtVersion == version || host.IsDisposed)
            {
                return;
            }

            builtVersion = version;
            host.SuspendLayout();
            try
            {
                foreach (Control previous in host.Controls.Cast<Control>().ToArray())
                {
                    // 先释放虚拟行，再销毁父控件句柄，避免版本切换时逐项清理。
                    foreach (var list in previous.Controls.Find("boss-numbers-list", true).OfType<ListView>())
                        if (list.VirtualMode) list.VirtualListSize = 0;
                    previous.Dispose();
                }
                var page = BuildBossNumbersPage();
                page.Dock = DockStyle.Fill;
                host.Controls.Add(page);
            }
            finally
            {
                host.ResumeLayout(true);
            }
        };
        return host;
    }

    private static Control CreateCenteredCardStack(Control content)
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = false,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        content.Dock = DockStyle.None;
        content.Margin = Padding.Empty;
        host.Controls.Add(content);

        void SyncLayout()
        {
            if (host.ClientSize.Width <= 0 || host.ClientSize.Height <= 0)
            {
                return;
            }

            SyncCenteredContentLayout(host, content, SettingsContentWidth, host.ClientSize.Height);
        }

        host.Resize += (_, _) => SyncLayout();
        host.HandleCreated += (_, _) => SyncLayout();
        SyncLayout();
        return host;
    }

    private static UiDropDown CreateReferenceFilter(int width)
    {
        var filter = new UiDropDown
        {
            AutoSize = false,
            Size = new Size(width, 36),
            DropDownWidth = Math.Max(width, 280),
            Margin = new Padding(0, 4, 10, 4)
        };
        UiTheme.StyleComboBox(filter);
        return filter;
    }

    private Control BuildAboutPanel()
    {
        var scrollHost = new UiThemedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            AutoScroll = true,
            Margin = new Padding(0)
        };

        var panel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 6,
            Location = Point.Empty,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };
        ApplySettingsCardWidth(panel);
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var infoCard = new UiCardPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0, 0, 0, UiTheme.PageGap)
        };
        ApplySettingsCardWidth(infoCard);
        infoCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        infoCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, AboutLogoSize + UiTheme.PageGap));
        infoCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        infoCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var heading = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, UiTheme.PageGap)
        };
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        heading.Controls.Add(new Label
        {
            Text = AppInfo.AppName,
            AutoSize = true,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 18F, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 4)
        }, 0, 0);
        heading.Controls.Add(new Label
        {
            Text = "世界上的大多数人想到荒坂公司时，脑中浮现的景象便是被众多企业、组织、权势雇佣的黑衣保安。",
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9.5F, FontStyle.Regular),
            MaximumSize = new Size(500, 0),
            Margin = new Padding(0)
        }, 0, 1);
        infoCard.Controls.Add(heading, 0, 0);

        var assembly = Assembly.GetExecutingAssembly();
        var version = AppInfo.Version;
        var company = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company;
        company = string.IsNullOrWhiteSpace(company) ? "Arasaka Corporation" : company;
        var details = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 0,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddAboutRow(details, "产品", AppInfo.AppName);
        AddAboutRow(details, "公司", company);
        AddAboutRow(details, "版本", version);
        AddAboutRow(details, "类型", "冲锋枪");
        AddAboutRow(details, "介绍", "它一分钟打出去的子弹比荒坂偷的税还要多。");
        AddAboutRow(details, "用途", "有时人们只想把子弹全打出去，在硝烟过后品味眼前的一片狼藉。");
        var profile = _resolveProfile();
        var modulePath = profile.ModuleDirectory;
        var configPath = ConfigService.ResolveConfigPath(profile.RuntimeDirectory);
        _aboutModulePathLabel = AddAboutRow(details, "模块目录", FormatAboutPath(modulePath), modulePath);
        _aboutConfigPathLabel = AddAboutRow(details, "配置目录", FormatAboutPath(configPath), configPath);
        infoCard.Controls.Add(details, 0, 1);
        var logo = new AboutLogoBox(GetEmbeddedResourceName(AboutLogoResourcePath), AboutLogoSize, AboutLogoOpacity)
        {
            Dock = DockStyle.Fill,
            MinimumSize = new Size(AboutLogoSize, AboutLogoSize),
            Margin = new Padding(UiTheme.PageGap, 0, 0, 0)
        };
        infoCard.Controls.Add(logo, 1, 0);
        infoCard.SetRowSpan(logo, 2);
        panel.Controls.Add(infoCard, 0, 0);
        panel.Controls.Add(CreateAboutArticleCard("免责声明", AboutDisclaimerText), 0, 1);
        panel.Controls.Add(CreateAboutArticleCard("许可证", AboutMitLicenseText), 0, 2);
        panel.Controls.Add(CreateAboutArticleCard("界面图标来源", AboutBootstrapIconsAttributionText), 0, 3);
        panel.Controls.Add(CreateAboutArticleCard("技能与物品图标来源", AboutCleanIconsAttributionText), 0, 4);
        panel.Controls.Add(CreateAboutArticleCard("数据来源", AboutWowListfileAttributionText), 0, 5);

        var syncingAboutLayout = false;
        void SyncAboutLayout()
        {
            if (syncingAboutLayout || scrollHost.IsDisposed)
            {
                return;
            }

            syncingAboutLayout = true;
            try
            {
                var width = Math.Min(SettingsContentWidth, Math.Max(1, scrollHost.ClientSize.Width));
                if (panel.MinimumSize.Width != width || panel.MaximumSize.Width != width)
                {
                    panel.MaximumSize = Size.Empty;
                    panel.MinimumSize = new Size(width, 0);
                    panel.MaximumSize = new Size(width, 0);
                }
                SyncCenteredContentLayout(scrollHost, panel, SettingsContentWidth);
                foreach (Control card in panel.Controls)
                {
                    if (card.MinimumSize.Width != width || card.MaximumSize.Width != width)
                    {
                        card.MaximumSize = Size.Empty;
                        card.MinimumSize = new Size(width, 0);
                        card.MaximumSize = new Size(width, 0);
                    }
                    if (card.Width != width)
                    {
                        card.Width = width;
                    }
                }
            }
            finally
            {
                syncingAboutLayout = false;
            }
        }

        scrollHost.Controls.Add(panel);
        scrollHost.Resize += (_, _) => SyncAboutLayout();
        scrollHost.HandleCreated += (_, _) => BeginInvoke(SyncAboutLayout);
        panel.SizeChanged += (_, _) => SyncAboutLayout();
        SyncAboutLayout();
        return scrollHost;
    }

    private static void ApplySettingsCardWidth(Control card)
    {
        card.Dock = DockStyle.None;
        card.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        card.Width = SettingsContentWidth;
    }

    private Control CreateAboutArticleCard(string title, string body)
    {
        var card = new UiCardPanel
        {
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0, 0, 0, UiTheme.PageGap)
        };
        ApplySettingsCardWidth(card);
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var heading = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8)
        };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, AboutScaleIconSize + 6));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.Controls.Add(new AboutScaleIcon
        {
            Width = AboutScaleIconSize,
            Height = AboutScaleIconSize,
            Margin = new Padding(0, 1, 6, 0)
        }, 0, 0);
        heading.Controls.Add(new Label
        {
            Text = title,
            AutoSize = true,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Accent,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0)
        }, 1, 0);
        card.Controls.Add(heading, 0, 0);

        var bodyLabel = new Label
        {
            Text = body,
            AutoSize = true,
            Dock = DockStyle.Top,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Regular),
            MaximumSize = new Size(680, 0),
            Margin = new Padding(0)
        };
        card.Controls.Add(bodyLabel, 0, 1);
        return card;
    }

    /// <summary>
    /// 字段页分组：与 ClassStateCatalog.TopCategories 对齐，拆成两张全宽卡（对齐首领页两赛季）。
    /// </summary>
    private static readonly string[] PlayerCommonFieldCategories =
    [
        ClassStateCatalog.CategoryState,
        ClassStateCatalog.CategorySpecial,
        ClassStateCatalog.CategoryResource,
        ClassStateCatalog.CategoryRegion,
        ClassStateCatalog.CategoryConfig
    ];

    private static readonly string[] UnitCommonFieldCategories =
    [
        ClassStateCatalog.CategoryTarget,
        ClassStateCatalog.CategoryFocus,
        ClassStateCatalog.CategoryMouseover,
        ClassStateCatalog.CategoryPet,
        ClassStateCatalog.CategoryBoss1,
        ClassStateCatalog.CategoryBoss2,
        ClassStateCatalog.CategoryBoss3,
        ClassStateCatalog.CategoryBoss4,
        ClassStateCatalog.CategoryBoss5
    ];

    /// <summary>
    /// 字段页首次点开时再构建（与首领页一致，避免启动即创建大量 ListView 行）。
    /// </summary>
    private Control CreateLazyCommonFieldsPage()
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };
        var built = false;
        host.VisibleChanged += (_, _) =>
        {
            if (!host.Visible || built || host.IsDisposed)
            {
                return;
            }

            built = true;
            host.SuspendLayout();
            try
            {
                var page = BuildCommonFieldsPanel();
                page.Dock = DockStyle.Fill;
                host.Controls.Add(page);
            }
            finally
            {
                host.ResumeLayout(true);
            }
        };
        return host;
    }

    private Control BuildCommonFieldsPanel()
    {
        // 两张全宽大卡各挂一个 ListView（分组=分类），视觉对齐首领页两赛季卡片。
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        root.SuspendLayout();
        try
        {
            var playerCard = CreateCommonFieldCard(
                "玩家与资源",
                "common-fields-player-v1",
                EnumerateCatalogFieldRows(PlayerCommonFieldCategories));
            playerCard.Margin = new Padding(0, 0, 0, UiTheme.PageGap);
            root.Controls.Add(playerCard, 0, 0);

            var unitRows = EnumerateCatalogFieldRows(UnitCommonFieldCategories)
                .Concat(EnumerateNameplateFieldRows())
                .ToArray();
            var unitCard = CreateCommonFieldCard("单位字段", "common-fields-unit-v1", unitRows);
            unitCard.Margin = new Padding(0);
            root.Controls.Add(unitCard, 0, 1);
        }
        finally
        {
            root.ResumeLayout(true);
        }

        return CreateCenteredCardStack(root);
    }

    /// <summary>
    /// 从 ClassStateCatalog 按分类顺序枚举字段行；分类显示名走 GetCategoryDisplayName（状态→玩家）。
    /// </summary>
    private static IReadOnlyList<(string Category, string Field)> EnumerateCatalogFieldRows(
        IReadOnlyList<string> categories)
    {
        var rows = new List<(string Category, string Field)>();
        foreach (var category in categories)
        {
            var displayCategory = ClassStateCatalog.GetCategoryDisplayName(category);
            foreach (var option in ClassStateCatalog.GetOptions(category))
            {
                rows.Add((displayCategory, option.Name));
            }
        }

        return rows;
    }

    /// <summary>
    /// 姓名板条件字段来自 NameplateStateLayout（映射格、TTD 别名与槽位模式），不在 ClassStateCatalog 内。
    /// </summary>
    private static IReadOnlyList<(string Category, string Field)> EnumerateNameplateFieldRows()
    {
        const string category = NameplateStateLayout.MappingClassification;
        var rows = new List<(string Category, string Field)>();
        foreach (var name in NameplateStateLayout.MappingFieldNames)
        {
            rows.Add((category, name));
        }

        foreach (var alias in NameplateStateLayout.UnitTtdAliases)
        {
            rows.Add((category, alias.TtdField));
        }

        rows.Add((category, "nameplates.N.存在"));
        rows.Add((category, "nameplates.N.生命值"));
        rows.Add((category, "nameplates.N.距离"));
        rows.Add((category, "nameplates.N.战斗"));
        rows.Add((category, "nameplates.N.施法技能"));
        rows.Add((category, "nameplates.N.施法(倒计时)"));
        rows.Add((category, "nameplates.N.TTD"));
        rows.Add((category, "nameplates.N.光环N"));
        return rows;
    }

    private Control CreateCommonFieldCard(
        string title,
        string cacheKey,
        IReadOnlyList<(string Category, string Field)> rows)
    {
        var card = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        card.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 12F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0)
        }, 0, 0);

        // 名称列 FillRemaining 上限须够大，否则宽窗口右侧会留出空白深灰条。
        // 不用 ShowGroups：.NET ListView 组头无法 OwnerDraw，系统默认呈链接色。
        var list = UiTheme.CreateListView(
            Font,
            cacheKey,
            new UiTheme.ListColumn("分类", 96, 220),
            new UiTheme.ListColumn("字段", 160, 2000, FillRemaining: true));
        list.BackColor = UiTheme.SurfaceRaised;
        list.ShowGroups = false;
        UiTheme.EmphasizeListViewPrimaryColumn(list, Font);

        list.BeginUpdate();
        try
        {
            string? lastCategory = null;
            foreach (var (category, field) in rows)
            {
                // 同分类仅首行显示分类名，避免整列重复；字重/颜色由 Emphasize 统一。
                var showCategory = !string.Equals(category, lastCategory, StringComparison.Ordinal);
                list.Items.Add(new ListViewItem(
                [
                    showCategory ? category : string.Empty,
                    field
                ]));
                lastCategory = category;
            }
        }
        finally
        {
            list.EndUpdate();
        }

        card.Controls.Add(list, 0, 1);
        return card;
    }

    private static string GetEmbeddedResourceName(string resourcePath)
        => $"{typeof(StatusForm).Namespace}.{resourcePath}";

    private static string FormatAboutPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "-";
        }

        try
        {
            var baseDirectory = Path.GetFullPath(AppPaths.BaseDirectory);
            var fullPath = Path.GetFullPath(path);
            var relativePath = Path.GetRelativePath(baseDirectory, fullPath);
            // 路径位于 exe 目录之外时直接显示完整路径，避免冗长的 ..\..\ 相对路径文本。
            if (relativePath == ".."
                || relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                return fullPath;
            }

            return string.IsNullOrWhiteSpace(relativePath) ? "." : relativePath;
        }
        catch
        {
            return path;
        }
    }

    private void UpdateAboutPath(Label label, string path)
    {
        label.Text = FormatAboutPath(path);
        _toolTip.SetToolTip(label, path);
    }

    private Label AddAboutRow(TableLayoutPanel panel, string name, string value, string? tooltip = null)
    {
        var row = panel.RowCount++;
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(new Label
        {
            Text = name,
            AutoSize = false,
            Width = 104,
            Height = 26,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 18, 8)
        }, 0, row);
        var valueLabel = new Label
        {
            Text = value,
            Dock = DockStyle.Fill,
            AutoSize = false,
            AutoEllipsis = true,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 0, 8)
        };
        _toolTip.SetToolTip(valueLabel, tooltip ?? value);
        panel.Controls.Add(valueLabel, 1, row);
        return valueLabel;
    }

    private sealed class AboutScaleIcon : Control
    {
        public AboutScaleIcon()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.UserPaint,
                true);
            BackColor = Color.Transparent;
            Size = new Size(AboutScaleIconSize, AboutScaleIconSize);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var w = Math.Max(1, Width - 1);
            var h = Math.Max(1, Height - 1);
            using var pen = new Pen(UiTheme.Accent, 1.4F)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };

            var fulcrum = new PointF(w * 0.50F, h * 0.18F);
            var leftHang = new PointF(w * 0.20F, h * 0.22F);
            var rightHang = new PointF(w * 0.80F, h * 0.22F);
            graphics.DrawLine(pen, leftHang, fulcrum);
            graphics.DrawLine(pen, fulcrum, rightHang);
            graphics.DrawLine(pen, fulcrum, new PointF(w * 0.50F, h * 0.78F));
            graphics.DrawLine(pen, new PointF(w * 0.32F, h * 0.88F), new PointF(w * 0.68F, h * 0.88F));

            DrawPan(graphics, pen, leftHang, w * 0.18F, h * 0.42F);
            DrawPan(graphics, pen, rightHang, w * 0.18F, h * 0.42F);
        }

        private static void DrawPan(Graphics graphics, Pen pen, PointF hang, float panHalfWidth, float panHeight)
        {
            var panTop = hang.Y + panHeight * 0.28F;
            var panBottom = hang.Y + panHeight;
            graphics.DrawLine(pen, hang, new PointF(hang.X, panTop));
            graphics.DrawLines(pen, [
                new PointF(hang.X - panHalfWidth, panTop),
                new PointF(hang.X, panBottom),
                new PointF(hang.X + panHalfWidth, panTop)]);
        }
    }

    private sealed class AboutLogoBox : Control
    {
        private readonly Bitmap? _logo;
        private readonly int _logoSize;
        private readonly float _opacity;

        public AboutLogoBox(string resourceName, int logoSize, float opacity)
        {
            _logoSize = logoSize;
            _opacity = Math.Clamp(opacity, 0F, 1F);
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.UserPaint,
                true);
            BackColor = UiTheme.SurfaceRaised;
            ResizeRedraw = true;

            using var stream = typeof(StatusForm).Assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                return;
            }

            using var image = Image.FromStream(stream);
            _logo = new Bitmap(image);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_logo is null || ClientSize.Width <= 1 || ClientSize.Height <= 1)
            {
                return;
            }

            var size = Math.Min(_logoSize, Math.Min(ClientSize.Width, ClientSize.Height));
            var bounds = new Rectangle(
                Math.Max(0, (ClientSize.Width - size) / 2),
                Math.Max(0, (ClientSize.Height - size) / 2),
                size,
                size);

            using var attributes = new ImageAttributes();
            attributes.SetColorKey(Color.Black, Color.FromArgb(24, 24, 24));
            var colorMatrix = new ColorMatrix
            {
                Matrix33 = _opacity
            };
            attributes.SetColorMatrix(
                colorMatrix,
                ColorMatrixFlag.Default,
                ColorAdjustType.Bitmap);

            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            e.Graphics.DrawImage(
                _logo,
                bounds,
                0,
                0,
                _logo.Width,
                _logo.Height,
                GraphicsUnit.Pixel,
                attributes);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _logo?.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    public void ShowOrActivate(RenderSnapshot? snapshot)
    {
        if (snapshot is not null)
        {
            _lastSnapshot = snapshot;
        }

        if (!Visible)
        {
            Show();
            _hasKnownBounds = true;
            EnsureNotTopmost();
        }
        else
        {
            _hasKnownBounds = true;
            Activate();
        }

        if (_lastSnapshot is { } latestSnapshot)
        {
            UpdateSelectedPage(latestSnapshot);
        }
    }

    public void ShowSettings(RenderSnapshot? snapshot)
    {
        ShowOrActivate(snapshot);
    }

    private void EnsureNotTopmost()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        TopMost = false;
        NativeMethods.SetWindowPos(
            Handle,
            NativeMethods.HwndNotTopmost,
            0,
            0,
            0,
            0,
            NativeMethods.SwpNomove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
    }

    public void ApplySnapshot(RenderSnapshot snapshot)
    {
        _lastSnapshot = snapshot;
        if (!Visible)
        {
            return;
        }

        UpdateSelectedPage(snapshot);
    }

    public void AppendLog(string message)
    {
        if (_logTextBox.IsDisposed)
        {
            return;
        }

        var line = $"{DateTime.Now:HH:mm:ss}  {message}{Environment.NewLine}";
        _logTextBox.AppendText(line);

        if (_logTextBox.TextLength > 24000)
        {
            _logTextBox.Text = _logTextBox.Text[^18000..];
        }

        if (_autoScrollLog)
        {
            _logTextBox.SelectionStart = _logTextBox.TextLength;
            _logTextBox.ScrollToCaret();
        }
    }

    private void UpdateSelectedPage(RenderSnapshot snapshot)
    {
        // 隐藏页面只保留最新快照，切换页面或重新打开窗口时再补上数据。
        switch (_selectedPage)
        {
            case SettingsPage.Status:
                UpdateStateList(snapshot);
                break;
            case SettingsPage.Units:
                UpdateUnitStateList(snapshot);
                break;
            case SettingsPage.Auras:
                UpdateAuraList(snapshot);
                break;
            case SettingsPage.Cooldowns:
                UpdateSpellList(snapshot);
                break;
            case SettingsPage.Skills:
                UpdateSkillStateList(snapshot);
                break;
            case SettingsPage.EquippedItems:
                UpdateEquippedItemsList(snapshot);
                break;
            case SettingsPage.Talents:
                UpdateTalentList(snapshot);
                break;
            case SettingsPage.DynamicUnits:
                UpdateDynamicUnitList(snapshot);
                break;
            case SettingsPage.Party:
                UpdatePartyList(snapshot);
                break;
            case SettingsPage.Nameplates:
                UpdateNameplateList(snapshot);
                break;
            case SettingsPage.Timeline:
                UpdateTimelineList(snapshot);
                break;
            case SettingsPage.Logic:
                UpdateUnitInfoList(snapshot);
                break;
        }
    }

    private sealed class SettingsNavButton : UiButton
    {
        private bool _hovered;
        private bool _pressed;
        private bool _isSelected;
        private bool _isDirty;
        private bool _isCompact;

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string IconName { get; set; } = string.Empty;

        public SettingsNavButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = UiTheme.SettingsNavigation;
            ForeColor = UiTheme.Muted;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                {
                    return;
                }

                _isSelected = value;
                Invalidate();
            }
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsDirty
        {
            get => _isDirty;
            set
            {
                if (_isDirty == value)
                {
                    return;
                }

                _isDirty = value;
                Invalidate();
            }
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsCompact
        {
            get => _isCompact;
            set
            {
                if (_isCompact == value)
                {
                    return;
                }

                _isCompact = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            if (mevent.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            _pressed = false;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var graphics = pevent.Graphics;
            graphics.Clear(UiTheme.SettingsNavigation);
            var scale = Math.Max(1f, DeviceDpi / 96f);
            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var oldSmoothingMode = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var backgroundColor = _isSelected
                ? (_pressed ? Color.FromArgb(39, 42, 48) : _hovered ? Color.FromArgb(48, 52, 60) : Color.FromArgb(41, 44, 51))
                : _pressed
                    ? UiTheme.Pressed
                    : _hovered
                        ? Color.FromArgb(35, 37, 42)
                        : UiTheme.SettingsNavigation;
            using (var path = UiTheme.CreateRoundedRectanglePath(bounds, Math.Max(6, (int)Math.Round(6 * scale))))
            using (var background = new SolidBrush(backgroundColor))
            {
                graphics.FillPath(background, path);
                if (_isSelected)
                {
                    // WinUI 3 标志性短圆角垂直指示条
                    var barW = Math.Max(3, (int)Math.Round(3 * scale));
                    var barH = Math.Max(14, (int)Math.Round(16 * scale));
                    var barRect = new Rectangle(
                        Math.Max(1, (int)Math.Round(2 * scale)),
                        (Height - barH) / 2,
                        barW,
                        barH);
                    using var barPath = UiTheme.CreateRoundedRectanglePath(barRect, Math.Max(1, barW / 2));
                    using var indicator = new SolidBrush(UiTheme.Accent);
                    graphics.FillPath(indicator, barPath);
                }
            }

            graphics.SmoothingMode = oldSmoothingMode;

            var iconSize = Math.Max(16, (int)Math.Round(18 * scale));
            var iconLeft = _isCompact
                ? (Width - iconSize) / 2
                : (int)Math.Round(14 * scale);
            var dirtyReserve = _isDirty
                ? (int)Math.Round(NavItemDirtyReserve * scale)
                : (int)Math.Round(6 * scale);
            var itemColor = _isSelected ? UiTheme.Accent : _hovered ? UiTheme.Text : UiTheme.Muted;
            UiIconCatalog.Draw(graphics, IconName,
                new Rectangle(iconLeft, (Height - iconSize) / 2, iconSize, iconSize), itemColor);
            if (!_isCompact)
            {
                var textLeft = iconLeft + iconSize + (int)Math.Round(12 * scale);
                var textBounds = new Rectangle(
                    textLeft,
                    0,
                    Math.Max(0, Width - textLeft - dirtyReserve),
                    Height);
                TextRenderer.DrawText(
                    graphics,
                    Text,
                    Font,
                    textBounds,
                    _isSelected || _hovered ? UiTheme.Text : UiTheme.Muted,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.EndEllipsis);
            }

            if (_isDirty)
            {
                var dotSize = Math.Max(5, (int)Math.Round(6 * scale));
                var reserveLeft = Width - dirtyReserve;
                var dotLeft = _isCompact
                    ? Width - dotSize - Math.Max(6, (int)Math.Round(7 * scale))
                    : reserveLeft + (dirtyReserve - dotSize) / 2;
                using var warning = new SolidBrush(UiTheme.Warning);
                graphics.FillEllipse(
                    warning,
                    Math.Max(0, Math.Min(dotLeft, Width - dotSize)),
                    _isCompact ? Math.Max(5, (int)Math.Round(5 * scale)) : (Height - dotSize) / 2,
                    dotSize,
                    dotSize);
            }

            if (Focused && ShowFocusCues)
            {
                var focusBounds = Rectangle.Inflate(bounds, -(int)Math.Round(2 * scale), -(int)Math.Round(2 * scale));
                using var focusPath = UiTheme.CreateRoundedRectanglePath(focusBounds, Math.Max(5, (int)Math.Round(6 * scale)));
                using var focusPen = new Pen(UiTheme.Accent, 1f);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.DrawPath(focusPen, focusPath);
            }
        }
    }

    private enum WindowCaptionButtonKind
    {
        Minimize,
        Maximize,
        Restore,
        Close
    }

    private sealed class WindowCaptionButton : Control
    {
        private WindowCaptionButtonKind _kind;
        private bool _hovered;
        private bool _pressed;

        public WindowCaptionButton(WindowCaptionButtonKind kind)
        {
            _kind = kind;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
            BackColor = UiTheme.TitleBar;
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public WindowCaptionButtonKind Kind
        {
            get => _kind;
            set
            {
                if (_kind == value)
                {
                    return;
                }

                _kind = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pressed = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var bg = _kind == WindowCaptionButtonKind.Close
                ? (_pressed ? Color.FromArgb(168, 36, 24) : _hovered ? UiTheme.CloseHover : UiTheme.TitleBar)
                : (_pressed ? UiTheme.Pressed : _hovered ? UiTheme.Hover : UiTheme.TitleBar);
            g.Clear(bg);

            var fg = _kind == WindowCaptionButtonKind.Close && (_hovered || _pressed)
                ? Color.White
                : _hovered
                    ? UiTheme.Text
                    : UiTheme.Muted;
            var cx = ClientSize.Width / 2;
            var cy = ClientSize.Height / 2;
            var s = UiTheme.Scale(this, 10);
            var half = s / 2;
            using var pen = new Pen(fg, 1.2f);
            switch (_kind)
            {
                case WindowCaptionButtonKind.Minimize:
                    g.DrawLine(pen, cx - half, cy, cx + half, cy);
                    break;
                case WindowCaptionButtonKind.Maximize:
                    g.DrawRectangle(pen, cx - half, cy - half, s, s);
                    break;
                case WindowCaptionButtonKind.Restore:
                {
                    var offset = UiTheme.Scale(this, 2);
                    var box = s - offset;
                    g.DrawRectangle(pen, cx - half, cy - half + offset, box, box);
                    g.DrawLine(pen, cx - half + offset, cy - half, cx - half + offset + box, cy - half);
                    g.DrawLine(pen, cx - half + offset + box, cy - half, cx - half + offset + box, cy - half + box);
                    break;
                }
                case WindowCaptionButtonKind.Close:
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawLine(pen, cx - half, cy - half, cx + half, cy + half);
                    g.DrawLine(pen, cx + half, cy - half, cx - half, cy + half);
                    break;
            }
        }
    }

}
