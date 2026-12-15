local addon, ns = ...
local screenWidth = GetScreenWidth()

--[[============================================================================
    可修改配置（置顶）
============================================================================]]

-- 双行色条（Row 0 主行 + 姓名板 / Row 1 队伍合并行：起始锚点 + 160 格生命 RGB24 + 索引格 + 终止格）
-- 索引行数据色块容量分档：255 / 510 / 765 / 1020 / 1275 / 1530（单行上限）。
-- 每行在最后一个数据格之后画一格恒定纯红的终止色块，扫描端读到它即结束该行扫描。
local BLOCK_FIX_TIERS = { 255, 510, 765, 1020, 1275, 1530 }
local BLOCK_SCHEME_SPAN = 255          -- 每套索引方案容纳的索引数（r 通道区分第几套）
local BLOCK_END_COLOR = { 1, 0, 0, 1 } -- 终止色块颜色（纯红 255,0,0）
local BLOCK_HEIGHT = 1                 -- 色块高度
local BLOCK_SPACING = 0                -- 色块间距
local COLOR_BARS_STRATA = "TOOLTIP"
local COLOR_BARS_LEVEL = 9001

-- 低 UI 缩放下确保每行至少覆盖 1.25 物理像素，防止任意一行落入像素缝隙。
local effectiveScale = (UIParent and UIParent.GetEffectiveScale and UIParent:GetEffectiveScale()) or 1
local ROW_HEIGHT = (effectiveScale > 0 and effectiveScale < 1)
    and (1.25 / effectiveScale)
    or BLOCK_HEIGHT

-- 队伍合并行（FuyutsuiGroupBar）位于 Row 1（紧贴主行下方）：
-- 第 0 格起始锚点 (0, 2, 161) + 第 1..160 格（40 队员 × 4 RGB24 生命格）+ 第 161..160+capacity 格（队伍索引格）+ 纯红终止格。
local GROUP_HEALTH_MAX_SLOTS = 40
local GROUP_HEALTH_FIELDS_PER_SLOT = 4
local GROUP_HEALTH_CELL_COUNT = GROUP_HEALTH_MAX_SLOTS * GROUP_HEALTH_FIELDS_PER_SLOT
local GROUP_ROW_START_COLOR = { 0, 2 / 255, 161 / 255, 1 }

-- AuraContainer 计时色块（█）
local AURA_BLOCK_HEIGHT = ROW_HEIGHT -- 高与行高一致；宽由所属行决定
local AURA_DURATION_CHAR = "█"
local AURA_ENABLE_MOUSE = false      -- false = 关闭悬停提示
local AURA_DURATION_STRATA = "TOOLTIP"
local AURA_DURATION_LEVEL = 9003

--[[============================================================================
    派生尺寸与双行索引色条（主行 Row 0 / 队伍合并行 Row 1）
============================================================================]]

local BLOCK_MAX_CAPACITY = BLOCK_FIX_TIERS[#BLOCK_FIX_TIERS]
local RGB_MARKER_BASE_RED = BLOCK_MAX_CAPACITY / BLOCK_SCHEME_SPAN -- 普通方案用 R=0..5，两格 RGB 定位格用 R=6..11

local AURA_BLOCK_H = AURA_BLOCK_HEIGHT

--- 索引按每 255 个一套分方案：r = 方案序号/255，g = 套内序号/255。
--- 1..255 → r=0；...；1276..1530 → r=5/255。
local function EncodeBlockChannels(index)
    local scheme = math.floor((index - 1) / BLOCK_SCHEME_SPAN)
    return scheme / 255, (index - scheme * BLOCK_SCHEME_SPAN) / 255
end

local function EnsureAuraContainerLoaded()
    if C_AddOns and not C_AddOns.IsAddOnLoaded("Blizzard_AuraContainer") then
        C_AddOns.LoadAddOn("Blizzard_AuraContainer")
    end
end

local pixelWriteCache = {}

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

local function CreatePixelRow(frameName, rowIndex, startColor, extraPrefixCells)
    local prefixCells = (startColor and 1 or 0) + (extraPrefixCells or 0)
    local capacity = BLOCK_FIX_TIERS[1]
    local blockCount = capacity + prefixCells + 1
    local frame = CreateFrame("Frame", frameName, UIParent)
    frame:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, -rowIndex * ROW_HEIGHT)
    frame:SetSize(screenWidth, ROW_HEIGHT)
    frame:SetFrameStrata(COLOR_BARS_STRATA)
    frame:SetFrameLevel(COLOR_BARS_LEVEL)
    if startColor then
        frame:Hide()
    end
    return {
        frame = frame,
        prefixCells = prefixCells,
        startColor = startColor,
        capacity = capacity,
        blockCount = blockCount,
        blockWidth = screenWidth / blockCount,
        blockHeight = ROW_HEIGHT,
        blockSpacing = BLOCK_SPACING,
        textures = {},
        rgbPixels = {},
        layoutVersion = 0,
        visible = startColor == nil,
    }
end

local mainRow = CreatePixelRow("FuyutsuiColorBars", 0, nil, 0)
local groupRow = CreatePixelRow("FuyutsuiGroupBar", 1, GROUP_ROW_START_COLOR, GROUP_HEALTH_CELL_COUNT)
local colorBars = mainRow.frame
local groupHealthFonts = {}

local function RowCellXOffset(row, dataIndex)
    return (dataIndex - 1 + row.prefixCells) * (row.blockWidth + row.blockSpacing)
end

local function AnchorRowTexture(row, tex, slotIndex)
    pixelWriteCache[tex] = nil
    tex:SetSize(row.blockWidth, row.blockHeight)
    tex:ClearAllPoints()
    tex:SetPoint("TOPLEFT", row.frame, "TOPLEFT",
        (slotIndex - 1) * (row.blockWidth + row.blockSpacing), 0)
end

local function GetRowTexture(row, slotIndex)
    if slotIndex <= 0 or slotIndex > row.blockCount then return nil end
    if row.textures[slotIndex] == nil then
        local tex = row.frame:CreateTexture(nil, "OVERLAY")
        AnchorRowTexture(row, tex, slotIndex)
        row.textures[slotIndex] = tex
    end
    return row.textures[slotIndex]
end

local function DrawRowMarkers(row)
    if row.startColor then
        local startTex = GetRowTexture(row, 1)
        if startTex then
            SetPixelColor(startTex, row.startColor[1], row.startColor[2], row.startColor[3], row.startColor[4])
        end
    end
    local endTex = GetRowTexture(row, row.blockCount)
    if endTex then
        SetPixelColor(endTex, BLOCK_END_COLOR[1], BLOCK_END_COLOR[2], BLOCK_END_COLOR[3], BLOCK_END_COLOR[4])
    end
end

