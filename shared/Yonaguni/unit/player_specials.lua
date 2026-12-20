local addon, ns = ...

local GetTime = GetTime
local pairs = pairs
local mathMax = math.max
local mathCeil = math.ceil
local UnitStagger = UnitStagger
local UnitHealthMax = UnitHealthMax

local state = Yonaguni.state

-- ============================ 职业特殊状态 ============================

function Yonaguni:UpdatePlayerStagger()
    if not self.isRetail or not UnitStagger then return end
    local unit = "player"
    local damage = UnitStagger(unit)
    local maxHealth = UnitHealthMax(unit)
    if issecretvalue(damage) or issecretvalue(maxHealth) then
        state.staggerPercent = 0
        self:UpdateStateBlock("特殊", "酒池")
        return
    end
    local staggerPercent = damage / maxHealth * 100
    state.staggerPercent = staggerPercent / 255 or 0
    self:UpdateStateBlock("特殊", "酒池")
end

local forbearanceTimer = nil

function Yonaguni:UpdatePlayerForbearance() -- 25771 自律
    if forbearanceTimer then
        forbearanceTimer:Cancel()
        forbearanceTimer = nil
    end

    local remaining = 30
    state.forbearance = remaining / 255
    self:UpdateStateBlock("特殊", "自律")

    forbearanceTimer = C_Timer.NewTicker(1, function()
        remaining = remaining - 1
        state.forbearance = remaining > 0 and (remaining / 255) or 0
        self:UpdateStateBlock("特殊", "自律")
        if remaining <= 0 then
            forbearanceTimer = nil
        end
    end, 30)
end

local boilingPointTimer = nil

function Yonaguni:UpdateBoilingPoint(spellID) -- 沸点
    if not self.isRetail or spellID ~= 1265982 then return end

    if boilingPointTimer then
        boilingPointTimer:Cancel()
        boilingPointTimer = nil
    end

    local remaining = 3
    state.boilingPoint = remaining / 255
    self:UpdateStateBlock("特殊", "沸点")

    boilingPointTimer = C_Timer.NewTicker(1, function()
        remaining = remaining - 1
        state.boilingPoint = remaining > 0 and (remaining / 255) or 0
        self:UpdateStateBlock("特殊", "沸点")
        if remaining <= 0 then
            boilingPointTimer = nil
        end
    end, 3)
end

-- 死亡骑士天启骑士检测
local ActiveKnightSpells = {
    [454393] = 1,
    [454389] = 2,
    [454392] = 3,
    [454390] = 4,
}
local InactiveKnightSpells = {
    [444248] = 1,
    [444251] = 2,
    [444252] = 3,
    [444254] = 4,
}
local ActiveKnights = { false, false, false, false }

function Yonaguni:RecordKnightSpellState(spellID)
    if not self.isRetail then return end
    if ActiveKnightSpells[spellID] then
        ActiveKnights[ActiveKnightSpells[spellID]] = true
    end
    if InactiveKnightSpells[spellID] then
        ActiveKnights[InactiveKnightSpells[spellID]] = false
    end
end

local function GetActiveKnightsCount()
    local count = 0
    for i = 1, 4 do
        if ActiveKnights[i] then
            count = count + 1
        end
    end
    return count
end

function Yonaguni:RefreshActiveKnightCount()
    if not self.isRetail then return end
    state.knightCount = GetActiveKnightsCount() / 255
    self:UpdateStateBlock("特殊", "天启骑士数量")
end

function Yonaguni:UpdateReaverGlaive(spellID) -- 收割者战刃
    if not self.isRetail or not spellID or spellID ~= 206930 then return end
    local overrideSpellID = C_Spell.GetOverrideSpell(204157)

    if overrideSpellID == 433895 then
        state.reaverGlaive = 1 / 255
        self:UpdateStateBlock("特殊", "收割者战刃")
    else
        state.reaverGlaive = 0
        self:UpdateStateBlock("特殊", "收割者战刃")
    end
end

local heroicStrikeTimer = nil

function Yonaguni:UpdateHeroicStrike(spellID) -- 英勇打击
    if not self.isRetail or not spellID or spellID ~= 1464 then return end

    if heroicStrikeTimer then
        heroicStrikeTimer:Cancel()
        heroicStrikeTimer = nil
    end

    local overrideSpellID = C_Spell.GetOverrideSpell(1464)
    if overrideSpellID == 1269383 then
        local remaining = 15
        state.heroicStrike = remaining / 255
        self:UpdateStateBlock("特殊", "英勇打击")

        heroicStrikeTimer = C_Timer.NewTicker(1, function()
            remaining = remaining - 1
            state.heroicStrike = remaining > 0 and (remaining / 255) or 0
            self:UpdateStateBlock("特殊", "英勇打击")
            if remaining <= 0 then
                heroicStrikeTimer = nil
            end
        end, 15)
    else
        state.heroicStrike = 0
        self:UpdateStateBlock("特殊", "英勇打击")
    end
end

-- 1267068 风暴涌流图腾 / 5394 治疗之泉图腾：每个独立 18 秒，可同时多个
local TOTEM_DURATION = 18
local totemSpellConfig = {
    [1267068] = {
        remainingKey = "stormSurgeTotem",
        countKey = "stormSurgeTotemCount",
        remainingName = "风暴涌流图腾",
        countName = "风暴涌流图腾数量",
    },
    [5394] = {
        remainingKey = "healingStreamTotem",
        countKey = "healingStreamTotemCount",
        remainingName = "治疗之泉图腾",
        countName = "治疗之泉图腾数量",
    },
}
local activeTotemExpires = {
    [1267068] = {},
    [5394] = {},
}
local totemTicker = nil

local function RefreshActiveTotemState(self)
    local now = GetTime()
    local anyActive = false
    for spellID, cfg in pairs(totemSpellConfig) do
        local expires = activeTotemExpires[spellID]
        while expires[1] and expires[1] <= now do
            table.remove(expires, 1)
        end

        local count = #expires
        local remaining = 0
        if count > 0 then
            remaining = mathMax(0, expires[#expires] - now)
            anyActive = true
        end

        state[cfg.remainingKey] = mathCeil(remaining) / 255
        state[cfg.countKey] = count / 255
        self:UpdateStateBlock("特殊", cfg.remainingName)
        self:UpdateStateBlock("特殊", cfg.countName)
    end

    if not anyActive and totemTicker then
        totemTicker:Cancel()
        totemTicker = nil
    end
end

function Yonaguni:UpdateActiveTotemRemainingTime(spellID)
    if not self.isRetail then return end
    local cfg = totemSpellConfig[spellID]
    if not cfg then return end

    table.insert(activeTotemExpires[spellID], GetTime() + TOTEM_DURATION)
    RefreshActiveTotemState(self)

    if not totemTicker then
        totemTicker = C_Timer.NewTicker(1, function()
            RefreshActiveTotemState(self)
        end)
    end
end

local unseenBladeCount = 0

function Yonaguni:UpdateUnseenBladeCount(spellID) -- 隐秘之刃
    if not self.isRetail then return end
    if spellID == 280719 then
        unseenBladeCount = 2
    elseif spellID == 185438 or spellID == 197835 or spellID == 53 then
        unseenBladeCount = mathMax(0, unseenBladeCount - 1)
    else
        return
    end
    state.unseenBladeCount = unseenBladeCount / 255
    self:UpdateStateBlock("特殊", "隐秘之刃")
end
