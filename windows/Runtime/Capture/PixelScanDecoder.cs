using System.Drawing;

namespace Core;

/// <summary>
/// 对来自不同捕获后端的 0xAARRGGBB 扫描线执行统一解码。
/// </summary>
internal static class PixelScanDecoder
{
    public readonly record struct RowMarkers(
        int? GroupHealthY,
        int? GroupRowY,
        int? LegacyBarY,
        int? GroupRowStartY = null,
        int? GroupRowEndY = null,
        int? NameplateRowY = null,
        int? NameplateRowStartY = null,
        int? NameplateRowEndY = null);

    private enum IndexedRowKind
    {
        Main,
        Nameplate,
        Group
    }

    private const int TopRowBlockCount = MainPixelLayout.MaxCapacity;
    private const int TopRowSchemeSpan = MainPixelLayout.SchemeSpan;
    // 第 1 格总在客户区最左侧（最小档位下也只有几个像素宽），搜索窗口不随档位放大，避免误认游戏画面。
    private const int TopRowStartSearchWidth = 510;

    public static Dictionary<int, int> DecodeTopRow(ReadOnlySpan<int> pixels)
        => DecodeIndexedRow(pixels, IndexedRowKind.Main, out _);

    /// <summary>
    /// 解码姓名板行（Row 1）：起始锚点 (0, 2, 162) + 7 格单位映射 + 40 姓名板槽位索引格 + 纯红终止格。
    /// </summary>
    public static Dictionary<int, int> DecodeNameplateRow(ReadOnlySpan<int> pixels)
        => DecodeIndexedRow(pixels, IndexedRowKind.Nameplate, out _);

    /// <summary>
    /// 解码合并队伍行（Row 2）：起始锚点 (0, 2, 161) + 40 队员 × 4 RGB24 生命格 + 队伍状态/光环索引格 + 纯红终止格。
    /// </summary>
    public static (Dictionary<int, int> GroupRowData, Dictionary<int, GroupMemberHealthRaw> GroupHealthData)
        DecodeCombinedGroupRow(ReadOnlySpan<int> pixels)
    {
        var rowData = DecodeIndexedRow(pixels, IndexedRowKind.Group, out var groupHealth);
        return (rowData, groupHealth!);
    }

    /// <summary>
    /// 高分辨率或 UI 缩放下，子框体 SetClipsChildren 裁剪的秘密值字形可能仅落在队伍行下半部分；
    /// 用行末物理像素补齐中点行读为 0 的生命字段。
    /// </summary>
    public static void MergeMissingGroupHealth(
        Dictionary<int, GroupMemberHealthRaw> target,
        IReadOnlyDictionary<int, GroupMemberHealthRaw> fallback)
    {
        foreach (var (slot, sample) in fallback)
        {
            if (!target.TryGetValue(slot, out var existing))
            {
                target[slot] = sample;
                continue;
            }

            var health = existing.Health != 0 ? existing.Health : sample.Health;
            var healthMax = existing.HealthMax != 0 ? existing.HealthMax : sample.HealthMax;
            var incomingHeals = existing.IncomingHeals != 0 ? existing.IncomingHeals : sample.IncomingHeals;
            var healAbsorbs = existing.HealAbsorbs != 0 ? existing.HealAbsorbs : sample.HealAbsorbs;
            if (health != existing.Health
                || healthMax != existing.HealthMax
                || incomingHeals != existing.IncomingHeals
                || healAbsorbs != existing.HealAbsorbs)
            {
                target[slot] = new GroupMemberHealthRaw(health, healthMax, incomingHeals, healAbsorbs);
            }
        }
    }