local function SetRowTexture(row, i, b)
    if not i or i < 1 or i > row.capacity then return end
    local tex = GetRowTexture(row, i + row.prefixCells)
    if tex then
        local r, g = EncodeBlockChannels(i)
        SetPixelColor(tex, r, g, b, 1)
    end
end

local function ClearRowTexture(row, i)
    if not i or i < 1 or i > row.capacity then return end
    local tex = GetRowTexture(row, i + row.prefixCells)
    if tex then
        SetPixelColor(tex, 0, 0, 0, 1)
    end
end

local function ClearRowRgbPixel(row, index)
    local entry = row.rgbPixels[index]
    if entry then entry.frame:Hide() end
end

local function ClearAllRowRgbPixels(row)
    for _, entry in pairs(row.rgbPixels) do
        entry.frame:Hide()
        entry.frame:SetParent(nil)
    end
    wipe(row.rgbPixels)
end

function Fuyutsui:ResetPixelWriteCache()
    wipe(pixelWriteCache)
    mainRow.layoutVersion = mainRow.layoutVersion + 1
    groupRow.layoutVersion = groupRow.layoutVersion + 1
    if self.InvalidateNameplatePixels then self:InvalidateNameplatePixels() end
end

-- 索引 1..255: (0, i/255, b, 1)；...；1276..1530: (5/255, ...)
function Fuyutsui:CreateTexture(i, b)
    SetRowTexture(mainRow, i, b)
end

function Fuyutsui:SetGroupTexture(i, b)
    SetRowTexture(groupRow, i, b)
end

function Fuyutsui:ClearGroupTexture(i)
    ClearRowTexture(groupRow, i)
end

local function SetRowNumberTexture(row, index, value)
    if not index or index < 1 or index + 1 > row.capacity then return end
    value = math.max(0, math.min(0xFFFFFF, math.floor(tonumber(value) or 0)))
    local scheme = math.floor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN
    local marker = GetRowTexture(row, index + row.prefixCells)
    SetPixelColor(marker, (RGB_MARKER_BASE_RED + scheme) / 255, position / 255,
        (row.capacity / BLOCK_SCHEME_SPAN) / 255, 1)
    local payload = GetRowTexture(row, index + 1 + row.prefixCells)
    SetPixelColor(payload, math.floor(value / 65536) / 255,
        (math.floor(value / 256) % 256) / 255, (value % 256) / 255, 1)
end

-- 普通整数沿用两格 RGB 协议，避免地图、首领战 ID 被单个蓝通道截断。
function Fuyutsui:CreateNumberTexture(index, value)
    SetRowNumberTexture(mainRow, index, value)
end

-- 两格 RGB 施法协议：定位格 (R=6..11, G=格号, B=容量档位)，下一格绘制原始 spellID。
local function SpellRgbText(unit)
    local _, _, _, _, _, _, _, _, castingSpellID = Fuyutsui:ReadUnitCastInfo(unit, false)
    local ok, formatted = pcall(string.format, "|cFF%06X█|r", castingSpellID)
    if ok then return true, formatted end

    local _, _, _, _, _, _, _, channelSpellID = Fuyutsui:ReadUnitCastInfo(unit, true)
    ok, formatted = pcall(string.format, "|cFF%06X█|r", channelSpellID)
    if ok then return true, formatted end
    return false, nil
end

function Fuyutsui:ClearRgbSpellPixel(index)
    ClearRowRgbPixel(mainRow, index)
end

function Fuyutsui:ClearAllRgbSpellPixels()
    ClearAllRowRgbPixels(mainRow)
    ClearAllRowRgbPixels(groupRow)
end

local function RefreshRowRgbPixelText(row, index, hasText, formatted, shifted)
    if not index or index < 1 or index + 1 > row.capacity then return end
    local entry = row.rgbPixels[index]
    if not entry then
        local frame = CreateFrame("Frame", nil, row.frame)
        frame:SetClipsChildren(true)
        frame:EnableMouse(false)
        frame:SetFrameStrata(COLOR_BARS_STRATA)
        frame:SetFrameLevel(AURA_DURATION_LEVEL)
        local glyph = frame:CreateFontString(nil, "ARTWORK", "GameFontNormal")
        glyph:SetJustifyH("CENTER")
        glyph:SetJustifyV("MIDDLE")
        glyph:SetFontHeight(88)
        glyph:SetTextColor(1, 1, 1)
        glyph:SetFixedColor(false)
        entry = { frame = frame, glyph = glyph }
        row.rgbPixels[index] = entry
    end

    local isShifted = shifted == true
    local frame = entry.frame
    -- 几何只由所属行布局代次和排版模式决定；秘密文字继续每次提交原生字体。
    if entry.layoutVersion ~= row.layoutVersion or entry.shifted ~= isShifted then
        frame:SetSize(row.blockWidth, row.blockHeight)
        frame:ClearAllPoints()
        frame:SetPoint("TOPLEFT", row.frame, "TOPLEFT", RowCellXOffset(row, index + 1), 0)
        entry.glyph:ClearAllPoints()
        if isShifted then
            -- 两行文本：第 1 行为低 8 位十六进制（被裁在格上方），第 2 行 ███ 居中对准像素格。
            entry.glyph:SetPoint("BOTTOM", frame, "BOTTOM", 0, -44)
        else
            entry.glyph:SetPoint("CENTER", frame, "CENTER")
        end
        entry.layoutVersion = row.layoutVersion
        entry.shifted = isShifted
    end

    local scheme = math.floor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN
    local marker = GetRowTexture(row, index + row.prefixCells)
    SetPixelColor(marker, (RGB_MARKER_BASE_RED + scheme) / 255, position / 255,
        (row.capacity / BLOCK_SCHEME_SPAN) / 255, 1)
    local payload = GetRowTexture(row, index + 1 + row.prefixCells)
    SetPixelColor(payload, 0, 0, 0, 1)

    if hasText then
        entry.glyph:SetText(formatted)
        frame:Show()
    else
        frame:Hide()
    end
end

function Fuyutsui:RefreshRgbSpellPixel(index, unit)
    local hasText, formatted = SpellRgbText(unit)
    RefreshRowRgbPixelText(mainRow, index, hasText, formatted)
end

-- 秘密数字只交给原生字符串格式化和字体绘制，不比较、不拆分 RGB 通道。
function Fuyutsui:RefreshRgbNumberPixel(index, value)
    local ok, formatted = pcall(string.format, "|cFF%06X█|r", value)
    RefreshRowRgbPixelText(mainRow, index, ok, formatted)
    return ok
end

-- 32 位秘密数字编码：|cFF%08X 以高 24 位 (value >> 8) 作颜色，低 8 位字符换行被裁切，支持 0..42.9 亿。
function Fuyutsui:RefreshRgbScaled256Pixel(index, value)
    local ok, formatted = pcall(string.format, "|cFF%08X\n███|r", value)
    RefreshRowRgbPixelText(mainRow, index, ok, formatted, true)
    return ok
