using System.Text;
using TableValue = Core.LuaLiteParser.TableValue;

namespace Core;

/// <summary>玩家属性像素布局与 Lua 读写规则（正式服与无限服按版本过滤），供编辑器、转换器、状态页与条件目录共用。</summary>
internal static class PlayerStatLayout
{
    public const string Category = "属性";
    public const string Prefix = "属性.";
    public const int PixelsPerStat = 2;

    public sealed record StatDefinition(
        string Key,
        string Label,
        string ValueType,
        bool RetailSupported,
        bool ForeverSupported,
        bool IsPercent = false,
        string? UnitSuffix = null);

    // 顺序与 shared/Yonaguni/main.lua 的 PLAYER_STAT_ORDER 严格一致。
    public static readonly StatDefinition[] AllStats =
    [
        new("stamina", "耐力", "int", RetailSupported: true, ForeverSupported: true),
        new("strength", "力量", "int", RetailSupported: true, ForeverSupported: true),
        new("agility", "敏捷", "int", RetailSupported: true, ForeverSupported: true),
        new("intellect", "智力", "int", RetailSupported: true, ForeverSupported: true),
        new("spirit", "精神", "int", RetailSupported: false, ForeverSupported: true),
        new("attackPower", "攻击强度", "int", RetailSupported: false, ForeverSupported: true),
        new("spellDamage", "法术伤害", "int", RetailSupported: false, ForeverSupported: true),
        new("spellHealing", "法术治疗", "int", RetailSupported: false, ForeverSupported: true),
        new("crit", "暴击", TimeValueEncoding.Centiseconds, RetailSupported: true, ForeverSupported: true, IsPercent: true),
        new("mastery", "精通", TimeValueEncoding.Centiseconds, RetailSupported: true, ForeverSupported: false, IsPercent: true),
        new("haste", "急速", TimeValueEncoding.Centiseconds, RetailSupported: true, ForeverSupported: true, IsPercent: true),
        new("versatility", "全能", TimeValueEncoding.Centiseconds, RetailSupported: true, ForeverSupported: false, IsPercent: true),
        new("defense", "防御", "int", RetailSupported: false, ForeverSupported: true),
        new("dodge", "躲闪", TimeValueEncoding.Centiseconds, RetailSupported: false, ForeverSupported: true, IsPercent: true),
        new("armor", "护甲", "int", RetailSupported: false, ForeverSupported: true),
        new("weaponDamageMin", "武器最低伤害", "int", RetailSupported: false, ForeverSupported: true),
        new("weaponDamageMax", "武器最高伤害", "int", RetailSupported: false, ForeverSupported: true),
        new("attackSpeed", "攻击速度", TimeValueEncoding.Centiseconds, RetailSupported: false, ForeverSupported: true, UnitSuffix: "秒")
    ];

    private static readonly Dictionary<string, StatDefinition> ByKey =
        AllStats.ToDictionary(def => def.Key, StringComparer.Ordinal);

    public static IEnumerable<StatDefinition> GetSupportedStats(bool isForever)
        => AllStats.Where(def => isForever ? def.ForeverSupported : def.RetailSupported);

    public static bool IsValidKey(string? key) => !string.IsNullOrEmpty(key) && ByKey.ContainsKey(key);

    public static bool TryGetDefinition(string? key, out StatDefinition definition)
    {
        if (!string.IsNullOrEmpty(key) && ByKey.TryGetValue(key, out var found))
        {
            definition = found;
            return true;
        }
        definition = null!;
        return false;
    }

    public static string FieldKey(string statKey) => Prefix + statKey;

    public static bool TryParseField(string? fieldName, out StatDefinition definition)
    {
        var text = StateFieldName.StripPrefix(fieldName);
        if (text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            var key = text[Prefix.Length..];
            if (TryGetDefinition(key, out definition))
            {
                return true;
            }
        }
        definition = null!;
        return false;
    }

    public static bool IsField(string? fieldName) => TryParseField(fieldName, out _);

    public static int TotalPixelCount(IEnumerable<string> enabledKeys, bool isForever)
    {
        var set = enabledKeys as ISet<string> ?? new HashSet<string>(enabledKeys, StringComparer.Ordinal);
        return GetSupportedStats(isForever).Count(def => set.Contains(def.Key)) * PixelsPerStat;
    }

    public static HashSet<string> Read(TableValue? table)
    {
        var enabled = new HashSet<string>(StringComparer.Ordinal);
        if (table is null)
        {
            return enabled;
        }

        foreach (var def in AllStats)
        {
            if (table.GetBool(def.Key) == true)
            {
                enabled.Add(def.Key);
            }
        }

        return enabled;
    }

    public static string FormatValue(StatDefinition definition, object? value)
    {
        if (definition.ValueType == TimeValueEncoding.Centiseconds)
        {
            var text = TimeValueEncoding.Format(value, centiseconds: true);
            if (definition.IsPercent) return text + "%";
            if (!string.IsNullOrEmpty(definition.UnitSuffix)) return $"{text}{definition.UnitSuffix}";
            return text;
        }

        return UiTheme.FormatValue(value);
    }

    public static void WriteLua(StringBuilder sb, IReadOnlySet<string> enabledKeys, string indent)
    {
        var ordered = AllStats.Where(def => enabledKeys.Contains(def.Key)).ToArray();
        if (ordered.Length == 0)
        {
            return;
        }

        sb.Append(indent).AppendLine("stats = {");
        foreach (var def in ordered)
        {
            sb.Append(indent).Append("    ").Append(def.Key).AppendLine(" = true,");
        }
        sb.Append(indent).AppendLine("},");
    }
}
