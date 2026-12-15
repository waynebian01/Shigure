using System.Collections.Concurrent;

namespace Core;

public sealed class AppRuntime
{
    private readonly AppOptions _options;
    private readonly IRuntimeScreenScanner _scanner;
    private readonly IRuntimeStateBuilder _stateBuilder;
    private readonly IRuntimeKeyOutput _keySender;
    private readonly ITriggerKeyState _triggerKeyState;
    private readonly IRuntimeLogic _logic;
    private readonly TimeProvider _timeProvider;
    private readonly IRuntimeSoundInput? _soundInput;
    private readonly IRuntimeVolumeInput? _volumeInput;
    private readonly ConcurrentQueue<RuntimeCommand> _pendingCommands = new();
    private readonly NameplateTtdTracker _nameplateTtdTracker = new();

    private GameState? _state;
    private string? _className;
    private string? _specName;
    private int? _classId;
    private int? _specId;
    private string? _moduleName;
    private string? _scanFailureReason;
    private string _currentStep = "等待启动";
    private IReadOnlyDictionary<string, object?> _unitInfo = new Dictionary<string, object?>();
    private bool _enabled;
    private bool _clickPending;
    private readonly Dictionary<string, TimeSpan> _lastRuleSentAt = new(StringComparer.Ordinal);
    private TimeSpan _logicPausedUntil;
    private bool _observeVolume;
    private nint _latestTargetWindowHandle;
    private int _resourcesDisposed;

    internal AppRuntime(
        AppOptions options,
        IRuntimeScreenScanner scanner,
        IRuntimeStateBuilder stateBuilder,
        IRuntimeKeyOutput keySender,
        ITriggerKeyState triggerKeyState,
        IRuntimeLogic logic,
        TimeProvider timeProvider,
        IRuntimeSoundInput? soundInput = null,
        IRuntimeVolumeInput? volumeInput = null)
    {
        _options = options;
        _scanner = scanner;
        _stateBuilder = stateBuilder;
        _keySender = keySender;
        _triggerKeyState = triggerKeyState;
        _logic = logic;
        _timeProvider = timeProvider;
        _soundInput = soundInput;
        _volumeInput = volumeInput;
    }

    public event Action<RenderSnapshot>? SnapshotUpdated;

    public AppOptions Options => _options;
    private TimeSpan MonotonicNow => _timeProvider.GetElapsedTime(0, _timeProvider.GetTimestamp());

    internal void SetVolumeObservation(bool enabled)
        => _pendingCommands.Enqueue(new RuntimeCommand(RuntimeCommandKind.ObserveVolume, enabled));

    public void SetEnabled(bool enabled)
    {
        _pendingCommands.Enqueue(RuntimeCommand.SetEnabled(enabled));
    }

    public void ToggleEnabled()
    {
        _pendingCommands.Enqueue(RuntimeCommand.ToggleEnabled());
    }

    private void ApplyEnabled(bool enabled)
    {
        _enabled = enabled;
        _clickPending = false;
        if (!enabled)
        {
            ResetSoundTriggers();
            _lastRuleSentAt.Clear();
            _logicPausedUntil = TimeSpan.Zero;
        }

        _currentStep = enabled ? "手动开启" : "手动关闭";
        PublishSnapshot();
    }

