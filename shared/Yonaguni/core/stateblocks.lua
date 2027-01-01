local addon, ns = ...

local EvaluateColorFromBoolean = C_CurveUtil.EvaluateColorFromBoolean
local isSec = issecretvalue
local UnitExists = UnitExists
local UnitPowerPercent = UnitPowerPercent
local UnitChannelDuration = UnitChannelDuration
local UnitCastingDuration = UnitCastingDuration
local UnitEmpoweredChannelDuration = UnitEmpoweredChannelDuration
local UnitEmpoweredStageDurations = UnitEmpoweredStageDurations
local UnitPower = UnitPower
local UnitPowerMax = UnitPowerMax
local UnitHealth = UnitHealth
local UnitHealthMax = UnitHealthMax
local UnitGetIncomingHeals = UnitGetIncomingHeals
local UnitGetTotalHealAbsorbs = UnitGetTotalHealAbsorbs
local C_LossOfControl = C_LossOfControl
local C_DurationUtil = C_DurationUtil
local pcall = pcall
local type = type
local pairs = pairs
local ipairs = ipairs
local mathFloor = math.floor
local mathCeil = math.ceil
local mathMax = math.max
local mathMin = math.min

local state = Yonaguni.state
local target = Yonaguni.target
local focus = Yonaguni.focus
local mouseover = Yonaguni.mouseover
local pet = Yonaguni.pet
local boss = Yonaguni.boss
local lossOfControlDurationObj = nil

local function GetLossOfControlData1()
    if not C_LossOfControl
        or not C_LossOfControl.GetActiveLossOfControlDataCount
        or not C_LossOfControl.GetActiveLossOfControlData then
        return nil, false
    end
    local count = C_LossOfControl.GetActiveLossOfControlDataCount()
    if not isSec(count) and (type(count) ~= "number" or count < 1) then
        return nil, false
    end
    local ok, data = pcall(C_LossOfControl.GetActiveLossOfControlData, 1)
    if ok and type(data) == "table" then
        return data, true
    end
    return nil, false
end

local function GetLossOfControlRemainingPixel(self, data)
    if not data then
        return 0
    end
    if C_LossOfControl and C_LossOfControl.GetActiveLossOfControlDuration then
        local ok, durObj = pcall(C_LossOfControl.GetActiveLossOfControlDuration, "player", 1)
        if not ok or not durObj then
            ok, durObj = pcall(C_LossOfControl.GetActiveLossOfControlDuration, 1)
        end
        if ok and durObj and durObj.EvaluateRemainingDuration then
            local ok2, color = pcall(durObj.EvaluateRemainingDuration, durObj, self.castCurve)
            if ok2 and color and color.GetRGB then
                local _, _, b = color:GetRGB()
                return b
            end
        end
    end
    if (isSec(data.startTime) or data.startTime ~= nil)
        and (isSec(data.duration) or data.duration ~= nil)
        and C_DurationUtil and C_DurationUtil.CreateDuration then
        if not lossOfControlDurationObj then
            local ok, created = pcall(C_DurationUtil.CreateDuration)
            if ok and created then
                lossOfControlDurationObj = created
            end
        end
        local durObj = lossOfControlDurationObj
        if durObj and durObj.SetTimeFromStart and durObj.EvaluateRemainingDuration then
            local okSet = pcall(durObj.SetTimeFromStart, durObj, data.startTime, data.duration)
            if okSet then
                local okEval, color = pcall(durObj.EvaluateRemainingDuration, durObj, self.castCurve)
                if okEval and color and color.GetRGB then
                    local _, _, b = color:GetRGB()
                    return b
                end
            end
        end
    end
    local remaining = data.timeRemaining
    if remaining ~= nil and not isSec(remaining) and type(remaining) == "number" then
        if remaining <= 0 then return 0 end
        return mathMin(255, mathFloor(remaining * 10 + 0.5)) / 255
    end
    if (isSec(remaining) or remaining ~= nil) and self.castCurve and self.castCurve.Evaluate then
        local ok, color = pcall(self.castCurve.Evaluate, self.castCurve, remaining)
        if ok and color and color.GetRGB then
            local _, _, b = color:GetRGB()
            return b
        end
    end
    return 0
end

-- 先检查秘密标记，避免对秘密像素值执行 or 判断；普通空值仍回退为 0。
local function GetSafeChannel(value)
    if isSec(value) then
        return value
    end
    return value or 0
