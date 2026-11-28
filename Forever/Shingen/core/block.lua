local addon, ns = ...
local screenWidth = GetScreenWidth()

--[[============================================================================
    可修改配置（置顶）
============================================================================]]

-- 主色条（ShingenColorBars / CreateTexture）
-- 数据色块容量分档：默认 510，超出后升到 765，再超出升到 1020（上限）。
-- 档位之后再画一格恒定纯红的终止色块，Fuyutsui 扫描到它即结束本次主色条扫描。
local BLOCK_FIX_TIERS = { 510, 765, 1020 }
local BLOCK_SCHEME_SPAN = 255          -- 每套索引方案容纳的索引数（r 通道区分第几套）
local BLOCK_END_COLOR = { 1, 0, 0, 1 } -- 终止色块颜色（纯红 255,0,0）
local BLOCK_HEIGHT = 1                 -- 色块高度
local BLOCK_SPACING = 0                -- 色块间距
local COLOR_BARS_STRATA = "TOOLTIP"
local COLOR_BARS_LEVEL = 9001

-- 治疗吸收网格紧贴主色条，旧法术计数行不再绘制。
local BAR_UNIT_COUNT = 500  -- 横向单元数
local BAR_HEIGHT = 2        -- 条高度
local BAR_STRATA = "TOOLTIP"
local BAR_LEVEL = 1
local BAR_STATUS_LEVEL = 8999                                -- StatusBar 层级

-- AuraContainer 计时色块（█）
local AURA_BLOCK_HEIGHT = BLOCK_HEIGHT -- 高单独设置；宽与主色块一致
local AURA_DURATION_CHAR = "█"
local AURA_ENABLE_MOUSE = false        -- false = 关闭悬停提示
local AURA_DURATION_STRATA = "TOOLTIP"
local AURA_DURATION_LEVEL = 9003

-- 队伍治疗吸收条（ShingenHealAbsorbBars）
local HEAL_ABSORB_MAX_SLOTS = 40  -- 最大槽位数
local HEAL_ABSORB_COLS = 20       -- 每行列数
local HEAL_ABSORB_BAR_UNITS = 25  -- 单条条身单元数，每格表示约 4% 治疗吸收
local HEAL_ABSORB_WIDTH_SCALE = 0.7 -- 单元宽度相对横向条的缩放比例

--[[============================================================================
    派生尺寸（一般不用改）
============================================================================]]

local BLOCK_MAX_CAPACITY = BLOCK_FIX_TIERS[#BLOCK_FIX_TIERS]

-- capacity = 可写数据格数（当前档位）；blockCount = 实际纹理数 = 数据格 + 末尾终止格。
local BLOCK_FIX_CONFIG = {
    capacity = BLOCK_FIX_TIERS[1],
    blockCount = BLOCK_FIX_TIERS[1] + 1,
    blockWidth = screenWidth / (BLOCK_FIX_TIERS[1] + 1),
    blockHeight = BLOCK_HEIGHT,
    blockSpacing = BLOCK_SPACING,
}

local BAR_CONFIG = {
    width = screenWidth / BAR_UNIT_COUNT,
    height = BAR_HEIGHT,
}

local HEAL_ABSORB_SLOT_UNITS = 1 + HEAL_ABSORB_BAR_UNITS + 1 -- 前锚点 + 条身 + 终点
local HEAL_ABSORB_ROWS = HEAL_ABSORB_MAX_SLOTS / HEAL_ABSORB_COLS
local HEAL_ABSORB_UNIT_WIDTH = BAR_CONFIG.width * HEAL_ABSORB_WIDTH_SCALE

local AURA_BLOCK_W = BLOCK_FIX_CONFIG.blockWidth
local AURA_BLOCK_H = AURA_BLOCK_HEIGHT

--- 索引按每 255 个一套分方案：r = 方案序号/255，g = 套内序号/255。
--- 1..255 → r=0；256..510 → r=1/255；511..765 → r=2/255；766..1020 → r=3/255。
local function EncodeBlockChannels(index)
    local scheme = math.floor((index - 1) / BLOCK_SCHEME_SPAN)
    return scheme / 255, (index - scheme * BLOCK_SCHEME_SPAN) / 255
end

local function EnsureAuraContainerLoaded()
    if C_AddOns and not C_AddOns.IsAddOnLoaded("Blizzard_AuraContainer") then
        C_AddOns.LoadAddOn("Blizzard_AuraContainer")
    end
end

--[[============================================================================
    主色条
============================================================================]]

local function GetXOffset(index, Width, spacing)
    return index * (Width + spacing)
end

local colorBars = CreateFrame("Frame", "ShingenColorBars", UIParent)
colorBars:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, 0)
colorBars:SetSize(screenWidth, BLOCK_FIX_CONFIG.blockHeight)
colorBars:SetFrameStrata(COLOR_BARS_STRATA)
colorBars:SetFrameLevel(COLOR_BARS_LEVEL)

local pixelTextures = {}
local pixelWriteCache = {}
local pixelLayoutVersion = 0

-- 秘密通道不参与比较；普通通道只在完整编码变化时提交给纹理。
local function SetPixelColor(tex, r, g, b, a)
    if issecretvalue(r) or issecretvalue(g) or issecretvalue(b) or issecretvalue(a) then
        pixelWriteCache[tex] = nil
        tex:SetColorTexture(r, g, b, a)
        return
    end
    local previous = pixelWriteCache[tex]
    if previous and previous[1] == r and previous[2] == g and previous[3] == b and previous[4] == a then return end
    tex:SetColorTexture(r, g, b, a)
    if not previous then previous = {}; pixelWriteCache[tex] = previous end
    previous[1], previous[2], previous[3], previous[4] = r, g, b, a
end

function Shingen:ResetPixelWriteCache()
    wipe(pixelWriteCache)
    pixelLayoutVersion = pixelLayoutVersion + 1
    if self.InvalidateNameplatePixels then self:InvalidateNameplatePixels() end
end

local function AnchorPixelTexture(tex, i)
    pixelWriteCache[tex] = nil
    tex:SetSize(BLOCK_FIX_CONFIG.blockWidth, BLOCK_FIX_CONFIG.blockHeight)
    tex:ClearAllPoints()
    tex:SetPoint("TOPLEFT", colorBars, "TOPLEFT",
                 GetXOffset(i - 1, BLOCK_FIX_CONFIG.blockWidth, BLOCK_FIX_CONFIG.blockSpacing), 0)
end

local function createTextureByIndex(i)
    if i <= 0 or i > BLOCK_FIX_CONFIG.blockCount then return nil end
    if pixelTextures[i] == nil then
        local tex = colorBars:CreateTexture(nil, "OVERLAY")
        AnchorPixelTexture(tex, i)
        pixelTextures[i] = tex
    end
    return pixelTextures[i]
end

--- 末尾终止色块：恒为纯红，不参与索引编码，消费端读到即结束本次扫描。
local function DrawBlockEndMarker()
    local tex = createTextureByIndex(BLOCK_FIX_CONFIG.blockCount)
    if tex then
        SetPixelColor(tex, BLOCK_END_COLOR[1], BLOCK_END_COLOR[2], BLOCK_END_COLOR[3], BLOCK_END_COLOR[4])
    end
end

-- 索引 1..255: (0, i/255, b, 1)；256..510: (1/255, ...)；511..765: (2/255, ...)；766..1020: (3/255, ...)
function Shingen:CreateTexture(i, b)
    if i > BLOCK_FIX_CONFIG.capacity then return end
    local tex = createTextureByIndex(i)
    if tex then
        local r, g = EncodeBlockChannels(i)
        SetPixelColor(tex, r, g, b, 1)
    end
end

-- 普通整数沿用两格 RGB 协议，避免地图、首领战 ID 被单个蓝通道截断。
function Shingen:CreateNumberTexture(index, value)
    if not index or index < 1 or index + 1 > BLOCK_FIX_CONFIG.capacity then return end
    value = math.max(0, math.min(0xFFFFFF, math.floor(tonumber(value) or 0)))
    local scheme = math.floor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN
    local marker = createTextureByIndex(index)
    SetPixelColor(marker, (4 + scheme) / 255, position / 255,
        (BLOCK_FIX_CONFIG.capacity / BLOCK_SCHEME_SPAN) / 255, 1)
    local payload = createTextureByIndex(index + 1)
    SetPixelColor(payload, math.floor(value / 65536) / 255,
        (math.floor(value / 256) % 256) / 255, (value % 256) / 255, 1)
