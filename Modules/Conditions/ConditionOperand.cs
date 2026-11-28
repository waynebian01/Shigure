using System.Globalization;

namespace Shigure;

// 显式区分右侧字段引用与文本常量，避免同名文本被当成字段。
internal static class ConditionOperand
{
    private const string ReferencePrefix = "$field[";

    public static string Reference(string name) => ReferencePrefix + name + "]";

    public static bool TryReference(string? text, out string name)
    {
        var value = text?.Trim() ?? string.Empty;
        name = value.StartsWith(ReferencePrefix, StringComparison.Ordinal) && value.EndsWith(']')
            ? value[ReferencePrefix.Length..^1] : string.Empty;
        return name.Length > 0;
    }

    public static bool TryNumber(string? text, out double number)
        => double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
            && double.IsFinite(number);
}
