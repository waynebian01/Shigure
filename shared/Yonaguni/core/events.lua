local addon, ns = ...

local isSec = issecretvalue
local GetTime = GetTime
local UnitIsDeadOrGhost = UnitIsDeadOrGhost
local UnitCastingInfo = UnitCastingInfo
local UnitChannelInfo = UnitChannelInfo
local type = type
local pairs = pairs
local tonumber = tonumber
local mathMax = math.max
local mathMin = math.min
local mathCeil = math.ceil

local state = Yonaguni.state
local playerCountdownTicker = nil
local playerCountdownRemaining = 0

local COMBAT_UNIT_REFRESH_ORDER = {
    "target",
    "focus",
    "mouseover",
    "boss1",
    "boss2",
    "boss3",
    "boss4",
    "boss5",
}
local TRACKED_IDENTITY_UNITS = {
    target = true,
    focus = true,
    mouseover = true,
    boss1 = true,
    boss2 = true,
    boss3 = true,
    boss4 = true,
    boss5 = true,
}
local NAMEPLATE_UNIT_SET = {}
for i = 1, #Yonaguni.unitTokens.nameplate do
    NAMEPLATE_UNIT_SET[Yonaguni.unitTokens.nameplate[i]] = true
end

local UNIT_TO_HEALTH_CATEGORY = {
    player = "状态",
    target = "目标",
    focus = "焦点",
    mouseover = "鼠标",
    pet = "宠物",
    boss1 = "首领1",
    boss2 = "首领2",
    boss3 = "首领3",
    boss4 = "首领4",
    boss5 = "首领5",
}

local function SyncPlayerCountdownPixel()
    state.playerCountdown = mathMin(255, playerCountdownRemaining) / 255
    Yonaguni:UpdateStateBlock("特殊", "倒数")
end

function Yonaguni:StopPlayerCountdown()
    if playerCountdownTicker then
        playerCountdownTicker:Cancel()
        playerCountdownTicker = nil
    end
    playerCountdownRemaining = 0
    SyncPlayerCountdownPixel()
end

function Yonaguni:StartPlayerCountdown(timeRemaining)
    if playerCountdownTicker then
        playerCountdownTicker:Cancel()
        playerCountdownTicker = nil
    end

    if isSec(timeRemaining) then
        playerCountdownRemaining = 0
        SyncPlayerCountdownPixel()
        return
    end

    playerCountdownRemaining = mathMax(0, mathCeil(tonumber(timeRemaining) or 0))
    SyncPlayerCountdownPixel()
    if playerCountdownRemaining == 0 then return end

    playerCountdownTicker = C_Timer.NewTicker(1, function()
        playerCountdownRemaining = mathMax(0, playerCountdownRemaining - 1)
        SyncPlayerCountdownPixel()
        if playerCountdownRemaining == 0 then
            playerCountdownTicker:Cancel()
            playerCountdownTicker = nil
        end
    end)
end

function Yonaguni:START_PLAYER_COUNTDOWN(_, initiatedBy, timeRemaining, totalTime, informChat, initiatedByName)
    self:StartPlayerCountdown(timeRemaining)
end

function Yonaguni:CANCEL_PLAYER_COUNTDOWN(_, initiatedBy, informChat, initiatedByName)
    self:StopPlayerCountdown()
end

function Yonaguni:RefreshZoneState()
    self:RefreshPlayerMapState()
end

function Yonaguni:ZONE_CHANGED()
    self:RefreshZoneState()
end

function Yonaguni:ZONE_CHANGED_INDOORS()
    self:RefreshZoneState()
end

function Yonaguni:ZONE_CHANGED_NEW_AREA()
    self:RefreshZoneState()
end

function Yonaguni:PLAYER_ENTERING_WORLD()
    if self.isForever and self.ResetSwingTimers then
        self:ResetSwingTimers()
    end
    state.encounterStartTime = nil
    self:RefreshEncounterDuration()
    if self.isRetail then
        state.mythicPlusStopped = false
        self:RefreshMythicPlusState()
    end
    self:RefreshOverrideSpells()
    self:RefreshPlayerMapState()
    if self.isRetail then
        self:UpdateReaverGlaive(204157)
        self:UpdateHeroTalent()
    end
    self:CacheCollectedMountSpells()
    if self.isRetail then
        self:RefreshChargedComboPoints()
    end
    self:RefreshEquippedItems()
    self:UpdateEquippedItemEnchants()
    if self.RefreshTotems then
        self:RefreshTotems()
    end
    if self.RefreshPlayerStats then
        self:RefreshPlayerStats()
    end
    if self.isRetail and self.SyncEncounterTimeline then
        self:SyncEncounterTimeline()
    end
    if self.RefreshTraits then
        self:RefreshTraits()
    end
    C_Timer.After(2, function()
        self:RefreshAllPlayerPowers()
        self:RebuildGroupRoster()
        self:LoadPlayerMacros()
        self:RefreshEquippedItems()
        self:UpdateEquippedItemEnchants()
        if self.RefreshTraits then
            self:RefreshTraits()
        end
    end)
