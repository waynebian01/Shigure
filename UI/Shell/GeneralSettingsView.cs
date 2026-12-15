using System.ComponentModel;
using System.Drawing;

namespace Core;

/// <summary>
/// Fluent 风格的「通用」设置页：与 MainForm 业务逻辑解耦，提供分段选择器、双态徽章、路径操作与搜索高亮定位。
/// </summary>
internal sealed class GeneralSettingsView : UserControl
{
    private const int SettingsContentWidth = 1080;
    private const int ActionHeight = UiTheme.ActionButtonHeight;
    private const int CompactButtonWidth = 132;
    private const string ModuleWebsiteUrl = "https://www.shigure.club";

    private readonly UiThemedPanel _scrollHost;
    private readonly FlowLayoutPanel _stack;
    private readonly ToolTip _toolTip = new();
    private readonly List<(TableLayoutPanel Row, Control Actions)> _settingRows = [];
    private readonly List<UiCardPanel> _settingCards = [];
    private readonly Dictionary<string, (UiCardPanel Card, Control Target)> _searchAnchors = new(StringComparer.OrdinalIgnoreCase);
    private bool _syncingLayout;

    // 版本与路径
    private readonly UiStatusPill _runtimeStatePill;
    private readonly UiStatusPill _editorStatePill;
    private readonly UiSegmentedControl _profileSegment;
    private readonly UiStatusPill _retailPathPill;
    private readonly Label _retailGamePathLabel;
    private readonly Button _retailOpenAddonsButton;
    private readonly UiStatusPill _foreverPathPill;
    private readonly Label _foreverGamePathLabel;
    private readonly Button _foreverOpenAddonsButton;

    // 输入与运行
    private readonly Button _toggleKeyButton;
    private readonly UiSegmentedControl _modeSegment;
    private readonly Label _modeDescriptionLabel;
    private readonly UiSegmentedControl _captureMethodSegment;

    // 性能
    private readonly UiSlider _scanIntervalSlider;
    private readonly UiSlider _logicIntervalSlider;

    // 配置同步
    private readonly Label _configSourceLabel;
    private readonly Button _updateConfigButton;

    // 模块
    private readonly UiStatusPill _moduleFilterPill;
    private readonly UiStatusPill _moduleCountPill;
    private readonly UiDropDown _moduleComboBox;
    private readonly UiDropDown _defaultClassComboBox;
    private readonly UiDropDown _defaultSpecComboBox;
    private readonly UiDropDown _defaultHeroTalentComboBox;
    private readonly UiDropDown _defaultPartyTypeComboBox;
    private readonly UiDropDown _defaultModuleComboBox;
    private readonly Button _setDefaultModuleButton;

    // 界面
    private readonly UiSegmentedControl _layoutSegment;
    private readonly UiSegmentedControl _closeBehaviorSegment;

    // 资源
    private readonly Label _spellIconPackageStatusLabel;
    private readonly Button _downloadSpellIconPackageButton;

