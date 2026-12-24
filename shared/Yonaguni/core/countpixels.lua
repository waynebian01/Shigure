local addon, ns = ...

local pairs = pairs
local ipairs = ipairs
local type = type
local wipe = wipe
local tinsert = tinsert
local mathFloor = math.floor
local stringFormat = string.format
local UnitExists = UnitExists
local UnitCreatureType = UnitCreatureType
local UnitLevel = UnitLevel

local blockInternal = Yonaguni._blockInternal
local BLOCK_SCHEME_SPAN = blockInternal.BLOCK_SCHEME_SPAN
local COLOR_BARS_STRATA = blockInternal.COLOR_BARS_STRATA
local AURA_DURATION_LEVEL = blockInternal.AURA_DURATION_LEVEL
local AURA_DURATION_CHAR = blockInternal.AURA_DURATION_CHAR
local mainRow = blockInternal.mainRow
local colorBars = blockInternal.colorBars
local RowCellXOffset = blockInternal.RowCellXOffset

--[[============================================================================
    法术计数像素（充能、施法计数、生物类型、玩家等级）
============================================================================]]

-- StatusBar 的数值读回会在秘密状态下保留秘密属性，同时按上限 255 裁剪。
local countClampBar = CreateFrame("StatusBar")
countClampBar:SetMinMaxValues(0, 255)

local createdCountPixels = {}
local spellIdToCountPixel = {}
local creatureTypePixels = {}
local playerLevelPixel = nil
local BAR_EVENTS = { "SPELL_UPDATE_USES", "PLAYER_ENTERING_WORLD", "SPELL_UPDATE_CHARGES" }

-- 兼容仅返回本地化名称（第二返回值 id 为 nil）的客户端版本，按 CreatureType.dbc 编号兜底。
local CREATURE_TYPE_NAME_TO_ID = {
    ["野兽"] = 1, ["野獸"] = 1, ["Beast"] = 1,
    ["龙类"] = 2, ["龍類"] = 2, ["Dragonkin"] = 2,
    ["恶魔"] = 3, ["惡魔"] = 3, ["Demon"] = 3,
    ["元素生物"] = 4, ["Elemental"] = 4,
    ["巨人"] = 5, ["Giant"] = 5,
    ["亡灵"] = 6, ["不死族"] = 6, ["Undead"] = 6,
    ["人型生物"] = 7, ["人形生物"] = 7, ["Humanoid"] = 7,
    ["小动物"] = 8, ["小動物"] = 8, ["Critter"] = 8,
    ["机械"] = 9, ["機械"] = 9, ["Mechanical"] = 9,
    ["未指定"] = 10, ["Not specified"] = 10,
    ["图腾"] = 11, ["圖騰"] = 11, ["Totem"] = 11,
    ["非战斗宠物"] = 12, ["非戰鬥寵物"] = 12, ["Non-combat Pet"] = 12,
    ["气体云雾"] = 13, ["氣體雲霧"] = 13, ["Gas Cloud"] = 13,
    ["野生宠物"] = 14, ["野生寵物"] = 14, ["Wild Pet"] = 14,
    ["畸变怪"] = 15, ["畸變怪"] = 15, ["Aberration"] = 15,
}

-- 充能、施法计数、生物类型和玩家等级共用秘密值兼容的整数像素绘制。
local function CreateSecretCountPixel(index, getValue, events)
    local frame = CreateFrame("Frame", nil, colorBars)
    frame:SetSize(mainRow.blockWidth, mainRow.blockHeight)
    frame:SetPoint("TOPLEFT", colorBars, "TOPLEFT", RowCellXOffset(mainRow, index), 0)
    frame:SetClipsChildren(true)
    frame:EnableMouse(false)
    frame:SetFrameStrata(COLOR_BARS_STRATA)
    frame:SetFrameLevel(AURA_DURATION_LEVEL)

    local text = frame:CreateFontString(nil, "ARTWORK", "GameFontNormal")
    text:SetPoint("CENTER", frame, "CENTER", 0, 0)
    text:SetJustifyH("CENTER")
    text:SetJustifyV("MIDDLE")
    text:SetFontHeight(88)
    text:SetFixedColor(false)

    local scheme = mathFloor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN
    local layoutVersion = mainRow.layoutVersion

    local function Refresh()
        if layoutVersion ~= mainRow.layoutVersion then
            frame:SetSize(mainRow.blockWidth, mainRow.blockHeight)
            frame:ClearAllPoints()
            frame:SetPoint("TOPLEFT", colorBars, "TOPLEFT", RowCellXOffset(mainRow, index), 0)
            layoutVersion = mainRow.layoutVersion
        end
        local value = getValue()
        -- 秘密值原样交给原生控件；只有普通空值才回退为 0。
        if not issecretvalue(value) and value == nil then value = 0 end

        countClampBar:SetValue(value)
        local capped = countClampBar:GetValue()
        text:SetText(stringFormat("|cFF%02X%02X%02X%s|r",
            scheme, position, capped, AURA_DURATION_CHAR))
    end

    for _, event in ipairs(events) do
        frame:RegisterEvent(event)
    end
    frame:SetScript("OnEvent", Refresh)
    Refresh()

    return frame
