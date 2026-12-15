using System.Globalization;
using System.Text;
using TableValue = Core.LuaLiteParser.TableValue;

namespace Core;

/// <summary>玩家装备槽位（1–19）的像素布局与 Lua 读写规则，供编辑器、转换器、状态页与条件目录共用。</summary>
internal static class EquippedItemLayout
{
    public const int SlotCount = 19;
    public const string Category = "装备";
    public const string Prefix = "装备.";

    public const string ItemId = "itemId";
    public const string Cooldown = "cooldown";
    public const string ItemType = "itemType";
    public const string ItemSubType = "itemSubType";
    public const string SetId = "setID";
    public const string EnchantInfo = "enchantInfo";

    public const string ItemIdLabel = "物品ID";
    public const string CooldownLabel = "冷却";
    public const string ItemTypeLabel = "类型";
    public const string ItemSubTypeLabel = "子类型";
    public const string SetIdLabel = "套装ID";
    public const string EnchantInfoLabel = "临时附魔";

    public const int WeaponClassId = 2;
    public const int ArmorClassId = 4;

    private static readonly string[] SlotNames =
    [
        "头部",   // 1
        "颈部",   // 2
        "肩部",   // 3
        "衬衣",   // 4
        "胸部",   // 5
        "腰部",   // 6
        "腿部",   // 7
        "脚部",   // 8
        "手腕",   // 9
        "手",     // 10
        "手指1",  // 11
        "手指2",  // 12
        "饰品1",  // 13
        "饰品2",  // 14
        "背部",   // 15
        "主手",   // 16
        "副手",   // 17
        "远程",   // 18
        "战袍"    // 19
    ];

    private static readonly string[] ItemClassNames =
    [
        "消耗品",   // 0 Consumable
        "容器",     // 1 Container
        "武器",     // 2 Weapon
        "宝石",     // 3 Gem
        "护甲",     // 4 Armor
        "材料",     // 5 Reagent
        "弹药",     // 6 Projectile
        "商品",     // 7 Tradeskill
        "物品强化", // 8 Item Enhancement
        "配方",     // 9 Recipe
        "货币",     // 10 Money (Obsolete)
        "箭袋",     // 11 Quiver
        "任务",     // 12 Quest
        "钥匙",     // 13 Key
        "永久",     // 14 Permanent (Obsolete)
        "杂项",     // 15 Miscellaneous
        "雕文",     // 16 Glyph
        "战斗宠物", // 17 Battle Pets
        "时光徽章", // 18 WoW Token
        "专业装备"  // 19 Profession
    ];

    private static readonly string[] WeaponSubclasses =
    [
        "单手斧",   // 0
        "双手斧",   // 1
        "弓",       // 2
        "枪械",     // 3
        "单手锤",   // 4
        "双手锤",   // 5
        "长柄武器", // 6
        "单手剑",   // 7
        "双手剑",   // 8
        "战刃",     // 9
        "法杖",     // 10
        "熊爪",     // 11
        "猫爪",     // 12
        "拳套武器", // 13
        "杂项",     // 14
        "匕首",     // 15
        "投掷武器", // 16
        "长矛",     // 17
        "弩",       // 18
        "魔杖",     // 19
        "鱼竿"      // 20
    ];

    private static readonly string[] ArmorSubclasses =
    [
        "杂项",   // 0
        "布甲",   // 1
        "皮甲",   // 2
        "锁甲",   // 3
        "板甲",   // 4
        "装饰品", // 5
        "盾牌",   // 6
        "圣契",   // 7
        "神像",   // 8
        "图腾",   // 9
        "符印",   // 10
        "圣物"    // 11
    ];

    public static bool IsValidSlot(int slot) => slot is >= 1 and <= SlotCount;

    public static bool SupportsEnchantInfo(int slot) => slot is 16 or 17;

    public static bool IsWeaponSlot(int slot) => slot is 16 or 17 or 18;