    internal Button ToggleKeyButton => _toggleKeyButton;
    internal UiSlider ScanIntervalSlider => _scanIntervalSlider;
    internal UiSlider LogicIntervalSlider => _logicIntervalSlider;
    internal UiDropDown ModuleComboBox => _moduleComboBox;
    internal UiDropDown DefaultClassComboBox => _defaultClassComboBox;
    internal UiDropDown DefaultSpecComboBox => _defaultSpecComboBox;
    internal UiDropDown DefaultHeroTalentComboBox => _defaultHeroTalentComboBox;
    internal UiDropDown DefaultPartyTypeComboBox => _defaultPartyTypeComboBox;
    internal UiDropDown DefaultModuleComboBox => _defaultModuleComboBox;
    internal Button SetDefaultModuleButton => _setDefaultModuleButton;
    internal Button UpdateConfigButton => _updateConfigButton;
    internal Button DownloadSpellIconPackageButton => _downloadSpellIconPackageButton;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int SelectedSendModeIndex
    {
        get => _modeSegment.SelectedIndex;
        set
        {
            _modeSegment.SetSelectedIndexSilently(value);
            UpdateModeDescription(value);
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int SelectedCaptureMethodIndex
    {
        get => _captureMethodSegment.SelectedIndex;
        set => _captureMethodSegment.SetSelectedIndexSilently(value);
    }

    internal event Action<string?>? ProfileSelectionChanged;
    internal event Action<string>? SelectGamePathRequested;
    internal event Action<string>? OpenAddonFolderRequested;
    internal event Action? ToggleKeyCaptureRequested;
    internal event Action<int>? SendModeChanged;
    internal event Action<int>? CaptureMethodChanged;
    internal event Action? PerformanceIntervalChanged;
    internal event Action? UpdateConfigRequested;
    internal event Action? RefreshModulesRequested;
    internal event Action? DefaultFilterChanged;
    internal event Action? DefaultClassChanged;
    internal event Action? DefaultSpecChanged;
    internal event Action? SetDefaultModuleRequested;
    internal event Action? OpenModuleWebsiteRequested;
    internal event Action? OpenModuleDirectoryRequested;
    internal event Action<bool>? LayoutChanged;
    internal event Action<bool>? CloseBehaviorChanged;
    internal event Action? DownloadSpellIconPackageRequested;

    internal GeneralSettingsView(IReadOnlyList<GameProfile> distinctAddons)
    {
        Dock = DockStyle.Fill;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateUiFont(9F);

        _scrollHost = new UiThemedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            AutoScroll = true,
            Margin = Padding.Empty
        };
        _stack = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = new Padding(0, 2, 0, 28),
            Width = SettingsContentWidth
        };

        // 1. 游戏版本与编辑视图
        _runtimeStatePill = new UiStatusPill { AutoSize = true };
        _runtimeStatePill.UpdateState("运行：等待所选游戏程序", StatusPillTone.Neutral);
        _editorStatePill = new UiStatusPill { AutoSize = true };
        _editorStatePill.UpdateState("编辑：自动跟随", StatusPillTone.Info);

        var profileBadgeRow = CreateInlineWrapRow();
        profileBadgeRow.Controls.Add(_runtimeStatePill);
        profileBadgeRow.Controls.Add(_editorStatePill);
        _runtimeStatePill.Margin = new Padding(0, 4, 8, 2);
        _editorStatePill.Margin = new Padding(0, 4, 0, 2);

        var profileDescStack = CreateVerticalStack();
        profileDescStack.Controls.Add(CreateRowDescription("运行版本始终跟随前台已绑定的游戏进程；此处仅切换「配置 / 宏 / 模块」的编辑视图"));
        profileDescStack.Controls.Add(profileBadgeRow);

        var profileSegments = new List<UiSegmentedControl.SegmentItem>
        {
            new(string.Empty, "自动跟随", "编辑界面自动跟随当前识别的运行游戏")
        };
        foreach (var profile in distinctAddons)
        {
            var label = profile.AddonName.Equals("Fuyutsui", StringComparison.OrdinalIgnoreCase)
                ? "Retail"
                : profile.AddonName.Equals("Shingen", StringComparison.OrdinalIgnoreCase)
                    ? "Forever"
                    : profile.Version;
            profileSegments.Add(new UiSegmentedControl.SegmentItem(
                profile.AddonName,
                label,
                $"手动切换到 {profile.Version}（{profile.AddonName}）编辑界面"));
        }

        _profileSegment = new UiSegmentedControl();
        _profileSegment.SetItems(profileSegments, 0);
        SizeActionControl(_profileSegment, 260);
        _profileSegment.SelectedIndexChanged += (_, _) =>
        {
            var selected = _profileSegment.SelectedValue;
            ProfileSelectionChanged?.Invoke(string.IsNullOrEmpty(selected) ? null : selected);
        };
        var profileActions = CreateActionsHost();
        profileActions.Controls.Add(_profileSegment);

        var retailRow = BuildGamePathRow(
            "魔兽世界 · 正式服 (Retail)",
            "Retail",
            out _retailPathPill,
            out _retailGamePathLabel,
            out _retailOpenAddonsButton);
        var foreverRow = BuildGamePathRow(
            "魔兽世界 · 无限服 (Forever)",
            "Forever",
            out _foreverPathPill,
            out _foreverGamePathLabel,
            out _foreverOpenAddonsButton);

        var versionRow = CreateSettingRow("运行与编辑版本", profileDescStack, profileActions);
        var versionCard = AddSettingsGroup("游戏版本", first: true, versionRow, retailRow, foreverRow);
        RegisterAnchor("version", versionCard, versionRow);
        RegisterAnchor("retail-path", versionCard, retailRow);
        RegisterAnchor("forever-path", versionCard, foreverRow);

        // 2. 输入与运行
        _toggleKeyButton = UiTheme.CreateButton("XBUTTON2", UiTheme.ButtonKind.Secondary);
        _toggleKeyButton.Font = UiTheme.CreateMonoFont(9.5F, FontStyle.Bold);
        SizeActionControl(_toggleKeyButton, 188);
        _toggleKeyButton.Click += (_, _) => ToggleKeyCaptureRequested?.Invoke();
        _toolTip.SetToolTip(_toggleKeyButton, "点击后按下新的键盘键、鼠标侧键或手柄按键（Esc 取消）");
        var toggleActions = CreateActionsHost();
        toggleActions.Controls.Add(_toggleKeyButton);

        _modeSegment = new UiSegmentedControl();
        _modeSegment.SetItems(
        [
            new("switch", "开关", "按一次开启，再按一次关闭"),
            new("click", "单击", "每次触发仅执行一轮逻辑"),
            new("hold", "按住", "持续按住触发键时运行，松开停止")
        ], 0);
        SizeActionControl(_modeSegment, 256);
        _modeSegment.SelectedIndexChanged += (_, _) =>
        {
            UpdateModeDescription(_modeSegment.SelectedIndex);
            SendModeChanged?.Invoke(_modeSegment.SelectedIndex);
        };
        var modeActions = CreateActionsHost();
        modeActions.Controls.Add(_modeSegment);
        _modeDescriptionLabel = CreateRowDescription("开关：按一次开启，再按一次关闭");

        _captureMethodSegment = new UiSegmentedControl();
        _captureMethodSegment.SetItems(
        [
            new("wgc", "WGC 捕获", "支持窗口被其他程序遮挡（推荐）；最小化时暂停"),
            new("screen", "屏幕截图", "读取显示器实际画面，会受窗口遮挡影响")
        ], 0);
        SizeActionControl(_captureMethodSegment, 256);
        _captureMethodSegment.SelectedIndexChanged += (_, _) =>
            CaptureMethodChanged?.Invoke(_captureMethodSegment.SelectedIndex);
        var captureActions = CreateActionsHost();
        captureActions.Controls.Add(_captureMethodSegment);

        var toggleRow = CreateSettingRow("触发键", CreateRowDescription("点击后按下新按键录制；支持键盘、鼠标侧键及手柄，修改后自动重启运行循环"), toggleActions);
        var modeRow = CreateSettingRow("发送模式", _modeDescriptionLabel, modeActions);
        var captureRow = CreateSettingRow("画面捕获", CreateRowDescription("WGC 可在游戏窗口被遮挡时继续读取；原版截图读取屏幕实际像素"), captureActions);
        var inputCard = AddSettingsGroup("输入与运行", first: false, toggleRow, modeRow, captureRow);
        RegisterAnchor("toggle-key", inputCard, toggleRow);
        RegisterAnchor("send-mode", inputCard, modeRow);
        RegisterAnchor("capture-method", inputCard, captureRow);

        // 3. 性能
        _scanIntervalSlider = CreateIntervalSlider("画面扫描间隔（50–150 毫秒）");
        _logicIntervalSlider = CreateIntervalSlider("模块逻辑计算间隔（50–150 毫秒）");
        _scanIntervalSlider.ValueChanged += (_, _) => PerformanceIntervalChanged?.Invoke();
        _logicIntervalSlider.ValueChanged += (_, _) => PerformanceIntervalChanged?.Invoke();

        var scanRow = CreateSettingRow(
            "扫描频率",
            CreateRowDescription("两次读取游戏画面之间的间隔；数值越小更新越及时，CPU/GPU 占用越高"),
            CreateIntervalActions(_scanIntervalSlider));
        var logicRow = CreateSettingRow(
            "计算频率",
            CreateRowDescription("两次模块规则计算之间的间隔；计算复用最近一次扫描到的游戏状态"),
            CreateIntervalActions(_logicIntervalSlider));
        var perfCard = AddSettingsGroup("性能", first: false, scanRow, logicRow);
        RegisterAnchor("scan-interval", perfCard, scanRow);
        RegisterAnchor("logic-interval", perfCard, logicRow);

        // 4. 配置同步
        _configSourceLabel = CreateRowDescription("项目目录是唯一配置源；点击右侧按钮重新生成配置并按 SHA-256 同步到游戏");
        _toolTip.SetToolTip(_configSourceLabel, _configSourceLabel.Text);
        _updateConfigButton = UiTheme.CreateButton("更新配置", UiTheme.ButtonKind.Primary);
        SizeActionControl(_updateConfigButton, CompactButtonWidth + 16);
        _updateConfigButton.Click += (_, _) => UpdateConfigRequested?.Invoke();
        var configActions = CreateActionsHost();
        configActions.Controls.Add(_updateConfigButton);
        var syncRow = CreateSettingRow("生成并同步插件", _configSourceLabel, configActions);
        var syncCard = AddSettingsGroup("配置同步", first: false, syncRow);
        RegisterAnchor("config-sync", syncCard, syncRow);

        // 5. 模块
        _moduleFilterPill = new UiStatusPill { AutoSize = true };
        _moduleFilterPill.UpdateState("等待游戏状态", StatusPillTone.Neutral);
        _moduleCountPill = new UiStatusPill { AutoSize = true, ShowDot = false };
        _moduleCountPill.UpdateState("0 个可选", StatusPillTone.Neutral);
        _moduleFilterPill.Margin = new Padding(0, 4, 8, 2);
        _moduleCountPill.Margin = new Padding(0, 4, 0, 2);

        var moduleBadgeRow = CreateInlineWrapRow();
        moduleBadgeRow.Controls.Add(_moduleFilterPill);
        moduleBadgeRow.Controls.Add(_moduleCountPill);

        var moduleDesc = CreateVerticalStack();
        moduleDesc.Controls.Add(CreateRowDescription("按实时职业与专精自动匹配，或手动指定当前运行模块"));
        moduleDesc.Controls.Add(moduleBadgeRow);

        _moduleComboBox = new UiDropDown();
        UiTheme.StyleComboBox(_moduleComboBox);
        SizeActionControl(_moduleComboBox, 240, rightGap: 8);
        _toolTip.SetToolTip(_moduleComboBox, "列表会根据当前游戏状态筛选可用模块");

        var refreshModulesButton = UiTheme.CreateButton("刷新模块", UiTheme.ButtonKind.Secondary);
        SizeActionControl(refreshModulesButton, 108);
        refreshModulesButton.Click += (_, _) => RefreshModulesRequested?.Invoke();
        var moduleActions = CreateActionsHost();
        moduleActions.Controls.Add(_moduleComboBox);
        moduleActions.Controls.Add(refreshModulesButton);

        var defaultModuleBlock = BuildDefaultModuleBlock(
            out _defaultClassComboBox,
            out _defaultSpecComboBox,
            out _defaultHeroTalentComboBox,
            out _defaultPartyTypeComboBox,
            out _defaultModuleComboBox,
            out _setDefaultModuleButton);

        var moduleWebsiteLabel = CreateRowDescription(ModuleWebsiteUrl);
        moduleWebsiteLabel.ForeColor = UiTheme.Accent;
        moduleWebsiteLabel.Cursor = Cursors.Hand;
        moduleWebsiteLabel.Click += (_, _) => OpenModuleWebsiteRequested?.Invoke();
        _toolTip.SetToolTip(moduleWebsiteLabel, $"在默认浏览器中打开 {ModuleWebsiteUrl}");

        var moduleWebsiteButtonColor = Color.FromArgb(252, 238, 10);
        var openModuleWebsiteButton = UiTheme.CreateExternalLinkButton("获取模块", moduleWebsiteButtonColor, Color.Black);
        SizeActionControl(openModuleWebsiteButton, 136, rightGap: 8);
        openModuleWebsiteButton.FlatAppearance.BorderColor = moduleWebsiteButtonColor;
        openModuleWebsiteButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(255, 244, 64);
        openModuleWebsiteButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(220, 207, 8);
        openModuleWebsiteButton.Click += (_, _) => OpenModuleWebsiteRequested?.Invoke();

        var openModuleDirectoryButton = UiTheme.CreateButton("打开目录", UiTheme.ButtonKind.Secondary);
        SizeActionControl(openModuleDirectoryButton, 112);
        openModuleDirectoryButton.Click += (_, _) => OpenModuleDirectoryRequested?.Invoke();
        _toolTip.SetToolTip(openModuleDirectoryButton, "在资源管理器中打开本地模块目录");

        var getModuleActions = CreateActionsHost();
        getModuleActions.Controls.Add(openModuleWebsiteButton);
        getModuleActions.Controls.Add(openModuleDirectoryButton);

        var moduleSelectRow = CreateSettingRow("当前模块", moduleDesc, moduleActions);
        var getModuleRow = CreateSettingRow("获取与管理模块", moduleWebsiteLabel, getModuleActions);
        var moduleCard = AddSettingsGroup("模块", first: false, moduleSelectRow, defaultModuleBlock, getModuleRow);
        RegisterAnchor("module-select", moduleCard, moduleSelectRow);
        RegisterAnchor("default-module", moduleCard, defaultModuleBlock);
        RegisterAnchor("module-directory", moduleCard, getModuleRow);

        // 6. 界面
        _layoutSegment = new UiSegmentedControl();
        _layoutSegment.SetItems(
        [
            new("horizontal", "横向浮动条", "主浮动条呈横向排布"),
            new("vertical", "纵向浮动条", "主浮动条呈纵向排布")
        ], 0);
        SizeActionControl(_layoutSegment, 236);
        _layoutSegment.SelectedIndexChanged += (_, _) =>
            LayoutChanged?.Invoke(_layoutSegment.SelectedIndex == 1);
        var layoutActions = CreateActionsHost();
        layoutActions.Controls.Add(_layoutSegment);

        _closeBehaviorSegment = new UiSegmentedControl();
        _closeBehaviorSegment.SetItems(
        [
            new("tray", "最小化到托盘", "关闭主浮动条时保留托盘图标继续运行"),
            new("exit", "完全退出", $"关闭主浮动条时直接停止并退出 {AppInfo.AppName}")
        ], 0);
        SizeActionControl(_closeBehaviorSegment, 236);
        _closeBehaviorSegment.SelectedIndexChanged += (_, _) =>
            CloseBehaviorChanged?.Invoke(_closeBehaviorSegment.SelectedIndex == 1);
        var closeActions = CreateActionsHost();
        closeActions.Controls.Add(_closeBehaviorSegment);

        var layoutRow = CreateSettingRow("浮动条布局", CreateRowDescription("选择主界面置顶浮动条的排列方向；切换时会自动交换宽高"), layoutActions);
        var closeRow = CreateSettingRow("点击主条关闭按钮时", CreateRowDescription("最小化后可从系统托盘图标重新打开；完全退出会停止运行"), closeActions);
        var uiCard = AddSettingsGroup("界面", first: false, layoutRow, closeRow);
        RegisterAnchor("window-layout", uiCard, layoutRow);
        RegisterAnchor("close-behavior", uiCard, closeRow);

        // 7. 资源
        _spellIconPackageStatusLabel = CreateRowDescription("从 GitHub Release 下载或更新技能/物品图标数据包");
        _downloadSpellIconPackageButton = UiTheme.CreateButton("下载数据包", UiTheme.ButtonKind.Secondary);
        SizeActionControl(_downloadSpellIconPackageButton, CompactButtonWidth + 16);
        _downloadSpellIconPackageButton.Click += (_, _) => DownloadSpellIconPackageRequested?.Invoke();
        var resourceActions = CreateActionsHost();
        resourceActions.Controls.Add(_downloadSpellIconPackageButton);
        var resourceRow = CreateSettingRow("技能与物品图标数据包", _spellIconPackageStatusLabel, resourceActions);
        var resourceCard = AddSettingsGroup("资源", first: false, resourceRow);
        RegisterAnchor("icon-package", resourceCard, resourceRow);

        _scrollHost.Controls.Add(_stack);
        _scrollHost.Resize += (_, _) => SyncContentLayout();
        _scrollHost.HandleCreated += (_, _) => BeginInvoke(() =>
        {
            FitSegmentedControlsToDpi();
            SyncContentLayout();
        });
        _stack.SizeChanged += (_, _) => SyncContentLayout();
        Controls.Add(_scrollHost);
        FitSegmentedControlsToDpi();
        SyncContentLayout();
    }

