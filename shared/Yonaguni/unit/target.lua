local addon, ns = ...

local EvaluateColorFromBoolean = C_CurveUtil.EvaluateColorFromBoolean
local CreateColor = CreateColor
local rc = LibStub("LibRangeCheck-3.0")
local UnitExists = UnitExists
local UnitIsUnit = UnitIsUnit
local UnitCanAttack = UnitCanAttack
local UnitCanAssist = UnitCanAssist
local UnitIsDeadOrGhost = UnitIsDeadOrGhost
local UnitHealthPercent = UnitHealthPercent
local UnitCastingDuration = UnitCastingDuration
local UnitChannelDuration = UnitChannelDuration
local UnitEmpoweredChannelDuration = UnitEmpoweredChannelDuration
local IsInRaid = IsInRaid
local UnitInParty = UnitInParty
local isSec = issecretvalue

local state = Yonaguni.state
local target = Yonaguni.target
local focus = Yonaguni.focus
local mouseover = Yonaguni.mouseover
local pet = Yonaguni.pet
local boss = Yonaguni.boss
local raidTokens = Yonaguni.unitTokens.raid
local partyTokens = Yonaguni.unitTokens.party
local bossTokens = Yonaguni.unitTokens.boss
local arenaTokens = { "arena1", "arena2", "arena3", "arena4", "arena5" }

function Yonaguni:GetUnitRangeBounds(unit)
    local minRange, maxRange = rc:GetRange(unit)
    return minRange, maxRange
end

local unitZHMap = {
    ["target"] = "目标",
    ["focus"] = "焦点",
    ["mouseover"] = "鼠标",
    ["pet"] = "宠物",
    ["boss1"] = "首领1",
    ["boss2"] = "首领2",
    ["boss3"] = "首领3",
    ["boss4"] = "首领4",
    ["boss5"] = "首领5",
}

local function GetUnitState(unit)
    if unit == "player" then return state end
    if unit == "target" then return target end
    if unit == "focus" then return focus end
    if unit == "mouseover" then return mouseover end
    if unit == "pet" then return pet end
    if boss and boss[unit] then return boss[unit] end
end

local castStateFields = {
    casting = true,
    channeling = true,
    empowering = Yonaguni.isRetail,
}

function Yonaguni:SetTrackedUnitCastState(unit, stateField, isActive)
    local cache = GetUnitState(unit)
    if not cache or not castStateFields[stateField] then return false end
    cache[stateField] = isActive == true
    return true
end

function Yonaguni:ResetTrackedUnitCastState(unit)
    local cache = GetUnitState(unit)
    if not cache then return end
    cache.casting = false
    cache.channeling = false
    cache.empowering = false
    self:ClearUnitCastStateBlocks(unit, "casting")
    self:ClearUnitCastStateBlocks(unit, "channeling")
end

local unitIdentityColors = {}
for index = 0, 56 do
    unitIdentityColors[index] = CreateColor(0, 0, index / 255, 1)
end

local secretIdentityBooleans = {}
local secretIdentityCodes = {}

local function CollectUnitIdentityCandidate(unit, token, code, secretCount)
    local isSame = UnitIsUnit(unit, token)
    if isSec(isSame) then
        secretCount = secretCount + 1
        secretIdentityBooleans[secretCount] = isSame
        secretIdentityCodes[secretCount] = code
        return secretCount, nil
    end
    if isSame then
        return secretCount, code
    end
    return secretCount, nil
end

