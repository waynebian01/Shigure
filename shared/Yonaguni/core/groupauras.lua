local addon, ns = ...

local type = type
local pairs = pairs
local ipairs = ipairs
local next = next
local pcall = pcall
local tinsert = tinsert
local mathFloor = math.floor
local mathMax = math.max
local mathMin = math.min
local stringFormat = string.format
local isSec = issecretvalue

local blockInternal = Yonaguni._blockInternal
local COLOR_BARS_STRATA = blockInternal.COLOR_BARS_STRATA
local RGB_SECRET_FONT_HEIGHT = blockInternal.RGB_SECRET_FONT_HEIGHT
local RGB_SECRET_SHIFT_OFFSET = blockInternal.RGB_SECRET_SHIFT_OFFSET
local GROUP_HEALTH_MAX_SLOTS = blockInternal.GROUP_HEALTH_MAX_SLOTS
local GROUP_HEALTH_FIELDS_PER_SLOT = blockInternal.GROUP_HEALTH_FIELDS_PER_SLOT
local GROUP_HEALTH_CELL_COUNT = blockInternal.GROUP_HEALTH_CELL_COUNT
local AURA_DURATION_STRATA = blockInternal.AURA_DURATION_STRATA
local AURA_DURATION_LEVEL = blockInternal.AURA_DURATION_LEVEL
local groupRow = blockInternal.groupRow
local EnsureAuraContainerLoaded = blockInternal.EnsureAuraContainerLoaded
local SetPixelColor = blockInternal.SetPixelColor
local GetRowTexture = blockInternal.GetRowTexture
local BuildIncludeSpellIDs = blockInternal.BuildIncludeSpellIDs
local AuraSlotFilters = blockInternal.AuraSlotFilters
local MakeZeroSlotInitializer = blockInternal.MakeZeroSlotInitializer
local AddDurationAuraSlotPair = blockInternal.AddDurationAuraSlotPair
local RebindContainerSpellFilters = blockInternal.RebindContainerSpellFilters
local ReleaseFrame = blockInternal.ReleaseFrame
local PLAYER_DEBUFF_METRICS = blockInternal.PLAYER_DEBUFF_METRICS
local WriteRowRgbIconMarker = blockInternal.WriteRowRgbIconMarker
local CreateRankedDebuffContainer = blockInternal.CreateRankedDebuffContainer
local DISPEL_DURATION_FIELDS = blockInternal.DISPEL_DURATION_FIELDS
local MakeDispelDurationSlotInitializer = blockInternal.MakeDispelDurationSlotInitializer

--[[============================================================================
    队伍生命值 RGB 格（合并在 Row 2 YonaguniGroupBar 前段第 1..160 格）
    布局：
      第 0 格：起始锚点 (0, 2, 161)
      第 1..160 格：40 队员 × 4 RGB24 字段（health, healthMax, incomingHeals, healAbsorbs）
      第 161..160+capacity 格：队伍索引格（role / class / dispel / aura / debuffs）
      第 161+capacity 格：纯红终止格 (255, 0, 0)
    正式服统一按 value >> 8（÷256，上限 0xFFFFFFFF）编码，秘密值经 |cFF%08X\n███|r 截高 24 位绘制。
    无限服保持原始数值（上限 0xFFFFFF），秘密值经 |cFF%06X█|r 原样绘制。
============================================================================]]

local groupHealthFonts = {}

local function InitGroupHealthSlots()
    for cell = 1, GROUP_HEALTH_CELL_COUNT do
        local tex = GetRowTexture(groupRow, 1 + cell)
        if tex then SetPixelColor(tex, 0, 0, 0, 1) end
        local fontEntry = groupHealthFonts[cell]
        if fontEntry then fontEntry.frame:Hide() end
    end
end
blockInternal.InitGroupHealthSlots = InitGroupHealthSlots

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
        glyph:SetFontHeight(RGB_SECRET_FONT_HEIGHT)
        glyph:SetTextColor(1, 1, 1)
        glyph:SetFixedColor(false)
        if Yonaguni.isForever then
            glyph:SetPoint("CENTER", frame, "CENTER")
        else
            glyph:SetPoint("BOTTOM", frame, "BOTTOM", 0, RGB_SECRET_SHIFT_OFFSET)
        end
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

