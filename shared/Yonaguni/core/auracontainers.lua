local addon, ns = ...

local type = type
local pairs = pairs
local ipairs = ipairs
local next = next
local tinsert = tinsert
local mathFloor = math.floor
local stringFormat = string.format
local UnitExists = UnitExists
local UnitCanAssist = UnitCanAssist
local UnitCanAttack = UnitCanAttack

local blockInternal = Yonaguni._blockInternal
local BLOCK_SCHEME_SPAN = blockInternal.BLOCK_SCHEME_SPAN
local BLOCK_MAX_CAPACITY = blockInternal.BLOCK_MAX_CAPACITY
local RGB_MARKER_BASE_RED = blockInternal.RGB_MARKER_BASE_RED
local AURA_DURATION_CHAR = blockInternal.AURA_DURATION_CHAR
local AURA_ENABLE_MOUSE = blockInternal.AURA_ENABLE_MOUSE
local AURA_DURATION_STRATA = blockInternal.AURA_DURATION_STRATA
local AURA_DURATION_LEVEL = blockInternal.AURA_DURATION_LEVEL
local mainRow = blockInternal.mainRow
local nameplateRow = blockInternal.nameplateRow
local EncodeBlockChannels = blockInternal.EncodeBlockChannels
local EnsureAuraContainerLoaded = blockInternal.EnsureAuraContainerLoaded
local SetPixelColor = blockInternal.SetPixelColor
local RowCellXOffset = blockInternal.RowCellXOffset
local GetRowTexture = blockInternal.GetRowTexture

--[[============================================================================
    AuraContainer（列表来自 ClassBlocks auras + spellId/spellIds）
    单位：player / target / focus；filter：HELPFUL / HARMFUL
    includeSpellIDs 可绑多个 ID：任一存在即显示（AuraSlot 取排序最前的一个）
    参考：AuraContainer_AI_Reference_zh-CN.md（PTR 7）
============================================================================]]

local UNIT_AURA_REBIND_ORDER = { "player", "target", "focus", "boss1", "boss2", "boss3", "boss4", "boss5" }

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
    local auras = Yonaguni.blocks and Yonaguni.blocks.auras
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
    button:SetSize(row.blockWidth * (hasApplications and 2 or 1), row.blockHeight)
    button:SetClipsChildren(true)
    ConfigureAuraButtonMouse(button)
    button:ClearAllPoints()
    button:SetPoint("TOPLEFT", row.frame, "TOPLEFT", RowCellXOffset(row, index), 0)
end

