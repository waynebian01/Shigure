local addon, ns = ...

local EvaluateColorFromBoolean = C_CurveUtil.EvaluateColorFromBoolean
local UnitExists = UnitExists
local UnitHealth = UnitHealth
local UnitHealthMax = UnitHealthMax
local UnitGetIncomingHeals = UnitGetIncomingHeals
local UnitGetTotalHealAbsorbs = UnitGetTotalHealAbsorbs
local UnitClass = UnitClass
local UnitIsDeadOrGhost = UnitIsDeadOrGhost
local UnitCanAssist = UnitCanAssist
local UnitIsUnit = UnitIsUnit
local UnitInRange = UnitInRange
local UnitGroupRolesAssigned = UnitGroupRolesAssigned
local UnitGUID = UnitGUID
local GetUnitName = GetUnitName
local IsInRaid = IsInRaid
local GetNumSubgroupMembers = GetNumSubgroupMembers
local GetNumGroupMembers = GetNumGroupMembers
local pcall = pcall
local pairs = pairs
local mathMax = math.max
local tableInsert = table.insert

local roleMap = Yonaguni.roleMap
local raidTokens = Yonaguni.unitTokens.raid
local partyTokens = Yonaguni.unitTokens.party
local ColorValue0 = CreateColor(0, 0, 0, 1)
local ColorValue1 = CreateColor(0, 0, 1 / 255, 1)
local roleColors = {}
for role, value in pairs(roleMap) do roleColors[role] = CreateColor(0, 0, value / 255, 1) end
local unknownRoleColor = CreateColor(0, 0, 5 / 255, 1)
local updateIndex = 1
local GROUP_MAX_MEMBERS = 40

local GROUP_HEALTH_FIELD_SPEC = {
    health = { offset = 1, api = UnitHealth },
    healthMax = { offset = 2, api = UnitHealthMax },
    incomingHeals = { offset = 3, api = UnitGetIncomingHeals },
    healAbsorbs = { offset = 4, api = UnitGetTotalHealAbsorbs },
}
local GROUP_HEALTH_FIELDS = {
    { name = "health", offset = 1, api = UnitHealth },
    { name = "healthMax", offset = 2, api = UnitHealthMax },
    { name = "incomingHeals", offset = 3, api = UnitGetIncomingHeals },
    { name = "healAbsorbs", offset = 4, api = UnitGetTotalHealAbsorbs },
}

function Yonaguni:IterateGroupMembers(reversed, forceParty)
    local isRaid = not forceParty and IsInRaid()
    local tokens = isRaid and raidTokens or partyTokens
    local numGroupMembers = isRaid and GetNumGroupMembers() or GetNumSubgroupMembers()
    local i = reversed and numGroupMembers or (isRaid and 1 or 0)
    return function()
        local ret
        if i == 0 and not isRaid then
            ret = "player"
        elseif i <= numGroupMembers and i > 0 then
            ret = tokens[i]
        end
        i = i + (reversed and -1 or 1)
        return ret
    end
end

function Yonaguni:RefreshGroupMemberHealthField(unit, fieldName)
    local groups = self.blocks and self.blocks.groups
    local obj = self.group[unit]
    local spec = GROUP_HEALTH_FIELD_SPEC[fieldName]
    if not groups or not groups[fieldName] or not obj or not spec then return end
    local value = 0
    local api = spec.api
    if api and UnitExists(unit) then
        local ok, raw = pcall(api, unit)
        if ok then value = raw end
    end
    self:SetGroupHealthCell(obj.index, spec.offset, value)
end

function Yonaguni:RefreshGroupMemberHealth(unit)
    local groups = self.blocks and self.blocks.groups
    local obj = self.group[unit]
    if not groups or not obj then return end
    local exists = UnitExists(unit)
    local slot = obj.index
    for i = 1, #GROUP_HEALTH_FIELDS do
        local spec = GROUP_HEALTH_FIELDS[i]
        if groups[spec.name] then
            local value = 0
            local api = spec.api
            if exists and api then
                local ok, raw = pcall(api, unit)
                if ok then value = raw end
            end
            self:SetGroupHealthCell(slot, spec.offset, value)
        end
    end
end

function Yonaguni:RefreshGroupMemberClass(unit)
    local groups = self.blocks and self.blocks.groups
    local obj = self.group[unit]
    if not groups or not groups.class or not obj then return end
    local index = groups.start + (obj.index - 1) * groups.num + groups.class
    local _, _, classId = UnitClass(unit)
    self:SetGroupTexture(index, (classId or 0) / 255)
end

function Yonaguni:RefreshGroupMemberAssistable(unit)
    local groups = self.blocks and self.blocks.groups
    local obj = self.group[unit]
    if not groups or not groups.assistable or not obj then return end
    local index = groups.start + (obj.index - 1) * groups.num + groups.assistable
    if not obj.inSight then
        self:SetGroupTexture(index, 0)
        return
    end
    local color = EvaluateColorFromBoolean(obj.canAssist, ColorValue1, ColorValue0)
    local _, _, b = color:GetRGB()
    self:SetGroupTexture(index, b)
end

