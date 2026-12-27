local addon, ns = ...
local screenWidth = GetScreenWidth()
local mathFloor = math.floor
local mathMax = math.max
local mathMin = math.min
local stringFormat = string.format
local pcall = pcall
local type = type
local pairs = pairs
local ipairs = ipairs
local tonumber = tonumber
local wipe = wipe
local isSec = issecretvalue

--[[============================================================================
    可修改配置（置顶）
============================================================================]]

-- 三行色条：
--   Row 0 主行（玩家状态/光环/冷却/天赋/替换技/时间轴/物品/装备/图腾/属性/特质）
--   Row 1 姓名板行（起始锚点 0,2,162 + 索引格 1..capacity + 终止格）
--   Row 2 队伍合并行（起始锚点 0,2,161 + 160 格生命 RGB24 + 索引格 1..capacity + 终止格）
-- 索引行数据色块容量分档：255 / 510 / 765 / 1020 / 1275 / 1530（单行上限）。
-- 每行在最后一个数据格之后画一格恒定纯红的终止色块，扫描端读到它即结束该行扫描。
local BLOCK_FIX_TIERS = { 255, 510, 765, 1020, 1275, 1530 }
local BLOCK_SCHEME_SPAN = 255          -- 每套索引方案容纳的索引数（r 通道区分第几套）
local BLOCK_END_COLOR = { 1, 0, 0, 1 } -- 终止色块颜色（纯红 255,0,0）
local BLOCK_HEIGHT = 1                 -- 色块高度
local BLOCK_SPACING = 0                -- 色块间距
local COLOR_BARS_STRATA = "TOOLTIP"
local COLOR_BARS_LEVEL = 9001

-- macOS（MacBook 刘海/菜单栏/窗口标题栏导致 UIParent 顶部下移）：
-- 在主行左上角绘制一条向上延伸的竖线像素（纯洋红 255,0,255），供扫描端自上而下直达主行起点。
local IS_MAC_CLIENT = IsMacClient and IsMacClient() or false
local TOP_GUIDE_COLOR = { 1, 0, 1, 1 }
local TOP_GUIDE_HEIGHT = 512

local ROW_MIN_PHYSICAL_PIXELS = 1      -- 每行至少覆盖的物理像素数，整数倍对齐避免 SetClipsChildren 亚像素裁剪

-- 按物理像素整数倍计算行高，消除小数边界导致的 SetClipsChildren 上半边裁剪。
local function ComputeRowHeight()
    local physHeight = GetPhysicalScreenSize and select(2, GetPhysicalScreenSize()) or 0
    local screenHeight = GetScreenHeight and GetScreenHeight() or 0
    if physHeight > 0 and screenHeight > 0 then
        return ROW_MIN_PHYSICAL_PIXELS * (screenHeight / physHeight)
    end
    local effectiveScale = (UIParent and UIParent.GetEffectiveScale and UIParent:GetEffectiveScale()) or 1
    return (effectiveScale > 0 and effectiveScale < 1)
        and (ROW_MIN_PHYSICAL_PIXELS / effectiveScale)
        or ROW_MIN_PHYSICAL_PIXELS
end

local ROW_HEIGHT = ComputeRowHeight()

-- 32 位秘密数字两行排版：实测第 2 行 ███ 位于底部约 1.3..13.0 UI 单位（字号 24），
-- BOTTOM 偏移 -6 使第 2 行覆盖 -4.7..+7.0，确保完整覆盖整行像素并避开上方第 1 行文字。
local RGB_SECRET_FONT_HEIGHT = 24
local RGB_SECRET_SHIFT_OFFSET = -6

-- 姓名板行（YonaguniNameplateBar）位于 Row 1（紧贴主行下方）：
-- 第 0 格起始锚点 (0, 2, 162) + 第 1..capacity 格（7 格单位映射 + 40 姓名板槽位）+ 纯红终止格。
local NAMEPLATE_ROW_START_COLOR = { 0, 2 / 255, 162 / 255, 1 }

-- 队伍合并行（YonaguniGroupBar）位于 Row 2（紧贴姓名板行下方）：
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
    派生尺寸与三行索引色条（主行 Row 0 / 姓名板行 Row 1 / 队伍合并行 Row 2）