    private void FitSegmentedControlsToDpi()
    {
        if (IsDisposed)
        {
            return;
        }

        var h = UiTheme.Scale(this, ActionHeight);
        void Fit(UiSegmentedControl seg, int minSegLogical)
        {
            var w = seg.ComputePreferredWidth(minSegLogical);
            if (seg.Width != w || seg.Height != h)
            {
                seg.Size = new Size(w, h);
            }
        }

        Fit(_profileSegment, 78);
        Fit(_modeSegment, 68);
        Fit(_captureMethodSegment, 92);
        Fit(_layoutSegment, 92);
        Fit(_closeBehaviorSegment, 96);
    }

    internal IReadOnlyList<SettingsSearchEntry> BuildSearchEntries(Action<string> activateKey)
    {
        return
        [
            new("运行与编辑版本", "通用设置", "版本 retail forever fuyutsui shingen 自动 手动 profile", () => activateKey("version")),
            new("正式服游戏路径", "通用设置", "retail wow.exe 路径 插件 目录", () => activateKey("retail-path")),
            new("无限服游戏路径", "通用设置", "forever wow.exe 路径 插件 目录", () => activateKey("forever-path")),
            new("触发键", "通用设置", "按键 hotkey toggle xbutton 鼠标 侧键 手柄", () => activateKey("toggle-key")),
            new("发送模式", "通用设置", "开关 单击 按住 switch click hold mode", () => activateKey("send-mode")),
            new("画面捕获", "通用设置", "wgc 截图 遮挡 capture screen", () => activateKey("capture-method")),
            new("扫描频率", "通用设置", "性能 间隔 scan interval ms 毫秒", () => activateKey("scan-interval")),
            new("计算频率", "通用设置", "性能 间隔 logic interval ms 毫秒", () => activateKey("logic-interval")),
            new("更新配置与同步插件", "通用设置", "sync config keymap lua 部署 同步", () => activateKey("config-sync")),
            new("当前模块选择", "通用设置", "module 自动匹配 刷新模块", () => activateKey("module-select")),
            new("默认模块设置", "通用设置", "default module 职业 专精 英雄天赋 队伍类型", () => activateKey("default-module")),
            new("获取与管理模块", "通用设置", "shigure 网站 打开模块目录", () => activateKey("module-directory")),
            new("浮动条布局", "通用设置", "横向 纵向 layout 界面", () => activateKey("window-layout")),
            new("关闭按钮行为", "通用设置", "最小化 托盘 退出 close tray exit", () => activateKey("close-behavior")),
            new("技能与物品图标数据包", "通用设置", "SpellIcons shgpack 下载 更新 图标 资源", () => activateKey("icon-package"))
        ];
    }