function Yonaguni:RefreshGroupMemberValidity(unit)
    local obj = self.group[unit]
    if not obj then return end
    obj.valid = not obj.isDead and obj.canAssist and obj.inSight
    self:RefreshGroupMemberAssistable(unit)
end

function Yonaguni:RefreshNextGroupMemberState()
    local blocks = self.blocks
    local group = self.group
    local groupList = self.groupList
    if not blocks or not blocks.groups or not blocks.groups.role then return end
    local numUnits = #groupList
    if numUnits < 1 then
        updateIndex = 1
        return
    end

    if updateIndex < 1 or updateIndex > numUnits then
        updateIndex = 1
    end

    local unit = groupList[updateIndex]
    local obj = unit and group[unit] or nil
    if not obj then
        updateIndex = 1
        return
    end

    local index = blocks.groups.start + (obj.index - 1) * blocks.groups.num + blocks.groups.role
    obj.isDead = UnitIsDeadOrGhost(unit)
    obj.canAssist = UnitCanAssist("player", unit)
    obj.valid = not obj.isDead and obj.canAssist and obj.inSight
    if obj.valid then
        local inRange = UnitIsUnit(unit, "player") and true or UnitInRange(unit)
        local trueValue = roleColors[obj.role] or unknownRoleColor
        local booleanValue = EvaluateColorFromBoolean(inRange, trueValue, ColorValue0)
        local _, _, b = booleanValue:GetRGB()
        self:SetGroupTexture(index, b)
    else
        self:SetGroupTexture(index, 0)
    end
    self:RefreshGroupMemberAssistable(unit)
    self:RefreshGroupMemberHealth(unit)

    updateIndex = updateIndex % numUnits + 1
end

--- source: "guid" | "health" | nil
function Yonaguni:RefreshGroupMemberDeath(unitOrGuid, source)
    local group = self.group
    if source == "guid" then
        for unit, data in pairs(group) do
            if data.GUID == unitOrGuid then
                data.isDead = true
                self:RefreshGroupMemberValidity(unit)
            end
        end
        return
    end

    local obj = group[unitOrGuid]
    if not obj then return end
    obj.isDead = UnitIsDeadOrGhost(unitOrGuid)
    self:RefreshGroupMemberValidity(unitOrGuid)
end

function Yonaguni:MarkGroupMemberTemporarilyOutOfSight(unit)
    local obj = self.group[unit]
    if not obj then return end
    obj.inSight = false
    if obj.inSightTimer then
        obj.inSightTimer:Cancel()
        obj.inSightTimer = nil
    end
    obj.inSightTimer = C_Timer.NewTimer(1.5, function()
        obj.inSight = true
        obj.inSightTimer = nil
        Yonaguni:RefreshGroupMemberValidity(unit)
    end)
    self:RefreshGroupMemberValidity(unit)
end

function Yonaguni:ClearGroupStateBlocks()
    local blocks = self.blocks
    local groups = blocks and blocks.groups or nil
    if self.ClearGroupHealthSlots then
        self:ClearGroupHealthSlots()
    end
    if not groups or not groups.start or not groups.num then
        return
    end

    local startIndex = mathMax(1, groups.start + 1)
    local endIndex = groups.start + GROUP_MAX_MEMBERS * groups.num
    for index = startIndex, endIndex do
        self:SetGroupTexture(index, 0)
    end
    for slot = 1, GROUP_MAX_MEMBERS do
        for offset in pairs(groups.aura or {}) do
            self:ClearGroupTexture(groups.start + (slot - 1) * groups.num + offset)
        end
        for _, debuff in pairs(groups.debuffs or {}) do
            if debuff.remainingDuration then self:ClearGroupTexture(groups.start + (slot - 1) * groups.num + debuff.remainingDuration) end
            if debuff.totalDurationTime then self:ClearGroupTexture(groups.start + (slot - 1) * groups.num + debuff.totalDurationTime) end
            if debuff.icon then
                local iconIndex = groups.start + (slot - 1) * groups.num + debuff.icon
                self:ClearGroupTexture(iconIndex)
                self:ClearGroupTexture(iconIndex + 1)
            end
        end
    end
end

function Yonaguni:RebuildGroupRoster()
    self:ResetUnitCache()
    self:ClearGroupStateBlocks()
    updateIndex = 1
    self.group = {}
    self.groupList = {}
    local group = self.group
    local groupList = self.groupList
    local i = 1
    for unit in self:IterateGroupMembers() do
        tableInsert(groupList, unit)
        local role = UnitGroupRolesAssigned(unit)
        if unit == "player" then
            role = self.state.specRole
        end
        group[unit] = {
            index = i,
            name = GetUnitName(unit, true),
            GUID = UnitGUID(unit),
            role = role,
            isDead = UnitIsDeadOrGhost(unit),
            canAssist = UnitCanAssist("player", unit),
            inSight = true,
            inSightTimer = nil,
        }
        self:RefreshGroupMemberValidity(unit)
        self:RefreshGroupMemberHealth(unit)
        self:RefreshGroupMemberClass(unit)
        i = i + 1
    end
    if self.RefreshGroupAuraContainers then
        self:RefreshGroupAuraContainers()
    end
    if self.RefreshGroupHealthBarVisibility then
        self:RefreshGroupHealthBarVisibility()
    end
end
