using System.Text;
using static Core.LuaLiteParser;

namespace Core;

internal static class GroupStateLayout
{
    public const int SlotCount = 40;
    public const int HealthRowFieldsPerSlot = 4;
    public const int HealthCellCount = SlotCount * HealthRowFieldsPerSlot;
    public const int HealthRowTotalCells = 1 + HealthCellCount + 1;
    public const int HealthRowStartGreen = 2;
    public const int HealthRowStartBlue = 160;
    public const int RowStartGreen = 2;
    public const int RowStartBlue = 161;
    /// <summary>合并队伍行（Row 1）在索引数据格之前的前置格数：1 起始锚点 + 160 生命 RGB24 格。</summary>
    public const int RowPrefixCells = 1 + HealthCellCount;
    public const int DebuffSlotCount = PlayerDebuffLayout.SlotCount;
    public const string DebuffRemainingDuration = PlayerDebuffLayout.RemainingDuration;
    public const string DebuffTotalDuration = PlayerDebuffLayout.TotalDuration;
    public const string DebuffIcon = PlayerDebuffLayout.Icon;

    public static readonly string[] HealthFields = ["health", "healthMax", "incomingHeals", "healAbsorbs"];
    private static readonly string[] LegacyPlayerDebuffFields = ["playerDebuff1", "playerDebuff2", "playerDebuff3"];
    public static readonly string[] SupportedFields = [.. HealthFields, "role", .. GroupDispelCatalog.Entries.Select(entry => entry.ConfigName), "class"];
    public static readonly string[] LegacyFields = ["health", "healthMax", "incomingHeals", "healAbsorbs", "role", "dispel", "class", .. GroupDispelCatalog.Entries.Select(entry => entry.ConfigName)];
    public static readonly string[] RequiredFields = [.. HealthFields, "role"];

    public static bool IsHealthRowField(string field)
        => HealthFields.Contains(field, StringComparer.Ordinal);

    // 显式 state 优先；旧配置只在缺少 state 时迁移。启用 group 后 4 项生命字段与职责始终启用。
    public static List<string> Read(TableValue group)
    {
        if (group.GetTable("state") is { } states)
        {
            return EnsureRequired(states.IPairs().OfType<StringValue>().Select(value => value.Value));
        }

        return EnsureRequired(LegacyFields.Where(field => group.GetNumber(field) is >= 0));
    }

    public static Dictionary<int, GroupDebuffSlot> ReadDebuffs(TableValue group)
    {
        var slots = new Dictionary<int, GroupDebuffSlot>();
        if (group.GetTable("debuffs") is { } debuffs)
        {
            for (var rank = 1; rank <= DebuffSlotCount; rank++)
            {
                if (debuffs.GetTable((long)rank) is not { } entry) continue;
                var slot = new GroupDebuffSlot(
                    entry.GetBool(DebuffRemainingDuration) == true,
                    entry.GetBool(DebuffTotalDuration) == true,
                    entry.GetBool(DebuffIcon) == true,
                    entry.GetBool("isPlayer") == true);
                if (slot != default) slots.Add(rank, slot);
            }
            return slots;
        }

        // 兼容旧版写入 state 表的 playerDebuff1..3（仅总时长且限定玩家施加）。
        if (group.GetTable("state") is { } states)
        {
            var stateSet = states.IPairs().OfType<StringValue>().Select(value => value.Value).ToHashSet(StringComparer.Ordinal);
            for (var rank = 1; rank <= DebuffSlotCount; rank++)
            {
                if (stateSet.Contains(LegacyPlayerDebuffFields[rank - 1]))
                {
                    slots.Add(rank, new GroupDebuffSlot(false, true, false, true));
                }
            }
        }

        return slots;
    }

    public static int CountDebuffFields(IReadOnlyDictionary<int, GroupDebuffSlot>? debuffs)
    {
        if (debuffs is null) return 0;
        var count = 0;
        foreach (var (rank, slot) in debuffs)
        {
            if (rank is < 1 or > DebuffSlotCount) continue;
            if (slot.RemainingDuration) count++;
            if (slot.TotalDurationTime) count++;
            if (slot.Icon) count += 2;
        }
        return count;
    }

    public static void WriteDebuffsLua(StringBuilder sb, IReadOnlyDictionary<int, GroupDebuffSlot> debuffs, string indent)
    {
        if (debuffs.Count == 0) return;

        sb.Append(indent).AppendLine("debuffs = {");
        var lastRank = debuffs.Keys.Max();
        for (var rank = 1; rank <= lastRank; rank++)
        {
            var slot = debuffs.GetValueOrDefault(rank);
            sb.Append(indent).Append("    {");
            if (slot.RemainingDuration) sb.Append(" remainingDuration = true,");
            if (slot.TotalDurationTime) sb.Append(" totalDurationTime = true,");
            if (slot.Icon) sb.Append(" icon = true,");
            if (slot.IsPlayer) sb.Append(" isPlayer = true,");
            sb.AppendLine(slot == default ? "}," : " },");
        }
        sb.Append(indent).AppendLine("},");
    }

    public static string DebuffSlotLabel(int rank) => $"减益{rank}";

    public static string DebuffFieldName(int rank, string metric) => metric switch
    {
        DebuffRemainingDuration => $"{DebuffSlotLabel(rank)} {PlayerDebuffLayout.RemainingLabel}",
        DebuffTotalDuration => $"{DebuffSlotLabel(rank)} {PlayerDebuffLayout.TotalLabel}",
        DebuffIcon => $"{DebuffSlotLabel(rank)} {PlayerDebuffLayout.IconLabel}",
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    public static List<string> EnsureRequired(IEnumerable<string> fields)
        => EnsureCurrentRequired(fields.SelectMany(field => field == "dispel"
            ? GroupDispelCatalog.Entries.Select(entry => entry.ConfigName) : [field]));

    public static List<string> EnsureCurrentRequired(IEnumerable<string> fields)
    {
        var result = fields.Where(SupportedFields.Contains).Distinct(StringComparer.Ordinal).ToList();
        foreach (var field in RequiredFields)
        {
            if (!result.Contains(field, StringComparer.Ordinal))
            {
                result.Add(field);
            }
        }

        return result;
    }

    public static string DisplayName(string field) => field switch
    {
        "health" => "当前生命值",
        "healthMax" => "最大生命值",
        "incomingHeals" => "治疗预估",
        "healAbsorbs" => "治疗吸收",
        "role" => "职责",
        "dispel" => "驱散",
        "class" => "职业",
        _ => GroupDispelCatalog.Entries.FirstOrDefault(entry => entry.ConfigName == field)?.FieldName
            ?? throw new ArgumentOutOfRangeException(nameof(field))
    };
}