    internal void ScrollToAndHighlight(string key)
    {
        if (!_searchAnchors.TryGetValue(key, out var anchor) || IsDisposed)
        {
            return;
        }

        _scrollHost.ScrollControlIntoView(anchor.Card);
        anchor.Card.PulseHighlight();
    }

    internal void UpdateProfileContext(
        string runtimeBadgeText,
        StatusPillTone runtimeTone,
        string editorBadgeText,
        StatusPillTone editorTone,
        string? manualAddonName,
        bool switching)
    {
        _runtimeStatePill.UpdateState(runtimeBadgeText, runtimeTone);
        _editorStatePill.UpdateState(editorBadgeText, editorTone);
        _profileSegment.Enabled = !switching;
        _profileSegment.SetSelectedValueSilently(manualAddonName ?? string.Empty);
    }

    internal void UpdateGamePath(
        string version,
        string displayText,
        Color textColor,
        string badgeText,
        StatusPillTone badgeTone,
        bool canOpenAddons)
    {
        var isRetail = version.Equals("Retail", StringComparison.OrdinalIgnoreCase);
        var pill = isRetail ? _retailPathPill : _foreverPathPill;
        var label = isRetail ? _retailGamePathLabel : _foreverGamePathLabel;
        var openButton = isRetail ? _retailOpenAddonsButton : _foreverOpenAddonsButton;

        pill.UpdateState(badgeText, badgeTone);
        label.Text = displayText;
        label.ForeColor = textColor;
        _toolTip.SetToolTip(label, displayText);
        openButton.Enabled = canOpenAddons;
    }