function Yonaguni:SetGroupHealthCell(slot, fieldOffset, value)
    if not groupRow.visible then return end
    if not slot or slot < 1 or slot > GROUP_HEALTH_MAX_SLOTS then return end
    if not fieldOffset or fieldOffset < 1 or fieldOffset > GROUP_HEALTH_FIELDS_PER_SLOT then return end
    local cell = (slot - 1) * GROUP_HEALTH_FIELDS_PER_SLOT + fieldOffset
    local tex = GetGroupHealthTexture(cell)
    if not tex then return end
    if not isSec(value) then
        local fontEntry = groupHealthFonts[cell]
        if fontEntry then fontEntry.frame:Hide() end
        local encoded = 0
        if type(value) == "number" and value == value then
            if self.isForever then
                encoded = mathFloor(mathMax(0, mathMin(0xFFFFFF, value)))
            else
                encoded = mathFloor(mathMax(0, mathMin(value, 0xFFFFFFFF)) / 256)
            end
        end
        SetPixelColor(tex, mathFloor(encoded / 65536) / 255,
            (mathFloor(encoded / 256) % 256) / 255, (encoded % 256) / 255, 1)
        return
    end
    SetPixelColor(tex, 0, 0, 0, 1)
    local fmt = self.isForever and "|cFF%06X█|r" or "|cFF%08X\n███|r"
    local ok, formatted = pcall(stringFormat, fmt, value)
    if ok then
        local fontEntry = GetGroupHealthFont(cell)
        fontEntry.glyph:SetText(formatted)
        fontEntry.frame:Show()
    else
        local fontEntry = groupHealthFonts[cell]
        if fontEntry then fontEntry.frame:Hide() end
    end
end

function Yonaguni:ClearGroupHealthSlots()
    for cell = 1, GROUP_HEALTH_CELL_COUNT do
        local tex = groupRow.textures[1 + cell]
        if tex then SetPixelColor(tex, 0, 0, 0, 1) end
        local fontEntry = groupHealthFonts[cell]
        if fontEntry then fontEntry.frame:Hide() end
    end
end

function Yonaguni:RefreshGroupHealthBarVisibility()
    local groups = self.blocks and self.blocks.groups
    if not (groups and (groups.health or groups.healthMax or groups.incomingHeals or groups.healAbsorbs)) then
        self:ClearGroupHealthSlots()
    end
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

function Yonaguni:ReleaseGroupAuraContainers()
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

    local container = CreateFrame("AuraContainer", nil, UIParent, "CustomAuraContainerTemplate")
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
    container.yonaguniSpellIdSlots = {
        {
            key = slotKey,
            includeSpellIDs = includeSpellIDs,
        },
    }

    return container
end

local function CreateGroupMemberAuraContainer(memberIndex, groups, auraDefs, dispelDefs)
    EnsureAuraContainerLoaded()

    local container = CreateFrame("AuraContainer", nil, UIParent, "CustomAuraContainerTemplate")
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

    container.yonaguniDispelDurationSlots = {}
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
            tinsert(container.yonaguniDispelDurationSlots, { key = key, auraType = def.auraType })
        end
    end

    return container
end

--- 按当前 groupList 为每个成员创建/绑定单位光环槽
function Yonaguni:RefreshGroupAuraContainers()
    local groups = Yonaguni.blocks and Yonaguni.blocks.groups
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

    local groupList = Yonaguni.groupList or {}
    local group = Yonaguni.group or {}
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
                container.yonaguniUnit = unit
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
                roleContainer.yonaguniUnit = unit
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

local function RebindGroupAuraContainers()
    local groupIndices = {}
    for memberIndex in pairs(groupAuraContainers) do
        tinsert(groupIndices, memberIndex)
    end
    table.sort(groupIndices)
    for _, memberIndex in ipairs(groupIndices) do
        local container = groupAuraContainers[memberIndex]
        RebindContainerSpellFilters(container, container.yonaguniUnit)
    end

    local roleOverlayIndices = {}
    for memberIndex in pairs(groupRoleOverlayContainers) do
        tinsert(roleOverlayIndices, memberIndex)
    end
    table.sort(roleOverlayIndices)
    for _, memberIndex in ipairs(roleOverlayIndices) do
        local container = groupRoleOverlayContainers[memberIndex]
        RebindContainerSpellFilters(container, container.yonaguniUnit)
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
end
blockInternal.RebindGroupAuraContainers = RebindGroupAuraContainers
