local addon, ns = ...

local GetSpellName = C_Spell.GetSpellName
local GetSpellCooldown = C_Spell.GetSpellCooldown
local IsSpellUsable = C_Spell.IsSpellUsable
local GetSpellChargeDuration = C_Spell.GetSpellChargeDuration
local GetSpellCooldownDuration = C_Spell.GetSpellCooldownDuration
local EvaluateColorFromBoolean = C_CurveUtil.EvaluateColorFromBoolean

local IsSpellKnown = C_SpellBook.IsSpellKnown
local IsSpellInSpellBook = C_SpellBook.IsSpellInSpellBook

local target = Shingen.target
local state = Shingen.state

local spells = {}
local insertSpellTimer, insertSpellIndex = nil, nil
local insertItemTimer, insertItemIndex, insertItemId = nil, nil, nil

local ColorValue255 = CreateColor(0, 0, 1, 1)
local CooldownValue = CreateColor(0, 0, 0, 1)
local UnusableCooldown = CreateColor(0, 0, 1, 1)

local dispelCurve = C_CurveUtil.CreateColorCurve()
target.enemyCurve = C_CurveUtil.CreateColorCurve()
target.friendCurve = C_CurveUtil.CreateColorCurve()
dispelCurve:SetType(Enum.LuaCurveType.Step)
target.enemyCurve:SetType(Enum.LuaCurveType.Step)
target.friendCurve:SetType(Enum.LuaCurveType.Step)

local succSpells = {}
local succIndex = 1

local function DebugPrintNewSpellEntry(spellID)
    if succSpells[spellID] or Shingen.spellsList[spellID] then return end
    succSpells[spellID] = true
    print("[" .. spellID .. "]" .. " = { index = " .. succIndex .. ", }, -- " .. GetSpellName(spellID))
    succIndex = succIndex + 1
end

local function DebugPrintSpellBlockLine(spellID)
    local spellName = C_Spell.GetSpellName(spellID)
    print("[] = { type = \"spell\", spellId = " .. spellID .. ", name = \"" .. spellName .. "\" },")
end

Shingen.DebugPrintNewSpellEntry = DebugPrintNewSpellEntry
Shingen.DebugPrintSpellBlockLine = DebugPrintSpellBlockLine

function Shingen:IsSpellKnown(spellID)
    return IsSpellKnown(spellID)
end

-- 技能名称仅用于查询；像素和配置身份仍使用原始 spellId。
function Shingen:ResolveCooldownSpell(spellID, info)
    if info.useSpellName and type(info.name) == "string" and info.name:match("%S") then
        local spellInfo = C_Spell.GetSpellInfo(info.name)
        return info.name, spellInfo and spellInfo.spellID
    end
    return spellID, spellID
end

function Shingen:ClearInsertSpell()
    if insertSpellTimer then
        insertSpellTimer:Cancel()
        insertSpellTimer = nil
    end
    insertSpellIndex = nil
    state.insertSpell = 0
    self:UpdateStateBlock("状态", "插入法术")
end

--- index: spellsList 中的宏序号；spellName/spellId 仅用于提示
function Shingen:SetInsertSpell(index, spellName, spellId)
    if insertSpellTimer then
        insertSpellTimer:Cancel()
        insertSpellTimer = nil
    end
    insertSpellIndex = index
    state.insertSpell = index / 255
    self:UpdateStateBlock("状态", "插入法术")
    local msg = "|cff00ff00[Shingen]|r 插入法术: |cff00ff00" .. (spellName or "?") .. "|r"
        .. "（spellId: " .. (spellId or "?") .. "，序号: " .. index .. "）"
    print(msg)
    insertSpellTimer = C_Timer.NewTimer(1.5, function()
        insertSpellTimer = nil
        insertSpellIndex = nil
        state.insertSpell = 0
        Shingen:UpdateStateBlock("状态", "插入法术")
    end)
end