============================================================================]]

local BLOCK_MAX_CAPACITY = BLOCK_FIX_TIERS[#BLOCK_FIX_TIERS]
local RGB_MARKER_BASE_RED = BLOCK_MAX_CAPACITY / BLOCK_SCHEME_SPAN -- 普通方案用 R=0..5，两格 RGB 定位格用 R=6..11

local AURA_BLOCK_H = AURA_BLOCK_HEIGHT

--- 索引按每 255 个一套分方案：r = 方案序号/255，g = 套内序号/255。
--- 1..255 → r=0；...；1276..1530 → r=5/255。
local function EncodeBlockChannels(index)
    local scheme = mathFloor((index - 1) / BLOCK_SCHEME_SPAN)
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
    if isSec(r) or isSec(g) or isSec(b) or isSec(a) then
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

local mainRow = CreatePixelRow("YonaguniColorBars", 0, nil, 0)
local nameplateRow = CreatePixelRow("YonaguniNameplateBar", 1, NAMEPLATE_ROW_START_COLOR, 0)
local groupRow = CreatePixelRow("YonaguniGroupBar", 2, GROUP_ROW_START_COLOR, GROUP_HEALTH_CELL_COUNT)
local colorBars = mainRow.frame

local function CreateTopLeftGuide(anchorFrame)
    if not IS_MAC_CLIENT then return nil end
    local frame = CreateFrame("Frame", "YonaguniTopLeftGuide", UIParent)
    frame:SetPoint("BOTTOMLEFT", anchorFrame, "TOPLEFT", 0, 0)
    frame:SetSize(ROW_HEIGHT, TOP_GUIDE_HEIGHT)
    frame:SetFrameStrata(COLOR_BARS_STRATA)
    frame:SetFrameLevel(COLOR_BARS_LEVEL - 1)
    frame:SetClampedToScreen(false)
    frame:EnableMouse(false)
    local tex = frame:CreateTexture(nil, "OVERLAY")
    tex:SetAllPoints(frame)
    return { frame = frame, texture = tex }
end

local topLeftGuide = CreateTopLeftGuide(mainRow.frame)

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
    if row == mainRow and topLeftGuide then
        SetPixelColor(topLeftGuide.texture,
            TOP_GUIDE_COLOR[1], TOP_GUIDE_COLOR[2], TOP_GUIDE_COLOR[3], TOP_GUIDE_COLOR[4])
    end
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

local blockInternal = {
    BLOCK_SCHEME_SPAN = BLOCK_SCHEME_SPAN,
    BLOCK_MAX_CAPACITY = BLOCK_MAX_CAPACITY,
    RGB_MARKER_BASE_RED = RGB_MARKER_BASE_RED,
    RGB_SECRET_FONT_HEIGHT = RGB_SECRET_FONT_HEIGHT,
    RGB_SECRET_SHIFT_OFFSET = RGB_SECRET_SHIFT_OFFSET,
    COLOR_BARS_STRATA = COLOR_BARS_STRATA,
    GROUP_HEALTH_MAX_SLOTS = GROUP_HEALTH_MAX_SLOTS,
    GROUP_HEALTH_FIELDS_PER_SLOT = GROUP_HEALTH_FIELDS_PER_SLOT,
    GROUP_HEALTH_CELL_COUNT = GROUP_HEALTH_CELL_COUNT,
    AURA_BLOCK_H = AURA_BLOCK_H,
    AURA_DURATION_CHAR = AURA_DURATION_CHAR,
    AURA_ENABLE_MOUSE = AURA_ENABLE_MOUSE,
    AURA_DURATION_STRATA = AURA_DURATION_STRATA,
    AURA_DURATION_LEVEL = AURA_DURATION_LEVEL,
    mainRow = mainRow,
    nameplateRow = nameplateRow,
    groupRow = groupRow,
    colorBars = colorBars,
    EncodeBlockChannels = EncodeBlockChannels,
    EnsureAuraContainerLoaded = EnsureAuraContainerLoaded,
    SetPixelColor = SetPixelColor,
    RowCellXOffset = RowCellXOffset,
    GetRowTexture = GetRowTexture,
}
Yonaguni._blockInternal = blockInternal

function Yonaguni:ResetPixelWriteCache()
    wipe(pixelWriteCache)
    mainRow.layoutVersion = mainRow.layoutVersion + 1
    nameplateRow.layoutVersion = nameplateRow.layoutVersion + 1
    groupRow.layoutVersion = groupRow.layoutVersion + 1
    if self.InvalidateNameplatePixels then self:InvalidateNameplatePixels() end
    if self.InvalidateEncounterTimelinePixels then self:InvalidateEncounterTimelinePixels() end
end

function Yonaguni:GetMainRowBlockWidth()
    return mainRow.blockWidth
end

function Yonaguni:GetNameplateRowBlockWidth()
    return nameplateRow.blockWidth
end

-- 索引 1..255: (0, i/255, b, 1)；...；1276..1530: (5/255, ...)
function Yonaguni:CreateTexture(i, b)
    SetRowTexture(mainRow, i, b)
end

function Yonaguni:SetNameplateTexture(i, b)
    SetRowTexture(nameplateRow, i, b)
end

function Yonaguni:ClearNameplateRowTexture(i)
    ClearRowTexture(nameplateRow, i)
end

function Yonaguni:SetGroupTexture(i, b)
    SetRowTexture(groupRow, i, b)
end

function Yonaguni:ClearGroupTexture(i)
    ClearRowTexture(groupRow, i)
end

local function SetRowNumberTexture(row, index, value)
    if not index or index < 1 or index + 1 > row.capacity then return end
    value = mathMax(0, mathMin(0xFFFFFF, mathFloor(tonumber(value) or 0)))
    local scheme = mathFloor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN
    local marker = GetRowTexture(row, index + row.prefixCells)
    SetPixelColor(marker, (RGB_MARKER_BASE_RED + scheme) / 255, position / 255,
        (row.capacity / BLOCK_SCHEME_SPAN) / 255, 1)
    local payload = GetRowTexture(row, index + 1 + row.prefixCells)
    SetPixelColor(payload, mathFloor(value / 65536) / 255,
        (mathFloor(value / 256) % 256) / 255, (value % 256) / 255, 1)
end

-- 普通整数沿用两格 RGB 协议，避免地图、首领战 ID 被单个蓝通道截断。
function Yonaguni:CreateNumberTexture(index, value)
    SetRowNumberTexture(mainRow, index, value)
end

local npcIdPixelIndex = nil

-- 两格 RGB 施法协议：定位格 (R=6..11, G=格号, B=容量档位)，下一格绘制原始 spellID。
local function SpellRgbText(unit)
    local _, _, _, _, _, _, _, _, castingSpellID = Yonaguni:ReadUnitCastInfo(unit, false)
    local ok, formatted = pcall(stringFormat, "|cFF%06X█|r", castingSpellID)
    if ok then return true, formatted end

    local _, _, _, _, _, _, _, channelSpellID = Yonaguni:ReadUnitCastInfo(unit, true)
    ok, formatted = pcall(stringFormat, "|cFF%06X█|r", channelSpellID)
    if ok then return true, formatted end
    return false, nil
end

-- GUID 必须先通过秘密值检查，之后才允许解析；不缓存上次可见的 NPCID。
local function GetUnitNpcId(unit)
    local guid = UnitGUID(unit)
    if isSec(guid) then return 0 end
    if type(guid) ~= "string" then return 0 end
    local kind, id = guid:match("^([^-]+)%-[^-]+%-[^-]+%-[^-]+%-[^-]+%-(%d+)%-[^-]+$")
    if kind ~= "Creature" and kind ~= "Vehicle" and kind ~= "Pet" then return 0 end
    local npcId = tonumber(id)
    if not npcId or npcId < 1 or npcId > 0xFFFFFF then return 0 end
    return npcId
end

local function NpcIdRgbText(unit)
    return true, stringFormat("|cFF%06X█|r", GetUnitNpcId(unit))
end

function Yonaguni:ClearRgbSpellPixel(index)
    ClearRowRgbPixel(mainRow, index)
end

function Yonaguni:ClearNameplateRgbSpellPixel(index)
    ClearRowRgbPixel(nameplateRow, index)
end

function Yonaguni:ClearAllRgbSpellPixels()
    ClearAllRowRgbPixels(mainRow)
    ClearAllRowRgbPixels(nameplateRow)
    ClearAllRowRgbPixels(groupRow)
    npcIdPixelIndex = nil
end

-- 两格 RGB 绘制共用于施法技能、数值和 NPCID，无闭包分配。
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
        glyph:SetFontHeight(RGB_SECRET_FONT_HEIGHT)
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
            entry.glyph:SetPoint("BOTTOM", frame, "BOTTOM", 0, RGB_SECRET_SHIFT_OFFSET)
        else
            entry.glyph:SetPoint("CENTER", frame, "CENTER")
        end
        entry.layoutVersion = row.layoutVersion
        entry.shifted = isShifted
    end

    local scheme = mathFloor((index - 1) / BLOCK_SCHEME_SPAN)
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

function Yonaguni:RefreshRgbSpellPixel(index, unit)
    local hasText, formatted = SpellRgbText(unit)
    RefreshRowRgbPixelText(mainRow, index, hasText, formatted)
end

function Yonaguni:RefreshNameplateRgbSpellPixel(index, unit)
    local hasText, formatted = SpellRgbText(unit)
    RefreshRowRgbPixelText(nameplateRow, index, hasText, formatted)
end

-- 秘密数字只交给原生字符串格式化和字体绘制，不比较、不拆分 RGB 通道。
function Yonaguni:RefreshRgbNumberPixel(index, value)
    local ok, formatted = pcall(stringFormat, "|cFF%06X█|r", value)
    RefreshRowRgbPixelText(mainRow, index, ok, formatted)
    return ok
end

-- 32 位秘密数字编码：|cFF%08X 以高 24 位 (value >> 8) 作颜色，低 8 位字符换行被裁切，支持 0..42.9 亿。
function Yonaguni:RefreshRgbScaled256Pixel(index, value)
    local ok, formatted = pcall(stringFormat, "|cFF%08X\n███|r", value)
    RefreshRowRgbPixelText(mainRow, index, ok, formatted, true)
    return ok
end

function Yonaguni:ClearNpcIdPixel()
    local entry = npcIdPixelIndex and mainRow.rgbPixels[npcIdPixelIndex]
    if entry then
        entry.frame:Hide()
        entry.frame:SetParent(nil)
        mainRow.rgbPixels[npcIdPixelIndex] = nil
    end
    if npcIdPixelIndex then
        self:CreateTexture(npcIdPixelIndex, 0)
        self:CreateTexture(npcIdPixelIndex + 1, 0)
    end
    npcIdPixelIndex = nil
end

function Yonaguni:RefreshNpcIdPixel(index, unit)
    if npcIdPixelIndex ~= index then self:ClearNpcIdPixel() end
    npcIdPixelIndex = index
    local hasText, formatted = NpcIdRgbText(unit)
    RefreshRowRgbPixelText(mainRow, index, hasText, formatted)
end

-- 主行光环/不可读格清黑；读取端由索引是否存在判断存在性。
function Yonaguni:ClearNameplateTexture(i)
    ClearRowTexture(mainRow, i)
end

Yonaguni.MainPixelCount = mainRow.capacity
Yonaguni.MainPixelMaxCount = BLOCK_MAX_CAPACITY

function Yonaguni:ClearAllTextures()
    self:ResetPixelWriteCache()
    for i = 1, mainRow.capacity do
        SetRowTexture(mainRow, i, 0)
    end
    DrawRowMarkers(mainRow)
    if nameplateRow.visible then
        for i = 1, nameplateRow.capacity do
            SetRowTexture(nameplateRow, i, 0)
        end
        DrawRowMarkers(nameplateRow)
    end
    if groupRow.visible then
        if blockInternal.InitGroupHealthSlots then
            blockInternal.InitGroupHealthSlots()
        end
        for i = 1, groupRow.capacity do
            SetRowTexture(groupRow, i, 0)
        end
        DrawRowMarkers(groupRow)
    end
end

local function ApplyRowCapacity(row, required)
    required = tonumber(required) or 0
    if row.prefixCells > 0 and required <= 0 then
        if row == groupRow and Yonaguni.ClearGroupHealthSlots then
            Yonaguni:ClearGroupHealthSlots()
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
        if (row == mainRow or row == nameplateRow) and Yonaguni.InvalidateNameplatePixels then
            Yonaguni:InvalidateNameplatePixels()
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
        if row == groupRow and blockInternal.InitGroupHealthSlots then
            blockInternal.InitGroupHealthSlots()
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
function Yonaguni:ApplyMainPixelCapacity(required)
    local capacity = ApplyRowCapacity(mainRow, required)
    self.MainPixelCount = capacity
    return capacity
end

function Yonaguni:ApplyNameplatePixelCapacity(required)
    return ApplyRowCapacity(nameplateRow, required)
end

function Yonaguni:ApplyGroupPixelCapacity(required)
    return ApplyRowCapacity(groupRow, required)
end

local function RefreshRowGeometry(row, rowIndex)
    row.layoutVersion = row.layoutVersion + 1
    row.blockWidth = screenWidth / row.blockCount
    row.blockHeight = ROW_HEIGHT
    row.frame:ClearAllPoints()
    row.frame:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, -rowIndex * ROW_HEIGHT)
    row.frame:SetSize(screenWidth, ROW_HEIGHT)
    for slotIndex, tex in pairs(row.textures) do
        if slotIndex <= row.blockCount then
            AnchorRowTexture(row, tex, slotIndex)
        end
    end
    DrawRowMarkers(row)
