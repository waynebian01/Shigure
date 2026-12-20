using System.Drawing;



namespace Core;



public sealed partial class MainForm : Form, IMessageFilter

{

    private enum MainWindowLayout
    {
        Horizontal,
        Vertical
    }

    private enum CloseButtonBehavior
    {
        MinimizeToTray,
        Exit
    }

    private const int RoundedCornerResizeDebounceMs = 80;
    private const int WowProcessMonitorIntervalMs = 10_000;
    private const int GamepadCaptureIntervalMs = 50;
    private const int DefaultMainBarLongEdge = 476;
    private const int DefaultMainBarShortEdge = 64;
    private const int MinimumMainBarLongEdge = 350;
    private const int MinimumMainBarShortEdge = 56;
    private const int MainBarSizeVersion = 1;
    private const int TopBarButtonGap = 12;
    /// <summary>图标按下后移动超过该像素才视为拖拽窗口，否则视为点击折叠/展开。</summary>
    private const int HeaderIconDragThresholdPx = 4;
    /// <summary>圆形程序图标相对容器略偏左，向右微调以利水平居中（展开/折叠共用）。</summary>
    private const int HeaderIconNudgeX = 2;
    private const string HeaderIconResourcePath = "Assets.arasaka-icon-transparent.png";
    private const string ForeverWordmarkResourcePath = "Assets.GameLogos.forever-wordmark.png";
    private const string MidnightWordmarkResourcePath = "Assets.GameLogos.midnight-wordmark.png";
    private const string ModuleWebsiteUrl = "https://www.shigure.club";
    private static readonly Color DefaultHeaderIconColor = Color.White;
    private static readonly IReadOnlyDictionary<int, Color> ClassIconColors = new Dictionary<int, Color>
    {
        [1] = ColorTranslator.FromHtml("#C79C6E"),
        [2] = ColorTranslator.FromHtml("#F58CBA"),
        [3] = ColorTranslator.FromHtml("#ABD473"),
        [4] = ColorTranslator.FromHtml("#FFF569"),
        [5] = ColorTranslator.FromHtml("#FFFFFF"),
        [6] = ColorTranslator.FromHtml("#C41F3B"),
        [7] = ColorTranslator.FromHtml("#0070DE"),
        [8] = ColorTranslator.FromHtml("#69CCF0"),
        [9] = ColorTranslator.FromHtml("#9482C9"),
        [10] = ColorTranslator.FromHtml("#00FF96"),
        [11] = ColorTranslator.FromHtml("#FF7D0A"),
        [12] = ColorTranslator.FromHtml("#A330C9"),
        [13] = ColorTranslator.FromHtml("#33937F")
    };

    private GeneralSettingsView _generalSettings = null!;
    private readonly ToolTip _settingsToolTip = new();
    private NotifyIcon _trayIcon = null!;
    private ContextMenuStrip _trayMenu = null!;
    private ToolStripMenuItem _trayToggleMenuItem = null!;
    private ToolStripMenuItem _trayModuleMenuItem = null!;
    private Icon? _trayDefaultIcon;
    private Icon? _trayEnabledIcon;
    private bool? _trayIconShowsEnabled;
    private string _toggleKeyName = "XBUTTON2";
    private string? _selectedModuleId;
    private bool _isCapturingToggleKey;
    private bool _suppressModuleSelectionChanged;
    private readonly record struct ModuleSelectorSignature(
        string Version,
        long Generation,
        bool HasValidState,
        int? ClassId,
        int? SpecId,
        int? PartyType,
        int? HeroTalent,
        string? SelectedModuleId);

    private ModuleSelectorSignature? _lastModuleSelectorSignature;
    private bool _usesDwmRoundedCorners = true;

    private readonly List<TopBarIconButton> _enableButtons = [];
    private readonly List<PictureBox> _headerIcons = [];
    private readonly List<Label> _titleLabels = [];
    private PictureBox? _foreverWordmark;
    private Bitmap? _foreverWordmarkImage;
    private Bitmap? _midnightWordmarkImage;
    private readonly List<Label> _runtimeStatusLabels = [];
    private Control _horizontalTopBar = null!;
    private Control _verticalTopBar = null!;
    private FlowLayoutPanel _horizontalButtons = null!;
    private FlowLayoutPanel _verticalButtons = null!;
    private MainWindowLayout _mainWindowLayout = MainWindowLayout.Horizontal;
    private CloseButtonBehavior _closeButtonBehavior = CloseButtonBehavior.MinimizeToTray;
    private Bitmap? _headerIconMask;
    private Color? _currentHeaderIconColor;
    private bool _mainBarCollapsed;
    private WindowBounds? _expandedMainWindowBounds;
    private Point? _headerIconPointerScreen;
    private bool _headerIconDragging;

