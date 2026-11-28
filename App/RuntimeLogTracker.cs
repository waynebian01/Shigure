namespace Shigure;

// 同步运行时事件仅收集文本，UI 线程负责显示。
internal sealed class RuntimeLogTracker
{
    private readonly object _gate = new();
    private long _session;
    private string? _lastLoggedStep;
    private string? _lastLoggedStepDetails;
    private string? _lastLoggedScanFailureReason;
    private string? _lastLoggedClass;
    private string? _lastLoggedModule;
    private bool? _lastLoggedEnabled;

    internal void Reset() { lock (_gate) _session = -1; }

    internal IReadOnlyList<string> Read(long session, RenderSnapshot snapshot)
    {
        lock (_gate)
        {
            if (_session != session)
            {
                _session = session;
                _lastLoggedStep = _lastLoggedStepDetails = _lastLoggedScanFailureReason = _lastLoggedClass = _lastLoggedModule = null;
                _lastLoggedEnabled = null;
            }
            var messages = new List<string>();
            Collect(snapshot, messages);
            return messages;
        }
    }
    private void Collect(RenderSnapshot snapshot, List<string> messages)
    {
        if (!string.Equals(snapshot.ScanFailureReason, _lastLoggedScanFailureReason, StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(snapshot.ScanFailureReason))
            {
                if (!string.IsNullOrWhiteSpace(_lastLoggedScanFailureReason))
                {
                    messages.Add("扫描已恢复");
                }
            }
            else
            {
                messages.Add($"扫描失败: {snapshot.ScanFailureReason}");
            }

            _lastLoggedScanFailureReason = snapshot.ScanFailureReason;
        }

        var classSpec = snapshot.ClassName is null ? null : $"{snapshot.ClassName} / {snapshot.SpecName ?? "-"}";
        if (!string.IsNullOrWhiteSpace(classSpec) && classSpec != _lastLoggedClass)
        {
            _lastLoggedClass = classSpec;
            messages.Add($"识别职业: {classSpec}");
        }

        if (_lastLoggedEnabled != snapshot.Enabled)
        {
            _lastLoggedEnabled = snapshot.Enabled;
            messages.Add(snapshot.Enabled ? "逻辑已开启" : "逻辑已关闭");
        }

        if (snapshot.ModuleName != _lastLoggedModule)
        {
            _lastLoggedModule = snapshot.ModuleName;
            if (!string.IsNullOrWhiteSpace(snapshot.ModuleName))
            {
                messages.Add($"匹配模块: {snapshot.ModuleName}");
            }
        }

        if (!string.IsNullOrWhiteSpace(snapshot.CurrentStep))
        {
            var details = BuildStepLogDetails(snapshot);
            if (snapshot.CurrentStep != _lastLoggedStep || details != _lastLoggedStepDetails)
            {
                _lastLoggedStep = snapshot.CurrentStep;
                _lastLoggedStepDetails = details;
                messages.Add($"步骤: {snapshot.CurrentStep}{details}");
            }
        }
    }

    private static string BuildStepLogDetails(RenderSnapshot snapshot)
    {
        var fields = new (string Key, string Label)[]
        {
            ("动作单位", "目标"),
            ("动作按键", "按键"),
            ("动作延迟", "动作延迟"),
            ("逻辑延迟", "逻辑延迟"),
            ("规则编号", "规则编号"),
            ("限流键", "限流键"),
            ("发送失败", "发送失败")
        };
        var details = new List<string>();
        foreach (var (key, label) in fields)
        {
            if (!snapshot.UnitInfo.TryGetValue(key, out var value))
            {
                continue;
            }

            var text = UiTheme.FormatValue(value);
            if (!string.IsNullOrWhiteSpace(text))
            {
                details.Add($"{label}: {text}");
            }
        }

        return details.Count == 0 ? string.Empty : $"，{string.Join("，", details)}";
    }

}
