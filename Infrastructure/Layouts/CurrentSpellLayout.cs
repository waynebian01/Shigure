using System.Globalization;
using System.Text;
using static Shigure.LuaLiteParser;

namespace Shigure;

internal static class CurrentSpellLayout
{
    public const string Category = "技能列队";
    public const string Prefix = "技能列队.";
    private const long MaxId = 9007199254740991;

    public static string Normalize(string value)
    {
        if (value.Any(char.IsControl)) throw new InvalidDataException("技能列队标识不能为空或包含控制字符。");
        value = value.Trim();
        if (value.Length == 0) throw new InvalidDataException("技能列队标识不能为空或包含控制字符。");
        if (value.Length > 1 && value[0] is '+' or '-' && value.AsSpan(1).ToString().All(char.IsAsciiDigit))
            throw new InvalidDataException("技能列队 ID 必须是有效的正整数。");
        if (value.All(char.IsAsciiDigit))
        {
            if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0 || id > MaxId)
                throw new InvalidDataException("技能列队 ID 必须是有效的正整数。");
            return id.ToString(CultureInfo.InvariantCulture);
        }
        return value;
    }

    public static bool IsId(string value) => value.All(char.IsAsciiDigit);

    public static List<string> Validate(IEnumerable<string> values)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            var normalized = Normalize(value ?? "");
            if (!seen.Add(normalized)) throw new InvalidDataException($"技能列队标识“{normalized}”重复。");
            result.Add(normalized);
        }
        result.Sort((a, b) => IsId(a) != IsId(b) ? (IsId(a) ? -1 : 1)
            : IsId(a) ? long.Parse(a, CultureInfo.InvariantCulture).CompareTo(long.Parse(b, CultureInfo.InvariantCulture))
            : Encoding.UTF8.GetBytes(a).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(b)));
        return result;
    }

    public static List<string> Read(TableValue? table)
    {
        if (table is null) return [];
        var entries = new List<string>();
        foreach (var (key, value) in table.Entries)
        {
            if (value is not BoolValue { Value: true }) throw new InvalidDataException("技能列队表的值必须为 true。");
            if (key is long id && id > 0 && id <= MaxId) entries.Add(id.ToString(CultureInfo.InvariantCulture));
            else if (key is string name && name.Length > 0 && name == name.Trim() && !name.All(char.IsAsciiDigit)) entries.Add(name);
            else throw new InvalidDataException("技能列队键必须是正整数 ID 或非空技能名称。");
        }
        return Validate(entries);
    }

    public static List<string> ReadSpec(TableValue spec)
    {
        var value = spec.Get("current");
        return value is null ? [] : value is TableValue table ? Read(table)
            : throw new InvalidDataException("技能列队 current 必须是表。 ");
    }
}