function Shingen:UpdateInsertSpellBySuccess(spellID)
    if not insertSpellIndex then return end
    local info = self.spellsList and self.spellsList[spellID]
    if not info or info.index ~= insertSpellIndex then return end
    self:ClearInsertSpell()
end

function Shingen:ClearInsertItem()
    if insertItemTimer then
        insertItemTimer:Cancel()
        insertItemTimer = nil
    end
    insertItemIndex = nil
    insertItemId = nil
    state.insertItem = 0
    self:UpdateStateBlock("状态", "插入物品")
end

--- index: itemsList 中的本地序号；itemName/itemId 仅用于提示
function Shingen:SetInsertItem(index, itemName, itemId)
    if insertItemTimer then
        insertItemTimer:Cancel()
        insertItemTimer = nil
    end
    insertItemIndex = index
    insertItemId = itemId
    state.insertItem = index / 255
    self:UpdateStateBlock("状态", "插入物品")
    local msg = "|cff00ff00[Shingen]|r 插入物品: |cff00ff00" .. (itemName or "?") .. "|r"
        .. "（itemId: " .. (itemId or "?") .. "，序号: " .. index .. "）"
    print(msg)
    insertItemTimer = C_Timer.NewTimer(1.5, function()
        insertItemTimer = nil
        insertItemIndex = nil
        insertItemId = nil
        state.insertItem = 0
        Shingen:UpdateStateBlock("状态", "插入物品")
    end)
end

function Shingen:UpdateInsertItemBySuccess(spellID)
    if not insertItemId then return end
    local getItemSpell = C_Item and C_Item.GetItemSpell
    if not getItemSpell then return end
    local itemSpellID = select(2, getItemSpell(insertItemId))
    if not itemSpellID or itemSpellID ~= spellID then return end
    self:ClearInsertItem()
end

local function UpdateCooldownSpellKnown()
    spells = {}
    if not Shingen.blocks or not Shingen.blocks.spells then return end
    C_Timer.After(1, function()
        local blocks = Shingen.blocks
        if not blocks or not blocks.spells then return end
        for spellID, info in pairs(blocks.spells) do
            local _, knownSpellID = Shingen:ResolveCooldownSpell(spellID, info)
            local isKnown = knownSpellID and Shingen:IsSpellKnown(knownSpellID)
            if info.inSpellBook then
                isKnown = knownSpellID and IsSpellInSpellBook(knownSpellID)
            end
            if isKnown or info.forcedKnown then
                spells[spellID] = info
            else
                if info.index then
                    Shingen:CreateTexture(info.index, 1)
                end
                if info.charge then
                    Shingen:CreateTexture(info.charge, 1)
                end
                if info.duration then
                    Shingen:CreateTexture(info.duration, 1)
                end
            end
        end
    end)
end

local DEFENSIVE_DISPEL_TYPE_NAMES = {
    [1] = "Magic",
    [2] = "Curse",
    [3] = "Disease",
    [4] = "Poison",
    [11] = "Bleed",
}

local OFFENSIVE_DISPEL_TYPE_NAMES = {
    [1] = "Magic",
    [9] = "Enrage",
}

