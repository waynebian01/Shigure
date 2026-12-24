local addon, ns = ...

local IsSpellKnown = C_SpellBook and C_SpellBook.IsSpellKnown
local IsSpellInSpellBook = C_SpellBook and C_SpellBook.IsSpellInSpellBook
local GetTime = GetTime
local UnitPower = UnitPower
local UnitPowerPercent = UnitPowerPercent
local UnitHealthPercent = UnitHealthPercent
local UnitIsDeadOrGhost = UnitIsDeadOrGhost
local UnitAffectingCombat = UnitAffectingCombat
local GetShapeshiftFormID = GetShapeshiftFormID
local IsMounted = IsMounted
local GetRuneCount = GetRuneCount
local GetPowerRegenForPowerType = GetPowerRegenForPowerType
local isSec = issecretvalue
local pcall = pcall
local type = type
local pairs = pairs
local ipairs = ipairs
local wipe = wipe
local mathFloor = math.floor
local mathCeil = math.ceil
local mathMax = math.max
local mathMin = math.min

local state = Yonaguni.state
local EnumPowerType = Yonaguni.EnumPowerType
local spellsList = Yonaguni.spellsList

local CATS_POWER_STATE = { "能量", "状态" }
local CATS_CONFIG_STATE = { "配置开关", "状态" }
local CATS_RUNE = { "能量", "特殊", "状态" }
local CONFIG_STATE_NAMES = { "爆发开关", "次要爆发", "自定义模式", "爆发药水开关" }

local POWER_REGEN_FIELDS = {}
for powerType, name in pairs(Yonaguni.powerNameMap) do
    local powerId = EnumPowerType[powerType]
    if powerId ~= nil then
        POWER_REGEN_FIELDS[#POWER_REGEN_FIELDS + 1] = {
            powerId = powerId,
            baseKey = name .. "基础恢复",
            castingKey = name .. "施法恢复",
        }
    end
end

-- 以两格 RGB24 编码每秒速率的十分之一，秘密数值只交给原生曲线和字体。
local powerRegenScaleCurve = nil
local cachedRegenStateTable = nil
local cachedRegenEntries = {}

local function ClearPowerRegenPixel(self, index)
    self:ClearRgbSpellPixel(index)
    self:ClearNameplateTexture(index)
    self:ClearNameplateTexture(index + 1)
end

local function WritePowerRegen(self, index, value)
    if not index then return end
    if not isSec(value) then
        if type(value) ~= "number" or value ~= value then
            ClearPowerRegenPixel(self, index)
            return
        end
        self:ClearRgbSpellPixel(index)
        self:CreateNumberTexture(index, mathFloor(mathMax(0, mathMin(value, 1677721.5)) * 10))
        return
    end
    if not powerRegenScaleCurve and C_CurveUtil and C_CurveUtil.CreateCurve then
        local ok, curve = pcall(C_CurveUtil.CreateCurve)
        if ok and curve then
            curve:SetType(Enum.LuaCurveType.Linear)
            curve:AddPoint(0, 0)
            curve:AddPoint(1677721.5, 16777215)
            powerRegenScaleCurve = curve
        end
    end
    if not powerRegenScaleCurve then
        ClearPowerRegenPixel(self, index)
        return
    end
    local ok, encoded = pcall(powerRegenScaleCurve.Evaluate, powerRegenScaleCurve, value)
    if not ok or not self:RefreshRgbNumberPixel(index, encoded) then
        ClearPowerRegenPixel(self, index)
    end
end