end

function Yonaguni:CHALLENGE_MODE_START()
    state.mythicPlusStopped = false
    self:RefreshMythicPlusState()
end

function Yonaguni:CHALLENGE_MODE_COMPLETED()
    -- 事件发生时接口可能仍返回旧数据，锁定零值直到下一次开本或进入世界。
    state.mythicPlusStopped = true
    self:RefreshMythicPlusState()
end

function Yonaguni:CHALLENGE_MODE_RESET()
    self:CHALLENGE_MODE_COMPLETED()
end

local traitsRefreshTimer = nil

local function RefreshTraitsNow(self)
    self:RefreshTalents()
    if self.isRetail then
        self:UpdateHeroTalent()
    end
    if self.RefreshTraits then
        self:RefreshTraits()
    end
end

-- 切换天赋/双专精时事件当帧不扫描，延后 0.5 秒触发一次（连续事件合并为单次）。
local function ScheduleTraitsRefresh(self)
    if traitsRefreshTimer and traitsRefreshTimer.Cancel then
        traitsRefreshTimer:Cancel()
        traitsRefreshTimer = nil
    end
    if not (C_Timer and C_Timer.NewTimer) then
        RefreshTraitsNow(self)
        return
    end
    traitsRefreshTimer = C_Timer.NewTimer(0.5, function()
        traitsRefreshTimer = nil
        RefreshTraitsNow(self)
    end)
end

function Yonaguni:PLAYER_TALENT_UPDATE()
    self:RebuildSpecializationState()
    self:RebuildGroupRoster()
    if self.isRetail then
        self:RefreshChargedComboPoints()
    end
end

function Yonaguni:PLAYER_SPECIALIZATION_CHANGED(_, unit)
    if unit and unit ~= "player" then return end
    ScheduleTraitsRefresh(self)
end

function Yonaguni:ACTIVE_TALENT_GROUP_CHANGED()
    ScheduleTraitsRefresh(self)
end

function Yonaguni:ACTIVE_COMBAT_CONFIG_CHANGED()
    ScheduleTraitsRefresh(self)
end

function Yonaguni:TRAIT_CONFIG_UPDATED()
    ScheduleTraitsRefresh(self)
end

function Yonaguni:TRAIT_TREE_CHANGED()
    ScheduleTraitsRefresh(self)
end

function Yonaguni:TRAIT_CONFIG_LIST_UPDATED()
    ScheduleTraitsRefresh(self)
end

function Yonaguni:RefreshPlayerDeathState()
    self.state.isDead = UnitIsDeadOrGhost("player")
    self:UpdateStateBlock("状态", "死亡")
end

function Yonaguni:PLAYER_DEAD()
    if self.isForever and self.ResetSwingTimers then
        self:ResetSwingTimers()
    end
    self:RefreshPlayerDeathState()
end

function Yonaguni:PLAYER_ALIVE()
    self:RefreshPlayerDeathState()
end

function Yonaguni:PLAYER_UNGHOST()
    self:RefreshPlayerDeathState()
end

function Yonaguni:PLAYER_MOUNT_DISPLAY_CHANGED()
    self:RefreshPlayerMountedState()
end

function Yonaguni:UNIT_PET(_, unit)
    if unit == "player" then
        self:RefreshPlayerPetState()
        self:UpdateSpellKnown()
    end
end

local function RefreshCombatUnit(self, unit)
    self:RefreshUnitIdentityState(unit)
    self:RefreshUnitHealthState(unit)
    self:RefreshUnitPowerState(unit)
    self:RefreshUnitRangeState(unit)
end