end

-- 主行光环/不可读格清黑；读取端由索引是否存在判断存在性。
function Fuyutsui:ClearNameplateTexture(i)
    ClearRowTexture(mainRow, i)
end

Fuyutsui.MainPixelCount = mainRow.capacity
Fuyutsui.MainPixelMaxCount = BLOCK_MAX_CAPACITY

local function InitGroupHealthSlots()
    for cell = 1, GROUP_HEALTH_CELL_COUNT do
        local tex = GetRowTexture(groupRow, 1 + cell)
        if tex then SetPixelColor(tex, 0, 0, 0, 1) end
        local fontEntry = groupHealthFonts[cell]
        if fontEntry then fontEntry.frame:Hide() end
    end
end

function Fuyutsui:ClearAllTextures()
    self:ResetPixelWriteCache()
    for i = 1, mainRow.capacity do
        SetRowTexture(mainRow, i, 0)
    end
    DrawRowMarkers(mainRow)
    if groupRow.visible then
        InitGroupHealthSlots()
        for i = 1, groupRow.capacity do
            SetRowTexture(groupRow, i, 0)
        end
        DrawRowMarkers(groupRow)
    end
end

local function ApplyRowCapacity(row, required)
    required = tonumber(required) or 0
    if row.prefixCells > 0 and required <= 0 then
        if row == groupRow then
            for cell = 1, GROUP_HEALTH_CELL_COUNT do
                local tex = groupRow.textures[1 + cell]
                if tex then SetPixelColor(tex, 0, 0, 0, 1) end
                local fontEntry = groupHealthFonts[cell]
                if fontEntry then fontEntry.frame:Hide() end
            end
        end
        ClearAllRowRgbPixels(row)
        row.visible = false
        row.frame:Hide()
        return 0
    end

    local capacity = BLOCK_MAX_CAPACITY
    for _, tier in ipairs(BLOCK_FIX_TIERS) do
        if required <= tier then
            capacity = tier
            break
        end
    end

    if capacity ~= row.capacity or not row.visible then
        row.layoutVersion = row.layoutVersion + 1
        if row == mainRow and Fuyutsui.InvalidateNameplatePixels then
            Fuyutsui:InvalidateNameplatePixels()
        end
        row.capacity = capacity
        row.blockCount = capacity + row.prefixCells + 1
        row.blockWidth = screenWidth / row.blockCount
        row.visible = true
        -- 降档后多余纹理的旧位置会压在新布局上，必须隐藏。
        for slotIndex, tex in pairs(row.textures) do
            if slotIndex > row.blockCount then
                tex:Hide()
            else
                AnchorRowTexture(row, tex, slotIndex)
                tex:Show()
            end
        end
        if row == groupRow then
            InitGroupHealthSlots()
        end
        for i = 1, capacity do
            SetRowTexture(row, i, 0)
        end
        row.frame:Show()
    end

    DrawRowMarkers(row)
    return capacity
end

--- 按实际需要的格数选择各行容量档位（255/510/765/1020/1275/1530），返回当前容量。
--- 换档会改变格宽，因此重新排布已有纹理并清空数据；调用方需在之后重建光环容器。
function Fuyutsui:ApplyMainPixelCapacity(required)
    local capacity = ApplyRowCapacity(mainRow, required)
    self.MainPixelCount = capacity
    return capacity
end

function Fuyutsui:ApplyGroupPixelCapacity(required)
    return ApplyRowCapacity(groupRow, required)
end

for i = 1, mainRow.capacity do
    SetRowTexture(mainRow, i, 0)
end
DrawRowMarkers(mainRow)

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
local UNIT_AURA_REBIND_ORDER = { "player", "target", "focus", "boss1", "boss2", "boss3", "boss4", "boss5" }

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

function Fuyutsui:CreateCountPixel(valueType, spellId, index, spellInfo)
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

function Fuyutsui:ClearCreatureTypePixel()
    for key, frame in pairs(creatureTypePixels) do
        ReleaseCountPixel(frame)
        creatureTypePixels[key] = nil
    end
end

function Fuyutsui:CreateCreatureTypePixel(key, unit, index)
    creatureTypePixels[key] = CreateSecretCountPixel(index, function()
        if not UnitExists(unit) then return 0 end
        local _, id = UnitCreatureType(unit)
        return id
    end, { "PLAYER_ENTERING_WORLD", "PLAYER_TARGET_CHANGED", "PLAYER_FOCUS_CHANGED",
        "UPDATE_MOUSEOVER_UNIT", "INSTANCE_ENCOUNTER_ENGAGE_UNIT" })
end

function Fuyutsui:RefreshCreatureTypePixel()
    for _, frame in pairs(creatureTypePixels) do
        local refresh = frame:GetScript("OnEvent")
        if refresh then refresh() end
    end
end

function Fuyutsui:ClearPlayerLevelPixel()
    if playerLevelPixel then
        ReleaseCountPixel(playerLevelPixel)
        playerLevelPixel = nil
    end
end

function Fuyutsui:CreatePlayerLevelPixel(index)
    self:ClearPlayerLevelPixel()
    playerLevelPixel = CreateSecretCountPixel(index, function()
        return UnitLevel("player")
    end, { "PLAYER_ENTERING_WORLD", "PLAYER_LEVEL_UP", "UNIT_LEVEL" })
end

function Fuyutsui:RefreshPlayerLevelPixel()
    if playerLevelPixel then
        local refresh = playerLevelPixel:GetScript("OnEvent")
        if refresh then refresh() end
    end
end

local function RefreshAllCreatedCountPixels()
    Fuyutsui:RefreshCreatureTypePixel()
    Fuyutsui:RefreshPlayerLevelPixel()
    for _, frame in ipairs(createdCountPixels) do
        local onEvent = frame:GetScript("OnEvent")
        if onEvent then
            onEvent()
        end
    end
end

function Fuyutsui:ClearAllFuyutsuiBars()
    self:ClearAllRgbSpellPixels()
    self:ClearCreatureTypePixel()
    self:ClearPlayerLevelPixel()
    for _, frame in ipairs(createdCountPixels) do
        ReleaseCountPixel(frame)
    end
    wipe(createdCountPixels)
    wipe(spellIdToCountPixel)

    if Fuyutsui.ReleasePlayerAuraContainers then
        Fuyutsui:ReleasePlayerAuraContainers()
    end
    if Fuyutsui.ReleaseGroupAuraContainers then
        Fuyutsui:ReleaseGroupAuraContainers()
    end
    if Fuyutsui.ClearGroupHealthBar then
        Fuyutsui:ClearGroupHealthBar()
    end
end