function Yonaguni:RefreshPlayerPowerRegen()
    local fields = self.blocks and self.blocks.state
    if not fields then return end
    if cachedRegenStateTable ~= fields then
        cachedRegenStateTable = fields
        wipe(cachedRegenEntries)
        for i = 1, #POWER_REGEN_FIELDS do
            local def = POWER_REGEN_FIELDS[i]
            local baseIndex = fields[def.baseKey]
            local castingIndex = fields[def.castingKey]
            if baseIndex or castingIndex then
                cachedRegenEntries[#cachedRegenEntries + 1] = {
                    powerId = def.powerId,
                    baseIndex = baseIndex,
                    castingIndex = castingIndex,
                }
            end
        end
    end
    local getRegen = GetPowerRegenForPowerType
    for i = 1, #cachedRegenEntries do
        local entry = cachedRegenEntries[i]
        local ok, base, casting = false, nil, nil
        if type(getRegen) == "function" then
            ok, base, casting = pcall(getRegen, entry.powerId)
        end
        if not ok then base, casting = nil, nil end
        WritePowerRegen(self, entry.baseIndex, base)
        WritePowerRegen(self, entry.castingIndex, casting)
    end
end

local drinkStatusTimer = nil

function Yonaguni:InitializeCharacterState()
    self.db.char.level = UnitLevel("player")
    self.state.name = UnitName("player")
    self.state.GUID = UnitGUID("player")
    self.state.classColor = RAID_CLASS_COLORS[self.state.classFilename].colorStr
end

local function ApplySpecializationMetadata(self)
    if self.isRetail and C_SpecializationInfo and C_SpecializationInfo.GetSpecialization then
        self.state.specIndex = C_SpecializationInfo.GetSpecialization()
        local specID, specName, _, _, role = C_SpecializationInfo.GetSpecializationInfo(self.state.specIndex)
        self.state.specID = specID
        self.state.specName = specName
        self.state.specRole = role
    else
        -- Forever 只有职业。[1] 是现有像素协议/配置解析的固定内部槽位。
        self.state.specIndex = 1
        self.state.specID = 1
        self.state.specName = nil
        self.state.specRole = UnitGroupRolesAssigned("player") or "NONE"
    end
end

function Yonaguni:InitializeSpecializationState()
    ApplySpecializationMetadata(self)
    self.state.isDead = UnitIsDeadOrGhost("player")
    self.state.isChatOpen = false
    self.state.drinkStatus = false
    self.state.casting = false
    self.state.channeling = false
    self.state.empowering = false
    self.state.mountCasting = false
    self:LoadPlayerBlocks(self.state.specIndex)
    if self.isForever then
        self:SetPlayerCastingSpell(0)
    end
    self:UpdateSpellKnown()
    self:UpdateStateBlock("状态", "死亡")
    self:UpdateStateBlock("状态", "聊天输入")
    self:UpdateStateBlock("状态", "饮水")
    self:UpdateStateBlock("状态", "上马读条")
    self:RefreshPlayerMountedState()
    self:RefreshPlayerPetState()
    self:RebuildGroupRoster()
    -- 登录阶段其他插件可能稍后写入覆盖绑定；首次加载延后 5 秒，确保本插件最后绑定。
    C_Timer.After(5, function()
        self:LoadPlayerMacros()
    end)
    self:UpdateItemCooldown()
    self:UpdateStateBlock("状态", "职业")
    self:UpdateStateBlock("状态", "专精")
    self:UpdateStateBlock("特殊", "倒数")
    if self.isForever then
        self:UpdateStateBlock("特殊", "在背后")
    end
end

function Yonaguni:RebuildSpecializationState()
    self:ClearAllYonaguniBars()
    self:ClearAllTextures()
    ApplySpecializationMetadata(self)
    self:LoadPlayerBlocks(self.state.specIndex)
    self:UpdateSpellKnown()
    self:RefreshPlayerState()
    self:LoadPlayerMacros()
    self:UpdateStateBlock("状态", "职业")
    self:UpdateStateBlock("状态", "专精")
    self:UpdateStateBlock("特殊", "计时器")
    self:UpdateStateBlock("特殊", "循环计时器")
    self:UpdateStateBlock("特殊", "倒数")
    self:UpdateStateBlock("特殊", "战斗计时(秒)")
    self:UpdateStateBlock("特殊", "战斗计时(分)")
end

