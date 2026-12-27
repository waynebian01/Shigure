namespace Core;

/// <summary>
/// 顶部三行色块协议的容量与索引编码契约，与插件 Yonaguni/core/block.lua 保持一致。
/// 行布局（均紧贴屏幕左上角，自上而下最多 3 行）：
///   Row 0（主行）：玩家状态、光环、冷却、天赋、替换技、时间轴、物品、装备、图腾、属性与特质；无前置起始格，格 1..capacity + 末尾纯红终止格。
///   Row 1（姓名板行）：1 起始锚点 (0, 2, 162) + 7 格单位映射 + 40 姓名板槽位索引格 1..capacity + 末尾纯红终止格；强制开启。
///   Row 2（队伍行）：1 起始锚点 (0, 2, 161) + 40 队员 × 4 RGB24 生命格（共 160 格）+ 队伍状态/光环/减益索引格 1..capacity + 末尾纯红终止格；未配队伍时隐藏。
/// 三行的索引区域各自独立选择容量档位（255 / 510 / 765 / 1020 / 1275 / 1530）。
/// </summary>
internal static class MainPixelLayout
{
    public const string NameplateRowName = "nameplates";
    public const string GroupRowName = "group";

    /// <summary>每套索引方案（红通道）容纳的索引数量。</summary>
    public const int SchemeSpan = 255;

    /// <summary>容量档位，由小到大；插件取第一个装得下的档位。</summary>
    public static readonly int[] CapacityTiers = [255, 510, 765, 1020, 1275, 1530];

    /// <summary>单行最大档位，即每行 step 的绝对上限。</summary>
    public const int MaxCapacity = 1530;

    /// <summary>红通道可用的最大方案序号（0 表示 1..255，5 表示 1276..1530）。</summary>
    public const int MaxScheme = MaxCapacity / SchemeSpan - 1;

    /// <summary>两格 RGB 定位格的红通道起始值（紧接普通方案 0..MaxScheme 之后，即 6..11）。</summary>
    public const int RgbMarkerBaseRed = MaxScheme + 1;

    /// <summary>两格 RGB 定位格的红通道最大值。</summary>
    public const int RgbMarkerMaxRed = RgbMarkerBaseRed + MaxScheme;

    /// <summary>最小与最大容量档位对应的方案数（255→1，1530→6），写入定位格蓝通道。</summary>
    public const int MinCapacityTierSchemes = 1;
    public const int MaxCapacityTierSchemes = MaxCapacity / SchemeSpan;

    /// <summary>终止色块颜色：纯红 (255, 0, 0)。数据格的绿通道恒 ≥ 1，不会与之混淆。</summary>
    public const int EndMarkerRed = 255;
}