    internal void SetToggleKeyVisual(string text, bool capturing, bool error = false)
    {
        _toggleKeyButton.Text = text;
        if (capturing)
        {
            _toggleKeyButton.BackColor = UiTheme.AccentSoft;
            _toggleKeyButton.ForeColor = UiTheme.Accent;
            _toggleKeyButton.FlatAppearance.BorderColor = UiTheme.Accent;
        }
        else if (error)
        {
            _toggleKeyButton.BackColor = UiTheme.DangerSoft;
            _toggleKeyButton.ForeColor = UiTheme.Danger;
            _toggleKeyButton.FlatAppearance.BorderColor = UiTheme.Danger;
        }
        else
        {
            _toggleKeyButton.BackColor = UiTheme.Field;
            _toggleKeyButton.ForeColor = UiTheme.Text;
            _toggleKeyButton.FlatAppearance.BorderColor = UiTheme.Border;
        }

        _toggleKeyButton.Invalidate();
    }

    internal void UpdateConfigSyncStatus(string text, Color? color = null)
    {
        _configSourceLabel.Text = text;
        _configSourceLabel.ForeColor = color ?? UiTheme.Muted;
        _toolTip.SetToolTip(_configSourceLabel, text);
    }

    internal void UpdateModuleStatus(string filterText, string countText, bool hasValidState, bool hasMismatchWarning)
    {
        _moduleFilterPill.UpdateState(filterText, hasValidState ? StatusPillTone.Accent : StatusPillTone.Neutral);
        _moduleCountPill.UpdateState(countText, hasMismatchWarning ? StatusPillTone.Warning : StatusPillTone.Neutral, showDot: false);
    }