    private readonly StatusForm _statusForm;
    private readonly string _baseDirectory;
    private ModuleStore _moduleStore => Workspace(_activeProfile.Current).Modules;
    private readonly ITriggerKeyState _triggerKeyState;
    private readonly WowProcessLocator _processLocator;
    private readonly GameProfiles _profiles;
    private readonly GameExecutableBindings _executableBindings;
    private readonly IReadOnlyDictionary<string, GameWorkspace> _workspaces;
    private readonly ActiveGameProfile _activeProfile;
    private GameProfile _editorProfile;
    private readonly RuntimeSessionCoordinator _runtimeSession;
    private readonly ModuleEditorControl _moduleEditor;
    private readonly ClassConfigEditorControl _classConfigEditor;
    private readonly ClassMacrosEditorControl _classMacrosEditor;
    private readonly AppOptions _initialOptions;
    private readonly UiCacheState _uiCache;
    private readonly System.Windows.Forms.Timer _roundedCornerResizeTimer;
    private readonly System.Windows.Forms.Timer _wowProcessMonitorTimer;
    private readonly System.Windows.Forms.Timer _gamepadCaptureTimer;
    private RenderSnapshot? _lastSnapshot;
    private readonly SerialTaskQueue _configUpdates = new();
    private readonly LatestValueDispatcher<(long Session, RenderSnapshot Snapshot)> _snapshots;
    private readonly RuntimeLogTracker _snapshotLogs = new();
    private readonly SemaphoreSlim _moduleImportGate = new(1, 1);
    private readonly SpellIconPackageDownloadService _spellIconPackageDownloadService = new();
    private Task _spellIconPackageDownloadTask = Task.CompletedTask;
    private CancellationTokenSource? _spellIconPackageDownloadCts;
    private long _runtimeRequestVersion;
    private bool _exitRequested;
    private bool _shutdownStarted;
    private bool _shutdownCompleted;
    private LocatedGameWindow? _lastFrontmostGame;
    private bool _switchingProfile;
    privYonagunit _editorSaveInProgress;
    privYonaguniring? _manualVersion;
    privYonaguniol _borderlessCaptureAccessRequested;

    private sealed record ProjectConfigUpdateResult(
        GameProfile Profile,
        YONAGUNIConfigConverter.UpdateResult Config,
        YONAGUNIKeymapConverter.UpdateResult? Keymap,
        YONAGUNIAddonSyncResult AddonSync);

    private sealed record ClassModuleSaveResult(
        int SavedCount,
        IReadOnlyList<string> Warnings,
        IReadOnlyList<string> Errors);