-- 地下城和团队副本使用各自的编号；地图输出原始界面地图 ID。
function Yonaguni:RefreshPlayerMapState()
    local _, instanceType, difficultyID, _, _, _, _, instanceID = GetInstanceInfo()
    state.dungeonIndex = instanceType == "party" and (self.dungeonIndex[instanceID] or 0) or 0
    state.raidIndex = instanceType == "raid" and (self.raidIndex[instanceID] or 0) or 0
    state.mapID = C_Map.GetBestMapForUnit("player") or 0
    state.instanceDifficultyID = instanceType ~= "none" and (difficultyID or 0) or 0
    self:UpdateStateBlock("区域", "地下城")
    self:UpdateStateBlock("区域", "团队副本")
    self:UpdateStateBlock("区域", "地图")
    self:UpdateStateBlock("区域", "副本难度")
end

-- 使用游戏的挑战计时器，登录/重载后也能恢复已用时间；不以本地登录时间起算。
local function GetMythicPlusElapsedSeconds()
    local timerType = Enum and Enum.WorldElapsedTimerTypes and Enum.WorldElapsedTimerTypes.ChallengeMode
        or LE_WORLD_ELAPSED_TIMER_TYPE_CHALLENGE_MODE
    if not timerType or not GetWorldElapsedTimers or not GetWorldElapsedTime then return 0 end

    for _, timerID in ipairs({ GetWorldElapsedTimers() }) do
        local _, elapsed, kind = GetWorldElapsedTime(timerID)
        if not issecretvalue(kind) and kind == timerType and not issecretvalue(elapsed) then
            return mathMax(0, mathFloor(tonumber(elapsed) or 0))
        end
    end
    return 0
end

function Yonaguni:RefreshMythicPlusState()
    if not self.isRetail then return end
    local level, elapsed = 0, 0
    local api = C_ChallengeMode
    if not state.mythicPlusStopped and api and api.IsChallengeModeActive and api.GetActiveKeystoneInfo then
        local active = api.IsChallengeModeActive()
        if not issecretvalue(active) and active then
            local activeLevel = api.GetActiveKeystoneInfo()
            if not issecretvalue(activeLevel) then
                level = mathMax(0, mathFloor(tonumber(activeLevel) or 0))
            end
            elapsed = GetMythicPlusElapsedSeconds()
        end
    end

    -- 三个字段各用一个蓝通道，秒数是分钟内的 0–59 秒。
    state.mythicPlusLevel = mathMin(255, level) / 255
    state.mythicPlusMinutes = mathMin(255, mathFloor(elapsed / 60)) / 255
    state.mythicPlusSeconds = (elapsed % 60) / 255
    self:UpdateStateBlock("区域", "大秘境层数")
    self:UpdateStateBlock("区域", "大秘境时间(分)")
    self:UpdateStateBlock("区域", "大秘境时间(秒)")
end

-- 首领战由事件计时；没有开始事件时输出零。
function Yonaguni:RefreshEncounterDuration()
    local elapsed = state.encounterStartTime and mathMax(0, mathFloor(GetTime() - state.encounterStartTime)) or 0
    state.encounterMinutes = mathMin(255, mathFloor(elapsed / 60)) / 255
    state.encounterSeconds = (elapsed % 60) / 255
    self:UpdateStateBlock("区域", "首领战时间(分)")
    self:UpdateStateBlock("区域", "首领战时间(秒)")
end

function Yonaguni:RefreshPlayerCombatState()
    state.combat = UnitAffectingCombat("player")
end

function Yonaguni:RefreshPlayerCombatDuration()
    if state.combat then
        if not state.combatStartTime then
            state.combatStartTime = GetTime()
        end
        local combatTime = GetTime() - state.combatStartTime
        if combatTime < 0 then
            combatTime = 0
        end
        state.combatTime = mathMin(255, mathCeil(combatTime)) / 255
        local elapsedSec = mathFloor(combatTime)
        state.combatTimerSec = ((elapsedSec % 60) + 1) / 255
        state.combatTimerMin = mathMin(255, mathFloor(elapsedSec / 60)) / 255
    else
        state.combatTime = 0
        state.combatTimerSec = 0
        state.combatTimerMin = 0
    end
    self:UpdateStateBlock("状态", "战斗时间")
    self:UpdateStateBlock("特殊", "战斗计时(秒)")
    self:UpdateStateBlock("特殊", "战斗计时(分)")
