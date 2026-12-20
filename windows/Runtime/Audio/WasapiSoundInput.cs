using NAudio.Wave;

namespace Core;

internal sealed class WasapiSoundInput : IRuntimeSoundInput
{
    private readonly object _gate = new();
    private readonly object _eventGate = new();
    private readonly TimeProvider _timeProvider;
    private readonly Func<IWaveIn> _createCapture;
    private readonly Func<string, IReadOnlyList<SoundFingerprint>> _loadTemplates;
    private IReadOnlyList<string>? _lastNames;
    private bool _lastEnabled;
    private TimeSpan MonotonicNow => _timeProvider.GetElapsedTime(0, _timeProvider.GetTimestamp());
    internal WasapiSoundInput(TimeProvider? timeProvider = null, Func<IWaveIn>? createCapture = null,
        Func<string, IReadOnlyList<SoundFingerprint>>? loadTemplates = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _createCapture = createCapture ?? (() => new WasapiLoopbackCapture());
        _loadTemplates = loadTemplates ?? LoadTemplates;
    }
    private readonly Queue<SoundRecognitionEvent> _events = new();
    private readonly SlidingBuffer<float> _samples = new(SoundFingerprint.Window);
    private readonly float[] _window = new float[SoundFingerprint.Window];
    private readonly SlidingBuffer<float[]> _frames = new(90);
    private readonly Stack<float[]> _framePool = new(96);
    private readonly Dictionary<string, long> _lastMatched = new(StringComparer.Ordinal);
    private readonly HashSet<string> _latched = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _quietFrames = new(StringComparer.Ordinal);
    private sealed record TemplateGroup(string Name, SoundFingerprint[] Templates, int MaxFrames);
    private TemplateGroup[] _groups = [];
    private int _maxFrames;
    private volatile IWaveIn? _capture;
    private string _configuration = "";
    private long _frameNumber;
    private long _eventId;
    private TimeSpan? _lastDataAt;
    private TimeSpan _retryAfter;
    private volatile bool _needsRestart;
    public string? FailureReason { get; private set; }

    public void Configure(IReadOnlyList<string> names, bool enabled)
    {
        if (ReferenceEquals(names, _lastNames) && enabled == _lastEnabled && !_needsRestart
            && (_capture is not null || !enabled || names.Count == 0)) return;
        _lastNames = names;
        _lastEnabled = enabled;
        var configuration = enabled ? string.Join('\n', names.Order(StringComparer.Ordinal)) : "";
        if (configuration == _configuration && (!_needsRestart && _capture is not null || configuration.Length == 0)) return;
        if (configuration == _configuration && MonotonicNow < _retryAfter) return;
        Stop();
        _configuration = configuration;
        FailureReason = null;
        if (configuration.Length == 0) return;
        try
        {
            var templates = new List<(string, SoundFingerprint)>();
            foreach (var name in names)
            {
                var loaded = _loadTemplates(name);
                if (loaded.Count == 0) throw new InvalidOperationException($"找不到音效“{name}”，请重新导入。");
                templates.AddRange(loaded.Select(fingerprint => (name, fingerprint)));
            }
            if (templates.Count == 0) throw new InvalidOperationException("找不到所选音效，请重新导入。");
            lock (_gate)
            {
                _groups = templates.GroupBy(template => template.Item1, StringComparer.Ordinal)
                    .Select(group => new TemplateGroup(group.Key, group.Select(template => template.Item2).ToArray(),
                        group.Max(template => template.Item2.Frames.Length))).ToArray();
                _maxFrames = _groups.Max(group => group.MaxFrames);
            }
            var capture = _createCapture();
            // 从配置格式开始即接管所有权；后续任一步失败都由 Stop 释放。
            _capture = capture;
            capture.WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(SoundFingerprint.SampleRate, 1);
            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnRecordingStopped;
            capture.StartRecording();
        }
        catch (Exception ex)
        {
            Stop();
            FailureReason = $"声音识别不可用：{ex.Message}";
            _retryAfter = MonotonicNow + TimeSpan.FromSeconds(5);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null || !ReferenceEquals(sender, _capture)) return;
        lock (_gate)
        {
            // 进入锁之前可能已切换捕获器，旧回调不得破坏新会话。
            if (!ReferenceEquals(sender, _capture)) return;
            FailureReason = $"音频捕获中断：{e.Exception.Message}";
            _retryAfter = MonotonicNow + TimeSpan.FromSeconds(5);
            lock (_eventGate) _events.Clear();
            _needsRestart = true;
        }
    }

