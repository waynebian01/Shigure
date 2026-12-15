using TableValue = Core.LuaLiteParser.TableValue;

namespace Core;

internal static class PlayerDebuffLayout
{
    public const int SlotCount = 3;
    public const string HelpfulCategory = "玩家·增益";
    public const string HarmfulCategory = "玩家·减益";
    public const string RemainingDuration = "remainingDuration";
    public const string TotalDuration = "totalDurationTime";
    public const string Icon = "icon";
    public const string RemainingLabel = "剩余时间";
    public const string TotalLabel = "最大时间";
    public const string IconLabel = "图标顶部";
    private const string Prefix = "player.harmful.slot";

    public static bool HasEnabledDuration(PlayerDebuffSlot slot)
        => slot.RemainingDuration || slot.TotalDurationTime;

    public static Dictionary<int, PlayerDebuffSlot> Read(TableValue? table)
    {
        var slots = new Dictionary<int, PlayerDebuffSlot>();
        for (var rank = 1; rank <= SlotCount; rank++)
        {
            if (table?.GetTable((long)rank) is not { } entry) continue;
            var slot = new PlayerDebuffSlot(
                entry.GetBool(RemainingDuration) == true,
                entry.GetBool(TotalDuration) == true,
                entry.GetBool("isPlayer") == true);
            if (slot != default) slots.Add(rank, slot);
        }
        return slots;
    }

    public static string FieldKey(int rank, string metric) => $"{Prefix}{rank}.{metric}";

    public static string SlotLabel(int rank) => $"玩家减益{rank}";

    public static bool TryDescribe(string key, out string slot, out string metric)
    {
        slot = metric = string.Empty;
        if (!key.StartsWith(Prefix, StringComparison.Ordinal) || key.Length < Prefix.Length + 3
            || key[Prefix.Length + 1] != '.') return false;

        var rank = key[Prefix.Length] - '0';
        if (rank is < 1 or > SlotCount) return false;

        metric = key[(Prefix.Length + 2)..] switch
        {
            RemainingDuration => RemainingLabel,
            TotalDuration => TotalLabel,
            Icon => IconLabel,
            _ => string.Empty
        };
        if (metric.Length == 0) return false;

        slot = SlotLabel(rank);
        return true;
    }
}