--[[============================================================================
    队伍生命值 RGB 格（合并在 Row 1 FuyutsuiGroupBar 前段第 1..160 格）
    布局：
      第 0 格：起始锚点 (0, 2, 161)
      第 1..160 格：40 队员 × 4 RGB24 字段（health, healthMax, incomingHeals, healAbsorbs）
      第 161..160+capacity 格：队伍索引格（role / class / dispel / aura / debuffs）
      第 161+capacity 格：纯红终止格 (255, 0, 0)
    正式服统一按 value >> 8（÷256，上限 0xFFFFFFFF）编码，秘密值经 |cFF%08X\n███|r 截高 24 位绘制。
============================================================================]]

local function GetGroupHealthTexture(cell)
    return GetRowTexture(groupRow, 1 + cell)
end

local function GetGroupHealthFont(cell)
    local entry = groupHealthFonts[cell]
    if not entry then
        local frame = CreateFrame("Frame", nil, groupRow.frame)
        frame:SetClipsChildren(true)
        frame:EnableMouse(false)
        frame:SetFrameStrata(COLOR_BARS_STRATA)
        frame:SetFrameLevel(AURA_DURATION_LEVEL)
        local glyph = frame:CreateFontString(nil, "ARTWORK", "GameFontNormal")
        glyph:SetJustifyH("CENTER")
        glyph:SetJustifyV("MIDDLE")
        glyph:SetFontHeight(88)
        glyph:SetTextColor(1, 1, 1)
        glyph:SetFixedColor(false)
        glyph:SetPoint("BOTTOM", frame, "BOTTOM", 0, -44)
        entry = { frame = frame, glyph = glyph }
        groupHealthFonts[cell] = entry
    end
    if entry.layoutVersion ~= groupRow.layoutVersion then
        entry.frame:SetSize(groupRow.blockWidth, groupRow.blockHeight)
        entry.frame:ClearAllPoints()
        entry.frame:SetPoint("TOPLEFT", groupRow.frame, "TOPLEFT",
            cell * (groupRow.blockWidth + groupRow.blockSpacing), 0)
        entry.layoutVersion = groupRow.layoutVersion
    end
    return entry
end

function Fuyutsui:SetGroupHealthCell(slot, fieldOffset, value)
    if not groupRow.visible then return end
    if not slot or slot < 1 or slot > GROUP_HEALTH_MAX_SLOTS then return end
    if not fieldOffset or fieldOffset < 1 or fieldOffset > GROUP_HEALTH_FIELDS_PER_SLOT then return end
    local cell = (slot - 1) * GROUP_HEALTH_FIELDS_PER_SLOT + fieldOffset
    local tex = GetGroupHealthTexture(cell)
    if not tex then return end
    if not issecretvalue(value) then
        local fontEntry = groupHealthFonts[cell]
        if fontEntry then fontEntry.frame:Hide() end
        local encoded = 0
        if type(value) == "number" and value == value then
            encoded = math.floor(math.max(0, math.min(value, 0xFFFFFFFF)) / 256)
        end
        SetPixelColor(tex, math.floor(encoded / 65536) / 255,
            (math.floor(encoded / 256) % 256) / 255, (encoded % 256) / 255, 1)
        return
    end
    SetPixelColor(tex, 0, 0, 0, 1)
    local ok, formatted = pcall(string.format, "|cFF%08X\n███|r", value)
    if ok then
        local fontEntry = GetGroupHealthFont(cell)
        fontEntry.glyph:SetText(formatted)
        fontEntry.frame:Show()
    else
        local fontEntry = groupHealthFonts[cell]
        if fontEntry then fontEntry.frame:Hide() end
    end
end

function Fuyutsui:ClearGroupHealthSlots()
    for cell = 1, GROUP_HEALTH_CELL_COUNT do
        local tex = groupRow.textures[1 + cell]
        if tex then SetPixelColor(tex, 0, 0, 0, 1) end
        local fontEntry = groupHealthFonts[cell]
        if fontEntry then fontEntry.frame:Hide() end
    end
end

function Fuyutsui:ClearGroupHealthBar()
    self:ClearGroupHealthSlots()
end

function Fuyutsui:RefreshGroupHealthBarVisibility()
    local groups = self.blocks and self.blocks.groups
    if not (groups and (groups.health or groups.healthMax or groups.incomingHeals or groups.healAbsorbs)) then
        self:ClearGroupHealthSlots()
    end
end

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
    local auras = Fuyutsui.blocks and Fuyutsui.blocks.auras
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

local function ConfigureAuraButtonMouse(button)
    button:SetMouseMotionEnabled(AURA_ENABLE_MOUSE)
    if AURA_ENABLE_MOUSE then
        button:SetHideTooltipInCombat(true)
    end
end

local function AnchorAuraPixelButton(row, button, index, hasApplications)
    button:SetSize(row.blockWidth * (hasApplications and 2 or 1), AURA_BLOCK_H)
    button:SetClipsChildren(true)
    ConfigureAuraButtonMouse(button)
    button:ClearAllPoints()
    button:SetPoint("TOPLEFT", row.frame, "TOPLEFT", RowCellXOffset(row, index), 0)
end

local function CreateAuraPixelCell(row, button, index, offset, blue)
    local cell = CreateFrame("Frame", nil, button)
    cell:SetSize(row.blockWidth, AURA_BLOCK_H)
    cell:SetPoint("TOPLEFT", button, "TOPLEFT", offset * row.blockWidth, 0)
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

local function SetupAuraApplicationPixel(row, button, index)
    local cell = CreateAuraPixelCell(row, button, index, 1, 0)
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
local function SetupPermanentAuraPixel(row, button, index, hasApplications)
    AnchorAuraPixelButton(row, button, index, hasApplications)
    CreateAuraPixelCell(row, button, index, 0, 1)
    if hasApplications then
        SetupAuraApplicationPixel(row, button, index + 1)
    end
end

--- 职责覆盖槽：光环存在时保留职责像素的索引通道，并把数值通道覆盖为 0。
local function SetupZeroAuraPixel(row, button, index)
    AnchorAuraPixelButton(row, button, index)
    button:SetFrameLevel((button:GetFrameLevel() or 0) + 1)
    local bg = button:CreateTexture(nil, "ARTWORK")
    bg:SetAllPoints(button)
    local r, g = EncodeBlockChannels(index)
    bg:SetColorTexture(r, g, 0, 1)
end

--- 限时光环槽：底层 b=0，█ 用剩余时间曲线；叠在永久槽之上
local function SetupTimedAuraDuration(row, button, index, hasApplications, highPrecision)
    AnchorAuraPixelButton(row, button, index, hasApplications)
    button:SetFrameLevel((button:GetFrameLevel() or 0) + 2)

    local cell = CreateAuraPixelCell(row, button, index, 0, 0)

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
        SetupAuraApplicationPixel(row, button, index + 1)
    end
