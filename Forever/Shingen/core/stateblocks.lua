local addon, ns = ...

local EvaluateColorFromBoolean = C_CurveUtil.EvaluateColorFromBoolean

local state = Shingen.state
local target = Shingen.target
local focus = Shingen.focus
local mouseover = Shingen.mouseover
local pet = Shingen.pet
local boss = Shingen.boss

-- 先检查秘密标记，避免对秘密生命值执行 or 判断；普通空值仍回退为 0。
local function GetHealthChannel(cache)
    local value = cache.healthPercent
    if issecretvalue(value) then
        return value
    end
    return value or 0
end

local function GetUnitPowerChannel(unit)
    if not Shingen:ReadUnitValue(unit, "exists", UnitExists, unit) then return 0 end
    local powerPercent = Shingen:ReadUnitValue(unit, "powerColor", UnitPowerPercent, unit, nil, nil, Shingen.curve100)
    ---@diagnostic disable-next-line: param-type-mismatch
    local _, _, b = powerPercent:GetRGB()
    return b
end

local ColorValue0 = CreateColor(0, 0, 0, 1)
local ColorValue1 = CreateColor(0, 0, 1 / 255, 1)

-- 布尔结果直接交给原生颜色求值，蓝通道用 1/0 编码。
local function GetBooleanPixel(value, inverted)
    local color = EvaluateColorFromBoolean(value,
        inverted and ColorValue0 or ColorValue1, inverted and ColorValue1 or ColorValue0)
    local _, _, b = color:GetRGB()
    return b
end

Shingen.powerNameMap = {
    ["MANA"] = "法力值",
    ["RAGE"] = "怒气值",
    ["FOCUS"] = "集中值",
    ["ENERGY"] = "能量值",
    ["RUNES"] = "符文",
    ["RUNIC_POWER"] = "符文能量",
    ["LUNAR_POWER"] = "星界能量",
    ["MAELSTROM"] = "漩涡值",
    ["INSANITY"] = "狂乱值",
    ["ARCANE_CHARGES"] = "奥术充能",
    ["FURY"] = "恶魔之怒",
    ["PAIN"] = "痛苦值",
    ["COMBO_POINTS"] = "连击点",
    ["HOLY_POWER"] = "神圣能量",
    ["ESSENCE"] = "精华能量",
    ["SOUL_SHARDS"] = "灵魂碎片",
    ["CHI"] = "真气",
}

--- mode: "cast" | "castElapsed" | "channel"
function Shingen:GetUnitCastPixel(unit, mode)
    local castCurve = self.castCurve
    if mode == "channel" then
        local channel = Shingen:ReadUnitValue(unit, "channelDuration", UnitChannelDuration, unit)
        if not channel then return 0 end
        local _, _, _, _, _, _, _, _, _, _, castBarID = Shingen:ReadUnitCastInfo(unit, true)
        if not castBarID then return nil end
        local channelDurationColor = channel:EvaluateRemainingDuration(castCurve)
        ---@diagnostic disable-next-line: param-type-mismatch
        local _, _, b = channelDurationColor:GetRGB()
        return b
    end

    local cast = Shingen:ReadUnitValue(unit, "castingDuration", UnitCastingDuration, unit)
    if not cast then return 0 end
    local castingDurationColor
    if mode == "castElapsed" then
        castingDurationColor = cast:EvaluateElapsedDuration(castCurve)
    else
        castingDurationColor = cast:EvaluateRemainingDuration(castCurve)
    end
    ---@diagnostic disable-next-line: param-type-mismatch
    local _, _, b = castingDurationColor:GetRGB()
    return b
end

-- 姓名板倒计时同时支持普通施法和引导，秘密颜色通道原样交给像素。
function Shingen:GetUnitCastCountdownPixel(unit)
    local duration = Shingen:ReadUnitValue(unit, "castingDuration", UnitCastingDuration, unit) or Shingen:ReadUnitValue(unit, "channelDuration", UnitChannelDuration, unit)
    if not duration then return 0 end
    local color = duration:EvaluateRemainingDuration(self.castCurve)
    ---@diagnostic disable-next-line: param-type-mismatch
    local _, _, value = color:GetRGB()
    return value