end

function Yonaguni:SetPlayerMoving(isMoving)
    state.drinkStatus = false
    self:UpdateStateBlock("状态", "饮水")
    state.moving = isMoving and 1 / 255 or 0
    self:UpdateStateBlock("状态", "移动")
end

local function RefreshPlayerCastingPixels(self)
    self:UpdateStateBlock("状态", "施法(正计时)")
    self:UpdateStateBlock("状态", "施法(倒计时)")
end

function Yonaguni:RefreshPlayerCastingStateBlocks()
    return self:WithUnitSample("player", RefreshPlayerCastingPixels)
end

local function RefreshPlayerChannelPixel(self)
    self:UpdateStateBlock("状态", "引导")
end

function Yonaguni:RefreshPlayerChannelStateBlock()
    return self:WithUnitSample("player", RefreshPlayerChannelPixel)
end

local function RefreshPlayerEmpowerPixels(self)
    self:UpdateStateBlock("状态", "蓄力")
    self:UpdateStateBlock("状态", "蓄力层数")
end

function Yonaguni:RefreshPlayerEmpowerStateBlocks()
    if not self.isRetail then return end
    return self:WithUnitSample("player", RefreshPlayerEmpowerPixels)
end

local function RefreshPlayerCastPixels(self)
    if state.casting then
        RefreshPlayerCastingPixels(self)
    end
    if state.channeling then
        RefreshPlayerChannelPixel(self)
    end
    if self.isRetail and state.empowering then
        RefreshPlayerEmpowerPixels(self)
    end
end

function Yonaguni:RefreshPlayerCastStateBlocks()
    if not (state.casting or state.channeling or (self.isRetail and state.empowering)) then return end
    return self:WithUnitSample("player", RefreshPlayerCastPixels)
end

function Yonaguni:UpdatePlayerHealth()
    local healthPercent = Yonaguni:ReadUnitValue("player", "predictedHealthColor", UnitHealthPercent, "player", true, self.curve100)
    ---@diagnostic disable-next-line: param-type-mismatch
    local _, _, b = healthPercent:GetRGB()
    state.healthPercent = b
    self:UpdateStateBlock("状态", "生命值")
end

function Yonaguni:UpdatePlayerPower(powerType)
    local blocks = self.blocks
    if not blocks then return end
    local powerName = self.powerNameMap[powerType]
    if not powerName then return end
    -- 无限服法力始终通过百分比曲线编码，避免普通数值分支输出绝对法力并溢出蓝色通道。
    if self.isForever and powerType == "MANA" then
        if not self.powerCurves[powerType] then self:CreatePowerCurve(powerType) end
        local powerPercent = UnitPowerPercent("player", EnumPowerType[powerType], nil, self.powerCurves[powerType])
        ---@diagnostic disable-next-line: param-type-mismatch
        local _, _, b = powerPercent:GetRGB()
        state.power[powerType] = b
    else
        local power
        if self.isForever and powerType == "COMBO_POINTS" and GetComboPoints then
            local unit = UnitHasVehicleUI and UnitHasVehicleUI("player") and "vehicle" or "player"
            power = GetComboPoints(unit, "target")
        else
            power = UnitPower("player", EnumPowerType[powerType])
        end
        if isSec(power) then
            if not self.powerCurves[powerType] then self:CreatePowerCurve(powerType) end
            local powerPercent = UnitPowerPercent("player", EnumPowerType[powerType], nil, self.powerCurves[powerType])
            ---@diagnostic disable-next-line: param-type-mismatch
            local _, _, b = powerPercent:GetRGB()
            state.power[powerType] = b
        else
            state.power[powerType] = (power or 0) / 255
        end
    end
    self:UpdateBareStateBlock(powerName, CATS_POWER_STATE)
end

