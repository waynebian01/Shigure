local addon, ns = ...
local className, classFilename, classId = UnitClass("player")

Yonaguni = Yonaguni or {}

local _, _, _, interfaceVersion = GetBuildInfo()
local isRetail = (WOW_PROJECT_ID ~= nil and WOW_PROJECT_MAINLINE ~= nil and WOW_PROJECT_ID == WOW_PROJECT_MAINLINE)
    or (type(interfaceVersion) == "number" and interfaceVersion >= 100000)
Yonaguni.isRetail = isRetail
Yonaguni.isForever = not isRetail
Yonaguni.flavor = isRetail and "retail" or "forever"

local eventFrame = CreateFrame("Frame", "YonaguniEventFrame")

--- 与 AceEvent 一致：回调为 addon[event](addon, event, ...)
function Yonaguni:RegisterEvent(event)
    eventFrame:RegisterEvent(event)
end

--- 部分版本/分支的 C_EventUtils.IsEventValid 与引擎实际事件表不完全一致，直接 pcall 注册更可靠。
function Yonaguni:TryRegisterEvent(event)
    pcall(eventFrame.RegisterEvent, eventFrame, event)
end

local function CopyDefaults(dst, src)
    if type(dst) ~= "table" or type(src) ~= "table" then
        return
    end
    for k, v in pairs(src) do
        if type(v) == "table" then
            if type(dst[k]) ~= "table" then
                dst[k] = {}
            end
            CopyDefaults(dst[k], v)
        elseif dst[k] == nil then
            dst[k] = v
        end
    end
end

local function GetCharKey()
    local name = UnitName("player") or "Unknown"
    local realm = GetRealmName() or "Unknown"
    return name .. " - " .. realm
end

--- 兼容原 AceDB-3.0 的 YonaguniADB 布局（char / profiles / profileKeys）
local function InitDB()
    if type(YonaguniADB) ~= "table" then
        YonaguniADB = {}
    end
    local sv = YonaguniADB
    sv.char = sv.char or {}
    sv.profiles = sv.profiles or {}
    sv.profileKeys = sv.profileKeys or {}

    local charKey = GetCharKey()
    if type(sv.char[charKey]) ~= "table" then
        sv.char[charKey] = {}
    end
    local char = sv.char[charKey]
    CopyDefaults(char, Yonaguni.defaults.char)

    local profileName = sv.profileKeys[charKey] or "Default"
    sv.profileKeys[charKey] = profileName
    if type(sv.profiles[profileName]) ~= "table" then
        sv.profiles[profileName] = {}
    end
    local profile = sv.profiles[profileName]
    CopyDefaults(profile, Yonaguni.defaults.profile)

    Yonaguni.db = {
        char = char,
        profile = profile,
    }
end

function Yonaguni:OnInitialize()
    InitDB()

    SLASH_YONAGUNI1 = "/yonaguni"
    SlashCmdList["YONAGUNI"] = function(msg, editbox)
        Yonaguni:SlashCommand(msg, editbox)
    end

    self:InitializeCharacterState()
end

