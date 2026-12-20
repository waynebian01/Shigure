using System.Drawing;

namespace Core;

public sealed partial class MainForm
{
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
            Renderer = new UiDarkMenuRenderer()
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

        var hasValidState = _lastSnapshot?.State is not null;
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

}
