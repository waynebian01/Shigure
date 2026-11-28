local addon, ns = ...

local rc = LibStub("LibRangeCheck-3.0")

local state = Fuyutsui.state
local target = Fuyutsui.target
local focus = Fuyutsui.focus
local mouseover = Fuyutsui.mouseover
local pet = Fuyutsui.pet
local boss = Fuyutsui.boss

function Fuyutsui:GetUnitRangeBounds(unit)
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
    empowering = true,
}

function Fuyutsui:SetTrackedUnitCastState(unit, stateField, isActive)
    local cache = GetUnitState(unit)
    if not cache or not castStateFields[stateField] then return false end
    cache[stateField] = isActive == true
    return true
end

function Fuyutsui:ResetTrackedUnitCastState(unit)
    local cache = GetUnitState(unit)
    if not cache then return end
    cache.casting = false
    cache.channeling = false
    cache.empowering = false
    self:ClearUnitCastStateBlocks(unit, "casting")
    self:ClearUnitCastStateBlocks(unit, "channeling")
end

local function AreSameUnits(unit1, unit2)
    local isSame = UnitIsUnit(unit1, unit2)
    if issecretvalue(isSame) then
        return false
    end
    return isSame
end

local function GetUnitIdentityIndex(unit)
    if IsInRaid() then
        for index = 1, 40 do
            if AreSameUnits(unit, "raid" .. index) then
                return index
            end
        end
    elseif UnitInParty("player") then
        for index = 1, 4 do
            if AreSameUnits(unit, "party" .. index) then
                return 41 + index
            end
        end
    end

    if AreSameUnits(unit, "player") then
        return 41
    end

    for index = 1, 5 do
        if AreSameUnits(unit, "boss" .. index) then
            return 45 + index
        end
    end

    for index = 1, 5 do
        if AreSameUnits(unit, "arena" .. index) then
            return 50 + index
        end
    end

    return 56
end

-- 单位身份使用公开编号；布尔值原样交给原生颜色求值处理秘密值。
local function RefreshUnitIdentityPixels(self, unit)
    local cache = GetUnitState(unit)
    local category = unitZHMap[unit]
    if not cache or not category then return end
    if unit == "pet" then
        cache.exists = self:ReadUnitValue(unit, "exists", UnitExists, unit) and 1 / 255 or 0
        self:UpdateStateBlock(category, "存在")
        return
    end

    if Fuyutsui:ReadUnitValue(unit, "exists", UnitExists, unit) then
        if not (boss and boss[unit]) then
            cache.unit = GetUnitIdentityIndex(unit) / 255
        end
        cache.attackable = Fuyutsui:ReadUnitValue(unit, "attackable", UnitCanAttack, "player", unit)
        cache.assistable = Fuyutsui:ReadUnitValue(unit, "assistable", UnitCanAssist, "player", unit)
        cache.deadOrGhost = Fuyutsui:ReadUnitValue(unit, "deadOrGhost", UnitIsDeadOrGhost, unit)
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
        if UnitExists("targettarget") then
            target.targetUnit = GetUnitIdentityIndex("targettarget") / 255
        else
            target.targetUnit = 0
        end
        self:UpdateStateBlock("目标", "的目标单位")
    end
    self:UpdateStateBlock(category, "可攻击")
    self:UpdateStateBlock(category, "可协助")
    self:UpdateStateBlock(category, "存活")
end

function Fuyutsui:RefreshUnitIdentityState(unit)
    return self:WithUnitSample(unit, RefreshUnitIdentityPixels, unit)
end

function Fuyutsui:RefreshUnitReactionState(unit)
    self:RefreshUnitIdentityState(unit)
end

local function RefreshUnitRangePixels(self, unit)
    local cache = GetUnitState(unit)
    local category = unitZHMap[unit]
    if not cache or not category then return end
    local minRange, maxRange = self:GetUnitRangeBounds(unit)
    cache.minRange = minRange
    cache.maxRange = maxRange
    self:RefreshUnitIdentityState(unit)
    self:UpdateStateBlock(category, "距离")
end

function Fuyutsui:RefreshUnitRangeState(unit)
    return self:WithUnitSample(unit, RefreshUnitRangePixels, unit)
end

local function RefreshUnitCastPixels(self, unit)
    local cache = GetUnitState(unit)
    local category = unitZHMap[unit]
    if not cache or not category then return end
    self:UpdateStateBlock(category, "施法技能")
    if not Fuyutsui:ReadUnitValue(unit, "exists", UnitExists, unit) then return end

    if cache.casting then
        self:UpdateStateBlock(category, "施法(倒计时)")
        self:UpdateStateBlock(category, "施法(正计时)")
        self:UpdateStateBlock(category, "施法可打断")
    end
    if cache.channeling or cache.empowering then
        self:UpdateStateBlock(category, "引导")
        self:UpdateStateBlock(category, "引导可打断")
    end