function Yonaguni:OnEnable()
    self:InitializeSpecializationState()
    self:UpdateSpellKnown()
    self:RefreshPlayerState()
    self:HookChatFrameEditBox()

    self:RegisterEvent("ZONE_CHANGED")
    self:RegisterEvent("ZONE_CHANGED_INDOORS")
    self:RegisterEvent("ZONE_CHANGED_NEW_AREA")
    self:RegisterEvent("PLAYER_ENTERING_WORLD")
    if self.isRetail then
        self:RegisterEvent("CHALLENGE_MODE_START")
        self:RegisterEvent("CHALLENGE_MODE_COMPLETED")
        self:RegisterEvent("CHALLENGE_MODE_RESET")
    end
    self:RegisterEvent("PLAYER_TALENT_UPDATE")
    self:TryRegisterEvent("PLAYER_SPECIALIZATION_CHANGED")
    self:TryRegisterEvent("ACTIVE_TALENT_GROUP_CHANGED")
    self:TryRegisterEvent("ACTIVE_COMBAT_CONFIG_CHANGED")
    self:TryRegisterEvent("TRAIT_CONFIG_UPDATED")
    self:TryRegisterEvent("TRAIT_TREE_CHANGED")
    self:TryRegisterEvent("TRAIT_CONFIG_LIST_UPDATED")
    self:RegisterEvent("PLAYER_DEAD")
    self:RegisterEvent("PLAYER_ALIVE")
    self:RegisterEvent("PLAYER_UNGHOST")
    self:RegisterEvent("PLAYER_MOUNT_DISPLAY_CHANGED")
    self:RegisterEvent("UNIT_PET")
    self:RegisterEvent("PLAYER_REGEN_DISABLED")
    self:RegisterEvent("PLAYER_REGEN_ENABLED")
    self:RegisterEvent("PLAYER_STARTED_MOVING")
    self:RegisterEvent("PLAYER_STOPPED_MOVING")
    if self.isForever then
        self:RegisterEvent("PLAYER_SWING")
        self:RegisterEvent("PLAYER_LEAVE_COMBAT")
        self:RegisterEvent("STOP_AUTOREPEAT_SPELL")
    end
    self:RegisterEvent("UNIT_SPELLCAST_SENT")
    self:RegisterEvent("UNIT_SPELLCAST_START")
    self:RegisterEvent("UNIT_SPELLCAST_STOP")
    self:RegisterEvent("UNIT_SPELLCAST_INTERRUPTED")
    if self.isForever then
        self:RegisterEvent("UNIT_SPELLCAST_FAILED")
    end
    self:RegisterEvent("UNIT_SPELLCAST_CHANNEL_START")
    self:RegisterEvent("UNIT_SPELLCAST_CHANNEL_STOP")
    if self.isRetail then
        self:RegisterEvent("UNIT_SPELLCAST_EMPOWER_START")
        self:RegisterEvent("UNIT_SPELLCAST_EMPOWER_STOP")
    end
    self:RegisterEvent("UNIT_SPELLCAST_SUCCEEDED")
    self:RegisterEvent("UNIT_POWER_FREQUENT")
    self:RegisterEvent("UNIT_MAXPOWER")
    if self.isRetail then
        self:RegisterEvent("UNIT_POWER_POINT_CHARGE")
    end
    self:RegisterEvent("UNIT_FLAGS")
    self:RegisterEvent("UNIT_FACTION")
    self:RegisterEvent("UNIT_HEALTH")
    self:RegisterEvent("UNIT_MAXHEALTH")
    self:RegisterEvent("UNIT_HEAL_ABSORB_AMOUNT_CHANGED")
    self:RegisterEvent("UNIT_HEAL_PREDICTION")
    self:RegisterEvent("GROUP_ROSTER_UPDATE")
    self:RegisterEvent("UNIT_DIED")
    self:RegisterEvent("UI_ERROR_MESSAGE")
    self:RegisterEvent("PLAYER_TARGET_CHANGED")
    self:RegisterEvent("UNIT_TARGET")
    self:RegisterEvent("PLAYER_FOCUS_CHANGED")
    self:RegisterEvent("UPDATE_MOUSEOVER_UNIT")
    self:RegisterEvent("NAME_PLATE_UNIT_ADDED")
    self:RegisterEvent("NAME_PLATE_UNIT_REMOVED")
    self:RegisterEvent("UNIT_THREAT_SITUATION_UPDATE")
    self:RegisterEvent("UPDATE_SHAPESHIFT_FORM")
    self:RegisterEvent("UPDATE_SHAPESHIFT_FORMS")
    self:RegisterEvent("ENCOUNTER_START")
    self:RegisterEvent("ENCOUNTER_END")
    self:RegisterEvent("INSTANCE_ENCOUNTER_ENGAGE_UNIT")
    self:RegisterEvent("SPELL_UPDATE_COOLDOWN")
    self:RegisterEvent("SPELLS_CHANGED")
    self:RegisterEvent("SPELL_UPDATE_ICON")
    self:RegisterEvent("ITEM_COUNT_CHANGED")
    self:RegisterEvent("BAG_UPDATE")
    self:RegisterEvent("PLAYERBANKSLOTS_CHANGED")
    self:RegisterEvent("PLAYER_EQUIPMENT_CHANGED")
    self:RegisterEvent("GET_ITEM_INFO_RECEIVED")
    self:RegisterEvent("PLAYER_TOTEM_UPDATE")
    self:RegisterEvent("UNIT_STATS")
    self:RegisterEvent("COMBAT_RATING_UPDATE")
    self:TryRegisterEvent("MASTERY_UPDATE")
    self:RegisterEvent("UNIT_ATTACK_POWER")
    self:RegisterEvent("UNIT_ATTACK_SPEED")
    self:RegisterEvent("UNIT_DAMAGE")
    self:RegisterEvent("CINEMATIC_STOP")
    self:RegisterEvent("STOP_MOVIE")
    self:RegisterEvent("START_PLAYER_COUNTDOWN")
    self:RegisterEvent("CANCEL_PLAYER_COUNTDOWN")
    self:TryRegisterEvent("LOSS_OF_CONTROL_ADDED")
    self:TryRegisterEvent("LOSS_OF_CONTROL_UPDATE")
    if self.isRetail and self.EnableEncounterTimeline then
        self:EnableEncounterTimeline()
    end
    if self.StartFrameUpdates then
        self:StartFrameUpdates()
    end
    if self.InitQuickToggleButton then
        self:InitQuickToggleButton()
    end
    self.isInitialized = true
