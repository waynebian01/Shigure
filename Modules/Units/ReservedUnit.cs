using System.Globalization;

namespace Shigure;

/// <summary>
/// keymap 中团队槽位 1-40 之外的保留单位，以及模块编辑器使用的中文显示名称。
/// </summary>
internal static class ReservedUnit
{
    public const string MappingVersionPropertyName = "UnitMappingVersion";
    public const int CurrentMappingVersion = 4;
    public const int None = 0;
    public const int Player = 41;
    public const int Target = 42;
    public const int Focus = 43;
    public const int Cursor = 44;
    public const int Mouseover = 45;
    public const int Boss1 = 46;
    public const int Boss2 = 47;
    public const int Boss3 = 48;
    public const int Boss4 = 49;
    public const int Boss5 = 50;
    public const int Arena1 = 51;
    public const int Arena2 = 52;
    public const int Arena3 = 53;
    public const int Arena4 = 54;
    public const int Arena5 = 55;

    public static string ToDisplayText(int unit)
    {
        return unit switch
        {
            None => "无目标",
            Player => "玩家",
            Target => "目标",
            Focus => "焦点",
            Cursor => "地面",
            Mouseover => "鼠标",
            Boss1 => "首领1",
            Boss2 => "首领2",
            Boss3 => "首领3",
            Boss4 => "首领4",
            Boss5 => "首领5",
            Arena1 => "竞技场1",
            Arena2 => "竞技场2",
            Arena3 => "竞技场3",
            Arena4 => "竞技场4",
            Arena5 => "竞技场5",
            _ => unit.ToString(CultureInfo.InvariantCulture)
        };
    }

    public static int? ParseDisplayText(string? text)
    {
        var value = text?.Trim() ?? string.Empty;
        return value switch
        {
            "无目标" => None,
            "玩家" => Player,
            "目标" => Target,
            "焦点" => Focus,
            "地面" => Cursor,
            "鼠标" => Mouseover,
            "首领1" or "boss1" => Boss1,
            "首领2" or "boss2" => Boss2,
            "首领3" or "boss3" => Boss3,
            "首领4" or "boss4" => Boss4,
            "首领5" or "boss5" => Boss5,
            "竞技场1" or "arena1" => Arena1,
            "竞技场2" or "arena2" => Arena2,
            "竞技场3" or "arena3" => Arena3,
            "竞技场4" or "arena4" => Arena4,
            "竞技场5" or "arena5" => Arena5,
            _ => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unit)
                ? unit
                : null
        };
    }
}

/// <summary>宏条件在 keymap、模块和界面中统一使用原始标识。</summary>
internal static class MacroConditionText
{
    public const string Channeling = "channeling";
    public const string NoChanneling = "nochanneling";

    public static string NormalizeCurrent(string? text)
        => string.Join(", ", (text ?? string.Empty).Split(',',
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    public static string ToDisplayText(string? text)
    {
        return NormalizeCurrent(text);
    }

    public static string ParseDisplayText(string? text)
    {
        return NormalizeCurrent(text);
    }

}
