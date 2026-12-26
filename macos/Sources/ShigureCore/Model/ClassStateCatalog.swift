import Foundation

/// ClassBlocks states 可选字段目录（14 个顶层分类，支持 Retail 与 Forever 版本过滤）。
public enum ClassStateCatalog {
    public static let categoryState = "状态"
    public static let categoryPlayerDisplay = "玩家"
    public static let categorySpecial = "特殊"
    public static let categoryConfig = "配置开关"
    public static let categoryItem = "物品"
    public static let categoryResource = "能量"
    public static let categoryRegion = "区域"
    public static let categoryTarget = "目标"
    public static let categoryFocus = "焦点"
    public static let categoryMouseover = "鼠标"
    public static let categoryPet = "宠物"
    public static let categoryBoss1 = "首领1"
    public static let categoryBoss2 = "首领2"
    public static let categoryBoss3 = "首领3"
    public static let categoryBoss4 = "首领4"
    public static let categoryBoss5 = "首领5"

    public static let topCategories: [String] = [
        categoryState, categorySpecial, categoryResource, categoryRegion, categoryConfig,
        categoryTarget, categoryFocus, categoryMouseover, categoryPet,
        categoryBoss1, categoryBoss2, categoryBoss3, categoryBoss4, categoryBoss5
    ]

    public static let bareStateCategories: [String] = [
        categoryState, categorySpecial, categoryResource, categoryRegion, categoryConfig
    ]

    private static let bossStateNames: [String] = [
        "可攻击", "可协助", "存活", "生物类型", "驱散类型",
        "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收",
        "能量值", "距离", "施法技能", "施法(倒计时)", "施法(正计时)", "施法可打断", "引导", "引导可打断"
    ]

