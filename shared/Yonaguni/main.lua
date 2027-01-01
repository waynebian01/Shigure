local addon, ns = ...

local type = type
local pairs = pairs
local ipairs = ipairs
local tonumber = tonumber
local tinsert = tinsert
local mathMin = math.min

local STATE_CATEGORY_ORDER = {
    "状态", "特殊", "能量", "区域", "配置开关", "目标", "焦点", "鼠标", "宠物",
    "首领1", "首领2", "首领3", "首领4", "首领5",
}

local BARE_KEY_CATEGORIES = {
    ["状态"] = true,
    ["特殊"] = true,
    ["能量"] = true,
    ["区域"] = true,
    ["配置开关"] = true,
}

local CREATURE_TYPE_UNIT_CATEGORIES = {
    ["目标"] = "target",
    ["焦点"] = "focus",
    ["鼠标"] = "mouseover",
    ["首领1"] = "boss1",
    ["首领2"] = "boss2",
    ["首领3"] = "boss3",
    ["首领4"] = "boss4",
    ["首领5"] = "boss5",
}

local LEGACY_GROUP_STATE_ORDER = {
    "health", "healthMax", "incomingHeals", "healAbsorbs", "role", "dispel", "class",
    "dispelMagic", "dispelCurse", "dispelDisease", "dispelPoison", "dispelBleed",
    "assistable",
}

local GROUP_HEALTH_ROW_FIELDS = {
    health = true,
    healthMax = true,
    incomingHeals = true,
    healAbsorbs = true,
}

local GROUP_DISPEL_FIELDS = {
    "dispelMagic", "dispelCurse", "dispelDisease", "dispelPoison", "dispelBleed",
}

local GROUP_SUPPORTED_FIELDS = {
    role = true,
    class = true,
    assistable = true,
    dispelMagic = true,
    dispelCurse = true,
    dispelDisease = true,
    dispelPoison = true,
    dispelBleed = true,
}

local LEGACY_GROUP_DEBUFFS = {
    playerDebuff1 = 1,
    playerDebuff2 = 2,
    playerDebuff3 = 3,
}

function Yonaguni:RefreshPlayerState()
    self.isInitialized = false
    self.state.isDead = UnitIsDeadOrGhost("player")
    self.state.isChatOpen = false
    self.state.drinkStatus = false
    self.state.mountCasting = false
    self:UpdateStateBlock("状态", "死亡")
    self:UpdateStateBlock("状态", "聊天输入")
    self:UpdateStateBlock("状态", "饮水")
    self:UpdateStateBlock("状态", "上马读条")
    self:RefreshPlayerMountedState()
    self:RefreshPlayerPetState()
    self:RefreshPlayerCombatState()
    self:SetPlayerMoving(IsPlayerMoving())
    self:UpdateStateBlock("状态", "自动射击")
    self:UpdateStateBlock("状态", "自动攻击")
    self:RefreshPlayerCastStateBlocks()
    self:RefreshLossOfControlState()
    self:UpdatePlayerHealth()
    self:RefreshAssistedCombatSuggestion()
    self:RefreshTrackedUnitIdentityStates()
    self:RefreshGroupTypeState()
    self:RefreshGroupCountState()
    if self.isRetail then
        self:UpdateHeroTalent()
    end
    self:RefreshPlayerMapState()
    self:UpdateStateBlock("区域", "首领战")
    self:UpdateStateBlock("区域", "首领战难度")
    if self.isRetail then
        self:RefreshMythicPlusState()
    end
    self:RefreshPlayerBars()
    self:RefreshShapeshiftFormState()
    if self.isRetail then
        self:UpdatePlayerStagger()
        self:UpdateRune()
    else
        self:UpdateStateBlock("特殊", "在背后")
    end
    self:RefreshTargetRangeState()
    self:RefreshFocusRangeState()
    self:RefreshTargetHealthState()
    self:RefreshFocusHealthState()
    self:RefreshTargetPowerState()
    self:RefreshFocusPowerState()
    self:RefreshBossUnitStates()
    if self.isForever then
        self:RefreshRawValueStateBlocks()
    else
        self:RefreshHealthRgbStateBlocks()
    end
    self:RebuildGroupRoster()
    self:RefreshAllPlayerPowers()
    C_Timer.After(1, function()
        self:RefreshPlayerConfigStateBlocks()
        self.isInitialized = true
    end)
end

-- states 支持分类表：状态/特殊/能量/区域/配置开关/目标/焦点/鼠标/宠物/首领1-5
-- blocks.state 键：基础分类用名称本身；单位分类用 分类..名称（如 目标生命值）
local STATE_CATEGORY_MAP = {
    { en = "state", zh = "状态" },
    { en = "special", zh = "特殊" },
    { en = "resource", zh = "能量" },
    { en = "region", zh = "区域" },
    { en = "config", zh = "配置开关" },
    { en = "target", zh = "目标" },
    { en = "focus", zh = "焦点" },
    { en = "mouseover", zh = "鼠标" },
    { en = "pet", zh = "宠物" },
    { en = "boss1", zh = "首领1" },
    { en = "boss2", zh = "首领2" },
    { en = "boss3", zh = "首领3" },
    { en = "boss4", zh = "首领4" },
    { en = "boss5", zh = "首领5" },
}

local BOSS_STATE_FIELDS = {
    { en = "attackable", zh = "可攻击" },
    { en = "assistable", zh = "可协助" },
    { en = "alive", zh = "存活" },
    { en = "creatureType", zh = "生物类型" },
    { en = "dispelType", zh = "驱散类型" },
    { en = "health", zh = "生命值" },
    { en = "healthCurrent", zh = "当前生命值" },
    { en = "healthMax", zh = "最大生命值" },
    { en = "incomingHeals", zh = "治疗预估" },
    { en = "healAbsorbs", zh = "治疗吸收" },
    { en = "power", zh = "能量值" },
    { en = "distance", zh = "距离" },
    { en = "castSpell", zh = "施法技能" },
    { en = "castRemaining", zh = "施法(倒计时)" },
    { en = "castElapsed", zh = "施法(正计时)" },
    { en = "castInterruptible", zh = "施法可打断" },
    { en = "channeling", zh = "引导" },
    { en = "channelInterruptible", zh = "引导可打断" },
}

