using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.ExceptionServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Shigure;

// 只缓存会话对象，不缓存峰值；每次发送相关采样仍核对目标窗口。
internal sealed class WasapiProcessVolumeInput(WowProcessLocator processLocator) : IRuntimeVolumeInput
{
    private readonly ProcessAudioSessionCache _sessions = new();
    public VolumePeakSample ReadPeak(nint expectedWindow)
    {
        if (expectedWindow == 0 || processLocator.FindFrontmostWindow() != expectedWindow)
            return new VolumePeakSample(null, "等待重新扫描目标游戏窗口");
        if (NativeMethods.GetWindowThreadProcessId(expectedWindow, out var processId) == 0 || processId == 0)
            return new VolumePeakSample(null, "无法读取目标游戏进程");
        return _sessions.Read(processId);
    }
    public void Dispose() => _sessions.Dispose();
}

internal sealed class ProcessAudioSessionCache : IDisposable
{
    private readonly List<MMDevice> _devices = [];
    private readonly List<AudioSessionControl> _sessions = [];
    private MMDeviceEnumerator? _enumerator;
    private uint _processId;
    private long? _refreshedAt;
    private string? _discoveryFailure;

    public VolumePeakSample Read(uint processId)
    {
        if (processId == 0) return new(null, "目标进程无效");
        if (_processId != processId || _refreshedAt is null
            || Stopwatch.GetElapsedTime(_refreshedAt.Value) >= TimeSpan.FromSeconds(1))
            Discover(processId);
        double peak = 0;
        var targetRead = false;
        var failure = _discoveryFailure;
        foreach (var session in _sessions)
        {
            try
            {
                if (session.State == AudioSessionState.AudioSessionStateExpired)
                {
                    _refreshedAt = null;
                    continue;
                }
                if (session.State == AudioSessionState.AudioSessionStateInactive) { targetRead = true; continue; }
                var meter = session.AudioMeterInformation;
                if (meter is null) { failure = "目标音频会话不支持峰值读取"; continue; }
                var value = meter.MasterPeakValue;
                if (!float.IsFinite(value)) { failure = "目标音频会话返回了无效峰值"; continue; }
                peak = Math.Max(peak, Math.Clamp((double)value, 0, 1));
                targetRead = true;
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                failure = ex.Message;
                _refreshedAt = null;
            }
        }
        return failure is not null && !targetRead ? new(null, $"音量识别不可用：{failure}") : new(peak * 100);
    }

    private void Discover(uint processId)
    {
        // 清理异常作为不可用诊断保留，不能从缓存刷新路径逃逸并终止整个运行时。
        var cleanupFailure = ReleaseResources();
        _processId = processId;
        _refreshedAt = Stopwatch.GetTimestamp();
        _discoveryFailure = cleanupFailure?.Message;
        try
        {
            _enumerator = new MMDeviceEnumerator();
            // 定期刷新发现新增会话及非默认设备；会话失效则下一次采样立即重建。
            foreach (var device in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                _devices.Add(device);
                try
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    for (var i = 0; i < sessions.Count; i++)
                    {
                        var session = sessions[i];
                        try
                        {
                            if (session.GetProcessID == processId) { _sessions.Add(session); session = null; }
                        }
                        finally { session?.Dispose(); }
                    }
                }
                catch (Exception ex) when (ex is COMException or InvalidOperationException) { _discoveryFailure = ex.Message; }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { _discoveryFailure = ex.Message; }
    }

    public void Dispose()
    {
        var failure = ReleaseResources();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private Exception? ReleaseResources()
    {
        var resources = _sessions.Cast<IDisposable?>().Concat(_devices).Append(_enumerator).ToArray();
        _sessions.Clear();
        _devices.Clear();
        _enumerator = null;
        _refreshedAt = null;
        return ResourceCleanup.TryDisposeAll(resources);
    }
}