function Yonaguni:RefreshChargedComboPoints()
    if not self.isRetail or not GetUnitChargedPowerPoints then return end
    local chargedPoints = GetUnitChargedPowerPoints("player")
    state.chargedComboPoints = (chargedPoints and #chargedPoints or 0) / 255
    self:UpdateStateBlock("能量", "增压层数")
end

function Yonaguni:RefreshAllPlayerPowers()
    state.power = {}
    self.powerCurves = {}
    for powerType in pairs(EnumPowerType) do
        self:CreatePowerCurve(powerType)
        self:UpdatePlayerPower(powerType)
    end
end

local empowerSpellId = {
    [355936] = true,  -- 梦境吐息
    [357208] = true,  -- 火焰吐息
    [382266] = true,  -- 火焰吐息
    [382411] = true,  -- 永恒之涌
    [396286] = true,  -- 地壳激变
    [1263824] = true, -- 吞噬
}
local assistantWasEmpower = false
local assistantSuppressUntil = 0

function Yonaguni:RefreshAssistedCombatSuggestion()
    if not (C_AssistedCombat and C_AssistedCombat.GetNextCastSpell) then return end
    local spellId = C_AssistedCombat.GetNextCastSpell()
    if self.isRetail then
        local now = GetTime()

        -- 离开蓄力推荐后，强制显示 0 持续 0.5 秒
        if assistantSuppressUntil > 0 and now < assistantSuppressUntil then
            if empowerSpellId[spellId] then
                assistantSuppressUntil = 0
            else
                state.assistantSpell = 0
                self:UpdateStateBlock("状态", "一键辅助")
                return
            end
        else
            assistantSuppressUntil = 0
        end

        if empowerSpellId[spellId] then
            assistantWasEmpower = true
            local spellIndex = spellsList[spellId] and spellsList[spellId].index or 0
            state.assistantSpell = spellIndex / 255 or 0
            self:UpdateStateBlock("状态", "一键辅助")
            return
        end

        if assistantWasEmpower then
            assistantWasEmpower = false
            assistantSuppressUntil = now + 0.7
            state.assistantSpell = 0
            self:UpdateStateBlock("状态", "一键辅助")
            return
        end
    end

    local spellIndex = spellsList[spellId] and spellsList[spellId].index or 0
    state.assistantSpell = spellIndex / 255 or 0
    self:UpdateStateBlock("状态", "一键辅助")
end

function Yonaguni:RefreshGroupTypeState()
    local index = 0
    if UnitInRaid("player") then
        index = UnitInRaid("player") or 0
    elseif UnitInParty("player") then
        index = 46
    end
    state.groupType = index / 255 or 0
    self:UpdateStateBlock("状态", "队伍类型")
end

function Yonaguni:RefreshGroupCountState()
    local count = GetNumGroupMembers()
    state.groupCount = count / 255 or 0
    self:UpdateStateBlock("状态", "队伍人数")
end

function Yonaguni:UpdateHeroTalent()
    if self.isRetail and self.heroTalents then
        C_Timer.After(1, function()
            self.state.heroTalent = 0
            for spellID, index in pairs(self.heroTalents) do
                if (IsSpellKnown and IsSpellKnown(spellID)) or (IsSpellInSpellBook and IsSpellInSpellBook(spellID)) then
                    self.state.heroTalent = index
                    break
                end
            end
            self:UpdateStateBlock("状态", "英雄天赋")
        end)
    end
end

function Yonaguni:RefreshPlayerBars()
    local blocks = self.blocks
    if self.RefreshUnitAuraContainers then
        self:RefreshUnitAuraContainers()
    end
    if blocks and blocks.counts then
        for _, v in ipairs(blocks.counts) do
            self:CreateCountPixel(v.valueType, v.spellId, v.index, v)
        end
    end
end

function Yonaguni:RefreshPlayerPetState()
    self:RefreshUnitIdentityState("pet")
    self:RefreshUnitHealthState("pet")
    self:RefreshUnitPowerState("pet")
end

function Yonaguni:RefreshPlayerMountedState()
    local formID = GetShapeshiftFormID() or 0
    state.mounted = IsMounted() or formID == 27 or formID == 3 or formID == 29
    self:UpdateStateBlock("状态", "骑乘")
end

function Yonaguni:SetPlayerCastingSpell(spellId)
    local info = spellsList[spellId]
    local castingSpell = info and info.index or 0
    state.castingSpell = castingSpell / 255 or 0
    if self.isForever then
        state.castingSpellRank = info and (info.Rank or 0) / 255 or 0
    end
    self:UpdateStateBlock("状态", "施法目标")
    self:UpdateStateBlock("状态", "施法技能")
    if self.isForever then
        self:UpdateStateBlock("状态", "技能等级")
    end
end

function Yonaguni:RefreshPlayerConfigStateBlocks()
    if not (self.db and self.db.char) then return end
    for i = 1, #CONFIG_STATE_NAMES do
        self:UpdateBareStateBlock(CONFIG_STATE_NAMES[i], CATS_CONFIG_STATE)
    end
end

function Yonaguni:UpdateRune()
    if not self.isRetail or not GetRuneCount then return end
    local total = 0
    for i = 1, 6 do
        local runeCount = GetRuneCount(i)
        if runeCount then
            total = total + runeCount
        end
    end
    state.runeCount = total / 255 or 0
    self:UpdateBareStateBlock("符文", CATS_RUNE)
end

function Yonaguni:RefreshShapeshiftFormState()
    local shapeshiftFormID = GetShapeshiftFormID() or 0
    state.shapeshiftFormID = shapeshiftFormID / 255
    self:UpdateStateBlock("特殊", "姿态")
end

function Yonaguni:RefreshDrinkStatus(spellID)
    local name = C_Spell.GetSpellName(spellID)
    if name == "饮水" or name == "进食饮水" then
        state.drinkStatus = true
        self:UpdateStateBlock("状态", "饮水")
        if drinkStatusTimer then
            drinkStatusTimer:Cancel()
            drinkStatusTimer = nil
        end
        drinkStatusTimer = C_Timer.NewTimer(20, function()
            state.drinkStatus = false
            self:UpdateStateBlock("状态", "饮水")
            drinkStatusTimer = nil
        end)
    else
        if drinkStatusTimer then
            drinkStatusTimer:Cancel()
            drinkStatusTimer = nil
        end
        state.drinkStatus = false
        self:UpdateStateBlock("状态", "饮水")
    end
end

function Yonaguni:HookChatFrameEditBox()
    for i = 1, NUM_CHAT_WINDOWS do
        local editBox = _G["ChatFrame" .. i .. "EditBox"]
        if editBox then
            editBox:HookScript("OnEditFocusGained", function()
                state.isChatOpen = true
                self:UpdateStateBlock("状态", "聊天输入")
            end)
            editBox:HookScript("OnEditFocusLost", function()
                state.isChatOpen = false
                self:UpdateStateBlock("状态", "聊天输入")
            end)
        end
    end
end

local mounts = {}
local mountCastingTimer = nil

function Yonaguni:CacheCollectedMountSpells()
    wipe(mounts)
    local mountIDs = C_MountJournal.GetMountIDs()
    for i = 1, #mountIDs do
        local _, spellID, _, _, _, _, _, _, _, _, isCollected = C_MountJournal.GetMountInfoByID(mountIDs[i])
        if isCollected and spellID then
            mounts[spellID] = true
        end
    end
end

function Yonaguni:SetMountSpellCasting(spellID, isCasting)
    if isCasting then
        if spellID and not issecretvalue(spellID) and mounts[spellID] then
            if mountCastingTimer then
                mountCastingTimer:Cancel()
                mountCastingTimer = nil
            end
            state.mountCasting = true
            self:UpdateStateBlock("状态", "上马读条")
        end
    elseif state.mountCasting then
        if mountCastingTimer then
            mountCastingTimer:Cancel()
        end
        mountCastingTimer = C_Timer.NewTimer(0.1, function()
            state.mountCasting = false
            self:UpdateStateBlock("状态", "上马读条")
            mountCastingTimer = nil
        end)
    end
end

function Yonaguni:PreviousSkill(spellId)
    local spellIndex = spellsList[spellId] and spellsList[spellId].index or 0
    state.PreviousSkill = spellIndex / 255 or 0
    self:UpdateStateBlock("状态", "上个技能")
end
