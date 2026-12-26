namespace Core;

/// <summary>
/// ClassBlocks states 可选字段目录。界面使用单级分类；
/// 保存时按 Lua 原格式写入同名分类表，并保持固定分类顺序。
/// </summary>
internal static class ClassStateCatalog
{
    public const string CategoryState = "状态";
    public const string CategoryPlayerDisplay = "玩家";
    public const string CategorySpecial = "特殊";
    public const string CategoryConfig = "配置开关";
    public const string CategoryItem = "物品";
    public const string CategoryResource = "能量";
    public const string CategoryRegion = "区域";
    public const string CategoryTarget = "目标";
    public const string CategoryFocus = "焦点";
    public const string CategoryMouseover = "鼠标";
    public const string CategoryPet = "宠物";
    public const string CategoryBoss1 = "首领1";
    public const string CategoryBoss2 = "首领2";
    public const string CategoryBoss3 = "首领3";
    public const string CategoryBoss4 = "首领4";
    public const string CategoryBoss5 = "首领5";

    public static readonly string[] TopCategories =
    [
        CategoryState,
        CategorySpecial,
        CategoryResource,
        CategoryRegion,
        CategoryConfig,
        CategoryTarget,
        CategoryFocus,
        CategoryMouseover,
        CategoryPet,
        CategoryBoss1,
        CategoryBoss2,
        CategoryBoss3,
        CategoryBoss4,
        CategoryBoss5
    ];

    /// <summary>顶层裸名状态分类（不带单位前缀），用于物品重名校验等。</summary>
    public static readonly string[] BareStateCategories =
    [
        CategoryState,
        CategorySpecial,
        CategoryResource,
        CategoryRegion,
        CategoryConfig
    ];

    private static readonly string[] BossStateNames =
    [
        "可攻击", "可协助", "存活", "生物类型", "驱散类型", "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收", "能量值", "距离", "施法技能", "施法(倒计时)", "施法(正计时)", "施法可打断", "引导", "引导可打断"
    ];

    private static readonly (string Category, string[] Names)[] Categories =
    [
        (CategoryState,
        [
            "职业", "专精", "等级", "死亡", "骑乘", "聊天输入", "饮水", "上马读条", "战斗时间", "移动",
            "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收", "一键辅助", "插入法术", "插入物品", "队伍类型", "队伍人数",
            "英雄天赋", "施法目标", "施法技能", "技能等级",
            "施法(正计时)", "施法(倒计时)", "引导", "蓄力", "蓄力层数",
            "上个技能", "公共冷却", "公共冷却max", "自动射击", "自动攻击",
            "主手攻击剩余时间", "副手攻击剩余时间", "自动射击剩余时间",
            "魔法", "诅咒", "疾病", "中毒", "流血",
        ]),
        (CategorySpecial,
        [
            "计时器", "循环计时器", "战斗计时(秒)", "战斗计时(分)",
            "倒数", "主手临时附魔", "副手临时附魔",
            "酒池", "符文", "姿态", "自律", "天启骑士数量", "雄鹰数量", "雄鹰时间", "在背后",
            "英勇打击", "收割者战刃", "沸点", "强化锁喉", "隐秘之刃",
            "风暴涌流图腾", "风暴涌流图腾数量", "治疗之泉图腾", "治疗之泉图腾数量",
        ]),
        (CategoryConfig,
        [
            "爆发开关", "次要爆发", "自定义模式", "爆发药水开关", "延迟"
        ]),
        (CategoryResource,
        [
            "法力值", "当前法力值", "最大法力值", "怒气值", "集中值", "能量值", "符文", "符文能量",
            "星界能量", "漩涡值", "狂乱值", "奥术充能", "恶魔之怒", "痛苦值",
            "连击点", "神圣能量", "精华能量", "灵魂碎片", "真气", "增压层数",
            "法力值基础恢复", "法力值施法恢复", "怒气值基础恢复", "怒气值施法恢复",
            "集中值基础恢复", "集中值施法恢复", "能量值基础恢复", "能量值施法恢复",
            "符文基础恢复", "符文施法恢复", "符文能量基础恢复", "符文能量施法恢复",
            "星界能量基础恢复", "星界能量施法恢复", "漩涡值基础恢复", "漩涡值施法恢复",
            "狂乱值基础恢复", "狂乱值施法恢复", "奥术充能基础恢复", "奥术充能施法恢复",
            "恶魔之怒基础恢复", "恶魔之怒施法恢复", "痛苦值基础恢复", "痛苦值施法恢复",
            "连击点基础恢复", "连击点施法恢复", "神圣能量基础恢复", "神圣能量施法恢复",
            "精华能量基础恢复", "精华能量施法恢复", "灵魂碎片基础恢复", "灵魂碎片施法恢复",
            "真气基础恢复", "真气施法恢复"
        ]),
        (CategoryRegion,
        [
            "地图", "地下城", "团队副本", "首领战", "首领战难度", "副本难度",
            "大秘境层数", "大秘境时间(分)", "大秘境时间(秒)", "首领战时间(分)", "首领战时间(秒)"
        ]),
        (CategoryTarget,
        [
            "单位", "的目标单位", "可攻击", "可协助", "存活", "生物类型", "驱散类型", "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收", "能量值", "距离", "施法技能", "NPCID", "施法(倒计时)", "施法(正计时)", "施法可打断", "引导", "引导可打断"
        ]),
        (CategoryFocus,
        [
            "单位", "可攻击", "可协助", "存活", "生物类型", "驱散类型", "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收", "能量值", "距离", "施法技能", "施法(倒计时)", "施法(正计时)", "施法可打断", "引导", "引导可打断"
        ]),
        (CategoryMouseover,
        [
            "单位", "可攻击", "可协助", "存活", "生物类型", "驱散类型", "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收", "能量值", "距离", "施法(倒计时)", "施法(正计时)", "施法可打断", "引导", "引导可打断"
        ]),
        (CategoryPet,
        [
            "存在", "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收", "能量值"
        ]),
        (CategoryBoss1, BossStateNames),
        (CategoryBoss2, BossStateNames),
        (CategoryBoss3, BossStateNames),
        (CategoryBoss4, BossStateNames),
        (CategoryBoss5, BossStateNames)
    ];

