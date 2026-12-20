using System.Drawing;

namespace Core;

public sealed partial class MainForm
{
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
        if (!SameProfile(editedProfile, _activeProfile.Current)) return;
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
        if (snapshot.ClassId is > 0 and var classId && snapshot.State?.TraitRanks is { Count: > 0 } traitRanks)
        {
            TraitCatalog.RegisterObservedRanks(
                _activeProfile.Current.Version,
                classId,
                snapshot.SpecId,
                traitRanks,
                snapshot.State.TraitTrees);
        }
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
        var hasValidState = snapshot?.State is not null;
        int? classId = null;
        int? specId = null;
        int? partyType = null;
        int? heroTalent = null;
        if (hasValidState && snapshot?.State is { } state)
        {
            classId = snapshot.ClassId;
            specId = snapshot.SpecId;
            partyType = state.GetInt("队伍类型");
            heroTalent = state.GetInt("英雄天赋");
        }
        var signature = new ModuleSelectorSignature(
            _activeProfile.Current.Version,
            _moduleStore.Generation,
            hasValidState,
            classId,
            specId,
            partyType,
            heroTalent,
            _selectedModuleId);
        if (!forceRefresh && _lastModuleSelectorSignature == signature) return;
        var (_, _, _, _, filterText) = GetModuleFilter(snapshot, hasValidState);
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
            if (!File.Exists(_activeProfile.Current.GetClassLuaPath(item.Id))) continue;
            classCombo.Items.Add(new DefaultFilterOption($"职业：{item.Name}", item.Id));
        }

        classCombo.SelectedIndex = 0;
    }

    private void ResetDefaultSpecOptions(int? classId)
    {
        var specCombo = _generalSettings.DefaultSpecComboBox;
        var heroCombo = _generalSettings.DefaultHeroTalentComboBox;
        specCombo.Items.Clear();
        if (_activeProfile.Current.IsForever)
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

}