local STATE_FIELD_ORDER = {
    state = {
        { en = "anchor", zh = "锚点" },
        { en = "class", zh = "职业" },
        { en = "spec", zh = "专精" },
        { en = "level", zh = "等级" },
        { en = "dead", zh = "死亡" },
        { en = "mounted", zh = "骑乘" },
        { en = "chatting", zh = "聊天输入" },
        { en = "drinking", zh = "饮水" },
        { en = "mounting", zh = "上马读条" },
        { en = "combatTime", zh = "战斗时间" },
        { en = "moving", zh = "移动" },
        { en = "health", zh = "生命值" },
        { en = "healthCurrent", zh = "当前生命值" },
        { en = "healthMax", zh = "最大生命值" },
        { en = "incomingHeals", zh = "治疗预估" },
        { en = "healAbsorbs", zh = "治疗吸收" },
        { en = "assistedCombat", zh = "一键辅助" },
        { en = "insertSpell", zh = "插入法术" },
        { en = "insertItem", zh = "插入物品" },
        { en = "partyType", zh = "队伍类型" },
        { en = "partySize", zh = "队伍人数" },
        { en = "heroTalent", zh = "英雄天赋" },
        { en = "castTarget", zh = "施法目标" },
        { en = "castSpell", zh = "施法技能" },
        { en = "spellRank", zh = "技能等级" },
        { en = "castElapsed", zh = "施法(正计时)" },
        { en = "castRemaining", zh = "施法(倒计时)" },
        { en = "channeling", zh = "引导" },
        { en = "empowering", zh = "蓄力" },
        { en = "empowerStage", zh = "蓄力层数" },
        { en = "lastSpell", zh = "上个技能" },
        { en = "gcd", zh = "公共冷却" },
        { en = "gcdMax", zh = "公共冷却max" },
        { en = "autoShot", zh = "自动射击" },
        { en = "autoAttack", zh = "自动攻击" },
        { en = "mainHandSwing", zh = "主手攻击剩余时间" },
        { en = "offHandSwing", zh = "副手攻击剩余时间" },
        { en = "autoShotSwing", zh = "自动射击剩余时间" },
        { en = "dispelMagic", zh = "魔法" },
        { en = "dispelCurse", zh = "诅咒" },
        { en = "dispelDisease", zh = "疾病" },
        { en = "dispelPoison", zh = "中毒" },
        { en = "dispelBleed", zh = "流血" },
        { en = "lossOfControlSpellId", zh = "失控技能ID" },
        { en = "lossOfControlRemaining", zh = "失控剩余时间" },
    },
    special = {
        { en = "timer", zh = "计时器" },
        { en = "loopTimer", zh = "循环计时器" },
        { en = "combatTimerSeconds", zh = "战斗计时(秒)" },
        { en = "countdown", zh = "倒数" },
        { en = "mainHandEnchant", zh = "主手临时附魔" },
        { en = "offHandEnchant", zh = "副手临时附魔" },
        { en = "stagger", zh = "酒池" },
        { en = "runes", zh = "符文" },
        { en = "stance", zh = "姿态" },
        { en = "forbearance", zh = "自律" },
        { en = "horsemenCount", zh = "天启骑士数量" },
        { en = "hawkCount", zh = "雄鹰数量" },
        { en = "hawkTime", zh = "雄鹰时间" },
        { en = "behindTarget", zh = "在背后" },
        { en = "heroicStrike", zh = "英勇打击" },
        { en = "reaversGlaive", zh = "收割者战刃" },
        { en = "boilingPoint", zh = "沸点" },
        { en = "improvedGarrote", zh = "强化锁喉" },
        { en = "hiddenBlade", zh = "隐秘之刃" },
        { en = "surgingTotem", zh = "风暴涌流图腾" },
        { en = "surgingTotemCount", zh = "风暴涌流图腾数量" },
        { en = "healingStreamTotem", zh = "治疗之泉图腾" },
        { en = "healingStreamTotemCount", zh = "治疗之泉图腾数量" },
    },
    config = {
        { en = "burst", zh = "爆发开关" },
        { en = "minorBurst", zh = "次要爆发" },
        { en = "customMode", zh = "自定义模式" },
        { en = "burstPotion", zh = "爆发药水开关" },
        { en = "delay", zh = "延迟" },
    },
    resource = {
        { en = "mana", zh = "法力值" },
        { en = "manaCurrent", zh = "当前法力值" },
        { en = "manaMax", zh = "最大法力值" },
        { en = "rage", zh = "怒气值" },
        { en = "focus", zh = "集中值" },
        { en = "energy", zh = "能量值" },
        { en = "runes", zh = "符文" },
        { en = "runicPower", zh = "符文能量" },
        { en = "astralPower", zh = "星界能量" },
        { en = "maelstrom", zh = "漩涡值" },
        { en = "insanity", zh = "狂乱值" },
        { en = "arcaneCharges", zh = "奥术充能" },
        { en = "fury", zh = "恶魔之怒" },
        { en = "pain", zh = "痛苦值" },
        { en = "comboPoints", zh = "连击点" },
        { en = "holyPower", zh = "神圣能量" },
        { en = "essence", zh = "精华能量" },
        { en = "soulShards", zh = "灵魂碎片" },
        { en = "chi", zh = "真气" },
        { en = "empowers", zh = "增压层数" },
        { en = "manaBaseRegen", zh = "法力值基础恢复" },
        { en = "manaCastRegen", zh = "法力值施法恢复" },
        { en = "rageBaseRegen", zh = "怒气值基础恢复" },
        { en = "rageCastRegen", zh = "怒气值施法恢复" },
        { en = "focusBaseRegen", zh = "集中值基础恢复" },
        { en = "focusCastRegen", zh = "集中值施法恢复" },
        { en = "energyBaseRegen", zh = "能量值基础恢复" },
        { en = "energyCastRegen", zh = "能量值施法恢复" },
        { en = "runesBaseRegen", zh = "符文基础恢复" },
        { en = "runesCastRegen", zh = "符文施法恢复" },
        { en = "runicPowerBaseRegen", zh = "符文能量基础恢复" },
        { en = "runicPowerCastRegen", zh = "符文能量施法恢复" },
        { en = "astralPowerBaseRegen", zh = "星界能量基础恢复" },
        { en = "astralPowerCastRegen", zh = "星界能量施法恢复" },
        { en = "maelstromBaseRegen", zh = "漩涡值基础恢复" },
        { en = "maelstromCastRegen", zh = "漩涡值施法恢复" },
        { en = "insanityBaseRegen", zh = "狂乱值基础恢复" },
        { en = "insanityCastRegen", zh = "狂乱值施法恢复" },
        { en = "arcaneChargesBaseRegen", zh = "奥术充能基础恢复" },
        { en = "arcaneChargesCastRegen", zh = "奥术充能施法恢复" },
        { en = "furyBaseRegen", zh = "恶魔之怒基础恢复" },
        { en = "furyCastRegen", zh = "恶魔之怒施法恢复" },
        { en = "painBaseRegen", zh = "痛苦值基础恢复" },
        { en = "painCastRegen", zh = "痛苦值施法恢复" },
        { en = "comboPointsBaseRegen", zh = "连击点基础恢复" },
        { en = "comboPointsCastRegen", zh = "连击点施法恢复" },
        { en = "holyPowerBaseRegen", zh = "神圣能量基础恢复" },
        { en = "holyPowerCastRegen", zh = "神圣能量施法恢复" },
        { en = "essenceBaseRegen", zh = "精华能量基础恢复" },
        { en = "essenceCastRegen", zh = "精华能量施法恢复" },
        { en = "soulShardsBaseRegen", zh = "灵魂碎片基础恢复" },
        { en = "soulShardsCastRegen", zh = "灵魂碎片施法恢复" },
        { en = "chiBaseRegen", zh = "真气基础恢复" },
        { en = "chiCastRegen", zh = "真气施法恢复" },
    },
    region = {
        { en = "map", zh = "地图" },
        { en = "dungeon", zh = "地下城" },
        { en = "raid", zh = "团队副本" },
        { en = "bossEncounter", zh = "首领战" },
        { en = "encounterDifficulty", zh = "首领战难度" },
        { en = "instanceDifficulty", zh = "副本难度" },
        { en = "mythicPlusLevel", zh = "大秘境层数" },
        { en = "mythicPlusSeconds", zh = "大秘境时间(秒)" },
        { en = "encounterSeconds", zh = "首领战时间(秒)" },
    },
    target = {
        { en = "unit", zh = "单位" },
        { en = "targetUnit", zh = "的目标单位" },
        { en = "attackable", zh = "可攻击" },
        { en = "assistable", zh = "可协助" },
        { en = "alive", zh = "存活" },
        { en = "creatureType", zh = "生物类型" },
        { en = "dispelType", zh = "驱散类型" },
        { en = "health", zh = "生命值" },
        { en = "healthCurrent", zh = "当前生命值" },
        { en = "healthMax", zh = "最大生命值" },
        { en = "incomingHeals", zh = "治疗预估" },
        { en = "healAbsorbs", zh = "治疗吸收" },
        { en = "power", zh = "能量值" },
        { en = "distance", zh = "距离" },
        { en = "castSpell", zh = "施法技能" },
        { en = "npcId", zh = "NPCID" },
        { en = "castRemaining", zh = "施法(倒计时)" },
        { en = "castElapsed", zh = "施法(正计时)" },
        { en = "castInterruptible", zh = "施法可打断" },
        { en = "channeling", zh = "引导" },
        { en = "channelInterruptible", zh = "引导可打断" },
    },
    focus = {
        { en = "unit", zh = "单位" },
        { en = "attackable", zh = "可攻击" },
        { en = "assistable", zh = "可协助" },
        { en = "alive", zh = "存活" },
        { en = "creatureType", zh = "生物类型" },
        { en = "dispelType", zh = "驱散类型" },
        { en = "health", zh = "生命值" },
        { en = "healthCurrent", zh = "当前生命值" },
        { en = "healthMax", zh = "最大生命值" },
        { en = "incomingHeals", zh = "治疗预估" },
        { en = "healAbsorbs", zh = "治疗吸收" },
        { en = "power", zh = "能量值" },
        { en = "distance", zh = "距离" },
        { en = "castSpell", zh = "施法技能" },
        { en = "castRemaining", zh = "施法(倒计时)" },
        { en = "castElapsed", zh = "施法(正计时)" },
        { en = "castInterruptible", zh = "施法可打断" },
        { en = "channeling", zh = "引导" },
        { en = "channelInterruptible", zh = "引导可打断" },
    },
    mouseover = {
        { en = "unit", zh = "单位" },
        { en = "attackable", zh = "可攻击" },
        { en = "assistable", zh = "可协助" },
        { en = "alive", zh = "存活" },
        { en = "creatureType", zh = "生物类型" },
        { en = "dispelType", zh = "驱散类型" },
        { en = "health", zh = "生命值" },
        { en = "healthCurrent", zh = "当前生命值" },
        { en = "healthMax", zh = "最大生命值" },
        { en = "incomingHeals", zh = "治疗预估" },
        { en = "healAbsorbs", zh = "治疗吸收" },
        { en = "power", zh = "能量值" },
        { en = "distance", zh = "距离" },
        { en = "castRemaining", zh = "施法(倒计时)" },
        { en = "castElapsed", zh = "施法(正计时)" },
        { en = "castInterruptible", zh = "施法可打断" },
        { en = "channeling", zh = "引导" },
        { en = "channelInterruptible", zh = "引导可打断" },
    },
    pet = {
        { en = "exists", zh = "存在" },
        { en = "health", zh = "生命值" },
        { en = "healthCurrent", zh = "当前生命值" },
        { en = "healthMax", zh = "最大生命值" },
        { en = "incomingHeals", zh = "治疗预估" },
        { en = "healAbsorbs", zh = "治疗吸收" },
        { en = "power", zh = "能量值" },
    },
    boss1 = BOSS_STATE_FIELDS,
    boss2 = BOSS_STATE_FIELDS,
    boss3 = BOSS_STATE_FIELDS,
    boss4 = BOSS_STATE_FIELDS,
    boss5 = BOSS_STATE_FIELDS,
}