    private static IReadOnlyList<SoundFingerprint> LoadTemplates(string name)
        => SoundCatalog.GetFiles(name).Select(file => SoundFingerprint.Create(SoundCatalog.ReadMono(file))).ToArray();

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(sender, _capture)) return;
            var now = MonotonicNow;
            // 无声音时 loopback 不发事件，断流后不能拼接断流前后的频谱。
            if (_lastDataAt is null || now - _lastDataAt.Value > TimeSpan.FromMilliseconds(250))
            {
                _samples.Clear();
                ClearFrames();
                _lastMatched.Clear();
                _latched.Clear();
                _quietFrames.Clear();
            }
            _lastDataAt = now;
            for (var i = 0; i + 4 <= e.BytesRecorded; i += 4)
            {
                _samples.Add(BitConverter.ToSingle(e.Buffer, i));
                if (_samples.Count < SoundFingerprint.Window) continue;
                _samples.CopyTo(_window);
                var frame = _framePool.Count > 0 ? _framePool.Pop() : new float[SoundFingerprint.Bands + 1];
                SoundFingerprint.AnalyzeInto(_window, frame);
                _frames.Add(frame);
                _samples.RemoveFirst(SoundFingerprint.Hop);
                _frameNumber++;
                foreach (var group in _groups)
                {
                    var name = group.Name;
                    double score = 0;
                    foreach (var template in group.Templates)
                        if (_frames.Count >= template.Frames.Length)
                            score = Math.Max(score, template.Match(_frames, _frames.Count - template.Frames.Length));
                    if (score < 0.85)
                    {
                        _quietFrames.TryGetValue(name, out var quiet);
                        _quietFrames[name] = quiet + 1;
                        if (quiet >= 19) _latched.Remove(name);
                    }
                    else _quietFrames[name] = 0;
                    if (score < 0.90 || _latched.Contains(name)) continue;
                    if (_lastMatched.TryGetValue(name, out var previous)
                        && _frameNumber - previous < group.MaxFrames) continue;
                    _lastMatched[name] = _frameNumber;
                    _latched.Add(name);
                    lock (_eventGate)
                    {
                        if (_events.Count == 16) _events.Dequeue();
                        _events.Enqueue(new SoundRecognitionEvent(name, ++_eventId)
                            { DetectedTimestamp = _timeProvider.GetTimestamp() });
                    }
                }
                if (_frames.Count > _maxFrames + 10)
                {
                    var drop = _frames.Count - _maxFrames;
                    for (var d = 0; d < drop; d++)
                    {
                        if (_framePool.Count < 128) _framePool.Push(_frames[d]);
                    }
                    _frames.RemoveFirst(drop);
                }
            }
        }
    }

    public SoundRecognitionEvent? ReadEvent()
    {
        lock (_eventGate)
        {
            while (_events.TryDequeue(out var sound))
                if (sound.DetectedTimestamp is { } stamp
                    && _timeProvider.GetElapsedTime(stamp) < TimeSpan.FromSeconds(1)) return sound;
            return null;
        }
    }

    private void Stop()
    {
        var capture = _capture;
        _capture = null;
        if (capture is not null)
        {
            capture.DataAvailable -= OnDataAvailable;
            capture.RecordingStopped -= OnRecordingStopped;
            try
            {
                // NAudio.Dispose 会等待采集线程退出，不能在持有 _gate 时调用。
                try { capture.StopRecording(); }
                finally { capture.Dispose(); }
            }
            catch (Exception ex)
            {
                FailureReason = $"音频设备关闭失败：{ex.Message}";
            }
        }
        _needsRestart = false;
        lock (_gate)
        {
            lock (_eventGate) _events.Clear();
            _samples.Clear();
            ClearFrames();
            _groups = [];
            _maxFrames = 0;
            _lastMatched.Clear();
            _latched.Clear();
            _quietFrames.Clear();
            _frameNumber = 0;
            _lastDataAt = null;
        }
    }

    private void ClearFrames()
    {
        for (var i = 0; i < _frames.Count; i++)
        {
            if (_framePool.Count < 128) _framePool.Push(_frames[i]);
        }
        _frames.Clear();
    }

    public void Dispose() => Stop();
}
