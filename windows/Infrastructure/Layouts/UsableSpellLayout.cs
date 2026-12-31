using System.Globalization;
using System.Text;
using static Core.LuaLiteParser;

namespace Core;

internal static class UsableSpellLayout
{
    public const string Category = "技能可用";
    public const string Prefix = "技能可用.";
    private const long MaxId = 9007199254740991;

    public sealed record Entry(string Identifier, bool InsufficientPower);

    public static string Normalize(string value)
    {
        if (value.Any(char.IsControl)) throw new InvalidDataException("技能可用标识不能为空或包含控制字符。");
        value = value.Trim();
        if (value.Length == 0) throw new InvalidDataException("技能可用标识不能为空或包含控制字符。");
        if (value.Length > 1 && value[0] is '+' or '-' && value.AsSpan(1).ToString().All(char.IsAsciiDigit))
            throw new InvalidDataException("技能可用 ID 必须是有效的正整数。");
        if (value.All(char.IsAsciiDigit))
        {
            if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0 || id > MaxId)
                throw new InvalidDataException("技能可用 ID 必须是有效的正整数。");
            return id.ToString(CultureInfo.InvariantCulture);
        }
        return value;
    }

    public static bool IsId(string value) => value.All(char.IsAsciiDigit);

    public static List<Entry> Validate(IEnumerable<Entry> entries)
    {
        var result = new List<Entry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var normalized = Normalize(entry?.Identifier ?? "");
            if (!seen.Add(normalized)) throw new InvalidDataException($"技能可用标识“{normalized}”重复。");
            result.Add(new Entry(normalized, entry?.InsufficientPower == true));
        }
        result.Sort((a, b) => IsId(a.Identifier) != IsId(b.Identifier) ? (IsId(a.Identifier) ? -1 : 1)
            : IsId(a.Identifier) ? long.Parse(a.Identifier, CultureInfo.InvariantCulture).CompareTo(long.Parse(b.Identifier, CultureInfo.InvariantCulture))
            : Encoding.UTF8.GetBytes(a.Identifier).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(b.Identifier)));
        return result;
    }

    public static List<Entry> Read(TableValue? table)
    {
        if (table is null) return [];
        var entries = new List<Entry>();
        foreach (var (key, value) in table.Entries)
        {
            bool insufficientPower;
            if (value is BoolValue { Value: true })
            {
                insufficientPower = false;
            }
            else if (value is TableValue cfg)
            {
                insufficientPower = cfg.GetBool("insufficientPower") == true;
            }
            else
            {
                throw new InvalidDataException("技能可用表的值必须为 true 或包含 insufficientPower 的表。");
            }

            if (key is long id && id > 0 && id <= MaxId)
                entries.Add(new Entry(id.ToString(CultureInfo.InvariantCulture), insufficientPower));
            else if (key is string name && name.Length > 0 && name == name.Trim() && !name.All(char.IsAsciiDigit))
                entries.Add(new Entry(name, insufficientPower));
            else
                throw new InvalidDataException("技能可用键必须是正整数 ID 或非空技能名称。");
        }
        return Validate(entries);
    }

    public static List<Entry> ReadSpec(TableValue spec)
    {
        var value = spec.Get("usable");
        return value is null ? [] : value is TableValue table ? Read(table)
            : throw new InvalidDataException("技能可用 usable 必须是表。");
    }
}