    internal void UpdateLayoutSelection(bool isVertical)
        => _layoutSegment.SetSelectedIndexSilently(isVertical ? 1 : 0);

    internal void UpdateCloseBehaviorSelection(bool exitOnClose)
        => _closeBehaviorSegment.SetSelectedIndexSilently(exitOnClose ? 1 : 0);

    internal void UpdateSpellIconPackageStatus(string statusText, string? buttonText = null, bool? enabled = null, string? tooltip = null)
    {
        if (IsDisposed)
        {
            return;
        }

        _spellIconPackageStatusLabel.Text = statusText;
        _toolTip.SetToolTip(_spellIconPackageStatusLabel, tooltip ?? statusText);
        if (buttonText is not null)
        {
            _downloadSpellIconPackageButton.Text = buttonText;
        }

        if (enabled is { } isEnabled)
        {
            _downloadSpellIconPackageButton.Enabled = isEnabled;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    private void UpdateModeDescription(int index)
    {
        _modeDescriptionLabel.Text = index switch
        {
            1 => "单击：每次按下触发键仅执行一轮逻辑",
            2 => "按住：持续按住触发键期间运行，松开后立即停止",
            _ => "开关：按一次触发键开启循环，再按一次关闭"
        };
    }

    private Control BuildGamePathRow(
        string title,
        string version,
        out UiStatusPill statusPill,
        out Label pathLabel,
        out Button openAddonsButton)
    {
        statusPill = new UiStatusPill { AutoSize = true };
        statusPill.UpdateState("未选择", StatusPillTone.Neutral);
        statusPill.Margin = new Padding(8, 0, 0, 0);

        var titleLine = CreateInlineWrapRow();
        var titleLabel = CreateRowTitle(title);
        titleLabel.Margin = new Padding(0, 3, 0, 0);
        titleLine.Controls.Add(titleLabel);
        titleLine.Controls.Add(statusPill);

        pathLabel = new Label
        {
            Text = "未选择；请选择游戏程序以识别版本并部署插件",
            AutoSize = true,
            MaximumSize = new Size(560, 0),
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            Font = UiTheme.CreateMonoFont(8.5F),
            UseMnemonic = false,
            Margin = new Padding(0, 4, 0, 0)
        };

        var left = CreateVerticalStack();
        left.Controls.Add(titleLine);
        left.Controls.Add(pathLabel);

        var selectButton = UiTheme.CreateButton("选择程序", UiTheme.ButtonKind.Secondary);
        SizeActionControl(selectButton, 112, rightGap: 8);
        selectButton.Click += (_, _) => SelectGamePathRequested?.Invoke(version);

        openAddonsButton = UiTheme.CreateButton("插件目录", UiTheme.ButtonKind.Secondary);
        SizeActionControl(openAddonsButton, 98);
        openAddonsButton.Enabled = false;
        _toolTip.SetToolTip(openAddonsButton, "打开该游戏对应的 Interface\\AddOns 目录");
        openAddonsButton.Click += (_, _) => OpenAddonFolderRequested?.Invoke(version);

        var actions = CreateActionsHost();
        actions.Controls.Add(selectButton);
        actions.Controls.Add(openAddonsButton);

        return CreateCustomRow(left, actions);
    }

    private Control BuildDefaultModuleBlock(
        out UiDropDown classCombo,
        out UiDropDown specCombo,
        out UiDropDown heroCombo,
        out UiDropDown partyCombo,
        out UiDropDown moduleCombo,
        out Button setDefaultButton)
    {
        classCombo = CreateDefaultFilterComboBox("职业");
        specCombo = CreateDefaultFilterComboBox("专精");
        heroCombo = CreateDefaultFilterComboBox("英雄天赋");
        partyCombo = CreateDefaultFilterComboBox("队伍类型");
        var filters = new[] { classCombo, specCombo, heroCombo, partyCombo };
        for (var i = 0; i < filters.Length; i++)
        {
            filters[i].Margin = new Padding(i == 0 ? 0 : 8, 0, i == filters.Length - 1 ? 0 : 8, 0);
        }

        classCombo.SelectedIndexChanged += (_, _) => DefaultClassChanged?.Invoke();
        specCombo.SelectedIndexChanged += (_, _) => DefaultSpecChanged?.Invoke();
        heroCombo.SelectedIndexChanged += (_, _) => DefaultFilterChanged?.Invoke();
        partyCombo.SelectedIndexChanged += (_, _) => DefaultFilterChanged?.Invoke();

        moduleCombo = new UiDropDown();
        UiTheme.StyleComboBox(moduleCombo);
        SizeActionControl(moduleCombo, 280, rightGap: 10);
        moduleCombo.Anchor = AnchorStyles.Left;
        _toolTip.SetToolTip(moduleCombo, "列表按上方条件筛选；已保存的模块会标记为“当前默认”");

        setDefaultButton = UiTheme.CreateButton("设为默认", UiTheme.ButtonKind.Secondary);
        SizeActionControl(setDefaultButton, 116);
        setDefaultButton.Click += (_, _) => SetDefaultModuleRequested?.Invoke();

        var block = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 3,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Padding = new Padding(UiTheme.CardPadding, 14, UiTheme.CardPadding, 14),
            Margin = Padding.Empty
        };
        block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        block.RowStyles.Add(new RowStyle(SizeType.Absolute, ActionHeight + 14));
        block.RowStyles.Add(new RowStyle(SizeType.Absolute, ActionHeight + 8));

        var header = CreateVerticalStack();
        header.Margin = new Padding(0, 0, 0, 12);
        header.Controls.Add(CreateRowTitle("默认模块"));
        header.Controls.Add(CreateRowDescription("按职业、专精、英雄天赋与队伍类型预设自动匹配时优先选用的模块"));
        block.Controls.Add(header, 0, 0);

        var filterRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        for (var i = 0; i < 4; i++)
        {
            filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            filterRow.Controls.Add(filters[i], i, 0);
        }
        filterRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        block.Controls.Add(filterRow, 0, 1);

        var bottomRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottomRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bottomRow.Controls.Add(moduleCombo, 0, 0);
        setDefaultButton.Anchor = AnchorStyles.Right;
        bottomRow.Controls.Add(setDefaultButton, 1, 0);
        block.Controls.Add(bottomRow, 0, 2);

        return block;
    }

    private UiDropDown CreateDefaultFilterComboBox(string tip)
    {
        var combo = new UiDropDown
        {
            AutoSize = false,
            Dock = DockStyle.None,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Height = ActionHeight
        };
        UiTheme.StyleComboBox(combo);
        _toolTip.SetToolTip(combo, tip);
        return combo;
    }

    private UiSlider CreateIntervalSlider(string toolTip)
    {
        var slider = new UiSlider
        {
            Minimum = 50,
            Maximum = 150,
            Value = 100
        };
        SizeActionControl(slider, 236, rightGap: 10);
        _toolTip.SetToolTip(slider, toolTip);
        return slider;
    }

    private FlowLayoutPanel CreateIntervalActions(UiSlider slider)
    {
        var valuePill = new UiStatusPill
        {
            AutoSize = false,
            Size = new Size(76, 28),
            ShowDot = false,
            Font = UiTheme.CreateMonoFont(8.5F, FontStyle.Bold),
            Margin = new Padding(0, 4, 0, 0)
        };
        valuePill.UpdateState($"{slider.Value} ms", StatusPillTone.Neutral, showDot: false);
        slider.ValueChanged += (_, _) =>
            valuePill.UpdateState($"{slider.Value} ms", StatusPillTone.Accent, showDot: false);
        var actions = CreateActionsHost();
        actions.Controls.Add(slider);
        actions.Controls.Add(valuePill);
        return actions;
    }

    private void RegisterAnchor(string key, UiCardPanel card, Control row)
        => _searchAnchors[key] = (card, row);

    private UiCardPanel AddSettingsGroup(string title, bool first, params Control[] rows)
    {
        _stack.Controls.Add(new Label
        {
            Text = title,
            AutoSize = true,
            Font = UiTheme.CreateUiFont(10.5F, FontStyle.Bold),
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Margin = new Padding(2, first ? 2 : 18, 0, 8)
        });

        var card = new UiCardPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Width = SettingsContentWidth,
            MinimumSize = new Size(SettingsContentWidth, 0),
            MaximumSize = new Size(SettingsContentWidth, 0),
            Padding = Padding.Empty,
            Margin = new Padding(0, 0, 0, 6)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Clear();
        card.RowCount = 0;

        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0)
            {
                card.RowCount++;
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
                card.Controls.Add(new Panel
                {
                    Height = 1,
                    Dock = DockStyle.Fill,
                    BackColor = UiTheme.Divider,
                    Margin = new Padding(UiTheme.CardPadding, 0, UiTheme.CardPadding, 0),
                    Padding = Padding.Empty
                }, 0, card.RowCount - 1);
            }

            card.RowCount++;
            card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rows[i].Dock = DockStyle.Fill;
            rows[i].Margin = Padding.Empty;
            card.Controls.Add(rows[i], 0, card.RowCount - 1);
        }