function Shingen:UpdateSpellKnown()
    UpdateCooldownSpellKnown()

    local dispelCapabilities = {
        [1] = true,
        [2] = true,
        [3] = true,
        [4] = true,
        [11] = true,
    }
    local offensiveDispelCapabilities = {
        [1] = true,
        [9] = true,
    }

    self.dispelCapabilities = dispelCapabilities
    self.offensiveDispelCapabilities = offensiveDispelCapabilities

    local includeDispelTypes = {}
    for id, can in pairs(dispelCapabilities) do
        local name = DEFENSIVE_DISPEL_TYPE_NAMES[id]
        if can and name then
            includeDispelTypes[name] = true
        end
    end
    self.includeDispelTypes = includeDispelTypes

    local includeOffensiveDispelTypes = {}
    for id, can in pairs(offensiveDispelCapabilities) do
        local name = OFFENSIVE_DISPEL_TYPE_NAMES[id]
        if can and name then
            includeOffensiveDispelTypes[name] = true
        end
    end
    self.includeOffensiveDispelTypes = includeOffensiveDispelTypes

    dispelCurve:ClearPoints()
    target.enemyCurve:ClearPoints()
    target.friendCurve:ClearPoints()

    for i, v in pairs(dispelCapabilities) do
        if v then
            dispelCurve:AddPoint(i, CreateColor(0, 1, i / 255, 1))
            target.friendCurve:AddPoint(i, CreateColor(0, 1, (i + 11) / 255, 1))
        else
            dispelCurve:AddPoint(i, CreateColor(0, 0, 0, 1))
            target.friendCurve:AddPoint(i, CreateColor(0, 0, 11 / 255, 1))
        end
    end

    for i, v in pairs(offensiveDispelCapabilities) do
        if v then
            if i == 9 then
                target.enemyCurve:AddPoint(9, CreateColor(0, 1, 3 / 255, 1))
            else
                target.enemyCurve:AddPoint(i, CreateColor(0, 1, (i + 1) / 255, 1))
            end
        else
            target.enemyCurve:AddPoint(i, CreateColor(0, 0, 1 / 255, 1))
        end
    end
end

function Shingen:UpdateSpellCooldown()
    if not spells then return end
    local curve255 = self.curve255
    for spellID, info in pairs(spells) do
        local spellIdentifier = self:ResolveCooldownSpell(spellID, info)
        local index = info.index
        local curve = info.highPrecision and self.castCurve or curve255
        -- charge-only 条目只有 .charge，没有冷却像素索引
        local cdDurationObj = (index or info.duration) and GetSpellCooldownDuration(spellIdentifier)
        if index then
            local cdInfo = GetSpellCooldown(spellIdentifier)
            if cdDurationObj and cdInfo then
                local result = cdDurationObj:EvaluateRemainingDuration(curve, 1)
                ColorValue255:SetRGBA(0, index / 255, 254 / 255)
                ---@diagnostic disable-next-line: param-type-mismatch
                local value = EvaluateColorFromBoolean(cdInfo.isEnabled, result, ColorValue255)
                local _, _, b = value:GetRGB()
                ---@diagnostic disable-next-line: undefined-field
                if cdInfo.isOnGCD then b = 0 end
                local isUsable, insufficientPower = IsSpellUsable(spellIdentifier)
                CooldownValue:SetRGBA(0, 0, b, 1)
                -- 两个返回值都为 false 时标记不可用；能量不足仍保留原冷却。
                local powerValue = EvaluateColorFromBoolean(insufficientPower, CooldownValue, UnusableCooldown)
                local usableValue = EvaluateColorFromBoolean(isUsable, CooldownValue, powerValue)
                _, _, b = usableValue:GetRGB()
                self:CreateTexture(index, b)
            else
                self:CreateTexture(index, 1)
            end
        end
        if info.duration then
            if cdDurationObj and cdDurationObj.EvaluateTotalDuration then
                local color = cdDurationObj:EvaluateTotalDuration(curve)
                local _, _, b = color:GetRGB()
                self:CreateTexture(info.duration, b)
            else
                self:CreateTexture(info.duration, 1)
            end
        end
        local chargeIndex = info.charge
        if chargeIndex then
            local chDurationObj = GetSpellChargeDuration(spellIdentifier)
            if chDurationObj then
                local result = chDurationObj:EvaluateRemainingDuration(curve)
                ---@diagnostic disable-next-line: param-type-mismatch
                local _, _, b = result:GetRGB()
                self:CreateTexture(chargeIndex, b)
            else
                self:CreateTexture(chargeIndex, 1)
            end
        end
    end
end

