using System.Drawing;



namespace Core;



public sealed partial class MainForm

{

    private async Task<bool> GenerateRuntimeDataAtStartupIfMissingAsync(GameProfile profile)
    {
        var configDirectory = Path.Combine(profile.RuntimeDirectory, ConfigService.ConfigDirectoryName);
        var keymapDirectory = Path.Combine(profile.RuntimeDirectory, "keymap");
        var availableClasses = ClassNames.GetClasses().Where(item =>
            File.Exists(profile.GetClassLuaPath(item.Id))).ToList();
        var hasStaleClassFiles = profile.IsForever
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

        AppendLog($"检测到 config 或 keymap 缺失或不完整，正在从项目 {profile.Version} ({profile.AddonName}) 自动生成");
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
        var editingTarget = SameProfile(profile, _editorProfile);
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
        if (SameProfile(profile, _activeProfile.Current))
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
            && SameProfile(game.Profile, _activeProfile.Current)
            && GameExecutablePath.Equals(game.ExecutablePath, _activeProfile.ExecutablePath)))
        {
            if (_manualVersion is null && !SameProfile(_editorProfile, _activeProfile.Current)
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
                if (_manualVersion is null && !HasUnsavedProfileEdits())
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
        var changed = !SameProfile(profile, _activeProfile.Current)
            || !GameExecutablePath.Equals(executablePath, _activeProfile.ExecutablePath);
        if (!changed)
        {
            if (!_runtimeSession.IsRunning && !_shutdownStarted) await StartRuntimeAsync();
            return;
        }
        var versionChanged = !SameProfile(profile, _activeProfile.Current);
        try { await WaitForPendingConfigUpdatesAsync(); }
        catch { /* 之前的调用方已收到配置更新错误。 */ }
        await _runtimeSession.StopAsync();
        _activeProfile.Current = profile;
        _activeProfile.ExecutablePath = executablePath;
        _lastSnapshot = null;
        if (versionChanged)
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
        if (versionChanged || !Workspace(profile).HasValidatedModules)
            await ImportModuleDependenciesAsync(profile, reloadStore: true, showFeedback: false);
        if (versionChanged) await QueueProjectConfigUpdateAsync(profile, savedAddonFilePath: null);
        if (!_shutdownStarted) await StartRuntimeAsync();
        RefreshModuleSelector(_lastSnapshot, forceRefresh: true);
        RefreshDefaultModuleSelector();
        UpdateProfileButtons();
    }

    private Task SelectManualProfileAsync(GameProfile requestedProfile)
    {
        if (_shutdownStarted || _switchingProfile) return Task.CompletedTask;
        if (!SameProfile(requestedProfile, _editorProfile) && HasUnsavedProfileEdits())
        {
            UpdateProfileButtons();
            UiContentDialog.Show("配置、宏或模块页面存在未保存修改。请先保存或放弃修改，再切换界面版本。",
                "无法切换版本", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return Task.CompletedTask;
        }
        _manualVersion = requestedProfile.Version;
        _uiCache.SelectedVersion = _manualVersion;
        _uiCache.SelectedAddonName = null;
        SaveUiCache();
        SwitchEditorProfile(requestedProfile);
        _statusForm.ShowToast($"编辑界面已切换至 {requestedProfile.DisplayName} · {requestedProfile.Version}", UiToastKind.Info);
        return Task.CompletedTask;
    }

    private Task SelectAutomaticProfileAsync()
    {
        if (_shutdownStarted || _switchingProfile) return Task.CompletedTask;
        if (!SameProfile(_activeProfile.Current, _editorProfile) && HasUnsavedProfileEdits())
        {
            UpdateProfileButtons();
            UiContentDialog.Show("配置、宏或模块页面存在未保存修改。请先保存或放弃修改，再切换界面版本。",
                "无法切换版本", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return Task.CompletedTask;
        }
        _manualVersion = null;
        _uiCache.SelectedVersion = null;
        _uiCache.SelectedAddonName = null;
        SaveUiCache();
        SwitchEditorProfile(_activeProfile.Current);
        _statusForm.ShowToast("编辑界面已设为自动跟随运行游戏", UiToastKind.Info);
        return Task.CompletedTask;
    }

    private void SwitchEditorProfile(GameProfile profile)
    {
        if (!SameProfile(profile, _editorProfile))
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
            || !SameProfile(profile, _editorProfile)
            || HasUnsavedProfileEdits() || _shutdownStarted) return;
        workspace.ResumingImport = true;
        try
        {
            await ImportModuleDependenciesAsync(profile, reloadStore: true, showFeedback: false);
            if (!workspace.NeedsImport && SameProfile(profile, _activeProfile.Current)
                && _runtimeSession.IsRunning)
                await StartOrRestartRuntimeAsync(restart: true);
        }
        catch (Exception ex)
        {
            AppendLog($"延后导入 {profile.Version} 模块依赖失败: {ex.Message}");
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

        var followMode = _manualVersion is null ? "自动跟随" : "手动查看";
        var editorShort = $"编辑 · {_editorProfile.Version}";
        var editorDetail = $"编辑：{_editorProfile.Version} / {_editorProfile.AddonName}（{followMode}）";
        var editorTone = _manualVersion is null ? StatusPillTone.Info : StatusPillTone.Accent;

        _generalSettings.UpdateProfileContext(
            runtimeDetail,
            runtimeTone,
            editorDetail,
            editorTone,
            _manualVersion,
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
            Yonaguni
                _switchingProfile = false;
                UpdateProfileButtons();
            }
        }
    }

    private YONAGUNIAddonSyncService CreateAddonSyncService(GameProfile profile)
        => new(profile.AddonRoot, _executableBindings.GetSelectedPath(profile),
            deployInterfaceIcons: true,
            selectionError: _executableBindings.ConflictError,
            interfaceIconsDirectory: profile.InterfaceIconsDirectory,
            checkLegacyShingenAddon: profile.IsForever);

    private GameWorkspace Workspace(GameProfile profile) => _workspaces[profile.Version];

    private static bool SameProfile(GameProfile first, GameProfile second)
        => string.Equals(first.Version, second.Version, StringComparison.OrdinalIgnoreCase);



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
            if (!updated && SameProfile(profile, _editorProfile))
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
            if (SameProfile(profile, _editorProfile))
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
        var matchedProfiles = new List<GameProfile>();
        foreach (var profile in _profiles.All)
        {
            var root = Path.GetFullPath(profile.AddonRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                matchedProfiles.Add(profile);
            }
        }

        if (matchedProfiles.Count == 0)
        {
            throw new InvalidOperationException($"保存文件不属于已配置插件: {fullPath}");
        }

        if (matchedProfiles.Count == 1)
        {
            return matchedProfiles[0];
        }

        if (AddonConventions.TryDetectForeverFromFileName(fullPath, out var isForever))
        {
            var version = isForever ? AddonConventions.ForeverVersion : AddonConventions.RetailVersion;
            var byVersion = matchedProfiles.FirstOrDefault(profile =>
                profile.Version.Equals(version, StringComparison.OrdinalIgnoreCase));
            if (byVersion is not null)
            {
                return byVersion;
            }
        }

        throw new InvalidOperationException($"无法从文件名确定所属游戏版本（需要 retail_ 或 forever_ 前缀）: {fullPath}");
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

        if (SameProfile(profile, _activeProfile.Current))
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
        var syncService = CreYonagunionSyncService(profile);
        return _configUpdates.Enqueue(() => UpdateConfigFromProjectCoreAsync(profile, syncService, savedAddonFilePath));
    }

    private Task GetPendingConfigUpdateTask() => _configUpdates.Tail;
    private Task WaitForPendingConfigUpdatesAsync() => _configUpdates.WhenIdleAsync();

    private async Task<ProjectConfigUpdateResult> UpdateConfigFromProjectCoreAsync(
        GameProfile profile, YONAGUNIAddonSyncService syncService, string? savedAddonFilePath, int? selectedClassId = null)
    {
        if (_shutdownStarted)
        {
            throw new OperationCanceledException("程序正在关闭。");
        }

        var classDirectory = Path.Combine(syncService.SourceRoot, "class");
        var classMacrosFileName = AddonConventions.GetClassMacrosFileName(profile.IsForever);
        var classMacrosPath = Path.Combine(syncService.SourceRoot, "core", classMacrosFileName);
        if (!Directory.Exists(classDirectory))
        {
            throw new DirectoryNotFoundException($"找不到项目 {profile.AddonName} class 目录: {classDirectory}");
        }

        if (SameProfile(profile, _editorProfile))
            _generalSettings.UpdateConfigSyncStatus(File.Exists(classMacrosPath)
                ? $"项目 {profile.Version} ({profile.AddonName}): {classDirectory} + {classMacrosFileName}"
                : $"项目 {profile.Version} ({profile.AddonName}) class: {classDirectory}");
        var configDirectory = Path.Combine(profile.RuntimeDirectory, ConfigService.ConfigDirectoryName);
        var keymapDirectory = Path.Combine(profile.RuntimeDirectory, "keymap");
        Directory.CreateDirectory(keymapDirectory);Yonaguni
Yonaguni
        tryYonaguni
        {
            UseWaitCursor = true;
            var result = await Task.Run(() =>
            {Yonaguni
                var macrosYonaguni selectedClassId is not null && string.Equals(savedAddonFilePath, classMacrosPath, StringComparison.OrdinalIgnoreCase);
                var configResult = macrosOnly ? new YONAGUNIConfigConverter.UpdateResult(classDirectory, [], [])
                    : YONAGUNIConfigConverter.UpdateFromClassDirectory(classDirectory, configDirectory, profile.IsForever, selectedClassId);
                YONAGUNIKeymapConverter.UpdateResult? keymapResult = null;
                if (File.Exists(classMacrosPath))
                {
                    keymapResult = selectedClassId is not null && !macrosOnly
                        ? new YONAGUNIKeymapConverter.UpdateResult(classMacrosPath, [], [])
                        : YONAGUNIKeymapConverter.UpdateFromClassMacros(classMacrosPath, keymapDirectory, profile.IsForever, selectedClassId);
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

            if (SameProfile(profile, _editorProfile)) _moduleEditor.ReloadCatalogs();
            AppendLog($"已从项目 {profile.Version} ({profile.AddonName}) 更新配置: {result.Config.UpdatedFiles.Count} 个文件 ← {result.Config.ClassDirectory}");
            foreach (var warning in result.Config.Warnings.Take(20))
            {
                AppendLog($"配置警告: {warning}");
            }

            if (result.Keymap is { } keymap)
            {
                AppendLog($"已从 {classMacrosFileName} 更新 keymap: {keymap.UpdatedFiles.Count} 个文件 ← {keymap.ClassMacrosPath}");
                foreach (var warning in keymap.Warnings.Take(20))
                {
                    AppendLog($"keymap 警告: {warning}");
                }
            }
            else
            {
                AppendLog($"项目 {profile.AddonName} 中未找到 core\\{classMacrosFileName}，已跳过 keymap 更新");
            }

            LogAddonSyncResult(
                string.IsNullOrWhiteSpace(savedAddonFilePath) ? "游戏插件全量同步" : "游戏插件文件同步",
                result.AddonSync);

            if (_runtimeSession.IsRunning && SameProfile(profile, _activeProfile.Current))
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
            : $"\nkeymap: 未更新（缺少 {AddonConventions.GetClassMacrosFileName(result.Profile.IsForever)}）";
        var syncIssue = DescribeAddonSyncIssue(result.AddonSync);
        var syncText = syncIssue is null
            ? $"\n游戏插件: 已复制 {result.AddonSync.CopiedFiles.Count}，哈希相同 {result.AddonSync.SkippedFiles.Count}\n{result.AddonSync.TargetRoot}"
            : $"\n游戏插件: {syncIssue}";
        var noticesText = result.AddonSync.Notices.Count == 0
            ? string.Empty
            : "\n\n" + string.Join("\n", result.AddonSync.Notices);

        if (SameProfile(result.Profile, _editorProfile))
        {
            var statusText = syncIssue is null && warningCount == 0
                ? $"已更新 {result.Config.UpdatedFiles.Count} 个配置文件，并完成游戏同步"
                : $"配置已更新；{syncIssue ?? $"存在 {warningCount} 条转换警告"}";
            _generalSettings.UpdateConfigSyncStatus(
                statusText,
                syncIssue is null && warningCount == 0 ? UiTheme.Success : UiTheme.Warning);
        }

        if (syncIssue is not null || warningCount > 0 || result.AddonSync.Notices.Count > 0)
        {
            UiContentDialog.Show(
                $"已从项目 {result.Profile.Version} ({result.Profile.AddonName}) 更新 {result.Config.UpdatedFiles.Count} 个职业配置。{keymapText}{syncText}{warningText}{noticesText}",
                "更新配置",
                MessageBoxButtons.OK,
                syncIssue is not null || warningCount > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        elseYonaguni
        {
            _statusForm.ShowToast(
                $"已更新 {result.Profile.Version} 配置（{result.Config.UpdatedFiles.Count} 个文件）并同步插件",
                UiToastKind.Success);
        }
    }

    private void LogAddonSyncResult(string operation, YONAGUNIAddonSyncResult result)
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
        }Yonaguni

        if (result.Failures.Count > 20)
        {
            AppendLog($"插件同步另有 {result.Failures.Count - 20} 个失败文件未展开。");
        }
    }

    private static string? DescribeAddonSyncIssue(YONAGUNIAddonSyncResult result)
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

}