    private static Dictionary<int, int> DecodeIndexedRow(
        ReadOnlySpan<int> pixels,
        IndexedRowKind kind,
        out Dictionary<int, GroupMemberHealthRaw>? groupHealth)
    {
        var rowData = new Dictionary<int, int>();
        groupHealth = kind == IndexedRowKind.Group ? new Dictionary<int, GroupMemberHealthRaw>() : null;
        var prefixCells = kind switch
        {
            IndexedRowKind.Group => GroupStateLayout.RowPrefixCells,
            IndexedRowKind.Nameplate => NameplateStateLayout.RowPrefixCells,
            _ => 0
        };
        var startX = -1;
        var searchLimit = Math.Min(TopRowStartSearchWidth, pixels.Length);
        for (var x = 0; x < searchLimit; x++)
        {
            var color = Color.FromArgb(pixels[x]);
            if (MatchesRowStart(color, kind))
            {
                startX = x;
                break;
            }
        }

        if (startX < 0)
        {
            return rowData;
        }

        TryFindRowLayout(pixels, startX, kind, prefixCells, out var rowWidth, out var calibratedCapacity);
        var scanStartX = startX;
        if (kind == IndexedRowKind.Group)
        {
            // 合并队伍行前段为 160 格纯 RGB24 生命值，必须先校准整行宽度与容量，否则不猜测数据。
            if (rowWidth <= 0 || calibratedCapacity <= 0)
            {
                return rowData;
            }

            var groupDivisor = calibratedCapacity + 1 + prefixCells;
            ReadGroupHealthCells(pixels, startX, rowWidth, groupDivisor, groupHealth!);
            var firstIndexedNumerator = 2L * prefixCells * rowWidth - groupDivisor;
            scanStartX = Math.Max(
                startX + 1,
                startX + (int)((firstIndexedNumerator + 2L * groupDivisor - 1) / (2L * groupDivisor)));
        }
        else if (kind == IndexedRowKind.Nameplate)
        {
            if (rowWidth > 0 && calibratedCapacity > 0)
            {
                var divisor = calibratedCapacity + 1 + prefixCells;
                var firstIndexedNumerator = 2L * prefixCells * rowWidth - divisor;
                scanStartX = Math.Max(
                    startX + 1,
                    startX + (int)((firstIndexedNumerator + 2L * divisor - 1) / (2L * divisor)));
            }
            else
            {
                while (scanStartX < pixels.Length && IsNameplateRowStartMarker(Color.FromArgb(pixels[scanStartX])))
                {
                    scanStartX++;
                }
            }
        }

        // 记录同一 step 的连续像素段，取段中点以抗光环字形左右边缘露底色。
        var runStep = 0;
        var runStartX = 0;
        var runEndX = 0;
        var maxStep = 0;

        void CommitRun(ReadOnlySpan<int> span)
        {
            if (runStep < 1)
            {
                return;
            }

            var midX = (runStartX + runEndX) / 2;
            if (TryDecodeTopRowBlock(Color.FromArgb(span[midX]), out var midStep, out var midValue)
                && midStep == runStep)
            {
                rowData[runStep] = midValue;
            }
            maxStep = Math.Max(maxStep, runStep);
            runStep = 0;
        }

        for (var x = scanStartX; x < pixels.Length;)
        {
            var color = Color.FromArgb(pixels[x]);
            if (IsTopRowEndMarker(color))
            {
                CommitRun(pixels);
                break;
            }

            if (TryDecodeRgbSpellMarker(color, out var rgbStep, out var capacity))
            {
                CommitRun(pixels);
                // UI 缩放后色条不一定铺满捕获窗口，必须从实际终止格校准宽度。
                if (rowWidth == 0 || calibratedCapacity != capacity)
                {
                    rowWidth = FindRowWidth(pixels, startX, x, rgbStep, capacity, kind, prefixCells);
                    calibratedCapacity = rowWidth > 0 ? capacity : 0;
                }
                if (rowWidth == 0)
                {
                    // 色条不完整时不猜测 RGB 数据，防止把普通索引颜色当成 spellID。
                    return rowData;
                }
                var divisor = capacity + 1 + prefixCells;
                var markerCell = (int)(((2L * (x - startX) + 1) * divisor) / (2L * rowWidth));
                if (markerCell != rgbStep - 1 + prefixCells)
                {
                    x++;
                    continue;
                }

                var payloadCell = rgbStep + prefixCells;
                var payloadX = startX + (int)(((long)(2 * payloadCell + 1) * rowWidth) / (2L * divisor));
                if (payloadX < pixels.Length)
                {
                    rowData[rgbStep] = pixels[payloadX] & 0xFFFFFF;
                }
                maxStep = Math.Max(maxStep, rgbStep + 1);

                // 截屏像素按中心点归属纹理；从下一格的第一个像素继续扫描。
                var nextCell = rgbStep + 1 + prefixCells;
                var nextCellNumerator = 2L * nextCell * rowWidth - divisor;
                var payloadEnd = startX + (int)((nextCellNumerator + 2L * divisor - 1) / (2L * divisor));
                x = Math.Max(x + 1, payloadEnd);
                continue;
            }

            if (TryDecodeTopRowBlock(color, out var step, out _))
            {
                // 未改图的减益图标顶部像素经顶点色衰减后会落到更小的索引号；校验物理格位防止污染其他状态格。
                var validStep = rowWidth > 0 && calibratedCapacity > 0
                    ? step == 1 - prefixCells + (int)(((2L * (x - startX) + 1) * (calibratedCapacity + 1 + prefixCells)) / (2L * rowWidth))
                    : step >= maxStep;
                if (validStep)
                {
                    if (step == runStep)
                    {
                        runEndX = x;
                    }
                    else
                    {
                        CommitRun(pixels);
                        runStep = step;
                        runStartX = x;
                        runEndX = x;
                    }

                    if (step == TopRowBlockCount && x + 1 >= pixels.Length)
                    {
                        CommitRun(pixels);
                        break;
                    }
                    x++;
                    continue;
                }
            }

            CommitRun(pixels);
            x++;
        }

        CommitRun(pixels);
        return rowData;
    }