end

local function GetHealthChannel(cache)
    return GetSafeChannel(cache.healthPercent)
end

local function GetUnitPowerChannel(unit)
    if not Yonaguni:ReadUnitValue(unit, "exists", UnitExists, unit) then return 0 end
    local powerPercent = Yonaguni:ReadUnitValue(unit, "powerColor", UnitPowerPercent, unit, nil, nil, Yonaguni.curve100)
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

Yonaguni.powerNameMap = {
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
function Yonaguni:GetUnitCastPixel(unit, mode)
    local castCurve = self.castCurve
    if mode == "channel" then
        local channel = Yonaguni:ReadUnitValue(unit, "channelDuration", UnitChannelDuration, unit)
        if not channel then return 0 end
        local _, _, _, _, _, _, _, _, _, _, castBarID = Yonaguni:ReadUnitCastInfo(unit, true)
        if not castBarID then return nil end
        local channelDurationColor = channel:EvaluateRemainingDuration(castCurve)
        ---@diagnostic disable-next-line: param-type-mismatch
        local _, _, b = channelDurationColor:GetRGB()
        return b
    end

    local cast = Yonaguni:ReadUnitValue(unit, "castingDuration", UnitCastingDuration, unit)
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
function Yonaguni:GetUnitCastCountdownPixel(unit)
    local duration = Yonaguni:ReadUnitValue(unit, "castingDuration", UnitCastingDuration, unit)
        or Yonaguni:ReadUnitValue(unit, "channelDuration", UnitChannelDuration, unit)
    if not duration then return 0 end
    local color = duration:EvaluateRemainingDuration(self.castCurve)
    ---@diagnostic disable-next-line: param-type-mismatch
    local _, _, value = color:GetRGB()
    return value
end

--- mode: "cast" | "channel"
function Yonaguni:GetUnitInterruptiblePixel(unit, mode)
    if mode == "channel" then
        local channel = Yonaguni:ReadUnitValue(unit, "channelDuration", UnitChannelDuration, unit)
        if not channel then return 0 end
        local _, _, _, _, _, _, notInterruptible, _, _, _, castBarID = Yonaguni:ReadUnitCastInfo(unit, true)
        if not castBarID then return nil end
        ---@diagnostic disable-next-line: param-type-mismatch
        local interruptibleColor = EvaluateColorFromBoolean(notInterruptible, ColorValue0, ColorValue1)
        local _, _, interruptible = interruptibleColor:GetRGB()
        return interruptible
    end

    if not Yonaguni:ReadUnitValue(unit, "castingDuration", UnitCastingDuration, unit) then return 0 end
    local _, _, _, _, _, _, _, notInterruptible = Yonaguni:ReadUnitCastInfo(unit, false)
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
    if not state.power then return 0 end
    local value = state.power["RUNES"]
    if isSec(value) then return value end
    return value or 0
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

local function CreateUnitStateGetters(unit, cache, opts)
    local getters = {
        ["生命值"] = function() return GetHealthChannel(cache) end,
        ["能量值"] = function() return GetUnitPowerChannel(unit) end,
        ["施法(倒计时)"] = function(self) return self:GetUnitCastPixel(unit, "cast") end,
        ["施法(正计时)"] = function(self) return self:GetUnitCastPixel(unit, "castElapsed") end,
        ["施法可打断"] = function(self) return self:GetUnitInterruptiblePixel(unit, "cast") end,
        ["引导"] = function(self) return self:GetUnitCastPixel(unit, "channel") end,
        ["引导可打断"] = function(self) return self:GetUnitInterruptiblePixel(unit, "channel") end,
    }
    if opts and opts.hasExists then
        getters["存在"] = function() return cache.exists or 0 end
    end
    if not opts or opts.hasCombatIdentity ~= false then
        getters["可攻击"] = function() return GetBooleanPixel(cache.attackable) end
        getters["可协助"] = function() return GetBooleanPixel(cache.assistable) end
        getters["存活"] = function() return GetBooleanPixel(cache.deadOrGhost, true) end
        getters["驱散类型"] = function() return 0 end
        getters["距离"] = function()
            if not cache.maxRange then return nil end
            return cache.maxRange / 255
        end
    end
    if opts and opts.hasUnitIndex then
        getters["单位"] = function() return GetSafeChannel(cache.unit) end
    end
    if opts and opts.hasTargetOfTarget then
        getters["的目标单位"] = function() return GetSafeChannel(cache.targetUnit) end
    end
    return getters
end

-- stateBlockGetters[分类][名称]
local stateBlockGetters = {
    ["区域"] = {
        ["大秘境层数"] = function() return state.mythicPlusLevel or 0 end,
        ["首领战难度"] = function() return (state.encounterDifficultyID or 0) / 255 end,
        ["副本难度"] = function() return (state.instanceDifficultyID or 0) / 255 end,
        ["地下城"] = function() return (state.dungeonIndex or 0) / 255 end,
        ["团队副本"] = function() return (state.raidIndex or 0) / 255 end,
    },
    ["状态"] = {
        ["职业"] = function(self) return self.state.classId / 255 end,
        ["专精"] = function(self) return self.state.specIndex / 255 end,
        ["死亡"] = function() return state.isDead and 1 / 255 or 0 end,
        ["骑乘"] = function() return state.mounted and 1 / 255 or 0 end,
        ["聊天输入"] = function() return state.isChatOpen and 1 / 255 or 0 end,
        ["饮水"] = function() return state.drinkStatus and 1 / 255 or 0 end,
        ["上马读条"] = function() return state.mountCasting and 1 / 255 or 0 end,
        ["移动"] = function() return state.moving or 0 end,
        ["生命值"] = function() return GetHealthChannel(state) end,
        ["一键辅助"] = function() return state.assistantSpell or 0 end,
        ["插入法术"] = function() return state.insertSpell or 0 end,
        ["插入物品"] = function() return state.insertItem or 0 end,
        ["队伍类型"] = function() return state.groupType or 0 end,
        ["队伍人数"] = function() return state.groupCount or 0 end,
        ["英雄天赋"] = function(self) return (self.state.heroTalent or 0) / 255 end,
        ["施法目标"] = function() return state.castTargetIndex or 0 end,
        ["施法技能"] = function() return state.castingSpell or 0 end,
        ["技能等级"] = function() return state.castingSpellRank or 0 end,
        ["上个技能"] = function() return state.PreviousSkill or 0 end,
        ["公共冷却"] = function(self) return GetSpellCooldownPixel(61304, self.curveMs) end,
        ["公共冷却max"] = function(self) return GetSpellCooldownTotalPixel(61304, self.curveMs) end,
        ["自动射击"] = function() return GetBooleanPixel(C_Spell.IsAutoRepeatSpell(5019)) end,
        ["自动攻击"] = function() return GetBooleanPixel(C_Spell.IsCurrentSpell(6603)) end,
        ["主手攻击剩余时间"] = function(self) return self.GetSwingRemainingPixel and self:GetSwingRemainingPixel(0) or 0 end,
        ["副手攻击剩余时间"] = function(self) return self.GetSwingRemainingPixel and self:GetSwingRemainingPixel(1) or 0 end,
        ["自动射击剩余时间"] = function(self) return self.GetSwingRemainingPixel and self:GetSwingRemainingPixel(2) or 0 end,
        ["失控剩余时间"] = function(self)
            local data, active = GetLossOfControlData1()
            state.lossOfControlActive = active
            return GetLossOfControlRemainingPixel(self, data)
        end,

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
                return 0
            end
            local channel = Yonaguni:ReadUnitValue("player", "channelDuration", UnitChannelDuration, "player")
            if channel then
                local channelDurationColor = channel:EvaluateRemainingDuration(self.castCurve)
                ---@diagnostic disable-next-line: param-type-mismatch
                local _, _, b = channelDurationColor:GetRGB()
                return b
            end
            return 0
        end,
        ["蓄力"] = function(self)
            if not self.isRetail or not state.empowering or not UnitEmpoweredChannelDuration then
                return 0
            end
            local empowerDuration = Yonaguni:ReadUnitValue("player", "empowerDuration", UnitEmpoweredChannelDuration,
                "player")
            if empowerDuration then
                local empowerDurationColor = empowerDuration:EvaluateRemainingDuration(self.castCurve)
                ---@diagnostic disable-next-line: param-type-mismatch
                local _, _, b = empowerDurationColor:GetRGB()
                return b
            end
            return 0
        end,
        ["蓄力层数"] = function(self)
            if not self.isRetail or not state.empowering or not UnitEmpoweredStageDurations then
                state.empowerStage = 0
                return 0
            end
            local empowerStages = UnitEmpoweredStageDurations("player")
            if empowerStages and not isSec(empowerStages) then
                for k, v in ipairs(empowerStages) do
                    local empower = v:EvaluateRemainingDuration(self.castCurve)
                    ---@diagnostic disable-next-line: param-type-mismatch
                    local _, _, b = empower:GetRGB()
                    if isSec(b) then
                        state.empowerStage = 0
                        return 0
                    end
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
        ["雄鹰数量"] = function(self)
            if not self.GetEaglePixels then return 0 end
            local count = self:GetEaglePixels()
            return count
        end,
        ["雄鹰时间"] = function(self)
            if not self.GetEaglePixels then return 0 end
            local _, time = self:GetEaglePixels()
            return time
        end,
        ["倒数"] = function() return state.playerCountdown or 0 end,
        ["酒池"] = function() return state.staggerPercent or 0 end,
        ["收割者战刃"] = function() return state.reaverGlaive or 0 end,
        ["英勇打击"] = function() return state.heroicStrike or 0 end,
        ["符文"] = function() return GetRunePixel() end,
        ["姿态"] = function() return state.shapeshiftFormID or 0 end,
        ["天启骑士数量"] = function() return state.knightCount or 0 end,
        ["自律"] = function() return state.forbearance or 0 end,
        ["沸点"] = function() return state.boilingPoint or 0 end,
        -- 原生图标槽覆盖数值通道；此处始终绘制无光环时的底色。
        ["强化锁喉"] = function() return 0 end,
        ["隐秘之刃"] = function() return state.unseenBladeCount or 0 end,
        ["风暴涌流图腾"] = function() return state.stormSurgeTotem or 0 end,
        ["风暴涌流图腾数量"] = function() return state.stormSurgeTotemCount or 0 end,
        ["治疗之泉图腾"] = function() return state.healingStreamTotem or 0 end,
        ["治疗之泉图腾数量"] = function() return state.healingStreamTotemCount or 0 end,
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
    ["目标"] = CreateUnitStateGetters("target", target, { hasUnitIndex = true, hasTargetOfTarget = true }),
    ["焦点"] = CreateUnitStateGetters("focus", focus, { hasUnitIndex = true }),
    ["鼠标"] = CreateUnitStateGetters("mouseover", mouseover, { hasUnitIndex = true }),
    ["宠物"] = CreateUnitStateGetters("pet", pet, { hasExists = true, hasCombatIdentity = false }),
}

for index = 1, 5 do
    local unit = "boss" .. index
    stateBlockGetters["首领" .. index] = CreateUnitStateGetters(unit, boss[unit])
end

for powerType, powerName in pairs(Yonaguni.powerNameMap) do
    if powerName ~= "符文" then
        local pt = powerType
        local getter = function()
            if not state.power then return 0 end
            local value = state.power[pt]
            if isSec(value) then return value end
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
    ["目标"] = "target",
    ["焦点"] = "focus",
    ["首领1"] = "boss1",
    ["首领2"] = "boss2",
    ["首领3"] = "boss3",
    ["首领4"] = "boss4",
    ["首领5"] = "boss5",
}

local healthRgbUnits = {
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

local healthRgbFieldApis = {
    ["当前生命值"] = UnitHealth,
    ["最大生命值"] = UnitHealthMax,
    ["治疗预估"] = UnitGetIncomingHeals,
    ["治疗吸收"] = UnitGetTotalHealAbsorbs,
}

-- 正式服生命类绝对值统一编码为 value >> 8（÷256，上限 0xFFFFFFFF 约 42.9 亿），
-- 由读取端换算为千单位；秘密值直接经 |cFF%08X 截高 24 位绘制，不依赖 Curve:Evaluate。
local function WriteScaledHealthRgb(self, index, value)
    if not isSec(value) then
        local scaled = 0
        if type(value) == "number" and value == value then
            scaled = mathFloor(mathMax(0, mathMin(value, 0xFFFFFFFF)) / 256)
        end
        self:ClearRgbSpellPixel(index)
        self:CreateNumberTexture(index, scaled)
        return
    end
    if not self:RefreshRgbScaled256Pixel(index, value) then
        self:ClearRgbSpellPixel(index)
        self:CreateNumberTexture(index, 0)
    end
end

-- 无限服生命/法力绝对值保持原始 24 位数值（上限 0xFFFFFF）。
local function WriteRawRgbNumber(self, index, value)
    if not isSec(value) then
        local encoded = 0
        if type(value) == "number" and value == value then
            encoded = mathFloor(mathMax(0, mathMin(0xFFFFFF, value)))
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

function Yonaguni:RefreshLossOfControlState()
    local blocks = self.blocks and self.blocks.state
    local spellIndex = blocks and blocks["失控技能ID"]
    local remainingIndex = blocks and blocks["失控剩余时间"]
    if not spellIndex and not remainingIndex then
        state.lossOfControlActive = false
        return
    end
    local data, active = GetLossOfControlData1()
    state.lossOfControlActive = active
    if spellIndex then
        local spellId = data and data.spellID
        if isSec(spellId) or spellId ~= nil then
            WriteRawRgbNumber(self, spellIndex, spellId)
        else
            WriteRawRgbNumber(self, spellIndex, 0)
        end
    end
    if remainingIndex then
        self:CreateTexture(remainingIndex, GetLossOfControlRemainingPixel(self, data))
    end
end

function Yonaguni:UpdateStateBlock(category, name)
    if self.isForever then
        local unit = category == "能量" and "player" or healthRgbUnits[category]
        local healthApi = category ~= "能量" and healthRgbFieldApis[name] or nil
        local isManaRaw = category == "能量" and (name == "当前法力值" or name == "最大法力值")
        if unit and (healthApi or isManaRaw) then
            local key = (category == "状态" or category == "能量") and name or (category .. name)
            local index = self.blocks and self.blocks.state and self.blocks.state[key]
            if index then
                local value = 0
                if isManaRaw then
                    local manaApi = name == "当前法力值" and UnitPower or UnitPowerMax
                    if manaApi then
                        local ok, raw = pcall(manaApi, unit, 0)
                        if ok then value = raw end
                    end
                elseif UnitExists(unit) then
                    local ok, raw = pcall(healthApi, unit)
                    if ok then value = raw end
                end
                WriteRawRgbNumber(self, index, value)
            end
            return
        end
    else
        local healthUnit = healthRgbUnits[category]
        local healthApi = healthUnit and healthRgbFieldApis[name]
        if healthApi then
            local key = category == "状态" and name or (category .. name)
            local index = self.blocks and self.blocks.state and self.blocks.state[key]
            if index then
                local value = 0
                if UnitExists(healthUnit) then
                    local ok, raw = pcall(healthApi, healthUnit)
                    if ok then value = raw end
                end
                WriteScaledHealthRgb(self, index, value)
            end
            return
        end
    end
    if category == "状态" and name == "战斗时间" then
        local index = self.blocks and self.blocks.state and self.blocks.state[name]
        if index then self:CreateNumberTexture(index, state.combatTime or 0) end
        return
    end
    if category == "状态" and name == "失控技能ID" then
        local index = self.blocks and self.blocks.state and self.blocks.state[name]
        if index then
            local data, active = GetLossOfControlData1()
            state.lossOfControlActive = active
            local spellId = data and data.spellID
            if isSec(spellId) or spellId ~= nil then
                WriteRawRgbNumber(self, index, spellId)
            else
                WriteRawRgbNumber(self, index, 0)
            end
        end
        return
    end
    if category == "特殊" and (name == "计时器" or name == "循环计时器" or name == "战斗计时(秒)") then
        local index = self.blocks and self.blocks.state and self.blocks.state[name]
        if index then
            local value = name == "计时器" and state.timer
                or name == "循环计时器" and state.loopTimer
                or state.combatTimerSec
            self:CreateNumberTexture(index, value or 0)
        end
        return
    end
    if category == "区域" and (name == "大秘境时间(秒)" or name == "首领战时间(秒)") then
        local index = self.blocks and self.blocks.state and self.blocks.state[name]
        if index then
            local value = name == "大秘境时间(秒)" and state.mythicPlusSeconds or state.encounterSeconds
            self:CreateNumberTexture(index, value or 0)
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
        if not isSec(milliseconds) and type(milliseconds) == "number" then
            seconds = mathCeil(mathMax(0, milliseconds) / 1000)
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
    if self.isForever and category == "目标" and name == "NPCID" then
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
    if isSec(value) or value ~= nil then
        self:CreateTexture(index, value)
    end
end

--- 同一名称可能落在 状态 / 特殊 / 能量 / 配置开关；无对应索引时会直接跳过
function Yonaguni:UpdateBareStateBlock(name, categories)
    for i = 1, #categories do
        self:UpdateStateBlock(categories[i], name)
    end
end
