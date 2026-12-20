namespace Core;

/// <summary>
/// 统一去除状态字段名中的 "state." 前缀与首尾空白。
/// </summary>
internal static class StateFieldName
{
    public static string StripPrefix(string? fieldName)
    {
        var key = fieldName?.Trim() ?? string.Empty;
        return key.StartsWith("state.", StringComparison.OrdinalIgnoreCase)
            ? key["state.".Length..]
            : key;
    }
}