end

--- mode: "cast" | "channel"
function Shingen:GetUnitInterruptiblePixel(unit, mode)
    if mode == "channel" then
        local channel = Shingen:ReadUnitValue(unit, "channelDuration", UnitChannelDuration, unit)
        if not channel then return 0 end
        local _, _, _, _, _, _, notInterruptible, _, _, _, castBarID = Shingen:ReadUnitCastInfo(unit, true)
        if not castBarID then return nil end
        ---@diagnostic disable-next-line: param-type-mismatch
        local interruptibleColor = EvaluateColorFromBoolean(notInterruptible, ColorValue0, ColorValue1)
        local _, _, interruptible = interruptibleColor:GetRGB()
        return interruptible
    end

    if not Shingen:ReadUnitValue(unit, "castingDuration", UnitCastingDuration, unit) then return 0 end
    local _, _, _, _, _, _, _, notInterruptible = Shingen:ReadUnitCastInfo(unit, false)
    ---@diagnostic disable-next-line: param-type-mismatch
    local interruptibleColor = EvaluateColorFromBoolean(notInterruptible, ColorValue0, ColorValue1)
    local _, _, interruptible = interruptibleColor:GetRGB()
    return interruptible
end

-- blocks.state 键：下列分类用名称本身；单位分类用 分类..名称
local bareKeyCategories = {
    ["状态"] = true,
    ["特殊"] = true,
    ["能量"] = true,
    ["区域"] = true,
    ["配置开关"] = true,
}

local function GetRunePixel()
    if state.runeCount ~= nil then return state.runeCount end
    return (state.power and state.power["RUNES"]) or 0
end

local function GetConfigPixel(self, key)
    local c = self.db and self.db.char
    return c and ((c[key] or 0) / 255) or 0
end

local function GetSpellCooldownPixel(spellID, curve)
    local cooldown = C_Spell.GetSpellCooldownDuration(spellID)
    if not cooldown then return 0 end
    local color = cooldown:EvaluateRemainingDuration(curve)
    ---@diagnostic disable-next-line: param-type-mismatch
    local _, _, b = color:GetRGB()
    return b
end

-- 直接由时长对象按曲线编码，秘密通道原样传给纹理，不做 Lua 数值运算。
local function GetSpellCooldownTotalPixel(spellID, curve)
    if not C_Spell or not C_Spell.GetSpellCooldownDuration then return 0 end
    local cooldown = C_Spell.GetSpellCooldownDuration(spellID)
    if not cooldown or not cooldown.EvaluateTotalDuration then return 0 end
    local color = cooldown:EvaluateTotalDuration(curve)
    local _, _, b = color:GetRGB()
    return b
end