end

local rgbSpellPixels = {}
local npcIdPixelIndex = nil

-- 两格 RGB 施法协议：定位格 (R=4..7, G=格号, B=容量档位)，下一格绘制原始 spellID。
local function SpellRgbText(unit)
    local _, _, _, _, _, _, _, _, castingSpellID = Shingen:ReadUnitCastInfo(unit, false)
    local ok, formatted = pcall(string.format, "|cFF%06X█|r", castingSpellID)
    if ok then return true, formatted end

    local _, _, _, _, _, _, _, channelSpellID = Shingen:ReadUnitCastInfo(unit, true)
    ok, formatted = pcall(string.format, "|cFF%06X█|r", channelSpellID)
    if ok then return true, formatted end
    return false, nil
end

-- GUID 必须先通过秘密值检查，之后才允许解析；不缓存上次可见的 NPCID。
local function GetUnitNpcId(unit)
    local guid = UnitGUID(unit)
    if issecretvalue(guid) then return 0 end
    if type(guid) ~= "string" then return 0 end
    local kind, id = guid:match("^([^-]+)%-[^-]+%-[^-]+%-[^-]+%-[^-]+%-(%d+)%-[^-]+$")
    if kind ~= "Creature" and kind ~= "Vehicle" and kind ~= "Pet" then return 0 end
    local npcId = tonumber(id)
    if not npcId or npcId < 1 or npcId > 0xFFFFFF then return 0 end
    return npcId
end

local function NpcIdRgbText(unit)
    return true, string.format("|cFF%06X█|r", GetUnitNpcId(unit))
end

function Shingen:ClearRgbSpellPixel(index)
    local entry = rgbSpellPixels[index]
    if entry then entry.frame:Hide() end
end

function Shingen:ClearAllRgbSpellPixels()
    for _, entry in pairs(rgbSpellPixels) do
        entry.frame:Hide()
        entry.frame:SetParent(nil)
    end
    wipe(rgbSpellPixels)
    npcIdPixelIndex = nil
end

-- 两格 RGB 绘制共用于施法技能和 NPCID。
local function RefreshRgbPixel(index, getText, unit)
    if not index or index < 1 or index + 1 > BLOCK_FIX_CONFIG.capacity then return end
    local entry = rgbSpellPixels[index]
    if not entry then
        local frame = CreateFrame("Frame", nil, colorBars)
        frame:SetClipsChildren(true)
        frame:EnableMouse(false)
        frame:SetFrameStrata(COLOR_BARS_STRATA)
        frame:SetFrameLevel(AURA_DURATION_LEVEL)
        local glyph = frame:CreateFontString(nil, "ARTWORK", "GameFontNormal")
        glyph:SetPoint("CENTER", frame, "CENTER")
        glyph:SetJustifyH("CENTER")
        glyph:SetJustifyV("MIDDLE")
        glyph:SetFontHeight(88)
        glyph:SetTextColor(1, 1, 1)
        glyph:SetFixedColor(false)
        entry = { frame = frame, glyph = glyph }
        rgbSpellPixels[index] = entry
    end

    local frame = entry.frame
    -- 几何只由布局代次决定；秘密文字继续每次提交原生字体。
    if entry.layoutVersion ~= pixelLayoutVersion then
        frame:SetSize(BLOCK_FIX_CONFIG.blockWidth, BLOCK_FIX_CONFIG.blockHeight)
        frame:ClearAllPoints()
        frame:SetPoint("TOPLEFT", colorBars, "TOPLEFT", index * BLOCK_FIX_CONFIG.blockWidth, 0)
        entry.layoutVersion = pixelLayoutVersion
    end

    local scheme = math.floor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN
    local marker = createTextureByIndex(index)
    SetPixelColor(marker, (4 + scheme) / 255, position / 255,
        (BLOCK_FIX_CONFIG.capacity / BLOCK_SCHEME_SPAN) / 255, 1)
    local payload = createTextureByIndex(index + 1)
    SetPixelColor(payload, 0, 0, 0, 1)

    local hasText, formatted = getText(unit)
    if hasText then
        entry.glyph:SetText(formatted)
        frame:Show()
    else
        frame:Hide()
    end
end

function Shingen:RefreshRgbSpellPixel(index, unit)
    RefreshRgbPixel(index, SpellRgbText, unit)
end

function Shingen:RefreshRgbNumberPixel(index, value)
    local ok, formatted = pcall(string.format, "|cFF%06X█|r", value)
    RefreshRgbPixel(index, function() return ok, formatted end)
    return ok
end

function Shingen:ClearNpcIdPixel()
    local entry = npcIdPixelIndex and rgbSpellPixels[npcIdPixelIndex]
    if entry then
        entry.frame:Hide()
        entry.frame:SetParent(nil)
        rgbSpellPixels[npcIdPixelIndex] = nil
    end
    if npcIdPixelIndex then
        self:CreateTexture(npcIdPixelIndex, 0)
        self:CreateTexture(npcIdPixelIndex + 1, 0)
    end
    npcIdPixelIndex = nil
end

function Shingen:RefreshNpcIdPixel(index, unit)
    if npcIdPixelIndex ~= index then self:ClearNpcIdPixel() end
    npcIdPixelIndex = index
    RefreshRgbPixel(index, NpcIdRgbText, unit)
end

-- 姓名板单位不存在时清除索引通道，读取端由索引是否存在判断单位存在。
function Shingen:ClearNameplateTexture(i)
    if i > BLOCK_FIX_CONFIG.capacity then return end
    local tex = createTextureByIndex(i)
    if tex then
        SetPixelColor(tex, 0, 0, 0, 1)
    end
end

Shingen.MainPixelCount = BLOCK_FIX_CONFIG.capacity
Shingen.MainPixelMaxCount = BLOCK_MAX_CAPACITY

function Shingen:ClearAllTextures()
    self:ResetPixelWriteCache()
    for i = 1, BLOCK_FIX_CONFIG.capacity do
        self:CreateTexture(i, 0)
    end
end

--- 按实际需要的格数选择容量档位（510/765/1020），返回当前容量。
--- 换档会改变格宽，因此重新排布已有纹理并清空数据；调用方需在之后重建光环容器。
function Shingen:ApplyMainPixelCapacity(required)
    required = tonumber(required) or 0
    local capacity = BLOCK_MAX_CAPACITY
    for _, tier in ipairs(BLOCK_FIX_TIERS) do
        if required <= tier then
            capacity = tier
            break
        end
    end

    if capacity ~= BLOCK_FIX_CONFIG.capacity then
        pixelLayoutVersion = pixelLayoutVersion + 1
        if self.InvalidateNameplatePixels then self:InvalidateNameplatePixels() end
        BLOCK_FIX_CONFIG.capacity = capacity
        BLOCK_FIX_CONFIG.blockCount = capacity + 1
        BLOCK_FIX_CONFIG.blockWidth = screenWidth / BLOCK_FIX_CONFIG.blockCount
        AURA_BLOCK_W = BLOCK_FIX_CONFIG.blockWidth
        self.MainPixelCount = capacity
        -- 降档后多余纹理的旧位置会压在新布局上，必须隐藏。
        for i, tex in pairs(pixelTextures) do
            if i > BLOCK_FIX_CONFIG.blockCount then
                tex:Hide()
            else
                AnchorPixelTexture(tex, i)
                tex:Show()
            end
        end
        for i = 1, capacity do
            self:CreateTexture(i, 0)
        end
    end

    DrawBlockEndMarker()
    return capacity
end

for i = 1, BLOCK_FIX_CONFIG.capacity do
    Shingen:CreateTexture(i, 0)
end
DrawBlockEndMarker()

--[[============================================================================
    法术计数像素；治疗吸收网格首槽的锚点用于定位，无需旧横向行。
============================================================================]]

local function StyleHorizontalStatusBar(bar)
    bar:SetStatusBarTexture("Interface\\ChatFrame\\ChatFrameBackground")
    bar:GetStatusBarTexture():SetDrawLayer("ARTWORK")
    bar:SetStatusBarColor(1, 1, 1, 1)
end

-- StatusBar 的数值读回会在秘密状态下保留秘密属性，同时按上限 255 裁剪。
local countClampBar = CreateFrame("StatusBar")
countClampBar:SetMinMaxValues(0, 255)