function Shingen:GetItemRemainingTime(itemID, isEquipped, highPrecision)
    local itemExists
    if isEquipped then
        itemExists = itemID and C_Item.IsEquippedItem(itemID)
    else
        local itemCount = itemID and C_Item.GetItemCount(itemID)
        itemExists = itemCount and itemCount > 0
    end
    if not itemExists then
        return 255
    end
    local startTimeSeconds, durationSeconds, enableCooldownTimer = C_Item.GetItemCooldown(itemID)
    if startTimeSeconds == nil or durationSeconds == nil
        or enableCooldownTimer == nil or enableCooldownTimer == false or enableCooldownTimer == 0 then
        return 255
    end
    if startTimeSeconds <= 0 or durationSeconds <= 0 then
        return 0
    end
    local remainingTime = durationSeconds - (GetTime() - startTimeSeconds)
    if remainingTime <= 0 then return 0 end
    -- 254/255 保留原有不可用协议；普通精度仍向上取整。
    local encoded = highPrecision and math.floor(remainingTime * 10 + 0.5) or math.ceil(remainingTime)
    return math.min(254, encoded)
end

function Shingen:UpdateItemCooldown()
    local items = self.blocks and self.blocks.items
    if items then
        for itemID, info in pairs(items) do
            self:CreateTexture(info.index, self:GetItemRemainingTime(itemID, info.isEquipped, info.highPrecision) / 255)
        end
    end
    self:UpdateEquippedItemCooldowns()
end

local function WriteEquippedRgbNumber(self, index, value)
    if issecretvalue and issecretvalue(value) then
        self:RefreshRgbNumberPixel(index, value)
        return
    end
    self:ClearRgbSpellPixel(index)
    self:CreateNumberTexture(index, type(value) == "number" and value or 0)
end

local function GetTemporaryWeaponEnchantSeconds(slot)
    local milliseconds = nil
    if C_PaperDollInfo and C_PaperDollInfo.GetTemporaryEnchantmentInfo then
        local info = C_PaperDollInfo.GetTemporaryEnchantmentInfo(slot)
        milliseconds = info and info.remainingTimeMs
    elseif type(GetWeaponEnchantInfo) == "function" then
        local hasMH, mhExp, _, _, hasOH, ohExp = GetWeaponEnchantInfo()
        if slot == INVSLOT_MAINHAND and hasMH then
            milliseconds = mhExp
        elseif slot == INVSLOT_OFFHAND and hasOH then
            milliseconds = ohExp
        end
    end
    if not (issecretvalue and issecretvalue(milliseconds)) and type(milliseconds) == "number" then
        return math.ceil(math.max(0, milliseconds) / 1000)
    end
    return 0
end

function Shingen:GetEquippedItemRemainingTime(slot)
    local itemID = GetInventoryItemID("player", slot)
    if not itemID then
        return 255
    end
    local startTimeSeconds, durationSeconds, enableCooldownTimer = GetInventoryItemCooldown("player", slot)
    if (issecretvalue and (issecretvalue(startTimeSeconds) or issecretvalue(durationSeconds) or issecretvalue(enableCooldownTimer))) then
        return 255
    end
    if startTimeSeconds == nil or durationSeconds == nil
        or enableCooldownTimer == nil or enableCooldownTimer == false or enableCooldownTimer == 0 then
        return 255
    end
    if startTimeSeconds <= 0 or durationSeconds <= 0 then
        return 0
    end
    local remainingTime = durationSeconds - (GetTime() - startTimeSeconds)
    if remainingTime <= 0 then return 0 end
    return math.min(254, math.ceil(remainingTime))
end