-- stateBlockGetters[分类][名称]
local stateBlockGetters = {
    ["区域"] = {
        ["大秘境层数"] = function() return state.mythicPlusLevel or 0 end,
        ["大秘境时间(分)"] = function() return state.mythicPlusMinutes or 0 end,
        ["大秘境时间(秒)"] = function() return state.mythicPlusSeconds or 0 end,
        ["首领战时间(分)"] = function() return state.encounterMinutes or 0 end,
        ["首领战时间(秒)"] = function() return state.encounterSeconds or 0 end,
        ["首领战难度"] = function() return (state.encounterDifficultyID or 0) / 255 end,
        ["副本难度"] = function() return (state.instanceDifficultyID or 0) / 255 end,
        ["地下城"] = function() return (state.dungeonIndex or 0) / 255 end,
        ["团队副本"] = function() return (state.raidIndex or 0) / 255 end,
    },
    ["状态"] = {
        ["职业"] = function(self) return self.state.classId / 255 end,
        ["专精"] = function(self) return self.state.specIndex / 255 end,
        ["有效性"] = function() return state.valid or 0 end,
        ["战斗时间"] = function() return state.combatTime or 0 end,
        ["移动"] = function() return state.moving or 0 end,
        ["生命值"] = function() return GetHealthChannel(state) end,
        ["一键辅助"] = function() return state.assistantSpell or 0 end,
        ["插入法术"] = function() return state.insertSpell or 0 end,
        ["插入物品"] = function() return state.insertItem or 0 end,
        ["队伍类型"] = function() return state.groupType or 0 end,
        ["队伍人数"] = function() return state.groupCount or 0 end,
        ["施法目标"] = function() return state.castTargetIndex or 0 end,
        ["施法技能"] = function() return state.castingSpell or 0 end,
        ["技能等级"] = function() return state.castingSpellRank or 0 end,
        ["上个技能"] = function() return state.PreviousSkill or 0 end,
        ["公共冷却"] = function(self) return GetSpellCooldownPixel(61304, self.curveMs) end,
        ["公共冷却max"] = function(self) return GetSpellCooldownTotalPixel(61304, self.curveMs) end,
        ["自动射击"] = function() return GetBooleanPixel(C_Spell.IsAutoRepeatSpell(5019)) end,
        ["自动攻击"] = function() return GetBooleanPixel(C_Spell.IsCurrentSpell(6603)) end,
        ["主手攻击剩余时间"] = function(self) return self:GetSwingRemainingPixel(0) end,
        ["副手攻击剩余时间"] = function(self) return self:GetSwingRemainingPixel(1) end,
        ["自动射击剩余时间"] = function(self) return self:GetSwingRemainingPixel(2) end,

        -- 配置开关
        ["爆发开关"] = function(self) return GetConfigPixel(self, "cooldowns") end,
        ["次要爆发"] = function(self) return GetConfigPixel(self, "minorCooldowns") end,
        ["自定义模式"] = function(self) return GetConfigPixel(self, "customMode") end,
        ["爆发药水开关"] = function(self) return GetConfigPixel(self, "potion") end,
        ["延迟"] = function(self) return GetConfigPixel(self, "delay") end,

        ["施法(正计时)"] = function(self) return self:GetUnitCastPixel("player", "castElapsed") end,
        ["施法(倒计时)"] = function(self) return self:GetUnitCastPixel("player", "cast") end,
        ["引导"] = function(self)
            if not state.channeling then
                state.channelingDuration = 0
                return 0
            end
            local channel = Shingen:ReadUnitValue("player", "channelDuration", UnitChannelDuration, "player")
            if channel then
                local channelDurationColor = channel:EvaluateRemainingDuration(self.castCurve)
                ---@diagnostic disable-next-line: param-type-mismatch
                local _, _, b = channelDurationColor:GetRGB()
                state.channelingDuration = b
                return b
            end
            state.channelingDuration = 0
            return 0
        end,
        ["蓄力"] = function(self)
            if not state.empowering then
                state.empowerDuration = 0
                return 0
            end
            local empowerDuration = Shingen:ReadUnitValue("player", "empowerDuration", UnitEmpoweredChannelDuration, "player")
            if empowerDuration then
                local empowerDurationColor = empowerDuration:EvaluateRemainingDuration(self.castCurve)
                ---@diagnostic disable-next-line: param-type-mismatch
                local _, _, b = empowerDurationColor:GetRGB()
                state.empowerDuration = b
                return b
            end
            state.empowerDuration = 0
            return 0
        end,
        ["蓄力层数"] = function(self)
            if not state.empowering then
                state.empowerStage = 0
                return 0
            end
            local empowerStages = UnitEmpoweredStageDurations("player")
            if empowerStages then
                for k, v in pairs(empowerStages) do
                    local empower = v:EvaluateRemainingDuration(self.castCurve)
                    ---@diagnostic disable-next-line: param-type-mismatch
                    local _, _, b = empower:GetRGB()
                    state.empowerStage = (k - 1) / 255
                    if b > 0 then
                        break
                    end
                end
                return state.empowerStage or 0
            end
            state.empowerStage = 0
            return 0
        end,
    },
    -- 职业特殊状态
    ["特殊"] = {
        ["雄鹰数量"] = function(self) local count = self:GetEaglePixels(); return count end,
        ["雄鹰时间"] = function(self) local _, time = self:GetEaglePixels(); return time end,
        ["计时器"] = function() return state.timer or 0 end,
        ["循环计时器"] = function() return state.loopTimer or 0 end,
        ["倒数"] = function() return state.playerCountdown or 0 end,
        ["战斗计时(秒)"] = function() return state.combatTimerSec or 0 end,
        ["战斗计时(分)"] = function() return state.combatTimerMin or 0 end,
        ["姿态"] = function() return state.shapeshiftFormID or 0 end,
        ["在背后"] = function() return state.behindTarget == false and 0 or (1 / 255) end,
    },
    ["能量"] = {
        ["符文"] = function() return GetRunePixel() end,
        ["增压层数"] = function() return state.chargedComboPoints or 0 end,
    },
    ["配置开关"] = {
        ["爆发开关"] = function(self) return GetConfigPixel(self, "cooldowns") end,
        ["次要爆发"] = function(self) return GetConfigPixel(self, "minorCooldowns") end,
        ["自定义模式"] = function(self) return GetConfigPixel(self, "customMode") end,
        ["爆发药水开关"] = function(self) return GetConfigPixel(self, "potion") end,
        ["延迟"] = function(self) return GetConfigPixel(self, "delay") end,
    },
    ["目标"] = {
        ["单位"] = function() return target.unit or 0 end,
        ["的目标单位"] = function() return target.targetUnit or 0 end,
        ["可攻击"] = function() return GetBooleanPixel(target.attackable) end,
        ["可协助"] = function() return GetBooleanPixel(target.assistable) end,
        ["存活"] = function() return GetBooleanPixel(target.deadOrGhost, true) end,
        ["驱散类型"] = function() return 0 end,
        ["生命值"] = function() return GetHealthChannel(target) end,
        ["能量值"] = function() return GetUnitPowerChannel("target") end,
        ["距离"] = function()
            if not target.maxRange then return nil end
            return target.maxRange / 255
        end,
        ["施法(倒计时)"] = function(self) return self:GetUnitCastPixel("target", "cast") end,
        ["施法(正计时)"] = function(self) return self:GetUnitCastPixel("target", "castElapsed") end,
        ["施法可打断"] = function(self) return self:GetUnitInterruptiblePixel("target", "cast") end,
        ["引导"] = function(self) return self:GetUnitCastPixel("target", "channel") end,
        ["引导可打断"] = function(self) return self:GetUnitInterruptiblePixel("target", "channel") end,
    },
    ["焦点"] = {
        ["单位"] = function() return focus.unit or 0 end,
        ["可攻击"] = function() return GetBooleanPixel(focus.attackable) end,
        ["可协助"] = function() return GetBooleanPixel(focus.assistable) end,
        ["存活"] = function() return GetBooleanPixel(focus.deadOrGhost, true) end,
        ["驱散类型"] = function() return 0 end,
        ["生命值"] = function() return GetHealthChannel(focus) end,
        ["能量值"] = function() return GetUnitPowerChannel("focus") end,
        ["距离"] = function()
            if not focus.maxRange then return nil end
            return focus.maxRange / 255
        end,
        ["施法(倒计时)"] = function(self) return self:GetUnitCastPixel("focus", "cast") end,
        ["施法(正计时)"] = function(self) return self:GetUnitCastPixel("focus", "castElapsed") end,
        ["施法可打断"] = function(self) return self:GetUnitInterruptiblePixel("focus", "cast") end,
        ["引导"] = function(self) return self:GetUnitCastPixel("focus", "channel") end,
        ["引导可打断"] = function(self) return self:GetUnitInterruptiblePixel("focus", "channel") end,
    },
    ["鼠标"] = {
        ["单位"] = function() return mouseover.unit or 0 end,
        ["可攻击"] = function() return GetBooleanPixel(mouseover.attackable) end,
        ["可协助"] = function() return GetBooleanPixel(mouseover.assistable) end,
        ["存活"] = function() return GetBooleanPixel(mouseover.deadOrGhost, true) end,
        ["驱散类型"] = function() return 0 end,
        ["生命值"] = function() return GetHealthChannel(mouseover) end,
        ["能量值"] = function() return GetUnitPowerChannel("mouseover") end,
        ["距离"] = function()
            if not mouseover.maxRange then return nil end
            return mouseover.maxRange / 255
        end,
        ["施法(倒计时)"] = function(self) return self:GetUnitCastPixel("mouseover", "cast") end,
        ["施法(正计时)"] = function(self) return self:GetUnitCastPixel("mouseover", "castElapsed") end,
        ["施法可打断"] = function(self) return self:GetUnitInterruptiblePixel("mouseover", "cast") end,
        ["引导"] = function(self) return self:GetUnitCastPixel("mouseover", "channel") end,
        ["引导可打断"] = function(self) return self:GetUnitInterruptiblePixel("mouseover", "channel") end,
    },
    ["宠物"] = {
        ["存在"] = function() return pet.exists or 0 end,
        ["生命值"] = function() return GetHealthChannel(pet) end,
        ["能量值"] = function() return GetUnitPowerChannel("pet") end,
        ["施法(倒计时)"] = function(self) return self:GetUnitCastPixel("pet", "cast") end,
        ["施法(正计时)"] = function(self) return self:GetUnitCastPixel("pet", "castElapsed") end,
        ["施法可打断"] = function(self) return self:GetUnitInterruptiblePixel("pet", "cast") end,
        ["引导"] = function(self) return self:GetUnitCastPixel("pet", "channel") end,
        ["引导可打断"] = function(self) return self:GetUnitInterruptiblePixel("pet", "channel") end,
    },
}

