using System.Globalization;

namespace Core;

/// <summary>
/// 统一运行时与模块求值中的状态值数值转换（零装箱/无字符串往返快路径）。
/// </summary>
internal static class StateValueConverter
{
    public static bool TryToInt(object? value, out int result, bool allowTruncateFloat = false)
    {
        switch (value)
        {
            case null:
                result = 0;
                return false;
            case int i:
                result = i;
                return true;
            case long l:
                result = (int)l;
                return true;
            case bool b:
                result = b ? 1 : 0;
                return true;
            case double d when allowTruncateFloat:
                result = (int)d;
                return true;
            case decimal m when allowTruncateFloat:
                result = (int)m;
                return true;
            case string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                || int.TryParse(s, NumberStyles.Integer, CultureInfo.CurrentCulture, out parsed):
                result = parsed;
                return true;
            default:
                result = 0;
                return false;
        }
    }

    public static bool TryToInt64(object? value, out long result)
    {
        switch (value)
        {
            case long longValue:
                result = longValue;
                return true;
            case int intValue:
                result = intValue;
                return true;
            case double doubleValue when doubleValue >= long.MinValue
                                         && doubleValue <= long.MaxValue
                                         && Math.Abs(doubleValue % 1) < double.Epsilon:
                result = (long)doubleValue;
                return true;
            case string text when long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed):
                result = parsed;
                return true;
            default:
                result = 0;
                return false;
        }
    }

    public static bool TryToDouble(object? value, out double result, bool allowCurrentCulture = false)
    {
        switch (value)
        {
            case null:
                result = 0;
                return false;
            case int i:
                result = i;
                return true;
            case long l:
                result = l;
                return true;
            case double d:
                result = d;
                return double.IsFinite(d);
            case float f:
                result = f;
                return float.IsFinite(f);
            case decimal m:
                result = (double)m;
                return true;
            case bool b:
                result = b ? 1 : 0;
                return true;
            case string s:
                return TryParseDouble(s, allowCurrentCulture, out result);
            default:
                return TryParseDouble(Convert.ToString(value, CultureInfo.InvariantCulture), allowCurrentCulture, out result);
        }
    }

    public static bool IsZero(object? value) => value switch
    {
        int i => i == 0,
        long l => l == 0,
        float f => Math.Abs(f) < float.Epsilon,
        double d => Math.Abs(d) < double.Epsilon,
        decimal m => m == 0,
        bool b => !b,
        string s => TryParseDouble(s, allowCurrentCulture: true, out var parsed) && Math.Abs(parsed) < double.Epsilon,
        _ => false
    };

    private static bool TryParseDouble(string? text, bool allowCurrentCulture, out double result)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            result = 0;
            return false;
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
            && double.IsFinite(result))
        {
            return true;
        }

        if (allowCurrentCulture
            && double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out result)
            && double.IsFinite(result))
        {
            return true;
        }

        result = 0;
        return false;
    }
}