--- 进入战斗时立即重写所有可作为目标的单位像素，避免等待后续事件或 0.2 秒轮询。
--- 这里不调用 RefreshUnitState，防止仅因进入战斗而清空正在进行的施法缓存。
function Yonaguni:RefreshCombatUnitPixels()
    for i = 1, #COMBAT_UNIT_REFRESH_ORDER do
        local unit = COMBAT_UNIT_REFRESH_ORDER[i]
        self:WithUnitSample(unit, RefreshCombatUnit, unit)
    end

    self:UpdateUnitAuraContainer("target")
    self:UpdateUnitAuraContainer("focus")

    if self.RefreshNameplatePixels then
        self:RefreshNameplatePixels()
    end
end

function Yonaguni:PLAYER_REGEN_DISABLED()
    state.combat = true
    state.combatStartTime = GetTime()
    self:RefreshPlayerCombatDuration()
    self:RefreshCombatUnitPixels()
end

function Yonaguni:PLAYER_REGEN_ENABLED()
    self:RefreshTargetReactionState()
    state.combat = false
    self:RefreshPlayerCombatDuration()
end

function Yonaguni:PLAYER_STARTED_MOVING()
    self:SetPlayerMoving(true)
end

function Yonaguni:PLAYER_STOPPED_MOVING()
    self:SetPlayerMoving(false)
end

function Yonaguni:UNIT_SPELLCAST_SENT(_, unitTarget, targetName, castGUID, spellID)
    if unitTarget ~= "player" then return end
    if not isSec(targetName) then
        for unit, data in pairs(self.group) do
            if data.name == targetName then
                state.castTargetUnit = unit
                state.castTargetIndex = data.index / 255
                break
            end
        end
    end
end

local function SetUnitCastState(self, unit, stateField, isActive)
    if NAMEPLATE_UNIT_SET[unit] then
        self:RefreshNameplateCastPixel(unit)
        return true
    end
    if not self:SetTrackedUnitCastState(unit, stateField, isActive) then return false end
    if isActive then
        if unit ~= "player" then self:RefreshUnitCastStateBlocks(unit) end
        return true
    end

    if unit == "player" then
        if stateField == "casting" then
            self:RefreshPlayerCastingStateBlocks()
        elseif stateField == "channeling" then
            self:RefreshPlayerChannelStateBlock()
        elseif self.isRetail and stateField == "empowering" then
            self:RefreshPlayerEmpowerStateBlocks()
        end
    else
        self:ClearUnitCastStateBlocks(unit, stateField)
    end
    return true
end

local function ClearPlayerCastTarget(self)
    state.castTargetUnit = nil
    state.castTargetIndex = 0
    self:SetPlayerCastingSpell(0)
end

function Yonaguni:UNIT_SPELLCAST_START(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "casting", true)
    if unitTarget == "player" then
        self:SetPlayerCastingSpell(spellID)
        self:SetMountSpellCasting(spellID, true)
    end
end

function Yonaguni:UNIT_SPELLCAST_STOP(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "casting", false)
    if unitTarget == "player" then
        ClearPlayerCastTarget(self)
        self:SetMountSpellCasting(spellID, false)
    end
end

function Yonaguni:UNIT_SPELLCAST_INTERRUPTED(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "casting", false)
    if unitTarget == "player" then
        ClearPlayerCastTarget(self)
        self:SetMountSpellCasting(spellID, false)
    end
end

function Yonaguni:UNIT_SPELLCAST_FAILED(_, unitTarget, castGUID, spellID, castBarID)
    if unitTarget ~= "player" then return end
    -- 失败的瞬发请求不能清除另一条仍在进行的读条或引导。
    if not UnitCastingInfo("player") and not UnitChannelInfo("player") then
        SetUnitCastState(self, unitTarget, "casting", false)
        ClearPlayerCastTarget(self)
    end
end

function Yonaguni:UNIT_SPELLCAST_CHANNEL_START(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "channeling", true)
    if unitTarget == "player" then
        self:SetPlayerCastingSpell(spellID)
    end
end

function Yonaguni:UNIT_SPELLCAST_CHANNEL_STOP(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "channeling", false)
    if unitTarget == "player" then
        ClearPlayerCastTarget(self)
    end
end

function Yonaguni:UNIT_SPELLCAST_EMPOWER_START(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "empowering", true)
    if unitTarget == "player" then
        self:SetPlayerCastingSpell(spellID)
    end
end

function Yonaguni:UNIT_SPELLCAST_EMPOWER_STOP(_, unitTarget, castGUID, spellID, complete, interruptedBy, castBarID)
    SetUnitCastState(self, unitTarget, "empowering", false)
    if unitTarget == "player" then
        ClearPlayerCastTarget(self)
    end
end

