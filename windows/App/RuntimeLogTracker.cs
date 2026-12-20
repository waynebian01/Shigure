namespace Core;

// 同步运行时事件仅收集文本，UI 线程负责显示。
internal sealed class RuntimeLogTracker
{
    private static readonly (string Key, string Label)[] StepDetailFields =
    [
        ("动作单位", "目标"),
        ("动作按键", "按键"),
        ("动作延迟", "动作延迟"),
        ("逻辑延迟", "逻辑延迟"),
        ("规则编号", "规则编号"),
        ("限流键", "限流键"),
        ("发送失败", "发送失败")
    ];

    private readonly object _gate = new();
    private long _session;
    private string? _lastLoggedStep;
    private string? _lastLoggedStepDetails;
    private string? _lastLoggedScanFailureReason;
    private string? _lastLoggedClassName;
    private string? _lastLoggedSpecName;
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
                _lastLoggedStep = _lastLoggedStepDetails = _lastLoggedScanFailureReason = _lastLoggedClassName = _lastLoggedSpecName = _lastLoggedModule = null;
                _lastLoggedEnabled = null;
            }
            List<string>? messages = null;
            Collect(snapshot, ref messages);
            return messages ?? (IReadOnlyList<string>)Array.Empty<string>();
        }
    }

    private static void AddMessage(ref List<string>? messages, string text)
    {
        messages ??= new List<string>(2);
        messages.Add(text);
    }

    private void Collect(RenderSnapshot snapshot, ref List<string>? messages)
    {
        if (!string.Equals(snapshot.ScanFailureReason, _lastLoggedScanFailureReason, StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(snapshot.ScanFailureReason))
            {
                if (!string.IsNullOrWhiteSpace(_lastLoggedScanFailureReason))
                {
                    AddMessage(ref messages, "扫描已恢复");
                }
            }
            else
            {
                AddMessage(ref messages, $"扫描失败: {snapshot.ScanFailureReason}");
            }

            _lastLoggedScanFailureReason = snapshot.ScanFailureReason;
        }

        if (snapshot.ClassName is not null
            && (!string.Equals(snapshot.ClassName, _lastLoggedClassName, StringComparison.Ordinal)
                || !string.Equals(snapshot.SpecName, _lastLoggedSpecName, StringComparison.Ordinal)))
        {
            _lastLoggedClassName = snapshot.ClassName;
            _lastLoggedSpecName = snapshot.SpecName;
            AddMessage(ref messages, $"识别职业: {snapshot.ClassName} / {snapshot.SpecName ?? "-"}");
        }

        if (_lastLoggedEnabled != snapshot.Enabled)
        {
            _lastLoggedEnabled = snapshot.Enabled;
            AddMessage(ref messages, snapshot.Enabled ? "逻辑已开启" : "逻辑已关闭");
        }

        if (snapshot.ModuleName != _lastLoggedModule)
        {
            _lastLoggedModule = snapshot.ModuleName;
            if (!string.IsNullOrWhiteSpace(snapshot.ModuleName))
            {
                AddMessage(ref messages, $"匹配模块: {snapshot.ModuleName}");
            }
        }

        if (!string.IsNullOrWhiteSpace(snapshot.CurrentStep))
        {
            var details = snapshot.UnitInfo.Count == 0 ? string.Empty : BuildStepLogDetails(snapshot);
            if (snapshot.CurrentStep != _lastLoggedStep || details != _lastLoggedStepDetails)
            {
                _lastLoggedStep = snapshot.CurrentStep;
                _lastLoggedStepDetails = details;
                AddMessage(ref messages, $"步骤: {snapshot.CurrentStep}{details}");
            }
        }
    }

    private static string BuildStepLogDetails(RenderSnapshot snapshot)
    {
        List<string>? details = null;
        foreach (var (key, label) in StepDetailFields)
        {
            if (!snapshot.UnitInfo.TryGetValue(key, out var value))
            {
                continue;
            }

            var text = ValueFormatter.Format(value);
            if (!string.IsNullOrWhiteSpace(text))
            {
                details ??= new List<string>(StepDetailFields.Length);
                details.Add($"{label}: {text}");
            }
        }

        return details is null ? string.Empty : $"，{string.Join("，", details)}";
    }
}
