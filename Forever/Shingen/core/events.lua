local addon, ns = ...

local isSec = issecretvalue

local state = Shingen.state
local playerCountdownTicker = nil
local playerCountdownRemaining = 0
local swingDeadlines = {}
local eagleDeadlines = { 0, 0 }
local behindTargetTimer = nil

function Shingen:GetEaglePixels()
    local now = GetTime()
    local first = math.max(0, eagleDeadlines[1] - now)
    local second = math.max(0, eagleDeadlines[2] - now)
    local count = (first > 0 and 1 or 0) + (second > 0 and 1 or 0)
    return count / 255, math.max(first, second) / 25.5
end

function Shingen:GetSwingRemainingPixel(swingType)
    local deadline = swingDeadlines[swingType]
    if not deadline then return 0 end
    return math.min(25.5, math.max(0, deadline - GetTime())) / 25.5
end

function Shingen:PLAYER_SWING(_, duration, swingType)
    if isSec(duration) or isSec(swingType) then return end
    if type(duration) ~= "number" or duration ~= duration or duration <= 0 or duration == math.huge then return end
    if swingType ~= 0 and swingType ~= 1 and swingType ~= 2 then return end
    swingDeadlines[swingType] = GetTime() + duration
end

function Shingen:PLAYER_LEAVE_COMBAT()
    swingDeadlines[0], swingDeadlines[1] = nil, nil
end

function Shingen:STOP_AUTOREPEAT_SPELL()
    swingDeadlines[2] = nil
end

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

local HEALTH_RGB_CATEGORIES = {
    { "状态", "" },
    { "目标", "目标" },
    { "焦点", "焦点" },
    { "鼠标", "鼠标" },
    { "宠物", "宠物" },
    { "首领1", "首领1" },
    { "首领2", "首领2" },
    { "首领3", "首领3" },
    { "首领4", "首领4" },
    { "首领5", "首领5" },
}

local HEALTH_RGB_FIELD_NAMES = {
    "当前生命值",
    "最大生命值",
    "治疗预估",
    "治疗吸收",
}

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

