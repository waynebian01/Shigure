using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Shigure;

// 未连接诊断监听器时不读时钟、不分配计时对象。
internal static class RuntimeMetrics
{
    internal static readonly Meter Meter = new("Shigure.Runtime", "1.0");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("shigure.stage.duration", "ms");
    internal static Measurement Measure(string stage) => new(stage);
    internal readonly struct Measurement : IDisposable
    {
        private readonly string _stage;
        private readonly long _start;
        private readonly bool _enabled;
        internal Measurement(string stage)
        {
            _stage = stage;
            _enabled = Duration.Enabled;
            _start = _enabled ? Stopwatch.GetTimestamp() : 0;
        }
        public void Dispose()
        {
            if (_enabled) Duration.Record(Stopwatch.GetElapsedTime(_start).TotalMilliseconds,
                new KeyValuePair<string, object?>("stage", _stage));
        }
    }
}