-- 常规比较返回公开编号以命中像素写缓存；若 UnitIsUnit 返回秘密布尔值，
-- 按优先级从低到高链式交给 EvaluateColorFromBoolean，避免对秘密值做 Lua 布尔判断。
local function ResolveUnitIdentity(unit)
    local secretCount = 0
    local fallbackCode = 56
    local matchedCode

    if IsInRaid() then
        for index = 1, 40 do
            local token = raidTokens[index]
            if UnitExists(token) then
                secretCount, matchedCode = CollectUnitIdentityCandidate(unit, token, index, secretCount)
                if matchedCode then
                    fallbackCode = matchedCode
                    break
                end
            end
        end
    elseif UnitInParty("player") then
        for index = 1, 4 do
            local token = partyTokens[index]
            if UnitExists(token) then
                secretCount, matchedCode = CollectUnitIdentityCandidate(unit, token, 41 + index, secretCount)
                if matchedCode then
                    fallbackCode = matchedCode
                    break
                end
            end
        end
    end

    if not matchedCode then
        secretCount, matchedCode = CollectUnitIdentityCandidate(unit, "player", 41, secretCount)
        if matchedCode then
            fallbackCode = matchedCode
        end
    end

    if not matchedCode then
        for index = 1, 5 do
            local token = bossTokens[index]
            if UnitExists(token) then
                secretCount, matchedCode = CollectUnitIdentityCandidate(unit, token, 45 + index, secretCount)
                if matchedCode then
                    fallbackCode = matchedCode
                    break
                end
            end
        end
    end

    if not matchedCode then
        for index = 1, 5 do
            local token = arenaTokens[index]
            if UnitExists(token) then
                secretCount, matchedCode = CollectUnitIdentityCandidate(unit, token, 50 + index, secretCount)
                if matchedCode then
                    fallbackCode = matchedCode
                    break
                end
            end
        end
    end

    if secretCount == 0 then
        return fallbackCode, nil
    end

    local color = unitIdentityColors[fallbackCode]
    for index = secretCount, 1, -1 do
        ---@diagnostic disable-next-line: param-type-mismatch
        color = EvaluateColorFromBoolean(
            secretIdentityBooleans[index],
            unitIdentityColors[secretIdentityCodes[index]],
            color)
        secretIdentityBooleans[index] = nil
        secretIdentityCodes[index] = nil
    end
    return nil, color
end

local function GetUnitIdentityPixel(unit)
    local code, color = ResolveUnitIdentity(unit)
    if color then
        local _, _, b = color:GetRGB()
        return b
    end
    return code / 255
end

local function GetUnitIdentityColor(unit)
    local code, color = ResolveUnitIdentity(unit)
    return color or unitIdentityColors[code]
end

-- 统一处理单位存在性与身份编码（含秘密值）；供目标的目标与姓名板目标复用。
function Yonaguni:GetUnitIdentityPixelIfExists(unit)
    local exists = UnitExists(unit)
    if isSec(exists) then
        ---@diagnostic disable-next-line: param-type-mismatch
        local color = EvaluateColorFromBoolean(
            exists,
            GetUnitIdentityColor(unit),
            unitIdentityColors[0])
        local _, _, b = color:GetRGB()
        return b
    end
    if exists then
        return GetUnitIdentityPixel(unit)
    end
    return 0
end

-- 单位身份使用公开编号；秘密比较和布尔值交由原生颜色求值处理。
local function RefreshUnitIdentityPixels(self, unit)
    local cache = GetUnitState(unit)
    local category = unitZHMap[unit]
    if not cache or not category then return end
    if unit == "pet" then
        cache.exists = self:ReadUnitValue(unit, "exists", UnitExists, unit) and 1 / 255 or 0
        self:UpdateStateBlock(category, "存在")
        return
    end

    if Yonaguni:ReadUnitValue(unit, "exists", UnitExists, unit) then
        if not (boss and boss[unit]) then
            cache.unit = GetUnitIdentityPixel(unit)
        end
        cache.attackable = Yonaguni:ReadUnitValue(unit, "attackable", UnitCanAttack, "player", unit)
        cache.assistable = Yonaguni:ReadUnitValue(unit, "assistable", UnitCanAssist, "player", unit)
        cache.deadOrGhost = Yonaguni:ReadUnitValue(unit, "deadOrGhost", UnitIsDeadOrGhost, unit)
    else
        cache.unit = 0
        cache.attackable = false
        cache.assistable = false
        cache.deadOrGhost = true
    end
    if not (boss and boss[unit]) then
        self:UpdateStateBlock(category, "单位")
    end
    if unit == "target" and self.blocks and self.blocks.state
        and self.blocks.state["目标的目标单位"] then
        target.targetUnit = self:GetUnitIdentityPixelIfExists("targettarget")
        self:UpdateStateBlock("目标", "的目标单位")
    end
    self:UpdateStateBlock(category, "可攻击")
    self:UpdateStateBlock(category, "可协助")
    self:UpdateStateBlock(category, "存活")