-- 配置切换后一次性生成轮询需求；事件维护的基础状态仍沿用原路径。
function Shingen:RebuildPixelUpdateNeeds()
    local fields = self.blocks and self.blocks.state or {}
    local needs = { identity = {}, casts = {} }
    local function Any(prefix, names)
        for _, name in ipairs(names) do if fields[prefix .. name] then return true end end
        return false
    end
    for unit, category in pairs({ target = "目标", focus = "焦点", mouseover = "鼠标",
        boss1 = "首领1", boss2 = "首领2", boss3 = "首领3", boss4 = "首领4", boss5 = "首领5" }) do
        needs.identity[unit] = Any(category, { "单位", "可攻击", "可协助", "存活" })
            or (unit == "target" and fields["目标的目标单位"] ~= nil)
        needs.casts[unit] = Any(category, { "施法技能", "施法(倒计时)", "施法(正计时)",
            "施法可打断", "引导", "引导可打断" })
    end
    needs.playerCast = Any("", { "施法(正计时)", "施法(倒计时)", "引导", "蓄力", "蓄力层数" })
    needs.assistant = fields["一键辅助"] ~= nil
    needs.runes = fields["符文"] ~= nil
    needs.mythicPlus = Any("", { "大秘境层数", "大秘境时间(分)", "大秘境时间(秒)" })
    needs.encounterDuration = Any("", { "首领战时间(分)", "首领战时间(秒)" })
    needs.knights = fields["天启骑士数量"] ~= nil
    needs.combatDuration = Any("", { "战斗时间", "战斗计时(秒)", "战斗计时(分)" })
    needs.weaponEnchant = Any("", { "主手临时附魔", "副手临时附魔" })
    local equipped = self.blocks and self.blocks.equippedItems
    needs.equippedItemEnchant = equipped ~= nil
        and ((equipped[16] and equipped[16].enchantInfo ~= nil)
            or (equipped[17] and equipped[17].enchantInfo ~= nil))
    needs.powerRegen = false
    for name in pairs(fields) do
        if name:match("基础恢复$") or name:match("施法恢复$") then
            needs.powerRegen = true; break
        end
    end
    local rawValueFields = {}
    for _, entry in ipairs(HEALTH_RGB_CATEGORIES) do
        local category, prefix = entry[1], entry[2]
        for _, fieldName in ipairs(HEALTH_RGB_FIELD_NAMES) do
            if fields[prefix .. fieldName] then
                rawValueFields[#rawValueFields + 1] = { category, fieldName }
            end
        end
    end
    for _, fieldName in ipairs({ "当前法力值", "最大法力值" }) do
        if fields[fieldName] then
            rawValueFields[#rawValueFields + 1] = { "能量", fieldName }
        end
    end
    needs.rawValueFields = rawValueFields
    self.pixelUpdateNeeds = needs
end

function Shingen:RefreshRawValueStateBlocks()
    local list = self.pixelUpdateNeeds and self.pixelUpdateNeeds.rawValueFields
    if not list then return end
    for i = 1, #list do
        local item = list[i]
        self:UpdateStateBlock(item[1], item[2])
    end
end

local function SyncPlayerCountdownPixel()
    state.playerCountdown = math.min(255, playerCountdownRemaining) / 255
    Shingen:UpdateStateBlock("特殊", "倒数")
end

function Shingen:StopPlayerCountdown()
    if playerCountdownTicker then
        playerCountdownTicker:Cancel()
        playerCountdownTicker = nil
    end
    playerCountdownRemaining = 0
    SyncPlayerCountdownPixel()
end

function Shingen:StartPlayerCountdown(timeRemaining)
    if playerCountdownTicker then
        playerCountdownTicker:Cancel()
        playerCountdownTicker = nil
    end

    if isSec(timeRemaining) then
        playerCountdownRemaining = 0
        SyncPlayerCountdownPixel()
        return
    end

    playerCountdownRemaining = math.max(0, math.ceil(tonumber(timeRemaining) or 0))
    SyncPlayerCountdownPixel()
    if playerCountdownRemaining == 0 then return end

    playerCountdownTicker = C_Timer.NewTicker(1, function()
        playerCountdownRemaining = math.max(0, playerCountdownRemaining - 1)
        SyncPlayerCountdownPixel()
        if playerCountdownRemaining == 0 then
            playerCountdownTicker:Cancel()
            playerCountdownTicker = nil
        end
    end)
end

function Shingen:START_PLAYER_COUNTDOWN(_, initiatedBy, timeRemaining, totalTime, informChat, initiatedByName)
    self:StartPlayerCountdown(timeRemaining)
end

function Shingen:CANCEL_PLAYER_COUNTDOWN(_, initiatedBy, informChat, initiatedByName)
    self:StopPlayerCountdown()
end

function Shingen:RefreshZoneState()
    self:RefreshPlayerMapState()
    state.mapInfo = C_Map.GetMapInfo(state.mapID)
    state.subzone = GetSubZoneText()
    if GetBindLocation() == state.subzone then
        print("欢迎回家!")
    end
end

function Shingen:ZONE_CHANGED()
    self:RefreshZoneState()
end

function Shingen:ZONE_CHANGED_INDOORS()
    self:RefreshZoneState()
end

function Shingen:ZONE_CHANGED_NEW_AREA()
    self:RefreshZoneState()
end

function Shingen:PLAYER_ENTERING_WORLD()
    wipe(swingDeadlines)
    state.encounterStartTime = nil
    self:RefreshEncounterDuration()
    state.mythicPlusStopped = false
    self:RefreshMythicPlusState()
    self:RefreshOverrideSpells()
    self:RefreshPlayerMapState()
    self:CacheCollectedMountSpells()
    self:RefreshChargedComboPoints()
    self:RefreshEquippedItems()
    self:UpdateEquippedItemEnchants()
    self:RefreshTraits()
    C_Timer.After(2, function()
        self:RefreshAllPlayerPowers()
        self:RebuildGroupRoster()
        self:LoadPlayerMacros()
        self:RefreshEquippedItems()
        self:UpdateEquippedItemEnchants()
        self:RefreshTraits()
    end)
end

function Shingen:CHALLENGE_MODE_START()
    state.mythicPlusStopped = false
    self:RefreshMythicPlusState()
end

function Shingen:CHALLENGE_MODE_COMPLETED()
    -- 事件发生时接口可能仍返回旧数据，锁定零值直到下一次开本或进入世界。
    state.mythicPlusStopped = true
    self:RefreshMythicPlusState()
end

function Shingen:CHALLENGE_MODE_RESET()
    self:CHALLENGE_MODE_COMPLETED()
end

function Shingen:PLAYER_TALENT_UPDATE()
    self:RebuildSpecializationState()
    self:RebuildGroupRoster()
    self:RefreshChargedComboPoints()
end

function Shingen:TRAIT_CONFIG_UPDATED()
    self:RefreshTalents()
    self:RefreshTraits()
end

function Shingen:TRAIT_TREE_CHANGED()
    self:RefreshTalents()
    self:RefreshTraits()
end

function Shingen:RefreshPlayerDeathAndValidity()
    self.state.isDead = UnitIsDeadOrGhost("player")
    self:RefreshPlayerValidity()
end

function Shingen:PLAYER_DEAD()
    wipe(swingDeadlines)
    self:RefreshPlayerDeathAndValidity()
end

function Shingen:PLAYER_ALIVE()
    self:RefreshPlayerDeathAndValidity()
end

function Shingen:PLAYER_UNGHOST()
    self:RefreshPlayerDeathAndValidity()
end

function Shingen:PLAYER_MOUNT_DISPLAY_CHANGED()
    self:RefreshPlayerMountedState()
end

function Shingen:UNIT_PET(_, unit)
    if unit == "player" then
        self:RefreshPlayerPetState()
        self:UpdateSpellKnown()
    end
end

--- 进入战斗时立即重写所有可作为目标的单位像素，避免等待后续事件或 0.2 秒轮询。
--- 这里不调用 RefreshUnitState，防止仅因进入战斗而清空正在进行的施法缓存。
function Shingen:RefreshCombatUnitPixels()
    for _, unit in ipairs(COMBAT_UNIT_REFRESH_ORDER) do
        self:RefreshUnitReactionState(unit)
        self:RefreshUnitDeathState(unit)
        self:RefreshUnitHealthState(unit)
        self:RefreshUnitPowerState(unit)
        self:RefreshUnitRangeState(unit)
    end

    self:UpdateUnitAuraContainer("target")
    self:UpdateUnitAuraContainer("focus")

    if self.RefreshNameplatePixels then
        self:RefreshNameplatePixels()
    end
end

function Shingen:PLAYER_REGEN_DISABLED()
    state.combat = true
    state.combatStartTime = GetTime()
    self:RefreshPlayerCombatDuration()
    self:RefreshCombatUnitPixels()
end

function Shingen:PLAYER_REGEN_ENABLED()
    self:RefreshTargetReactionState()
    state.combat = false
    self:RefreshPlayerCombatDuration()
end

function Shingen:PLAYER_STARTED_MOVING()
    self:SetPlayerMoving(true)
end

function Shingen:PLAYER_STOPPED_MOVING()
    self:SetPlayerMoving(false)
end

function Shingen:UNIT_SPELLCAST_SENT(_, unitTarget, targetName, castGUID, spellID)
    if unitTarget ~= "player" then return end
    if not isSec(targetName) then
        for unit, data in pairs(self.group) do
            if data.name == targetName then
                state.castTargetUnit = unit
                state.castTargetName = targetName
                state.castTargetIndex = data.index / 255
                break
            end
        end
    end
end

local function SetUnitCastState(self, unit, stateField, isActive)
    if type(unit) == "string" and unit:match("^nameplate%d+$") then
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
        elseif stateField == "empowering" then
            self:RefreshPlayerEmpowerStateBlocks()
        end
    else
        self:ClearUnitCastStateBlocks(unit, stateField)
    end
    return true
end

local function ClearPlayerCastTarget(self)
    state.castTargetUnit = nil
    state.castTargetName = nil
    state.castTargetIndex = 0
    self:SetPlayerCastingSpell(0)
end

function Shingen:UNIT_SPELLCAST_START(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "casting", true)
    if unitTarget == "player" then
        self:SetPlayerCastingSpell(spellID)
        self:SetMountSpellCasting(spellID, true)
    end
end

function Shingen:UNIT_SPELLCAST_STOP(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "casting", false)
    if unitTarget == "player" then
        ClearPlayerCastTarget(self)
        self:SetMountSpellCasting(spellID, false)
    end
end

function Shingen:UNIT_SPELLCAST_INTERRUPTED(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "casting", false)
    if unitTarget == "player" then
        ClearPlayerCastTarget(self)
        self:SetMountSpellCasting(spellID, false)
    end
end

function Shingen:UNIT_SPELLCAST_CHANNEL_START(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "channeling", true)
    if unitTarget == "player" then
        state.channelingSpellID = spellID
        self:SetPlayerCastingSpell(spellID)
    end
end

function Shingen:UNIT_SPELLCAST_FAILED(_, unitTarget, castGUID, spellID, castBarID)
    if unitTarget ~= "player" then return end
    -- 失败的瞬发请求不能清除另一条仍在进行的读条或引导。
    if not UnitCastingInfo("player") and not UnitChannelInfo("player") then
        SetUnitCastState(self, unitTarget, "casting", false)
        ClearPlayerCastTarget(self)
    end
end

function Shingen:UNIT_SPELLCAST_CHANNEL_STOP(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "channeling", false)
    if unitTarget == "player" then
        state.channelingSpellID = nil
        ClearPlayerCastTarget(self)
    end
end

function Shingen:UNIT_SPELLCAST_EMPOWER_START(_, unitTarget, castGUID, spellID, castBarID)
    SetUnitCastState(self, unitTarget, "empowering", true)
    if unitTarget == "player" then
        state.empoweringSpellID = spellID
        self:SetPlayerCastingSpell(spellID)
    end
end

function Shingen:UNIT_SPELLCAST_EMPOWER_STOP(_, unitTarget, castGUID, spellID, complete, interruptedBy, castBarID)
    SetUnitCastState(self, unitTarget, "empowering", false)
    if unitTarget == "player" then
        state.empoweringSpellID = nil
        ClearPlayerCastTarget(self)
    end
end

function Shingen:UNIT_SPELLCAST_SUCCEEDED(_, unitTarget, castGUID, spellID, castBarID)
    if unitTarget ~= "player" or isSec(spellID) then return end
    if spellID == 1293241 then
        local index = eagleDeadlines[1] <= eagleDeadlines[2] and 1 or 2
        eagleDeadlines[index] = GetTime() + 18
        self:UpdateStateBlock("特殊", "雄鹰数量")
        self:UpdateStateBlock("特殊", "雄鹰时间")
    end
    self:RefreshDrinkStatus(spellID)
    self:UpdateInsertSpellBySuccess(spellID)
    self:UpdateInsertItemBySuccess(spellID)
    self:PreviousSkill(spellID)
end

function Shingen:SPELL_UPDATE_COOLDOWN(_, spellID, baseSpellID)
    if issecretvalue(spellID) then return end
    -- print(spellID, baseSpellID, C_Spell.GetSpellLink(spellID))
    if spellID == 25771 then
        self:UpdatePlayerForbearance()
    end
end

function Shingen:ITEM_COUNT_CHANGED()
    self:UpdateItemCooldown()
end

function Shingen:PLAYERBANKSLOTS_CHANGED()
    self:UpdateItemCooldown()
end

function Shingen:BAG_UPDATE()
    self:UpdateItemCooldown()
end

function Shingen:PLAYER_EQUIPMENT_CHANGED(_, equipmentSlot)
    self:RefreshEquippedItems(equipmentSlot)
    self:UpdateEquippedItemCooldowns(equipmentSlot)
    if equipmentSlot == 16 or equipmentSlot == 17 then
        self:UpdateEquippedItemEnchants()
    end
    self:UpdateItemCooldown()
end

function Shingen:GET_ITEM_INFO_RECEIVED(_, itemID, success)
    if success and not isSec(itemID) and type(itemID) == "number" then
        self:RefreshEquippedItemByItemID(itemID)
    end
end

-- 单位关系、死亡或复活变化只更新身份状态，不清空施法缓存。
function Shingen:UNIT_FLAGS(_, unit)
    self:RefreshTrackedUnitIdentityStates()
end

function Shingen:UNIT_FACTION(_, unit)
    self:RefreshTrackedUnitIdentityStates()
end

function Shingen:RefreshTrackedUnitIdentityStates()
    for _, unit in ipairs(COMBAT_UNIT_REFRESH_ORDER) do
        if not self.pixelUpdateNeeds or self.pixelUpdateNeeds.identity[unit] then
            self:RefreshUnitIdentityState(unit)
        end
    end
end

function Shingen:UNIT_HEALTH(_, unit)
    self:RefreshUnitIdentityState(unit)
    if unit == "player" then
        self:UpdatePlayerHealth()
        self:UpdatePlayerStagger()
    end
    if self.group[unit] then
        self:RefreshGroupMemberHealthField(unit, "health")
        self:RefreshGroupMemberDeath(unit, "health")
    end
    if unit == "target" then
        self:RefreshTargetHealthState()
    end
    if unit == "focus" then
        self:RefreshFocusHealthState()
    end
    if unit == "mouseover" then
        self:RefreshMouseoverHealthState()
    end
    if unit == "pet" then
        self:RefreshUnitHealthState(unit)
    end
    if self:IsBossUnit(unit) then
        self:RefreshUnitHealthState(unit)
    end
    local healthCategory = UNIT_TO_HEALTH_CATEGORY[unit]
    if healthCategory then
        self:UpdateStateBlock(healthCategory, "当前生命值")
    end
end

function Shingen:UNIT_MAXHEALTH(_, unit)
    if unit == "player" then
        self:UpdatePlayerHealth()
    end
    if self.group[unit] then
        self:RefreshGroupMemberHealthField(unit, "healthMax")
        self:RefreshGroupMemberDeath(unit, "health")
    end
    if unit == "mouseover" then
        self:RefreshMouseoverHealthState()
    end
    if unit == "pet" then
        self:RefreshUnitHealthState(unit)
    end
    if self:IsBossUnit(unit) then
        self:RefreshUnitHealthState(unit)
    end
    local healthCategory = UNIT_TO_HEALTH_CATEGORY[unit]
    if healthCategory then
        self:UpdateStateBlock(healthCategory, "最大生命值")
    end
end

function Shingen:UNIT_HEAL_ABSORB_AMOUNT_CHANGED(_, unit)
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

function Shingen:UNIT_HEAL_PREDICTION(_, unit)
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

function Shingen:UNIT_POWER_UPDATE(_, unit, powerType)
    if unit == "player" then
        self:UpdatePlayerPower(powerType)
        if powerType == "COMBO_POINTS" then
            C_Timer.After(0, function()
                self:RefreshChargedComboPoints()
            end)
        end
        return
    end

    self:RefreshUnitPowerState(unit)
end

function Shingen:UNIT_MAXPOWER(_, unit)
    self:RefreshUnitPowerState(unit)
end

function Shingen:UNIT_POWER_POINT_CHARGE(_, unit)
    if unit ~= "player" then return end
    C_Timer.After(0, function()
        self:RefreshChargedComboPoints()
    end)
end

function Shingen:SPELL_UPDATE_USES(_, spellID, baseSpellID)
end

function Shingen:SPELL_UPDATE_ICON(_, spellID)
    self:RefreshOverrideSpells()
    if issecretvalue(spellID) then return end
end

local rosterTimer
function Shingen:GROUP_ROSTER_UPDATE()
    state.castTargetName, state.castTargetUnit = nil, nil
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

function Shingen:UNIT_DIED(_, unitGUID)
    self:RefreshTrackedUnitIdentityStates()
    if not isSec(unitGUID) then
        self:RefreshGroupMemberDeath(unitGUID, "guid")
    end
end

function Shingen:SPELL_RANGE_CHECK_UPDATE()
end

function Shingen:ACTION_RANGE_CHECK_UPDATE(_, slot, isInRange, checksRange)
end

function Shingen:MarkNotBehindTarget()
    state.behindTarget = false
    if behindTargetTimer then
        behindTargetTimer:Cancel()
        behindTargetTimer = nil
    end
    behindTargetTimer = C_Timer.NewTimer(1, function()
        state.behindTarget = true
        behindTargetTimer = nil
        Shingen:UpdateStateBlock("特殊", "在背后")
    end)
    self:UpdateStateBlock("特殊", "在背后")
end

function Shingen:UI_ERROR_MESSAGE(_, errorType, message)
    if isSec(message) then return end
    if message == "目标不在视野中" then
        self:MarkGroupMemberTemporarilyOutOfSight(state.castTargetUnit)
    elseif message == "你必须位于目标背后。" then
        self:MarkNotBehindTarget()
    end
end

function Shingen:UPDATE_BINDINGS()
    self:ReadKeybindings()
end

function Shingen:SPELLS_CHANGED()
    self:RefreshOverrideSpells()
    self:ReadKeybindings()
end

function Shingen:ACTIONBAR_SHOWGRID()
    self:ReadKeybindings()
end

function Shingen:ACTIONBAR_HIDEGRID()
    self:ReadKeybindings()
end

function Shingen:UNIT_TARGET(_, unit)
    if unit == "target" and (not self.pixelUpdateNeeds or self.pixelUpdateNeeds.identity.target) then
        self:RefreshUnitIdentityState("target")
    end
end

function Shingen:PLAYER_TARGET_CHANGED()
    self:RefreshTargetState()
    self:UpdateStateBlock("目标", "NPCID")
    self:UpdateUnitAuraContainer("target")
    if self.RefreshNameplateUnitMappings then
        self:RefreshNameplateUnitMappings()
    end
end

function Shingen:PLAYER_FOCUS_CHANGED()
    self:RefreshFocusState()
    self:UpdateUnitAuraContainer("focus")
    if self.RefreshNameplateUnitMappings then
        self:RefreshNameplateUnitMappings()
    end
end

function Shingen:UPDATE_MOUSEOVER_UNIT()
    self:RefreshMouseoverState()
end

--- 过场/影片结束后重绑 spellId 过滤（槽位否则会落到排序第一的光环）
function Shingen:CINEMATIC_STOP()
    C_Timer.After(1, function()
        self:RebindAuraSpellFilters()
    end)
end

function Shingen:STOP_MOVIE()
    C_Timer.After(1, function()
        self:RebindAuraSpellFilters()
    end)
end

function Shingen:NAME_PLATE_UNIT_ADDED(_, unit)
    -- 同一 token 可以代表新单位；不以 GUID 或秘密值比较判断是否重用。
    self:ClearNameplatePixelSlot(unit)
    if self.RefreshNameplatePixels then
        self:RefreshNameplatePixels()
    end
    self:RefreshTargetReactionState()
    self:RefreshBossReactionAndRangeStates()
end

function Shingen:NAME_PLATE_UNIT_REMOVED(_, unit)
    if self.ClearNameplatePixelSlot then
        self:ClearNameplatePixelSlot(unit)
    end
    if self.RefreshNameplateUnitMappings then
        self:RefreshNameplateUnitMappings()
    end
    self:RefreshTargetReactionState()
end

function Shingen:UNIT_THREAT_SITUATION_UPDATE(_, unitTarget)
    -- 玩家或姓名板仇恨变化时立即更新；常规轮询继续负责刷新全部槽位。
    if unitTarget == "player" or (type(unitTarget) == "string" and unitTarget:match("^nameplate%d+$")) then
        self:RefreshNameplatePixels()
    end
end

function Shingen:RefreshShapeshiftAndMountStates()
    self:RefreshShapeshiftFormState()
    self:RefreshPlayerMountedState()
end

function Shingen:UPDATE_SHAPESHIFT_FORM()
    self:RefreshShapeshiftAndMountStates()
end

function Shingen:UPDATE_SHAPESHIFT_FORMS()
    self:RefreshShapeshiftAndMountStates()
end

function Shingen:ENCOUNTER_START(_, encounterID, encounterName, difficultyID, groupSize)
    state.encounterStartTime = GetTime()
    self:RefreshEncounterDuration()
    self:SetEncounterState(encounterID, difficultyID)
    self:RefreshBossAuraContainers()
end

function Shingen:ENCOUNTER_END(_, encounterID, encounterName, difficultyID, groupSize, success)
    state.encounterStartTime = nil
    self:RefreshEncounterDuration()
    self:SetEncounterState(0, 0)
    self:RefreshBossAuraContainers()
end

function Shingen:INSTANCE_ENCOUNTER_ENGAGE_UNIT()
    self:RefreshBossUnitStates()
    self:RefreshBossAuraContainers()
end

function Shingen:ENCOUNTER_TIMELINE_EVENT_ADDED(_, eventInfo)
end

function Shingen:ENCOUNTER_TIMELINE_EVENT_REMOVED(_, eventID)
end

function Shingen:ENCOUNTER_TIMELINE_EVENT_STATE_CHANGED(_, eventID)
end

function Shingen:StartFrameUpdates()
    if not self.updateFrame then
        self.updateFrame = CreateFrame("Frame")
    end
    local parent = self
    self.updateFrame:SetScript("OnUpdate", function(frame, elapsed)
        parent:OnUpdate(elapsed)
    end)
end

Shingen.timeElapsed = 0
Shingen.timeElapsed1 = 0

local updateErrorTimes = {}
local UPDATE_ERROR_THROTTLE_SECONDS = 10

local function RunUpdateSafely(self, methodName, ...)
    local needs = self.pixelUpdateNeeds
    if needs then
        if methodName == "RefreshPlayerCastStateBlocks" and not needs.playerCast then return end
        if methodName == "RefreshUnitCastStateBlocks" and not needs.casts[select(1, ...)] then return end
    end
    local method = self[methodName]
    if type(method) ~= "function" then return end

    local success, errorMessage = pcall(method, self, ...)
    if success then return end

    local errorKey = methodName
    local context = select(1, ...)
    if type(context) == "string" then
        errorKey = methodName .. "(" .. context .. ")"
    end

    local now = GetTime()
    local lastErrorTime = updateErrorTimes[errorKey]
    if not lastErrorTime or now - lastErrorTime >= UPDATE_ERROR_THROTTLE_SECONDS then
        updateErrorTimes[errorKey] = now
        print("Shingen OnUpdate error [" .. errorKey .. "]: " .. tostring(errorMessage))
    end
end

function Shingen:OnUpdate(elapsed)
    RunUpdateSafely(self, "UpdateStateBlock", "特殊", "雄鹰数量")
    RunUpdateSafely(self, "UpdateStateBlock", "特殊", "雄鹰时间")
    RunUpdateSafely(self, "RefreshNextGroupMemberState")
    RunUpdateSafely(self, "UpdateStateBlock", "状态", "公共冷却")
    RunUpdateSafely(self, "UpdateStateBlock", "状态", "公共冷却max")
    RunUpdateSafely(self, "UpdateStateBlock", "状态", "主手攻击剩余时间")
    RunUpdateSafely(self, "UpdateStateBlock", "状态", "副手攻击剩余时间")
    RunUpdateSafely(self, "UpdateStateBlock", "状态", "自动射击剩余时间")

    self.timeElapsed = self.timeElapsed + elapsed
    if self.timeElapsed > 0.2 then
        RunUpdateSafely(self, "RefreshTrackedUnitIdentityStates")
        RunUpdateSafely(self, "UpdateSpellCooldown")
        if not self.pixelUpdateNeeds or self.pixelUpdateNeeds.powerRegen then
            RunUpdateSafely(self, "RefreshPlayerPowerRegen")
        end
        RunUpdateSafely(self, "RefreshTalents")
        RunUpdateSafely(self, "RefreshOverrideSpells")
        RunUpdateSafely(self, "RefreshCurrentSpells")
        RunUpdateSafely(self, "RefreshCreatureTypePixel")
        RunUpdateSafely(self, "UpdateStateBlock", "状态", "等级")
        RunUpdateSafely(self, "UpdateStateBlock", "状态", "自动射击")
        RunUpdateSafely(self, "UpdateStateBlock", "状态", "自动攻击")
        RunUpdateSafely(self, "UpdateStateBlock", "目标", "NPCID")
        if self.pixelUpdateNeeds and #self.pixelUpdateNeeds.rawValueFields > 0 then
            RunUpdateSafely(self, "RefreshRawValueStateBlocks")
        end
        if not self.pixelUpdateNeeds or self.pixelUpdateNeeds.assistant then
            RunUpdateSafely(self, "RefreshAssistedCombatSuggestion")
        end
        if not self.pixelUpdateNeeds or self.pixelUpdateNeeds.runes then
            RunUpdateSafely(self, "UpdateRune")
        end
        RunUpdateSafely(self, "RefreshTargetRangeState")
        RunUpdateSafely(self, "RefreshFocusRangeState")
        RunUpdateSafely(self, "RefreshMouseoverRangeState")

        RunUpdateSafely(self, "RefreshNameplatePixels")
        RunUpdateSafely(self, "UpdateItemCooldown")
        self.timeElapsed = 0
    end

    self.timeElapsed1 = self.timeElapsed1 + elapsed
    if self.timeElapsed1 >= 1 then
        if not self.pixelUpdateNeeds or self.pixelUpdateNeeds.weaponEnchant then
            RunUpdateSafely(self, "UpdateStateBlock", "特殊", "主手临时附魔")
            RunUpdateSafely(self, "UpdateStateBlock", "特殊", "副手临时附魔")
        end
        if not self.pixelUpdateNeeds or self.pixelUpdateNeeds.equippedItemEnchant then
            RunUpdateSafely(self, "UpdateEquippedItemEnchants")
        end
        if not self.pixelUpdateNeeds or self.pixelUpdateNeeds.combatDuration then
            RunUpdateSafely(self, "RefreshPlayerCombatDuration")
        end
        if not self.pixelUpdateNeeds or self.pixelUpdateNeeds.encounterDuration then
            RunUpdateSafely(self, "RefreshEncounterDuration")
        end
        if not self.pixelUpdateNeeds or self.pixelUpdateNeeds.mythicPlus then
            RunUpdateSafely(self, "RefreshMythicPlusState")
        end
        self.timeElapsed1 = 0
    end

    RunUpdateSafely(self, "RefreshPlayerCastStateBlocks")
    RunUpdateSafely(self, "RefreshUnitCastStateBlocks", "target")
    RunUpdateSafely(self, "RefreshUnitCastStateBlocks", "focus")
    RunUpdateSafely(self, "RefreshUnitCastStateBlocks", "mouseover")
    RunUpdateSafely(self, "RefreshBossCastStateBlocks", RunUpdateSafely)
end