    internal MainForm(
        AppOptions initialOptions,
        string baseDirectory,
        IReadOnlyDictionary<string, GameWorkspace> workspaces,
        ITriggerKeyState triggerKeyState,
        WowProcessLocator processLocator,
        GameProfiles profiles,
        ActiveGameProfile activeProfile,
        GameExecutableBindings executableBindings,
        UiCacheState uiCache,
        RuntimeSessionCoordinator runtimeSession)
    {
        _initialOptions = initialOptions;
        _baseDirectory = baseDirectory;
        _workspaces = workspaces;
        _triggerKeyState = triggerKeyState;
        _processLocator = processLocator;
        _profiles = profiles;
        _executableBindings = executableBindings;
        _activeProfile = activeProfile;
        _runtimeSession = runtimeSession;
        _snapshots = new(PostToUi, value =>
        {
            if (_runtimeSession.CurrentSessionId == value.Session) ApplySnapshot(value.Snapshot);
        });
        _uiCache = uiCache;
        _manualVersion = _profiles.FindByVersion(_uiCache.SelectedVersion ?? _uiCache.SelectedAddonName)?.Version;
        _editorProfile = _profiles.FindByVersion(_manualVersion) ?? _activeProfile.Current;
        _statusForm = new StatusForm(() => _activeProfile.Current);
        _statusForm.VisibleChanged += (_, _) => _runtimeSession.SetVolumeObservation(_statusForm.ObservesVolume);
        _statusForm.ObservationChanged += (_, _) => _runtimeSession.SetVolumeObservation(_statusForm.ObservesVolume);
        _roundedCornerResizeTimer = new System.Windows.Forms.Timer
        {
            Interval = RoundedCornerResizeDebounceMs
        };
        _roundedCornerResizeTimer.Tick += (_, _) =>
        {
            _roundedCornerResizeTimer.Stop();
            if (IsHandleCreated && !_usesDwmRoundedCorners)
            {
                UiTheme.ApplyFallbackRoundedCorners(this);
            }
        };
        _lastFrontmostGame = _processLocator.FindFrontmostGame();
        _wowProcessMonitorTimer = new System.Windows.Forms.Timer
        {
            Interval = WowProcessMonitorIntervalMs
        };
        _wowProcessMonitorTimer.Tick += HandleWowProcessMonitorTick;
        _gamepadCaptureTimer = new System.Windows.Forms.Timer
        {
            Interval = GamepadCaptureIntervalMs
        };
        _gamepadCaptureTimer.Tick += HandleGamepadCaptureTick;
        Application.AddMessageFilter(this);
        InitializeComponent();
        TryApplyApplicationIcon();
        InitializeTrayIcon();
        _generalSettings = BuildSettingsPanel();
        _statusForm.AttachSettingsPanel(_generalSettings);
        _statusForm.RegisterAdditionalSearchEntries(_generalSettings.BuildSearchEntries(key =>
        {
            _statusForm.NavigateToPage(SettingsPage.General);
            _generalSettings.ScrollToAndHighlight(key);
        }));
        _statusForm.RuntimeBadgeClicked += () =>
        {
            if (_executableBindings.ConflictError is not null || _lastFrontmostGame is null)
            {
                _statusForm.NavigateToPage(SettingsPage.General);
                _generalSettings.ScrollToAndHighlight("version");
            }
            else
            {
                _statusForm.NavigateToPage(SettingsPage.Status);
            }
        };
        _statusForm.EditorBadgeClicked += () =>
        {
            _statusForm.NavigateToPage(SettingsPage.General);
            _generalSettings.ScrollToAndHighlight("version");
        };
        _moduleEditor = new ModuleEditorControl(
            Workspace(_editorProfile).Modules,
            RestartRuntimeFromEditorAsync,
            module => Workspace(_editorProfile).Dependencies.Capture(module),
            ReloadModulesWithDependenciesAsync,
            () => _editorProfile);
        _moduleEditor.ToastRequested += (message, kind) => _statusForm.ShowToast(message, kind);
        _statusForm.AttachModuleEditor(_moduleEditor);
        _classConfigEditor = new ClassConfigEditorControl(
            () => _editorProfile.ClassDirectory,
            UpdateClassConfigAfterSaveAsync,
            () => _editorProfile.Version);
        _classConfigEditor.ToastRequested += (message, kind) => _statusForm.ShowToast(message, kind);
        _statusForm.AttachConfigEditor(_classConfigEditor);
        _classMacrosEditor = new ClassMacrosEditorControl(
            () => _editorProfile.ClassMacrosPath,
            UpdateClassConfigAfterSaveAsync,
            () => _editorProfile.Version,
            embeddedInConfig: true);
        _classMacrosEditor.ToastRequested += (message, kind) => _statusForm.ShowToast(message, kind);
        _classConfigEditor.AttachMacrosEditor(_classMacrosEditor);
        void SyncConfigPageDirty()
            => _statusForm.SetPageDirty(
                SettingsPage.Config,
                _classConfigEditor.HasUnsavedChanges || _classMacrosEditor.HasUnsavedChanges);
        _classConfigEditor.DirtyStateChanged += dirty =>
        {
            SyncConfigPageDirty();
            if (!dirty) ScheduleDeferredImport(_editorProfile);
        };
        _classMacrosEditor.DirtyStateChanged += dirty =>
        {
            SyncConfigPageDirty();
            if (!dirty) ScheduleDeferredImport(_editorProfile);
        };
        _statusForm.RegisterAdditionalSearchEntries(
        [
            new SettingsSearchEntry("宏 · 动态宏", "配置", "宏 动态宏 classmacros dynamicSpells macro", () =>
            {
                _statusForm.NavigateToPage(SettingsPage.Config);
                _classConfigEditor.SelectTreeNode("macro:0");
            }),
            new SettingsSearchEntry("宏 · 静态宏", "配置", "宏 静态宏 classmacros staticSpells macro", () =>
            {
                _statusForm.NavigateToPage(SettingsPage.Config);
                _classConfigEditor.SelectTreeNode("macro:1");
            }),
            new SettingsSearchEntry("宏 · 特殊宏", "配置", "宏 特殊宏 classmacros specialSpells macro", () =>
            {
                _statusForm.NavigateToPage(SettingsPage.Config);
                _classConfigEditor.SelectTreeNode("macro:2");
            }),
            new SettingsSearchEntry("技能冷却", "配置", "冷却 技能冷却 spells cooldown", () =>
            {
                _statusForm.NavigateToPage(SettingsPage.Config);
                _classConfigEditor.SelectTreeNode("page:2");
            }),
            new SettingsSearchEntry("物品冷却", "配置", "冷却 物品冷却 items cooldown", () =>
            {
                _statusForm.NavigateToPage(SettingsPage.Config);
                _classConfigEditor.SelectTreeNode("page:3");
            }),
            new SettingsSearchEntry("技能列队", "配置", "列队 技能列队 current queue", () =>
            {
                _statusForm.NavigateToPage(SettingsPage.Config);
                _classConfigEditor.SelectTreeNode("page:7");
            })
        ]);
        _statusForm.FormClosing += (_, _) =>
        {
            CancelToggleKeyCapture();
            SaveUiCache();
        };
        _statusForm.SidebarLayoutChanged += (_, _) => SaveUiCache();
        ApplyCachedWindowState();
        ApplyInitialOptions();
        WireSettingEvents();
        _runtimeSession.SnapshotUpdated += HandleSnapshotUpdated;
        _runtimeSession.RuntimeFailed += HandleRuntimeFailed;
        _runtimeSession.RuntimeStopped += HandleRuntimeStopped;
        SetRuntimeControls(running: false);
        AppendLog("界面已就绪");
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiTheme.ApplyDarkTitleBar(this);
        UiTheme.ApplyTranslucentBackground(this);
        _usesDwmRoundedCorners = UiTheme.ApplyRoundedCorners(this);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_executableBindings.ConflictError is { } conflict)
        {
            AppendLog(conflict);
            UiContentDialog.Show(this, conflict, "游戏程序路径冲突", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        if (ReadCaptureMethod() == CaptureMethod.WindowsGraphicsCapture)
        {
            await EnsureBorderlessCaptureAccessAsync();
        }

        var runtimeDataGenerated = await GenerateRuntimeDataAtStartupIfMissingAsync(_activeProfile.Current);
        var dependenciesUpdated = await ImportModuleDependenciesAsync(
            _activeProfile.Current, reloadStore: true, showFeedback: true);
        if (!dependenciesUpdated && !runtimeDataGenerated)
        {
            await SynchronizeAddonAtStartupAsync();
        }
        await StartRuntimeAsync();
        if (!_shutdownStarted)
        {
            _wowProcessMonitorTimer.Start();
            HandleWowProcessMonitorTick(this, EventArgs.Empty);
        }
    }



    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_shutdownCompleted
            && !_exitRequested
            && e.CloseReason == CloseReason.UserClosing
            && _closeButtonBehavior == CloseButtonBehavior.MinimizeToTray)
        {
            e.Cancel = true;
            MinimizeToTray();
            base.OnFormClosing(e);
            return;
        }