local function AppendStateEntry(self, blocks, category, name, index)
    local stateName = name == "难度" and "首领战难度" or name
    local key = BARE_KEY_CATEGORIES[category] and stateName or (category .. stateName)
    blocks.state[key] = index
    local rgbState = ((name == "当前生命值" or name == "最大生命值" or name == "治疗预估" or name == "治疗吸收")
        and (category == "状态" or category == "目标" or category == "焦点" or category == "鼠标" or category == "宠物" or category:match("^首领[1-5]$")))
        or (category == "状态" and (name == "战斗时间" or name == "失控技能ID"))
        or (self.isForever and (name == "当前法力值" or name == "最大法力值") and category == "能量")
        or (category == "特殊" and (name == "主手临时附魔" or name == "副手临时附魔"
            or name == "计时器" or name == "循环计时器" or name == "战斗计时(秒)"))
        or (category == "能量" and (name:match("基础恢复$") or name:match("施法恢复$")))
        or (self.isForever and name == "NPCID" and category == "目标")
        or ((name == "地图" or name == "首领战" or name == "大秘境时间(秒)" or name == "首领战时间(秒)") and category == "区域")
        or name == "施法技能" and (category == "目标" or category == "焦点"
        or category == "首领1" or category == "首领2" or category == "首领3"
        or category == "首领4" or category == "首领5")
    return index + (rgbState and 2 or 1)
