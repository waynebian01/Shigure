namespace Core;

/// <summary>
/// 与 UI 控件无关的通用状态值展示格式化。
/// </summary>
internal static class ValueFormatter
{
    public static string Format(object? value) => value switch
    {
        null => "-",
        bool b => b ? "是" : "否",
        _ => value.ToString() ?? "-"
    };
}