        _stack.Controls.Add(card);
        _settingCards.Add(card);
        return card;
    }

    private TableLayoutPanel CreateSettingRow(string title, Control description, Control actions)
    {
        var text = CreateVerticalStack();
        text.Controls.Add(CreateRowTitle(title));
        text.Controls.Add(description);
        return CreateCustomRow(text, actions);
    }

    private TableLayoutPanel CreateCustomRow(Control leftContent, Control actions)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Padding = new Padding(UiTheme.CardPadding, 14, UiTheme.CardPadding, 14),
            Margin = Padding.Empty
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        leftContent.Dock = DockStyle.Fill;
        actions.Margin = new Padding(20, 0, 0, 0);
        actions.Anchor = AnchorStyles.None;
        row.Controls.Add(leftContent, 0, 0);
        row.Controls.Add(actions, 1, 0);
        _settingRows.Add((row, actions));
        return row;
    }

    private static Label CreateRowTitle(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = UiTheme.Text,
        BackColor = Color.Transparent,
        Font = UiTheme.CreateUiFont(9.5F, FontStyle.Bold),
        Margin = new Padding(0, 0, 0, 3)
    };

    private static Label CreateRowDescription(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(560, 0),
        ForeColor = UiTheme.Muted,
        BackColor = Color.Transparent,
        Font = UiTheme.CreateUiFont(8.75F),
        Margin = Padding.Empty
    };

    private static FlowLayoutPanel CreateVerticalStack() => new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        BackColor = Color.Transparent,
        Margin = Padding.Empty,
        Padding = Padding.Empty
    };

    private static FlowLayoutPanel CreateInlineWrapRow() => new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlowDirection = FlowDirection.LeftToRight,
        WrapContents = true,
        BackColor = Color.Transparent,
        Margin = Padding.Empty,
        Padding = Padding.Empty
    };

    private static FlowLayoutPanel CreateActionsHost() => new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlowDirection = FlowDirection.LeftToRight,
        WrapContents = false,
        BackColor = Color.Transparent,
        Margin = Padding.Empty,
        Padding = Padding.Empty
    };

    private static void SizeActionControl(Control control, int width, int rightGap = 0)
    {
        control.AutoSize = false;
        control.Dock = DockStyle.None;
        control.Size = new Size(width, ActionHeight);
        control.Margin = new Padding(0, 0, rightGap, 0);
    }

    private void SyncContentLayout()
    {
        if (_syncingLayout || _scrollHost.IsDisposed)
        {
            return;
        }

        _syncingLayout = true;
        _scrollHost.SuspendLayout();
        _stack.SuspendLayout();
        foreach (var card in _settingCards)
        {
            card.SuspendLayout();
        }

        try
        {
            var viewWidth = Math.Max(1, _scrollHost.ClientSize.Width);
            var contentWidth = Math.Min(SettingsContentWidth, viewWidth);
            var narrow = contentWidth < 860;
            foreach (var (row, actions) in _settingRows)
            {
                var desiredColumns = narrow ? 1 : 2;
                if (row.ColumnCount == desiredColumns)
                {
                    continue;
                }

                row.SuspendLayout();
                row.ColumnCount = desiredColumns;
                row.RowCount = narrow ? 2 : 1;
                row.ColumnStyles.Clear();
                row.RowStyles.Clear();
                if (narrow)
                {
                    row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                    row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    row.SetCellPosition(actions, new TableLayoutPanelCellPosition(0, 1));
                    actions.Margin = new Padding(0, 10, 0, 0);
                    actions.Anchor = AnchorStyles.Left;
                }
                else
                {
                    row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                    row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                    row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    row.SetCellPosition(actions, new TableLayoutPanelCellPosition(1, 0));
                    actions.Margin = new Padding(20, 0, 0, 0);
                    actions.Anchor = AnchorStyles.None;
                }

                row.ResumeLayout(true);
            }

            foreach (var card in _settingCards)
            {
                if (card.MinimumSize.Width != contentWidth || card.MaximumSize.Width != contentWidth)
                {
                    card.MaximumSize = Size.Empty;
                    card.MinimumSize = new Size(contentWidth, 0);
                    card.MaximumSize = new Size(contentWidth, 0);
                }

                if (card.Width != contentWidth)
                {
                    card.Width = contentWidth;
                }
            }

            if (_stack.Width != contentWidth)
            {
                _stack.Width = contentWidth;
            }

            var left = Math.Max(0, (viewWidth - contentWidth) / 2);
            if (_stack.Left != left || _stack.Top != 0)
            {
                _stack.Location = new Point(left, 0);
            }

            if (_scrollHost.AutoScrollMinSize != Size.Empty)
            {
                _scrollHost.AutoScrollMinSize = Size.Empty;
            }
        }
        finally
        {
            try
            {
                foreach (var card in _settingCards)
                {
                    card.ResumeLayout(true);
                }

                _stack.ResumeLayout(true);
                _scrollHost.ResumeLayout(true);
            }
            finally
            {
                _syncingLayout = false;
            }
        }
    }
}