end

function Fuyutsui:RefreshUnitCastStateBlocks(unit)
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
    elseif (stateField == "channeling" or stateField == "empowering")
        and not cache.channeling and not cache.empowering then
        self:UpdateStateBlock(category, "引导")
        self:UpdateStateBlock(category, "引导可打断")
    end
end

function Fuyutsui:ClearUnitCastStateBlocks(unit, stateField)
    return self:WithUnitSample(unit, ClearUnitCastPixels, unit, stateField)
end

function Fuyutsui:RefreshUnitDeathState(unit)
    self:RefreshUnitIdentityState(unit)
end

function Fuyutsui:RefreshUnitHealthState(unit)
    local cache = GetUnitState(unit)
    local category = unitZHMap[unit]
    if not cache or not category then return end
    if not Fuyutsui:ReadUnitValue(unit, "exists", UnitExists, unit) then
        cache.healthPercent = 0
        self:UpdateStateBlock(category, "生命值")
        return
    end
    local healthPercent = Fuyutsui:ReadUnitValue(unit, "healthColor", UnitHealthPercent, unit, false, self.curve100)
    ---@diagnostic disable-next-line: param-type-mismatch
    local _, _, b = healthPercent:GetRGB()
    cache.healthPercent = b
    self:UpdateStateBlock(category, "生命值")
end

function Fuyutsui:RefreshUnitPowerState(unit)
    local category = unitZHMap[unit]
    if not category then return end
    self:UpdateStateBlock(category, "能量值")
end

local function RefreshUnitPixels(self, unit)
    self:ResetTrackedUnitCastState(unit)
    -- 切换单位时可能错过读条开始事件，按当前时长对象恢复标记，继续逐帧刷新。
    local cache = GetUnitState(unit)
    if cache and Fuyutsui:ReadUnitValue(unit, "exists", UnitExists, unit) then
        cache.casting = Fuyutsui:ReadUnitValue(unit, "castingDuration", UnitCastingDuration, unit) ~= nil
        cache.empowering = Fuyutsui:ReadUnitValue(unit, "empowerDuration", UnitEmpoweredChannelDuration, unit) ~= nil
        cache.channeling = not cache.empowering and Fuyutsui:ReadUnitValue(unit, "channelDuration", UnitChannelDuration, unit) ~= nil
        self:RefreshUnitCastStateBlocks(unit)
    end
    self:RefreshUnitReactionState(unit)
    self:RefreshUnitDeathState(unit)
    self:RefreshUnitHealthState(unit)
    self:RefreshUnitPowerState(unit)
end

function Fuyutsui:RefreshUnitState(unit)
    self:InvalidateUnitCache(unit)
    return self:WithUnitSample(unit, RefreshUnitPixels, unit)
end

-- 目标包装
function Fuyutsui:RefreshTargetReactionState()
    self:RefreshUnitReactionState("target")
end

function Fuyutsui:RefreshTargetRangeState()
    self:RefreshUnitRangeState("target")
end

function Fuyutsui:RefreshTargetDeathState()
    self:RefreshUnitDeathState("target")
end

function Fuyutsui:RefreshTargetHealthState()
    self:RefreshUnitHealthState("target")
end

function Fuyutsui:RefreshTargetPowerState()
    self:RefreshUnitPowerState("target")
end

function Fuyutsui:RefreshTargetState()
    self:RefreshUnitState("target")
end

-- 焦点包装
function Fuyutsui:RefreshFocusReactionState()
    self:RefreshUnitReactionState("focus")
end

function Fuyutsui:RefreshFocusRangeState()
    self:RefreshUnitRangeState("focus")
end

function Fuyutsui:RefreshFocusDeathState()
    self:RefreshUnitDeathState("focus")
end

function Fuyutsui:RefreshFocusHealthState()
    self:RefreshUnitHealthState("focus")
end

function Fuyutsui:RefreshFocusPowerState()
    self:RefreshUnitPowerState("focus")
end

function Fuyutsui:RefreshFocusState()
    self:RefreshUnitState("focus")
end

-- 鼠标指向包装
function Fuyutsui:RefreshMouseoverReactionState()
    self:RefreshUnitReactionState("mouseover")
end

function Fuyutsui:RefreshMouseoverRangeState()
    self:RefreshUnitRangeState("mouseover")
end

function Fuyutsui:RefreshMouseoverDeathState()
    self:RefreshUnitDeathState("mouseover")
end

function Fuyutsui:RefreshMouseoverHealthState()
    self:RefreshUnitHealthState("mouseover")
end

function Fuyutsui:RefreshMouseoverPowerState()
    self:RefreshUnitPowerState("mouseover")
end

function Fuyutsui:RefreshMouseoverState()
    self:RefreshUnitState("mouseover")
end
