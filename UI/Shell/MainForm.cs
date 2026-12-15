using System.Drawing;

namespace Core;

public sealed class MainForm : Form, IMessageFilter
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
    private string? _lastModuleSelectorSignature;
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
    private int _editorSaveInProgress;
    private string? _manualAddonName;
    private bool _borderlessCaptureAccessRequested;

    private sealed record ProjectConfigUpdateResult(
        GameProfile Profile,
        FuyutsuiConfigConverter.UpdateResult Config,
        FuyutsuiKeymapConverter.UpdateResult? Keymap,
        FuyutsuiAddonSyncResult AddonSync);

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
        _manualAddonName = _profiles.FindByAddon(_uiCache.SelectedAddonName)?.AddonName;
        _editorProfile = _profiles.FindByAddon(_manualAddonName) ?? _activeProfile.Current;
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
            () => Path.Combine(_editorProfile.AddonRoot, "class"),
            UpdateClassConfigAfterSaveAsync,
            () => _editorProfile.Version);
        _classConfigEditor.ToastRequested += (message, kind) => _statusForm.ShowToast(message, kind);
        _statusForm.AttachConfigEditor(_classConfigEditor);
        _classMacrosEditor = new ClassMacrosEditorControl(
            () => Path.Combine(_editorProfile.AddonRoot, "core", "classmacros.lua"),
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
            _gamepadCaptureTimer.Dispose();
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

    private async Task<bool> GenerateRuntimeDataAtStartupIfMissingAsync(GameProfile profile)
    {
        var configDirectory = Path.Combine(profile.RuntimeDirectory, ConfigService.ConfigDirectoryName);
        var keymapDirectory = Path.Combine(profile.RuntimeDirectory, "keymap");
        var classDirectory = Path.Combine(profile.AddonRoot, "class");
        var availableClasses = ClassNames.GetClasses().Where(item =>
            File.Exists(Path.Combine(classDirectory, ClassNames.GetConfigFileName(item.Id) + ".lua"))).ToList();
        var hasStaleClassFiles = profile.AddonName.Equals("Shingen", StringComparison.OrdinalIgnoreCase)
            && ClassNames.GetClasses().Except(availableClasses).Any(item =>
                File.Exists(Path.Combine(configDirectory, ClassNames.GetConfigFileName(item.Id) + ".json"))
                || File.Exists(Path.Combine(keymapDirectory,
                    ClassNames.GetConfigFileName(item.Id).ToLowerInvariant() + ".json")));
        var hasAllConfigFiles = Directory.Exists(configDirectory)
            && availableClasses.Count > 0
            && File.Exists(Path.Combine(configDirectory, ConfigService.CommonConfigFileName))
            && availableClasses.All(item =>
                File.Exists(Path.Combine(configDirectory, $"{ClassNames.GetConfigFileName(item.Id)}.json")));
        var hasAllKeymapFiles = Directory.Exists(keymapDirectory)
            && availableClasses.All(item =>
                File.Exists(Path.Combine(
                    keymapDirectory,
                    $"{ClassNames.GetConfigFileName(item.Id).ToLowerInvariant()}.json")));
        if (hasAllConfigFiles && hasAllKeymapFiles && !hasStaleClassFiles)
        {
            return false;
        }

        AppendLog($"检测到 config 或 keymap 缺失或不完整，正在从项目 {profile.AddonName} 自动生成");
        try
        {
            var result = await QueueProjectConfigUpdateAsync(profile, savedAddonFilePath: null);
            AppendLog(
                $"已自动生成运行配置: config {result.Config.UpdatedFiles.Count} 个文件，" +
                $"keymap {result.Keymap?.UpdatedFiles.Count ?? 0} 个文件");
            return true;
        }
        catch (Exception ex)
        {
            AppendLog($"自动生成 config/keymap 失败，程序将继续启动: {ex.Message}");
            return false;
        }
    }

    private Task ReloadModulesWithDependenciesAsync()
        => ImportModuleDependenciesAsync(_editorProfile, reloadStore: true, showFeedback: true);

    private async Task<bool> ImportModuleDependenciesAsync(
        GameProfile profile, bool reloadStore, bool showFeedback)
    {
        await _moduleImportGate.WaitAsync();
        try
        {
            if (_shutdownStarted) return false;
            return await _configUpdates.Enqueue(() => ImportModuleDependenciesCoreAsync(profile, reloadStore, showFeedback));
        }
        finally
        {
            _moduleImportGate.Release();
        }
    }

    private async Task<bool> ImportModuleDependenciesCoreAsync(
        GameProfile profile, bool reloadStore, bool showFeedback)
    {
        var workspace = Workspace(profile);
        var editingTarget = SameAddon(profile, _editorProfile);
        if (editingTarget && HasUnsavedProfileEdits())
        {
            workspace.NeedsImport = true;
            if (showFeedback)
            {
                UiContentDialog.Show(
                    "配置、宏或模块页面存在未保存修改。请先保存或放弃修改，再刷新模块。",
                    "模块依赖未导入",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            if (!workspace.HasValidatedModules)
            {
                workspace.Modules.SetImportIssues(
                    workspace.Modules.GetModulesForDisplay().Select(module => module.Id), []);
            }
            return false;
        }

        if (reloadStore)
        {
            workspace.Modules.Reload();
        }

        ModuleDependencyImportResult result;
        try
        {
            // 合并阶段保持在 UI 线程，避免配置/宏编辑器在检查脏状态后又并发写同一 Lua。
            result = workspace.Dependencies.Import(workspace.Modules.GetModulesForImport());
        }
        catch (Exception ex)
        {
            workspace.Modules.SetImportIssues(
                workspace.Modules.GetModulesForDisplay().Select(module => module.Id), []);
            workspace.HasValidatedModules = false;
            workspace.NeedsImport = true;
            AppendLog($"模块依赖导入失败: {ex.Message}");
            if (showFeedback)
            {
                UiContentDialog.Show(ex.Message, "模块依赖导入失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return false;
        }

        var cleanedModuleCount = 0;
        var cleanupErrors = new List<string>();
        foreach (var module in result.SanitizedModules)
        {
            try
            {
                workspace.Modules.SaveDependenciesInPlace(module);
                cleanedModuleCount++;
            }
            catch (Exception ex)
            {
                cleanupErrors.Add($"{module.Name}: {ex.Message}");
            }
        }

        workspace.Modules.SetImportIssues(
            result.Rejected.Select(item => item.ModuleId),
            result.ConflictedModuleIds);
        workspace.HasValidatedModules = true;
        workspace.NeedsImport = false;
        if (editingTarget) _moduleEditor.ReloadModulesFromStore(reloadStore: false);
        if (SameAddon(profile, _activeProfile.Current))
            RefreshModuleSelector(_lastSnapshot, forceRefresh: true);

        foreach (var rejected in result.Rejected)
        {
            AppendLog($"模块“{rejected.ModuleName}”未导入: {rejected.Reason}");
        }
        foreach (var conflict in result.Conflicts.Take(50))
        {
            AppendLog($"模块依赖冲突: {conflict}");
        }
        foreach (var field in result.RemovedStateFields.Take(50))
        {
            AppendLog($"模块“{field.ModuleName}”已忽略未识别配置字段: {field.Category}.{field.Name}");
        }
        if (result.RemovedStateFields.Count > 0)
        {
            AppendLog($"已从 {cleanedModuleCount} 个模块删除 {result.RemovedStateFields.Count} 个未识别配置字段，未导入本地配置。");
        }
        foreach (var error in cleanupErrors)
        {
            AppendLog($"模块依赖字段清理回写失败: {error}");
        }

        string? postUpdateError = null;
        if (result.HasChanges)
        {
            AppendLog(
                $"已从模块补充本地依赖: 配置新增 {result.ConfigAdded} 项、整理 {result.ConfigUpdated} 项，宏 {result.MacrosAdded} 项；模块 {string.Join("、", result.ChangedModules)}");
            if (editingTarget)
            {
                _classConfigEditor.ReloadFromAddon();
                _classMacrosEditor.ReloadFromAddon();
                _classConfigEditor.SyncMacrosClass();
            }
            try
            {
                // 当前已位于配置队列内，直接执行后续转换，避免递归排队互相等待。
                await UpdateConfigFromProjectCoreAsync(profile, CreateAddonSyncService(profile), savedAddonFilePath: null);
            }
            catch (Exception ex)
            {
                postUpdateError = ex.Message;
                AppendLog($"模块依赖已写入，但后续配置更新失败: {ex.Message}");
            }
        }

        var pixelCapacityExceeded = result.Rejected.Any(item => item.PixelCapacityExceeded);
        if ((showFeedback || pixelCapacityExceeded) && (result.HasChanges
                             || result.Rejected.Count > 0
                             || result.Conflicts.Count > 0
                             || result.RemovedStateFields.Count > 0))
        {
            var lines = new List<string>();
            if (result.HasChanges)
            {
                lines.Add($"成功处理配置：新增 {result.ConfigAdded} 项、整理 {result.ConfigUpdated} 项；宏 {result.MacrosAdded} 项。");
            }
            if (result.Rejected.Count > 0)
            {
                lines.Add("合并失败的模块：");
                lines.AddRange(result.Rejected.Select(item => $"- {item.ModuleName}: {item.Reason}"));
            }
            if (result.Conflicts.Count > 0)
            {
                lines.Add($"发现 {result.Conflicts.Count} 项冲突，均已保留本地内容；详情见日志。");
            }
            if (result.RemovedStateFields.Count > 0)
            {
                lines.Add($"已忽略 {result.RemovedStateFields.Count} 个未识别配置字段，并从 {cleanedModuleCount} 个模块中删除；这些字段未写入本地配置。");
            }
            if (cleanupErrors.Count > 0)
            {
                lines.Add($"有 {cleanupErrors.Count} 个模块无法回写清理结果；本次仍未导入这些未识别字段，详情见日志。");
            }
            if (!string.IsNullOrWhiteSpace(postUpdateError))
            {
                lines.Add($"本地依赖已写入，但 config/keymap 或游戏同步更新失败：{postUpdateError}");
            }
            var hasWarning = result.Rejected.Count > 0 || cleanupErrors.Count > 0 || postUpdateError is not null;
            UiContentDialog.Show(
                string.Join(Environment.NewLine, lines),
                pixelCapacityExceeded && !result.HasChanges ? "模块合并失败"
                    : hasWarning ? "模块导入完成（有警告）" : "模块导入完成",
                MessageBoxButtons.OK,
                hasWarning ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        return result.HasChanges;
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
        _roundedCornerResizeTimer.Dispose();
        _wowProcessMonitorTimer.Dispose();
        if (_foreverWordmark is not null)
        {
            _foreverWordmark.Image = null;
        }

        _foreverWordmarkImage?.Dispose();
        _midnightWordmarkImage?.Dispose();
        base.OnFormClosed(e);
    }

    private async void HandleWowProcessMonitorTick(object? sender, EventArgs e)
        => await RefreshRuntimeProfileAsync();

    private async Task RefreshRuntimeProfileAsync()
    {
        if (_shutdownStarted || _switchingProfile)
        {
            return;
        }
        var game = _processLocator.FindFrontmostGame();
        UpdateGamePathLabels();
        if (game is null)
        {
            _lastFrontmostGame = null;
            UpdateProfileButtons();
        }
        if (game is null || (_lastFrontmostGame is not null
            && SameAddon(game.Profile, _activeProfile.Current)
            && GameExecutablePath.Equals(game.ExecutablePath, _activeProfile.ExecutablePath)))
        {
            if (_manualAddonName is null && !SameAddon(_editorProfile, _activeProfile.Current)
                && !HasUnsavedProfileEdits())
            {
                SwitchEditorProfile(_activeProfile.Current);
            }
            if (Workspace(_editorProfile).NeedsImport && !HasUnsavedProfileEdits())
                _ = TryResumeDeferredImportAsync(_editorProfile);
            return;
        }
        var profile = game.Profile;
        _switchingProfile = true;
        UpdateProfileButtons();
        try
        {
            AppendLog($"检测到前台游戏 {profile.Version} / {profile.AddonName}: {game.ExecutablePath}");
            await ActivateRuntimeProfileAsync(profile, game.ExecutablePath);
            if (!_shutdownStarted)
            {
                _lastFrontmostGame = game;
                if (_manualAddonName is null && !HasUnsavedProfileEdits())
                    SwitchEditorProfile(profile);
            }
        }
        catch (OperationCanceledException) when (_shutdownStarted)
        {
            // 关闭流程会等待队列收尾，无需再记录失败。
        }
        catch (Exception ex)
        {
            if (!_shutdownStarted)
            {
                AppendLog($"{profile.Version} 运行版本切换失败: {ex.Message}");
            }
        }
        finally
        {
            _switchingProfile = false;
            UpdateProfileButtons();
        }
    }

    private bool HasUnsavedProfileEdits()
        => _classConfigEditor.HasUnsavedChanges || _classMacrosEditor.HasUnsavedChanges
            || _moduleEditor.HasUnsavedChanges || _editorSaveInProgress > 0;

    private async Task ActivateRuntimeProfileAsync(GameProfile profile, string executablePath)
    {
        var changed = !SameAddon(profile, _activeProfile.Current)
            || !GameExecutablePath.Equals(executablePath, _activeProfile.ExecutablePath);
        if (!changed)
        {
            if (!_runtimeSession.IsRunning && !_shutdownStarted) await StartRuntimeAsync();
            return;
        }
        var addonChanged = !SameAddon(profile, _activeProfile.Current);
        try { await WaitForPendingConfigUpdatesAsync(); }
        catch { /* 之前的调用方已收到配置更新错误。 */ }
        await _runtimeSession.StopAsync();
        _activeProfile.Current = profile;
        _activeProfile.ExecutablePath = executablePath;
        _lastSnapshot = null;
        if (addonChanged)
        {
            _selectedModuleId = null;
            _uiCache.SelectedModuleId = null;
            SaveUiCache();
        }
        UpdateForeverWordmark();
        ResetDefaultClassOptions();
        ResetDefaultSpecOptions(null);
        ResetDefaultHeroTalentOptions(null, null);
        _lastModuleSelectorSignature = null;
        await GenerateRuntimeDataAtStartupIfMissingAsync(profile);
        if (addonChanged || !Workspace(profile).HasValidatedModules)
            await ImportModuleDependenciesAsync(profile, reloadStore: true, showFeedback: false);
        if (addonChanged) await QueueProjectConfigUpdateAsync(profile, savedAddonFilePath: null);
        if (!_shutdownStarted) await StartRuntimeAsync();
        RefreshModuleSelector(_lastSnapshot, forceRefresh: true);
        RefreshDefaultModuleSelector();
        UpdateProfileButtons();
    }

    private Task SelectManualProfileAsync(GameProfile requestedProfile)
    {
        if (_shutdownStarted || _switchingProfile) return Task.CompletedTask;
        if (!SameAddon(requestedProfile, _editorProfile) && HasUnsavedProfileEdits())
        {
            UpdateProfileButtons();
            UiContentDialog.Show("配置、宏或模块页面存在未保存修改。请先保存或放弃修改，再切换界面版本。",
                "无法切换版本", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return Task.CompletedTask;
        }
        _manualAddonName = requestedProfile.AddonName;
        _uiCache.SelectedAddonName = _manualAddonName;
        SaveUiCache();
        SwitchEditorProfile(requestedProfile);
        _statusForm.ShowToast($"编辑界面已切换至 {requestedProfile.Version} · {requestedProfile.AddonName}", UiToastKind.Info);
        return Task.CompletedTask;
    }

    private Task SelectAutomaticProfileAsync()
    {
        if (_shutdownStarted || _switchingProfile) return Task.CompletedTask;
        if (!SameAddon(_activeProfile.Current, _editorProfile) && HasUnsavedProfileEdits())
        {
            UpdateProfileButtons();
            UiContentDialog.Show("配置、宏或模块页面存在未保存修改。请先保存或放弃修改，再切换界面版本。",
                "无法切换版本", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return Task.CompletedTask;
        }
        _manualAddonName = null;
        _uiCache.SelectedAddonName = null;
        SaveUiCache();
        SwitchEditorProfile(_activeProfile.Current);
        _statusForm.ShowToast("编辑界面已设为自动跟随运行游戏", UiToastKind.Info);
        return Task.CompletedTask;
    }

    private void SwitchEditorProfile(GameProfile profile)
    {
        if (!SameAddon(profile, _editorProfile))
        {
            _editorProfile = profile;
            _moduleEditor.UseModuleStore(Workspace(profile).Modules);
            _classConfigEditor.ReloadFromAddon();
            _classMacrosEditor.ReloadFromAddon();
            _classConfigEditor.SyncMacrosClass();
        }
        UpdateProfileButtons();
        UpdateForeverWordmark();
    }

    private async Task TryResumeDeferredImportAsync(GameProfile profile)
    {
        var workspace = Workspace(profile);
        if (!workspace.NeedsImport || workspace.ResumingImport
            || !SameAddon(profile, _editorProfile)
            || HasUnsavedProfileEdits() || _shutdownStarted) return;
        workspace.ResumingImport = true;
        try
        {
            await ImportModuleDependenciesAsync(profile, reloadStore: true, showFeedback: false);
            if (!workspace.NeedsImport && SameAddon(profile, _activeProfile.Current)
                && _runtimeSession.IsRunning)
                await StartOrRestartRuntimeAsync(restart: true);
        }
        catch (Exception ex)
        {
            AppendLog($"延后导入 {profile.AddonName} 模块依赖失败: {ex.Message}");
        }
        finally { workspace.ResumingImport = false; }
    }

    private void ScheduleDeferredImport(GameProfile profile)
    {
        if (IsHandleCreated && !_shutdownStarted)
            BeginInvoke(new Action(() => _ = TryResumeDeferredImportAsync(profile)));
    }

    private void UpdateProfileButtons()
    {
        if (_generalSettings is null)
        {
            return;
        }

        var runtime = _activeProfile.Current;
        var hasConflict = _executableBindings.ConflictError is not null;
        var hasGame = _lastFrontmostGame is not null;

        string runtimeShort;
        string runtimeDetail;
        StatusPillTone runtimeTone;
        if (hasConflict)
        {
            runtimeShort = "路径冲突";
            runtimeDetail = "运行：等待修正游戏路径冲突";
            runtimeTone = StatusPillTone.Warning;
        }
        else if (!hasGame)
        {
            runtimeShort = "等待游戏";
            runtimeDetail = "运行：等待所选游戏程序";
            runtimeTone = StatusPillTone.Neutral;
        }
        else
        {
            var enabled = _lastSnapshot?.Enabled == true;
            runtimeShort = enabled
                ? $"运行中 · {runtime.Version}"
                : $"已连接 · {runtime.Version}";
            runtimeDetail = $"运行：{runtime.Version} / {runtime.AddonName}";
            runtimeTone = enabled ? StatusPillTone.Success : StatusPillTone.Accent;
        }

        var followMode = _manualAddonName is null ? "自动跟随" : "手动查看";
        var editorShort = $"编辑 · {_editorProfile.Version}";
        var editorDetail = $"编辑：{_editorProfile.Version} / {_editorProfile.AddonName}（{followMode}）";
        var editorTone = _manualAddonName is null ? StatusPillTone.Info : StatusPillTone.Accent;

        _generalSettings.UpdateProfileContext(
            runtimeDetail,
            runtimeTone,
            editorDetail,
            editorTone,
            _manualAddonName,
            _switchingProfile);
        _statusForm.UpdateContextBadges(
            runtimeShort,
            runtimeTone,
            hasGame && !hasConflict
                ? $"{runtimeDetail}（点击查看实时状态）"
                : $"{runtimeDetail}（点击前往游戏版本设置）",
            editorShort,
            editorTone,
            $"{editorDetail}（点击切换编辑版本）");
    }

    private string? SelectedGameExecutablePath(string version)
        => version.Equals("Retail", StringComparison.OrdinalIgnoreCase)
            ? _uiCache.RetailGameExecutablePath
            : _uiCache.ForeverGameExecutablePath;

    private void UpdateGamePathLabels()
    {
        if (_generalSettings is null)
        {
            return;
        }

        UpdateGamePathEntry("Retail", _uiCache.RetailGameExecutablePath);
        UpdateGamePathEntry("Forever", _uiCache.ForeverGameExecutablePath);
    }

    private void UpdateGamePathEntry(string version, string? selectedPath)
    {
        if (_executableBindings.ConflictError is not null)
        {
            _generalSettings.UpdateGamePath(
                version,
                $"{selectedPath}（两个版本路径相同，请重新选择）",
                UiTheme.Warning,
                "路径冲突",
                StatusPillTone.Warning,
                canOpenAddons: false);
        }
        else if (string.IsNullOrWhiteSpace(selectedPath))
        {
            _generalSettings.UpdateGamePath(
                version,
                "未选择；请选择游戏程序以识别版本并部署插件",
                UiTheme.Muted,
                "未选择",
                StatusPillTone.Neutral,
                canOpenAddons: false);
        }
        else if (GameExecutablePath.TryValidate(selectedPath, out var fullPath, out var error))
        {
            _generalSettings.UpdateGamePath(
                version,
                fullPath,
                UiTheme.Text,
                "已就绪",
                StatusPillTone.Success,
                canOpenAddons: true);
        }
        else
        {
            _generalSettings.UpdateGamePath(
                version,
                $"{selectedPath}（{error}）",
                UiTheme.Warning,
                "路径无效",
                StatusPillTone.Danger,
                canOpenAddons: false);
        }
    }

    private void OpenGameAddonFolder(string version)
    {
        var selectedPath = SelectedGameExecutablePath(version);
        if (!GameExecutablePath.TryValidate(selectedPath, out var fullPath, out _))
        {
            _statusForm.ShowToast($"请先选择有效的 {version} 游戏程序路径", UiToastKind.Warning);
            return;
        }

        var addonsPath = WowAddonLocator.FindAddOnsDirectoryFromProcessPath(fullPath);
        if (string.IsNullOrWhiteSpace(addonsPath))
        {
            _statusForm.ShowToast("无法解析游戏插件目录", UiToastKind.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(addonsPath);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(addonsPath)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _statusForm.ShowToast($"打开插件目录失败：{ex.Message}", UiToastKind.Error);
        }
    }

    private async Task SelectGameExecutablePathAsync(string version)
    {
        if (_shutdownStarted || _switchingProfile) return;
        var selectedPath = SelectedGameExecutablePath(version);
        using var dialog = new OpenFileDialog
        {
            Title = $"选择 {version} 游戏程序",
            Filter = "可执行文件 (*.exe)|*.exe",
            FilterIndex = 1,
            CheckFileExists = true,
            Multiselect = false,
            RestoreDirectory = true
        };
        if (GameExecutablePath.TryValidate(selectedPath,
                out var existingPath, out _))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(existingPath);
            dialog.FileName = Path.GetFileName(existingPath);
        }

        if (dialog.ShowDialog(_statusForm) != DialogResult.OK) return;
        if (!GameExecutablePath.TryValidate(dialog.FileName,
                out var fullPath, out var error))
        {
            UiContentDialog.Show(_statusForm, error, "无法选择游戏程序",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var otherVersion = version.Equals("Retail", StringComparison.OrdinalIgnoreCase) ? "Forever" : "Retail";
        if (GameExecutablePath.Equals(fullPath, SelectedGameExecutablePath(otherVersion)))
        {
            UiContentDialog.Show(_statusForm, "此游戏程序已分配给另一个版本，请选择不同路径。", "游戏程序路径冲突",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (version.Equals("Retail", StringComparison.OrdinalIgnoreCase))
            _uiCache.RetailGameExecutablePath = fullPath;
        else
            _uiCache.ForeverGameExecutablePath = fullPath;
        _executableBindings.Update(_uiCache.RetailGameExecutablePath, _uiCache.ForeverGameExecutablePath);
        SaveUiCache();
        UpdateGamePathLabels();
        _statusForm.ShowToast($"已保存 {version} 游戏程序路径", UiToastKind.Success);
        await RefreshRuntimeProfileAsync();
        // 新路径尚未运行时也替换当前版本的绑定，旧会话通过协调器完整收尾。
        if (!_shutdownStarted && !_switchingProfile
            && version.Equals(_activeProfile.Current.Version, StringComparison.OrdinalIgnoreCase)
            && !GameExecutablePath.Equals(fullPath, _activeProfile.ExecutablePath))
        {
            _switchingProfile = true;
            UpdateProfileButtons();
            try
            {
                try { await WaitForPendingConfigUpdatesAsync(); }
                catch { /* 之前的调用方已收到配置更新错误。 */ }
                await _runtimeSession.StopAsync();
                _activeProfile.ExecutablePath = fullPath;
                _lastSnapshot = null;
                if (!_shutdownStarted) await StartRuntimeAsync();
            }
            catch (Exception ex)
            {
                if (!_shutdownStarted) AppendLog($"游戏路径切换失败: {ex.Message}");
            }
            finally
            {
                _switchingProfile = false;
                UpdateProfileButtons();
            }
        }
    }

    private FuyutsuiAddonSyncService CreateAddonSyncService(GameProfile profile)
        => new(profile.AddonRoot, _executableBindings.GetSelectedPath(profile),
            deployInterfaceIcons: true,
            selectionError: _executableBindings.ConflictError);

    private GameWorkspace Workspace(GameProfile profile) => _workspaces[profile.AddonName];

    private static bool SameAddon(GameProfile first, GameProfile second)
        => string.Equals(first.AddonName, second.AddonName, StringComparison.OrdinalIgnoreCase);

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
        Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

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
        closeButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(196, 43, 28);
        closeButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(153, 27, 21);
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
        => _editorProfile.AddonName.Equals("Shingen", StringComparison.OrdinalIgnoreCase);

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
        var view = new GeneralSettingsView(_profiles.DistinctAddons);
        _generalSettings = view;

        view.ProfileSelectionChanged += async addonName =>
        {
            if (string.IsNullOrWhiteSpace(addonName))
            {
                await SelectAutomaticProfileAsync();
                return;
            }

            if (_profiles.FindByAddon(addonName) is { } profile)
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

    private void StartSpellIconPackageDownload()
    {
        if (!_spellIconPackageDownloadTask.IsCompleted || _shutdownStarted)
        {
            return;
        }

        _spellIconPackageDownloadCts?.Dispose();
        _spellIconPackageDownloadCts = new CancellationTokenSource();
        _spellIconPackageDownloadTask = DownloadSpellIconPackageWithFeedbackAsync(
            _spellIconPackageDownloadCts.Token);
    }

    private async Task DownloadSpellIconPackageWithFeedbackAsync(CancellationToken cancellationToken)
    {
        _generalSettings.UpdateSpellIconPackageStatus("正在检查 GitHub 数据包版本…", buttonText: "正在检查…", enabled: false);
        var progress = new Progress<SpellIconDownloadProgress>(value =>
        {
            if (_shutdownStarted || _generalSettings.IsDisposed)
            {
                return;
            }

            _generalSettings.UpdateSpellIconPackageStatus(
                value.Message,
                buttonText: value.Percentage is { } percentage ? $"正在下载 {percentage}%" : "正在检查…",
                enabled: false);
        });

        AppendLog("开始检查 GitHub 技能/物品图标数据包");
        try
        {
            var result = await _spellIconPackageDownloadService.UpdateAsync(progress, cancellationToken);
            if (_shutdownStarted)
            {
                return;
            }

            var sizeText = $"{result.Size / 1024d / 1024d:F2} MiB";
            var hashText = result.Sha256[..Math.Min(12, result.Sha256.Length)];
            var kind = SpellIconCatalog.HasForever ? "两版数据包" : "Retail 旧包";
            var summary = result.UpToDate
                ? $"已是最新（{kind}）：{sizeText}，SHA-256 {hashText}…"
                : $"安装完成（{kind}）：{sizeText}，SHA-256 {hashText}…";
            summary += Environment.NewLine + DescribeDataCatalog("Retail")
                + Environment.NewLine + DescribeDataCatalog("Forever");
            _generalSettings.UpdateSpellIconPackageStatus(summary);
            AppendLog(result.UpToDate
                ? "技能/物品图标数据包已是最新，本地文件未修改"
                : "技能/物品图标数据包已下载、校验并热加载");
            _statusForm.ShowToast(
                result.UpToDate ? "技能/物品图标数据包已是最新" : "图标数据包已下载并热加载完成",
                result.UpToDate ? UiToastKind.Info : UiToastKind.Success);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (!_shutdownStarted)
            {
                _generalSettings.UpdateSpellIconPackageStatus("下载已取消；原数据包未修改。");
                AppendLog("技能/物品图标数据包下载已取消");
            }
        }
        catch (Exception ex)
        {
            if (!_shutdownStarted)
            {
                var releaseUrl = SpellIconPackageDownloadService.ReleasesPageUrl;
                var status = $"下载失败，请到 {releaseUrl} 手动下载 SpellIcons.shgpack。";
                _generalSettings.UpdateSpellIconPackageStatus(
                    status,
                    tooltip: status + Environment.NewLine + Environment.NewLine + ex);
                AppendLog($"技能/物品图标数据包下载失败: {ex.Message}");
                var openPage = UiContentDialog.Show(
                    this,
                    "自动下载失败。请到以下页面手动下载 SpellIcons.shgpack，放到程序目录的 data 文件夹："
                    + Environment.NewLine
                    + Environment.NewLine
                    + releaseUrl
                    + Environment.NewLine
                    + Environment.NewLine
                    + $"保存位置：{SpellIconCatalog.PackagePath}"
                    + Environment.NewLine
                    + Environment.NewLine
                    + $"原因：{ex.Message}"
                    + Environment.NewLine
                    + Environment.NewLine
                    + "是否现在打开下载页面？",
                    "下载数据包失败",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (openPage == DialogResult.Yes)
                {
                    OpenSpellIconReleasePage();
                }
            }
        }
        finally
        {
            if (!_shutdownStarted && !_generalSettings.IsDisposed)
            {
                _generalSettings.DownloadSpellIconPackageButton.Enabled = true;
                _generalSettings.DownloadSpellIconPackageButton.Text = SpellIconCatalog.IsPackageAvailable
                    ? "检查更新"
                    : "下载数据包";
            }
        }
    }

    private void UpdateSpellIconPackageCard()
    {
        var packagePath = SpellIconCatalog.PackagePath;
        if (SpellIconCatalog.IsPackageAvailable && File.Exists(packagePath))
        {
            var length = new FileInfo(packagePath).Length;
            var sizeText = $"{length / 1024d / 1024d:F2} MiB";
            var text = $"已安装：{sizeText}。点击检查 GitHub 更新。"
                + Environment.NewLine + DescribeDataCatalog("Retail")
                + Environment.NewLine + DescribeDataCatalog("Forever");
            _generalSettings.UpdateSpellIconPackageStatus(text, buttonText: "检查更新", enabled: true);
        }
        else if (File.Exists(packagePath))
        {
            _generalSettings.UpdateSpellIconPackageStatus(
                "本地数据包损坏或格式不受支持；技能/物品图标与添加联想不可用。",
                buttonText: "重新下载",
                enabled: true);
        }
        else
        {
            _generalSettings.UpdateSpellIconPackageStatus(
                "未安装；技能/物品图标与添加技能、物品联想不可用。",
                buttonText: "下载数据包",
                enabled: true);
        }
    }

    private static string DescribeDataCatalog(string version)
    {
        var info = SpellIconCatalog.ForVersion(version).Info;
        return info is null
            ? $"{version}：未包含，请更新数据包。"
            : $"{version}：构建 {info.Build ?? "未知（原包导入）"}，技能 {info.SpellCount:N0}，物品 {info.ItemCount:N0}";
    }

    private void OpenModuleWebsite()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ModuleWebsiteUrl)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            UiContentDialog.Show(
                this,
                $"无法打开模块网站：{ex.Message}",
                AppInfo.AppName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void OpenSpellIconReleasePage()
    {
        var releaseUrl = SpellIconPackageDownloadService.ReleasesPageUrl;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(releaseUrl)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            UiContentDialog.Show(
                this,
                $"无法打开下载页面：{ex.Message}"
                + Environment.NewLine
                + Environment.NewLine
                + releaseUrl,
                AppInfo.AppName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void OpenModuleDirectory()
    {
        var moduleDirectory = _moduleStore.ModuleDirectory;
        try
        {
            Directory.CreateDirectory(moduleDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{moduleDirectory}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            UiContentDialog.Show(
                this,
                $"无法打开模块目录：{ex.Message}",
                AppInfo.AppName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private async Task UpdateConfigFromProjectWithFeedbackAsync()
    {
        var profile = _editorProfile;
        _editorSaveInProgress++;
        _generalSettings.UpdateConfigButton.Enabled = false;
        _generalSettings.UpdateConfigButton.Text = "更新中…";
        _generalSettings.UpdateConfigSyncStatus("正在生成配置并同步游戏插件…", UiTheme.Warning);
        try
        {
            var updated = await UpdateConfigFromProjectAsync(profile);
            if (!updated && SameAddon(profile, _editorProfile))
            {
                _generalSettings.UpdateConfigSyncStatus("配置更新失败，详情请查看日志", UiTheme.Danger);
            }
        }
        catch
        {
            _generalSettings.UpdateConfigSyncStatus("配置更新异常，详情请查看日志", UiTheme.Danger);
            throw;
        }
        finally
        {
            _editorSaveInProgress--;
            _generalSettings.UpdateConfigButton.Text = "更新配置";
            _generalSettings.UpdateConfigButton.Enabled = true;
        }
    }

    private async Task SynchronizeAddonAtStartupAsync()
    {
        try
        {
            var service = CreateAddonSyncService(_activeProfile.Current);
            var result = await _configUpdates.Enqueue(() => Task.Run(service.SynchronizeAll));
            LogAddonSyncResult("启动插件同步", result);
        }
        catch (Exception ex)
        {
            AppendLog($"启动插件同步失败，程序将继续运行: {ex.Message}");
        }
    }

    private async Task<bool> UpdateConfigFromProjectAsync(GameProfile profile)
    {
        try
        {
            var result = await QueueProjectConfigUpdateAsync(profile, savedAddonFilePath: null);
            if (!_shutdownStarted)
            {
                ShowProjectConfigUpdateResult(result);
            }
            return true;
        }
        catch (Exception ex)
        {
            if (_shutdownStarted)
            {
                return false;
            }

            AppendLog($"更新配置失败: {ex.Message}");
            UiContentDialog.Show(ex.Message, "更新配置失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            if (SameAddon(profile, _editorProfile))
                _generalSettings.UpdateConfigSyncStatus($"更新失败：{ex.Message}", UiTheme.Danger);
            return false;
        }
    }

    private async Task<ClassConfigPostSaveResult> UpdateClassConfigAfterSaveAsync(
        string savedAddonFilePath,
        int classId)
    {
        var profile = ResolveSourceProfile(savedAddonFilePath);
        _editorSaveInProgress++;
        try
        {
            var syncService = CreateAddonSyncService(profile);
            return await _configUpdates.Enqueue(async () =>
            {
                if (_shutdownStarted) throw new OperationCanceledException("程序正在关闭。");
                var moduleResult = SaveModulesForClass(profile, classId);
                var result = await UpdateConfigFromProjectCoreAsync(profile, syncService, savedAddonFilePath, classId);
                if (moduleResult.Errors.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"该职业有 {moduleResult.Errors.Count} 个模块保存失败；"
                        + $"已成功保存 {moduleResult.SavedCount} 个模块。详情见日志。");
                }

                return new ClassConfigPostSaveResult(
                    DescribeAddonSyncIssue(result.AddonSync),
                    moduleResult.SavedCount,
                    moduleResult.Warnings);
            });
        }
        finally
        {
            _editorSaveInProgress--;
            await TryResumeDeferredImportAsync(profile);
        }
    }

    private GameProfile ResolveSourceProfile(string sourcePath)
    {
        var fullPath = Path.GetFullPath(sourcePath);
        foreach (var profile in _profiles.DistinctAddons)
        {
            var root = Path.GetFullPath(profile.AddonRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return profile;
        }
        throw new InvalidOperationException($"保存文件不属于已配置插件: {fullPath}");
    }

    private ClassModuleSaveResult SaveModulesForClass(GameProfile profile, int classId)
    {
        var workspace = Workspace(profile);
        var modules = workspace.Modules.GetModulesForDisplay()
            .Where(module => module.Match.ClassId == classId)
            .ToList();
        var warnings = new List<string>();
        var errors = new List<string>();
        var savedCount = 0;

        foreach (var module in modules)
        {
            try
            {
                var warning = workspace.Dependencies.Capture(module);
                workspace.Modules.SaveDependenciesInPlace(module);
                savedCount++;
                if (!string.IsNullOrWhiteSpace(warning))
                {
                    warnings.Add($"{module.Name}: {warning}");
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{module.Name}: {ex.Message}");
            }
        }

        var className = ClassNames.GetClassAndSpecName(classId, null).ClassName ?? $"职业{classId}";
        AppendLog($"已同步保存 {savedCount}/{modules.Count} 个{className}模块。");
        foreach (var warning in warnings)
        {
            AppendLog($"模块依赖保存提示: {warning}");
        }
        foreach (var error in errors)
        {
            AppendLog($"模块依赖保存失败: {error}");
        }

        if (SameAddon(profile, _activeProfile.Current))
        {
            RefreshModuleSelector(_lastSnapshot, forceRefresh: true);
            RefreshDefaultModuleSelector();
        }
        return new ClassModuleSaveResult(savedCount, warnings, errors);
    }

    private Task<ProjectConfigUpdateResult> QueueProjectConfigUpdateAsync(
        GameProfile profile, string? savedAddonFilePath)
    {
        if (_shutdownStarted) return Task.FromException<ProjectConfigUpdateResult>(new OperationCanceledException("程序正在关闭。"));
        var syncService = CreateAddonSyncService(profile);
        return _configUpdates.Enqueue(() => UpdateConfigFromProjectCoreAsync(profile, syncService, savedAddonFilePath));
    }

    private Task GetPendingConfigUpdateTask() => _configUpdates.Tail;
    private Task WaitForPendingConfigUpdatesAsync() => _configUpdates.WhenIdleAsync();

    private async Task<ProjectConfigUpdateResult> UpdateConfigFromProjectCoreAsync(
        GameProfile profile, FuyutsuiAddonSyncService syncService, string? savedAddonFilePath, int? selectedClassId = null)
    {
        if (_shutdownStarted)
        {
            throw new OperationCanceledException("程序正在关闭。");
        }

        var classDirectory = Path.Combine(syncService.SourceRoot, "class");
        var classMacrosPath = Path.Combine(syncService.SourceRoot, "core", "classmacros.lua");
        if (!Directory.Exists(classDirectory))
        {
            throw new DirectoryNotFoundException($"找不到项目 {profile.AddonName} class 目录: {classDirectory}");
        }

        if (SameAddon(profile, _editorProfile))
            _generalSettings.UpdateConfigSyncStatus(File.Exists(classMacrosPath)
                ? $"项目 {profile.AddonName}: {classDirectory} + classmacros.lua"
                : $"项目 {profile.AddonName} class: {classDirectory}");
        var configDirectory = Path.Combine(profile.RuntimeDirectory, ConfigService.ConfigDirectoryName);
        var keymapDirectory = Path.Combine(profile.RuntimeDirectory, "keymap");
        Directory.CreateDirectory(keymapDirectory);

        try
        {
            UseWaitCursor = true;
            var result = await Task.Run(() =>
            {
                var macrosOnly = selectedClassId is not null && string.Equals(savedAddonFilePath, classMacrosPath, StringComparison.OrdinalIgnoreCase);
                var configResult = macrosOnly ? new FuyutsuiConfigConverter.UpdateResult(classDirectory, [], [])
                    : FuyutsuiConfigConverter.UpdateFromClassDirectory(classDirectory, configDirectory, selectedClassId);
                FuyutsuiKeymapConverter.UpdateResult? keymapResult = null;
                if (File.Exists(classMacrosPath))
                {
                    keymapResult = selectedClassId is not null && !macrosOnly
                        ? new FuyutsuiKeymapConverter.UpdateResult(classMacrosPath, [], [])
                        : FuyutsuiKeymapConverter.UpdateFromClassMacros(classMacrosPath, keymapDirectory, selectedClassId);
                }

                var addonSync = string.IsNullOrWhiteSpace(savedAddonFilePath)
                    ? syncService.SynchronizeAll()
                    : syncService.SynchronizeFile(savedAddonFilePath);
                return new ProjectConfigUpdateResult(profile, configResult, keymapResult, addonSync);
            });

            if (_shutdownStarted)
            {
                throw new OperationCanceledException("程序正在关闭。");
            }

            if (SameAddon(profile, _editorProfile)) _moduleEditor.ReloadCatalogs();
            AppendLog($"已从项目 {profile.AddonName} 更新配置: {result.Config.UpdatedFiles.Count} 个文件 ← {result.Config.ClassDirectory}");
            foreach (var warning in result.Config.Warnings.Take(20))
            {
                AppendLog($"配置警告: {warning}");
            }

            if (result.Keymap is { } keymap)
            {
                AppendLog($"已从 classmacros 更新 keymap: {keymap.UpdatedFiles.Count} 个文件 ← {keymap.ClassMacrosPath}");
                foreach (var warning in keymap.Warnings.Take(20))
                {
                    AppendLog($"keymap 警告: {warning}");
                }
            }
            else
            {
                AppendLog($"项目 {profile.AddonName} 中未找到 core\\classmacros.lua，已跳过 keymap 更新");
            }

            LogAddonSyncResult(
                string.IsNullOrWhiteSpace(savedAddonFilePath) ? "游戏插件全量同步" : "游戏插件文件同步",
                result.AddonSync);

            if (_runtimeSession.IsRunning && SameAddon(profile, _activeProfile.Current))
            {
                AppendLog("配置已更新, 重新启动运行");
                await StartOrRestartRuntimeAsync(restart: true, waitForConfigUpdates: false);
            }

            if (_shutdownStarted)
            {
                throw new OperationCanceledException("程序正在关闭。");
            }

            return result;
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private void ShowProjectConfigUpdateResult(ProjectConfigUpdateResult result)
    {
        var warningCount = result.Config.Warnings.Count + (result.Keymap?.Warnings.Count ?? 0);
        var warningText = warningCount == 0
            ? string.Empty
            : $"\n转换警告 {warningCount} 条（详见日志）。";
        var keymapText = result.Keymap is { } keymap
            ? $"\nkeymap: {keymap.UpdatedFiles.Count} 个文件"
            : "\nkeymap: 未更新（缺少 classmacros.lua）";
        var syncIssue = DescribeAddonSyncIssue(result.AddonSync);
        var syncText = syncIssue is null
            ? $"\n游戏插件: 已复制 {result.AddonSync.CopiedFiles.Count}，哈希相同 {result.AddonSync.SkippedFiles.Count}\n{result.AddonSync.TargetRoot}"
            : $"\n游戏插件: {syncIssue}";

        if (SameAddon(result.Profile, _editorProfile))
        {
            var statusText = syncIssue is null && warningCount == 0
                ? $"已更新 {result.Config.UpdatedFiles.Count} 个配置文件，并完成游戏同步"
                : $"配置已更新；{syncIssue ?? $"存在 {warningCount} 条转换警告"}";
            _generalSettings.UpdateConfigSyncStatus(
                statusText,
                syncIssue is null && warningCount == 0 ? UiTheme.Success : UiTheme.Warning);
        }

        if (syncIssue is not null || warningCount > 0)
        {
            UiContentDialog.Show(
                $"已从项目 {result.Profile.AddonName} 更新 {result.Config.UpdatedFiles.Count} 个职业配置。{keymapText}{syncText}{warningText}",
                "更新配置",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        else
        {
            _statusForm.ShowToast(
                $"已更新 {result.Profile.AddonName} 配置（{result.Config.UpdatedFiles.Count} 个文件）并同步插件",
                UiToastKind.Success);
        }
    }

    private void LogAddonSyncResult(string operation, FuyutsuiAddonSyncResult result)
    {
        foreach (var notice in result.Notices)
        {
            AppendLog($"{operation}: {notice}");
        }
        foreach (var warning in result.Warnings)
        {
            AppendLog($"{operation}: {warning}");
        }

        if (!result.TargetFound)
        {
            AppendLog($"{operation}: {result.SkippedReason}");
            return;
        }

        AppendLog(
            $"{operation}: 已复制 {result.CopiedFiles.Count}，哈希相同 {result.SkippedFiles.Count} → {result.TargetRoot}");
        foreach (var failure in result.Failures.Take(20))
        {
            AppendLog($"插件同步失败: {failure.RelativePath}: {failure.Message}");
        }

        if (result.Failures.Count > 20)
        {
            AppendLog($"插件同步另有 {result.Failures.Count - 20} 个失败文件未展开。");
        }
    }

    private static string? DescribeAddonSyncIssue(FuyutsuiAddonSyncResult result)
    {
        if (!result.TargetFound)
        {
            return string.Join("；", result.Warnings.Append(result.SkippedReason)
                .Where(message => !string.IsNullOrWhiteSpace(message)));
        }

        if (result.Failures.Count == 0)
        {
            return result.Warnings.Count == 0 ? null : string.Join("；", result.Warnings);
        }

        var first = result.Failures[0];
        var failureText = result.Failures.Count == 1
            ? $"{first.RelativePath}: {first.Message}"
            : $"{result.Failures.Count} 个文件同步失败；首个失败为 {first.RelativePath}: {first.Message}";
        return result.Warnings.Count == 0
            ? failureText
            : string.Join("；", result.Warnings.Append(failureText));
    }

    private void ApplyInitialOptions()
    {
        var cachedToggleKey = _uiCache.ToggleKey?.Trim();
        var initialToggleKey = !string.IsNullOrWhiteSpace(cachedToggleKey)
            ? cachedToggleKey
            : _initialOptions.ToggleKey.Trim();
        initialToggleKey = string.IsNullOrWhiteSpace(initialToggleKey) ? "XBUTTON2" : initialToggleKey;
        _toggleKeyName = IsUnsupportedToggleKey(initialToggleKey) ? "XBUTTON2" : initialToggleKey;
        _selectedModuleId = string.IsNullOrWhiteSpace(_uiCache.SelectedModuleId)
            ? null
            : _uiCache.SelectedModuleId.Trim();
        SetToggleKeyButtonText();
        _generalSettings.SelectedSendModeIndex = _initialOptions.Mode switch
        {
            SendMode.Click => 1,
            SendMode.Hold => 2,
            _ => 0
        };
        _generalSettings.SelectedCaptureMethodIndex = ParseCaptureMethod(_uiCache.CaptureMethod) switch
        {
            CaptureMethod.ScreenCopy => 1,
            _ => 0
        };
        _generalSettings.ScanIntervalSlider.Value = ReadCachedInterval(
            _uiCache.ScanIntervalMs,
            _initialOptions.ScanInterval,
            _generalSettings.ScanIntervalSlider);
        _generalSettings.LogicIntervalSlider.Value = ReadCachedInterval(
            _uiCache.LogicIntervalMs,
            _initialOptions.LogicInterval,
            _generalSettings.LogicIntervalSlider);
        RefreshModuleSelector(_lastSnapshot, forceRefresh: false);
    }

    private void WireSettingEvents()
    {
        _generalSettings.SendModeChanged += index =>
        {
            _statusForm.ShowToast($"发送模式已切换为「{ModeLabel(ReadMode())}」", UiToastKind.Info);
            HandleSettingCommitted(this, EventArgs.Empty);
        };
        _generalSettings.CaptureMethodChanged += _ => HandleCaptureMethodChanged(this, EventArgs.Empty);
        _generalSettings.PerformanceIntervalChanged += () => HandlePerformanceSettingChanged(this, EventArgs.Empty);
        _generalSettings.ModuleComboBox.SelectedIndexChanged += HandleModuleSelectionChanged;
    }

    private async void HandleCaptureMethodChanged(object? sender, EventArgs e)
    {
        var method = ReadCaptureMethod();
        _uiCache.CaptureMethod = method.ToString();
        SaveUiCache();
        _statusForm.ShowToast($"画面捕获已切换为「{CaptureMethodLabel(method)}」", UiToastKind.Info);
        if (method == CaptureMethod.WindowsGraphicsCapture)
        {
            await EnsureBorderlessCaptureAccessAsync();
        }

        await RestartRuntimeAfterSettingChangeAsync();
    }

    private async Task EnsureBorderlessCaptureAccessAsync()
    {
        if (_borderlessCaptureAccessRequested)
        {
            return;
        }

        _borderlessCaptureAccessRequested = true;
        var result = await BorderlessCaptureAccess.RequestAsync();
        AppendLog(result.Message);
    }

    private async void HandleSettingCommitted(object? sender, EventArgs e)
    {
        await RestartRuntimeAfterSettingChangeAsync();
    }

    private async void HandlePerformanceSettingChanged(object? sender, EventArgs e)
    {
        SaveUiCache();
        await RestartRuntimeAfterSettingChangeAsync();
    }

    private async Task StartRuntimeAsync()
    {
        if (_runtimeSession.IsRunning)
        {
            return;
        }

        await StartOrRestartRuntimeAsync(restart: false);
    }

    private async Task<bool> StartOrRestartRuntimeAsync(
        bool restart,
        bool waitForConfigUpdates = true)
    {
        if (_shutdownStarted)
        {
            return false;
        }

        var options = BuildOptions();
        if (!ValidateRuntimeOptions(options))
        {
            return false;
        }

        var requestVersion = Interlocked.Increment(ref _runtimeRequestVersion);

        try
        {
            if (waitForConfigUpdates)
            {
                await WaitForPendingConfigUpdatesAsync();
                if (_shutdownStarted || requestVersion != Volatile.Read(ref _runtimeRequestVersion))
                {
                    return false;
                }
            }

            if (restart)
            {
                await _runtimeSession.RestartAsync(options, requestVersion);
            }
            else
            {
                await _runtimeSession.StartAsync(options, requestVersion);
            }
        }
        catch (Exception ex)
        {
            if (_shutdownStarted || requestVersion != Volatile.Read(ref _runtimeRequestVersion))
            {
                return false;
            }

            var operation = restart ? "重启" : "启动";
            UiContentDialog.Show(ex.Message, $"{operation}失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            AppendLog($"{operation}失败: {ex.Message}");
            SetRuntimeControls(running: _runtimeSession.IsRunning);
            return false;
        }

        if (_shutdownStarted || requestVersion != Volatile.Read(ref _runtimeRequestVersion))
        {
            return false;
        }

        if (!_runtimeSession.IsRunning)
        {
            SetRuntimeControls(running: false);
            return false;
        }

        ResetRuntimeLogState();
        SetRuntimeControls(running: true);
        AppendLog(
            $"运行已{(restart ? "重启" : "启动")}: " +
            $"{_processLocator.DescribeConfiguredPaths()} / {options.ToggleKey} / {ModeLabel(options.Mode)} / " +
            $"{CaptureMethodLabel(options.CaptureMethod)} / " +
            $"扫描 {options.ScanInterval.TotalMilliseconds:0} ms / " +
            $"计算 {options.LogicInterval.TotalMilliseconds:0} ms");
        return true;
    }

    private bool ValidateRuntimeOptions(AppOptions options)
    {
        if (IsUnsupportedToggleKey(options.ToggleKey))
        {
            UiContentDialog.Show("触发键不支持 ALT，请选择其他按键。", AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        if (_triggerKeyState.ResolveVirtualKey(options.ToggleKey) is null)
        {
            UiContentDialog.Show($"无法识别触发键: {options.ToggleKey}", AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        return true;
    }

    private void ResetRuntimeLogState() => _snapshotLogs.Reset();

    private async Task RestartRuntimeFromEditorAsync()
    {
        var editedProfile = _editorProfile;
        var hadDeferredImport = Workspace(editedProfile).NeedsImport;
        await TryResumeDeferredImportAsync(editedProfile);
        if (!SameAddon(editedProfile, _activeProfile.Current)) return;
        if (hadDeferredImport) return;
        RefreshModuleSelector(_lastSnapshot, forceRefresh: false);
        RefreshDefaultModuleSelector();
        if (!_runtimeSession.HasSession)
        {
            return;
        }

        AppendLog("模块已变更, 重新启动运行");
        await StartOrRestartRuntimeAsync(restart: true);
    }

    private void ToggleEnabled()
    {
        if (!_runtimeSession.IsRunning)
        {
            return;
        }

        _runtimeSession.ToggleEnabled();
    }

    private AppOptions BuildOptions()
    {
        var toggleKey = string.IsNullOrWhiteSpace(_toggleKeyName)
            ? "XBUTTON2"
            : _toggleKeyName.Trim();

        return _initialOptions with
        {
            ToggleKey = toggleKey,
            Mode = ReadMode(),
            ModuleId = _selectedModuleId,
            CaptureMethod = ReadCaptureMethod(),
            ScanInterval = ReadInterval(_generalSettings.ScanIntervalSlider),
            LogicInterval = ReadInterval(_generalSettings.LogicIntervalSlider)
        };
    }

    private SendMode ReadMode()
    {
        return _generalSettings.SelectedSendModeIndex switch
        {
            1 => SendMode.Click,
            2 => SendMode.Hold,
            _ => SendMode.Switch
        };
    }

    private void HandleSnapshotUpdated(long sessionId, RenderSnapshot snapshot)
    {
        if (_runtimeSession.CurrentSessionId != sessionId) return;
        // 日志不经过显示邮箱，短暂的失败和规则切换不会被合并丢失。
        foreach (var message in _snapshotLogs.Read(sessionId, snapshot))
            PostToUi(() => AppendLog(message));
        _snapshots.Publish((sessionId, snapshot));
    }

    private void HandleRuntimeFailed(long sessionId, Exception exception)
    {
        PostToUi(() =>
        {
            if (_runtimeSession.CurrentSessionId != sessionId)
            {
                return;
            }

            AppendLog($"运行异常: {exception.Message}");
            foreach (var titleLabel in _titleLabels)
            {
                titleLabel.ForeColor = UiTheme.Danger;
            }
            SetRuntimeControls(running: false);
        });
    }

    private void HandleRuntimeStopped(long sessionId)
    {
        PostToUi(() =>
        {
            if (_runtimeSession.CurrentSessionId == sessionId)
            {
                SetRuntimeControls(running: false);
            }
        });
    }

    private void ApplySnapshot(RenderSnapshot snapshot)
    {
        using var measurement = RuntimeMetrics.Measure("ui");
        var previous = _lastSnapshot;
        _lastSnapshot = snapshot;
        _runtimeSession.SetVolumeObservation(_statusForm.ObservesVolume);

        if (previous?.ClassId != snapshot.ClassId || previous?.Enabled != snapshot.Enabled)
            UpdateHeaderIconColor(snapshot.ClassId, snapshot.Enabled);
        if (previous?.Enabled != snapshot.Enabled)
        {
            UpdateLogicStatusLabel(snapshot.Enabled);
            UpdateProfileButtons();
            foreach (var enableButton in _enableButtons)
            {
                enableButton.IconName = snapshot.Enabled ? "stop-fill" : "play-fill";
                _settingsToolTip.SetToolTip(enableButton, snapshot.Enabled ? "关闭" : "开启");
            }
            UpdateTrayToggleMenuItem(running: true);
        }

        RefreshModuleSelector(snapshot, forceRefresh: false);
        _statusForm.ApplySnapshot(snapshot);
    }

    private void RefreshModuleSelector(RenderSnapshot? snapshot, bool forceRefresh)
    {
        if (_generalSettings is null)
        {
            return;
        }

        var moduleCombo = _generalSettings.ModuleComboBox;
        var hasValidState = snapshot?.State?.GetBool("有效性") == true;
        var (classId, specId, partyType, heroTalent, filterText) = GetModuleFilter(snapshot, hasValidState);
        var signature = $"{_activeProfile.Current.AddonName}:{_moduleStore.Generation}:{hasValidState}:{classId}:{specId}:{partyType}:{heroTalent}:{_selectedModuleId}";
        if (!forceRefresh && signature == _lastModuleSelectorSignature) return;
        var modules = !hasValidState ? _moduleStore.GetModules()
            : _moduleStore.FindMatches(classId, specId, partyType, heroTalent);

        _lastModuleSelectorSignature = signature;

        _suppressModuleSelectionChanged = true;
        try
        {
            moduleCombo.BeginUpdate();
            try
            {
                moduleCombo.Items.Clear();
                moduleCombo.Items.Add(ModuleSelectionOption.Auto);
                foreach (var module in modules)
                {
                    moduleCombo.Items.Add(new ModuleSelectionOption(module.Id, ModuleDisplay.FormatListItem(module)));
                }

                var selectedIndex = 0;
                var selectedModuleVisible = string.IsNullOrWhiteSpace(_selectedModuleId);
                if (!string.IsNullOrWhiteSpace(_selectedModuleId))
                {
                    for (var i = 1; i < moduleCombo.Items.Count; i++)
                    {
                        if (moduleCombo.Items[i] is ModuleSelectionOption option
                            && string.Equals(option.ModuleId, _selectedModuleId, StringComparison.OrdinalIgnoreCase))
                        {
                            selectedIndex = i;
                            selectedModuleVisible = true;
                            break;
                        }
                    }
                }

                moduleCombo.SelectedIndex = selectedIndex;
                var countText = selectedModuleVisible
                    ? $"可选 {modules.Count} 个"
                    : $"可选 {modules.Count} 个 · 已选不匹配";
                _generalSettings.UpdateModuleStatus(filterText, countText, hasValidState, !selectedModuleVisible);
            }
            finally
            {
                moduleCombo.EndUpdate();
            }
        }
        finally
        {
            _suppressModuleSelectionChanged = false;
        }
    }

    private static (int? ClassId, int? SpecId, int? PartyType, int? HeroTalent, string Text) GetModuleFilter(
        RenderSnapshot? snapshot,
        bool hasValidState)
    {
        if (!hasValidState || snapshot?.State is null)
        {
            return (null, null, null, null, "筛选: 等待游戏状态，暂时显示全部模块");
        }

        var partyType = snapshot.State.GetInt("队伍类型");
        var heroTalent = snapshot.State.GetInt("英雄天赋");
        return (
            snapshot.ClassId,
            snapshot.SpecId,
            partyType,
            heroTalent,
            $"筛选: {ModuleDisplay.FormatState(snapshot)}");
    }

    private async void HandleModuleSelectionChanged(object? sender, EventArgs e)
    {
        if (_suppressModuleSelectionChanged)
        {
            return;
        }

        var option = _generalSettings.ModuleComboBox.SelectedItem as ModuleSelectionOption ?? ModuleSelectionOption.Auto;
        await SelectModuleAsync(option.ModuleId, option.Text, refreshSelector: false);
    }

    private async Task SelectModuleAsync(string? moduleId, string displayText, bool refreshSelector)
    {
        if (string.Equals(_selectedModuleId, moduleId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedModuleId = moduleId;
        SaveUiCache();
        if (refreshSelector)
        {
            RefreshModuleSelector(_lastSnapshot, forceRefresh: true);
        }

        AppendLog($"模块选择: {displayText}");
        _statusForm.ShowToast($"当前模块：{displayText}", UiToastKind.Info);
        await RestartRuntimeAfterSettingChangeAsync();
    }

    private void ResetDefaultClassOptions()
    {
        var classCombo = _generalSettings.DefaultClassComboBox;
        classCombo.Items.Clear();
        classCombo.Items.Add(new DefaultFilterOption("职业：任意", null));
        foreach (var item in ClassNames.GetClasses())
        {
            if (!File.Exists(Path.Combine(_activeProfile.Current.AddonRoot, "class",
                    ClassNames.GetConfigFileName(item.Id) + ".lua"))) continue;
            classCombo.Items.Add(new DefaultFilterOption($"职业：{item.Name}", item.Id));
        }

        classCombo.SelectedIndex = 0;
    }

    private void ResetDefaultSpecOptions(int? classId)
    {
        var specCombo = _generalSettings.DefaultSpecComboBox;
        var heroCombo = _generalSettings.DefaultHeroTalentComboBox;
        specCombo.Items.Clear();
        if (_activeProfile.Current.AddonName.Equals("Shingen", StringComparison.OrdinalIgnoreCase))
        {
            specCombo.Items.Add(new DefaultFilterOption("职业配置", null));
            specCombo.SelectedIndex = 0;
            specCombo.Visible = false;
            heroCombo.Visible = false;
            return;
        }
        specCombo.Visible = true;
        heroCombo.Visible = true;
        specCombo.Items.Add(new DefaultFilterOption("专精：任意", null));
        if (classId is not null)
        {
            foreach (var item in ClassNames.GetSpecs(classId.Value))
            {
                specCombo.Items.Add(new DefaultFilterOption($"专精：{item.Name}", item.Id));
            }
        }

        specCombo.SelectedIndex = 0;
    }

    private void ResetDefaultHeroTalentOptions(int? classId, int? specId)
    {
        var heroCombo = _generalSettings.DefaultHeroTalentComboBox;
        heroCombo.Items.Clear();
        heroCombo.Items.Add(new DefaultFilterOption("英雄天赋：任意", null));
        if (classId is not null && specId is not null)
        {
            foreach (var item in ClassNames.GetHeroTalents(classId.Value, specId.Value))
            {
                heroCombo.Items.Add(new DefaultFilterOption($"英雄天赋：{item.Name}", item.Id));
            }
        }

        heroCombo.SelectedIndex = 0;
    }

    private void ResetDefaultPartyTypeOptions()
    {
        var partyCombo = _generalSettings.DefaultPartyTypeComboBox;
        partyCombo.Items.Clear();
        partyCombo.Items.AddRange(
        [
            new DefaultPartyTypeOption("队伍类型：任意", null),
            new DefaultPartyTypeOption("队伍类型：单人", "0"),
            new DefaultPartyTypeOption("队伍类型：团队", "1-40"),
            new DefaultPartyTypeOption("队伍类型：队伍", "46")
        ]);
        partyCombo.SelectedIndex = 0;
    }

    private void RefreshDefaultModuleSelector()
    {
        if (_generalSettings is null)
        {
            return;
        }

        var moduleCombo = _generalSettings.DefaultModuleComboBox;
        var setButton = _generalSettings.SetDefaultModuleButton;
        var classId = ReadDefaultFilterValue(_generalSettings.DefaultClassComboBox);
        var specId = ReadDefaultFilterValue(_generalSettings.DefaultSpecComboBox);
        var heroTalent = ReadDefaultFilterValue(_generalSettings.DefaultHeroTalentComboBox);
        var partyType = ReadDefaultPartyTypeValue();
        var currentDefault = (_uiCache.DefaultModules ?? [])
            .LastOrDefault(selection => selection.HasSameFilter(classId, specId, partyType, heroTalent));
        var modules = _moduleStore.GetModules()
            .Where(module => ModuleMatchesDefaultFilter(module.Match, classId, specId, partyType, heroTalent))
            .ToList();

        moduleCombo.BeginUpdate();
        try
        {
            moduleCombo.Items.Clear();
            foreach (var module in modules)
            {
                var isCurrentDefault = string.Equals(
                    module.Id,
                    currentDefault?.ModuleId,
                    StringComparison.OrdinalIgnoreCase);
                var text = ModuleDisplay.FormatListItem(module)
                    + (isCurrentDefault ? "（当前默认）" : string.Empty);
                moduleCombo.Items.Add(new DefaultModuleOption(module.Id, text));
            }

            if (moduleCombo.Items.Count == 0)
            {
                moduleCombo.Items.Add(DefaultModuleOption.Empty);
                moduleCombo.SelectedIndex = 0;
                setButton.Enabled = false;
                return;
            }

            var selectedIndex = 0;
            if (currentDefault is not null)
            {
                for (var i = 0; i < moduleCombo.Items.Count; i++)
                {
                    if (moduleCombo.Items[i] is DefaultModuleOption option
                        && string.Equals(option.ModuleId, currentDefault.ModuleId, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = i;
                        break;
                    }
                }
            }

            moduleCombo.SelectedIndex = selectedIndex;
            setButton.Enabled = true;
        }
        finally
        {
            moduleCombo.EndUpdate();
        }
    }

    private static bool ModuleMatchesDefaultFilter(
        ModuleMatch match,
        int? classId,
        int? specId,
        string? partyType,
        int? heroTalent)
    {
        if (classId is not null && match.ClassId is not null && match.ClassId != classId)
        {
            return false;
        }

        if (specId is not null && match.SpecId is not null && match.SpecId != specId)
        {
            return false;
        }

        if (heroTalent is not null && match.HeroTalent is not null && match.HeroTalent != heroTalent)
        {
            return false;
        }

        var normalizedFilter = ModuleMatch.NormalizePartyTypeValue(partyType);
        var normalizedMatch = ModuleMatch.NormalizePartyTypeValue(match.PartyType);
        return normalizedFilter is null
            || normalizedMatch is null
            || string.Equals(normalizedFilter, normalizedMatch, StringComparison.OrdinalIgnoreCase);
    }

    private async void HandleSetDefaultModuleClick(object? sender, EventArgs e)
    {
        if (_generalSettings.DefaultModuleComboBox.SelectedItem is not DefaultModuleOption { ModuleId: not null } option)
        {
            return;
        }

        var classId = ReadDefaultFilterValue(_generalSettings.DefaultClassComboBox);
        var specId = ReadDefaultFilterValue(_generalSettings.DefaultSpecComboBox);
        var heroTalent = ReadDefaultFilterValue(_generalSettings.DefaultHeroTalentComboBox);
        var partyType = ReadDefaultPartyTypeValue();
        _uiCache.DefaultModules ??= [];
        _uiCache.DefaultModules.RemoveAll(
            selection => selection.HasSameFilter(classId, specId, partyType, heroTalent));
        _uiCache.DefaultModules.Add(new DefaultModuleSelection
        {
            ClassId = classId,
            SpecId = specId,
            HeroTalent = heroTalent,
            PartyType = partyType,
            ModuleId = option.ModuleId
        });
        SaveUiCache();
        RefreshDefaultModuleSelector();
        AppendLog($"默认模块: {option.Text}");
        _statusForm.ShowToast($"已保存默认模块：{option.Text.Replace("（当前默认）", string.Empty)}", UiToastKind.Success);

        if (_runtimeSession.HasSession)
        {
            AppendLog("默认模块已变更, 重新启动运行");
            await StartOrRestartRuntimeAsync(restart: true);
        }
    }

    private static int? ReadDefaultFilterValue(UiDropDown comboBox)
        => comboBox.SelectedItem is DefaultFilterOption option ? option.Value : null;

    private string? ReadDefaultPartyTypeValue()
        => _generalSettings.DefaultPartyTypeComboBox.SelectedItem is DefaultPartyTypeOption option ? option.Value : null;

    private async Task RestartRuntimeAfterSettingChangeAsync()
    {
        var options = BuildOptions();
        if (_runtimeSession.IsRunning && options == _runtimeSession.CurrentOptions)
        {
            return;
        }

        AppendLog("设置已变更, 重新启动运行");
        await StartOrRestartRuntimeAsync(restart: _runtimeSession.HasSession);
    }

    private void SetRuntimeControls(bool running)
    {
        if (!running)
        {
            // 运行时停掉后不再扫描：保留最后职业色，开启态强制关闭。
            UpdateHeaderIconColor(_lastSnapshot?.ClassId, enabled: false);
            UpdateLogicStatusLabel(enabled: false);
        }

        foreach (var enableButton in _enableButtons)
        {
            enableButton.Enabled = running;
        }

        UpdateTrayToggleMenuItem(running);
    }

    private void UpdateLogicStatusLabel(bool enabled)
    {
        foreach (var statusLabel in _runtimeStatusLabels)
        {
            statusLabel.Text = string.Empty;
        }
        foreach (var titleLabel in _titleLabels)
        {
            titleLabel.ForeColor = enabled ? UiTheme.Accent : UiTheme.Text;
        }
    }

    private void PostToUi(Action action)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
                // Form is closing.
            }

            return;
        }

        action();
    }

    private void AppendLog(string message)
    {
        _statusForm.AppendLog(message);
    }

    private void BeginCaptureToggleKey()
    {
        ShowSettingsView();

        if (_isCapturingToggleKey)
        {
            return;
        }

        _isCapturingToggleKey = true;
        _generalSettings.SetToggleKeyVisual("请按任意键… (Esc 取消)", capturing: true);
        ActiveControl = null;
        _gamepadCaptureTimer.Start();
    }

    private void HandleGamepadCaptureTick(object? sender, EventArgs e)
    {
        if (!_isCapturingToggleKey)
        {
            _gamepadCaptureTimer.Stop();
            return;
        }

        foreach (var keyName in WindowsTriggerKeyState.GamepadKeyNames)
        {
            var virtualKey = _triggerKeyState.ResolveVirtualKey(keyName);
            if (virtualKey is not null && _triggerKeyState.Read(virtualKey.Value).IsDown)
            {
                _isCapturingToggleKey = false;
                _gamepadCaptureTimer.Stop();
                _toggleKeyName = keyName;
                SetToggleKeyButtonText();
                SaveUiCache();
                AppendLog($"已录入触发键: {_toggleKeyName}");
                _statusForm.ShowToast($"触发键已更新为 {_toggleKeyName}", UiToastKind.Success);
                HandleSettingCommitted(this, EventArgs.Empty);
                return;
            }
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_isCapturingToggleKey)
        {
            return TryHandleCapturedKey(keyData & Keys.KeyCode);
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool TryHandleCapturedKey(Keys key)
    {
        if (key is Keys.Escape)
        {
            _isCapturingToggleKey = false;
            _gamepadCaptureTimer.Stop();
            SetToggleKeyButtonText();
            AppendLog("已取消按键录入");
            _statusForm.ShowToast("已取消触发键录入", UiToastKind.Info);
            return true;
        }

        if (IsUnsupportedToggleKey(key.ToString()))
        {
            _generalSettings.SetToggleKeyVisual("ALT 不支持", capturing: false, error: true);
            AppendLog("触发键不支持 ALT, 请重试");
            _statusForm.ShowToast("触发键不支持 ALT，请选择其他按键", UiToastKind.Warning);
            _ = ResetCaptureButtonTextAsync();
            _isCapturingToggleKey = false;
            _gamepadCaptureTimer.Stop();
            return true;
        }

        var keyName = TryMapKeyToHotkey(key);
        if (keyName is null)
        {
            _generalSettings.SetToggleKeyVisual("按键不支持", capturing: false, error: true);
            AppendLog("该按键暂不支持, 请重试");
            _statusForm.ShowToast("该按键暂不支持，请重新录制", UiToastKind.Warning);
            _ = ResetCaptureButtonTextAsync();
            _isCapturingToggleKey = false;
            _gamepadCaptureTimer.Stop();
            return true;
        }

        _isCapturingToggleKey = false;
        _gamepadCaptureTimer.Stop();
        _toggleKeyName = keyName;
        SetToggleKeyButtonText();
        SaveUiCache();
        AppendLog($"已录入触发键: {_toggleKeyName}");
        _statusForm.ShowToast($"触发键已更新为 {_toggleKeyName}", UiToastKind.Success);
        HandleSettingCommitted(this, EventArgs.Empty);
        return true;
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (!_isCapturingToggleKey)
        {
            return false;
        }

        const int WmXButtonDown = 0x020B;
        const int WmKeyDown = 0x0100;
        const int WmSysKeyDown = 0x0104;
        if (m.Msg is WmKeyDown or WmSysKeyDown)
        {
            return TryHandleCapturedKey((Keys)(int)m.WParam);
        }

        if (m.Msg != WmXButtonDown)
        {
            return false;
        }

        var xButton = (((int)m.WParam) >> 16) & 0xFFFF;
        var keyName = xButton switch
        {
            1 => "XBUTTON1",
            2 => "XBUTTON2",
            _ => null
        };

        if (keyName is null)
        {
            return false;
        }

        _isCapturingToggleKey = false;
        _gamepadCaptureTimer.Stop();
        _toggleKeyName = keyName;
        SetToggleKeyButtonText();
        SaveUiCache();
        AppendLog($"已录入触发键: {_toggleKeyName}");
        _statusForm.ShowToast($"触发键已更新为 {_toggleKeyName}", UiToastKind.Success);
        HandleSettingCommitted(this, EventArgs.Empty);
        return true;
    }

    private void ApplyCachedWindowState()
    {
        MigrateMainBarWindowSizeIfNeeded();

        var cachedLayout = ParseMainWindowLayout(_uiCache.MainWindowLayout);
        SetMainWindowLayout(cachedLayout, persist: false);
        _closeButtonBehavior = ParseCloseButtonBehavior(_uiCache.CloseButtonBehavior);
        UpdateCloseBehaviorButtons();

        var cachedBounds = GetCachedMainWindowBounds(cachedLayout) ?? _uiCache.MainWindowBounds;
        if (!TryApplyCachedMainWindowBounds(cachedBounds)
            && _uiCache.MainWindowLocation is { } mainLocation)
        {
            var restoredBounds = new Rectangle(mainLocation.X, mainLocation.Y, Width, Height);
            if (UiCacheStore.IsBoundsVisible(restoredBounds))
            {
                StartPosition = FormStartPosition.Manual;
                Location = new Point(mainLocation.X, mainLocation.Y);
            }
        }

        _statusForm.ApplyCachedBounds(_uiCache.SettingsWindowBounds);
        _statusForm.ApplyCachedPage(_uiCache.SelectedSettingsPage);
        _statusForm.ApplyCachedSidebar(_uiCache.SettingsSidebarWidth, _uiCache.SettingsSidebarCollapsed);
    }

    private void MigrateMainBarWindowSizeIfNeeded()
    {
        if (_uiCache.MainBarSizeVersion >= MainBarSizeVersion)
        {
            return;
        }

        // 顶栏默认宽度从 680 缩到 476 后，旧缓存尺寸会盖住新默认值；只缩窄长边，保留位置与短边。
        ScaleMainBarLongEdge(_uiCache.HorizontalMainWindowBounds, vertical: false);
        ScaleMainBarLongEdge(_uiCache.VerticalMainWindowBounds, vertical: true);
        var legacyLayout = ParseMainWindowLayout(_uiCache.MainWindowLayout);
        ScaleMainBarLongEdge(_uiCache.MainWindowBounds, vertical: legacyLayout == MainWindowLayout.Vertical);
        _uiCache.MainBarSizeVersion = MainBarSizeVersion;
    }

    private static void ScaleMainBarLongEdge(WindowBounds? bounds, bool vertical)
    {
        if (bounds is null)
        {
            return;
        }

        if (vertical)
        {
            bounds.Height = Math.Max(
                MinimumMainBarLongEdge,
                (int)Math.Round(bounds.Height * 0.7));
        }
        else
        {
            bounds.Width = Math.Max(
                MinimumMainBarLongEdge,
                (int)Math.Round(bounds.Width * 0.7));
        }
    }

    private void SaveUiCache()
    {
        var latestCache = UiCacheStore.Load();
        _uiCache.ModuleRulesGridColumns = latestCache.ModuleRulesGridColumns;
        _uiCache.ColumnWidths = latestCache.ColumnWidths;
        _uiCache.ConditionEditorWindowSize = latestCache.ConditionEditorWindowSize;
        _uiCache.UnitEditorWindowSize = latestCache.UnitEditorWindowSize;
        _uiCache.FormulaEditorWindowSize = latestCache.FormulaEditorWindowSize;
        _uiCache.RuleTextEditorWindowSize = latestCache.RuleTextEditorWindowSize;
        _uiCache.ConditionEditorWindowLocation = latestCache.ConditionEditorWindowLocation;
        _uiCache.UnitEditorWindowLocation = latestCache.UnitEditorWindowLocation;
        _uiCache.FormulaEditorWindowLocation = latestCache.FormulaEditorWindowLocation;
        _uiCache.RuleTextEditorWindowLocation = latestCache.RuleTextEditorWindowLocation;

        var currentBounds = CapturePersistableMainWindowBounds();
        _uiCache.MainWindowBounds = currentBounds;
        SetCachedMainWindowBounds(_mainWindowLayout, currentBounds);
        _uiCache.MainWindowLocation = new WindowLocation
        {
            X = Left,
            Y = Top
        };

        if (_statusForm.HasKnownBounds)
        {
            _uiCache.SettingsWindowBounds = _statusForm.GetCachedBounds();
        }

        _uiCache.SelectedSettingsPage = _statusForm.SelectedPageKey;
        _uiCache.SettingsSidebarWidth = _statusForm.SidebarExpandedWidth;
        _uiCache.SettingsSidebarCollapsed = _statusForm.SidebarCollapsed;

        _uiCache.MainWindowLayout = _mainWindowLayout.ToString();
        _uiCache.CloseButtonBehavior = _closeButtonBehavior.ToString();
        _uiCache.MainBarSizeVersion = MainBarSizeVersion;
        _uiCache.ToggleKey = _toggleKeyName;
        _uiCache.SelectedModuleId = _selectedModuleId;
        _uiCache.CaptureMethod = ReadCaptureMethod().ToString();
        _uiCache.ScanIntervalMs = _generalSettings.ScanIntervalSlider.Value;
        _uiCache.LogicIntervalMs = _generalSettings.LogicIntervalSlider.Value;
        UiCacheStore.Save(_uiCache);
    }

    private void ShowSettingsView()
    {
        RefreshModuleSelector(_lastSnapshot, forceRefresh: false);
        RefreshDefaultModuleSelector();
        _statusForm.ShowSettings(_lastSnapshot);
    }

    private void InitializeTrayIcon()
    {
        _trayMenu = new ContextMenuStrip
        {
            BackColor = UiTheme.SurfaceRaised,
            ForeColor = UiTheme.Text,
            Font = new Font(Font.FontFamily, 9.5F, FontStyle.Regular),
            Padding = new Padding(4),
            ShowImageMargin = false,
            ShowCheckMargin = false,
            DropShadowEnabled = true,
            Renderer = new TrayMenuRenderer()
        };
        _trayMenu.HandleCreated += (_, _) => UiTheme.ApplyFlyoutRoundedCorners(_trayMenu.Handle);

        ToolStripMenuItem CreateTrayMenuItem(string text)
        {
            return new ToolStripMenuItem(text)
            {
                AutoSize = false,
                Size = new Size(156, 38),
                Padding = new Padding(14, 0, 14, 0),
                ForeColor = UiTheme.Text
            };
        }

        var showMainMenuItem = CreateTrayMenuItem("主界面");
        showMainMenuItem.Click += (_, _) => ShowMainWindow();
        _trayToggleMenuItem = CreateTrayMenuItem("开启/关闭");
        _trayToggleMenuItem.Click += (_, _) => ToggleEnabled();
        var settingsMenuItem = CreateTrayMenuItem("设置");
        settingsMenuItem.Click += (_, _) => ShowSettingsView();
        _trayModuleMenuItem = CreateTrayMenuItem("模块");
        _trayModuleMenuItem.DropDownOpening += (_, _) => RefreshTrayModuleMenu();
        ConfigureTrayModuleDropDown();
        var exitMenuItem = CreateTrayMenuItem("退出");
        exitMenuItem.ForeColor = UiTheme.Danger;
        exitMenuItem.Click += (_, _) => RequestExit();
        _trayMenu.Items.AddRange(
            [showMainMenuItem, _trayToggleMenuItem, _trayModuleMenuItem, settingsMenuItem, exitMenuItem]);
        _trayMenu.Opening += (_, _) => UpdateTrayToggleMenuItem(_runtimeSession.IsRunning);
        UiTheme.ApplyControlRoundedRegion(_trayMenu, 10);

        _trayDefaultIcon = CreateTrayIcon(Color.White);
        _trayEnabledIcon = CreateTrayIcon(UiTheme.Success);

        _trayIcon = new NotifyIcon
        {
            Text = $"{AppInfo.AppName} - 已关闭",
            Icon = _trayDefaultIcon ?? Icon ?? SystemIcons.Application,
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowMainWindow();
            }
        };
    }

    private CaptureMethod ReadCaptureMethod()
        => _generalSettings.SelectedCaptureMethodIndex == 1
            ? CaptureMethod.ScreenCopy
            : CaptureMethod.WindowsGraphicsCapture;

    private static CaptureMethod ParseCaptureMethod(string? value)
        => Enum.TryParse<CaptureMethod>(value, ignoreCase: true, out var method)
            && Enum.IsDefined(method)
                ? method
                : CaptureMethod.WindowsGraphicsCapture;

    private static string CaptureMethodLabel(CaptureMethod method)
        => method == CaptureMethod.ScreenCopy ? "屏幕截图" : "Windows 图形捕获";

    private static TimeSpan ReadInterval(UiSlider slider)
        => TimeSpan.FromMilliseconds(slider.Value);

    private static int ReadCachedInterval(
        int? cachedMilliseconds,
        TimeSpan fallback,
        UiSlider slider)
    {
        var milliseconds = cachedMilliseconds ?? (int)Math.Round(fallback.TotalMilliseconds);
        return Math.Clamp(milliseconds, slider.Minimum, slider.Maximum);
    }

    private void ConfigureTrayModuleDropDown()
    {
        var dropDown = _trayModuleMenuItem.DropDown;
        dropDown.BackColor = UiTheme.SurfaceRaised;
        dropDown.ForeColor = UiTheme.Text;
        dropDown.Font = _trayMenu.Font;
        dropDown.Padding = new Padding(6);
        dropDown.Renderer = _trayMenu.Renderer;

        if (dropDown is ToolStripDropDownMenu menu)
        {
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = true;
        }
    }

    private void RefreshTrayModuleMenu()
    {
        foreach (var item in _trayModuleMenuItem.DropDownItems.Cast<ToolStripItem>().ToArray())
        {
            _trayModuleMenuItem.DropDownItems.Remove(item);
            item.Dispose();
        }

        var hasValidState = _lastSnapshot?.State?.GetBool("有效性") == true;
        var (classId, specId, partyType, heroTalent, _) = GetModuleFilter(_lastSnapshot, hasValidState);
        var modules = !hasValidState
            ? _moduleStore.GetModules()
            : _moduleStore.FindMatches(classId, specId, partyType, heroTalent);

        _trayModuleMenuItem.DropDownItems.Add(CreateTrayModuleChoiceItem(ModuleSelectionOption.Auto));
        foreach (var module in modules)
        {
            _trayModuleMenuItem.DropDownItems.Add(
                CreateTrayModuleChoiceItem(new ModuleSelectionOption(module.Id, module.Name)));
        }
    }

    private ToolStripMenuItem CreateTrayModuleChoiceItem(ModuleSelectionOption option)
    {
        var selected = string.Equals(_selectedModuleId, option.ModuleId, StringComparison.OrdinalIgnoreCase);
        var item = new ToolStripMenuItem(option.Text)
        {
            AutoSize = false,
            Size = new Size(260, 38),
            Padding = new Padding(14, 0, 14, 0),
            ForeColor = selected ? UiTheme.Accent : UiTheme.Text,
            Checked = selected,
            CheckOnClick = false
        };
        item.Click += async (_, _) => await SelectModuleAsync(option.ModuleId, option.Text, refreshSelector: true);
        return item;
    }

    private void ShowMainWindow()
    {
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }
        if (!Visible)
        {
            Show();
        }

        BringToFront();
        Activate();
    }

    private void MinimizeToTray()
    {
        CancelToggleKeyCapture();
        SaveUiCache();
        _statusForm.Hide();
        Hide();
    }

    private void RequestExit()
    {
        if (_shutdownStarted)
        {
            return;
        }

        _exitRequested = true;
        Close();
    }

    private void UpdateTrayToggleMenuItem(bool running)
    {
        if (_trayToggleMenuItem is null)
        {
            return;
        }

        var enabled = running && _lastSnapshot?.Enabled == true;
        _trayToggleMenuItem.Enabled = running;
        _trayToggleMenuItem.ForeColor = enabled ? UiTheme.Success : UiTheme.Text;

        if (_trayIconShowsEnabled == enabled)
        {
            return;
        }

        _trayIconShowsEnabled = enabled;
        _trayIcon.Icon = enabled
            ? _trayEnabledIcon ?? _trayDefaultIcon ?? Icon ?? SystemIcons.Application
            : _trayDefaultIcon ?? Icon ?? SystemIcons.Application;
        _trayIcon.Text = enabled ? $"{AppInfo.AppName} - 已开启" : $"{AppInfo.AppName} - 已关闭";
    }

    private Icon? CreateTrayIcon(Color color)
    {
        _headerIconMask ??= LoadHeaderIconMask();
        if (_headerIconMask is null)
        {
            return null;
        }

        using var tintedIcon = TintHeaderIcon(_headerIconMask, color);
        using var trayBitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(trayBitmap))
        {
            graphics.Clear(Color.Transparent);
            graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            graphics.DrawImage(tintedIcon, new Rectangle(0, 0, trayBitmap.Width, trayBitmap.Height));
        }

        var iconHandle = trayBitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(iconHandle);
            return (Icon)icon.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(iconHandle);
        }
    }

    private async Task ResetCaptureButtonTextAsync()
    {
        await Task.Delay(1000);
        if (!IsDisposed)
        {
            PostToUi(SetToggleKeyButtonText);
        }
    }

    private void CancelToggleKeyCapture()
    {
        _gamepadCaptureTimer.Stop();
        if (!_isCapturingToggleKey)
        {
            return;
        }

        _isCapturingToggleKey = false;
        SetToggleKeyButtonText();
    }

    private void SetToggleKeyButtonText()
    {
        _generalSettings.SetToggleKeyVisual(_toggleKeyName, capturing: false);
    }

    private string? TryMapKeyToHotkey(Keys key)
    {
        var keyName = key.ToString().ToUpperInvariant();
        if (IsUnsupportedToggleKey(keyName))
        {
            return null;
        }

        if (key is >= Keys.D0 and <= Keys.D9)
        {
            return ((char)('0' + (key - Keys.D0))).ToString();
        }

        if (key is >= Keys.NumPad0 and <= Keys.NumPad9)
        {
            return $"NUMPAD{key - Keys.NumPad0}";
        }

        return keyName switch
        {
            "OEMCOMMA" => ",",
            "OEMPERIOD" => ".",
            "OEMQUESTION" => "/",
            "OEMSEMICOLON" => ";",
            "OEMQUOTES" => "'",
            "OEMOPENBRACKETS" => "[",
            "OEMCLOSEBRACKETS" => "]",
            "OEMPLUS" => "=",
            "OEMMINUS" => "-",
            "OEMTILDE" => "`",
            "OEMBACKSLASH" => "\\",
            "DECIMAL" => "NUMPADDECIMAL",
            "ADD" => "NUMPADPLUS",
            "SUBTRACT" => "NUMPADMINUS",
            "MULTIPLY" => "NUMPADMULTIPLY",
            "DIVIDE" => "NUMPADDIVIDE",
            _ => _triggerKeyState.ResolveVirtualKey(keyName) is not null ? keyName : null
        };
    }

    private static bool IsUnsupportedToggleKey(string keyName)
    {
        var key = keyName.Trim().ToUpperInvariant();
        return key is "ALT" or "MENU" or "LMENU" or "RMENU";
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

    private sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
    {
        public TrayMenuRenderer()
            : base(new TrayMenuColorTable())
        {
            RoundedEdges = true;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(UiTheme.SurfaceRaised);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var bounds = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using var pen = new Pen(UiTheme.CardBorder);
            e.Graphics.DrawRectangle(pen, bounds);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.Height / 2;
            using var pen = new Pen(UiTheme.Divider, 1f);
            e.Graphics.DrawLine(pen, 10, y, Math.Max(10, e.Item.Width - 10), y);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected)
            {
                return;
            }

            var bounds = new Rectangle(3, 2, e.Item.Width - 6, e.Item.Height - 4);
            var isDanger = e.Item.ForeColor == UiTheme.Danger;
            var background = isDanger ? UiTheme.DangerSoft : Color.FromArgb(50, 54, 62);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path = UiTheme.CreateRoundedRectanglePath(bounds, 6))
            using (var brush = new SolidBrush(background))
            {
                e.Graphics.FillPath(brush, path);
            }

            var barH = Math.Min(16, Math.Max(8, bounds.Height - 10));
            var barRect = new Rectangle(bounds.Left + 2, bounds.Top + (bounds.Height - barH) / 2, 3, barH);
            using var barPath = UiTheme.CreateRoundedRectanglePath(barRect, 1);
            using var barBrush = new SolidBrush(isDanger ? UiTheme.Danger : UiTheme.Accent);
            e.Graphics.FillPath(barBrush, barPath);
        }
    }

    private sealed class TrayMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => UiTheme.SurfaceRaised;
        public override Color MenuItemSelected => UiTheme.Hover;
        public override Color MenuItemBorder => UiTheme.Border;
        public override Color ToolStripBorder => UiTheme.Border;
        public override Color ImageMarginGradientBegin => UiTheme.SurfaceRaised;
        public override Color ImageMarginGradientMiddle => UiTheme.SurfaceRaised;
        public override Color ImageMarginGradientEnd => UiTheme.SurfaceRaised;
    }

    private sealed class RotatableLabel : Label
    {
        private string _displayText = string.Empty;
        private bool _rotated;
        private bool _suppressBaseText;

        [System.ComponentModel.DesignerSerializationVisibility(
            System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Rotated
        {
            get => _rotated;
            set
            {
                if (_rotated == value)
                {
                    return;
                }

                _rotated = value;
                var size = Size;
                Size = new Size(size.Height, size.Width);
                base.Text = value ? string.Empty : _displayText;
                Invalidate();
            }
        }

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string Text
        {
            get => _suppressBaseText ? string.Empty : _displayText;
            set
            {
                _displayText = value ?? string.Empty;
                base.Text = _rotated ? string.Empty : _displayText;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!_rotated)
            {
                base.OnPaint(e);
                return;
            }

            _suppressBaseText = true;
            try
            {
                base.OnPaint(e);
            }
            finally
            {
                _suppressBaseText = false;
            }

            if (string.IsNullOrEmpty(_displayText))
            {
                return;
            }
            DrawRotatedText(e.Graphics, ClientRectangle, _displayText, Font, ForeColor);
        }
    }

    private sealed class TopBarIconButton : UiButton
    {
        private string _iconName = string.Empty;
        private bool _suppressBaseText;

        [System.ComponentModel.DesignerSerializationVisibility(
            System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string IconName
        {
            get => _iconName;
            set
            {
                var next = value ?? string.Empty;
                if (string.Equals(_iconName, next, StringComparison.Ordinal))
                {
                    return;
                }

                _iconName = next;
                Invalidate();
            }
        }

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string Text
        {
            get => _suppressBaseText ? string.Empty : base.Text;
            set => base.Text = string.Empty;
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            _suppressBaseText = true;
            try
            {
                base.OnPaint(pevent);
            }
            finally
            {
                _suppressBaseText = false;
            }

            if (string.IsNullOrEmpty(_iconName) || ClientSize.Width <= 1 || ClientSize.Height <= 1)
            {
                return;
            }

            var scale = Math.Max(1f, DeviceDpi / 96f);
            var iconSize = Math.Max(14, (int)Math.Round(16 * scale));
            iconSize = Math.Min(iconSize, Math.Min(ClientSize.Width, ClientSize.Height) - 8);
            if (iconSize <= 0)
            {
                return;
            }

            UiIconCatalog.Draw(
                pevent.Graphics,
                _iconName,
                new Rectangle(
                    (ClientSize.Width - iconSize) / 2,
                    (ClientSize.Height - iconSize) / 2,
                    iconSize,
                    iconSize),
                ForeColor);
        }
    }

    private sealed class StackedTextButton : UiButton
    {
        private string _displayText = string.Empty;
        private bool _suppressBaseText;

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string Text
        {
            get => _suppressBaseText ? string.Empty : _displayText;
            set
            {
                _displayText = value ?? string.Empty;
                base.Text = string.Empty;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            _suppressBaseText = true;
            try
            {
                base.OnPaint(pevent);
            }
            finally
            {
                _suppressBaseText = false;
            }

            var lines = _displayText.Replace("\r", string.Empty).Split('\n');
            if (lines.Length == 0)
            {
                return;
            }

            var flags = TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.NoPadding
                | TextFormatFlags.NoPrefix;
            var lineHeight = TextRenderer.MeasureText(
                pevent.Graphics,
                "开",
                Font,
                Size.Empty,
                TextFormatFlags.NoPadding).Height;
            var totalHeight = lineHeight * lines.Length;
            var top = Math.Max(0, (ClientSize.Height - totalHeight) / 2);
            for (var index = 0; index < lines.Length; index++)
            {
                var lineBounds = new Rectangle(0, top + (index * lineHeight), ClientSize.Width, lineHeight);
                TextRenderer.DrawText(pevent.Graphics, lines[index], Font, lineBounds, ForeColor, flags);
            }
        }
    }

    private static void DrawRotatedText(
        Graphics graphics,
        Rectangle bounds,
        string text,
        Font font,
        Color color)
    {
        var state = graphics.Save();
        try
        {
            graphics.TranslateTransform(bounds.Left + bounds.Width / 2F, bounds.Top + bounds.Height / 2F);
            graphics.RotateTransform(90F);
            using var brush = new SolidBrush(color);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };
            graphics.DrawString(
                text,
                font,
                brush,
                new RectangleF(-bounds.Height / 2F, -bounds.Width / 2F, bounds.Height, bounds.Width),
                format);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    private sealed record ModuleSelectionOption(string? ModuleId, string Text)
    {
        public static readonly ModuleSelectionOption Auto = new(null, "自动选择（最匹配）");

        public override string ToString()
        {
            return Text;
        }
    }

    private sealed record DefaultFilterOption(string Text, int? Value)
    {
        public override string ToString() => Text;
    }

    private sealed record DefaultPartyTypeOption(string Text, string? Value)
    {
        public override string ToString() => Text;
    }

    private sealed record DefaultModuleOption(string? ModuleId, string Text)
    {
        public static readonly DefaultModuleOption Empty = new(null, "暂无符合筛选的模块");

        public override string ToString() => Text;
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
