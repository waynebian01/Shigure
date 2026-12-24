using System.Globalization;
using System.Text;
using TableValue = Core.LuaLiteParser.TableValue;

namespace Core;

/// <summary>玩家图腾槽位（1–6）的像素布局与 Lua 读写规则，供编辑器、转换器、状态页与条件目录共用。</summary>
internal static class TotemLayout
{
    public const int SlotCount = 6;
    public const string Category = "图腾";
    public const string Prefix = "图腾.";

    public const string HaveTotem = "haveTotem";
    public const string SpellId = "spellID";
    public const string Duration = "duration";

    public const string HaveTotemLabel = "存在";
    public const string SpellIdLabel = "法术ID";
    public const string DurationLabel = "剩余时间";

    public static bool IsValidSlot(int slot) => slot is >= 1 and <= SlotCount;

    public static string SlotLabel(int slot) => $"图腾{slot}";

    public static string MetricLabel(string metric) => metric switch
    {
        HaveTotem => HaveTotemLabel,
        SpellId => SpellIdLabel,
        Duration => DurationLabel,
        _ => metric
    };

    public static string FieldKey(int slot, string metric) => $"{Prefix}{slot}.{metric}";

    public static string DisplayName(int slot, string metric) => $"{SlotLabel(slot)} / {MetricLabel(metric)}";

    public static bool IsEmpty(TotemSlot entry)
        => !entry.HaveTotem && !entry.SpellId && !entry.Duration;

    public static int PixelCount(TotemSlot entry)
        => (entry.HaveTotem ? 1 : 0) + (entry.SpellId ? 2 : 0) + (entry.Duration ? 1 : 0);

    public static int TotalPixelCount(IReadOnlyDictionary<int, TotemSlot> slots)
    {
        var total = 0;
        for (var slot = 1; slot <= SlotCount; slot++)
        {
            if (slots.TryGetValue(slot, out var entry))
            {
                total += PixelCount(entry);
            }
        }
        return total;
    }

    public static Dictionary<int, TotemSlot> Read(TableValue? table)
    {
        var slots = new Dictionary<int, TotemSlot>();
        if (table is null)
        {
            return slots;
        }

        for (var slot = 1; slot <= SlotCount; slot++)
        {
            if (table.GetTable((long)slot) is not { } entry)
            {
                continue;
            }

            var value = new TotemSlot(
                HaveTotem: entry.GetBool(HaveTotem) == true,
                SpellId: entry.GetBool(SpellId) == true,
                Duration: entry.GetBool(Duration) == true);
            if (!IsEmpty(value))
            {
                slots[slot] = value;
            }
        }

        return slots;
    }

    public static bool TryParseField(string? key, out int slot, out string metric)
    {
        slot = 0;
        metric = string.Empty;
        var text = StateFieldName.StripPrefix(key);

        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = text[Prefix.Length..];
        var dot = rest.IndexOf('.');
        if (dot <= 0 || dot >= rest.Length - 1)
        {
            return false;
        }

        if (!int.TryParse(rest[..dot], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedSlot)
            || !IsValidSlot(parsedSlot))
        {
            return false;
        }

        var parsedMetric = rest[(dot + 1)..];
        if (parsedMetric is not (HaveTotem or SpellId or Duration))
        {
            return false;
        }

        slot = parsedSlot;
        metric = parsedMetric;
        return true;
    }

    public static bool IsField(string? key) => TryParseField(key, out _, out _);

    public static IEnumerable<(string Metric, string Type, bool IsRgb)> EnumerateEnabledMetrics(TotemSlot entry)
    {
        if (entry.HaveTotem) yield return (HaveTotem, "bool", false);
        if (entry.SpellId) yield return (SpellId, "int", true);
        if (entry.Duration) yield return (Duration, "int", false);
    }

    public static void WriteLua(StringBuilder sb, IReadOnlyDictionary<int, TotemSlot> slots, string indent)
    {
        var ordered = slots
            .Where(pair => IsValidSlot(pair.Key) && !IsEmpty(pair.Value))
            .OrderBy(pair => pair.Key)
            .ToArray();
        if (ordered.Length == 0)
        {
            return;
        }

        sb.Append(indent).AppendLine("totems = {");
        foreach (var (slot, entry) in ordered)
        {
            var flags = new List<string>(3);
            if (entry.HaveTotem) flags.Add("haveTotem = true");
            if (entry.SpellId) flags.Add("spellID = true");
            if (entry.Duration) flags.Add("duration = true");

            sb.Append(indent).Append("    [").Append(slot).Append("] = { ")
                .Append(string.Join(", ", flags)).AppendLine(" },");
        }

        sb.Append(indent).AppendLine("},");
    }
}