    private static bool TryFindRowLayout(
        ReadOnlySpan<int> pixels,
        int startX,
        IndexedRowKind kind,
        int prefixCells,
        out int width,
        out int capacity)
    {
        width = 0;
        capacity = 0;
        for (var x = pixels.Length - 1; x > startX; x--)
        {
            if (!IsTopRowEndMarker(Color.FromArgb(pixels[x])))
            {
                continue;
            }

            var endX = x;
            while (x > startX && IsTopRowEndMarker(Color.FromArgb(pixels[x - 1])))
            {
                x--;
            }

            var candidateWidth = endX + 1 - startX;
            foreach (var tier in MainPixelLayout.CapacityTiers)
            {
                var divisor = tier + 1 + prefixCells;
                if (candidateWidth < divisor)
                {
                    continue;
                }

                var firstCenter = startX + (int)((long)candidateWidth / (2L * divisor));
                var endCenter = startX + (int)((long)(2 * divisor - 1) * candidateWidth / (2L * divisor));
                if (firstCenter >= pixels.Length || endCenter >= pixels.Length
                    || !IsTopRowEndMarker(Color.FromArgb(pixels[endCenter])))
                {
                    continue;
                }

                var firstColor = Color.FromArgb(pixels[firstCenter]);
                var firstMatches = kind == IndexedRowKind.Main
                    ? (TryDecodeTopRowBlock(firstColor, out var firstStep, out _) && firstStep == 1)
                        || (TryDecodeRgbSpellMarker(firstColor, out var firstRgbStep, out var firstCap)
                            && firstRgbStep == 1 && firstCap == tier)
                    : MatchesRowStart(firstColor, kind);
                if (!firstMatches)
                {
                    continue;
                }

                if (MatchesTierSampleCell(pixels, startX, candidateWidth, tier, prefixCells))
                {
                    width = candidateWidth;
                    capacity = tier;
                    return true;
                }
            }
        }

        return false;
    }

    private static bool MatchesTierSampleCell(
        ReadOnlySpan<int> pixels,
        int startX,
        int width,
        int tier,
        int prefixCells)
    {
        var divisor = tier + 1 + prefixCells;
        var minTailStep = Math.Max(prefixCells > 0 ? 1 : 2, tier - 64);
        for (var step = tier; step >= minTailStep; step--)
        {
            var status = CheckTierStepCell(pixels, startX, width, tier, divisor, prefixCells, step);
            if (status != 0)
            {
                return status > 0;
            }
        }

        // 姓名板行尾部可能全部为空黑槽；回退到前段有效格（如 7 格映射或首成员格）核验档位。
        // 前段相邻档位在极小格号处可能偶然重叠，需连续核验多个非黑格均精确吻合才能确认档位。
        var leadStart = prefixCells > 0 ? 1 : 2;
        var leadEnd = Math.Min(tier, 64);
        var matchedCount = 0;
        for (var step = leadStart; step <= leadEnd; step++)
        {
            var status = CheckTierStepCell(pixels, startX, width, tier, divisor, prefixCells, step);
            if (status < 0)
            {
                return false;
            }
            if (status > 0 && ++matchedCount >= 8)
            {
                return true;
            }
        }

        return matchedCount > 0;
    }