function Yonaguni:UNIT_SPELLCAST_SUCCEEDED(_, unitTarget, castGUID, spellID, castBarID)
    if unitTarget ~= "player" or isSec(spellID) then return end
    if self.isForever and self.RecordEagleCast then
        self:RecordEagleCast(spellID)
    end
    self:RefreshDrinkStatus(spellID)
    self:UpdateInsertSpellBySuccess(spellID)
    self:UpdateInsertItemBySuccess(spellID)
    self:PreviousSkill(spellID)
    if self.isRetail then
        self:UpdateActiveTotemRemainingTime(spellID)
        self:UpdateUnseenBladeCount(spellID)
        if spellID == 384255 or spellID == 200749 then
            self:ClearAllYonaguniBars()
            C_Timer.After(1, function()
                self:RebuildSpecializationState()
            end)
        end
    end
end

function Yonaguni:SPELL_UPDATE_COOLDOWN(_, spellID, baseSpellID)
    if isSec(spellID) then return end

    if spellID == 25771 then
        self:UpdatePlayerForbearance()
    end
    if self.isRetail then
        self:RecordKnightSpellState(spellID)
        self:UpdateBoilingPoint(spellID) -- 沸点
    end
end

function Yonaguni:ITEM_COUNT_CHANGED()
    self:UpdateItemCooldown()
end

function Yonaguni:PLAYERBANKSLOTS_CHANGED()
    self:UpdateItemCooldown()
end

function Yonaguni:BAG_UPDATE()
    self:UpdateItemCooldown()
end

function Yonaguni:PLAYER_EQUIPMENT_CHANGED(_, equipmentSlot)
    self:RefreshEquippedItems(equipmentSlot)
    self:UpdateEquippedItemCooldowns(equipmentSlot)
    if equipmentSlot == 16 or equipmentSlot == 17 then
        self:UpdateEquippedItemEnchants()
    end
    self:UpdateItemCooldown()
end

function Yonaguni:GET_ITEM_INFO_RECEIVED(_, itemID, success)
    if success and not isSec(itemID) and type(itemID) == "number" then
        self:RefreshEquippedItemByItemID(itemID)
    end
end

function Yonaguni:PLAYER_TOTEM_UPDATE(_, slot)
    if self.RefreshTotems then
        self:RefreshTotems(slot)
    end
end

function Yonaguni:UNIT_STATS(_, unit)
    if unit == "player" and self.RefreshPlayerStats then
        self:RefreshPlayerStats()
    end
end

function Yonaguni:COMBAT_RATING_UPDATE()
    if self.RefreshPlayerStats then
        self:RefreshPlayerStats()
    end
end

function Yonaguni:MASTERY_UPDATE()
    if self.RefreshPlayerStats then
        self:RefreshPlayerStats()
    end
end

function Yonaguni:UNIT_ATTACK_POWER(_, unit)
    if unit == "player" and self.RefreshPlayerStats then
        self:RefreshPlayerStats()
    end
end

function Yonaguni:UNIT_ATTACK_SPEED(_, unit)
    if unit == "player" and self.RefreshPlayerStats then
        self:RefreshPlayerStats()
    end
end

function Yonaguni:UNIT_DAMAGE(_, unit)
    if unit == "player" and self.RefreshPlayerStats then
        self:RefreshPlayerStats()
    end
end

local function RefreshUnitIdentityIfTracked(self, unit)
    if not TRACKED_IDENTITY_UNITS[unit] then return end
    local needs = self.pixelUpdateNeeds
    if not needs or needs.identity[unit] then
        self:RefreshUnitIdentityState(unit)
    end
end

-- 单位关系、死亡或复活变化只按触发单位定向更新身份状态，不清空施法缓存。
function Yonaguni:UNIT_FLAGS(_, unit)
    RefreshUnitIdentityIfTracked(self, unit)
end

function Yonaguni:UNIT_FACTION(_, unit)
    RefreshUnitIdentityIfTracked(self, unit)
end

function Yonaguni:RefreshTrackedUnitIdentityStates()
    local needs = self.pixelUpdateNeeds
    for i = 1, #COMBAT_UNIT_REFRESH_ORDER do
        local unit = COMBAT_UNIT_REFRESH_ORDER[i]
        if not needs or needs.identity[unit] then
            self:RefreshUnitIdentityState(unit)
        end
    end
end