end

local function MakePermanentSlotInitializer(row, index, hasApplications)
    return function(button)
        SetupPermanentAuraPixel(row, button, index, hasApplications)
    end
end

local function MakeTimedSlotInitializer(row, index, hasApplications, highPrecision)
    return function(button)
        SetupTimedAuraDuration(row, button, index, hasApplications, highPrecision)
    end
end

local function MakeZeroSlotInitializer(row, index)
    return function(button)
        SetupZeroAuraPixel(row, button, index)
    end
end

--- 图标顶部编码：TGA 顶部 128×4 横条为 (255,255,1/2)，固定顶点颜色保留索引通道。
local function MakeGarroteIconSlotInitializer(row, index)
    return function(button)
        AnchorAuraPixelButton(row, button, index)
        local icon = button:CreateTexture(nil, "ARTWORK")
        icon:SetPoint("TOP", button, "TOP", 0, 0)
        icon:SetSize(row.blockWidth, AURA_BLOCK_H)
        -- 仅采样顶部横条内部的 2×2，避开图像边界及横条下缘。
        icon:SetTexCoord(63 / 128, 65 / 128, 1 / 128, 3 / 128)
        local r, g = EncodeBlockChannels(index)
        icon:SetVertexColor(r, g, 1, 1)
        button:SetIcon(icon)
    end
end

local function AddDurationAuraSlotPair(row, container, slotKeyPrefix, filter, includeSpellIDs, index, maxApps, highPrecision)
    local hasApplications = maxApps == true
    -- 先限时后永久：若容器对 auraInstance 互斥分配，避免限时光环被永久槽抢走。
    -- 限时槽：maxDuration 排除永久；底层 b=0 + █ 曲线
    container:AddAuraSlot(slotKeyPrefix .. "_timed_" .. index, filter, {
        candidateFilters = AuraSlotFilters(includeSpellIDs, AURA_TIMED_MAX_DURATION),
        sortMethod = AuraContainerSortMethod.Expiration,
        sortDirection = AuraContainerSortDirection.Normal,
        initializeFrame = MakeTimedSlotInitializer(row, index, hasApplications, highPrecision),
    })
    -- 永久槽：无 maxDuration；永久命中时整格 b=1（限时若也命中则被上层限时槽盖住）
    container:AddAuraSlot(slotKeyPrefix .. "_permanent_" .. index, filter, {
        candidateFilters = AuraSlotFilters(includeSpellIDs),
        sortMethod = AuraContainerSortMethod.Expiration,
        sortDirection = AuraContainerSortDirection.Normal,
        initializeFrame = MakePermanentSlotInitializer(row, index, hasApplications),
    })

    container.fuyutsuiAuraSlots = container.fuyutsuiAuraSlots or {}
    tinsert(container.fuyutsuiAuraSlots, {
        keyPrefix = slotKeyPrefix,
        index = index,
        filter = filter,
        includeSpellIDs = includeSpellIDs,
    })
end

function Fuyutsui:AddNameplateAuraPixelSlots(container, slotKeyPrefix, includeSpellIDs, index, isPlayer, maxApps, highPrecision)
    local filter = isPlayer == true and "HARMFUL|PLAYER" or "HARMFUL"
    AddDurationAuraSlotPair(mainRow, container, slotKeyPrefix, filter, includeSpellIDs, index, maxApps, highPrecision)
end

local function ApplyUnitAuraReactionFilters(container, unit)
    local slots = container and container.fuyutsuiAuraSlots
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
        container.fuyutsuiUnit = unit
        container:SetUnit(unit)
    end
end

--- 重绑全部光环槽的 spellId 候选过滤，并强制容器重新分配光环
--- 顺序：SetUnit → SetAuraSlotCandidateFilters → UpdateAllAuras（避免 SetUnit 冲掉过滤）
local function RebindContainerSpellFilters(container, unit)
    if not container then
        return
    end
    local bindUnit = unit or container.fuyutsuiUnit
    KickAuraContainer(container, bindUnit)

    if container.fuyutsuiAuraSlots then
        ApplyUnitAuraReactionFilters(container, bindUnit or "player")
    end
    if container.fuyutsuiSpellIdSlots then
        for _, slot in ipairs(container.fuyutsuiSpellIdSlots) do
            local filters = (not slot.filter or IsAuraFilterAllowedForUnit(bindUnit, slot.filter))
                and AuraSlotFilters(slot.includeSpellIDs) or AURA_MATCH_NONE_FILTERS
            container:SetAuraSlotCandidateFilters(slot.key, filters)
        end
    end
    if container.fuyutsuiDispelDurationSlots then
        for _, slot in ipairs(container.fuyutsuiDispelDurationSlots) do
            -- 每次重建过滤表，保持各类独立且不受职业驱散能力影响。
            container:SetAuraSlotCandidateFilters(slot.key, {
                includeDispelTypes = { [slot.auraType] = true },
            })
        end
    end
    if container.fuyutsuiUnitDispelSlots then
        local canAttack = bindUnit and UnitCanAttack("player", bindUnit)
        local canAssist = bindUnit and UnitCanAssist("player", bindUnit)
        for _, slot in ipairs(container.fuyutsuiUnitDispelSlots) do
            local enabled = (slot.reaction == "enemy" and canAttack and not canAssist)
                or (slot.reaction == "friend" and canAssist)
            local source = slot.reaction == "enemy"
                and Fuyutsui.includeOffensiveDispelTypes
                or Fuyutsui.includeDispelTypes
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
    button:SetSize(mainRow.blockWidth, AURA_BLOCK_H)
    button:SetClipsChildren(true)
    ConfigureAuraButtonMouse(button)
    button:ClearAllPoints()
    button:SetPoint("TOPLEFT", mainRow.frame, "TOPLEFT", RowCellXOffset(mainRow, index), 0)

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

local playerDebuffContainers = {}
local PLAYER_DEBUFF_METRICS = { "remainingDuration", "totalDurationTime", "icon" }

-- 两格 RGB24 定位格：index 写标记 (RGB_MARKER_BASE_RED+scheme, pos, capacity/255)，index+1 清为黑底供原色图标覆盖。
local function WriteRowRgbIconMarker(row, index)
    if not index or index < 1 or index + 1 > row.capacity then return end
    local scheme = math.floor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN
    local marker = GetRowTexture(row, index + row.prefixCells)
    if marker then
        SetPixelColor(marker, (RGB_MARKER_BASE_RED + scheme) / 255, position / 255,
            (row.capacity / BLOCK_SCHEME_SPAN) / 255, 1)
    end
    local payload = GetRowTexture(row, index + 1 + row.prefixCells)
    if payload then
        SetPixelColor(payload, 0, 0, 0, 1)
    end
end