    // 返回 0=黑底继续，1=命中当前档位，-1=不匹配当前档位。
    private static int CheckTierStepCell(
        ReadOnlySpan<int> pixels,
        int startX,
        int width,
        int tier,
        int divisor,
        int prefixCells,
        int step)
    {
        var cell = step - 1 + prefixCells;
        var center = startX + (int)((long)(2 * cell + 1) * width / (2L * divisor));
        if (center < 0 || center >= pixels.Length)
        {
            return -1;
        }

        var raw = pixels[center] & 0xFFFFFF;
        if (raw == 0)
        {
            return 0;
        }

        var color = Color.FromArgb(pixels[center]);
        if (TryDecodeTopRowBlock(color, out var decodedStep, out _) && decodedStep == step)
        {
            return 1;
        }

        if (step < tier && TryDecodeRgbSpellMarker(color, out var rgbStep, out var rgbCap)
            && rgbStep == step && rgbCap == tier)
        {
            return 1;
        }

        return -1;
    }

    private static int FindRowWidth(
        ReadOnlySpan<int> pixels,
        int startX,
        int markerX,
        int markerStep,
        int capacity,
        IndexedRowKind kind,
        int prefixCells)
    {
        var divisor = capacity + 1 + prefixCells;
        for (var x = markerX + 1; x < pixels.Length; x++)
        {
            if (!IsTopRowEndMarker(Color.FromArgb(pixels[x])))
            {
                continue;
            }

            // RGB 数据也可能恰好为纯红；候选终止格必须与已观察到的标记和行内数据格同时吻合。
            while (x + 1 < pixels.Length && IsTopRowEndMarker(Color.FromArgb(pixels[x + 1])))
            {
                x++;
            }
            var width = x + 1 - startX;
            if (width < divisor)
            {
                continue;
            }

            if (prefixCells > 0)
            {
                var firstCenter = startX + (int)((long)width / (2L * divisor));
                if (firstCenter >= pixels.Length || !MatchesRowStart(Color.FromArgb(pixels[firstCenter]), kind))
                {
                    continue;
                }
            }

            var markerCell = markerStep - 1 + prefixCells;
            var markerCenter = startX + (int)((long)(2 * markerCell + 1) * width / (2L * divisor));
            if (markerCenter < 0 || markerCenter >= pixels.Length || pixels[markerCenter] != pixels[markerX])
            {
                continue;
            }

            var lastCell = capacity - 1 + prefixCells;
            var lastCenter = startX + (int)((long)(2 * lastCell + 1) * width / (2L * divisor));
            if (lastCenter < pixels.Length
                && TryDecodeTopRowBlock(Color.FromArgb(pixels[lastCenter]), out var lastStep, out _)
                && lastStep == capacity)
            {
                return width;
            }

            // 最后两格也允许是一组 RGB 施法格，此时末格没有普通索引。
            var lastMarkerCell = capacity - 2 + prefixCells;
            var lastMarkerCenter = startX + (int)((long)(2 * lastMarkerCell + 1) * width / (2L * divisor));
            if (lastMarkerCenter >= 0 && lastMarkerCenter < pixels.Length
                && TryDecodeRgbSpellMarker(Color.FromArgb(pixels[lastMarkerCenter]), out lastStep, out var lastCapacity)
                && lastStep == capacity - 1 && lastCapacity == capacity)
            {
                return width;
            }

            if (MatchesTierSampleCell(pixels, startX, width, capacity, prefixCells))
            {
                return width;
            }
        }
        return 0;
    }

    public static RowMarkers FindRowMarkers(ReadOnlySpan<int> pixels, int width, int height)
    {
        if (width <= 0 || height <= 0 || pixels.Length < width * height)
        {
            return default;
        }

        int? groupHealthStart = null, groupHealthEnd = null;
        int? nameplateRowStart = null, nameplateRowEnd = null;
        int? groupRowStart = null, groupRowEnd = null;
        int? legacyBarY = null;

        for (var y = 0; y < height; y++)
        {
            var color = Color.FromArgb(pixels[y * width]);
            if (legacyBarY is null && IsRedMarker(color))
            {
                legacyBarY = y;
            }

            if (y == 0)
            {
                continue;
            }

            if (IsGroupHealthStartMarker(color))
            {
                groupHealthStart ??= y;
                groupHealthEnd = y;
            }
            else if (IsNameplateRowStartMarker(color))
            {
                nameplateRowStart ??= y;
                nameplateRowEnd = y;
            }
            else if (IsGroupRowStartMarker(color))
            {
                groupRowStart ??= y;
                groupRowEnd = y;
            }
        }

        static int? Midpoint(int? first, int? last)
            => first is { } a && last is { } b ? (a + b) / 2 : null;

        return new RowMarkers(
            Midpoint(groupHealthStart, groupHealthEnd),
            Midpoint(groupRowStart, groupRowEnd),
            legacyBarY,
            groupRowStart,
            groupRowEnd,
            Midpoint(nameplateRowStart, nameplateRowEnd),
            nameplateRowStart,
            nameplateRowEnd);
    }