end

function Yonaguni:RefreshUnitIdentityState(unit)
    return self:WithUnitSample(unit, RefreshUnitIdentityPixels, unit)
end

function Yonaguni:RefreshUnitReactionState(unit)
    self:RefreshUnitIdentityState(unit)
end

function Yonaguni:RefreshUnitRangeState(unit)
    local cache = GetUnitState(unit)
    local category = unitZHMap[unit]
    if not cache or not category then return end
    local _, maxRange = self:GetUnitRangeBounds(unit)
    cache.maxRange = maxRange
    self:UpdateStateBlock(category, "距离")
end

local function RefreshUnitCastPixels(self, unit)
    local cache = GetUnitState(unit)
    local category = unitZHMap[unit]
    if not cache or not category then return end
    self:UpdateStateBlock(category, "施法技能")
    if not Yonaguni:ReadUnitValue(unit, "exists", UnitExists, unit) then
        cache.casting = false
        cache.channeling = false
        cache.empowering = false
        self:UpdateStateBlock(category, "施法(倒计时)")
        self:UpdateStateBlock(category, "施法(正计时)")
        self:UpdateStateBlock(category, "施法可打断")
        self:UpdateStateBlock(category, "引导")
        self:UpdateStateBlock(category, "引导可打断")
        return
    end

    if cache.casting then
        self:UpdateStateBlock(category, "施法(倒计时)")
        self:UpdateStateBlock(category, "施法(正计时)")
        self:UpdateStateBlock(category, "施法可打断")
    end
    if cache.channeling or (self.isRetail and cache.empowering) then
        self:UpdateStateBlock(category, "引导")
        self:UpdateStateBlock(category, "引导可打断")
    end
end

function Yonaguni:RefreshUnitCastStateBlocks(unit)
    local cache = GetUnitState(unit)
    if not cache or not (cache.casting or cache.channeling or (self.isRetail and cache.empowering)) then return end
    return self:WithUnitSample(unit, RefreshUnitCastPixels, unit)
end

local function ClearUnitCastPixels(self, unit, stateField)
    local cache = GetUnitState(unit)
    local category = unitZHMap[unit]
    if not cache or not category then return end
    self:UpdateStateBlock(category, "施法技能")

    if stateField == "casting" then
        self:UpdateStateBlock(category, "施法(倒计时)")
        self:UpdateStateBlock(category, "施法(正计时)")
        self:UpdateStateBlock(category, "施法可打断")
    elseif (stateField == "channeling" or (self.isRetail and stateField == "empowering"))
        and not cache.channeling and not (self.isRetail and cache.empowering) then
        self:UpdateStateBlock(category, "引导")
        self:UpdateStateBlock(category, "引导可打断")
    end
end

function Yonaguni:ClearUnitCastStateBlocks(unit, stateField)
    return self:WithUnitSample(unit, ClearUnitCastPixels, unit, stateField)
end

function Yonaguni:RefreshUnitDeathState(unit)
    self:RefreshUnitIdentityState(unit)
end