-- 原生分组排序后只露出第 N 个按钮，时间和图标顶部按同一规则选取减益。
local function CreateRankedDebuffContainer(row, index, rank, isPlayer, metric)
    EnsureAuraContainerLoaded()
    local trackRemaining = metric == "remainingDuration"
    local trackIcon = metric == "icon"
    if trackIcon then
        WriteRowRgbIconMarker(row, index)
    end
    local hostIndex = trackIcon and (index + 1) or index
    local cellWidth = row.blockWidth
    local host = CreateFrame("Frame", nil, row.frame)
    host:SetSize(cellWidth, AURA_BLOCK_H)
    host:SetPoint("TOPLEFT", row.frame, "TOPLEFT", RowCellXOffset(row, hostIndex), 0)
    host:SetClipsChildren(true)
    host:SetFrameStrata(AURA_DURATION_STRATA)
    host:SetFrameLevel(AURA_DURATION_LEVEL)
    local container = CreateFrame("AuraContainer", nil, host, "CustomAuraContainerTemplate")
    container:SetPoint("TOPLEFT", host, "TOPLEFT", -(rank - 1) * cellWidth, 0)
    container:SetFlowLayoutPadding(0, 0, 0, 0)
    container:SetFlowLayoutMaximumLineSize(cellWidth * 3 + 1)

    local curve, property
    if not trackIcon then
        if trackRemaining then
            curve = MakeDurationColorCurve(index)
            property = Enum.DurationTextBindingProperty.RemainingDuration
        else
            property = Enum.DurationTextBindingProperty.TotalDuration
            local r, g = EncodeBlockChannels(index)
            curve = C_CurveUtil.CreateColorCurve()
            curve:SetType(Enum.LuaCurveType.Linear)
            -- 永久光环总时长为 0，编码为 255；限时值不足 1 秒为 1。
            curve:AddPoint(0, CreateColor(r, g, 1, 1))
            curve:AddPoint(0.001, CreateColor(r, g, 1 / 255, 1))
            curve:AddPoint(1, CreateColor(r, g, 1 / 255, 1))
            curve:AddPoint(255, CreateColor(r, g, 1, 1))
        end
    end
    container:AddAuraGroup("player_debuff", "HARMFUL|INCLUDE_NAME_PLATE_ONLY", {
        candidateFilters = isPlayer and { isFromPlayerOrPlayerPet = true } or nil,
        maxFrameCount = 3,
        sortMethod = AuraContainerSortMethod.Default,
        sortDirection = AuraContainerSortDirection.Normal,
        layout = { elementSpacing = 0, elementWidth = cellWidth, elementHeight = AURA_BLOCK_H },
        initializeFrame = function(button)
            button:SetSize(cellWidth, AURA_BLOCK_H)
            button:SetClipsChildren(true)
            ConfigureAuraButtonMouse(button)
            if trackIcon then
                local icon = button:CreateTexture(nil, "ARTWORK")
                icon:SetPoint("TOP", button, "TOP", 0, 0)
                icon:SetSize(cellWidth, AURA_BLOCK_H)
                -- 仅采样顶部横条内部的 2×2，避开图像边界及横条下缘；两格 RGB24 原色输出 0..0xFFFFFF。
                icon:SetTexCoord(63 / 128, 65 / 128, 1 / 128, 3 / 128)
                icon:SetVertexColor(1, 1, 1, 1)
                button:SetIcon(icon)
                return
            end
            -- 永久减益停用剩余时间文字时，由按钮底色输出 255。
            if trackRemaining then
                local background = button:CreateTexture(nil, "BACKGROUND")
                background:SetAllPoints(button)
                local r, g = EncodeBlockChannels(index)
                background:SetColorTexture(r, g, 1, 1)
            end
            local duration = button:CreateFontString(nil, "ARTWORK", "GameFontNormal")
            duration:SetPoint("CENTER", button, "CENTER", 0, 0)
            duration:SetJustifyH("CENTER")
            duration:SetJustifyV("MIDDLE")
            duration:SetFontHeight(88)
            duration:SetFixedColor(false)
            local binding
            if not trackRemaining then
                binding = C_DurationUtil.CreateDurationTextBinding()
                binding:SetZeroDurationText(AURA_DURATION_CHAR)
            end
            button:SetDurationText(duration, {
                binding = binding,
                textFormat = { formatString = AURA_DURATION_CHAR, components = {} },
                textColor = { curve = curve, property = property },
            })
        end,
    })
    return { host = host, container = container, row = row, rgbMarkerIndex = trackIcon and index or nil }
end

local function RefreshPlayerDebuffContainers()
    local slots = Fuyutsui.blocks and Fuyutsui.blocks.playerDebuffs
    for rank, slot in pairs(slots or {}) do
        for _, metric in ipairs(PLAYER_DEBUFF_METRICS) do
            local index = slot[metric]
            local maxIndex = metric == "icon" and (index and index + 1) or index
            if index and maxIndex <= mainRow.capacity and not playerDebuffContainers[index] then
                local entry = CreateRankedDebuffContainer(mainRow, index, rank, slot.isPlayer, metric)
                playerDebuffContainers[index] = entry
                entry.container:SetUnit("player")
                entry.container:SetEnabled(true)
                entry.container:Show()
            elseif index and playerDebuffContainers[index] and playerDebuffContainers[index].rgbMarkerIndex then
                WriteRowRgbIconMarker(mainRow, playerDebuffContainers[index].rgbMarkerIndex)
            end
        end
    end
end

function Fuyutsui:ReleaseUnitAuraContainers()
    for _, key in pairs(UNIT_AURA_CONTAINER_KEYS) do
        ReleaseFrame(Fuyutsui[key])
        Fuyutsui[key] = nil
    end
    for index, entry in pairs(playerDebuffContainers) do
        ReleaseFrame(entry.container)
        entry.host:Hide()
        entry.host:SetParent(nil)
        playerDebuffContainers[index] = nil
    end
end

-- 兼容旧名
function Fuyutsui:ReleasePlayerAuraContainers()
    self:ReleaseUnitAuraContainers()
end

local function GetUnitDispelStateIndex(unit)
    local stateBlocks = Fuyutsui.blocks and Fuyutsui.blocks.state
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
    container.fuyutsuiUnitDispelSlots = slots
end

local function GetUnitGarroteStateIndex(unit)
    local stateBlocks = Fuyutsui.blocks and Fuyutsui.blocks.state
    return unit == "target" and stateBlocks and stateBlocks["强化锁喉"] or nil
end

