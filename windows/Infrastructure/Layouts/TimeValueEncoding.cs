using System.Globalization;

namespace Core;

internal static class TimeValueEncoding
{
    public const string Deciseconds = "deciseconds";
    public const string Centiseconds = "centiseconds";
    public const string PowerRegenTenths = "powerRegenTenths";
    public const string Health256ToThousands = "health256ToK";

    // 只识别时间字段，不能把施法技能、可打断状态或蓄力层数当作时间。
    public static string? StateType(string name)
        => name.EndsWith("基础恢复", StringComparison.Ordinal) || name.EndsWith("施法恢复", StringComparison.Ordinal)
            ? PowerRegenTenths
            : name is "公共冷却" or "公共冷却max" ? Centiseconds
            : name.EndsWith("施法(正计时)", StringComparison.Ordinal)
                || name.EndsWith("施法(倒计时)", StringComparison.Ordinal)
                || name.EndsWith("引导", StringComparison.Ordinal)
                || name is "主手攻击剩余时间" or "副手攻击剩余时间" or "自动射击剩余时间" or "雄鹰时间" or "失控剩余时间"
                || name == "蓄力" ? Deciseconds : null;

    public static object Decode(int raw, string? type) => type switch
    {
        Deciseconds => raw / 10d,
        PowerRegenTenths => raw / 10d,
        Centiseconds => raw / 100d,
        Health256ToThousands => (object)(int)((raw * 256L + 500L) / 1000L),
        _ => (object)raw
    };

    // 时间经解码后才是 double；整数计数、层数和普通精度值不补零。
    public static string Format(object? value, bool centiseconds = false)
        => value is double seconds
            ? seconds.ToString(centiseconds ? "0.00" : "00.0", CultureInfo.InvariantCulture)
            : ValueFormatter.Format(value);
}