end

local function LoadStateBlocks(self, states, blocks, index)
    if type(states) ~= "table" then return index end
    local hasEnglish = false
    for _, map in ipairs(STATE_CATEGORY_MAP) do
        if type(states[map.en]) == "table" then
            hasEnglish = true
            break
        end
    end
    if hasEnglish then
        for _, map in ipairs(STATE_CATEGORY_MAP) do
            local tbl = states[map.en]
            if type(tbl) == "table" then
                local fields = STATE_FIELD_ORDER[map.en]
                if fields then
                    for _, field in ipairs(fields) do
                        if tbl[field.en] == true then
                            index = AppendStateEntry(self, blocks, map.zh, field.zh, index)
                        end
                    end
                end
            end
        end
        return index
    end
    local nested = states["状态"] or states["特殊"] or states["能量"]
        or states["区域"] or states["配置开关"] or states["目标"] or states["焦点"] or states["鼠标"]
        or states["宠物"]
        or states["首领1"] or states["首领2"] or states["首领3"]
        or states["首领4"] or states["首领5"]
    if nested then
        for _, category in ipairs(STATE_CATEGORY_ORDER) do
            local list = states[category]
            if type(list) == "table" then
                for _, name in ipairs(list) do
                    if name then
                        index = AppendStateEntry(self, blocks, category, name, index)
                    end
                end
            end
        end
    else
        for _, name in ipairs(states) do
            if name then
                blocks.state[name == "难度" and "首领战难度" or name] = index
                local isTwoCell = (self.isForever and name == "目标NPCID")
                    or name == "地图" or name == "首领战"
                    or name == "大秘境时间(秒)" or name == "首领战时间(秒)"
                    or name == "战斗时间" or name == "失控技能ID" or name == "计时器" or name == "循环计时器" or name == "战斗计时(秒)"
                    or name == "主手临时附魔" or name == "副手临时附魔"
                    or name:match("基础恢复$") or name:match("施法恢复$")
                index = index + (isTwoCell and 2 or 1)
            end
        end
    end
    return index
end

-- auras 支持：
--   旧：{ { spellId=... }, ... }  → 视为 player / HELPFUL
--   玩家：player = { helpful = {...}, harmful = { [槽号] = {...} } }，兼容旧的 player 增益列表。
--   目标和焦点分别配置 harmful/helpful，首领只配置 harmful。
local function LoadAuraBlocks(auras, blocks, index)
    if type(auras) ~= "table" then return index end
    local function AppendAuraList(list, unit, filter)
        if type(list) ~= "table" then return end
        for _, aura in ipairs(list) do
            if type(aura) == "table" and (aura.spellId or aura.spellIds) then
                local auraFilter = filter
                if aura.isPlayer == true then
                    auraFilter = auraFilter .. "|PLAYER"
                end
                local hasApplications = aura.maxApps == true
                blocks.auras[index] = {
                    name = aura.name,
                    spellId = aura.spellId,
                    spellIds = aura.spellIds,
                    maxApps = hasApplications and aura.maxApps or nil,
                    highPrecision = aura.highPrecision == true,
                    unit = unit,
                    filter = auraFilter,
                }
                index = index + (hasApplications and 2 or 1)
            else
                print("LoadPlayerBlocks: aura 缺少 spellId/spellIds，已跳过")
            end
        end
    end

    local nested = auras.player or auras.target or auras.focus
    if not nested then
        for bossIndex = 1, 5 do
            if auras["boss" .. bossIndex] then
                nested = true
                break
            end
        end
    end
    if nested then
        local player = auras.player
        if type(player) == "table" then
            if type(player.helpful) == "table" or type(player.harmful) == "table" then
                AppendAuraList(player.helpful, "player", "HELPFUL")
                if type(player.harmful) == "table" then
                    for rank = 1, 3 do
                        local entry = player.harmful[rank]
                        if type(entry) == "table" then
                            local slot = { isPlayer = entry.isPlayer == true }
                            if entry.remainingDuration == true then
                                slot.remainingDuration = index
                                index = index + 1
                            end
                            if entry.totalDurationTime == true then
                                slot.totalDurationTime = index
                                index = index + 1
                            end
                            if slot.remainingDuration or slot.totalDurationTime then
                                slot.icon = index
                                index = index + 2
                            end
                            blocks.playerDebuffs[rank] = slot
                        end
                    end
                end
            else
                AppendAuraList(player, "player", "HELPFUL")
            end
        end
        if type(auras.target) == "table" then
            AppendAuraList(auras.target.harmful, "target", "HARMFUL")
            AppendAuraList(auras.target.helpful, "target", "HELPFUL")
        end
        if type(auras.focus) == "table" then
            AppendAuraList(auras.focus.harmful, "focus", "HARMFUL")
            AppendAuraList(auras.focus.helpful, "focus", "HELPFUL")
        end
        for bossIndex = 1, 5 do
            local unit = "boss" .. bossIndex
            local boss = auras[unit]
            if type(boss) == "table" then
                AppendAuraList(boss.harmful, unit, "HARMFUL")
            end
        end
    else
        AppendAuraList(auras, "player", "HELPFUL")
    end
    return index
end