    public static IReadOnlyList<StateOption> GetOptions(string category, string? version = null)
    {
        var definition = Categories.FirstOrDefault(item =>
            string.Equals(item.Category, category, StringComparison.Ordinal));
        return definition.Names is null
            ? []
            : definition.Names
                .Where(name => name is not ("当前法力值" or "最大法力值")
                    || version is null || string.Equals(version, "Forever", StringComparison.OrdinalIgnoreCase))
                .Where(name => category != CategoryTarget || name != "NPCID"
                    || version is null || string.Equals(version, "Forever", StringComparison.OrdinalIgnoreCase))
                .Where(name => category != CategoryState || name is not ("主手攻击剩余时间" or "副手攻击剩余时间" or "自动射击剩余时间")
                    || version is null || string.Equals(version, "Forever", StringComparison.OrdinalIgnoreCase))
                .Where(name => category != CategorySpecial || name is not ("雄鹰数量" or "雄鹰时间" or "在背后")
                    || version is null || string.Equals(version, "Forever", StringComparison.OrdinalIgnoreCase))
                .Where(name => category != CategorySpecial
                    || !string.Equals(version, "Forever", StringComparison.OrdinalIgnoreCase)
                    || name is "计时器" or "循环计时器" or "战斗计时(秒)" or "战斗计时(分)" or "倒数" or "主手临时附魔" or "副手临时附魔" or "雄鹰数量" or "雄鹰时间" or "在背后")
                .Select(name => new StateOption(category, name)).ToList();
    }

    public static IReadOnlyList<StateOption> GetAllOptions(string category, string? version = null)
        => GetOptions(category, version);

    public static string GetCategoryDisplayName(string category)
        => string.Equals(category, CategoryState, StringComparison.Ordinal)
            ? CategoryPlayerDisplay
            : category;

    public static string GetStorageCategoryFromDisplay(string displayName)
        => string.Equals(displayName, CategoryPlayerDisplay, StringComparison.Ordinal)
            ? CategoryState
            : displayName;