for index = 1, 5 do
    local unit = "boss" .. index
    local category = "首领" .. index
    local cache = boss[unit]

    stateBlockGetters[category] = {
        ["可攻击"] = function() return GetBooleanPixel(cache.attackable) end,
        ["可协助"] = function() return GetBooleanPixel(cache.assistable) end,
        ["存活"] = function() return GetBooleanPixel(cache.deadOrGhost, true) end,
        ["驱散类型"] = function() return 0 end,
        ["生命值"] = function() return GetHealthChannel(cache) end,
        ["能量值"] = function() return GetUnitPowerChannel(unit) end,
        ["距离"] = function()
            if not cache.maxRange then return nil end
            return cache.maxRange / 255
        end,
        ["施法(倒计时)"] = function(self) return self:GetUnitCastPixel(unit, "cast") end,
        ["施法(正计时)"] = function(self) return self:GetUnitCastPixel(unit, "castElapsed") end,
        ["施法可打断"] = function(self) return self:GetUnitInterruptiblePixel(unit, "cast") end,
        ["引导"] = function(self) return self:GetUnitCastPixel(unit, "channel") end,
        ["引导可打断"] = function(self) return self:GetUnitInterruptiblePixel(unit, "channel") end,
    }
end

for powerType, powerName in pairs(Shingen.powerNameMap) do
    if powerName ~= "符文" then
        local pt = powerType
        local getter = function()
            if not state.power then return 0 end
            local value = state.power[pt]
            if issecretvalue(value) then return value end
            return value or 0
        end
        if not stateBlockGetters["状态"][powerName] then
            stateBlockGetters["状态"][powerName] = getter
        end
        if not stateBlockGetters["能量"][powerName] then
            stateBlockGetters["能量"][powerName] = getter
        end
    end