    public static Dictionary<int, int> DecodeMarkerRow(ReadOnlySpan<int> rowPixels)
    {
        var barData = new Dictionary<int, int>();
        var segIndex = 0;
        var x = 0;
        var pendingRed = false;

        while (x < rowPixels.Length)
        {
            var color = Color.FromArgb(rowPixels[x]);
            if (IsGrayEndMarker(color))
            {
                break;
            }

            if (pendingRed && IsRedGreenMarker(color))
            {
                pendingRed = false;
                segIndex++;
                var (value, nextX) = ConsumeValueFrom(rowPixels, x + 1, alreadySawWhite: false);
                barData[segIndex] = Math.Max(0, value - 1);
                x = nextX;
                continue;
            }

            if (IsRedMarker(color))
            {
                pendingRed = true;
                x++;
                continue;
            }

            if (IsWhite(color))
            {
                var prevWhite = x > 0 && IsWhite(Color.FromArgb(rowPixels[x - 1]));
                if (!prevWhite)
                {
                    pendingRed = false;
                    segIndex++;
                    var (value, nextX) = ConsumeValueFrom(rowPixels, x + 1, alreadySawWhite: true);
                    barData[segIndex] = Math.Max(0, value - 1);
                    x = nextX;
                    continue;
                }
            }

            x++;
        }

        return barData;
    }

    public static Dictionary<int, GroupMemberHealthRaw> DecodeGroupHealthRow(ReadOnlySpan<int> rowPixels)
    {
        var result = new Dictionary<int, GroupMemberHealthRaw>();
        var startX = -1;
        for (var x = 0; x < Math.Min(TopRowStartSearchWidth, rowPixels.Length); x++)
        {
            if (IsGroupHealthStartMarker(Color.FromArgb(rowPixels[x])))
            {
                startX = x;
                break;
            }
        }

        if (startX < 0)
        {
            return result;
        }

        var rowWidth = FindGroupHealthRowWidth(rowPixels, startX);
        if (rowWidth <= 0)
        {
            return result;
        }

        ReadGroupHealthCells(rowPixels, startX, rowWidth, GroupStateLayout.HealthRowTotalCells, result);
        return result;
    }

    private static void ReadGroupHealthCells(
        ReadOnlySpan<int> rowPixels,
        int startX,
        int rowWidth,
        int totalCells,
        Dictionary<int, GroupMemberHealthRaw> target)
    {
        static int ReadCell(ReadOnlySpan<int> pixels, int originX, int width, int cells, int cell)
        {
            var cx = originX + (int)((2L * cell + 1) * width / (2L * cells));
            return cx >= 0 && cx < pixels.Length ? pixels[cx] & 0xFFFFFF : 0;
        }

        for (var slot = 1; slot <= GroupStateLayout.SlotCount; slot++)
        {
            var baseCell = 1 + (slot - 1) * GroupStateLayout.HealthRowFieldsPerSlot;
            var health = ReadCell(rowPixels, startX, rowWidth, totalCells, baseCell);
            var healthMax = ReadCell(rowPixels, startX, rowWidth, totalCells, baseCell + 1);
            var incomingHeals = ReadCell(rowPixels, startX, rowWidth, totalCells, baseCell + 2);
            var healAbsorbs = ReadCell(rowPixels, startX, rowWidth, totalCells, baseCell + 3);
            if (health != 0 || healthMax != 0 || incomingHeals != 0 || healAbsorbs != 0)
            {
                target[slot] = new GroupMemberHealthRaw(health, healthMax, incomingHeals, healAbsorbs);
            }
        }
    }