local createdCountPixels = {}
local spellIdToCountPixel = {}
local creatureTypePixels = {}
local playerLevelPixel = nil
local BAR_EVENTS = { "SPELL_UPDATE_USES", "PLAYER_ENTERING_WORLD", "SPELL_UPDATE_CHARGES" }
local UNIT_AURA_REBIND_ORDER = { "player", "target", "focus", "boss1", "boss2", "boss3", "boss4", "boss5" }

-- 充能、施法计数、生物类型和玩家等级共用秘密值兼容的整数像素绘制。
local function CreateSecretCountPixel(index, getValue, events)
    local frame = CreateFrame("Frame", nil, colorBars)
    frame:SetSize(BLOCK_FIX_CONFIG.blockWidth, BLOCK_FIX_CONFIG.blockHeight)
    frame:SetPoint("TOPLEFT", colorBars, "TOPLEFT", (index - 1) * BLOCK_FIX_CONFIG.blockWidth, 0)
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

    local scheme = math.floor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN

    local function Refresh()
        local value = getValue()
        -- 秘密值原样交给原生控件；只有普通空值才回退为 0。
        if not issecretvalue(value) and value == nil then value = 0 end

        countClampBar:SetValue(value)
        local capped = countClampBar:GetValue()
        text:SetText(string.format("|cFF%02X%02X%02X%s|r",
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

function Shingen:CreateCountPixel(valueType, spellId, index, spellInfo)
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

function Shingen:ClearCreatureTypePixel()
    for key, frame in pairs(creatureTypePixels) do
        ReleaseCountPixel(frame)
        creatureTypePixels[key] = nil
    end
end

function Shingen:CreateCreatureTypePixel(key, unit, index)
    creatureTypePixels[key] = CreateSecretCountPixel(index, function()
        if not UnitExists(unit) then return 0 end
        local _, id = UnitCreatureType(unit)
        return id
    end, { "PLAYER_ENTERING_WORLD", "PLAYER_TARGET_CHANGED", "PLAYER_FOCUS_CHANGED",
        "UPDATE_MOUSEOVER_UNIT", "INSTANCE_ENCOUNTER_ENGAGE_UNIT" })
end

function Shingen:RefreshCreatureTypePixel()
    for _, frame in pairs(creatureTypePixels) do
        local refresh = frame:GetScript("OnEvent")
        if refresh then refresh() end
    end
end

function Shingen:ClearPlayerLevelPixel()
    if playerLevelPixel then
        ReleaseCountPixel(playerLevelPixel)
        playerLevelPixel = nil
    end
end

function Shingen:CreatePlayerLevelPixel(index)
    self:ClearPlayerLevelPixel()
    playerLevelPixel = CreateSecretCountPixel(index, function()
        return UnitLevel("player")
    end, { "PLAYER_ENTERING_WORLD", "PLAYER_LEVEL_UP", "UNIT_LEVEL" })
end

function Shingen:RefreshPlayerLevelPixel()
    if playerLevelPixel then
        local refresh = playerLevelPixel:GetScript("OnEvent")
        if refresh then refresh() end
    end
end

local function RefreshAllCreatedCountPixels()
    Shingen:RefreshCreatureTypePixel()
    Shingen:RefreshPlayerLevelPixel()
    for _, frame in ipairs(createdCountPixels) do
        local onEvent = frame:GetScript("OnEvent")
        if onEvent then
            onEvent()
        end
    end
end

function Shingen:ClearAllShingenBars()
    self:ClearAllRgbSpellPixels()
    self:ClearCreatureTypePixel()
    self:ClearPlayerLevelPixel()
    for _, frame in ipairs(createdCountPixels) do
        ReleaseCountPixel(frame)
    end
    wipe(createdCountPixels)
    wipe(spellIdToCountPixel)

    if Shingen.ReleasePlayerAuraContainers then
        Shingen:ReleasePlayerAuraContainers()
    end
    if Shingen.ReleaseGroupAuraContainers then
        Shingen:ReleaseGroupAuraContainers()
    end
    if Shingen.ClearGroupHealAbsorbBars then
        Shingen:ClearGroupHealAbsorbBars()
    end
end

--[[============================================================================
    队伍治疗吸收条（ShingenHealAbsorbBars）
    布局：主色块下方；每行 20 条、最多 40 条
    单槽：前锚点 1 + 条身 25 + 终点色块 1（列宽 27）
    编码：
      行 r：第 1 行=0，第 2 行=1（同行条身背景 r 统一）
      前锚点：(r=行号/255, g=单位编号/255, b=0)
        player=1, party1..4=2..5, raidN=N
      条身背景：(r=行号/255, g=相对索引1..25/255, b=单位编号/255)
      终点色块：(r=行号/255, g=26/255, b=单位编号/255)，满格时代表 100%
    秘密值直通：UnitGetDetailedHealPrediction → GetHealAbsorbs → SetValue
============================================================================]]

local healAbsorbBars = CreateFrame("Frame", "ShingenHealAbsorbBars", UIParent)
healAbsorbBars:SetSize(screenWidth, HEAL_ABSORB_ROWS * BAR_CONFIG.height)
healAbsorbBars:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, -BLOCK_HEIGHT)
healAbsorbBars:SetFrameStrata(BAR_STRATA)
healAbsorbBars:SetFrameLevel(BAR_LEVEL)

local healAbsorbSlots = {}      -- [slot] = { frame, bar, anchor, bodyTex, endTex, calculator, row, unit }
local healAbsorbUnitToSlot = {} -- [unit] = slot

--- player=1, party1..4=2..5, raidN=N
local function GetHealAbsorbUnitValue(unit)
    if unit == "player" then
        return 1
    end
    local partyIndex = string.match(unit, "^party(%d+)$")
    if partyIndex then
        return tonumber(partyIndex) + 1
    end
    local raidIndex = string.match(unit, "^raid(%d+)$")
    if raidIndex then
        return tonumber(raidIndex)
    end
    return 0
end

local function PaintHealAbsorbSlotColors(entry, unitValue)
    local rowR = entry.row / 255
    local unitB = unitValue / 255
    -- 前锚点：(r=行号, g=单位编号, b=0)
    entry.anchor:SetColorTexture(rowR, unitValue / 255, 0, 1)
    -- 条身：(r=行号, g=相对索引, b=单位编号)
    for i, tex in ipairs(entry.bodyTex) do
        tex:SetColorTexture(rowR, i / 255, unitB, 1)
    end
    entry.endTex:SetColorTexture(rowR, (HEAL_ABSORB_BAR_UNITS + 1) / 255, unitB, 1)
end

local function CreateHealAbsorbSlot(slot)
    local row = math.floor((slot - 1) / HEAL_ABSORB_COLS)
    local col = (slot - 1) % HEAL_ABSORB_COLS
    local originX = col * HEAL_ABSORB_SLOT_UNITS * HEAL_ABSORB_UNIT_WIDTH
    local originY = -row * BAR_CONFIG.height
    local rowR = row / 255

    local slotFrame = CreateFrame("Frame", nil, healAbsorbBars)
    slotFrame:SetSize(HEAL_ABSORB_SLOT_UNITS * HEAL_ABSORB_UNIT_WIDTH, BAR_CONFIG.height)
    slotFrame:SetPoint("TOPLEFT", healAbsorbBars, "TOPLEFT", originX, originY)
    slotFrame:Hide()

    -- 条前锚点：r=行号，g=单位编号（绑定时写入），b=0
    local anchor = slotFrame:CreateTexture(nil, "BACKGROUND")
    anchor:SetSize(HEAL_ABSORB_UNIT_WIDTH, BAR_CONFIG.height)
    anchor:SetPoint("TOPLEFT", slotFrame, "TOPLEFT", 0, 0)
    anchor:SetColorTexture(rowR, 0, 0, 1)

    -- 条身背景：r=行号，g=相对索引 1..25，b=单位编号（绑定时写入）
    local bodyTex = {}
    for i = 1, HEAL_ABSORB_BAR_UNITS do
        local tex = slotFrame:CreateTexture(nil, "BACKGROUND")
        tex:SetSize(HEAL_ABSORB_UNIT_WIDTH, BAR_CONFIG.height)
        tex:SetPoint("TOPLEFT", slotFrame, "TOPLEFT", i * HEAL_ABSORB_UNIT_WIDTH, 0)
        tex:SetColorTexture(rowR, i / 255, 0, 1)
        bodyTex[i] = tex
    end

    -- 条右侧终点色块：g=26，绑定时写入单位编号，满格时仍可解码。
    local endTex = slotFrame:CreateTexture(nil, "BACKGROUND")
    endTex:SetSize(HEAL_ABSORB_UNIT_WIDTH, BAR_CONFIG.height)
    endTex:SetPoint("TOPLEFT", slotFrame, "TOPLEFT", (1 + HEAL_ABSORB_BAR_UNITS) * HEAL_ABSORB_UNIT_WIDTH, 0)
    endTex:SetColorTexture(rowR, (HEAL_ABSORB_BAR_UNITS + 1) / 255, 0, 1)

    local bar = CreateFrame("StatusBar", nil, slotFrame)
    bar:SetSize(HEAL_ABSORB_BAR_UNITS * HEAL_ABSORB_UNIT_WIDTH, BAR_CONFIG.height)
    bar:SetPoint("TOPLEFT", slotFrame, "TOPLEFT", HEAL_ABSORB_UNIT_WIDTH, 0)
    StyleHorizontalStatusBar(bar)
    bar:SetFrameLevel(BAR_STATUS_LEVEL)
    bar:SetMinMaxValues(0, 1)
    bar:SetValue(0)

    return {
        frame = slotFrame,
        bar = bar,
        anchor = anchor,
        bodyTex = bodyTex,
        endTex = endTex,
        calculator = CreateUnitHealPredictionCalculator(),
        row = row,
        unit = nil,
    }
end

for slot = 1, HEAL_ABSORB_MAX_SLOTS do
    healAbsorbSlots[slot] = CreateHealAbsorbSlot(slot)
end

function Shingen:UpdateGroupHealAbsorbBar(unit)
    local slot = healAbsorbUnitToSlot[unit]
    if not slot then
        return
    end
    local entry = healAbsorbSlots[slot]
    if not entry or not entry.unit then
        return
    end
    if not UnitExists(unit) then
        entry.bar:SetMinMaxValues(0, 1)
        entry.bar:SetValue(0)
        return
    end
    UnitGetDetailedHealPrediction(unit, nil, entry.calculator)
    local amount = entry.calculator:GetHealAbsorbs()
    entry.bar:SetMinMaxValues(0, entry.calculator:GetMaximumHealth())
    entry.bar:SetValue(amount)
end

function Shingen:ClearGroupHealAbsorbBars()
    wipe(healAbsorbUnitToSlot)
    for slot = 1, HEAL_ABSORB_MAX_SLOTS do
        local entry = healAbsorbSlots[slot]
        entry.unit = nil
        PaintHealAbsorbSlotColors(entry, 0)
        entry.bar:SetMinMaxValues(0, 1)
        entry.bar:SetValue(0)
        entry.frame:Hide()
    end
end

function Shingen:RefreshGroupHealAbsorbBars()
    local groups = self.blocks and self.blocks.groups
    if not groups or not groups.healthPercent then
        self:ClearGroupHealAbsorbBars()
        return
    end

    wipe(healAbsorbUnitToSlot)
    local groupList = self.groupList or {}
    local bound = math.min(#groupList, HEAL_ABSORB_MAX_SLOTS)

    for slot = 1, HEAL_ABSORB_MAX_SLOTS do
        local entry = healAbsorbSlots[slot]
        if slot <= bound then
            local unit = groupList[slot]
            entry.unit = unit
            healAbsorbUnitToSlot[unit] = slot
            PaintHealAbsorbSlotColors(entry, GetHealAbsorbUnitValue(unit))
            entry.frame:Show()
            self:UpdateGroupHealAbsorbBar(unit)
        else
            entry.unit = nil
            PaintHealAbsorbSlotColors(entry, 0)
            entry.bar:SetMinMaxValues(0, 1)
            entry.bar:SetValue(0)
            entry.frame:Hide()
        end
    end
end

healAbsorbBars:RegisterEvent("UNIT_HEALTH")
healAbsorbBars:RegisterEvent("UNIT_MAXHEALTH")
healAbsorbBars:RegisterEvent("UNIT_HEAL_PREDICTION")
healAbsorbBars:RegisterEvent("UNIT_HEAL_ABSORB_AMOUNT_CHANGED")
healAbsorbBars:SetScript("OnEvent", function(_, _, unit)
    if unit and healAbsorbUnitToSlot[unit] then
        Shingen:UpdateGroupHealAbsorbBar(unit)
    end
end)

--[[============================================================================
    AuraContainer（列表来自 ClassBlocks auras + spellId/spellIds）
    单位：player / target / focus；filter：HELPFUL / HARMFUL
    includeSpellIDs 可绑多个 ID：任一存在即显示（AuraSlot 取排序最前的一个）
    参考：AuraContainer_AI_Reference_zh-CN.md（PTR 7）
============================================================================]]

--- 归一化为 includeSpellIDs 集合；支持 spellId、spellIds=number 或 spellIds={ id1, id2 }
local function BuildIncludeSpellIDs(info)
    local set = {}
    if type(info.spellIds) == "table" then
        for _, id in ipairs(info.spellIds) do
            if type(id) == "number" then
                set[id] = true
            end
        end
    elseif type(info.spellIds) == "number" then
        set[info.spellIds] = true
    end
    if type(info.spellId) == "number" then
        set[info.spellId] = true
    end
    return set
end

local function CollectAuraSpellSlots(unitFilter)
    local slots = {}
    local auras = Shingen.blocks and Shingen.blocks.auras
    if not auras then
        return slots
    end
    for index, info in pairs(auras) do
        if type(info) == "table" then
            local unit = info.unit or "player"
            if not unitFilter or unit == unitFilter then
                local includeSpellIDs = BuildIncludeSpellIDs(info)
                if next(includeSpellIDs) then
                    tinsert(slots, {
                        index = index,
                        includeSpellIDs = includeSpellIDs,
                        maxApps = info.maxApps,
                        highPrecision = info.highPrecision == true,
                        name = info.name,
                        unit = unit,
                        filter = info.filter or "HELPFUL",
                    })
                end
            end
        end
    end
    table.sort(slots, function(a, b)
        return a.index < b.index
    end)
    return slots
end

-- maxDuration 非 nil 时会排除永久光环（持续时间为 0）；取足够大的上限以覆盖常规限时光环
local AURA_TIMED_MAX_DURATION = 365 * 24 * 60 * 60
-- 非身份类过滤：maxDuration=0 不匹配任何光环（用于敌对单位上禁用 HELPFUL 等非法身份过滤场景）
local AURA_MATCH_NONE_FILTERS = { maxDuration = 0 }

local function AuraSlotFilters(includeSpellIDs, maxDuration)
    -- 每次新建集合，避免引擎改写原表后 spellId 过滤静默失效
    local spellIds
    if type(includeSpellIDs) == "table" then
        spellIds = {}
        for id, enabled in pairs(includeSpellIDs) do
            if enabled then
                spellIds[id] = true
            end
        end
    end
    local filters = {
        includeSpellIDs = spellIds,
    }
    if maxDuration ~= nil then
        filters.maxDuration = maxDuration
    end
    return filters
end

--- 敌对单位上 HELPFUL / 友方单位上 HARMFUL 时 includeSpellIDs 会被忽略，槽位可能误匹配任意光环。
--- 仅在反应允许的场景启用对应 filter。
local function IsAuraFilterAllowedForUnit(unit, filter)
    if not UnitExists(unit) then
        return false
    end
    if filter == "HELPFUL" or filter == "HELPFUL|PLAYER" then
        return UnitCanAssist("player", unit) and true or false
    end
    if filter == "HARMFUL" or filter == "HARMFUL|PLAYER" then
        return UnitCanAttack("player", unit) and not UnitCanAssist("player", unit)
    end
    return true
end

local function AuraBlockXOffset(index)
    return (index - 1) * BLOCK_FIX_CONFIG.blockWidth
end

local function ConfigureAuraButtonMouse(button)
    button:SetMouseMotionEnabled(AURA_ENABLE_MOUSE)
    if AURA_ENABLE_MOUSE then
        button:SetHideTooltipInCombat(true)
    end
end

local function AnchorAuraPixelButton(button, index, hasApplications)
    button:SetSize(AURA_BLOCK_W * (hasApplications and 2 or 1), AURA_BLOCK_H)
    button:SetClipsChildren(true)
    ConfigureAuraButtonMouse(button)
    button:SetPoint("TOPLEFT", UIParent, "TOPLEFT", AuraBlockXOffset(index), 0)
end

local function CreateAuraPixelCell(button, index, offset, blue)
    local cell = CreateFrame("Frame", nil, button)
    cell:SetSize(AURA_BLOCK_W, AURA_BLOCK_H)
    cell:SetPoint("TOPLEFT", button, "TOPLEFT", offset * AURA_BLOCK_W, 0)
    cell:SetClipsChildren(true)
    cell:EnableMouse(false)

    local bg = cell:CreateTexture(nil, "BACKGROUND")
    bg:SetAllPoints(cell)
    local r, g = EncodeBlockChannels(index)
    bg:SetColorTexture(r, g, blue, 1)
    return cell
end

local applicationFormatters = {}

local function GetApplicationFormatter(index)
    if applicationFormatters[index] then
        return applicationFormatters[index]
    end

    local formatter = C_StringUtil.CreateNumericRuleFormatter()
    local rules = {}
    local scheme = math.floor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN
    -- R/G 标识格子，B 编码层数；超过 255 层时沿用最后一条规则。
    for count = 0, 255 do
        rules[#rules + 1] = {
            threshold = count,
            format = string.format("|cFF%02X%02X%02X%s|r",
                scheme, position, count, AURA_DURATION_CHAR),
        }
    end
    formatter:SetBreakpoints(rules)
    applicationFormatters[index] = formatter
    return formatter
end

local function SetupAuraApplicationPixel(button, index)
    local cell = CreateAuraPixelCell(button, index, 1, 0)
    local count = cell:CreateFontString(nil, "ARTWORK", "GameFontNormal")
    count:SetPoint("CENTER", cell, "CENTER", 0, 0)
    count:SetJustifyH("CENTER")
    count:SetJustifyV("MIDDLE")
    count:SetFontHeight(88)
    count:SetFixedColor(false)
    button:SetApplicationCount(count, { formatter = GetApplicationFormatter(index) })
end

--- 对齐 CreateTexture(i, b)：绿通道编码索引，蓝通道将不足 1 秒钳为 1，其余编码到 255
local function MakeDurationColorCurve(index, highPrecision)
    local curve = C_CurveUtil.CreateColorCurve()
    curve:SetType(Enum.LuaCurveType.Linear)
    local r, g = EncodeBlockChannels(index)
    if highPrecision then
        -- 与 castCurve 相同的 0–25.5 秒映射，同时保留定位用的 R/G 通道。
        curve:AddPoint(0, CreateColor(r, g, 0, 1))
        curve:AddPoint(25.5, CreateColor(r, g, 1, 1))
    else
        curve:AddPoint(0, CreateColor(r, g, 1 / 255, 1))
        curve:AddPoint(1, CreateColor(r, g, 1 / 255, 1))
        curve:AddPoint(255, CreateColor(r, g, 1, 1))
    end
    return curve
end

--- 永久光环槽：整格底层 b=1（无 DurationText）
local function SetupPermanentAuraPixel(button, index, hasApplications)
    AnchorAuraPixelButton(button, index, hasApplications)
    CreateAuraPixelCell(button, index, 0, 1)
    if hasApplications then
        SetupAuraApplicationPixel(button, index + 1)
    end
end

--- 职责覆盖槽：光环存在时保留职责像素的索引通道，并把数值通道覆盖为 0。
local function SetupZeroAuraPixel(button, index)
    AnchorAuraPixelButton(button, index)
    button:SetFrameLevel((button:GetFrameLevel() or 0) + 1)
    local bg = button:CreateTexture(nil, "ARTWORK")
    bg:SetAllPoints(button)
    local r, g = EncodeBlockChannels(index)
    bg:SetColorTexture(r, g, 0, 1)
end

--- 限时光环槽：底层 b=0，█ 用剩余时间曲线；叠在永久槽之上
local function SetupTimedAuraDuration(button, index, hasApplications, highPrecision)
    AnchorAuraPixelButton(button, index, hasApplications)
    button:SetFrameLevel((button:GetFrameLevel() or 0) + 2)

    local cell = CreateAuraPixelCell(button, index, 0, 0)

    local duration = cell:CreateFontString(nil, "ARTWORK", "GameFontNormal")
    duration:SetPoint("CENTER", cell, "CENTER", 0, 0)
    duration:SetJustifyH("CENTER")
    duration:SetJustifyV("MIDDLE")
    button:SetDurationText(duration, {
        textFormat = {
            formatString = AURA_DURATION_CHAR,
            components = {},
        },
        textColor = {
            curve = MakeDurationColorCurve(index, highPrecision),
            property = Enum.DurationTextBindingProperty.RemainingDuration,
        },
    })
    if hasApplications then
        SetupAuraApplicationPixel(button, index + 1)
    end
end

local function MakePermanentSlotInitializer(index, hasApplications)
    return function(button)
        SetupPermanentAuraPixel(button, index, hasApplications)
    end
end

local function MakeTimedSlotInitializer(index, hasApplications, highPrecision)
    return function(button)
        SetupTimedAuraDuration(button, index, hasApplications, highPrecision)
    end
end

local function MakeZeroSlotInitializer(index)
    return function(button)
        SetupZeroAuraPixel(button, index)
    end
end

local function AddDurationAuraSlotPair(container, slotKeyPrefix, filter, includeSpellIDs, index, maxApps, highPrecision)
    local hasApplications = maxApps == true
    -- 先限时后永久：若容器对 auraInstance 互斥分配，避免限时光环被永久槽抢走。
    -- 限时槽：maxDuration 排除永久；底层 b=0 + █ 曲线
    container:AddAuraSlot(slotKeyPrefix .. "_timed_" .. index, filter, {
        candidateFilters = AuraSlotFilters(includeSpellIDs, AURA_TIMED_MAX_DURATION),
        sortMethod = AuraContainerSortMethod.Expiration,
        sortDirection = AuraContainerSortDirection.Normal,
        initializeFrame = MakeTimedSlotInitializer(index, hasApplications, highPrecision),
    })
    -- 永久槽：无 maxDuration；永久命中时整格 b=1（限时若也命中则被上层限时槽盖住）
    container:AddAuraSlot(slotKeyPrefix .. "_permanent_" .. index, filter, {
        candidateFilters = AuraSlotFilters(includeSpellIDs),
        sortMethod = AuraContainerSortMethod.Expiration,
        sortDirection = AuraContainerSortDirection.Normal,
        initializeFrame = MakePermanentSlotInitializer(index, hasApplications),
    })

    container.shingenAuraSlots = container.shingenAuraSlots or {}
    tinsert(container.shingenAuraSlots, {
        keyPrefix = slotKeyPrefix,
        index = index,
        filter = filter,
        includeSpellIDs = includeSpellIDs,
    })
end

function Shingen:AddNameplateAuraPixelSlots(container, slotKeyPrefix, includeSpellIDs, index, isPlayer, maxApps, highPrecision)
    local filter = isPlayer == true and "HARMFUL|PLAYER" or "HARMFUL"
    AddDurationAuraSlotPair(container, slotKeyPrefix, filter, includeSpellIDs, index, maxApps, highPrecision)
end

local function ApplyUnitAuraReactionFilters(container, unit)
    local slots = container and container.shingenAuraSlots
    if not slots then
        return
    end
    for _, slot in ipairs(slots) do
        local timedKey = slot.keyPrefix .. "_timed_" .. slot.index
        local permanentKey = slot.keyPrefix .. "_permanent_" .. slot.index
        if IsAuraFilterAllowedForUnit(unit, slot.filter) then
            container:SetAuraSlotCandidateFilters(
                timedKey,
                AuraSlotFilters(slot.includeSpellIDs, AURA_TIMED_MAX_DURATION)
            )
            container:SetAuraSlotCandidateFilters(
                permanentKey,
                AuraSlotFilters(slot.includeSpellIDs)
            )
        else
            -- 不用空 includeSpellIDs：非法身份场景下 SpellID 过滤会被忽略
            container:SetAuraSlotCandidateFilters(timedKey, AURA_MATCH_NONE_FILTERS)
            container:SetAuraSlotCandidateFilters(permanentKey, AURA_MATCH_NONE_FILTERS)
        end
    end
end

local function KickAuraContainer(container, unit)
    if not container then
        return
    end
    if unit then
        container.shingenUnit = unit
        container:SetUnit(unit)
    end
end

--- 重绑全部光环槽的 spellId 候选过滤，并强制容器重新分配光环
--- 顺序：SetUnit → SetAuraSlotCandidateFilters → UpdateAllAuras（避免 SetUnit 冲掉过滤）
local function RebindContainerSpellFilters(container, unit)
    if not container then
        return
    end
    local bindUnit = unit or container.shingenUnit
    KickAuraContainer(container, bindUnit)

    if container.shingenAuraSlots then
        ApplyUnitAuraReactionFilters(container, bindUnit or "player")
    end
    if container.shingenSpellIdSlots then
        for _, slot in ipairs(container.shingenSpellIdSlots) do
            container:SetAuraSlotCandidateFilters(slot.key, AuraSlotFilters(slot.includeSpellIDs))
        end
    end
    if container.shingenDispelDurationSlots then
        for _, slot in ipairs(container.shingenDispelDurationSlots) do
            -- 每次重建过滤表，保持各类独立且不受职业驱散能力影响。
            container:SetAuraSlotCandidateFilters(slot.key, {
                includeDispelTypes = { [slot.auraType] = true },
            })
        end
    end
    if container.shingenUnitDispelSlots then
        local canAttack = bindUnit and UnitCanAttack("player", bindUnit)
        local canAssist = bindUnit and UnitCanAssist("player", bindUnit)
        for _, slot in ipairs(container.shingenUnitDispelSlots) do
            local enabled = (slot.reaction == "enemy" and canAttack and not canAssist)
                or (slot.reaction == "friend" and canAssist)
            local source = slot.reaction == "enemy"
                and Shingen.includeOffensiveDispelTypes
                or Shingen.includeDispelTypes
            local includeDispelTypes = {}
            if enabled and type(source) == "table" then
                for name, canDispel in pairs(source) do
                    if canDispel then
                        includeDispelTypes[name] = true
                    end
                end
            end
            if next(includeDispelTypes) then
                container:SetAuraSlotCandidateFilters(slot.key, {
                    includeDispelTypes = includeDispelTypes,
                })
            else
                container:SetAuraSlotCandidateFilters(slot.key, AURA_MATCH_NONE_FILTERS)
            end
        end
    end

    if container.UpdateAllAuras then
        container:UpdateAllAuras()
    end
end

-- 驱散类型 -> 蓝通道编码（防御驱散与进攻驱散共用）
local DISPEL_TYPE_COLOR_IDS = {
    Magic = 1,
    Curse = 2,
    Disease = 3,
    Poison = 4,
    Enrage = 9,
    Bleed = 11,
}

--- 驱散像素：固定纹理 + 按驱散类型写死颜色（非剩余时间）
local function MakeDispelColorMap(index)
    local r, g = EncodeBlockChannels(index)
    local map = {}
    for name, id in pairs(DISPEL_TYPE_COLOR_IDS) do
        map[name] = CreateColor(r, g, id / 255, 1)
    end
    return map
end

local function SetupDispelTypePixel(button, index, showWhenHarmful, showWhenHelpful)
    button:SetSize(AURA_BLOCK_W, AURA_BLOCK_H)
    button:SetClipsChildren(true)
    ConfigureAuraButtonMouse(button)
    button:SetPoint("TOPLEFT", UIParent, "TOPLEFT", AuraBlockXOffset(index), 0)

    local tex = button:CreateTexture(nil, "ARTWORK")
    tex:SetAllPoints(button)
    tex:SetTexture("Interface\\ChatFrame\\ChatFrameBackground")
    tex:SetVertexColor(1, 1, 1, 1)

    button:AddDispelTypeTexture(tex, {
        showWhenHarmful = showWhenHarmful ~= false,
        showWhenHelpful = showWhenHelpful == true,
        showWithoutDispelType = false,
        style = Enum.CustomAuraButtonDispelTypeTextureStyle.PreserveAsset,
        customDispelColorMap = MakeDispelColorMap(index),
    })
end

local function MakeDispelSlotInitializer(index, showWhenHarmful, showWhenHelpful)
    return function(button)
        SetupDispelTypePixel(button, index, showWhenHarmful, showWhenHelpful)
    end
end

local function ReleaseFrame(frame)
    if not frame then
        return
    end
    frame:SetEnabled(false)
    frame:Hide()
    frame:SetParent(nil)
end

local UNIT_AURA_CONTAINER_KEYS = {
    player = "PlayerAuraContainer",
    target = "TargetAuraContainer",
    focus = "FocusAuraContainer",
    boss1 = "Boss1AuraContainer",
    boss2 = "Boss2AuraContainer",
    boss3 = "Boss3AuraContainer",
    boss4 = "Boss4AuraContainer",
    boss5 = "Boss5AuraContainer",
}

function Shingen:ReleaseUnitAuraContainers()
    for _, key in pairs(UNIT_AURA_CONTAINER_KEYS) do
        ReleaseFrame(Shingen[key])
        Shingen[key] = nil
    end
end

-- 兼容旧名
function Shingen:ReleasePlayerAuraContainers()
    self:ReleaseUnitAuraContainers()
end

local function GetUnitDispelStateIndex(unit)
    local stateBlocks = Shingen.blocks and Shingen.blocks.state
    if not stateBlocks then
        return nil
    end
    if unit == "target" then
        return stateBlocks["目标驱散类型"]
    elseif unit == "focus" then
        return stateBlocks["焦点驱散类型"]
    end
end

local function AddUnitDispelSlots(container, unit, index)
    if not index then
        return
    end

    local slots = {
        {
            key = unit .. "_dispel_helpful",
            filter = "HELPFUL",
            reaction = "enemy",
            initializeFrame = MakeDispelSlotInitializer(index, false, true),
        },
        {
            key = unit .. "_dispel_harmful",
            filter = "HARMFUL",
            reaction = "friend",
            initializeFrame = MakeDispelSlotInitializer(index, true, false),
        },
    }
    for _, slot in ipairs(slots) do
        container:AddAuraSlot(slot.key, slot.filter, {
            candidateFilters = AURA_MATCH_NONE_FILTERS,
            sortMethod = AuraContainerSortMethod.Expiration,
            sortDirection = AuraContainerSortDirection.Normal,
            initializeFrame = slot.initializeFrame,
        })
    end
    container.shingenUnitDispelSlots = slots
end

-- 玩家与队伍共用同类减益的最长剩余秒数编码，不受职业驱散能力影响。
local DISPEL_DURATION_FIELDS = {
    { field = "dispelMagic", stateName = "魔法", auraType = "Magic" },
    { field = "dispelCurse", stateName = "诅咒", auraType = "Curse" },
    { field = "dispelDisease", stateName = "疾病", auraType = "Disease" },
    { field = "dispelPoison", stateName = "中毒", auraType = "Poison" },
    { field = "dispelBleed", stateName = "流血", auraType = "Bleed" },
}

local function MakeDispelDurationSlotInitializer(index)
    return function(button)
        AnchorAuraPixelButton(button, index)
        -- 原生计时文字在永久光环上停用；保留 255 底色。无候选时整个按钮隐藏，露出 0。
        local cell = CreateAuraPixelCell(button, index, 0, 1)
        local duration = cell:CreateFontString(nil, "ARTWORK", "GameFontNormal")
        duration:SetPoint("CENTER", cell, "CENTER", 0, 0)
        duration:SetJustifyH("CENTER")
        duration:SetJustifyV("MIDDLE")
        button:SetDurationText(duration, {
            textFormat = { formatString = AURA_DURATION_CHAR, components = {} },
            textColor = {
                curve = MakeDurationColorCurve(index),
                property = Enum.DurationTextBindingProperty.RemainingDuration,
            },
        })
    end
end

local function CollectPlayerDispelDefs(unit)
    local defs = {}
    local stateBlocks = Shingen.blocks and Shingen.blocks.state
    if unit ~= "player" or not stateBlocks then return defs end
    for _, def in ipairs(DISPEL_DURATION_FIELDS) do
        local index = stateBlocks[def.stateName]
        if index then
            tinsert(defs, { index = index, auraType = def.auraType })
        end
    end
    return defs
end

local function AddPlayerDispelSlots(container, defs)
    container.shingenDispelDurationSlots = {}
    for _, def in ipairs(defs) do
        local key = "player_dispel_" .. def.auraType
        container:AddAuraSlot(key, "HARMFUL", {
            candidateFilters = { includeDispelTypes = { [def.auraType] = true } },
            sortMethod = AuraContainerSortMethod.ExpirationOnly,
            sortDirection = AuraContainerSortDirection.Reverse,
            initializeFrame = MakeDispelDurationSlotInitializer(def.index),
        })
        tinsert(container.shingenDispelDurationSlots, { key = key, auraType = def.auraType })
    end
end
local function CreateUnitAuraDurationSlots(unit, spellSlots, dispelIndex)
    local playerDispelDefs = CollectPlayerDispelDefs(unit)
    if (not spellSlots or #spellSlots == 0) and not dispelIndex and #playerDispelDefs == 0 then
        return
    end

    local key = UNIT_AURA_CONTAINER_KEYS[unit]
    if not key then
        return
    end

    EnsureAuraContainerLoaded()

    local frameName = "Shingen" .. unit:gsub("^%l", string.upper) .. "AuraDurationSlots"
    local durationSlots = CreateFrame("AuraContainer", frameName, UIParent, "CustomAuraContainerTemplate")
    durationSlots:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, 0)
    durationSlots:SetUnit(unit)
    durationSlots:SetEnabled(true)
    durationSlots:SetFrameStrata(AURA_DURATION_STRATA)
    durationSlots:SetFrameLevel(AURA_DURATION_LEVEL)

    for _, info in ipairs(spellSlots) do
        local filter = info.filter or "HELPFUL"
        AddDurationAuraSlotPair(durationSlots, "duration_index", filter, info.includeSpellIDs, info.index, info.maxApps, info.highPrecision)
    end

    AddUnitDispelSlots(durationSlots, unit, dispelIndex)
    AddPlayerDispelSlots(durationSlots, playerDispelDefs)

    Shingen[key] = durationSlots
    durationSlots.shingenUnit = unit
    ApplyUnitAuraReactionFilters(durationSlots, unit)
    RebindContainerSpellFilters(durationSlots, unit)
end

function Shingen:RefreshUnitAuraContainers()
    for unit, key in pairs(UNIT_AURA_CONTAINER_KEYS) do
        if not Shingen[key] then
            local spellSlots = CollectAuraSpellSlots(unit)
            local dispelIndex = GetUnitDispelStateIndex(unit)
            if #spellSlots > 0 or dispelIndex or #CollectPlayerDispelDefs(unit) > 0 then
                CreateUnitAuraDurationSlots(unit, spellSlots, dispelIndex)
            end
        end
    end
end

--- 切换 target/focus 时：按敌友启用对应 filter，并整表刷新
function Shingen:UpdateUnitAuraContainer(unit)
    local key = UNIT_AURA_CONTAINER_KEYS[unit]
    if not key then
        return
    end
    RebindContainerSpellFilters(Shingen[key], unit)
end

-- 兼容旧名
function Shingen:RefreshPlayerAuraContainers()
    self:RefreshUnitAuraContainers()
end

--[[============================================================================
    队伍成员 AuraContainer
    配置：
      groups.aura[offset] = { name, spellId/spellIds, maxApps? }  -- 默认 HELPFUL|PLAYER，层数格紧随剩余时间格
      groups.dispelMagic/dispelCurse/dispelDisease/dispelPoison/dispelBleed = offset
    像素：start + (memberIndex-1)*num + offset
    驱散蓝通道：同类最长剩余秒数；无光环=0，永久/超过255秒=255，不足1秒=1
============================================================================]]

local GROUP_ROLE_ZERO_AURA_ID = 27827
local groupAuraContainers = {}        -- [memberIndex] = AuraContainer
local groupRoleOverlayContainers = {} -- [memberIndex] = AuraContainer
local groupPlayerDebuffContainers = {} -- [memberIndex][rank] = { host, container }
local PLAYER_DEBUFF_FIELDS = { "playerDebuff1", "playerDebuff2", "playerDebuff3" }

local function CollectGroupAuraDefs(auraTable)
    local defs = {}
    if type(auraTable) ~= "table" then
        return defs
    end
    for offset, info in pairs(auraTable) do
        if type(offset) == "number" and type(info) == "table" then
            local includeSpellIDs = BuildIncludeSpellIDs(info)
            if next(includeSpellIDs) then
                tinsert(defs, {
                    offset = offset,
                    includeSpellIDs = includeSpellIDs,
                    name = info.name,
                    maxApps = info.maxApps,
                    highPrecision = info.highPrecision == true,
                })
            end
        end
    end
    table.sort(defs, function(a, b)
        return a.offset < b.offset
    end)
    return defs
end

local function GroupAuraPixelIndex(groups, memberIndex, offset)
    return groups.start + (memberIndex - 1) * groups.num + offset
end


local function CollectGroupDispelDefs(groups)
    local defs = {}
    for _, def in ipairs(DISPEL_DURATION_FIELDS) do
        if groups[def.field] then
            tinsert(defs, { offset = groups[def.field], auraType = def.auraType })
        end
    end
    return defs
end


function Shingen:ReleaseGroupAuraContainers()
    for memberIndex, container in pairs(groupAuraContainers) do
        ReleaseFrame(container)
        groupAuraContainers[memberIndex] = nil
    end
    for memberIndex, container in pairs(groupRoleOverlayContainers) do
        ReleaseFrame(container)
        groupRoleOverlayContainers[memberIndex] = nil
    end
    for memberIndex, entries in pairs(groupPlayerDebuffContainers) do
        for _, entry in pairs(entries) do
            ReleaseFrame(entry.container)
            entry.host:Hide()
            entry.host:SetParent(nil)
        end
        groupPlayerDebuffContainers[memberIndex] = nil
    end
end

-- 三个独立分组使用同一原生排序；裁剪每组的第 N 个位置，避免槽位重复选中第一个光环。
local function CreateGroupPlayerDebuffContainer(memberIndex, rank, offset, groups)
    EnsureAuraContainerLoaded()
    local index = GroupAuraPixelIndex(groups, memberIndex, offset)
    local host = CreateFrame("Frame", nil, UIParent)
    host:SetSize(AURA_BLOCK_W, AURA_BLOCK_H)
    host:SetPoint("TOPLEFT", UIParent, "TOPLEFT", AuraBlockXOffset(index), 0)
    host:SetClipsChildren(true)
    host:SetFrameStrata(AURA_DURATION_STRATA)
    host:SetFrameLevel(AURA_DURATION_LEVEL)
    local container = CreateFrame("AuraContainer", nil, host, "CustomAuraContainerTemplate")
    container:SetPoint("TOPLEFT", host, "TOPLEFT", -(rank - 1) * AURA_BLOCK_W, 0)
    container:SetFlowLayoutPadding(0, 0, 0, 0)
    container:SetFlowLayoutMaximumLineSize(AURA_BLOCK_W * 3 + 1)
    local r, g = EncodeBlockChannels(index)
    local curve = C_CurveUtil.CreateColorCurve()
    curve:SetType(Enum.LuaCurveType.Linear)
    -- 永久光环总时长为 0，沿用现有光环的 255 表示；限时值不足 1 秒为 1。
    curve:AddPoint(0, CreateColor(r, g, 1, 1))
    curve:AddPoint(0.001, CreateColor(r, g, 1 / 255, 1))
    curve:AddPoint(1, CreateColor(r, g, 1 / 255, 1))
    curve:AddPoint(255, CreateColor(r, g, 1, 1))
    container:AddAuraGroup("player_debuff", "HARMFUL", {
        candidateFilters = { isFromPlayerOrPlayerPet = true },
        maxFrameCount = 3,
        sortMethod = AuraContainerSortMethod.Default,
        sortDirection = AuraContainerSortDirection.Normal,
        layout = { elementSpacing = 0, elementWidth = AURA_BLOCK_W, elementHeight = AURA_BLOCK_H },
        initializeFrame = function(button)
            button:SetSize(AURA_BLOCK_W, AURA_BLOCK_H)
            button:SetClipsChildren(true)
            ConfigureAuraButtonMouse(button)
            local text = button:CreateFontString(nil, "ARTWORK", "GameFontNormal")
            text:SetPoint("CENTER", button, "CENTER", 0, 0)
            text:SetJustifyH("CENTER")
            text:SetJustifyV("MIDDLE")
            text:SetFontHeight(88)
            text:SetFixedColor(false)
            local binding = C_DurationUtil.CreateDurationTextBinding()
            binding:SetZeroDurationText(AURA_DURATION_CHAR)
            button:SetDurationText(text, {
                binding = binding,
                textFormat = { formatString = AURA_DURATION_CHAR, components = {} },
                textColor = { curve = curve, property = Enum.DurationTextBindingProperty.TotalDuration },
            })
        end,
    })
    return { host = host, container = container }
end

local function CreateGroupMemberRoleOverlayContainer(memberIndex, groups)
    EnsureAuraContainerLoaded()

    local container = CreateFrame("AuraContainer", "ShingenGroupRoleOverlaySlots_" .. memberIndex, UIParent,
                                  "CustomAuraContainerTemplate")
    container:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, 0)
    container:SetEnabled(true)
    container:SetFrameStrata(AURA_DURATION_STRATA)
    container:SetFrameLevel(AURA_DURATION_LEVEL + 1)

    local pixelIndex = GroupAuraPixelIndex(groups, memberIndex, groups.role)
    local slotKey = "group_" .. memberIndex .. "_role_zero"
    local includeSpellIDs = { [GROUP_ROLE_ZERO_AURA_ID] = true }
    container:AddAuraSlot(slotKey, "HELPFUL", {
        candidateFilters = AuraSlotFilters(includeSpellIDs),
        sortMethod = AuraContainerSortMethod.Expiration,
        sortDirection = AuraContainerSortDirection.Normal,
        initializeFrame = MakeZeroSlotInitializer(pixelIndex),
    })
    container.shingenSpellIdSlots = {
        {
            key = slotKey,
            includeSpellIDs = includeSpellIDs,
        },
    }

    return container
end

local function CreateGroupMemberAuraContainer(memberIndex, groups, auraDefs, dispelDefs)
    EnsureAuraContainerLoaded()

    local container = CreateFrame("AuraContainer", "ShingenGroupAuraSlots_" .. memberIndex, UIParent,
                                  "CustomAuraContainerTemplate")
    container:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, 0)
    container:SetEnabled(true)
    container:SetFrameStrata(AURA_DURATION_STRATA)
    container:SetFrameLevel(AURA_DURATION_LEVEL)

    for _, def in ipairs(auraDefs) do
        local pixelIndex = GroupAuraPixelIndex(groups, memberIndex, def.offset)
        if pixelIndex > 0 and pixelIndex <= BLOCK_FIX_CONFIG.capacity then
            -- 救赎之魂（27827）可能由其他牧师施加；该槽只按 HELPFUL 筛选，不能限制 PLAYER。
            local filter = def.includeSpellIDs[27827] and "HELPFUL" or "HELPFUL|PLAYER"
            AddDurationAuraSlotPair(
                container,
                "group_" .. memberIndex .. "_aura_" .. def.offset,
                filter,
                def.includeSpellIDs,
                pixelIndex,
                def.maxApps,
                def.highPrecision
            )
        end
    end

    container.shingenDispelDurationSlots = {}
    for _, def in ipairs(dispelDefs) do
        local pixelIndex = GroupAuraPixelIndex(groups, memberIndex, def.offset)
        if pixelIndex > 0 and pixelIndex <= BLOCK_FIX_CONFIG.capacity then
            local key = "group_" .. memberIndex .. "_dispel_" .. def.auraType
            container:AddAuraSlot(key, "HARMFUL", {
                candidateFilters = { includeDispelTypes = { [def.auraType] = true } },
                sortMethod = AuraContainerSortMethod.ExpirationOnly,
                sortDirection = AuraContainerSortDirection.Reverse,
                initializeFrame = MakeDispelDurationSlotInitializer(pixelIndex),
            })
            tinsert(container.shingenDispelDurationSlots, { key = key, auraType = def.auraType })
        end
    end

    return container