        if (!_shutdownCompleted)
        {
            e.Cancel = true;
            if (!_shutdownStarted)
            {
                _shutdownStarted = true;
                SaveUiCache();
                _roundedCornerResizeTimer.Stop();
                _wowProcessMonitorTimer.Stop();
                _spellIconPackageDownloadCts?.Cancel();
                Application.RemoveMessageFilter(this);
                _ = CompleteShutdownAsync();
            }

            base.OnFormClosing(e);
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _trayMenu.Dispose();
        _trayDefaultIcon?.Dispose();
        _trayEnabledIcon?.Dispose();
        _gamepadCaptureTimer.Dispose();
        _roundedCornerResizeTimer.Dispose();
        _wowProcessMonitorTimer.Dispose();
        _settingsToolTip.Dispose();
        foreach (var headerIcon in _headerIcons)
        {
            var image = headerIcon.Image;
            headerIcon.Image = null;
            image?.Dispose();
        }
        _headerIconMask?.Dispose();
        _headerIconMask = null;
        _moduleImportGate.Dispose();
        if (_foreverWordmark is not null)
        {
            _foreverWordmark.Image = null;
        }

        _foreverWordmarkImage?.Dispose();
        _midnightWordmarkImage?.Dispose();
        base.OnFormClosed(e);
    }



    private async Task CompleteShutdownAsync()
    {
        _runtimeSession.SnapshotUpdated -= HandleSnapshotUpdated;
        _runtimeSession.RuntimeFailed -= HandleRuntimeFailed;
        _runtimeSession.RuntimeStopped -= HandleRuntimeStopped;

        try
        {
            var runtimeShutdown = _runtimeSession.DisposeAsync().AsTask();
            await Task.WhenAll(
                runtimeShutdown,
                GetPendingConfigUpdateTask(),
                _spellIconPackageDownloadTask);
        }
        catch (Exception ex)
        {
            AppendLog($"停止运行失败: {ex.Message}");
        }
        finally
        {
            _statusForm.Dispose();
            SpellIconCatalog.Shutdown();
            _spellIconPackageDownloadCts?.Dispose();
            _spellIconPackageDownloadService.Dispose();
            _shutdownCompleted = true;
            if (!IsDisposed)
            {
                Close();
            }
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated && !_usesDwmRoundedCorners)
        {
            ScheduleFallbackRoundedCornerUpdate();
        }
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        if (IsHandleCreated && !_usesDwmRoundedCorners)
        {
            _roundedCornerResizeTimer.Stop();
            UiTheme.ApplyFallbackRoundedCorners(this);
        }
    }

    private void ScheduleFallbackRoundedCornerUpdate()
    {
        _roundedCornerResizeTimer.Stop();
        _roundedCornerResizeTimer.Start();
    }

    protected override void WndProc(ref Message m)
    {
        // 主条矮客户区不能套 Form.Padding 热区（会裁切标题/按钮）；仅保留轻量边缘命中。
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

    private void InitializeComponent()
    {
        SuspendLayout();

        Text = AppInfo.AppName;

        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        // 浮动条高度仅 ~64：禁止 Form.Padding 缩放热区，否则标题/按钮会被上下 Padding 裁切。
        Padding = Padding.Empty;
        ClientSize = new Size(DefaultMainBarLongEdge, DefaultMainBarShortEdge);
        MinimumSize = new Size(MinimumMainBarLongEdge, MinimumMainBarShortEdge);
        BackColor = Color.FromArgb(18, 21, 26);
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateUiFont(9F);

        var root = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Padding = new Padding(12),
            Margin = new Padding(0)
        };
        Controls.Add(root);

        root.Controls.Add(BuildTopBars());

        ResumeLayout(false);
    }

