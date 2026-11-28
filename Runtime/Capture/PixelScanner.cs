using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Shigure;

public sealed record ScreenScanResult(
    IReadOnlyDictionary<int, int>? RowData,
    IReadOnlyDictionary<int, int> BarData,
    IReadOnlyDictionary<int, int> HealAbsorbData,
    string? FailureReason)
{
    internal nint TargetWindowHandle { get; init; }
}

public sealed class PixelScanner : IRuntimeScreenScanner
{
    private readonly WowProcessLocator _processLocator;
    private readonly Dictionary<string, CaptureBuffer> _buffers = new();
    private int _markerSearchHeight;

    internal PixelScanner(WowProcessLocator processLocator)
    {
        _processLocator = processLocator;
        try
        {
            NativeMethods.SetProcessDPIAware();
        }
        catch
        {
            // DPI awareness is best effort.
        }
    }

    public ScreenScanResult ScanScreenData()
    {
        var emptyBars = new Dictionary<int, int>();
        var emptyAbsorb = new Dictionary<int, int>();
        var hwnd = _processLocator.FindFrontmostWindow();
        if (hwnd == 0)
        {
            return new ScreenScanResult(
                null,
                emptyBars,
                emptyAbsorb,
                $"等待所选游戏程序的可见窗口（{_processLocator.DescribeConfiguredPaths()}）");
        }

        if (NativeMethods.IsIconic(hwnd))
        {
            return new ScreenScanResult(null, emptyBars, emptyAbsorb, "最靠前的目标进程窗口已最小化");
        }

        var point = new NativeMethods.Point(0, 0);
        if (!NativeMethods.ClientToScreen(hwnd, ref point))
        {
            return new ScreenScanResult(
                null,
                emptyBars,
                emptyAbsorb,
                $"无法获取目标窗口的屏幕坐标，Win32 错误码: {Marshal.GetLastWin32Error()}");
        }

        if (!NativeMethods.GetClientRect(hwnd, out var rect))
        {
            return new ScreenScanResult(
                null,
                emptyBars,
                emptyAbsorb,
                $"无法获取目标窗口的客户区尺寸，Win32 错误码: {Marshal.GetLastWin32Error()}");
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            return new ScreenScanResult(null, emptyBars, emptyAbsorb, $"目标窗口客户区尺寸无效: {width}×{height}");
        }

        try
        {
            var rowData = ScanTopRow(point.X, point.Y, width);
            var (gridY, legacyBarY) = FindGridMarkersY(point.X, point.Y, height);
            var barData = legacyBarY is null
                ? emptyBars
                : ScanLeftMarkerRow(point.X, point.Y + legacyBarY.Value, width);
            var healAbsorbData = gridY is null
                ? emptyAbsorb
                : ScanHealAbsorbGrid(point.X, point.Y, width, height, gridY.Value);
            var result = rowData.Count == 0
                ? new ScreenScanResult(null, barData, healAbsorbData, "未找到有效的状态像素起始标记")
                : new ScreenScanResult(
                    rowData,
                    barData,
                    healAbsorbData,
                    null);
            return result with { TargetWindowHandle = hwnd };
        }
        catch (Exception ex)
        {
            return new ScreenScanResult(null, emptyBars, emptyAbsorb, $"{ex.GetType().Name}: {ex.Message}");
        }
    }


    private Dictionary<int, int> ScanTopRow(int baseX, int baseY, int width)
    {
        var pixels = Capture("top", baseX, baseY, width, 1);
        return PixelScanDecoder.DecodeTopRow(pixels);
    }

    private (int? GridY, int? LegacyBarY) FindGridMarkersY(int baseX, int baseY, int height)
    {
        (int? GridY, int? LegacyBarY) ReadMarkers(int rows)
        {
            var pixels = Capture("left", baseX, baseY, 1, rows);
            var legacy = PixelScanDecoder.FindCountBarsMarkerY(pixels, 1, rows);
            return legacy is not null ? (legacy + 1, legacy)
                : (PixelScanDecoder.FindHealAbsorbGridY(pixels, 1, rows), null);
        }
        var searchHeight = _markerSearchHeight > 0 ? Math.Min(height, _markerSearchHeight) : height;
        var found = ReadMarkers(searchHeight);
        // 每次验证缓存位置；布局向下移动或标记消失时恢复完整搜索。
        if (found.GridY is null && searchHeight < height) found = ReadMarkers(height);
        _markerSearchHeight = found.GridY is { } grid ? Math.Min(height, grid + 1) : 0;
        return found;
    }

    private Dictionary<int, int> ScanLeftMarkerRow(int baseX, int rowScreenY, int width)
    {
        var rowPixels = Capture("marker", baseX, rowScreenY, width, 1);
        return PixelScanDecoder.DecodeMarkerRow(rowPixels);
    }

    /// <summary>
    /// 扫描治疗吸收网格：读纯白块右侧第一个非白像素；(G-1)*4 为吸收百分比，B 为单位编号（1..40）。
    /// </summary>
    private Dictionary<int, int> ScanHealAbsorbGrid(int baseX, int baseY, int width, int height, int gridY)
    {
        var rows = Math.Min(8, Math.Max(0, height - gridY));
        if (rows == 0)
        {
            return new Dictionary<int, int>();
        }

        var pixels = Capture("grid", baseX, baseY + gridY, width, rows);

        return PixelScanDecoder.DecodeHealAbsorbGrid(pixels, width, rows, 0);
    }

    private int[] Capture(string name, int x, int y, int width, int height)
    {
        if (!_buffers.TryGetValue(name, out var buffer) || buffer.Bitmap.Width != width || buffer.Bitmap.Height != height)
        {
            // 新资源创建成功后才替换；创建失败仍保留可用旧缓冲，允许下一帧恢复。
            var replacement = new CaptureBuffer(width, height);
            var previous = buffer;
            _buffers[name] = replacement;
            buffer = replacement;
            previous?.Dispose();
        }
        buffer.Graphics.CopyFromScreen(x, y, 0, 0, new Size(width, height), CopyPixelOperation.SourceCopy);
        var data = buffer.Bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var row = 0; row < height; row++)
                Marshal.Copy(IntPtr.Add(data.Scan0, row * data.Stride), buffer.Pixels, row * width, width);
        }
        finally { buffer.Bitmap.UnlockBits(data); }
        return buffer.Pixels;
    }

    private sealed class CaptureBuffer : IDisposable
    {
        internal Bitmap Bitmap { get; }
        internal Graphics Graphics { get; }
        internal int[] Pixels { get; }
        internal CaptureBuffer(int width, int height)
        {
            Pixels = new int[checked(width * height)];
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            try { Graphics = Graphics.FromImage(bitmap); }
            catch { bitmap.Dispose(); throw; }
            Bitmap = bitmap;
        }
        public void Dispose()
        {
            try { Graphics.Dispose(); }
            finally { Bitmap.Dispose(); }
        }
    }

    public void Dispose()
    {
        var resources = _buffers.Values.ToArray();
        _buffers.Clear();
        var failure = ResourceCleanup.TryDisposeAll(resources);
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
