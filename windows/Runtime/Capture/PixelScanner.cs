using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Core;

public readonly record struct GroupMemberHealthRaw(
    int Health,
    int HealthMax,
    int IncomingHeals,
    int HealAbsorbs);

public sealed record ScreenScanResult(
    IReadOnlyDictionary<int, int>? RowData,
    IReadOnlyDictionary<int, int> BarData,
    IReadOnlyDictionary<int, GroupMemberHealthRaw> GroupHealthData,
    string? FailureReason,
    IReadOnlyDictionary<int, int>? GroupRowData = null,
    IReadOnlyDictionary<int, int>? NameplateRowData = null)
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
    }

    public ScreenScanResult ScanScreenData()
    {
        IReadOnlyDictionary<int, int> emptyBars = System.Collections.Frozen.FrozenDictionary<int, int>.Empty;
        IReadOnlyDictionary<int, GroupMemberHealthRaw> emptyGroupHealth = System.Collections.Frozen.FrozenDictionary<int, GroupMemberHealthRaw>.Empty;
        var hwnd = _processLocator.FindFrontmostWindow();
        if (hwnd == 0)
        {
            return new ScreenScanResult(
                null,
                emptyBars,
                emptyGroupHealth,
                $"等待所选游戏程序的可见窗口（{_processLocator.DescribeConfiguredPaths()}）");
        }

        if (NativeMethods.IsIconic(hwnd))
        {
            return new ScreenScanResult(null, emptyBars, emptyGroupHealth, "最靠前的目标进程窗口已最小化");
        }

        var point = new NativeMethods.Point(0, 0);
        if (!NativeMethods.ClientToScreen(hwnd, ref point))
        {
            return new ScreenScanResult(
                null,
                emptyBars,
                emptyGroupHealth,
                $"无法获取目标窗口的屏幕坐标，Win32 错误码: {Marshal.GetLastWin32Error()}");
        }

        if (!NativeMethods.GetClientRect(hwnd, out var rect))
        {
            return new ScreenScanResult(
                null,
                emptyBars,
                emptyGroupHealth,
                $"无法获取目标窗口的客户区尺寸，Win32 错误码: {Marshal.GetLastWin32Error()}");
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            return new ScreenScanResult(null, emptyBars, emptyGroupHealth, $"目标窗口客户区尺寸无效: {width}×{height}");
        }

        try
        {
            var rowData = ScanTopRow(point.X, point.Y, width);
            var markers = FindGridMarkersY(point.X, point.Y, height);
            var barData = markers.LegacyBarY is null
                ? emptyBars
                : ScanLeftMarkerRow(point.X, point.Y + markers.LegacyBarY.Value, width);
            IReadOnlyDictionary<int, GroupMemberHealthRaw> groupHealthData = emptyGroupHealth;
            IReadOnlyDictionary<int, int>? groupRowData = null;
            IReadOnlyDictionary<int, int>? nameplateRowData = markers.NameplateRowY is { } nameplateY
                ? ScanNameplateRow(point.X, point.Y + nameplateY, width)
                : null;
            if (markers.GroupRowY is { } groupY)
            {
                var (decodedGroupRow, decodedHealth) = ScanCombinedGroupRow(point.X, point.Y + groupY, width);
                if (markers.GroupRowEndY is { } groupEndY && groupEndY > groupY)
                {
                    var (_, endHealth) = ScanCombinedGroupRow(point.X, point.Y + groupEndY, width);
                    PixelScanDecoder.MergeMissingGroupHealth(decodedHealth, endHealth);
                }
                groupRowData = decodedGroupRow;
                groupHealthData = decodedHealth;
            }
            else if (markers.GroupHealthY is { } legacyHealthY)
            {
                groupHealthData = ScanGroupHealthRow(point.X, point.Y + legacyHealthY, width);
            }
            var result = rowData.Count == 0
                ? new ScreenScanResult(null, barData, groupHealthData, "未找到有效的状态像素起始标记", groupRowData, nameplateRowData)
                : new ScreenScanResult(
                    rowData,
                    barData,
                    groupHealthData,
                    null,
                    groupRowData,
                    nameplateRowData);
            return result with { TargetWindowHandle = hwnd };
        }
        catch (Exception ex)
        {
            return new ScreenScanResult(null, emptyBars, emptyGroupHealth, $"{ex.GetType().Name}: {ex.Message}");
        }
    }


    private Dictionary<int, int> ScanTopRow(int baseX, int baseY, int width)
    {
        var pixels = Capture("top", baseX, baseY, width, 1);
        return PixelScanDecoder.DecodeTopRow(pixels);
    }

    private const int DefaultMarkerStripHeight = 128;

    private PixelScanDecoder.RowMarkers FindGridMarkersY(int baseX, int baseY, int height)
    {
        PixelScanDecoder.RowMarkers ReadMarkers(int rows)
        {
            var pixels = Capture("left", baseX, baseY, 1, rows);
            return PixelScanDecoder.FindRowMarkers(pixels, 1, rows);
        }

        // 三行锚点总位于窗口顶部；至少扫描 128px 以确保新显示的姓名板/队伍行立即可见。
        var initialHeight = _markerSearchHeight > 0
            ? Math.Min(height, Math.Max(_markerSearchHeight, DefaultMarkerStripHeight))
            : Math.Min(height, DefaultMarkerStripHeight);
        var found = ReadMarkers(initialHeight);
        var hasModernRow = found.GroupHealthY is not null || found.GroupRowY is not null || found.NameplateRowY is not null;
        if (!hasModernRow && found.LegacyBarY is null && initialHeight < height)
        {
            found = ReadMarkers(height);
        }

        var maxModernY = Math.Max(Math.Max(found.GroupHealthY ?? 0, found.GroupRowY ?? 0), found.NameplateRowY ?? 0);
        _markerSearchHeight = maxModernY > 0
            ? Math.Min(height, Math.Max(maxModernY + 16, DefaultMarkerStripHeight))
            : 0;
        return found;
    }

    private Dictionary<int, int> ScanNameplateRow(int baseX, int rowScreenY, int width)
    {
        var pixels = Capture("nameplateRow", baseX, rowScreenY, width, 1);
        return PixelScanDecoder.DecodeNameplateRow(pixels);
    }

    private (Dictionary<int, int> GroupRowData, Dictionary<int, GroupMemberHealthRaw> GroupHealthData)
        ScanCombinedGroupRow(int baseX, int rowScreenY, int width)
    {
        var pixels = Capture("groupRow", baseX, rowScreenY, width, 1);
        return PixelScanDecoder.DecodeCombinedGroupRow(pixels);
    }

    private Dictionary<int, int> ScanLeftMarkerRow(int baseX, int rowScreenY, int width)
    {
        var rowPixels = Capture("marker", baseX, rowScreenY, width, 1);
        return PixelScanDecoder.DecodeMarkerRow(rowPixels);
    }

    /// <summary>
    /// 扫描队伍生命值 RGB 行：1 起始锚点 + 40 队员 × 4 RGB24 字段 + 1 纯红终止格。
    /// </summary>
    private Dictionary<int, GroupMemberHealthRaw> ScanGroupHealthRow(int baseX, int rowScreenY, int width)
    {
        var pixels = Capture("groupHealth", baseX, rowScreenY, width, 1);
        return PixelScanDecoder.DecodeGroupHealthRow(pixels);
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