    private Control BuildTopBars()
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };

        _horizontalTopBar = BuildHorizontalTopBar();
        _verticalTopBar = BuildVerticalTopBar();
        _verticalTopBar.Visible = false;
        host.Controls.Add(_horizontalTopBar);
        host.Controls.Add(_verticalTopBar);

        _currentHeaderIconColor = null;
        UpdateHeaderIconColor(null);
        UpdateForeverWordmark();
        return host;
    }

    private Control BuildHorizontalTopBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var brand = new FlowLayoutPanel
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 12, 0),
            Padding = new Padding(0)
        };

        var headerIcon = CreateHeaderIcon();
        var titleLabel = new Label
        {
            Text = AppInfo.AppName,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Font = new Font(Font.FontFamily, 13F, FontStyle.Bold),
            ForeColor = UiTheme.Text,
            Margin = new Padding(8, 0, 0, 0)
        };
        var runtimeStatusLabel = new Label
        {
            Text = string.Empty,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiTheme.Muted
        };

        brand.Controls.Add(headerIcon);
        brand.Controls.Add(titleLabel);
        _foreverWordmark = CreateForeverWordmark();
        brand.Controls.Add(_foreverWordmark);
        _horizontalButtons = BuildTopBarButtons(vertical: false);

        RegisterTopBarPresentation(headerIcon, titleLabel, runtimeStatusLabel);
        EnableDrag(bar);
        EnableDrag(brand);
        EnableHeaderIconCollapseToggle(headerIcon);
        EnableDrag(titleLabel);
        EnableDrag(_foreverWordmark);
        EnableDrag(runtimeStatusLabel);

        bar.Controls.Add(brand, 0, 0);
        bar.Controls.Add(runtimeStatusLabel, 1, 0);
        bar.Controls.Add(_horizontalButtons, 2, 0);
        return bar;
    }

    private Control BuildVerticalTopBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var brand = new FlowLayoutPanel
        {
            AutoSize = true,
            Anchor = AnchorStyles.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };

        var headerIcon = CreateHeaderIcon();
        headerIcon.Anchor = AnchorStyles.Top;
        var titleFont = new Font(Font.FontFamily, 13F, FontStyle.Bold);
        // 旋转后由 GDI+ 绘制文字，保留 GDI 的默认字形外延并额外留出少量边距，
        // 避免末尾字符因两套文字测量方式的差异被裁掉。
        var titleSize = TextRenderer.MeasureText(AppInfo.AppName, titleFont);
        var titleLabel = new RotatableLabel
        {
            Text = AppInfo.AppName,
            AutoSize = false,
            Size = new Size(titleSize.Width + 4, 32),
            Anchor = AnchorStyles.Top,
            Font = titleFont,
            ForeColor = UiTheme.Text,
            Margin = new Padding(0, 8, 0, 0)
        };
        titleLabel.Rotated = true;
        var runtimeStatusLabel = new RotatableLabel
        {
            Text = string.Empty,
            AutoSize = false,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Muted
        };
        runtimeStatusLabel.Rotated = true;

        brand.Controls.Add(headerIcon);
        brand.Controls.Add(titleLabel);
        _verticalButtons = BuildTopBarButtons(vertical: true);

        RegisterTopBarPresentation(headerIcon, titleLabel, runtimeStatusLabel);
        EnableDrag(bar);
        EnableDrag(brand);
        EnableHeaderIconCollapseToggle(headerIcon);
        EnableDrag(titleLabel);
        EnableDrag(runtimeStatusLabel);

        bar.Controls.Add(brand, 0, 0);
        bar.Controls.Add(runtimeStatusLabel, 0, 1);
        bar.Controls.Add(_verticalButtons, 0, 2);
        return bar;
    }

    private FlowLayoutPanel BuildTopBarButtons(bool vertical)
    {
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Anchor = vertical ? AnchorStyles.Bottom : AnchorStyles.Right,
            FlowDirection = vertical ? FlowDirection.TopDown : FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };

        var enableButton = CreateTopBarIconButton("play-fill", UiTheme.Field, UiTheme.Text, vertical);
        enableButton.Click += (_, _) => ToggleEnabled();
        _settingsToolTip.SetToolTip(enableButton, "开启");
        var settingsButton = CreateTopBarIconButton("gear-wide-connected", UiTheme.Field, UiTheme.Text, vertical);
        settingsButton.Click += (_, _) => ShowSettingsView();
        _settingsToolTip.SetToolTip(settingsButton, "设置");
        var closeButton = CreateTopBarButton(vertical ? "X" : "✕", UiTheme.Field, UiTheme.Muted, vertical);
        closeButton.FlatAppearance.MouseOverBackColor = UiTheme.CloseHover;
        closeButton.FlatAppearance.MouseDownBackColor = UiTheme.ClosePressed;
        closeButton.Click += (_, _) => Close();
        _settingsToolTip.SetToolTip(closeButton, "关闭");

        _enableButtons.Add(enableButton);
        buttons.Controls.AddRange([enableButton, settingsButton, closeButton]);
        return buttons;
    }

    private void RegisterTopBarPresentation(PictureBox icon, Label title, Label status)
    {
        _headerIcons.Add(icon);
        _titleLabels.Add(title);
        _runtimeStatusLabels.Add(status);
    }

    private PictureBox CreateForeverWordmark()
    {
        var box = new PictureBox
        {
            Size = new Size(116, 28),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent,
            Margin = new Padding(12, 14, 0, 0),
            Anchor = AnchorStyles.Left,
            Visible = false,
            AccessibleName = "Midnight"
        };
        _foreverWordmarkImage = LoadEmbeddedBitmap(ForeverWordmarkResourcePath);
        _midnightWordmarkImage = LoadEmbeddedBitmap(MidnightWordmarkResourcePath);
        return box;
    }

    private bool IsForeverEditor()
        => _editorProfile.IsForever;

    private void UpdateForeverWordmark()
    {
        if (_foreverWordmark is null)
        {
            return;
        }

        var forever = IsForeverEditor();
        _foreverWordmark.Image = forever ? _foreverWordmarkImage : _midnightWordmarkImage;
        _foreverWordmark.Size = forever ? new Size(116, 28) : new Size(126, 20);
        _foreverWordmark.Margin = forever ? new Padding(12, 14, 0, 0) : new Padding(12, 6, 0, 0);
        _foreverWordmark.AccessibleName = forever ? "Forever" : "Midnight";
        _settingsToolTip.SetToolTip(_foreverWordmark, forever ? "无限服" : "正式服");
        _foreverWordmark.Visible = !_mainBarCollapsed;
    }

    private static Bitmap? LoadEmbeddedBitmap(string resourcePath)
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream($"{typeof(MainForm).Namespace}.{resourcePath}");
        if (stream is null)
        {
            return null;
        }

        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    private static PictureBox CreateHeaderIcon()
    {
        var box = new PictureBox
        {
            Size = new Size(32, 32),
            MinimumSize = new Size(32, 32),
            MaximumSize = new Size(32, 32),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent,
            Margin = new Padding(HeaderIconNudgeX, 0, 0, 0),
            Anchor = AnchorStyles.Left,
            Cursor = Cursors.Hand
        };

        return box;
    }

    /// <summary>
    /// 着色圆形程序图标：逻辑开启用 Success 绿；关闭时用职业色（ClassIconColors），未知职业回退白。
    /// </summary>
    private void UpdateHeaderIconColor(int? classId, bool enabled = false)
    {
        // 与托盘开启色一致，复用现有职业色表，不另造映射。
        var color = enabled ? UiTheme.Success : ResolveClassIconColor(classId);
        if (_currentHeaderIconColor == color)
        {
            return;
        }

        _currentHeaderIconColor = color;
        _headerIconMask ??= LoadHeaderIconMask();
        if (_headerIconMask is null)
        {
            return;
        }

        foreach (var headerIcon in _headerIcons)
        {
            var previous = headerIcon.Image;
            headerIcon.Image = TintHeaderIcon(_headerIconMask, color);
            previous?.Dispose();
        }
    }

    private static Color ResolveClassIconColor(int? classId)
        => classId is not null && ClassIconColors.TryGetValue(classId.Value, out var color)
            ? color
            : DefaultHeaderIconColor;

    private static Bitmap? LoadHeaderIconMask()
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream(GetHeaderIconResourceName());
        if (stream is null)
        {
            return null;
        }

        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    private static string GetHeaderIconResourceName() =>
        $"{typeof(MainForm).Namespace}.{HeaderIconResourcePath}";

    private static Bitmap TintHeaderIcon(Bitmap mask, Color color)
    {
        var bitmap = new Bitmap(mask.Width, mask.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        bitmap.SetResolution(mask.HorizontalResolution, mask.VerticalResolution);

        for (var y = 0; y < mask.Height; y++)
        {
            for (var x = 0; x < mask.Width; x++)
            {
                var pixel = mask.GetPixel(x, y);
                if (pixel.A == 0)
                {
                    continue;
                }

                bitmap.SetPixel(x, y, Color.FromArgb(pixel.A, color));
            }
        }

        return bitmap;
    }

    private GeneralSettingsView BuildSettingsPanel()
    {
        var view = new GeneralSettingsView(_profiles.All);
        _generalSettings = view;

        view.ProfileSelectionChanged += async version =>
        {
            if (string.IsNullOrWhiteSpace(version))
            {
                await SelectAutomaticProfileAsync();
                return;
            }

            if (_profiles.FindByVersion(version) is { } profile)
            {
                await SelectManualProfileAsync(profile);
            }
        };
        view.SelectGamePathRequested += async version => await SelectGameExecutablePathAsync(version);
        view.OpenAddonFolderRequested += OpenGameAddonFolder;
        view.ToggleKeyCaptureRequested += BeginCaptureToggleKey;
        view.UpdateConfigRequested += async () => await UpdateConfigFromProjectWithFeedbackAsync();
        view.RefreshModulesRequested += async () =>
        {
            await ReloadModulesWithDependenciesAsync();
            RefreshModuleSelector(_lastSnapshot, forceRefresh: false);
            RefreshDefaultModuleSelector();
            _statusForm.ShowToast("模块列表已刷新", UiToastKind.Info);
        };
        view.DefaultClassChanged += () =>
        {
            var classId = ReadDefaultFilterValue(view.DefaultClassComboBox);
            ResetDefaultSpecOptions(classId);
            ResetDefaultHeroTalentOptions(classId, ReadDefaultFilterValue(view.DefaultSpecComboBox));
            RefreshDefaultModuleSelector();
        };
        view.DefaultSpecChanged += () =>
        {
            ResetDefaultHeroTalentOptions(
                ReadDefaultFilterValue(view.DefaultClassComboBox),
                ReadDefaultFilterValue(view.DefaultSpecComboBox));
            RefreshDefaultModuleSelector();
        };
        view.DefaultFilterChanged += RefreshDefaultModuleSelector;
        view.SetDefaultModuleRequested += () => HandleSetDefaultModuleClick(this, EventArgs.Empty);
        view.OpenModuleWebsiteRequested += OpenModuleWebsite;
        view.OpenModuleDirectoryRequested += OpenModuleDirectory;
        view.LayoutChanged += isVertical =>
        {
            SetMainWindowLayout(isVertical ? MainWindowLayout.Vertical : MainWindowLayout.Horizontal);
            _statusForm.ShowToast(isVertical ? "已切换为纵向浮动条布局" : "已切换为横向浮动条布局", UiToastKind.Info);
        };
        view.CloseBehaviorChanged += exitOnClose =>
        {
            SetCloseButtonBehavior(exitOnClose ? CloseButtonBehavior.Exit : CloseButtonBehavior.MinimizeToTray);
            _statusForm.ShowToast(exitOnClose ? $"关闭主条将完全退出 {AppInfo.AppName}" : "关闭主条将最小化到系统托盘", UiToastKind.Info);
        };
        view.DownloadSpellIconPackageRequested += StartSpellIconPackageDownload;

        ResetDefaultClassOptions();
        ResetDefaultSpecOptions(null);
        ResetDefaultHeroTalentOptions(null, null);
        ResetDefaultPartyTypeOptions();
        UpdateGamePathLabels();
        UpdateProfileButtons();
        UpdateLayoutButtons();
        UpdateCloseBehaviorButtons();
        UpdateSpellIconPackageCard();
        RefreshDefaultModuleSelector();
        return view;
    }



    private void EnableDrag(Control control)
    {
        control.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessageW(Handle, NativeMethods.WmNcLButtonDown, NativeMethods.HtCaption, 0);
            }
        };
    }

    /// <summary>
    /// 程序图标同时承担折叠 toggle 与拖拽移动：按下后位移超过阈值才开始拖窗口，否则在松开时切换折叠。
    /// </summary>
    private void EnableHeaderIconCollapseToggle(PictureBox icon)
    {
        _settingsToolTip.SetToolTip(icon, "折叠主界面");
        icon.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            _headerIconPointerScreen = icon.PointToScreen(e.Location);
            _headerIconDragging = false;
        };
        icon.MouseMove += (_, e) =>
        {
            if (_headerIconPointerScreen is null
                || e.Button != MouseButtons.Left
                || _headerIconDragging)
            {
                return;
            }

            var current = icon.PointToScreen(e.Location);
            if (Math.Abs(current.X - _headerIconPointerScreen.Value.X) <= HeaderIconDragThresholdPx
                && Math.Abs(current.Y - _headerIconPointerScreen.Value.Y) <= HeaderIconDragThresholdPx)
            {
                return;
            }

            _headerIconDragging = true;
            NativeMethods.ReleaseCapture();
            NativeMethods.SendMessageW(Handle, NativeMethods.WmNcLButtonDown, NativeMethods.HtCaption, 0);
        };
        icon.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            var shouldToggle = _headerIconPointerScreen is not null && !_headerIconDragging;
            _headerIconPointerScreen = null;
            _headerIconDragging = false;
            if (shouldToggle)
            {
                ToggleMainBarCollapsed();
            }
        };
        icon.MouseCaptureChanged += (_, _) =>
        {
            // 拖拽改走系统标题栏消息后会丢失捕获，清空按下状态以免误触发折叠。
            if (_headerIconDragging)
            {
                _headerIconPointerScreen = null;
            }
        };
    }

    private void ToggleMainBarCollapsed()
        => SetMainBarCollapsed(!_mainBarCollapsed);

    private void SetMainBarCollapsed(bool collapsed, bool persist = true)
    {
        if (_mainBarCollapsed == collapsed)
        {
            return;
        }

        var location = Location;
        SuspendLayout();
        try
        {
            if (collapsed)
            {
                _expandedMainWindowBounds = CaptureMainWindowBounds();
                SetCollapsedChromeVisible(false);
                // 折叠成短边正方形：横条用高度，纵条用宽度。
                var side = _mainWindowLayout == MainWindowLayout.Vertical ? Width : Height;
                side = Math.Max(side, MinimumMainBarShortEdge);
                MinimumSize = Size.Empty;
                Size = new Size(side, side);
            }
            else
            {
                SetCollapsedChromeVisible(true);
                var vertical = _mainWindowLayout == MainWindowLayout.Vertical;
                MinimumSize = vertical
                    ? new Size(MinimumMainBarShortEdge, MinimumMainBarLongEdge)
                    : new Size(MinimumMainBarLongEdge, MinimumMainBarShortEdge);

                if (_expandedMainWindowBounds is { } expanded)
                {
                    Size = new Size(
                        Math.Max(MinimumSize.Width, expanded.Width),
                        Math.Max(MinimumSize.Height, expanded.Height));
                }

                _expandedMainWindowBounds = null;
            }

            // 以左上角为锚点，避免折叠/展开时窗口乱跳；拖拽后的当前位置优先。
            Location = location;
            _mainBarCollapsed = collapsed;
            UpdateHeaderIconCollapseToolTips();
        }
        finally
        {
            ResumeLayout(true);
        }

        if (!_usesDwmRoundedCorners && IsHandleCreated)
        {
            UiTheme.ApplyFallbackRoundedCorners(this);
        }

        if (persist)
        {
            SaveUiCache();
        }
    }

    private void SetCollapsedChromeVisible(bool visible)
    {
        foreach (var title in _titleLabels)
        {
            title.Visible = visible;
        }

        if (_foreverWordmark is not null)
        {
            _foreverWordmark.Visible = visible;
        }

        foreach (var status in _runtimeStatusLabels)
        {
            status.Visible = visible;
        }

        if (_horizontalButtons is not null)
        {
            _horizontalButtons.Visible = visible;
        }

        if (_verticalButtons is not null)
        {
            _verticalButtons.Visible = visible;
        }
    }

    private void UpdateHeaderIconCollapseToolTips()
    {
        var tip = _mainBarCollapsed ? "展开主界面" : "折叠主界面";
        foreach (var icon in _headerIcons)
        {
            _settingsToolTip.SetToolTip(icon, tip);
        }
    }

    /// <summary>写入缓存时始终记录展开尺寸；折叠态只同步当前位置。</summary>
    private WindowBounds CapturePersistableMainWindowBounds()
    {
        if (_mainBarCollapsed && _expandedMainWindowBounds is { } expanded)
        {
            var bounds = new WindowBounds
            {
                X = Left,
                Y = Top,
                Width = expanded.Width,
                Height = expanded.Height
            };
            _expandedMainWindowBounds = bounds;
            return bounds;
        }

        return CaptureMainWindowBounds();
    }

    private static void ConfigureTopBarButton(Button button)
    {
        button.AutoSize = false;
        button.Size = new Size(36, 36);
        button.Padding = new Padding(0);
    }

    private static TopBarIconButton CreateTopBarIconButton(
        string iconName,
        Color backColor,
        Color foreColor,
        bool vertical)
    {
        var button = new TopBarIconButton();
        UiTheme.StyleButton(button, string.Empty, backColor, foreColor);
        button.IconName = iconName;
        ConfigureTopBarButton(button);
        button.Margin = vertical
            ? new Padding(0, TopBarButtonGap, 0, 0)
            : new Padding(TopBarButtonGap, 0, 0, 0);
        return button;
    }

    private static Button CreateTopBarButton(string text, Color backColor, Color foreColor, bool vertical)
    {
        Button button;
        if (vertical)
        {
            var stackedButton = new StackedTextButton();
            UiTheme.StyleButton(stackedButton, text, backColor, foreColor);
            button = stackedButton;
        }
        else
        {
            button = UiTheme.CreateButton(text, backColor, foreColor);
        }

        ConfigureTopBarButton(button);
        button.Margin = vertical
            ? new Padding(0, TopBarButtonGap, 0, 0)
            : new Padding(TopBarButtonGap, 0, 0, 0);
        return button;
    }

    private void SetMainWindowLayout(MainWindowLayout layout, bool persist = true)
    {
        if (_mainWindowLayout == layout)
        {
            UpdateLayoutButtons();
            return;
        }

        // 布局切换前先展开，避免折叠正方形与纵横尺寸互换互相干扰。
        if (_mainBarCollapsed)
        {
            SetMainBarCollapsed(false, persist: false);
        }

        if (persist)
        {
            SetCachedMainWindowBounds(_mainWindowLayout, CaptureMainWindowBounds());
        }

        var previousClientSize = ClientSize;
        _mainWindowLayout = layout;
        var vertical = layout == MainWindowLayout.Vertical;

        SuspendLayout();
        try
        {
            MinimumSize = Size.Empty;
            ClientSize = new Size(previousClientSize.Height, previousClientSize.Width);
            MinimumSize = vertical
                ? new Size(MinimumMainBarShortEdge, MinimumMainBarLongEdge)
                : new Size(MinimumMainBarLongEdge, MinimumMainBarShortEdge);
            _horizontalTopBar.Visible = !vertical;
            _verticalTopBar.Visible = vertical;
            (vertical ? _verticalTopBar : _horizontalTopBar).BringToFront();
        }
        finally
        {
            ResumeLayout(true);
        }

        if (persist)
        {
            TryApplyCachedMainWindowBounds(GetCachedMainWindowBounds(layout));
        }

        UpdateLayoutButtons();
        if (persist)
        {
            SaveUiCache();
        }
    }

    private WindowBounds CaptureMainWindowBounds()
    {
        return new WindowBounds
        {
            X = Left,
            Y = Top,
            Width = Width,
            Height = Height
        };
    }

    private WindowBounds? GetCachedMainWindowBounds(MainWindowLayout layout)
        => layout == MainWindowLayout.Vertical
            ? _uiCache.VerticalMainWindowBounds
            : _uiCache.HorizontalMainWindowBounds;

    private void SetCachedMainWindowBounds(MainWindowLayout layout, WindowBounds bounds)
    {
        if (layout == MainWindowLayout.Vertical)
        {
            _uiCache.VerticalMainWindowBounds = bounds;
        }
        else
        {
            _uiCache.HorizontalMainWindowBounds = bounds;
        }
    }

    private bool TryApplyCachedMainWindowBounds(WindowBounds? bounds)
    {
        if (bounds is null)
        {
            return false;
        }

        var restoredBounds = new Rectangle(
            bounds.X,
            bounds.Y,
            Math.Max(MinimumSize.Width, bounds.Width),
            Math.Max(MinimumSize.Height, bounds.Height));
        if (!UiCacheStore.IsBoundsVisible(restoredBounds))
        {
            return false;
        }

        StartPosition = FormStartPosition.Manual;
        Bounds = restoredBounds;
        return true;
    }

    private static MainWindowLayout ParseMainWindowLayout(string? value)
        => Enum.TryParse<MainWindowLayout>(value, ignoreCase: true, out var layout)
            ? layout
            : MainWindowLayout.Horizontal;

    private static CloseButtonBehavior ParseCloseButtonBehavior(string? value)
        => Enum.TryParse<CloseButtonBehavior>(value, ignoreCase: true, out var behavior)
            ? behavior
            : CloseButtonBehavior.MinimizeToTray;

    private void SetCloseButtonBehavior(CloseButtonBehavior behavior)
    {
        _closeButtonBehavior = behavior;
        UpdateCloseBehaviorButtons();
        SaveUiCache();
    }

    private void UpdateCloseBehaviorButtons()
    {
        if (_generalSettings is null)
        {
            return;
        }

        _generalSettings.UpdateCloseBehaviorSelection(_closeButtonBehavior == CloseButtonBehavior.Exit);
    }

    private void UpdateLayoutButtons()
    {
        if (_generalSettings is null)
        {
            return;
        }

        _generalSettings.UpdateLayoutSelection(_mainWindowLayout == MainWindowLayout.Vertical);
    }



    private static Icon? LoadApplicationIcon()
    {
        try
        {
            return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            return null;
        }
    }

    private void TryApplyApplicationIcon()
    {
        var icon = LoadApplicationIcon();
        if (icon != null)
        {
            Icon = icon;
        }
    }

    private static string ModeLabel(SendMode mode)
    {
        return mode switch
        {
            SendMode.Click => "单击",
            SendMode.Hold => "按住",
            _ => "开关"
        };
    }
}