end

Yonaguni.state = {
    classId = classId,
    className = className,
    classFilename = classFilename,
}

local function CreateUnitState()
    return {
        unit = 0,
        attackable = false,
        assistable = false,
        deadOrGhost = true,
        casting = false,
        channeling = false,
        empowering = false,
    }
end

Yonaguni.blocks = {}
Yonaguni.target = CreateUnitState()
Yonaguni.focus = CreateUnitState()
Yonaguni.mouseover = CreateUnitState()
Yonaguni.pet = CreateUnitState()
Yonaguni.boss = {}
for index = 1, 5 do
    Yonaguni.boss["boss" .. index] = CreateUnitState()
end
Yonaguni.group = {}
Yonaguni.groupList = {}
Yonaguni.defaults = {
    profile = {},
    char = {
        level = 0,
        cooldowns = 0,
        minorCooldowns = 0,
        customMode = 0,
        delay = 0,
        potion = 0,
        quickButtonCX = 180,
        quickButtonCY = -100,
        quickButtonShow = true,
    },
}

local initialized = false
local enabled = false

eventFrame:RegisterEvent("ADDON_LOADED")
eventFrame:RegisterEvent("PLAYER_LOGIN")
eventFrame:SetScript("OnEvent", function(_, event, ...)
    if event == "ADDON_LOADED" then
        local name = ...
        if name ~= addon then
            return
        end
        eventFrame:UnregisterEvent("ADDON_LOADED")
        if not initialized then
            initialized = true
            Yonaguni:OnInitialize()
        end
        if IsLoggedIn() and not enabled then
            enabled = true
            Yonaguni:OnEnable()
        end
        return
    end

    if event == "PLAYER_LOGIN" then
        eventFrame:UnregisterEvent("PLAYER_LOGIN")
        if not enabled then
            enabled = true
            Yonaguni:OnEnable()
        end
        return
    end

    local handler = Yonaguni[event]
    if handler then
        handler(Yonaguni, event, ...)
    end
end)