local function LoadSpellBlocks(spells, blocks, index)
    if type(spells) ~= "table" then return index end
    local countSpellIds = {}
    for _, spell in ipairs(spells) do
        if type(spell) ~= "table" or not spell.spellId then
            print("LoadPlayerBlocks: spell 缺少 spellId，已跳过")
        else
            local spellId = spell.spellId
            -- 同一技能的普通冷却和充能冷却共用精度。
            if not blocks.spells[spellId] then
                blocks.spells[spellId] = {}
            end
            blocks.spells[spellId].highPrecision = spell.highPrecision == true
            blocks.spells[spellId].useSpellName = spell.useSpellName == true
            blocks.spells[spellId].name = spell.name
            if spell.charge then
                blocks.spells[spellId].index = index
                blocks.spells[spellId].charge = index + 1
                index = index + 2
            else
                blocks.spells[spellId].index = index
                index = index + 1
            end
            if spell.forcedKnown then
                blocks.spells[spellId].forcedKnown = spell.forcedKnown
            end
            if spell.inSpellBook then
                blocks.spells[spellId].inSpellBook = spell.inSpellBook
            end
            local countType
            if spell.charge == true then
                countType = "charge"
            elseif spell.castCount == true then
                countType = "castCount"
            end
            if countType and not countSpellIds[spellId] then
                countSpellIds[spellId] = true
                blocks.spells[spellId].count = index
                tinsert(blocks.counts, { valueType = countType, spellId = spellId, index = index, name = spell.name, useSpellName = spell.useSpellName == true })
                index = index + 1
            end
            if spell.showDuration then
                blocks.spells[spellId].duration = index
                index = index + 1
            end
        end
    end
    return index
end