end

local function RefreshPixelLayoutScale()
    local nextWidth = GetScreenWidth()
    local nextRowHeight = ComputeRowHeight()
    if math.abs(nextWidth - screenWidth) < 0.01 and math.abs(nextRowHeight - ROW_HEIGHT) < 0.001 then
        return
    end
    screenWidth = nextWidth
    ROW_HEIGHT = nextRowHeight
    AURA_BLOCK_H = ROW_HEIGHT
    blockInternal.AURA_BLOCK_H = ROW_HEIGHT
    if topLeftGuide then
        topLeftGuide.frame:SetSize(ROW_HEIGHT, TOP_GUIDE_HEIGHT)
    end
    Yonaguni:ResetPixelWriteCache()
    RefreshRowGeometry(mainRow, 0)
    RefreshRowGeometry(nameplateRow, 1)
    RefreshRowGeometry(groupRow, 2)
    if Yonaguni.RefreshHealthRgbStateBlocks then
        Yonaguni:RefreshHealthRgbStateBlocks()
    end
    if blockInternal.RefreshAllCreatedCountPixels then
        blockInternal.RefreshAllCreatedCountPixels()
    end
    if Yonaguni.groupList and Yonaguni.RefreshGroupMemberHealth then
        for i = 1, #Yonaguni.groupList do
            Yonaguni:RefreshGroupMemberHealth(Yonaguni.groupList[i])
        end
    end
    if Yonaguni.ReleaseUnitAuraContainers then
        Yonaguni:ReleaseUnitAuraContainers()
    end
    if Yonaguni.RefreshUnitAuraContainers then
        Yonaguni:RefreshUnitAuraContainers()
    end
    if Yonaguni.ReleaseNameplateAuraContainers then
        Yonaguni:ReleaseNameplateAuraContainers()
    end
    if Yonaguni.RefreshNameplatePixels then
        Yonaguni:RefreshNameplatePixels()
    end
end

local scaleWatchFrame = CreateFrame("Frame")
scaleWatchFrame:RegisterEvent("UI_SCALE_CHANGED")
scaleWatchFrame:RegisterEvent("DISPLAY_SIZE_CHANGED")
scaleWatchFrame:RegisterEvent("PLAYER_ENTERING_WORLD")
scaleWatchFrame:SetScript("OnEvent", RefreshPixelLayoutScale)

for i = 1, mainRow.capacity do
    SetRowTexture(mainRow, i, 0)
end
DrawRowMarkers(mainRow)