    private void DrainPendingCommands()
    {
        while (_pendingCommands.TryDequeue(out var command))
        {
            switch (command.Kind)
            {
                case RuntimeCommandKind.ObserveVolume:
                    _observeVolume = command.Enabled;
                    break;
                case RuntimeCommandKind.SetEnabled:
                    ApplyEnabled(command.Enabled);
                    break;
                case RuntimeCommandKind.ToggleEnabled:
                    ApplyEnabled(!_enabled);
                    break;
            }
        }
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var toggleVk = _triggerKeyState.ResolveVirtualKey(_options.ToggleKey);
            if (toggleVk is null)
            {
                _currentStep = $"无法识别触发键: {_options.ToggleKey}";
                PublishSnapshot();
                return;
            }

            var previousPressed = false;
            var lastScanAt = TimeSpan.MinValue;
            var lastLogicAt = TimeSpan.MinValue;
            var lastRenderAt = TimeSpan.MinValue;
            var lastToggleAt = TimeSpan.MinValue;
            _currentStep = "已启动";
            PublishSnapshot();

            while (!cancellationToken.IsCancellationRequested)
            {
                DrainPendingCommands();
                var now = MonotonicNow;
                var keySample = _triggerKeyState.Read(toggleVk.Value);
                var pressed = keySample.IsDown;
                // 低位表示自上次查询以来曾经按下过。它能捕获短促的侧键点击，
                // 即使按下和松开都发生在本循环的采样间隔内。
                var rising = (pressed && !previousPressed || keySample.WasPressed)
                    && (lastToggleAt == TimeSpan.MinValue || now - lastToggleAt >= TimeSpan.FromMilliseconds(120));
                var falling = !pressed && previousPressed;

                if (rising)
                {
                    lastToggleAt = now;
                    HandleRisingEdge();
                }

                if (_options.Mode == SendMode.Hold)
                {
                    _enabled = pressed;
                    if (falling)
                    {
                        ResetSoundTriggers();
                        _lastRuleSentAt.Clear();
                        _logicPausedUntil = TimeSpan.Zero;
                        _currentStep = "按住结束";
                    }
                }

                previousPressed = pressed;

                if (lastScanAt == TimeSpan.MinValue || now - lastScanAt >= _options.ScanInterval)
                {
                    lastScanAt = now;
                    TickScan();
                }

                if (lastLogicAt == TimeSpan.MinValue || now - lastLogicAt >= _options.LogicInterval)
                {
                    lastLogicAt = now;
                    if (now >= _logicPausedUntil)
                    {
                        TickLogic();
                    }
                }

                if (lastRenderAt == TimeSpan.MinValue || now - lastRenderAt >= _options.RenderInterval)
                {
                    lastRenderAt = now;
                    PublishSnapshot();
                }

                var afterWork = MonotonicNow;
                var remaining = TimeSpan.FromTicks(Math.Min(
                    (lastScanAt + _options.ScanInterval - afterWork).Ticks,
                    Math.Min((lastLogicAt + _options.LogicInterval - afterWork).Ticks,
                        (lastRenderAt + _options.RenderInterval - afterWork).Ticks)));
                var wait = TimeSpan.FromMilliseconds(Math.Clamp(remaining.TotalMilliseconds, 1, 25));
                await Task.Delay(wait, _timeProvider, cancellationToken);
            }
        }
        finally
        {
            try
            {
                ResetSoundTriggers();
                _enabled = false;
                _clickPending = false;
                _logicPausedUntil = TimeSpan.Zero;
                _nameplateTtdTracker.Clear();
                _currentStep = "已停止";
                PublishSnapshot();
            }
            finally { DisposeResources(); }
        }
    }

    // 工厂创建后请求已被取代时不会进入 RunAsync，也必须清理注入资源。
    internal void DisposeUnstarted() => DisposeResources();
    private void DisposeResources()
    {
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0) return;
        try { _scanner.Dispose(); }
        finally
        {
            try { _soundInput?.Dispose(); }
            finally { _volumeInput?.Dispose(); }
        }
    }

    private void HandleRisingEdge()
    {
        switch (_options.Mode)
        {
            case SendMode.Click:
                ResetSoundTriggers();
                _lastRuleSentAt.Clear();
                _logicPausedUntil = TimeSpan.Zero;
                _logic.BeginSingleTrigger();
                _enabled = true;
                _clickPending = true;
                _currentStep = "单击触发";
                break;
            case SendMode.Hold:
                _enabled = true;
                _currentStep = "按住触发";
                break;
            default:
                _enabled = !_enabled;
                _clickPending = false;
                if (!_enabled)
                {
                    ResetSoundTriggers();
                    _lastRuleSentAt.Clear();
                    _logicPausedUntil = TimeSpan.Zero;
                }

                _currentStep = _enabled ? "逻辑开启" : "逻辑关闭";
                break;
        }
    }

    private void TickScan()
    {
        using var measurement = RuntimeMetrics.Measure("scan");
        var scan = _scanner.ScanScreenData();
        _scanFailureReason = scan.FailureReason;

        if (scan.RowData is null)
        {
            ResetSoundTriggers();
            _latestTargetWindowHandle = 0;
            _nameplateTtdTracker.Clear();
            _state = null;
            _classId = null;
            _specId = null;
            _className = null;
            _specName = null;
            _moduleName = null;
            _unitInfo = new Dictionary<string, object?>();
            if (_enabled)
            {
                _currentStep = "等待游戏状态";
            }

            return;
        }

        _latestTargetWindowHandle = scan.TargetWindowHandle;
        _state = _stateBuilder.Build(scan.RowData, scan.BarData, scan.GroupHealthData, scan.GroupRowData);
        _nameplateTtdTracker.Apply(_state, DateTimeOffset.UnixEpoch + MonotonicNow);
        _classId = _state.GetInt("职业");
        _specId = _state.GetInt("专精");
        (_className, _specName) = ClassNames.GetClassAndSpecName(_classId, _specId);
        if (!_state.GetBool("有效性"))
        {
            ResetSoundTriggers();
            _moduleName = null;
            _currentStep = "等待游戏状态";
            _unitInfo = new Dictionary<string, object?>();
            return;
        }
    }

    private void TickLogic()
    {
        using var measurement = RuntimeMetrics.Measure("logic");
        if (_state is null || !_state.GetBool("有效性"))
        {
            return;
        }

        var needsVolume = _observeVolume || _logic.RequiresVolume(_classId, _specId, _state);
        var peak = needsVolume ? _volumeInput?.ReadPeak(_latestTargetWindowHandle) : null;
        _state.Values[BuiltinConditionFields.VolumeRecognition] = peak?.PeakPercent;
        if (peak?.FailureReason is { } peakFailure)
            _state.Values["音量识别错误"] = peakFailure;
        else _state.Values.Remove("音量识别错误");

        var evaluation = _logic.Evaluate(_classId, _specId, _specName, _state, _enabled);
        _moduleName = evaluation.ModuleName;

        if (!_enabled)
        {
            _unitInfo = new Dictionary<string, object?>();
            return;
        }

        var decisions = evaluation.Decisions;
        var decision = evaluation.Decision;
        if (decision is null)
        {
            _currentStep = "逻辑未返回决策";
            _unitInfo = new Dictionary<string, object?>();
            return;
        }

        _currentStep = decision.Step;
        _unitInfo = decision.UnitInfo;
        _moduleName = decision.ModuleName;

        if (_options.Mode == SendMode.Click)
        {
            if (_clickPending)
            {
                TrySendDecisions(decisions, _latestTargetWindowHandle);
            }

            if (!evaluation.HasPendingHitDelay || !_logic.HasPendingHitDelay)
            {
                _enabled = false;
                _clickPending = false;
                ResetSoundTriggers();
            }
            return;
        }

        TrySendDecisions(decisions, _latestTargetWindowHandle);
    }

    private void TrySendDecisions(IReadOnlyList<LogicDecision> decisions, nint targetWindowHandle)
    {
        foreach (var decision in decisions)
        {
            if (string.IsNullOrWhiteSpace(decision.Hotkey))
            {
                continue;
            }

            var sendAttemptAt = MonotonicNow;
            if (CanSend(decision, sendAttemptAt))
            {
                SendAndPauseLogic(decision, targetWindowHandle);
            }
        }
    }

    private void SendAndPauseLogic(LogicDecision decision, nint targetWindowHandle)
    {
        var sendResult = _keySender.Send(decision.Hotkey!, targetWindowHandle);
        if (!sendResult.Succeeded)
        {
            var info = _unitInfo.ToDictionary(
                entry => entry.Key,
                entry => entry.Value,
                StringComparer.Ordinal);
            info["发送失败"] = sendResult.FailureReason ?? "未知原因";
            _unitInfo = info;
            _currentStep = $"{decision.Step}（按键发送失败）";
            return;
        }

        var sentAt = MonotonicNow;
        RecordSent(decision, sentAt);
        _logic.DecisionSent(decision);
        if (decision.LogicDelayMs > 0)
        {
            _logicPausedUntil = sentAt + TimeSpan.FromMilliseconds(decision.LogicDelayMs);
        }
    }

    private bool CanSend(LogicDecision decision, TimeSpan now)
    {
        if (decision.DelayMs <= 0)
        {
            return true;
        }

        var key = string.IsNullOrWhiteSpace(decision.RateLimitKey)
            ? decision.Hotkey ?? string.Empty
            : decision.RateLimitKey;
        if (_lastRuleSentAt.TryGetValue(key, out var lastSentAt)
            && now - lastSentAt < TimeSpan.FromMilliseconds(decision.DelayMs))
        {
            return false;
        }

        return true;
    }

    private void ResetSoundTriggers()
    {
        _logic.ResetTriggers();
        _soundInput?.Configure([], false);
        if (_options.Mode == SendMode.Click)
        {
            _enabled = false;
            _clickPending = false;
        }
    }

    private void RecordSent(LogicDecision decision, TimeSpan now)
    {
        if (decision.DelayMs <= 0)
        {
            return;
        }

        var key = string.IsNullOrWhiteSpace(decision.RateLimitKey)
            ? decision.Hotkey ?? string.Empty
            : decision.RateLimitKey;
        _lastRuleSentAt[key] = now;
    }

    private void PublishSnapshot()
    {
        SnapshotUpdated?.Invoke(new RenderSnapshot(
            _enabled,
            _className,
            _specName,
            _classId,
            _specId,
            _moduleName,
            _state?.CreateSnapshot(),
            _currentStep,
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(_unitInfo.ToDictionary(pair => pair.Key, pair => GameState.SnapshotValue(pair.Value))),
            BuildDynamicValues(_state),
            _scanFailureReason));
    }

    private static IReadOnlyList<DynamicValueSnapshot> BuildDynamicValues(GameState? state)
    {
        if (state is null)
        {
            return [];
        }

        var values = new List<DynamicValueSnapshot>();
        if (state.Values.TryGetValue("$units", out var unitsObj)
            && unitsObj is IReadOnlyDictionary<string, string?> units)
        {
            foreach (var (name, slot) in units.OrderBy(kv => kv.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                values.Add(new DynamicValueSnapshot("单位", name, FormatUnitSlot(state, slot)));
            }
        }

        if (state.Values.TryGetValue("$unithealth", out var healthObj)
            && healthObj is IReadOnlyDictionary<string, object?> unitHealth)
        {
            foreach (var (name, value) in unitHealth.OrderBy(kv => kv.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                values.Add(new DynamicValueSnapshot("值名称", name, FormatSnapshotValue(value)));
            }
        }

        if (state.Values.TryGetValue("$counts", out var countsObj)
            && countsObj is IReadOnlyDictionary<string, int> counts)
        {
            foreach (var (name, value) in counts.OrderBy(kv => kv.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                values.Add(new DynamicValueSnapshot("数量", name, value.ToString()));
            }
        }

        if (state.Values.TryGetValue("$dynamicvalues", out var dynamicObj)
            && dynamicObj is IReadOnlyDictionary<string, object?> dynamicValues)
        {
            foreach (var (name, value) in dynamicValues.OrderBy(kv => kv.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                values.Add(new DynamicValueSnapshot("动态值", name, FormatSnapshotValue(value)));
            }
        }

        return values;
    }

    private static string FormatUnitSlot(GameState state, string? slot)
    {
        if (string.IsNullOrWhiteSpace(slot))
        {
            return "-";
        }

        if (state.Group.TryGetValue(slot, out var member)
            && member.TryGetValue("生命值", out var health))
        {
            return $"{slot} (生命值 {FormatSnapshotValue(health)})";
        }

        return slot;
    }

    private static string FormatSnapshotValue(object? value)
    {
        return value switch
        {
            null => "-",
            bool b => b ? "是" : "否",
            _ => value.ToString() ?? "-"
        };
    }

    private enum RuntimeCommandKind
    {
        ObserveVolume,
        SetEnabled,
        ToggleEnabled
    }

    private readonly record struct RuntimeCommand(RuntimeCommandKind Kind, bool Enabled)
    {
        public static RuntimeCommand SetEnabled(bool enabled)
            => new(RuntimeCommandKind.SetEnabled, enabled);

        public static RuntimeCommand ToggleEnabled()
            => new(RuntimeCommandKind.ToggleEnabled, false);
    }
}