local function AddGarroteIconSlot(row, container, index, slotKey)
    if not index then return end
    local slot = {
        key = slotKey or "target_garrote_icon",
        filter = "HARMFUL|PLAYER",
        includeSpellIDs = { [703] = true },
    }
    -- 没有光环时按钮由容器隐藏，露出所属行色条的 0 底色；敌友过滤统一在重绑时启用。
    container:AddAuraSlot(slot.key, slot.filter, {
        candidateFilters = AURA_MATCH_NONE_FILTERS,
        sortMethod = AuraContainerSortMethod.Expiration,
        sortDirection = AuraContainerSortDirection.Normal,
        initializeFrame = MakeGarroteIconSlotInitializer(row, index),
    })
    container.fuyutsuiSpellIdSlots = container.fuyutsuiSpellIdSlots or {}
    tinsert(container.fuyutsuiSpellIdSlots, slot)
end

-- 姓名板容器只绑定敌对单位，因此可以直接启用同一原生图标槽。
function Fuyutsui:AddNameplateGarroteIconSlot(container, index)
    AddGarroteIconSlot(mainRow, container, index, "nameplate_garrote_icon")
    local slot = container.fuyutsuiSpellIdSlots[#container.fuyutsuiSpellIdSlots]
    container:SetAuraSlotCandidateFilters(slot.key, AuraSlotFilters(slot.includeSpellIDs))
end

-- 玩家与队伍共用同类减益的最长剩余秒数编码，不受职业驱散能力影响。
local DISPEL_DURATION_FIELDS = {
    { field = "dispelMagic", stateName = "魔法", auraType = "Magic" },
    { field = "dispelCurse", stateName = "诅咒", auraType = "Curse" },
    { field = "dispelDisease", stateName = "疾病", auraType = "Disease" },
    { field = "dispelPoison", stateName = "中毒", auraType = "Poison" },
    { field = "dispelBleed", stateName = "流血", auraType = "Bleed" },
}

local function MakeDispelDurationSlotInitializer(row, index)
    return function(button)
        AnchorAuraPixelButton(row, button, index)
        -- 原生计时文字在永久光环上停用；保留 255 底色。无候选时整个按钮隐藏，露出 0。
        local cell = CreateAuraPixelCell(row, button, index, 0, 1)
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
    local stateBlocks = Fuyutsui.blocks and Fuyutsui.blocks.state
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
    container.fuyutsuiDispelDurationSlots = {}
    for _, def in ipairs(defs) do
        local key = "player_dispel_" .. def.auraType
        container:AddAuraSlot(key, "HARMFUL", {
            candidateFilters = { includeDispelTypes = { [def.auraType] = true } },
            sortMethod = AuraContainerSortMethod.ExpirationOnly,
            sortDirection = AuraContainerSortDirection.Reverse,
            initializeFrame = MakeDispelDurationSlotInitializer(mainRow, def.index),
        })
        tinsert(container.fuyutsuiDispelDurationSlots, { key = key, auraType = def.auraType })
    end
end
local function CreateUnitAuraDurationSlots(unit, spellSlots, dispelIndex, garroteIndex)
    local playerDispelDefs = CollectPlayerDispelDefs(unit)
    if (not spellSlots or #spellSlots == 0) and not dispelIndex and not garroteIndex and #playerDispelDefs == 0 then
        return
    end

    local key = UNIT_AURA_CONTAINER_KEYS[unit]
    if not key then
        return
    end

    EnsureAuraContainerLoaded()

    local frameName = "Fuyutsui" .. unit:gsub("^%l", string.upper) .. "AuraDurationSlots"
    local durationSlots = CreateFrame("AuraContainer", frameName, UIParent, "CustomAuraContainerTemplate")
    durationSlots:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, 0)
    durationSlots:SetUnit(unit)
    durationSlots:SetEnabled(true)
    durationSlots:SetFrameStrata(AURA_DURATION_STRATA)
    durationSlots:SetFrameLevel(AURA_DURATION_LEVEL)

    for _, info in ipairs(spellSlots) do
        local filter = info.filter or "HELPFUL"
        AddDurationAuraSlotPair(mainRow, durationSlots, "duration_index", filter, info.includeSpellIDs, info.index, info.maxApps, info.highPrecision)
    end

    AddUnitDispelSlots(durationSlots, unit, dispelIndex)
    AddPlayerDispelSlots(durationSlots, playerDispelDefs)
    AddGarroteIconSlot(mainRow, durationSlots, garroteIndex)

    Fuyutsui[key] = durationSlots
    durationSlots.fuyutsuiUnit = unit
    ApplyUnitAuraReactionFilters(durationSlots, unit)
    RebindContainerSpellFilters(durationSlots, unit)
end

function Fuyutsui:RefreshUnitAuraContainers()
    RefreshPlayerDebuffContainers()
    for unit, key in pairs(UNIT_AURA_CONTAINER_KEYS) do
        if not Fuyutsui[key] then
            local spellSlots = CollectAuraSpellSlots(unit)
            local dispelIndex = GetUnitDispelStateIndex(unit)
            local garroteIndex = GetUnitGarroteStateIndex(unit)
            if #spellSlots > 0 or dispelIndex or garroteIndex or #CollectPlayerDispelDefs(unit) > 0 then
                CreateUnitAuraDurationSlots(unit, spellSlots, dispelIndex, garroteIndex)
            end
        end
    end
end

--- 切换 target/focus 时：按敌友启用对应 filter，并整表刷新
function Fuyutsui:UpdateUnitAuraContainer(unit)
    local key = UNIT_AURA_CONTAINER_KEYS[unit]
    if not key then
        return
    end
    RebindContainerSpellFilters(Fuyutsui[key], unit)
end

-- 兼容旧名
function Fuyutsui:RefreshPlayerAuraContainers()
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
local groupDebuffContainers = {}      -- [memberIndex][rank .. "_" .. metric] = { host, container, unit }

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


function Fuyutsui:ReleaseGroupAuraContainers()
    for memberIndex, container in pairs(groupAuraContainers) do
        ReleaseFrame(container)
        groupAuraContainers[memberIndex] = nil
    end
    for memberIndex, container in pairs(groupRoleOverlayContainers) do
        ReleaseFrame(container)
        groupRoleOverlayContainers[memberIndex] = nil
    end
    for memberIndex, entries in pairs(groupDebuffContainers) do
        for _, entry in pairs(entries) do
            ReleaseFrame(entry.container)
            entry.host:Hide()
            entry.host:SetParent(nil)
        end
        groupDebuffContainers[memberIndex] = nil
    end
end

local function CreateGroupMemberRoleOverlayContainer(memberIndex, groups)
    EnsureAuraContainerLoaded()

    local container = CreateFrame("AuraContainer", "FuyutsuiGroupRoleOverlaySlots_" .. memberIndex, UIParent,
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
        initializeFrame = MakeZeroSlotInitializer(groupRow, pixelIndex),
    })
    container.fuyutsuiSpellIdSlots = {
        {
            key = slotKey,
            includeSpellIDs = includeSpellIDs,
        },
    }

    return container