-- 天赋按配置顺序占用像素，与 Shigure 转换器保持一致。
local function LoadTalentBlocks(talents, blocks, index)
    if type(talents) ~= "table" then return index end
    for _, talent in ipairs(talents) do
        if type(talent) == "table" and type(talent.spellId) == "number" and talent.spellId > 0
            and talent.spellId % 1 == 0 then
            blocks.talents[#blocks.talents + 1] = { spellId = talent.spellId, index = index }
            index = index + 1
        else
            print("LoadPlayerBlocks: talent 缺少有效 spellId，已跳过")
        end
    end
    return index
end

-- 替换技与 Shigure 转换器一致，按原始 ID 升序，每行占一个像素。
local function LoadOverrideBlocks(override, blocks, index)
    if type(override) ~= "table" then return index end
    local originalIDs = {}
    for originalID, info in pairs(override) do
        if type(originalID) == "number" and originalID > 0 and originalID % 1 == 0
            and type(info) == "table" and type(info.overrideSpellID) == "table" then
            originalIDs[#originalIDs + 1] = originalID
        end
    end
    table.sort(originalIDs)
    for _, originalID in ipairs(originalIDs) do
        local info = override[originalID]
        blocks.overrides[originalID] = { index = index, targets = info.overrideSpellID }
        index = index + 1
    end
    return index
end

-- 数字 ID 升序，名称按 UTF-8 字节顺序，必须与配置转换器一致。
local function LoadCurrentSpellBlocks(current, blocks, index)
    if type(current) ~= "table" then return index end
    local ids, names = {}, {}
    for identifier, enabled in pairs(current) do
        if enabled == true then
            if type(identifier) == "number" and identifier > 0 and identifier <= 9007199254740991 and identifier % 1 == 0 then
                ids[#ids + 1] = identifier
            elseif type(identifier) == "string" and identifier ~= "" and not identifier:match("^%d+$") then
                names[#names + 1] = identifier
            end
        end
    end
    table.sort(ids)
    table.sort(names, function(a, b)
        for i = 1, mathMin(#a, #b) do
            local x, y = a:byte(i), b:byte(i)
            if x ~= y then return x < y end
        end
        return #a < #b
    end)
    for _, list in ipairs({ ids, names }) do
        for _, identifier in ipairs(list) do
            blocks.current[#blocks.current + 1] = { identifier = identifier, index = index }
            index = index + 1
        end
    end
    return index
end

-- 技能可用：数字 ID 升序，名称按 UTF-8 字节顺序，必须与配置转换器一致。
local function LoadUsableSpellBlocks(usable, blocks, index)
    if type(usable) ~= "table" then return index end
    local ids, names, flags = {}, {}, {}
    for identifier, cfg in pairs(usable) do
        local enabled = cfg == true or type(cfg) == "table"
        if enabled then
            local insufficientPower = type(cfg) == "table" and cfg.insufficientPower == true or false
            if type(identifier) == "number" and identifier > 0 and identifier <= 9007199254740991 and identifier % 1 == 0 then
                ids[#ids + 1] = identifier
                flags[identifier] = insufficientPower
            elseif type(identifier) == "string" and identifier ~= "" and not identifier:match("^%d+$") then
                names[#names + 1] = identifier
                flags[identifier] = insufficientPower
            end
        end
    end
    table.sort(ids)
    table.sort(names, function(a, b)
        local len = mathMin(#a, #b)
        for i = 1, len do
            local ab, bb = a:byte(i), b:byte(i)
            if ab ~= bb then return ab < bb end
        end
        return #a < #b
    end)
    for _, list in ipairs({ ids, names }) do
        for _, identifier in ipairs(list) do
            blocks.usable[#blocks.usable + 1] = {
                identifier = identifier,
                insufficientPower = flags[identifier] == true,
                index = index,
            }
            index = index + 1
        end
    end
    return index
end

-- 时间轴位于替换技之后；关闭时不占像素（仅正式服）。
local function LoadEncounterTimelineBlock(self, timeline, blocks, index)
    if self.isRetail and timeline == true and self.EncounterTimelinePixelCount then
        blocks.encounterTimeline = index
        index = index + self.EncounterTimelinePixelCount
    end
    return index
end

local function LoadItemBlocks(items, blocks, index)
    if type(items) ~= "table" then return index end
    local itemIDs = {}
    for itemID, info in pairs(items) do
        if type(itemID) == "number" and itemID > 0 and itemID % 1 == 0
            and type(info) == "table" and type(info.name) == "string" and info.name ~= "" then
            itemIDs[#itemIDs + 1] = itemID
        else
            print("LoadPlayerBlocks: item 缺少有效 itemId/name，已跳过")
        end
    end
    table.sort(itemIDs)
    local seenNames = {}
    for _, itemID in ipairs(itemIDs) do
        local info = items[itemID]
        if seenNames[info.name] then
            print("LoadPlayerBlocks: item 名称“" .. info.name .. "”重复，已跳过")
        elseif blocks.state[info.name] then
            print("LoadPlayerBlocks: item 名称“" .. info.name .. "”与状态字段重复，已跳过")
        else
            seenNames[info.name] = true
            blocks.state[info.name] = index
            blocks.items[itemID] = {
                index = index,
                name = info.name,
                isEquipped = info.isEquipped == true,
                highPrecision = info.highPrecision == true,
            }
            index = index + 1
        end
    end
    return index
end

local function LoadEquippedItemBlocks(equippedItems, blocks, index)
    if type(equippedItems) ~= "table" then return index end
    for slot = 1, 19 do
        local info = equippedItems[slot]
        if type(info) == "table" then
            local entry = {}
            local hasAny = false
            if info.itemId == true then
                entry.itemId = index
                index = index + 2
                hasAny = true
            end
            if info.cooldown == true then
                entry.cooldown = index
                index = index + 1
                hasAny = true
            end
            if info.itemType == true then
                entry.itemType = index
                index = index + 1
                hasAny = true
            end
            if info.itemSubType == true then
                entry.itemSubType = index
                index = index + 1
                hasAny = true
            end
            if info.setID == true then
                entry.setID = index
                index = index + 2
                hasAny = true
            end
            if (slot == 16 or slot == 17) and info.enchantInfo == true then
                entry.enchantInfo = index
                index = index + 2
                hasAny = true
            end
            if hasAny then
                blocks.equippedItems[slot] = entry
            end
        end
    end
    return index
end

local function LoadTotemBlocks(totems, blocks, index)
    if type(totems) ~= "table" then return index end
    for slot = 1, 6 do
        local info = totems[slot]
        if type(info) == "table" then
            local entry = {}
            local hasAny = false
            if info.haveTotem == true then
                entry.haveTotem = index
                index = index + 1
                hasAny = true
            end
            if info.spellID == true then
                entry.spellID = index
                index = index + 2
                hasAny = true
            end
            if info.duration == true then
                entry.duration = index
                index = index + 1
                hasAny = true
            end
            if hasAny then
                blocks.totems[slot] = entry
            end
        end
    end
    return index
end

local PLAYER_STAT_ORDER = {
    "stamina", "strength", "agility", "intellect",
    "spirit", "attackPower", "spellDamage", "spellHealing",
    "crit", "mastery", "haste", "versatility",
    "defense", "dodge", "armor",
    "weaponDamageMin", "weaponDamageMax", "attackSpeed",
}

local RETAIL_ONLY_STATS = { mastery = true, versatility = true }
local FOREVER_ONLY_STATS = {
    spirit = true, attackPower = true, spellDamage = true, spellHealing = true,
    defense = true, dodge = true, armor = true,
    weaponDamageMin = true, weaponDamageMax = true, attackSpeed = true,
}

local function LoadStatBlocks(self, stats, blocks, index)
    if type(stats) ~= "table" then return index end
    local isForever = self.isForever == true
    for _, key in ipairs(PLAYER_STAT_ORDER) do
        local allowed = (not isForever and not FOREVER_ONLY_STATS[key])
            or (isForever and not RETAIL_ONLY_STATS[key])
        if allowed and stats[key] == true then
            blocks.stats[key] = index
            index = index + 2
        end
    end
    return index
end

-- 天赋树像素块位于已装备物品之后（正式服与无限服均支持）。
local function LoadTraitBlocks(self, traits, blocks, index)
    if not self.CollectTraitsData then return index end
    if type(traits) ~= "table" or not (traits.spent == true or traits.ranks == true) then
        return index
    end
    local _, entries = self:CollectTraitsData()
    local count = mathMin(#entries, 255)
    local hasSpent = traits.spent == true
    local hasRanks = traits.ranks == true
    local isRetail = self.isRetail == true
    local spentCount = isRetail and 2 or 3
    local spentPixels = hasSpent and spentCount or 0
    local classCountPixels = (isRetail and hasRanks) and 1 or 0
    local needed = 1 + spentPixels + classCountPixels + (hasRanks and count * 3 or 0)
    local maxPixels = self.MainPixelMaxCount or self.MainPixelCount
    if index + needed - 1 > maxPixels then
        print("LoadPlayerBlocks: traits 像素超出主像素行 " .. maxPixels .. " 格上限，已停用 traits")
    else
        blocks.traits = {
            countIndex = index,
            count = count,
            hasSpent = hasSpent,
            spentCount = spentCount,
            hasRanks = hasRanks,
            spentStart = hasSpent and (index + 1) or nil,
            classCountIndex = (isRetail and hasRanks) and (index + 1 + spentPixels) or nil,
            ranksStart = hasRanks and (index + 1 + spentPixels + classCountPixels) or nil,
        }
        index = index + needed
    end
    return index
end

local function LoadGroupBlocks(self, group, blocks)
    if type(group) ~= "table" then return end
    if group.groupSwitch == false then return end
    blocks.groups = {
        start = 0,
        num = 0,
        aura = {},
        debuffs = {},
    }
    local groups = blocks.groups
    local stateFields = {}
    if type(group.state) == "table" then
        if #group.state > 0 then
            stateFields = group.state
        else
            for _, field in ipairs(LEGACY_GROUP_STATE_ORDER) do
                if group.state[field] == true then
                    stateFields[#stateFields + 1] = field
                end
            end
        end
    else
        for _, field in ipairs(LEGACY_GROUP_STATE_ORDER) do
            local configured = tonumber(group[field])
            if configured and configured >= 0 then stateFields[#stateFields + 1] = field end
        end
    end
    local function AddGroupStateField(field)
        -- 旧驱散在原位置展开；与 C# 的布局迁移保持一致。
        if field == "dispel" then
            for _, dispelField in ipairs(GROUP_DISPEL_FIELDS) do AddGroupStateField(dispelField) end
        elseif GROUP_HEALTH_ROW_FIELDS[field] then
            groups[field] = true
        elseif type(field) == "string" and GROUP_SUPPORTED_FIELDS[field] and not groups[field] then
            groups.num = groups.num + 1
            groups[field] = groups.num
        end
    end
    for _, field in ipairs(stateFields) do AddGroupStateField(field) end
    -- 队伍启用时 4 项生命字段（独立行）与职责、可协助（队伍行）始终启用；与 config 转换器保持一致。
    groups.health = true
    groups.healthMax = true
    groups.incomingHeals = true
    groups.healAbsorbs = true
    if not groups.role then
        groups.num = groups.num + 1
        groups.role = groups.num
    end
    if not groups.assistable then
        groups.num = groups.num + 1
        groups.assistable = groups.num
    end
    -- 兼容旧的 [4]/[5] 光环键；按配置顺序压紧，不依赖键值作为像素偏移。
    local auraKeys = {}
    for key, aura in pairs(group.aura or {}) do
        if type(key) == "number" and type(aura) == "table" then
            auraKeys[#auraKeys + 1] = key
        end
    end
    table.sort(auraKeys)
    for _, key in ipairs(auraKeys) do
        local aura = group.aura[key]
        local hasSpell = type(aura.spellId) == "number" and aura.spellId > 0
        if type(aura.spellIds) == "table" then
            for _, spellId in ipairs(aura.spellIds) do
                if type(spellId) == "number" and spellId > 0 then hasSpell = true end
            end
        end
        if hasSpell then
            groups.num = groups.num + 1
            groups.aura[groups.num] = aura
            if aura.maxApps == true then
                groups.num = groups.num + 1
            end
        end
    end
    if type(group.debuffs) == "table" then
        for rank = 1, 3 do
            local entry = group.debuffs[rank]
            if type(entry) == "table" then
                local slot = { isPlayer = entry.isPlayer == true }
                if entry.remainingDuration == true then
                    groups.num = groups.num + 1
                    slot.remainingDuration = groups.num
                end
                if entry.totalDurationTime == true then
                    groups.num = groups.num + 1
                    slot.totalDurationTime = groups.num
                end
                if entry.icon == true then
                    groups.num = groups.num + 1
                    slot.icon = groups.num
                    groups.num = groups.num + 1
                end
                if slot.remainingDuration or slot.totalDurationTime or slot.icon then
                    groups.debuffs[rank] = slot
                end
            end
        end
    else
        local seenLegacy = {}
        for _, field in ipairs(stateFields) do
            local rank = LEGACY_GROUP_DEBUFFS[field]
            if rank then seenLegacy[rank] = true end
        end
        for rank = 1, 3 do
            if seenLegacy[rank] then
                groups.num = groups.num + 1
                groups.debuffs[rank] = { totalDurationTime = groups.num, isPlayer = true }
            end
        end
    end
    -- 队伍独立占用队伍合并行（Row 2），索引偏移从 1 开始，预留 40 人槽位。
    if groups.num > 0 then
        local groupRequired = 40 * groups.num
        if groupRequired > (self.MainPixelMaxCount or self.MainPixelCount) then
            print("LoadPlayerBlocks: 队伍像素超出单像素行上限，已停用队伍")
            blocks.groups = nil
        end
    else
        blocks.groups = nil
    end
end

local function LoadNameplateBlocks(self, nameplates, specIndex, blocks)
    nameplates = type(nameplates) == "table" and nameplates or {}
    -- 姓名板强制开启并独立占用第二行（Row 1）：先 7 格单位映射，再每槽生命值/距离/战斗及可选字段。
    local mappingCount = self.NameplateMappingFieldCount or 7
    blocks.nameplates = {
        start = 1,
        healthPercent = 1,
        range = 2,
        combat = 3,
        num = 3,
        auras = {},
    }
    blocks.nameplates.auraStart = blocks.nameplates.num + 1
    if type(nameplates.auras) == "table" then
        for _, aura in ipairs(nameplates.auras) do
            local hasSpell = type(aura) == "table" and type(aura.spellId) == "number" and aura.spellId > 0
            if type(aura) == "table" and type(aura.spellIds) == "table" then
                for _, spellId in ipairs(aura.spellIds) do
                    if type(spellId) == "number" and spellId > 0 then hasSpell = true end
                end
            end
            if hasSpell then
                local valueOffset = blocks.nameplates.num + 1
                blocks.nameplates.num = valueOffset
                local maxApps = aura.maxApps == true and true or nil
                tinsert(blocks.nameplates.auras, {
                    name = aura.name,
                    spellId = aura.spellId,
                    spellIds = aura.spellIds,
                    isPlayer = aura.isPlayer == true,
                    maxApps = maxApps,
                    highPrecision = aura.highPrecision == true,
                    valueOffset = valueOffset,
                })
                if maxApps then blocks.nameplates.num = blocks.nameplates.num + 1 end
            end
        end
    end
    -- 类型编码独立于 703 的剩余时间，放在所有光环/层数之后（仅正式服奇袭盗贼）。
    if self.isRetail and UnitClassBase("player") == "ROGUE" and specIndex == 1 and nameplates.improvedGarrote ~= false then
        blocks.nameplates.num = blocks.nameplates.num + 1
        blocks.nameplates.improvedGarroteOffset = blocks.nameplates.num
    end
    if nameplates.threat == true then
        blocks.nameplates.num = blocks.nameplates.num + 1
        blocks.nameplates.threatOffset = blocks.nameplates.num
    end
    if nameplates.castSpell == true then
        blocks.nameplates.num = blocks.nameplates.num + 1
        blocks.nameplates.castSpellOffset = blocks.nameplates.num
        blocks.nameplates.num = blocks.nameplates.num + 1
    end
    if nameplates.castCountdown == true then
        blocks.nameplates.num = blocks.nameplates.num + 1
        blocks.nameplates.castCountdownOffset = blocks.nameplates.num
    end
    if nameplates.target == true then
        blocks.nameplates.num = blocks.nameplates.num + 1
        blocks.nameplates.targetOffset = blocks.nameplates.num
    end
    local maxPixels = self.MainPixelMaxCount or self.MainPixelCount
    local nameplateRequired = mappingCount + self.NameplateSlotCount * blocks.nameplates.num
    if nameplateRequired > maxPixels then
        print("LoadPlayerBlocks: 姓名板像素超出独立行 " .. maxPixels .. " 格上限，已停用姓名板")
        blocks.nameplates = nil
    end
end

local function ApplyLoadedBlocks(self, blocks, index)
    -- 先按各行实际占用选定容量档位（可能改变各行格宽），再重建光环容器，避免容器按旧格宽定位。
    if self.isForever then
        self:ClearNpcIdPixel()
    end
    if self.ApplyMainPixelCapacity then
        self:ApplyMainPixelCapacity(index - 1)
    end
    if self.ApplyNameplatePixelCapacity then
        local mappingCount = self.NameplateMappingFieldCount or 7
        local nameplateRequired = blocks.nameplates
            and (mappingCount + self.NameplateSlotCount * blocks.nameplates.num) or 0
        self:ApplyNameplatePixelCapacity(nameplateRequired)
    end
    if self.ApplyGroupPixelCapacity then
        self:ApplyGroupPixelCapacity(blocks.groups and (40 * blocks.groups.num) or 0)
    end

    self.blocks = blocks
    self:RebuildPixelUpdateNeeds()
    self:RefreshTalents()
    if self.isRetail and self.RefreshEncounterTimelinePixels then
        self:RefreshEncounterTimelinePixels()
    end
    if self.RefreshTraits then
        self:RefreshTraits(false)
    end
    self:RefreshOverrideSpells()
    self:RefreshCurrentSpells()
    self:RefreshUsableSpells()
    self:RefreshEquippedItems()
    self:UpdateEquippedItemCooldowns()
    self:UpdateEquippedItemEnchants()
    if self.RefreshTotems then
        self:RefreshTotems()
    end
    if self.RefreshPlayerStats then
        self:RefreshPlayerStats()
    end
    if self.isForever then
        self:UpdateStateBlock("目标", "NPCID")
    end
    -- 容量和索引确定后重建；字段关闭时释放旧像素。
    self:ClearCreatureTypePixel()
    for category, unit in pairs(CREATURE_TYPE_UNIT_CATEGORIES) do
        local key = category .. "生物类型"
        if blocks.state[key] then
            self:CreateCreatureTypePixel(key, unit, blocks.state[key])
        end
    end
    self:ClearPlayerLevelPixel()
    if blocks.state["等级"] then
        self:CreatePlayerLevelPixel(blocks.state["等级"])
    end
    if self.ReleaseUnitAuraContainers then
        self:ReleaseUnitAuraContainers()
    end
    if self.ReleaseGroupAuraContainers then
        self:ReleaseGroupAuraContainers()
    end
    if self.RefreshGroupHealthBarVisibility then
        self:RefreshGroupHealthBarVisibility()
    end
    if self.LoadNameplatePixels then
        self:LoadNameplatePixels(blocks.nameplates)
        self:RefreshNameplatePixels()
    end
    -- 在旧姓名板区域恢复后再清空新光环格，防止重载时旧区域覆盖新布局。
    for auraIndex in pairs(blocks.auras) do self:ClearNameplateTexture(auraIndex) end
    for _, slot in pairs(blocks.playerDebuffs) do
        if slot.remainingDuration then self:ClearNameplateTexture(slot.remainingDuration) end
        if slot.totalDurationTime then self:ClearNameplateTexture(slot.totalDurationTime) end
        if slot.icon then
            self:ClearNameplateTexture(slot.icon)
            self:ClearNameplateTexture(slot.icon + 1)
        end
    end
    if blocks.groups then
        for slot = 1, 40 do
            for offset in pairs(blocks.groups.aura) do
                self:ClearGroupTexture(blocks.groups.start + (slot - 1) * blocks.groups.num + offset)
            end
            for _, debuff in pairs(blocks.groups.debuffs or {}) do
                if debuff.remainingDuration then self:ClearGroupTexture(blocks.groups.start + (slot - 1) * blocks.groups.num + debuff.remainingDuration) end
                if debuff.totalDurationTime then self:ClearGroupTexture(blocks.groups.start + (slot - 1) * blocks.groups.num + debuff.totalDurationTime) end
                if debuff.icon then
                    local iconIndex = blocks.groups.start + (slot - 1) * blocks.groups.num + debuff.icon
                    self:ClearGroupTexture(iconIndex)
                    self:ClearGroupTexture(iconIndex + 1)
                end
            end
        end
    end
end

-- 载入玩家 blocks 配置
function Yonaguni:LoadPlayerBlocks(specIndex)
    self:ResetUnitCache()
    self:ResetPixelWriteCache()
    if not specIndex or not self.ClassBlocks then
        return
    end
    local t = self.ClassBlocks[specIndex]
    if not t then return end
    local blocks = {
        state = {},
        items = {},
        equippedItems = {},
        totems = {},
        stats = {},
        auras = {},
        playerDebuffs = {},
        spells = {},
        talents = {},
        traits = nil,
        overrides = {},
        current = {},
        usable = {},
        counts = {},
        nameplates = nil,
    }

    local index = 1
    index = LoadStateBlocks(self, t.states, blocks, index)
    index = LoadAuraBlocks(t.auras, blocks, index)
    index = LoadSpellBlocks(t.spells, blocks, index)
    index = LoadTalentBlocks(t.talents, blocks, index)
    index = LoadOverrideBlocks(t.override, blocks, index)
    index = LoadCurrentSpellBlocks(t.current, blocks, index)
    index = LoadUsableSpellBlocks(t.usable, blocks, index)
    if self.isRetail then
        index = LoadEncounterTimelineBlock(self, t.timeline, blocks, index)
    end
    index = LoadItemBlocks(t.items, blocks, index)
    index = LoadEquippedItemBlocks(t.equippedItems, blocks, index)
    index = LoadTotemBlocks(t.totems, blocks, index)
    index = LoadStatBlocks(self, t.stats, blocks, index)
    index = LoadTraitBlocks(self, t.traits, blocks, index)
    LoadNameplateBlocks(self, t.nameplates, specIndex, blocks)
    LoadGroupBlocks(self, t.group, blocks)
    ApplyLoadedBlocks(self, blocks, index)
end

-- 载入玩家宏（按当前职业选取；宏本身不再按专精分组）
function Yonaguni:LoadPlayerMacros()
    local classFile = UnitClassBase("player")
    local m = self.ClassMacros and self.ClassMacros[classFile]
    if not m then
        return
    end
    local dynamicSpells = m.dynamicSpells
    self.MacrosList = {
        dynamicSpells = dynamicSpells,
        staticSpells = m.staticSpells,
        specialSpells = m.specialSpells,
    }
    self:CreateMacro(dynamicSpells, m.staticSpells, m.specialSpells)
end
