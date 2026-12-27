local addon, ns = ...

local UnitExists = UnitExists
local UnitIsFriend = UnitIsFriend
local UnitIsUnit = UnitIsUnit
local UnitHealthPercent = UnitHealthPercent
local UnitCanAttack = UnitCanAttack
local UnitAffectingCombat = UnitAffectingCombat
local UnitThreatSituation = UnitThreatSituation
local isSec = issecretvalue
local select = select
local type = type
local tostring = tostring
local pairs = pairs
local ipairs = ipairs
local wipe = wipe
local mathMax = math.max
local mathMin = math.min
local tableConcat = table.concat
local tableSort = table.sort

-- 姓名板独立行（Row 1 YonaguniNameplateBar）：先 7 格单位映射（目标/焦点/首领1–5），再每单位 num 格（生命值、距离、战斗、光环及可选状态）。
-- 槽位像素：index = start + mappingCount + (slot - 1) * num + offset - 1；沿用行内 R/G 索引与 B 数值。
-- 不存在的单位整段置黑（无索引），无需增加存在标记格。
local NAMEPLATE_SLOT_COUNT = 40
local NAMEPLATE_MAPPING_COUNT = 7
local MAPPING_UNITS = {
    "target",
    "focus",
    "boss1",
    "boss2",
    "boss3",
    "boss4",
    "boss5",
}

local auraContainers = {}
local auraPoolSignature = nil
local pixelConfig
local slotInitialized = {}
local existingSlots = {}
local slotExists = {}
local nameplateUnits = Yonaguni.unitTokens.nameplate
local nameplateTargetUnits = {}
local nameplateUnitToSlot = {}
for slot = 1, NAMEPLATE_SLOT_COUNT do
    local unit = nameplateUnits[slot]
    nameplateUnitToSlot[unit] = slot
    nameplateTargetUnits[slot] = unit .. "target"
end

function Yonaguni:InvalidateNameplatePixels()
    wipe(slotInitialized)
    for _, unit in ipairs(nameplateUnits) do self:InvalidateUnitCache(unit) end
end

local function PixelIndex(config, slot, offset)
    return config.start + NAMEPLATE_MAPPING_COUNT + (slot - 1) * config.num + offset - 1
end

local function MappingPixelIndex(config, mappingIndex)
    return config.start + mappingIndex - 1
end

local function RegionEnd(config)
    return config.start + NAMEPLATE_MAPPING_COUNT + NAMEPLATE_SLOT_COUNT * config.num - 1
end

local function ClearSlot(slot)
    if not pixelConfig then return end
    if slotInitialized[slot] == false then return end
    slotInitialized[slot] = false
    Yonaguni:InvalidateUnitCache(nameplateUnits[slot])
    if pixelConfig.castSpellOffset then
        Yonaguni:ClearNameplateRgbSpellPixel(PixelIndex(pixelConfig, slot, pixelConfig.castSpellOffset))
    end
    for offset = 1, pixelConfig.num do
        Yonaguni:ClearNameplateRowTexture(PixelIndex(pixelConfig, slot, offset))
    end
end