end

-- UpdateStateBlock("状态", "职业") / UpdateStateBlock("能量", "符文") / UpdateStateBlock("目标", "生命值")
local rgbSpellUnits = {
    ["目标"] = "target", ["焦点"] = "focus",
    ["首领1"] = "boss1", ["首领2"] = "boss2", ["首领3"] = "boss3",
    ["首领4"] = "boss4", ["首领5"] = "boss5",
}

local rawValueUnits = {
    ["状态"] = "player",
    ["目标"] = "target",
    ["焦点"] = "focus",
    ["鼠标"] = "mouseover",
    ["宠物"] = "pet",
    ["首领1"] = "boss1",
    ["首领2"] = "boss2",
    ["首领3"] = "boss3",
    ["首领4"] = "boss4",
    ["首领5"] = "boss5",
}

local rawHealthFieldApis = {
    ["当前生命值"] = "UnitHealth",
    ["最大生命值"] = "UnitHealthMax",
    ["治疗预估"] = "UnitGetIncomingHeals",
    ["治疗吸收"] = "UnitGetTotalHealAbsorbs",
}

local function WriteRawRgbNumber(self, index, value)
    if not issecretvalue(value) then
        local encoded = 0
        if type(value) == "number" and value == value then
            encoded = math.floor(math.max(0, math.min(0xFFFFFF, value)))
        end
        self:ClearRgbSpellPixel(index)
        self:CreateNumberTexture(index, encoded)
        return
    end
    if not self:RefreshRgbNumberPixel(index, value) then
        self:ClearRgbSpellPixel(index)
        self:CreateNumberTexture(index, 0)
    end