    public static bool IsKnown(string category, string name)
        => !string.IsNullOrWhiteSpace(name)
           && GetNames(category).Contains(name, StringComparer.Ordinal);

    // 旧“难度”始终表示首领战难度，不能迁移为新增的副本难度。
    public static string NormalizeName(string name)
        => name == "难度" ? "首领战难度" : name;

    public static void NormalizeNames(List<string> names)
    {
        for (var index = 0; index < names.Count; index++)
            names[index] = NormalizeName(names[index]);
    }

    // 旧 Lua 配置中的区域字段原先位于“状态”，载入时迁移并去重。
    public static void RelocateRegionFields(IDictionary<string, List<string>> categorizedStates)
    {
        foreach (var names in categorizedStates.Values)
            if (names is not null) NormalizeNames(names);

        if (!categorizedStates.TryGetValue(CategoryState, out var stateFields) || stateFields is null)
            return;
        var fields = stateFields.Where(name => IsKnown(CategoryRegion, name)).ToArray();
        if (fields.Length == 0) return;
        if (!categorizedStates.TryGetValue(CategoryRegion, out var regionFields) || regionFields is null)
        {
            regionFields = [];
            categorizedStates[CategoryRegion] = regionFields;
        }
        foreach (var name in fields)
        {
            stateFields.Remove(name);
            if (!regionFields.Contains(name, StringComparer.Ordinal)) regionFields.Add(name);
        }
    }

    public static string? FindCategory(string name)
    {
        foreach (var (category, names) in Categories)
        {
            if (names.Contains(name, StringComparer.Ordinal))
            {
                return category;
            }
        }

        return null;
    }

    public static string ClassifyField(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return CategoryState;
        }

        // 特殊字段可带“目标”等前缀，已登记的完整名称优先于单位前缀。
        if (FindCategory(name) is { } knownCategory)
        {
            return knownCategory;
        }

        foreach (var category in TopCategories)
        {
            if (IsUnitPrefixCategory(category) && name.StartsWith(category, StringComparison.Ordinal))
            {
                return category;
            }
        }