function Yonaguni:UNIT_HEALTH(_, unit)
    RefreshUnitIdentityIfTracked(self, unit)
    if self.group[unit] then
        self:RefreshGroupMemberHealthField(unit, "health")
        self:RefreshGroupMemberDeath(unit, "health")
    end
    if unit == "player" then
        self:UpdatePlayerHealth()
        if self.isRetail then
            self:UpdatePlayerStagger()
        end
    elseif unit == "target" then
        self:RefreshTargetHealthState()
    elseif unit == "focus" then
        self:RefreshFocusHealthState()
    elseif unit == "mouseover" then
        self:RefreshMouseoverHealthState()
    elseif unit == "pet" or self:IsBossUnit(unit) then
        self:RefreshUnitHealthState(unit)
    end
    local healthCategory = UNIT_TO_HEALTH_CATEGORY[unit]
    if healthCategory then
        self:UpdateStateBlock(healthCategory, "当前生命值")
    end
end

function Yonaguni:UNIT_MAXHEALTH(_, unit)
    if self.group[unit] then
        self:RefreshGroupMemberHealthField(unit, "healthMax")
        self:RefreshGroupMemberDeath(unit, "health")
    end
    if unit == "player" then
        self:UpdatePlayerHealth()
    elseif unit == "target" then
        self:RefreshTargetHealthState()
    elseif unit == "focus" then
        self:RefreshFocusHealthState()
    elseif unit == "mouseover" then
        self:RefreshMouseoverHealthState()
    elseif unit == "pet" or self:IsBossUnit(unit) then
        self:RefreshUnitHealthState(unit)
    end
    local healthCategory = UNIT_TO_HEALTH_CATEGORY[unit]
    if healthCategory then
        self:UpdateStateBlock(healthCategory, "最大生命值")
    end
end

function Yonaguni:UNIT_HEAL_ABSORB_AMOUNT_CHANGED(_, unit)
    if unit == "player" then
        self:UpdatePlayerHealth()
    end
    if self.group[unit] then
        self:RefreshGroupMemberHealthField(unit, "healAbsorbs")
    end
    local healthCategory = UNIT_TO_HEALTH_CATEGORY[unit]
    if healthCategory then
        self:UpdateStateBlock(healthCategory, "治疗吸收")
    end
end

function Yonaguni:UNIT_HEAL_PREDICTION(_, unit)
    if unit == "player" then
        self:UpdatePlayerHealth()
    end
    if self.group[unit] then
        self:RefreshGroupMemberHealthField(unit, "incomingHeals")
    end
    local healthCategory = UNIT_TO_HEALTH_CATEGORY[unit]
    if healthCategory then
        self:UpdateStateBlock(healthCategory, "治疗预估")
    end
end

function Yonaguni:UNIT_POWER_FREQUENT(_, unit, powerType)
    if unit == "player" then
        self:UpdatePlayerPower(powerType)
        if self.isRetail and powerType == "COMBO_POINTS" then
            C_Timer.After(0, function()
                self:RefreshChargedComboPoints()
            end)
        end
        return
    end

    self:RefreshUnitPowerState(unit)
end

function Yonaguni:UNIT_MAXPOWER(_, unit)
    self:RefreshUnitPowerState(unit)
end

function Yonaguni:UNIT_POWER_POINT_CHARGE(_, unit)
    if unit ~= "player" then return end
    C_Timer.After(0, function()
        self:RefreshChargedComboPoints()
    end)
end

function Yonaguni:SPELL_UPDATE_ICON(_, spellID)
    self:RefreshOverrideSpells()
    if self.isRetail then
        if isSec(spellID) then return end
        self:UpdateReaverGlaive(spellID)
        self:UpdateHeroicStrike(spellID)
    end
end

local rosterTimer
function Yonaguni:GROUP_ROSTER_UPDATE()
    state.castTargetUnit = nil
    if rosterTimer then
        rosterTimer:Cancel()
    end
    rosterTimer = C_Timer.NewTimer(1, function()
        self:RebuildGroupRoster()
        self:RefreshGroupCountState()
        self:RefreshGroupTypeState()
        rosterTimer = nil
    end)
end

function Yonaguni:UNIT_DIED(_, unitGUID)
    self:RefreshTrackedUnitIdentityStates()
    if not isSec(unitGUID) then
        self:RefreshGroupMemberDeath(unitGUID, "guid")
    end
end

function Yonaguni:UI_ERROR_MESSAGE(_, errorType, message)
    if isSec(message) then return end
    if message == "目标不在视野中" then
        self:MarkGroupMemberTemporarilyOutOfSight(state.castTargetUnit)
    elseif self.isForever and message == "你必须位于目标背后。" and self.MarkNotBehindTarget then
        self:MarkNotBehindTarget()
    end