end

--- 按当前 groupList 为每个成员创建/绑定单位光环槽
function Shingen:RefreshGroupAuraContainers()
    local groups = Shingen.blocks and Shingen.blocks.groups
    if not groups or not groups.start or not groups.num then
        self:ReleaseGroupAuraContainers()
        return
    end

    local auraDefs = CollectGroupAuraDefs(groups.aura)
    local dispelDefs = CollectGroupDispelDefs(groups)
    local needsAuraContainer = #auraDefs > 0 or #dispelDefs > 0
    local needsPlayerDebuffs = groups.playerDebuff1 or groups.playerDebuff2 or groups.playerDebuff3
    local needsRoleOverlay = groups.role ~= nil
    if not needsAuraContainer and not needsRoleOverlay and not needsPlayerDebuffs then
        self:ReleaseGroupAuraContainers()
        return
    end

    local groupList = Shingen.groupList or {}
    local group = Shingen.group or {}
    local usedAuraContainers = {}
    local usedRoleOverlayContainers = {}
    local usedPlayerDebuffContainers = {}

    for _, unit in ipairs(groupList) do
        local obj = group[unit]
        if obj and obj.index then
            local memberIndex = obj.index
            if needsPlayerDebuffs then
                usedPlayerDebuffContainers[memberIndex] = true
                local entries = groupPlayerDebuffContainers[memberIndex]
                if not entries then entries = {}; groupPlayerDebuffContainers[memberIndex] = entries end
                for rank, field in ipairs(PLAYER_DEBUFF_FIELDS) do
                    local offset = groups[field]
                    if offset then
                        local index = GroupAuraPixelIndex(groups, memberIndex, offset)
                        if index > 0 and index <= BLOCK_FIX_CONFIG.capacity then
                            local entry = entries[rank]
                            if not entry then
                                entry = CreateGroupPlayerDebuffContainer(memberIndex, rank, offset, groups)
                                entries[rank] = entry
                            end
                            entry.unit = unit
                            entry.container:SetUnit(unit)
                            entry.container:SetEnabled(true)
                            entry.host:Show()
                            entry.container:Show()
                        end
                    end
                end
            end
            if needsAuraContainer then
                usedAuraContainers[memberIndex] = true
                local container = groupAuraContainers[memberIndex]
                if not container then
                    container = CreateGroupMemberAuraContainer(memberIndex, groups, auraDefs, dispelDefs)
                    groupAuraContainers[memberIndex] = container
                end
                container.shingenUnit = unit
                RebindContainerSpellFilters(container, unit)
                container:SetEnabled(true)
                container:Show()
            end
            if needsRoleOverlay then
                usedRoleOverlayContainers[memberIndex] = true
                local roleContainer = groupRoleOverlayContainers[memberIndex]
                if not roleContainer then
                    roleContainer = CreateGroupMemberRoleOverlayContainer(memberIndex, groups)
                    groupRoleOverlayContainers[memberIndex] = roleContainer
                end
                roleContainer.shingenUnit = unit
                RebindContainerSpellFilters(roleContainer, unit)
                roleContainer:SetEnabled(true)
                roleContainer:Show()
            end
        end
    end

    for memberIndex, container in pairs(groupAuraContainers) do
        if not usedAuraContainers[memberIndex] then
            container:SetEnabled(false)
            container:Hide()
        end
    end
    for memberIndex, container in pairs(groupRoleOverlayContainers) do
        if not usedRoleOverlayContainers[memberIndex] then
            container:SetEnabled(false)
            container:Hide()
        end
    end
    for memberIndex, entries in pairs(groupPlayerDebuffContainers) do
        if not usedPlayerDebuffContainers[memberIndex] then
            for _, entry in pairs(entries) do
                entry.container:SetEnabled(false)
                entry.host:Hide()
            end
        end
    end