local function BuildAuraConfigSignature(config, blockWidth)
    local garroteOffset = Yonaguni.isRetail and config and config.improvedGarroteOffset or nil
    if not config or (#config.auras == 0 and not garroteOffset) then
        return nil
    end
    local parts = {
        tostring(blockWidth or 0),
        tostring(config.start or 0),
        tostring(config.num or 0),
    }
    if Yonaguni.isRetail then
        parts[#parts + 1] = tostring(garroteOffset or 0)
    end
    for _, aura in ipairs(config.auras) do
        local ids = {}
        if aura.spellId then ids[#ids + 1] = aura.spellId end
        if type(aura.spellIds) == "table" then
            for _, spellId in ipairs(aura.spellIds) do
                ids[#ids + 1] = spellId
            end
        end
        tableSort(ids)
        parts[#parts + 1] = tableConcat({
            tostring(aura.valueOffset or 0),
            aura.isPlayer and "1" or "0",
            aura.maxApps and "1" or "0",
            aura.highPrecision and "1" or "0",
            tableConcat(ids, ","),
        }, ":")
    end
    return tableConcat(parts, "|")
end

-- 槽位对象池停用：不解除父级也不丢弃引用，避免姓名板频繁进出导致永久 Frame 泄漏。
local function DeactivateAuraContainer(slot)
    local container = auraContainers[slot]
    if not container or not container.active then return end
    container:SetEnabled(false)
    container:Hide()
    container.active = false
end

local function DestroyAuraContainer(slot)
    local container = auraContainers[slot]
    if not container then return end
    container:SetEnabled(false)
    container:Hide()
    container:SetParent(nil)
    auraContainers[slot] = nil
end

local function CreateNameplateAuraContainer(slot, unit, config)
    local garroteOffset = Yonaguni.isRetail and config.improvedGarroteOffset or nil
    if #config.auras == 0 and not garroteOffset then return nil end

    if C_AddOns and not C_AddOns.IsAddOnLoaded("Blizzard_AuraContainer") then
        C_AddOns.LoadAddOn("Blizzard_AuraContainer")
    end
    local container = CreateFrame(
        "AuraContainer", nil, UIParent, "CustomAuraContainerTemplate"
    )
    container:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, 0)
    container:SetFrameStrata("TOOLTIP")
    container:SetFrameLevel(9003)
    container.yonaguniUnit = unit
    container:SetUnit(unit)

    for auraIndex, aura in ipairs(config.auras) do
        local includeSpellIDs = {}
        if aura.spellId then includeSpellIDs[aura.spellId] = true end
        if type(aura.spellIds) == "table" then
            for _, spellId in ipairs(aura.spellIds) do
                includeSpellIDs[spellId] = true
            end
        end
        local index = PixelIndex(config, slot, aura.valueOffset)
        Yonaguni:AddNameplateAuraPixelSlots(
            container, "nameplate_" .. slot .. "_aura_" .. auraIndex, includeSpellIDs, index, aura.isPlayer, aura.maxApps, aura.highPrecision
        )
    end
    if garroteOffset then
        Yonaguni:AddNameplateGarroteIconSlot(container, PixelIndex(config, slot, garroteOffset))
    end
    container:SetEnabled(true)
    container:Show()
    container.active = true
    return container
end

local function RefreshAuraContainer(slot, unit, config)
    local garroteOffset = Yonaguni.isRetail and config.improvedGarroteOffset or nil
    if #config.auras == 0 and not garroteOffset then
        DeactivateAuraContainer(slot)
        return
    end
    local container = auraContainers[slot]
    if not container then
        auraContainers[slot] = CreateNameplateAuraContainer(slot, unit, config)
        return
    end
    if container.active then return end
    Yonaguni:RebindNameplateAuraContainer(container, unit)
    container:SetEnabled(true)
    container:Show()
    container.active = true
end

-- UnitIsUnit 结果不可读（密钥值）或未匹配时返回 0。
local function FindNameplateSlot(unit)
    if type(unit) ~= "string" or unit == "" then
        return 0
    end
    if not UnitExists(unit) then
        return 0
    end

    for _, slot in ipairs(existingSlots) do
        local isSame = UnitIsUnit(unit, nameplateUnits[slot])
        if isSec and isSec(isSame) then
            -- 该对不可读，继续找可读匹配；全部不可读则最终为 0。
        elseif isSame then
            return slot
        end
    end
    return 0
end

function Yonaguni:ReleaseNameplateAuraContainers()
    for slot in pairs(auraContainers) do DestroyAuraContainer(slot) end
    auraPoolSignature = nil
end

-- 过场结束后原生候选过滤可能失效，原位重绑活跃池容器恢复全部光环/图标槽，不重建 Frame。
function Yonaguni:RebindNameplateAuraFilters()
    for slot, container in pairs(auraContainers) do
        if container.active then
            self:RebindNameplateAuraContainer(container, nameplateUnits[slot])
        end
    end
    self:RefreshNameplatePixels()
end

function Yonaguni:RefreshNameplateUnitMappings()
    local config = pixelConfig
    if not config or not config.start then return end

    -- 同一次刷新只采集一次存在性，按原槽位顺序筛掉不存在的候选。
    wipe(existingSlots)
    for slot = 1, NAMEPLATE_SLOT_COUNT do
        local unit = nameplateUnits[slot]
        slotExists[slot] = self:ReadUnitValue(unit, "exists", UnitExists, unit)
        if slotExists[slot] then existingSlots[#existingSlots + 1] = slot end
    end
    for mappingIndex = 1, NAMEPLATE_MAPPING_COUNT do
        local slot = FindNameplateSlot(MAPPING_UNITS[mappingIndex])
        self:SetNameplateTexture(MappingPixelIndex(config, mappingIndex), slot / 255)
    end
end

function Yonaguni:LoadNameplatePixels(config)
    local blockWidth = self.GetNameplateRowBlockWidth and self:GetNameplateRowBlockWidth() or 0
    local newSignature = BuildAuraConfigSignature(config, blockWidth)
    if newSignature and auraPoolSignature and newSignature ~= auraPoolSignature then
        -- 布局、格宽或光环配置变化，旧槽位绑定已失效，释放后按新布局按需重建。
        self:ReleaseNameplateAuraContainers()
        auraPoolSignature = newSignature
    else
        for slot, container in pairs(auraContainers) do
            DeactivateAuraContainer(slot)
            container:ClearAllPoints()
            container:SetPoint("TOPLEFT", UIParent, "TOPLEFT", 0, 0)
        end
        if newSignature then
            auraPoolSignature = newSignature
        end
    end
    if pixelConfig then
        if pixelConfig.castSpellOffset then
            for slot = 1, NAMEPLATE_SLOT_COUNT do
                self:ClearNameplateRgbSpellPixel(PixelIndex(pixelConfig, slot, pixelConfig.castSpellOffset))
            end
        end
        for index = pixelConfig.start, RegionEnd(pixelConfig) do
            self:SetNameplateTexture(index, 0)
        end
    end
    pixelConfig = config
    self:InvalidateNameplatePixels()
    if not pixelConfig then return end
    for mappingIndex = 1, NAMEPLATE_MAPPING_COUNT do
        self:SetNameplateTexture(MappingPixelIndex(pixelConfig, mappingIndex), 0)
    end
    for slot = 1, NAMEPLATE_SLOT_COUNT do ClearSlot(slot) end
    self:RefreshNameplateUnitMappings()
end

-- 只采集已配置字段，原生结果原样保存；不比较原始业务值。
local function RefreshNameplateSlot(self, slot, unit, config)
    local values = self.unitCache[unit].values
    if config.healthPercent then
        self:ReadUnitValue(unit, "healthColor", UnitHealthPercent, unit, false, self.curve100)
    end
    if config.range then
        self:ReadUnitValue(unit, "attackable", UnitCanAttack, "player", unit)
    end
    if config.combat then
        self:ReadUnitValue(unit, "combat", UnitAffectingCombat, unit)
    end
    if config.threatOffset then
        self:ReadUnitValue(unit, "threat", UnitThreatSituation, "player", unit)
    end

    if not slotInitialized[slot] then
        -- 只在槽位首次使用或重用时初始化底色，不能每轮先清零再写值。
        for offset = 1, config.num do self:SetNameplateTexture(PixelIndex(config, slot, offset), 0) end
        for _, aura in ipairs(config.auras) do
            self:ClearNameplateRowTexture(PixelIndex(config, slot, aura.valueOffset))
        end
        slotInitialized[slot] = true
    end
    if config.healthPercent then
        local _, _, value = values.healthColor:GetRGB()
        self:SetNameplateTexture(PixelIndex(config, slot, config.healthPercent), value)
    end
    if config.range then
        local maxRange = 0
        if values.attackable then maxRange = select(2, self:GetUnitRangeBounds(unit)) end
        self:SetNameplateTexture(PixelIndex(config, slot, config.range),
            mathMax(0, mathMin(255, maxRange or 0)) / 255)
    end
    if config.combat then
        self:SetNameplateTexture(PixelIndex(config, slot, config.combat), values.combat and 1 / 255 or 0)
    end
    if config.threatOffset then
        self:SetNameplateTexture(PixelIndex(config, slot, config.threatOffset), (values.threat or 0) / 255)
    end
    if config.castSpellOffset then
        self:RefreshNameplateRgbSpellPixel(PixelIndex(config, slot, config.castSpellOffset), unit)
    end
    if config.castCountdownOffset then
        self:SetNameplateTexture(PixelIndex(config, slot, config.castCountdownOffset), self:GetUnitCastCountdownPixel(unit))
    end
    if config.targetOffset then
        self:SetNameplateTexture(PixelIndex(config, slot, config.targetOffset),
            self:GetUnitIdentityPixelIfExists(nameplateTargetUnits[slot]))
    end
    RefreshAuraContainer(slot, unit, config)
end

function Yonaguni:RefreshNameplatePixels()
    local config = pixelConfig
    if not config or config.num <= 0 then return end
    self:RefreshNameplateUnitMappings()
    for slot = 1, NAMEPLATE_SLOT_COUNT do
        local unit = nameplateUnits[slot]
        local hostile = slotExists[slot] and not UnitIsFriend("player", unit)
        if hostile then
            self:WithUnitSample(unit, RefreshNameplateSlot, slot, unit, config)
        else
            DeactivateAuraContainer(slot)
            ClearSlot(slot)
        end
    end
end

function Yonaguni:RefreshNameplateCastPixel(unit)
    local config = pixelConfig
    if not config or not (config.castSpellOffset or config.castCountdownOffset) then return end
    local slot = nameplateUnitToSlot[unit]
    if not slot then return end
    local hostile = UnitExists(unit) and not UnitIsFriend("player", unit)
    if config.castSpellOffset then
        local index = PixelIndex(config, slot, config.castSpellOffset)
        if hostile then
            self:RefreshNameplateRgbSpellPixel(index, unit)
        else
            self:ClearNameplateRgbSpellPixel(index)
            self:ClearNameplateRowTexture(index)
            self:ClearNameplateRowTexture(index + 1)
        end
    end
    if config.castCountdownOffset then
        local index = PixelIndex(config, slot, config.castCountdownOffset)
        if hostile then
            self:SetNameplateTexture(index, self:GetUnitCastCountdownPixel(unit))
        else
            self:ClearNameplateRowTexture(index)
        end
    end
end

function Yonaguni:RefreshNameplateTargetPixel(unit)
    local config = pixelConfig
    if not config or not config.targetOffset then return end
    local slot = nameplateUnitToSlot[unit]
    if not slot then return end
    local index = PixelIndex(config, slot, config.targetOffset)
    local hostile = UnitExists(unit) and not UnitIsFriend("player", unit)
    if hostile then
        self:SetNameplateTexture(index, self:GetUnitIdentityPixelIfExists(nameplateTargetUnits[slot]))
    else
        self:ClearNameplateRowTexture(index)
    end
end

function Yonaguni:ClearNameplatePixelSlot(unit)
    local slot = nameplateUnitToSlot[unit]
    if not slot then return end
    DeactivateAuraContainer(slot)
    ClearSlot(slot)
end

Yonaguni.NameplateSlotCount = NAMEPLATE_SLOT_COUNT
Yonaguni.NameplateMappingFieldCount = NAMEPLATE_MAPPING_COUNT