end

function Shingen:UpdateStateBlock(category, name)
    local unit = category == "能量" and "player" or rawValueUnits[category]
    local healthApiName = category ~= "能量" and rawHealthFieldApis[name] or nil
    local isManaRaw = category == "能量" and (name == "当前法力值" or name == "最大法力值")
    if unit and (healthApiName or isManaRaw) then
        local key = (category == "状态" or category == "能量") and name or category .. name
        local index = self.blocks and self.blocks.state and self.blocks.state[key]
        if index then
            local value = 0
            if isManaRaw then
                local manaApi = name == "当前法力值" and UnitPower or UnitPowerMax
                if type(manaApi) == "function" then
                    local ok, raw = pcall(manaApi, unit, 0)
                    if ok then value = raw end
                end
            else
                local api = _G[healthApiName]
                if type(api) == "function" and UnitExists(unit) then
                    local ok, raw = pcall(api, unit)
                    if ok then value = raw end
                end
            end
            WriteRawRgbNumber(self, index, value)
        end
        return
    end
    if category == "特殊" and (name == "主手临时附魔" or name == "副手临时附魔") then
        local index = self.blocks and self.blocks.state and self.blocks.state[name]
        if not index then return end
        local slot = name == "主手临时附魔" and INVSLOT_MAINHAND or INVSLOT_OFFHAND
        local info = C_PaperDollInfo and C_PaperDollInfo.GetTemporaryEnchantmentInfo
            and C_PaperDollInfo.GetTemporaryEnchantmentInfo(slot)
        local milliseconds = info and info.remainingTimeMs
        -- 秘密值不可参与运算；接口不可用或没有附魔时输出 0。
        local seconds = 0
        if not issecretvalue(milliseconds) and type(milliseconds) == "number" then
            seconds = math.ceil(math.max(0, milliseconds) / 1000)
        end
        self:CreateNumberTexture(index, seconds)
        return
    end
    if category == "区域" and (name == "地图" or name == "首领战") then
        local blocks = self.blocks
        local index = blocks and blocks.state and blocks.state[name]
        local value = state[name == "地图" and "mapID" or "encounterID"]
        if index then self:CreateNumberTexture(index, value or 0) end
        return
    end
    if category == "目标" and name == "NPCID" then
        local blocks = self.blocks
        local index = blocks and blocks.state and blocks.state["目标NPCID"]
        if index then self:RefreshNpcIdPixel(index, "target") end
        return
    end
    if category == "状态" and name == "等级" then
        self:RefreshPlayerLevelPixel()
        return
    end
    if name == "施法技能" and rgbSpellUnits[category] then
        local key = category .. name
        local blocks = self.blocks
        local index = blocks and blocks.state and blocks.state[key]
        if index then self:RefreshRgbSpellPixel(index, rgbSpellUnits[category]) end
        return
    end
    local cat = stateBlockGetters[category]
    if not cat then return end
    local getter = cat[name]
    if not getter then return end
    local key = bareKeyCategories[category] and name or (category .. name)
    local b = self.blocks
    local index = b and b.state and b.state[key]
    if not index then return end
    local value = getter(self)
    if issecretvalue(value) or value ~= nil then
        self:CreateTexture(index, value)
    end
end

--- 同一名称可能落在 状态 / 特殊 / 能量 / 配置开关；无对应索引时会直接跳过
function Shingen:UpdateBareStateBlock(name, categories)
    for i = 1, #categories do
        self:UpdateStateBlock(categories[i], name)
    end
end