        return CategoryState;
    }

    public static bool IsUnitPrefixCategory(string category)
        => category is CategoryTarget
            or CategoryFocus
            or CategoryMouseover
            or CategoryPet
            or CategoryBoss1
            or CategoryBoss2
            or CategoryBoss3
            or CategoryBoss4
            or CategoryBoss5;

    public static bool IsInCategory(string name, string category)
    {
        if (IsKnown(category, name))
        {
            return true;
        }

        // Lua 中已有但目录尚未收录的状态仍放在“状态”中，保证可见、可编辑。
        return string.Equals(category, CategoryState, StringComparison.Ordinal)
               && FindCategory(name) is null;
    }

    public static string GetStorageCategory(string category)
        => category;

    private static string[] GetNames(string category)
        => Categories.FirstOrDefault(item =>
            string.Equals(item.Category, category, StringComparison.Ordinal)).Names ?? [];

    /// <summary>规范顺序字段列表（含 state 顶部的 锚点），用于 Lua 序列化与像素偏移对齐。</summary>
    public static IReadOnlyList<string> GetOrderedNames(string category, string? version = null)
    {
        var list = GetOptions(category, version).Select(option => option.Name).ToList();
        if (string.Equals(category, CategoryState, StringComparison.Ordinal) && !list.Contains("锚点"))
        {
            list.Insert(0, "锚点");
        }

        return list;
    }

    public static readonly IReadOnlyDictionary<string, string> LuaCategoryKeys = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [CategoryState] = "state",
        [CategorySpecial] = "special",
        [CategoryResource] = "resource",
        [CategoryRegion] = "region",
        [CategoryConfig] = "config",
        [CategoryTarget] = "target",
        [CategoryFocus] = "focus",
        [CategoryMouseover] = "mouseover",
        [CategoryPet] = "pet",
        [CategoryBoss1] = "boss1",
        [CategoryBoss2] = "boss2",
        [CategoryBoss3] = "boss3",
        [CategoryBoss4] = "boss4",
        [CategoryBoss5] = "boss5",
    };

    private static readonly Dictionary<string, string> SharedLuaFieldKeys = new(StringComparer.Ordinal)
    {
        ["锚点"] = "anchor",
        ["职业"] = "class",
        ["专精"] = "spec",
        ["等级"] = "level",
        ["死亡"] = "dead",
        ["骑乘"] = "mounted",
        ["聊天输入"] = "chatting",
        ["饮水"] = "drinking",
        ["上马读条"] = "mounting",
        ["战斗时间"] = "combatTime",
        ["移动"] = "moving",
        ["生命值"] = "health",
        ["当前生命值"] = "healthCurrent",
        ["最大生命值"] = "healthMax",
        ["治疗预估"] = "incomingHeals",
        ["治疗吸收"] = "healAbsorbs",
        ["一键辅助"] = "assistedCombat",
        ["插入法术"] = "insertSpell",
        ["插入物品"] = "insertItem",
        ["队伍类型"] = "partyType",
        ["队伍人数"] = "partySize",
        ["英雄天赋"] = "heroTalent",
        ["施法目标"] = "castTarget",
        ["施法技能"] = "castSpell",
        ["技能等级"] = "spellRank",
        ["施法(正计时)"] = "castElapsed",
        ["施法(倒计时)"] = "castRemaining",
        ["引导"] = "channeling",
        ["蓄力"] = "empowering",
        ["蓄力层数"] = "empowerStage",
        ["上个技能"] = "lastSpell",
        ["公共冷却"] = "gcd",
        ["公共冷却max"] = "gcdMax",
        ["自动射击"] = "autoShot",
        ["自动攻击"] = "autoAttack",
        ["主手攻击剩余时间"] = "mainHandSwing",
        ["副手攻击剩余时间"] = "offHandSwing",
        ["自动射击剩余时间"] = "autoShotSwing",
        ["魔法"] = "dispelMagic",
        ["诅咒"] = "dispelCurse",
        ["疾病"] = "dispelDisease",
        ["中毒"] = "dispelPoison",
        ["流血"] = "dispelBleed",
        ["计时器"] = "timer",
        ["循环计时器"] = "loopTimer",
        ["战斗计时(秒)"] = "combatTimerSeconds",
        ["战斗计时(分)"] = "combatTimerMinutes",
        ["倒数"] = "countdown",
        ["主手临时附魔"] = "mainHandEnchant",
        ["副手临时附魔"] = "offHandEnchant",
        ["酒池"] = "stagger",
        ["符文"] = "runes",
        ["姿态"] = "stance",
        ["自律"] = "forbearance",
        ["天启骑士数量"] = "horsemenCount",
        ["雄鹰数量"] = "hawkCount",
        ["雄鹰时间"] = "hawkTime",
        ["在背后"] = "behindTarget",
        ["英勇打击"] = "heroicStrike",
        ["收割者战刃"] = "reaversGlaive",
        ["沸点"] = "boilingPoint",
        ["强化锁喉"] = "improvedGarrote",
        ["隐秘之刃"] = "hiddenBlade",
        ["风暴涌流图腾"] = "surgingTotem",
        ["风暴涌流图腾数量"] = "surgingTotemCount",
        ["治疗之泉图腾"] = "healingStreamTotem",
        ["治疗之泉图腾数量"] = "healingStreamTotemCount",
        ["爆发开关"] = "burst",
        ["次要爆发"] = "minorBurst",
        ["自定义模式"] = "customMode",
        ["爆发药水开关"] = "burstPotion",
        ["延迟"] = "delay",
        ["法力值"] = "mana",
        ["当前法力值"] = "manaCurrent",
        ["最大法力值"] = "manaMax",
        ["怒气值"] = "rage",
        ["集中值"] = "focus",
        ["能量值"] = "energy",
        ["符文能量"] = "runicPower",
        ["星界能量"] = "astralPower",
        ["漩涡值"] = "maelstrom",
        ["狂乱值"] = "insanity",
        ["奥术充能"] = "arcaneCharges",
        ["恶魔之怒"] = "fury",
        ["痛苦值"] = "pain",
        ["连击点"] = "comboPoints",
        ["神圣能量"] = "holyPower",
        ["精华能量"] = "essence",
        ["灵魂碎片"] = "soulShards",
        ["真气"] = "chi",
        ["增压层数"] = "empowers",
        ["法力值基础恢复"] = "manaBaseRegen",
        ["法力值施法恢复"] = "manaCastRegen",
        ["怒气值基础恢复"] = "rageBaseRegen",
        ["怒气值施法恢复"] = "rageCastRegen",
        ["集中值基础恢复"] = "focusBaseRegen",
        ["集中值施法恢复"] = "focusCastRegen",
        ["能量值基础恢复"] = "energyBaseRegen",
        ["能量值施法恢复"] = "energyCastRegen",
        ["符文基础恢复"] = "runesBaseRegen",
        ["符文施法恢复"] = "runesCastRegen",
        ["符文能量基础恢复"] = "runicPowerBaseRegen",
        ["符文能量施法恢复"] = "runicPowerCastRegen",
        ["星界能量基础恢复"] = "astralPowerBaseRegen",
        ["星界能量施法恢复"] = "astralPowerCastRegen",
        ["漩涡值基础恢复"] = "maelstromBaseRegen",
        ["漩涡值施法恢复"] = "maelstromCastRegen",
        ["狂乱值基础恢复"] = "insanityBaseRegen",
        ["狂乱值施法恢复"] = "insanityCastRegen",
        ["奥术充能基础恢复"] = "arcaneChargesBaseRegen",
        ["奥术充能施法恢复"] = "arcaneChargesCastRegen",
        ["恶魔之怒基础恢复"] = "furyBaseRegen",
        ["恶魔之怒施法恢复"] = "furyCastRegen",
        ["痛苦值基础恢复"] = "painBaseRegen",
        ["痛苦值施法恢复"] = "painCastRegen",
        ["连击点基础恢复"] = "comboPointsBaseRegen",
        ["连击点施法恢复"] = "comboPointsCastRegen",
        ["神圣能量基础恢复"] = "holyPowerBaseRegen",
        ["神圣能量施法恢复"] = "holyPowerCastRegen",
        ["精华能量基础恢复"] = "essenceBaseRegen",
        ["精华能量施法恢复"] = "essenceCastRegen",
        ["灵魂碎片基础恢复"] = "soulShardsBaseRegen",
        ["灵魂碎片施法恢复"] = "soulShardsCastRegen",
        ["真气基础恢复"] = "chiBaseRegen",
        ["真气施法恢复"] = "chiCastRegen",
        ["地图"] = "map",
        ["地下城"] = "dungeon",
        ["团队副本"] = "raid",
        ["首领战"] = "bossEncounter",
        ["首领战难度"] = "encounterDifficulty",
        ["副本难度"] = "instanceDifficulty",
        ["大秘境层数"] = "mythicPlusLevel",
        ["大秘境时间(分)"] = "mythicPlusMinutes",
        ["大秘境时间(秒)"] = "mythicPlusSeconds",
        ["首领战时间(分)"] = "encounterMinutes",
        ["首领战时间(秒)"] = "encounterSeconds",
        ["存在"] = "exists",
        ["单位"] = "unit",
        ["的目标单位"] = "targetUnit",
        ["可攻击"] = "attackable",
        ["可协助"] = "assistable",
        ["存活"] = "alive",
        ["生物类型"] = "creatureType",
        ["驱散类型"] = "dispelType",
        ["距离"] = "distance",
        ["NPCID"] = "npcId",
        ["施法可打断"] = "castInterruptible",
        ["引导可打断"] = "channelInterruptible",
    };

    public static string? GetLuaCategoryKey(string category)
        => LuaCategoryKeys.TryGetValue(category, out var key) ? key : null;

    public static string? GetLuaFieldKey(string category, string name)
    {
        if (IsUnitPrefixCategory(category) && string.Equals(name, "能量值", StringComparison.Ordinal))
        {
            return "power";
        }

        return SharedLuaFieldKeys.TryGetValue(name, out var key) ? key : null;
    }

    public sealed record StateOption(string Category, string Name)
    {
        public string Display => string.Equals(Category, "未识别", StringComparison.Ordinal)
            ? $"未识别 · {Name}"
            : Name;

        public override string ToString() => Display;
    }
}