local function RefreshEquippedItemSlot(self, slot, entry)
    local itemID = GetInventoryItemID("player", slot)
    local isSecretId = issecretvalue and issecretvalue(itemID)
    if entry.itemId then
        WriteEquippedRgbNumber(self, entry.itemId, itemID or 0)
    end
    local classID, subclassID = nil, nil
    if (entry.itemType or entry.itemSubType) and itemID and not isSecretId and C_Item and C_Item.GetItemInfoInstant then
        local _, _, _, _, _, cid, subid = C_Item.GetItemInfoInstant(itemID)
        classID, subclassID = cid, subid
    end
    if entry.itemType then
        local typeValue = (type(classID) == "number" and classID >= 0 and classID <= 254) and classID or 255
        self:CreateTexture(entry.itemType, typeValue / 255)
    end
    if entry.itemSubType then
        local subTypeValue = (type(subclassID) == "number" and subclassID >= 0 and subclassID <= 254) and subclassID or 255
        self:CreateTexture(entry.itemSubType, subTypeValue / 255)
    end
    if entry.setID then
        local setID = 0
        if itemID and not isSecretId and C_Item and C_Item.GetItemInfo then
            local itemLink = GetInventoryItemLink("player", slot)
            local rawSetID = select(16, C_Item.GetItemInfo(itemLink or itemID))
            if not (issecretvalue and issecretvalue(rawSetID)) and type(rawSetID) == "number" and rawSetID > 0 then
                setID = rawSetID
            end
        end
        WriteEquippedRgbNumber(self, entry.setID, setID)
    end
end

function Shingen:RefreshEquippedItems(slotFilter)
    local equipped = self.blocks and self.blocks.equippedItems
    if not equipped then return end
    if slotFilter then
        local entry = equipped[slotFilter]
        if entry then
            RefreshEquippedItemSlot(self, slotFilter, entry)
        end
        return
    end
    for slot, entry in pairs(equipped) do
        RefreshEquippedItemSlot(self, slot, entry)
    end
end

function Shingen:RefreshEquippedItemByItemID(loadedItemID)
    local equipped = self.blocks and self.blocks.equippedItems
    if not equipped then return end
    for slot, entry in pairs(equipped) do
        if entry.setID then
            local itemID = GetInventoryItemID("player", slot)
            if not (issecretvalue and issecretvalue(itemID)) and itemID == loadedItemID then
                RefreshEquippedItemSlot(self, slot, entry)
            end
        end
    end
end

function Shingen:UpdateEquippedItemCooldowns(slotFilter)
    local equipped = self.blocks and self.blocks.equippedItems
    if not equipped then return end
    if slotFilter then
        local entry = equipped[slotFilter]
        if entry and entry.cooldown then
            self:CreateTexture(entry.cooldown, self:GetEquippedItemRemainingTime(slotFilter) / 255)
        end
        return
    end
    for slot, entry in pairs(equipped) do
        if entry.cooldown then
            self:CreateTexture(entry.cooldown, self:GetEquippedItemRemainingTime(slot) / 255)
        end
    end
end

function Shingen:UpdateEquippedItemEnchants()
    local equipped = self.blocks and self.blocks.equippedItems
    if not equipped then return end
    for _, slot in ipairs({ 16, 17 }) do
        local entry = equipped[slot]
        if entry and entry.enchantInfo then
            WriteEquippedRgbNumber(self, entry.enchantInfo, GetTemporaryWeaponEnchantSeconds(slot))
        end
    end
end

-- 直接判断配置的法术 ID，不使用会查询替换技的 IsSpellKnown 包装。
function Shingen:RefreshTalents()
    local talents = self.blocks and self.blocks.talents
    if not talents then return end
    for _, talent in ipairs(talents) do
        self:CreateTexture(talent.index, IsSpellKnown(talent.spellId) and 1 / 255 or 0)
    end
end

-- 收集无限服 3 棵天赋树的花费与全部可见天赋节点（按树序 + 节点 ID 升序固定排列）。
-- 无限服 3 系位于同一棵 treeID 下，按可见节点 posX 的树间大间距拆分为左/中/右 3 系。
local TRAIT_TREE_GAP_THRESHOLD = 1500