local function CreateAuraPixelCell(row, button, index, offset, blue)
    local cell = CreateFrame("Frame", nil, button)
    cell:SetSize(row.blockWidth, row.blockHeight)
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
    local scheme = mathFloor((index - 1) / BLOCK_SCHEME_SPAN)
    local position = index - scheme * BLOCK_SCHEME_SPAN
    -- R/G 标识格子，B 编码层数；超过 255 层时沿用最后一条规则。
    for count = 0, 255 do
        rules[#rules + 1] = {
            threshold = count,
            format = stringFormat("|cFF%02X%02X%02X%s|r",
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

local durationColorCurves = {}
local totalDurationColorCurves = {}

--- 对齐 CreateTexture(i, b)：绿通道编码索引，蓝通道将不足 1 秒钳为 1，其余编码到 255。
--- ColorCurve 创建后只读且无容器专属绑定，按 (index, highPrecision) 缓存复用。
local function MakeDurationColorCurve(index, highPrecision)
    local cacheKey = highPrecision and (index + BLOCK_MAX_CAPACITY) or index
    local cached = durationColorCurves[cacheKey]
    if cached then return cached end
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
    durationColorCurves[cacheKey] = curve
    return curve
end

local function MakeTotalDurationColorCurve(index)
    local cached = totalDurationColorCurves[index]
    if cached then return cached end
    local r, g = EncodeBlockChannels(index)
    local curve = C_CurveUtil.CreateColorCurve()
    curve:SetType(Enum.LuaCurveType.Linear)
    -- 永久光环总时长为 0，编码为 255；限时值不足 1 秒为 1。
    curve:AddPoint(0, CreateColor(r, g, 1, 1))
    curve:AddPoint(0.001, CreateColor(r, g, 1 / 255, 1))
    curve:AddPoint(1, CreateColor(r, g, 1 / 255, 1))
    curve:AddPoint(255, CreateColor(r, g, 1, 1))
    totalDurationColorCurves[index] = curve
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
    duration:SetFontHeight(88)
    duration:SetFixedColor(false)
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
        icon:SetSize(row.blockWidth, row.blockHeight)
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

    container.yonaguniAuraSlots = container.yonaguniAuraSlots or {}
    tinsert(container.yonaguniAuraSlots, {
        keyPrefix = slotKeyPrefix,
        index = index,
        filter = filter,
        includeSpellIDs = includeSpellIDs,
    })
end

function Yonaguni:AddNameplateAuraPixelSlots(container, slotKeyPrefix, includeSpellIDs, index, isPlayer, maxApps, highPrecision)
    local filter = isPlayer == true and "HARMFUL|PLAYER" or "HARMFUL"
    AddDurationAuraSlotPair(nameplateRow, container, slotKeyPrefix, filter, includeSpellIDs, index, maxApps, highPrecision)
end

-- 姓名板容器池复用及过场后重绑：SetUnit -> SetAuraSlotCandidateFilters -> UpdateAllAuras。
function Yonaguni:RebindNameplateAuraContainer(container, unit)
    if not container then return end
    local bindUnit = unit or container.yonaguniUnit
    if not bindUnit then return end
    container.yonaguniUnit = bindUnit
    container:SetUnit(bindUnit)
    local allowHarmful = UnitExists(bindUnit) and not UnitCanAssist("player", bindUnit)
    if container.yonaguniAuraSlots then
        for _, slot in ipairs(container.yonaguniAuraSlots) do
            local timedKey = slot.keyPrefix .. "_timed_" .. slot.index
            local permanentKey = slot.keyPrefix .. "_permanent_" .. slot.index
            if allowHarmful then
                container:SetAuraSlotCandidateFilters(timedKey, AuraSlotFilters(slot.includeSpellIDs, AURA_TIMED_MAX_DURATION))
                container:SetAuraSlotCandidateFilters(permanentKey, AuraSlotFilters(slot.includeSpellIDs))
            else
                container:SetAuraSlotCandidateFilters(timedKey, AURA_MATCH_NONE_FILTERS)
                container:SetAuraSlotCandidateFilters(permanentKey, AURA_MATCH_NONE_FILTERS)
            end
        end
    end
    if Yonaguni.isRetail and container.yonaguniSpellIdSlots then
        for _, slot in ipairs(container.yonaguniSpellIdSlots) do
            container:SetAuraSlotCandidateFilters(slot.key, allowHarmful and AuraSlotFilters(slot.includeSpellIDs) or AURA_MATCH_NONE_FILTERS)
        end
    end
    if container.UpdateAllAuras then
        container:UpdateAllAuras()
    end
end

local function ApplyUnitAuraReactionFilters(container, unit)
    local slots = container and container.yonaguniAuraSlots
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
        container.yonaguniUnit = unit
        container:SetUnit(unit)
    end
end

--- 重绑全部光环槽的 spellId 候选过滤，并强制容器重新分配光环
--- 顺序：SetUnit → SetAuraSlotCandidateFilters → UpdateAllAuras（避免 SetUnit 冲掉过滤）
local function RebindContainerSpellFilters(container, unit)
    if not container then
        return
    end
    local bindUnit = unit or container.yonaguniUnit
    KickAuraContainer(container, bindUnit)

    if container.yonaguniAuraSlots then
        ApplyUnitAuraReactionFilters(container, bindUnit or "player")
    end
    if container.yonaguniSpellIdSlots then
        for _, slot in ipairs(container.yonaguniSpellIdSlots) do
            local filters
            if Yonaguni.isRetail then
                filters = (not slot.filter or IsAuraFilterAllowedForUnit(bindUnit, slot.filter))
                    and AuraSlotFilters(slot.includeSpellIDs) or AURA_MATCH_NONE_FILTERS
            else
                filters = AuraSlotFilters(slot.includeSpellIDs)
            end
            container:SetAuraSlotCandidateFilters(slot.key, filters)
        end
    end
    if container.yonaguniDispelDurationSlots then
        for _, slot in ipairs(container.yonaguniDispelDurationSlots) do
            -- 每次重建过滤表，保持各类独立且不受职业驱散能力影响。
            container:SetAuraSlotCandidateFilters(slot.key, {
                includeDispelTypes = { [slot.auraType] = true },
            })
        end
    end
    if container.yonaguniUnitDispelSlots then
        local canAttack = bindUnit and UnitCanAttack("player", bindUnit)
        local canAssist = bindUnit and UnitCanAssist("player", bindUnit)
        for _, slot in ipairs(container.yonaguniUnitDispelSlots) do
            local enabled = (slot.reaction == "enemy" and canAttack and not canAssist)
                or (slot.reaction == "friend" and canAssist)
            local source = slot.reaction == "enemy"
                and Yonaguni.includeOffensiveDispelTypes
                or Yonaguni.includeDispelTypes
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
    button:SetSize(mainRow.blockWidth, mainRow.blockHeight)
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
    local scheme = mathFloor((index - 1) / BLOCK_SCHEME_SPAN)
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
    local cellHeight = row.blockHeight
    local host = CreateFrame("Frame", nil, row.frame)
    host:SetSize(cellWidth, cellHeight)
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
            curve = MakeTotalDurationColorCurve(index)
        end
    end
    container:AddAuraGroup("player_debuff", "HARMFUL|INCLUDE_NAME_PLATE_ONLY", {
        candidateFilters = isPlayer and { isFromPlayerOrPlayerPet = true } or nil,
        maxFrameCount = 3,
        sortMethod = AuraContainerSortMethod.Default,
        sortDirection = AuraContainerSortDirection.Normal,
        layout = { elementSpacing = 0, elementWidth = cellWidth, elementHeight = cellHeight },
        initializeFrame = function(button)
            button:SetSize(cellWidth, cellHeight)
            button:SetClipsChildren(true)
            ConfigureAuraButtonMouse(button)
            if trackIcon then
                local icon = button:CreateTexture(nil, "ARTWORK")
                icon:SetPoint("TOP", button, "TOP", 0, 0)
                icon:SetSize(cellWidth, cellHeight)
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
    local slots = Yonaguni.blocks and Yonaguni.blocks.playerDebuffs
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

function Yonaguni:ReleaseUnitAuraContainers()
    for _, key in pairs(UNIT_AURA_CONTAINER_KEYS) do
        ReleaseFrame(Yonaguni[key])
        Yonaguni[key] = nil
    end
    for index, entry in pairs(playerDebuffContainers) do
        ReleaseFrame(entry.container)
        entry.host:Hide()
        entry.host:SetParent(nil)
        playerDebuffContainers[index] = nil
    end
end

local function GetUnitDispelStateIndex(unit)
    local stateBlocks = Yonaguni.blocks and Yonaguni.blocks.state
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
    container.yonaguniUnitDispelSlots = slots
end

local function GetUnitGarroteStateIndex(unit)
    if not Yonaguni.isRetail then return nil end
    local stateBlocks = Yonaguni.blocks and Yonaguni.blocks.state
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
    container.yonaguniSpellIdSlots = container.yonaguniSpellIdSlots or {}
    tinsert(container.yonaguniSpellIdSlots, slot)
end

-- 姓名板容器只绑定敌对单位，因此可以直接启用同一原生图标槽。
function Yonaguni:AddNameplateGarroteIconSlot(container, index)
    if not self.isRetail then return end
    AddGarroteIconSlot(nameplateRow, container, index, "nameplate_garrote_icon")
    local slot = container.yonaguniSpellIdSlots[#container.yonaguniSpellIdSlots]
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
        duration:SetFontHeight(88)
        duration:SetFixedColor(false)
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
    local stateBlocks = Yonaguni.blocks and Yonaguni.blocks.state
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
    container.yonaguniDispelDurationSlots = {}
    for _, def in ipairs(defs) do
        local key = "player_dispel_" .. def.auraType
        container:AddAuraSlot(key, "HARMFUL", {
            candidateFilters = { includeDispelTypes = { [def.auraType] = true } },
            sortMethod = AuraContainerSortMethod.ExpirationOnly,
            sortDirection = AuraContainerSortDirection.Reverse,
            initializeFrame = MakeDispelDurationSlotInitializer(mainRow, def.index),
        })
        tinsert(container.yonaguniDispelDurationSlots, { key = key, auraType = def.auraType })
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

    local durationSlots = CreateFrame("AuraContainer", nil, UIParent, "CustomAuraContainerTemplate")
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
    if Yonaguni.isRetail then
        AddGarroteIconSlot(mainRow, durationSlots, garroteIndex)
    end

    Yonaguni[key] = durationSlots
    durationSlots.yonaguniUnit = unit
    RebindContainerSpellFilters(durationSlots, unit)
end

function Yonaguni:RefreshUnitAuraContainers()
    RefreshPlayerDebuffContainers()
    for unit, key in pairs(UNIT_AURA_CONTAINER_KEYS) do
        if not Yonaguni[key] then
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
function Yonaguni:UpdateUnitAuraContainer(unit)
    local key = UNIT_AURA_CONTAINER_KEYS[unit]
    if not key then
        return
    end
    RebindContainerSpellFilters(Yonaguni[key], unit)
end

--- 过场后重绑全部光环槽的 spellId / 驱散过滤，避免槽位落到“第一个光环”。
--- 登录后只重绑过滤，不修改受限 AuraButton 布局。
function Yonaguni:RebindAuraSpellFilters()
    for _, unit in ipairs(UNIT_AURA_REBIND_ORDER) do
        local key = UNIT_AURA_CONTAINER_KEYS[unit]
        RebindContainerSpellFilters(Yonaguni[key], unit)
    end
    for _, entry in pairs(playerDebuffContainers) do
        if entry.rgbMarkerIndex then WriteRowRgbIconMarker(entry.row or mainRow, entry.rgbMarkerIndex) end
        entry.container:SetUnit("player")
        entry.container:UpdateAllAuras()
    end

    if blockInternal.RefreshAllCreatedCountPixels then
        blockInternal.RefreshAllCreatedCountPixels()
    end

    if blockInternal.RebindGroupAuraContainers then
        blockInternal.RebindGroupAuraContainers()
    end

    if self.RebindNameplateAuraFilters then self:RebindNameplateAuraFilters() end
end

blockInternal.BuildIncludeSpellIDs = BuildIncludeSpellIDs
blockInternal.AuraSlotFilters = AuraSlotFilters
blockInternal.MakeZeroSlotInitializer = MakeZeroSlotInitializer
blockInternal.AddDurationAuraSlotPair = AddDurationAuraSlotPair
blockInternal.RebindContainerSpellFilters = RebindContainerSpellFilters
blockInternal.ReleaseFrame = ReleaseFrame
blockInternal.PLAYER_DEBUFF_METRICS = PLAYER_DEBUFF_METRICS
blockInternal.WriteRowRgbIconMarker = WriteRowRgbIconMarker
blockInternal.CreateRankedDebuffContainer = CreateRankedDebuffContainer
blockInternal.DISPEL_DURATION_FIELDS = DISPEL_DURATION_FIELDS
blockInternal.MakeDispelDurationSlotInitializer = MakeDispelDurationSlotInitializer