    public static IReadOnlyList<(int Id, string Name)> GetItemTypeOptions()
    {
        var result = new (int Id, string Name)[ItemClassNames.Length];
        for (var i = 0; i < ItemClassNames.Length; i++)
        {
            result[i] = (i, ItemClassNames[i]);
        }
        return result;
    }

    public static IReadOnlyList<(int Id, string Name)> GetSubTypeOptionsByClass(int classId)
    {
        var names = classId switch
        {
            WeaponClassId => WeaponSubclasses,
            ArmorClassId => ArmorSubclasses,
            _ => []
        };
        var result = new (int Id, string Name)[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            result[i] = (i, names[i]);
        }
        return result;
    }

    public static IReadOnlyList<(int Id, string Name)> GetSubTypeOptions(int slot)
        => GetSubTypeOptionsByClass(IsWeaponSlot(slot) ? WeaponClassId : ArmorClassId);

    public static string? GetItemTypeName(int classId)
        => classId >= 0 && classId < ItemClassNames.Length ? ItemClassNames[classId] : null;

    public static string? GetSubTypeName(int slot, int? itemTypeId, int subTypeId)
    {
        string[]? names = itemTypeId switch
        {
            WeaponClassId => WeaponSubclasses,
            ArmorClassId => ArmorSubclasses,
            null => IsWeaponSlot(slot) ? WeaponSubclasses : ArmorSubclasses,
            _ => null
        };
        return names is not null && subTypeId >= 0 && subTypeId < names.Length ? names[subTypeId] : null;
    }

    public static string FormatItemType(object? value)
    {
        if (TryExtractInt(value, out var id))
        {
            var name = GetItemTypeName(id);
            return name is null
                ? id.ToString(CultureInfo.InvariantCulture)
                : $"{name}({id.ToString(CultureInfo.InvariantCulture)})";
        }

        return UiTheme.FormatValue(value);
    }

    public static string FormatItemSubType(int slot, object? value, object? itemTypeValue = null)
    {
        if (TryExtractInt(value, out var id))
        {
            int? classId = TryExtractInt(itemTypeValue, out var parsedClass) ? parsedClass : null;
            var name = GetSubTypeName(slot, classId, id);
            return name is null
                ? id.ToString(CultureInfo.InvariantCulture)
                : $"{name}({id.ToString(CultureInfo.InvariantCulture)})";
        }

        return UiTheme.FormatValue(value);
    }

    private static bool TryExtractInt(object? value, out int result)
    {
        if (value is int i)
        {
            result = i;
            return true;
        }
        if (value is long l && l is >= int.MinValue and <= int.MaxValue)
        {
            result = (int)l;
            return true;
        }
        result = 0;
        return false;
    }

    public static string SlotName(int slot) => IsValidSlot(slot) ? SlotNames[slot - 1] : $"槽位{slot}";

    public static string SlotLabel(int slot) => $"{SlotName(slot)}({slot})";

    public static string MetricLabel(string metric) => metric switch
    {
        ItemId => ItemIdLabel,
        Cooldown => CooldownLabel,
        ItemType => ItemTypeLabel,
        ItemSubType => ItemSubTypeLabel,
        SetId => SetIdLabel,
        EnchantInfo => EnchantInfoLabel,
        _ => metric
    };

    public static string FieldKey(int slot, string metric) => $"{Prefix}{slot}.{metric}";

    public static string DisplayName(int slot, string metric) => $"{SlotLabel(slot)} / {MetricLabel(metric)}";

    public static bool IsRgbMetric(string metric) => metric is ItemId or SetId or EnchantInfo;

    public static EquippedItemSlot Normalize(int slot, EquippedItemSlot entry)
        => SupportsEnchantInfo(slot) ? entry : entry with { EnchantInfo = false };

    public static bool IsEmpty(EquippedItemSlot entry)
        => !entry.ItemId && !entry.Cooldown && !entry.ItemType && !entry.ItemSubType && !entry.SetId && !entry.EnchantInfo;