    private static int FindGroupHealthRowWidth(ReadOnlySpan<int> pixels, int startX)
    {
        const int totalCells = GroupStateLayout.HealthRowTotalCells;
        for (var x = pixels.Length - 1; x > startX; x--)
        {
            if (!IsTopRowEndMarker(Color.FromArgb(pixels[x])))
            {
                continue;
            }

            var endX = x;
            while (x > startX && IsTopRowEndMarker(Color.FromArgb(pixels[x - 1])))
            {
                x--;
            }

            var width = endX + 1 - startX;
            if (width < totalCells)
            {
                continue;
            }

            var startCenter = startX + (int)(width / (2L * totalCells));
            var endCenter = startX + (int)((2L * (totalCells - 1) + 1) * width / (2L * totalCells));
            if (startCenter < pixels.Length && endCenter < pixels.Length
                && IsGroupHealthStartMarker(Color.FromArgb(pixels[startCenter]))
                && IsTopRowEndMarker(Color.FromArgb(pixels[endCenter])))
            {
                return width;
            }
        }

        return 0;
    }

    private static (int Value, int NextX) ConsumeValueFrom(
        ReadOnlySpan<int> row,
        int fromX,
        bool alreadySawWhite)
    {
        var sx = fromX;
        var needWhite = !alreadySawWhite;
        while (sx < row.Length)
        {
            var color = Color.FromArgb(row[sx]);
            if (IsGrayEndMarker(color))
            {
                return (0, row.Length);
            }

            if (IsRedMarker(color))
            {
                return (0, sx);
            }

            if (needWhite)
            {
                if (IsWhite(color))
                {
                    needWhite = false;
                }

                sx++;
                continue;
            }

            if (IsWhite(color))
            {
                sx++;
                continue;
            }

            return (color.G, sx + 1);
        }

        return (0, row.Length);
    }

    private static bool MatchesRowStart(Color color, IndexedRowKind kind)
        => kind switch
        {
            IndexedRowKind.Main => TryDecodeTopRowBlock(color, out var step, out _) && step == 1,
            IndexedRowKind.Nameplate => IsNameplateRowStartMarker(color),
            IndexedRowKind.Group => IsGroupRowStartMarker(color),
            _ => false
        };

    private static bool IsGroupHealthStartMarker(Color color)
        => color.R == 0
           && color.G == GroupStateLayout.HealthRowStartGreen
           && color.B == GroupStateLayout.HealthRowStartBlue;

    private static bool IsNameplateRowStartMarker(Color color)
        => color.R == 0
           && color.G == NameplateStateLayout.RowStartGreen
           && color.B == NameplateStateLayout.RowStartBlue;

    private static bool IsGroupRowStartMarker(Color color)
        => color.R == 0
           && color.G == GroupStateLayout.RowStartGreen
           && color.B == GroupStateLayout.RowStartBlue;

    private static bool IsRedMarker(Color color) => color.R == 1 && color.G == 0 && color.B == 0;
    private static bool IsRedGreenMarker(Color color) => color.R == 1 && color.G == 1 && color.B == 0;
    private static bool IsWhite(Color color) => color.R == 255 && color.G == 255 && color.B == 255;
    private static bool IsGrayEndMarker(Color color) => color.R == 200 && color.G == 200 && color.B == 200;
    private static bool IsTopRowEndMarker(Color color)
        => color.R == MainPixelLayout.EndMarkerRed && color.G == 0 && color.B == 0;

    private static bool TryDecodeRgbSpellMarker(Color color, out int step, out int capacity)
    {
        step = 0;
        capacity = 0;
        if (color.R is < MainPixelLayout.RgbMarkerBaseRed or > MainPixelLayout.RgbMarkerMaxRed
            || color.G == 0
            || color.B is < MainPixelLayout.MinCapacityTierSchemes or > MainPixelLayout.MaxCapacityTierSchemes)
        {
            return false;
        }

        step = (color.R - MainPixelLayout.RgbMarkerBaseRed) * TopRowSchemeSpan + color.G;
        capacity = color.B * TopRowSchemeSpan;
        return step >= 1 && step < capacity && capacity <= TopRowBlockCount;
    }

    private static bool TryDecodeTopRowBlock(Color color, out int step, out int value)
    {
        step = 0;
        value = 0;

        if (color.G is < 1 or > TopRowSchemeSpan || color.R > MainPixelLayout.MaxScheme)
        {
            return false;
        }

        step = (color.R * TopRowSchemeSpan) + color.G;
        if (step is < 1 or > TopRowBlockCount)
        {
            step = 0;
            return false;
        }

        value = color.B;
        return true;
    }
}