    public static let categories: [(category: String, names: [String])] = [
        (categoryState, [
            "职业", "专精", "等级", "死亡", "骑乘", "聊天输入", "饮水", "上马读条", "战斗时间", "移动",
            "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收",
            "一键辅助", "插入法术", "插入物品", "队伍类型", "队伍人数",
            "英雄天赋", "施法目标", "施法技能", "技能等级",
            "施法(正计时)", "施法(倒计时)", "引导", "蓄力", "蓄力层数",
            "上个技能", "公共冷却", "公共冷却max", "自动射击", "自动攻击",
            "主手攻击剩余时间", "副手攻击剩余时间", "自动射击剩余时间",
            "魔法", "诅咒", "疾病", "中毒", "流血"
        ]),
        (categorySpecial, [
            "计时器", "循环计时器", "战斗计时(秒)", "战斗计时(分)",
            "倒数", "主手临时附魔", "副手临时附魔",
            "酒池", "符文", "姿态", "自律", "天启骑士数量", "雄鹰数量", "雄鹰时间", "在背后",
            "英勇打击", "收割者战刃", "沸点", "强化锁喉", "隐秘之刃",
            "风暴涌流图腾", "风暴涌流图腾数量", "治疗之泉图腾", "治疗之泉图腾数量"
        ]),
        (categoryConfig, [
            "爆发开关", "次要爆发", "自定义模式", "爆发药水开关", "延迟"
        ]),
        (categoryResource, [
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
        (categoryRegion, [
            "地图", "地下城", "团队副本", "首领战", "首领战难度", "副本难度",
            "大秘境层数", "大秘境时间(分)", "大秘境时间(秒)", "首领战时间(分)", "首领战时间(秒)"
        ]),
        (categoryTarget, [
            "单位", "的目标单位", "可攻击", "可协助", "存活", "生物类型", "驱散类型",
            "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收",
            "能量值", "距离", "施法技能", "NPCID", "施法(倒计时)", "施法(正计时)", "施法可打断", "引导", "引导可打断"
        ]),
        (categoryFocus, [
            "单位", "可攻击", "可协助", "存活", "生物类型", "驱散类型",
            "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收",
            "能量值", "距离", "施法技能", "施法(倒计时)", "施法(正计时)", "施法可打断", "引导", "引导可打断"
        ]),
        (categoryMouseover, [
            "单位", "可攻击", "可协助", "存活", "生物类型", "驱散类型",
            "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收",
            "能量值", "距离", "施法(倒计时)", "施法(正计时)", "施法可打断", "引导", "引导可打断"
        ]),
        (categoryPet, [
            "存在", "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收", "能量值"
        ]),
        (categoryBoss1, bossStateNames),
        (categoryBoss2, bossStateNames),
        (categoryBoss3, bossStateNames),
        (categoryBoss4, bossStateNames),
        (categoryBoss5, bossStateNames)
    ]

    private static let foreverOnlySpecials: Set<String> = [
        "计时器", "循环计时器", "战斗计时(秒)", "战斗计时(分)", "倒数",
        "主手临时附魔", "副手临时附魔", "雄鹰数量", "雄鹰时间", "在背后"
    ]

    public static func names(in category: String, version: GameVersion? = nil) -> [String] {
        guard let list = categories.first(where: { $0.category == category })?.names else { return [] }
        guard let version else { return list }
        let isForever = version.isForever
        return list.filter { name in
            if category == categoryState && name == "专精" && isForever { return false }
            if (name == "当前法力值" || name == "最大法力值") && !isForever { return false }
            if category == categoryTarget && name == "NPCID" && !isForever { return false }
            if category == categoryState && ["主手攻击剩余时间", "副手攻击剩余时间", "自动射击剩余时间"].contains(name) && !isForever { return false }
            if category == categorySpecial && ["雄鹰数量", "雄鹰时间", "在背后"].contains(name) && !isForever { return false }
            if category == categorySpecial && isForever && !foreverOnlySpecials.contains(name) { return false }
            return true
        }
    }

    public static func names(in category: String, isForever: Bool) -> [String] {
        names(in: category, version: isForever ? .forever : .retail)
    }

    public static func displayName(forCategory category: String) -> String {
        category == categoryState ? categoryPlayerDisplay : category
    }

    public static func displayName(of category: String) -> String {
        displayName(forCategory: category)
    }

    public static func isKnown(category: String, name: String) -> Bool {
        !name.isBlank && names(in: category).contains(name)
    }

    public static func isInCategory(name: String, category: String, isForever: Bool = false) -> Bool {
        !name.isBlank && names(in: category, isForever: isForever).contains(name)
    }

    /// 旧“难度”始终对应“首领战难度”，不能迁移为“副本难度”。
    public static func normalizeName(_ name: String) -> String {
        name == "难度" ? "首领战难度" : name
    }

    /// 载入旧 Lua 时把原放于「状态」的区域字段迁移到「区域」并去重。
    public static func relocateRegionFields(_ categorized: inout [String: [String]]) {
        for key in Array(categorized.keys) {
            categorized[key] = categorized[key]?.map(normalizeName)
        }
        guard var stateFields = categorized[categoryState] else { return }
        let regionFields = stateFields.filter { isKnown(category: categoryRegion, name: $0) }
        guard !regionFields.isEmpty else { return }
        var dest = categorized[categoryRegion] ?? []
        for field in regionFields {
            stateFields.removeAll { $0 == field }
            if !dest.contains(field) { dest.append(field) }
        }
        categorized[categoryState] = stateFields
        categorized[categoryRegion] = dest
    }

    public static func findCategory(of name: String) -> String? {
        categories.first { $0.names.contains(name) }?.category
    }

    public static func isUnitPrefixCategory(_ category: String) -> Bool {
        switch category {
        case categoryTarget, categoryFocus, categoryMouseover, categoryPet,
             categoryBoss1, categoryBoss2, categoryBoss3, categoryBoss4, categoryBoss5:
            return true
        default:
            return false
        }
    }

    public static func classifyField(_ name: String) -> String {
        guard !name.isBlank else { return categoryState }
        if let known = findCategory(of: name) { return known }
        for category in topCategories where isUnitPrefixCategory(category) && name.hasPrefix(category) {
            return category
        }
        return categoryState
    }

    // MARK: - Lua 英文键名映射（UI 与 config.json 保持中文；Lua ClassBlocks.states 使用英文布尔表）

    public static let luaCategoryKeys: [String: String] = [
        categoryState: "state",
        categorySpecial: "special",
        categoryResource: "resource",
        categoryRegion: "region",
        categoryConfig: "config",
        categoryTarget: "target",
        categoryFocus: "focus",
        categoryMouseover: "mouseover",
        categoryPet: "pet",
        categoryBoss1: "boss1",
        categoryBoss2: "boss2",
        categoryBoss3: "boss3",
        categoryBoss4: "boss4",
        categoryBoss5: "boss5",
    ]

    public static let categoryByLuaKey: [String: String] = Dictionary(
        uniqueKeysWithValues: luaCategoryKeys.map { ($0.value, $0.key) }
    )

    public static func luaCategoryKey(_ category: String) -> String? {
        luaCategoryKeys[category]
    }

    private static let sharedFieldKeys: [String: String] = [
        "锚点": "anchor",
        "职业": "class",
        "专精": "spec",
        "等级": "level",
        "死亡": "dead",
        "骑乘": "mounted",
        "聊天输入": "chatting",
        "饮水": "drinking",
        "上马读条": "mounting",
        "战斗时间": "combatTime",
        "移动": "moving",
        "生命值": "health",
        "当前生命值": "healthCurrent",
        "最大生命值": "healthMax",
        "治疗预估": "incomingHeals",
        "治疗吸收": "healAbsorbs",
        "一键辅助": "assistedCombat",
        "插入法术": "insertSpell",
        "插入物品": "insertItem",
        "队伍类型": "partyType",
        "队伍人数": "partySize",
        "英雄天赋": "heroTalent",
        "施法目标": "castTarget",
        "施法技能": "castSpell",
        "技能等级": "spellRank",
        "施法(正计时)": "castElapsed",
        "施法(倒计时)": "castRemaining",
        "引导": "channeling",
        "蓄力": "empowering",
        "蓄力层数": "empowerStage",
        "上个技能": "lastSpell",
        "公共冷却": "gcd",
        "公共冷却max": "gcdMax",
        "自动射击": "autoShot",
        "自动攻击": "autoAttack",
        "主手攻击剩余时间": "mainHandSwing",
        "副手攻击剩余时间": "offHandSwing",
        "自动射击剩余时间": "autoShotSwing",
        "魔法": "dispelMagic",
        "诅咒": "dispelCurse",
        "疾病": "dispelDisease",
        "中毒": "dispelPoison",
        "流血": "dispelBleed",
        // special
        "计时器": "timer",
        "循环计时器": "loopTimer",
        "战斗计时(秒)": "combatTimerSeconds",
        "战斗计时(分)": "combatTimerMinutes",
        "倒数": "countdown",
        "主手临时附魔": "mainHandEnchant",
        "副手临时附魔": "offHandEnchant",
        "酒池": "stagger",
        "符文": "runes",
        "姿态": "stance",
        "自律": "forbearance",
        "天启骑士数量": "horsemenCount",
        "雄鹰数量": "hawkCount",
        "雄鹰时间": "hawkTime",
        "在背后": "behindTarget",
        "英勇打击": "heroicStrike",
        "收割者战刃": "reaversGlaive",
        "沸点": "boilingPoint",
        "强化锁喉": "improvedGarrote",
        "隐秘之刃": "hiddenBlade",
        "风暴涌流图腾": "surgingTotem",
        "风暴涌流图腾数量": "surgingTotemCount",
        "治疗之泉图腾": "healingStreamTotem",
        "治疗之泉图腾数量": "healingStreamTotemCount",
        // config
        "爆发开关": "burst",
        "次要爆发": "minorBurst",
        "自定义模式": "customMode",
        "爆发药水开关": "burstPotion",
        "延迟": "delay",
        // resource
        "法力值": "mana",
        "当前法力值": "manaCurrent",
        "最大法力值": "manaMax",
        "怒气值": "rage",
        "集中值": "focus",
        "能量值": "energy",
        "符文能量": "runicPower",
        "星界能量": "astralPower",
        "漩涡值": "maelstrom",
        "狂乱值": "insanity",
        "奥术充能": "arcaneCharges",
        "恶魔之怒": "fury",
        "痛苦值": "pain",
        "连击点": "comboPoints",
        "神圣能量": "holyPower",
        "精华能量": "essence",
        "灵魂碎片": "soulShards",
        "真气": "chi",
        "增压层数": "empowers",
        "法力值基础恢复": "manaBaseRegen",
        "法力值施法恢复": "manaCastRegen",
        "怒气值基础恢复": "rageBaseRegen",
        "怒气值施法恢复": "rageCastRegen",
        "集中值基础恢复": "focusBaseRegen",
        "集中值施法恢复": "focusCastRegen",
        "能量值基础恢复": "energyBaseRegen",
        "能量值施法恢复": "energyCastRegen",
        "符文基础恢复": "runesBaseRegen",
        "符文施法恢复": "runesCastRegen",
        "符文能量基础恢复": "runicPowerBaseRegen",
        "符文能量施法恢复": "runicPowerCastRegen",
        "星界能量基础恢复": "astralPowerBaseRegen",
        "星界能量施法恢复": "astralPowerCastRegen",
        "漩涡值基础恢复": "maelstromBaseRegen",
        "漩涡值施法恢复": "maelstromCastRegen",
        "狂乱值基础恢复": "insanityBaseRegen",
        "狂乱值施法恢复": "insanityCastRegen",
        "奥术充能基础恢复": "arcaneChargesBaseRegen",
        "奥术充能施法恢复": "arcaneChargesCastRegen",
        "恶魔之怒基础恢复": "furyBaseRegen",
        "恶魔之怒施法恢复": "furyCastRegen",
        "痛苦值基础恢复": "painBaseRegen",
        "痛苦值施法恢复": "painCastRegen",
        "连击点基础恢复": "comboPointsBaseRegen",
        "连击点施法恢复": "comboPointsCastRegen",
        "神圣能量基础恢复": "holyPowerBaseRegen",
        "神圣能量施法恢复": "holyPowerCastRegen",
        "精华能量基础恢复": "essenceBaseRegen",
        "精华能量施法恢复": "essenceCastRegen",
        "灵魂碎片基础恢复": "soulShardsBaseRegen",
        "灵魂碎片施法恢复": "soulShardsCastRegen",
        "真气基础恢复": "chiBaseRegen",
        "真气施法恢复": "chiCastRegen",
        // region
        "地图": "map",
        "地下城": "dungeon",
        "团队副本": "raid",
        "首领战": "bossEncounter",
        "首领战难度": "encounterDifficulty",
        "副本难度": "instanceDifficulty",
        "大秘境层数": "mythicPlusLevel",
        "大秘境时间(分)": "mythicPlusMinutes",
        "大秘境时间(秒)": "mythicPlusSeconds",
        "首领战时间(分)": "encounterMinutes",
        "首领战时间(秒)": "encounterSeconds",
        // unit categories
        "存在": "exists",
        "单位": "unit",
        "的目标单位": "targetUnit",
        "可攻击": "attackable",
        "可协助": "assistable",
        "存活": "alive",
        "生物类型": "creatureType",
        "驱散类型": "dispelType",
        "距离": "distance",
        "NPCID": "npcId",
        "施法可打断": "castInterruptible",
        "引导可打断": "channelInterruptible",
    ]

    public static func luaFieldKey(category: String, name: String) -> String? {
        if isUnitPrefixCategory(category) && name == "能量值" {
            return "power"
        }
        return sharedFieldKeys[name]
    }

    public static func fieldName(fromLuaKey luaKey: String, category: String) -> String? {
        if isUnitPrefixCategory(category) && luaKey == "power" {
            return "能量值"
        }
        for (zh, en) in sharedFieldKeys where en == luaKey {
            if isUnitPrefixCategory(category) && zh == "能量值" { continue }
            return zh
        }
        return nil
    }

    /// 规范顺序字段列表（含 `state` 顶部的 `锚点`），用于 Lua 序列化与像素偏移对齐。
    public static func orderedNames(in category: String, version: GameVersion? = nil) -> [String] {
        var list = names(in: category, version: version)
        if category == categoryState && !list.contains("锚点") {
            list.insert("锚点", at: 0)
        }
        return list
    }
}