end

--- 过场后重绑全部光环槽的 spellId / 驱散过滤，避免槽位落到“第一个光环”。
--- 登录后只重绑过滤，不修改受限 AuraButton 布局。
function Shingen:RebindAuraSpellFilters()
    for _, unit in ipairs(UNIT_AURA_REBIND_ORDER) do
        local key = UNIT_AURA_CONTAINER_KEYS[unit]
        RebindContainerSpellFilters(Shingen[key], unit)
    end

    RefreshAllCreatedCountPixels()

    local groupIndices = {}
    for memberIndex in pairs(groupAuraContainers) do
        tinsert(groupIndices, memberIndex)
    end
    table.sort(groupIndices)
    for _, memberIndex in ipairs(groupIndices) do
        local container = groupAuraContainers[memberIndex]
        RebindContainerSpellFilters(container, container.shingenUnit)
    end

    local roleOverlayIndices = {}
    for memberIndex in pairs(groupRoleOverlayContainers) do
        tinsert(roleOverlayIndices, memberIndex)
    end
    table.sort(roleOverlayIndices)
    for _, memberIndex in ipairs(roleOverlayIndices) do
        local container = groupRoleOverlayContainers[memberIndex]
        RebindContainerSpellFilters(container, container.shingenUnit)
    end

    for _, entries in pairs(groupPlayerDebuffContainers) do
        for _, entry in pairs(entries) do
            if entry.unit then
                entry.container:SetUnit(entry.unit)
                entry.container:UpdateAllAuras()
            end
        end
    end

end