function Yonaguni:RefreshUnitHealthState(unit)
    local cache = GetUnitState(unit)
    local category = unitZHMap[unit]
    if not cache or not category then return end
    if not Yonaguni:ReadUnitValue(unit, "exists", UnitExists, unit) then
        cache.healthPercent = 0
        self:UpdateStateBlock(category, "生命值")
        return
    end
    local healthPercent = Yonaguni:ReadUnitValue(unit, "healthColor", UnitHealthPercent, unit, false, self.curve100)
    ---@diagnostic disable-next-line: param-type-mismatch
    local _, _, b = healthPercent:GetRGB()
    cache.healthPercent = b
    self:UpdateStateBlock(category, "生命值")
end

function Yonaguni:RefreshUnitPowerState(unit)
    local category = unitZHMap[unit]
    if not category then return end
    self:UpdateStateBlock(category, "能量值")
end

local function RefreshUnitPixels(self, unit)
    self:ResetTrackedUnitCastState(unit)
    -- 切换单位时可能错过读条开始事件，按当前时长对象恢复标记，继续逐帧刷新。
    local cache = GetUnitState(unit)
    if cache and Yonaguni:ReadUnitValue(unit, "exists", UnitExists, unit) then
        cache.casting = Yonaguni:ReadUnitValue(unit, "castingDuration", UnitCastingDuration, unit) ~= nil
        if self.isRetail and UnitEmpoweredChannelDuration then
            cache.empowering = Yonaguni:ReadUnitValue(unit, "empowerDuration", UnitEmpoweredChannelDuration, unit) ~= nil
            cache.channeling = not cache.empowering and Yonaguni:ReadUnitValue(unit, "channelDuration", UnitChannelDuration, unit) ~= nil
        else
            cache.empowering = false
            cache.channeling = Yonaguni:ReadUnitValue(unit, "channelDuration", UnitChannelDuration, unit) ~= nil
        end
        self:RefreshUnitCastStateBlocks(unit)
    end
    self:RefreshUnitIdentityState(unit)
    self:RefreshUnitHealthState(unit)
    self:RefreshUnitPowerState(unit)
end

function Yonaguni:RefreshUnitState(unit)
    self:InvalidateUnitCache(unit)
    return self:WithUnitSample(unit, RefreshUnitPixels, unit)
end

-- 目标包装
function Yonaguni:RefreshTargetReactionState()
    self:RefreshUnitReactionState("target")
end

function Yonaguni:RefreshTargetRangeState()
    self:RefreshUnitRangeState("target")
end

function Yonaguni:RefreshTargetDeathState()
    self:RefreshUnitDeathState("target")
end

function Yonaguni:RefreshTargetHealthState()
    self:RefreshUnitHealthState("target")
end

function Yonaguni:RefreshTargetPowerState()
    self:RefreshUnitPowerState("target")
end

function Yonaguni:RefreshTargetState()
    self:RefreshUnitState("target")
end

-- 焦点包装
function Yonaguni:RefreshFocusReactionState()
    self:RefreshUnitReactionState("focus")
end

function Yonaguni:RefreshFocusRangeState()
    self:RefreshUnitRangeState("focus")
end

function Yonaguni:RefreshFocusDeathState()
    self:RefreshUnitDeathState("focus")
end

function Yonaguni:RefreshFocusHealthState()
    self:RefreshUnitHealthState("focus")
end

function Yonaguni:RefreshFocusPowerState()
    self:RefreshUnitPowerState("focus")
end

function Yonaguni:RefreshFocusState()
    self:RefreshUnitState("focus")
end

-- 鼠标指向包装
function Yonaguni:RefreshMouseoverReactionState()
    self:RefreshUnitReactionState("mouseover")
end

function Yonaguni:RefreshMouseoverRangeState()
    self:RefreshUnitRangeState("mouseover")
end

function Yonaguni:RefreshMouseoverDeathState()
    self:RefreshUnitDeathState("mouseover")
end

function Yonaguni:RefreshMouseoverHealthState()
    self:RefreshUnitHealthState("mouseover")
end

function Yonaguni:RefreshMouseoverPowerState()
    self:RefreshUnitPowerState("mouseover")
end

function Yonaguni:RefreshMouseoverState()
    self:RefreshUnitState("mouseover")
end