end

local function ReleaseCountPixel(frame)
    frame:UnregisterAllEvents()
    frame:SetScript("OnEvent", nil)
    frame:Hide()
    frame:SetParent(nil)
end

function Yonaguni:CreateCountPixel(valueType, spellId, index, spellInfo)
    if spellIdToCountPixel[spellId] then
        return spellIdToCountPixel[spellId]
    end

    local frame = CreateSecretCountPixel(index, function()
        local spellIdentifier, knownSpellID = self:ResolveCooldownSpell(spellId, spellInfo)
        if not knownSpellID or not self:IsSpellKnown(knownSpellID) then return 0 end
        if valueType == "castCount" then
            return C_Spell.GetSpellCastCount(spellIdentifier)
        elseif valueType == "charge" then
            local charges = C_Spell.GetSpellCharges(spellIdentifier)
            if charges then return charges.currentCharges end
        end
        return 0
    end, BAR_EVENTS)
    tinsert(createdCountPixels, frame)
    spellIdToCountPixel[spellId] = frame
    return frame
end

function Yonaguni:ClearCreatureTypePixel()
    for key, frame in pairs(creatureTypePixels) do
        ReleaseCountPixel(frame)
        creatureTypePixels[key] = nil
    end
end

function Yonaguni:CreateCreatureTypePixel(key, unit, index)
    creatureTypePixels[key] = CreateSecretCountPixel(index, function()
        if not UnitExists(unit) then return 0 end
        local name, id = UnitCreatureType(unit)
        if issecretvalue(id) or id ~= nil then
            return id
        end
        if not issecretvalue(name) and type(name) == "string" then
            return CREATURE_TYPE_NAME_TO_ID[name] or 0
        end
        return 0
    end, { "PLAYER_ENTERING_WORLD", "PLAYER_TARGET_CHANGED", "PLAYER_FOCUS_CHANGED",
        "UPDATE_MOUSEOVER_UNIT", "INSTANCE_ENCOUNTER_ENGAGE_UNIT" })
end

function Yonaguni:RefreshCreatureTypePixel()
    for _, frame in pairs(creatureTypePixels) do
        local refresh = frame:GetScript("OnEvent")
        if refresh then refresh() end
    end
end

function Yonaguni:ClearPlayerLevelPixel()
    if playerLevelPixel then
        ReleaseCountPixel(playerLevelPixel)
        playerLevelPixel = nil
    end
end

function Yonaguni:CreatePlayerLevelPixel(index)
    self:ClearPlayerLevelPixel()
    playerLevelPixel = CreateSecretCountPixel(index, function()
        return UnitLevel("player")
    end, { "PLAYER_ENTERING_WORLD", "PLAYER_LEVEL_UP", "UNIT_LEVEL" })
end

function Yonaguni:RefreshPlayerLevelPixel()
    if playerLevelPixel then
        local refresh = playerLevelPixel:GetScript("OnEvent")
        if refresh then refresh() end
    end
end

local function RefreshAllCreatedCountPixels()
    Yonaguni:RefreshCreatureTypePixel()
    Yonaguni:RefreshPlayerLevelPixel()
    for _, frame in ipairs(createdCountPixels) do
        local onEvent = frame:GetScript("OnEvent")
        if onEvent then
            onEvent()
        end
    end
end
blockInternal.RefreshAllCreatedCountPixels = RefreshAllCreatedCountPixels

function Yonaguni:ClearAllYonaguniBars()
    self:ClearAllRgbSpellPixels()
    self:ClearCreatureTypePixel()
    self:ClearPlayerLevelPixel()
    for _, frame in ipairs(createdCountPixels) do
        ReleaseCountPixel(frame)
    end
    wipe(createdCountPixels)
    wipe(spellIdToCountPixel)

    if Yonaguni.ReleaseUnitAuraContainers then
        Yonaguni:ReleaseUnitAuraContainers()
    end
    if Yonaguni.ReleaseGroupAuraContainers then
        Yonaguni:ReleaseGroupAuraContainers()
    end
    if Yonaguni.ClearGroupHealthSlots then
        Yonaguni:ClearGroupHealthSlots()
    end
end