end

function Yonaguni:SPELLS_CHANGED()
    self:RefreshOverrideSpells()
end

function Yonaguni:UNIT_TARGET(_, unit)
    if unit == "target" and (not self.pixelUpdateNeeds or self.pixelUpdateNeeds.identity.target) then
        self:RefreshUnitIdentityState("target")
    elseif NAMEPLATE_UNIT_SET[unit] and self.RefreshNameplateTargetPixel then
        self:RefreshNameplateTargetPixel(unit)
    end
end

function Yonaguni:PLAYER_TARGET_CHANGED()
    self:RefreshTargetState()
    self:UpdatePlayerPower("COMBO_POINTS")
    if self.isForever then
        self:UpdateStateBlock("目标", "NPCID")
    end
    self:UpdateUnitAuraContainer("target")
    if self.RefreshNameplateUnitMappings then
        self:RefreshNameplateUnitMappings()
    end
end

function Yonaguni:PLAYER_FOCUS_CHANGED()
    self:RefreshFocusState()
    self:UpdateUnitAuraContainer("focus")
    if self.RefreshNameplateUnitMappings then
        self:RefreshNameplateUnitMappings()
    end
end

function Yonaguni:UPDATE_MOUSEOVER_UNIT()
    self:RefreshMouseoverState()
end

--- 过场/影片结束后重绑 spellId 过滤（槽位否则会落到排序第一的光环）
function Yonaguni:CINEMATIC_STOP()
    C_Timer.After(1, function()
        self:RebindAuraSpellFilters()
    end)
end

function Yonaguni:STOP_MOVIE()
    C_Timer.After(1, function()
        self:RebindAuraSpellFilters()
    end)
end

function Yonaguni:NAME_PLATE_UNIT_ADDED(_, unit)
    -- 同一 token 可以代表新单位；不以 GUID 或秘密值比较判断是否重用。
    self:ClearNameplatePixelSlot(unit)
    if self.RefreshNameplatePixels then
        self:RefreshNameplatePixels()
    end
    self:RefreshTargetReactionState()
    self:RefreshBossReactionAndRangeStates()
end

function Yonaguni:NAME_PLATE_UNIT_REMOVED(_, unit)
    if self.ClearNameplatePixelSlot then
        self:ClearNameplatePixelSlot(unit)
    end
    if self.RefreshNameplateUnitMappings then
        self:RefreshNameplateUnitMappings()
    end
    self:RefreshTargetReactionState()
end

function Yonaguni:UNIT_THREAT_SITUATION_UPDATE(_, unitTarget)
    -- 玩家或姓名板仇恨变化时立即更新；常规轮询继续负责刷新全部槽位。
    if unitTarget == "player" or NAMEPLATE_UNIT_SET[unitTarget] then
        self:RefreshNameplatePixels()
    end
end

function Yonaguni:RefreshShapeshiftAndMountStates()
    self:RefreshShapeshiftFormState()
    self:RefreshPlayerMountedState()
end

function Yonaguni:UPDATE_SHAPESHIFT_FORM()
    self:RefreshShapeshiftAndMountStates()
end

function Yonaguni:UPDATE_SHAPESHIFT_FORMS()
    self:RefreshShapeshiftAndMountStates()
end

function Yonaguni:ENCOUNTER_START(_, encounterID, encounterName, difficultyID, groupSize)
    state.encounterStartTime = GetTime()
    self:RefreshEncounterDuration()
    self:SetEncounterState(encounterID, difficultyID)
    self:RefreshBossAuraContainers()
    if self.isRetail and self.SyncEncounterTimeline then
        self:SyncEncounterTimeline()
    end
end

function Yonaguni:ENCOUNTER_END(_, encounterID, encounterName, difficultyID, groupSize, success)
    state.encounterStartTime = nil
    self:RefreshEncounterDuration()
    self:SetEncounterState(0, 0)
    self:RefreshBossAuraContainers()
    if self.isRetail and self.SyncEncounterTimeline then
        self:SyncEncounterTimeline()
    end
end

function Yonaguni:INSTANCE_ENCOUNTER_ENGAGE_UNIT()
    self:RefreshBossUnitStates()
    self:RefreshBossAuraContainers()
end

function Yonaguni:LOSS_OF_CONTROL_ADDED()
    self:RefreshLossOfControlState()
end

function Yonaguni:LOSS_OF_CONTROL_UPDATE()
    self:RefreshLossOfControlState()
end