end

local function CreateGroupMemberAuraContainer(memberIndex, groups, auraDefs, dispelDefs)
    EnsureAuraContainerLoaded()

    local container = CreateFrame("AuraContainer", "FuyutsuiGroupAuraSlots_" .. memberIndex, UIParent,
                                  "CustomAuraContainerTemplate")
    container:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, 0)
    container:SetEnabled(true)
    container:SetFrameStrata(AURA_DURATION_STRATA)
    container:SetFrameLevel(AURA_DURATION_LEVEL)

    for _, def in ipairs(auraDefs) do
        local pixelIndex = GroupAuraPixelIndex(groups, memberIndex, def.offset)
        if pixelIndex > 0 and pixelIndex <= groupRow.capacity then
            -- 救赎之魂（27827）可能由其他牧师施加；该槽只按 HELPFUL 筛选，不能限制 PLAYER。
            local filter = def.includeSpellIDs[27827] and "HELPFUL" or "HELPFUL|PLAYER"
            AddDurationAuraSlotPair(
                groupRow,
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

    container.fuyutsuiDispelDurationSlots = {}
    for _, def in ipairs(dispelDefs) do
        local pixelIndex = GroupAuraPixelIndex(groups, memberIndex, def.offset)
        if pixelIndex > 0 and pixelIndex <= groupRow.capacity then
            local key = "group_" .. memberIndex .. "_dispel_" .. def.auraType
            container:AddAuraSlot(key, "HARMFUL", {
                candidateFilters = { includeDispelTypes = { [def.auraType] = true } },
                sortMethod = AuraContainerSortMethod.ExpirationOnly,
                sortDirection = AuraContainerSortDirection.Reverse,
                initializeFrame = MakeDispelDurationSlotInitializer(groupRow, pixelIndex),
            })
            tinsert(container.fuyutsuiDispelDurationSlots, { key = key, auraType = def.auraType })
        end
    end

    return container
end

--- 按当前 groupList 为每个成员创建/绑定单位光环槽
function Fuyutsui:RefreshGroupAuraContainers()
    local groups = Fuyutsui.blocks and Fuyutsui.blocks.groups
    if not groups or not groups.start or not groups.num then
        self:ReleaseGroupAuraContainers()
        return
    end

    local auraDefs = CollectGroupAuraDefs(groups.aura)
    local dispelDefs = CollectGroupDispelDefs(groups)
    local needsAuraContainer = #auraDefs > 0 or #dispelDefs > 0
    local needsDebuffs = groups.debuffs and next(groups.debuffs) ~= nil
    local needsRoleOverlay = groups.role ~= nil
    if not needsAuraContainer and not needsRoleOverlay and not needsDebuffs then
        self:ReleaseGroupAuraContainers()
        return
    end

    local groupList = Fuyutsui.groupList or {}
    local group = Fuyutsui.group or {}
    local usedAuraContainers = {}
    local usedRoleOverlayContainers = {}
    local usedDebuffContainers = {}

    for _, unit in ipairs(groupList) do
        local obj = group[unit]
        if obj and obj.index then
            local memberIndex = obj.index
            if needsDebuffs then
                usedDebuffContainers[memberIndex] = true
                local entries = groupDebuffContainers[memberIndex]
                if not entries then entries = {}; groupDebuffContainers[memberIndex] = entries end
                for rank, slot in pairs(groups.debuffs) do
                    for _, metric in ipairs(PLAYER_DEBUFF_METRICS) do
                        local offset = slot[metric]
                        if offset then
                            local index = GroupAuraPixelIndex(groups, memberIndex, offset)
                            local maxIndex = metric == "icon" and (index + 1) or index
                            if index > 0 and maxIndex <= groupRow.capacity then
                                local key = rank .. "_" .. metric
                                local entry = entries[key]
                                if not entry then
                                    entry = CreateRankedDebuffContainer(groupRow, index, rank, slot.isPlayer, metric)
                                    entries[key] = entry
                                elseif entry.rgbMarkerIndex then
                                    WriteRowRgbIconMarker(groupRow, entry.rgbMarkerIndex)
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
            end
            if needsAuraContainer then
                usedAuraContainers[memberIndex] = true
                local container = groupAuraContainers[memberIndex]
                if not container then
                    container = CreateGroupMemberAuraContainer(memberIndex, groups, auraDefs, dispelDefs)
                    groupAuraContainers[memberIndex] = container
                end
                container.fuyutsuiUnit = unit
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
                roleContainer.fuyutsuiUnit = unit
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
    for memberIndex, entries in pairs(groupDebuffContainers) do
        if not usedDebuffContainers[memberIndex] then
            for _, entry in pairs(entries) do
                entry.container:SetEnabled(false)
                entry.host:Hide()
            end
        end
    end
end

--- 过场后重绑全部光环槽的 spellId / 驱散过滤，避免槽位落到“第一个光环”。
--- 登录后只重绑过滤，不修改受限 AuraButton 布局。
function Fuyutsui:RebindAuraSpellFilters()
    for _, unit in ipairs(UNIT_AURA_REBIND_ORDER) do
        local key = UNIT_AURA_CONTAINER_KEYS[unit]
        RebindContainerSpellFilters(Fuyutsui[key], unit)
    end
    for _, entry in pairs(playerDebuffContainers) do
        if entry.rgbMarkerIndex then WriteRowRgbIconMarker(entry.row or mainRow, entry.rgbMarkerIndex) end
        entry.container:SetUnit("player")
        entry.container:UpdateAllAuras()
    end

    RefreshAllCreatedCountPixels()

    local groupIndices = {}
    for memberIndex in pairs(groupAuraContainers) do
        tinsert(groupIndices, memberIndex)
    end
    table.sort(groupIndices)
    for _, memberIndex in ipairs(groupIndices) do
        local container = groupAuraContainers[memberIndex]
        RebindContainerSpellFilters(container, container.fuyutsuiUnit)
    end

    local roleOverlayIndices = {}
    for memberIndex in pairs(groupRoleOverlayContainers) do
        tinsert(roleOverlayIndices, memberIndex)
    end
    table.sort(roleOverlayIndices)
    for _, memberIndex in ipairs(roleOverlayIndices) do
        local container = groupRoleOverlayContainers[memberIndex]
        RebindContainerSpellFilters(container, container.fuyutsuiUnit)
    end

    for _, entries in pairs(groupDebuffContainers) do
        for _, entry in pairs(entries) do
            if entry.unit then
                if entry.rgbMarkerIndex then WriteRowRgbIconMarker(entry.row or groupRow, entry.rgbMarkerIndex) end
                entry.container:SetUnit(entry.unit)
                entry.container:UpdateAllAuras()
            end
        end
    end

    if self.RebindNameplateAuraFilters then self:RebindNameplateAuraFilters() end

end