    public static int PixelCount(int slot, EquippedItemSlot entry)
    {
        var normalized = Normalize(slot, entry);
        return (normalized.ItemId ? 2 : 0)
            + (normalized.Cooldown ? 1 : 0)
            + (normalized.ItemType ? 1 : 0)
            + (normalized.ItemSubType ? 1 : 0)
            + (normalized.SetId ? 2 : 0)
            + (normalized.EnchantInfo ? 2 : 0);
    }

    public static int TotalPixelCount(IReadOnlyDictionary<int, EquippedItemSlot> slots)
    {
        var total = 0;
        for (var slot = 1; slot <= SlotCount; slot++)
        {
            if (slots.TryGetValue(slot, out var entry))
            {
                total += PixelCount(slot, entry);
            }
        }
        return total;
    }

    public static Dictionary<int, EquippedItemSlot> Read(TableValue? table)
    {
        var slots = new Dictionary<int, EquippedItemSlot>();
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

            var value = Normalize(slot, new EquippedItemSlot(
                ItemId: entry.GetBool(ItemId) == true,
                Cooldown: entry.GetBool(Cooldown) == true,
                ItemType: entry.GetBool(ItemType) == true,
                ItemSubType: entry.GetBool(ItemSubType) == true,
                SetId: entry.GetBool(SetId) == true,
                EnchantInfo: entry.GetBool(EnchantInfo) == true));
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
        var text = key?.Trim() ?? string.Empty;
        if (text.StartsWith("state.", StringComparison.OrdinalIgnoreCase))
        {
            text = text["state.".Length..];
        }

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
        if (parsedMetric is not (ItemId or Cooldown or ItemType or ItemSubType or SetId or EnchantInfo))
        {
            return false;
        }

        if (parsedMetric == EnchantInfo && !SupportsEnchantInfo(parsedSlot))
        {
            return false;
        }

        slot = parsedSlot;
        metric = parsedMetric;
        return true;
    }

    public static bool IsField(string? key) => TryParseField(key, out _, out _);

    public static IEnumerable<(string Metric, bool IsRgb)> EnumerateEnabledMetrics(int slot, EquippedItemSlot entry)
    {
        var normalized = Normalize(slot, entry);
        if (normalized.ItemId) yield return (ItemId, true);
        if (normalized.Cooldown) yield return (Cooldown, false);
        if (normalized.ItemType) yield return (ItemType, false);
        if (normalized.ItemSubType) yield return (ItemSubType, false);
        if (normalized.SetId) yield return (SetId, true);
        if (normalized.EnchantInfo) yield return (EnchantInfo, true);
    }

    public static void WriteLua(StringBuilder sb, IReadOnlyDictionary<int, EquippedItemSlot> slots, string indent)
    {
        var ordered = slots
            .Where(pair => IsValidSlot(pair.Key))
            .Select(pair => (Slot: pair.Key, Entry: Normalize(pair.Key, pair.Value)))
            .Where(pair => !IsEmpty(pair.Entry))
            .OrderBy(pair => pair.Slot)
            .ToArray();
        if (ordered.Length == 0)
        {
            return;
        }

        sb.Append(indent).AppendLine("equippedItems = {");
        foreach (var (slot, entry) in ordered)
        {
            var flags = new List<string>(6);
            if (entry.ItemId) flags.Add("itemId = true");
            if (entry.Cooldown) flags.Add("cooldown = true");
            if (entry.ItemType) flags.Add("itemType = true");
            if (entry.ItemSubType) flags.Add("itemSubType = true");
            if (entry.SetId) flags.Add("setID = true");
            if (entry.EnchantInfo) flags.Add("enchantInfo = true");

            var slotPad = slot < 10 ? " " : string.Empty;
            sb.Append(indent).Append("    [").Append(slot).Append(']').Append(slotPad).Append(" = { ")
                .Append(string.Join(", ", flags)).AppendLine(" },");
        }

        sb.Append(indent).AppendLine("},");
    }
}
