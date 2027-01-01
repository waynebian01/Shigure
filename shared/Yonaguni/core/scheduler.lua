local addon, ns = ...

local GetTime = GetTime
local pcall = pcall
local select = select
local type = type
local pairs = pairs
local ipairs = ipairs
local tostring = tostring

local state = Yonaguni.state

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

local TRACKED_CAST_STATES = {
    target = Yonaguni.target,
    focus = Yonaguni.focus,
    mouseover = Yonaguni.mouseover,
    boss1 = Yonaguni.boss.boss1,
    boss2 = Yonaguni.boss.boss2,
    boss3 = Yonaguni.boss.boss3,
    boss4 = Yonaguni.boss.boss4,
    boss5 = Yonaguni.boss.boss5,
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

-- 配置切换后一次性生成轮询需求；事件维护的基础状态仍沿用原路径。
function Yonaguni:RebuildPixelUpdateNeeds()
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
    if self.isRetail then
        needs.playerCast = Any("", { "施法(正计时)", "施法(倒计时)", "引导", "蓄力", "蓄力层数" })
    else
        needs.playerCast = Any("", { "施法(正计时)", "施法(倒计时)", "引导" })
    end
    needs.gcd = fields["公共冷却"] ~= nil
    needs.gcdMax = fields["公共冷却max"] ~= nil
    needs.lossOfControl = Any("", { "失控技能ID", "失控剩余时间" })
    if self.isForever then
        needs.eagleCountIndex = fields["雄鹰数量"]
        needs.eagleTimeIndex = fields["雄鹰时间"]
        needs.eagle = needs.eagleCountIndex ~= nil or needs.eagleTimeIndex ~= nil
        needs.swingMain = fields["主手攻击剩余时间"] ~= nil
        needs.swingOff = fields["副手攻击剩余时间"] ~= nil
        needs.swingRanged = fields["自动射击剩余时间"] ~= nil
        needs.targetNpcId = fields["目标NPCID"] ~= nil
    end
    needs.autoShot = fields["自动射击"] ~= nil
    needs.autoAttack = fields["自动攻击"] ~= nil
    needs.playerLevel = fields["等级"] ~= nil
    needs.targetRange = fields["目标距离"] ~= nil
    needs.focusRange = fields["焦点距离"] ~= nil
    needs.mouseoverRange = fields["鼠标距离"] ~= nil
    needs.assistant = fields["一键辅助"] ~= nil
    if self.isRetail then
        needs.runes = fields["符文"] ~= nil
        needs.mythicPlus = Any("", { "大秘境层数", "大秘境时间(秒)" })
        needs.knights = fields["天启骑士数量"] ~= nil
    end
    needs.encounterDuration = fields["首领战时间(秒)"] ~= nil
    needs.combatDuration = Any("", { "战斗时间", "战斗计时(秒)" })
    needs.weaponEnchant = Any("", { "主手临时附魔", "副手临时附魔" })
    local equipped = self.blocks and self.blocks.equippedItems
    needs.equippedItemEnchant = equipped ~= nil
        and ((equipped[16] and equipped[16].enchantInfo ~= nil)
            or (equipped[17] and equipped[17].enchantInfo ~= nil))
    local totems = self.blocks and self.blocks.totems
    needs.totems = totems ~= nil and next(totems) ~= nil
    local stats = self.blocks and self.blocks.stats
    needs.stats = stats ~= nil and next(stats) ~= nil
    needs.powerRegen = false
    for name in pairs(fields) do
        if name:match("基础恢复$") or name:match("施法恢复$") then
            needs.powerRegen = true
            break
        end
    end
    local healthRgbFields = {}
    for _, entry in ipairs(HEALTH_RGB_CATEGORIES) do
        local category, prefix = entry[1], entry[2]
        for _, fieldName in ipairs(HEALTH_RGB_FIELD_NAMES) do
            if fields[prefix .. fieldName] then
                healthRgbFields[#healthRgbFields + 1] = { category, fieldName }
            end
        end
    end
    needs.healthRgbFields = healthRgbFields
    if self.isForever then
        local rawValueFields = {}
        for i = 1, #healthRgbFields do
            rawValueFields[i] = healthRgbFields[i]
        end
        for _, fieldName in ipairs({ "当前法力值", "最大法力值" }) do
            if fields[fieldName] then
                rawValueFields[#rawValueFields + 1] = { "能量", fieldName }
            end
        end
        needs.rawValueFields = rawValueFields
    end
    self.pixelUpdateNeeds = needs
end

function Yonaguni:RefreshHealthRgbStateBlocks()
    local list = self.pixelUpdateNeeds and self.pixelUpdateNeeds.healthRgbFields
    if not list then return end
    for i = 1, #list do
        local item = list[i]
        self:UpdateStateBlock(item[1], item[2])
    end
end

function Yonaguni:RefreshRawValueStateBlocks()
    local list = self.pixelUpdateNeeds and self.pixelUpdateNeeds.rawValueFields
    if not list then return end
    for i = 1, #list do
        local item = list[i]
        self:UpdateStateBlock(item[1], item[2])
    end
end

function Yonaguni:StartFrameUpdates()
    if not self.updateFrame then
        self.updateFrame = CreateFrame("Frame")
    end
    local parent = self
    self.updateFrame:SetScript("OnUpdate", function(frame, elapsed)
        parent:OnUpdate(elapsed)
    end)
end

Yonaguni.timeElapsed = 0
Yonaguni.timeElapsed1 = 0

local updateErrorTimes = {}
local UPDATE_ERROR_THROTTLE_SECONDS = 10

local function RunUpdateSafely(self, methodName, ...)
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
        print("Yonaguni OnUpdate error [" .. errorKey .. "]: " .. tostring(errorMessage))
    end
end

function Yonaguni:OnUpdate(elapsed)
    local needs = self.pixelUpdateNeeds
    local blocks = self.blocks

    if self.isRetail and blocks and blocks.encounterTimeline then
        RunUpdateSafely(self, "RefreshEncounterTimelinePixels")
    end
    if self.isForever and needs and needs.eagle then
        RunUpdateSafely(self, "RefreshEaglePixels")
    end
    if blocks and blocks.groups and blocks.groups.role and #self.groupList > 0 then
        RunUpdateSafely(self, "RefreshNextGroupMemberState")
    end
    if not needs or needs.gcd then
        RunUpdateSafely(self, "UpdateStateBlock", "状态", "公共冷却")
    end
    if not needs or needs.gcdMax then
        RunUpdateSafely(self, "UpdateStateBlock", "状态", "公共冷却max")
    end
    if self.isForever then
        if not needs or needs.swingMain then
            RunUpdateSafely(self, "UpdateStateBlock", "状态", "主手攻击剩余时间")
        end
        if not needs or needs.swingOff then
            RunUpdateSafely(self, "UpdateStateBlock", "状态", "副手攻击剩余时间")
        end
        if not needs or needs.swingRanged then
            RunUpdateSafely(self, "UpdateStateBlock", "状态", "自动射击剩余时间")
        end
    end

    self.timeElapsed = self.timeElapsed + elapsed
    if self.timeElapsed > 0.2 then
        RunUpdateSafely(self, "RefreshTrackedUnitIdentityStates")
        RunUpdateSafely(self, "UpdateSpellCooldown")
        if not needs or needs.powerRegen then
            RunUpdateSafely(self, "RefreshPlayerPowerRegen")
        end
        RunUpdateSafely(self, "RefreshTalents")
        RunUpdateSafely(self, "RefreshOverrideSpells")
        RunUpdateSafely(self, "RefreshCurrentSpells")
        RunUpdateSafely(self, "RefreshUsableSpells")
        RunUpdateSafely(self, "RefreshCreatureTypePixel")
        if not needs or needs.playerLevel then
            RunUpdateSafely(self, "UpdateStateBlock", "状态", "等级")
        end
        if not needs or needs.autoShot then
            RunUpdateSafely(self, "UpdateStateBlock", "状态", "自动射击")
        end
        if not needs or needs.autoAttack then
            RunUpdateSafely(self, "UpdateStateBlock", "状态", "自动攻击")
        end
        if not needs or needs.lossOfControl then
            RunUpdateSafely(self, "RefreshLossOfControlState")
        end
        if self.isForever then
            if not needs or needs.targetNpcId then
                RunUpdateSafely(self, "UpdateStateBlock", "目标", "NPCID")
            end
            if needs and needs.rawValueFields and #needs.rawValueFields > 0 then
                RunUpdateSafely(self, "RefreshRawValueStateBlocks")
            end
        else
            if needs and needs.healthRgbFields and #needs.healthRgbFields > 0 then
                RunUpdateSafely(self, "RefreshHealthRgbStateBlocks")
            end
        end
        if not needs or needs.assistant then
            RunUpdateSafely(self, "RefreshAssistedCombatSuggestion")
        end
        if self.isRetail and (not needs or needs.runes) then
            RunUpdateSafely(self, "UpdateRune")
        end
        if not needs or needs.targetRange then
            RunUpdateSafely(self, "RefreshTargetRangeState")
        end
        if not needs or needs.focusRange then
            RunUpdateSafely(self, "RefreshFocusRangeState")
        end
        if not needs or needs.mouseoverRange then
            RunUpdateSafely(self, "RefreshMouseoverRangeState")
        end

        RunUpdateSafely(self, "RefreshNameplatePixels")
        RunUpdateSafely(self, "UpdateItemCooldown")
        if needs and needs.totems then
            RunUpdateSafely(self, "RefreshTotems")
        end
        if needs and needs.stats then
            RunUpdateSafely(self, "RefreshPlayerStats")
        end
        self.timeElapsed = 0
    end

    self.timeElapsed1 = self.timeElapsed1 + elapsed
    if self.timeElapsed1 >= 1 then
        if not needs or needs.weaponEnchant then
            RunUpdateSafely(self, "UpdateStateBlock", "特殊", "主手临时附魔")
            RunUpdateSafely(self, "UpdateStateBlock", "特殊", "副手临时附魔")
        end
        if not needs or needs.equippedItemEnchant then
            RunUpdateSafely(self, "UpdateEquippedItemEnchants")
        end
        if not needs or needs.combatDuration then
            RunUpdateSafely(self, "RefreshPlayerCombatDuration")
        end
        if not needs or needs.encounterDuration then
            RunUpdateSafely(self, "RefreshEncounterDuration")
        end
        if self.isRetail then
            if not needs or needs.mythicPlus then
                RunUpdateSafely(self, "RefreshMythicPlusState")
            end
            if not needs or needs.knights then
                RunUpdateSafely(self, "RefreshActiveKnightCount")
            end
        end
        self.timeElapsed1 = 0
    end

    if (not needs or needs.playerCast) and (state.casting or state.channeling or (self.isRetail and state.empowering)) then
        RunUpdateSafely(self, "RefreshPlayerCastStateBlocks")
    end
    if (not needs or needs.lossOfControl) and state.lossOfControlActive then
        RunUpdateSafely(self, "RefreshLossOfControlState")
    end
    for i = 1, #COMBAT_UNIT_REFRESH_ORDER do
        local unit = COMBAT_UNIT_REFRESH_ORDER[i]
        if not needs or needs.casts[unit] then
            local unitState = TRACKED_CAST_STATES[unit]
            if unitState and (unitState.casting or unitState.channeling or (self.isRetail and unitState.empowering)) then
                RunUpdateSafely(self, "RefreshUnitCastStateBlocks", unit)
            end
        end
    end
end