local function AssignTraitTreeClusters(nodes)
    local xSeen, xs = {}, {}
    for i = 1, #nodes do
        local x = nodes[i].posX
        if type(x) == "number" and not xSeen[x] then
            xSeen[x] = true
            xs[#xs + 1] = x
        end
    end
    table.sort(xs)
    if #xs == 0 then
        return {}
    end

    local clusters = { { minX = xs[1], maxX = xs[1], count = 0 } }
    for i = 2, #xs do
        if xs[i] - xs[i - 1] > TRAIT_TREE_GAP_THRESHOLD then
            clusters[#clusters + 1] = { minX = xs[i], maxX = xs[i], count = 0 }
        else
            clusters[#clusters].maxX = xs[i]
        end
    end

    -- 兜底：若阈值未切出 3 组，则按相邻最大两处间距切分。
    if #clusters < 3 and #xs >= 3 then
        local gaps = {}
        for i = 1, #xs - 1 do
            gaps[#gaps + 1] = { idx = i, diff = xs[i + 1] - xs[i] }
        end
        table.sort(gaps, function(a, b) return a.diff > b.diff end)
        local cuts = { gaps[1].idx, gaps[2].idx }
        table.sort(cuts)
        clusters = {
            { minX = xs[1], maxX = xs[cuts[1]], count = 0 },
            { minX = xs[cuts[1] + 1], maxX = xs[cuts[2]], count = 0 },
            { minX = xs[cuts[2] + 1], maxX = xs[#xs], count = 0 },
        }
    end

    for i = 1, #nodes do
        local x = nodes[i].posX
        if type(x) == "number" then
            for c = 1, #clusters do
                if x >= clusters[c].minX and x <= clusters[c].maxX then
                    clusters[c].count = clusters[c].count + 1
                    break
                end
            end
        end
    end

    -- 若存在屏幕外残留孤立节点形成多余簇，只保留节点数最多的 3 棵主天赋树并按从左到右排序。
    if #clusters > 3 then
        table.sort(clusters, function(a, b) return a.count > b.count end)
        clusters = { clusters[1], clusters[2], clusters[3] }
        table.sort(clusters, function(a, b) return a.minX < b.minX end)
    end

    return clusters
end

function Shingen:CollectTraitsData()
    local spent = { 0, 0, 0 }
    local entries = {}
    if not (C_ClassTalents and C_ClassTalents.GetActiveConfigID and C_Traits and C_Traits.GetConfigInfo) then
        return spent, entries
    end
    local configID = C_ClassTalents.GetActiveConfigID()
    if not configID or configID <= 0 then
        return spent, entries
    end
    local configInfo = C_Traits.GetConfigInfo(configID)
    local treeIDs = configInfo and configInfo.treeIDs
    if type(treeIDs) ~= "table" or #treeIDs == 0 then
        return spent, entries
    end

    local function ReadTreeNodes(treeID)
        local result = {}
        local rawNodes = C_Traits.GetTreeNodes(treeID)
        if type(rawNodes) ~= "table" then
            return result
        end
        local nodeIDs = {}
        for i = 1, #rawNodes do
            nodeIDs[i] = rawNodes[i]
        end
        table.sort(nodeIDs)
        for _, nodeID in ipairs(nodeIDs) do
            local nodeInfo = C_Traits.GetNodeInfo(configID, nodeID)
            if nodeInfo and (nodeInfo.maxRanks or 0) > 0 and nodeInfo.isVisible ~= false then
                local rank = math.max(0, math.min(255, math.floor(tonumber(nodeInfo.ranksPurchased) or 0)))
                local entryID = (nodeInfo.activeEntry and nodeInfo.activeEntry.entryID)
                    or (nodeInfo.entryIDs and nodeInfo.entryIDs[1])
                local entryInfo = entryID and C_Traits.GetEntryInfo(configID, entryID)
                local defInfo = entryInfo and entryInfo.definitionID
                    and C_Traits.GetDefinitionInfo(entryInfo.definitionID)
                local spellId = defInfo and defInfo.spellID
                if not (type(spellId) == "number" and spellId > 0 and spellId <= 0xFFFFFF and spellId % 1 == 0) then
                    spellId = nil
                end
                result[#result + 1] = {
                    nodeID = nodeID,
                    posX = nodeInfo.posX,
                    rank = rank,
                    spellId = spellId,
                }
            end
        end
        return result
    end

    if #treeIDs >= 3 then
        for treeIndex = 1, 3 do
            local treeSpent = 0
            for _, node in ipairs(ReadTreeNodes(treeIDs[treeIndex])) do
                treeSpent = treeSpent + node.rank
                if node.spellId then
                    entries[#entries + 1] = { spellId = node.spellId, rank = node.rank }
                end
            end
            spent[treeIndex] = math.min(255, treeSpent)
        end
        return spent, entries
    end

    local allNodes = ReadTreeNodes(treeIDs[1])
    local clusters = AssignTraitTreeClusters(allNodes)
    local byTree = { {}, {}, {} }
    for _, node in ipairs(allNodes) do
        local treeIndex = nil
        if type(node.posX) == "number" then
            for c = 1, math.min(#clusters, 3) do
                if node.posX >= clusters[c].minX and node.posX <= clusters[c].maxX then
                    treeIndex = c
                    break
                end
            end
        end
        if treeIndex then
            spent[treeIndex] = spent[treeIndex] + node.rank
            if node.spellId then
                local bucket = byTree[treeIndex]
                bucket[#bucket + 1] = { spellId = node.spellId, rank = node.rank }
            end
        end
    end
    for treeIndex = 1, 3 do
        spent[treeIndex] = math.min(255, spent[treeIndex])
        for _, entry in ipairs(byTree[treeIndex]) do
            entries[#entries + 1] = entry
        end
    end
    return spent, entries
end

-- traits 像素块：1 格总天赋数 + 可选 3 格树花费 + 可选 N*(2 格 spellId + 1 格花费)。
function Shingen:RefreshTraits(allowRebuild)
    local traits = self.blocks and self.blocks.traits
    if not traits then return end
    local spent, entries = self:CollectTraitsData()
    local count = math.min(#entries, 255)
    if allowRebuild ~= false and traits.hasRanks and count ~= traits.count then
        self:RebuildSpecializationState()
        return
    end
    self:CreateTexture(traits.countIndex, count / 255)
    if traits.hasSpent and traits.spentStart then
        for i = 1, 3 do
            self:CreateTexture(traits.spentStart + i - 1, math.min(255, spent[i] or 0) / 255)
        end
    end
    if traits.hasRanks and traits.ranksStart then
        for i = 1, traits.count do
            local entry = entries[i]
            local base = traits.ranksStart + (i - 1) * 3
            self:CreateNumberTexture(base, entry and entry.spellId or 0)
            self:CreateTexture(base + 2, math.min(255, entry and entry.rank or 0) / 255)
        end
    end
end

-- 返回固定目标槽位 1–5；原始技能、未知替换和无法读取的结果均清零。
function Shingen:RefreshOverrideSpells()
    local overrides = self.blocks and self.blocks.overrides
    if not overrides then return end
    local getOverride = C_Spell and C_Spell.GetOverrideSpell
    for originalID, info in pairs(overrides) do
        local value = 0
        if type(getOverride) == "function" then
            local ok, spellID = pcall(getOverride, originalID)
            if ok and not (issecretvalue and issecretvalue(spellID)) and type(spellID) == "number"
                and spellID ~= originalID then
                -- 不用 ipairs：中间空位不能截断后面的固定序号。
                for slot = 1, 5 do
                    if info.targets[slot] == spellID then
                        value = slot
                        break
                    end
                end
            end
        end
        self:CreateTexture(info.index, value / 255)
    end
end

-- 秘密布尔值只交给原生颜色求值，不参与 Lua 判断。
local currentFalseColor = CreateColor(0, 0, 0, 1)
local currentTrueColor = CreateColor(0, 0, 1 / 255, 1)
function Shingen:RefreshCurrentSpells()
    local current = self.blocks and self.blocks.current
    if not current then return end
    for _, entry in ipairs(current) do
        local color = C_CurveUtil.EvaluateColorFromBoolean(C_Spell.IsCurrentSpell(entry.identifier), currentTrueColor, currentFalseColor)
        local _, _, blue = color:GetRGB()
        self:CreateTexture(entry.index, blue)
    end
end
