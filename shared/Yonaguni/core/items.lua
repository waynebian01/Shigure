local addon, ns = ...

local GetTime = GetTime
local GetInventoryItemID = GetInventoryItemID
local GetInventoryItemCooldown = GetInventoryItemCooldown
local GetInventoryItemLink = GetInventoryItemLink
local isSec = issecretvalue
local select = select
local type = type
local pairs = pairs
local ipairs = ipairs
local mathFloor = math.floor
local mathCeil = math.ceil
local mathMax = math.max
local mathMin = math.min

local state = Yonaguni.state

local insertItemTimer, insertItemId = nil, nil
local WEAPON_ENCHANT_SLOTS = { 16, 17 }

function Yonaguni:ClearInsertItem()
    if insertItemTimer then
        insertItemTimer:Cancel()
        insertItemTimer = nil
    end
    insertItemId = nil
    state.insertItem = 0
    self:UpdateStateBlock("状态", "插入物品")
end

--- index: itemsList 中的本地序号；itemName/itemId 仅用于提示
function Yonaguni:SetInsertItem(index, itemName, itemId)
    if insertItemTimer then
        insertItemTimer:Cancel()
        insertItemTimer = nil
    end
    insertItemId = itemId
    state.insertItem = index / 255
    self:UpdateStateBlock("状态", "插入物品")
    local msg = "|cff00ff00[Yonaguni]|r 插入物品: |cff00ff00" .. (itemName or "?") .. "|r"
        .. "（itemId: " .. (itemId or "?") .. "，序号: " .. index .. "）"
    print(msg)
    insertItemTimer = C_Timer.NewTimer(1.5, function()
        insertItemTimer = nil
        insertItemId = nil
        state.insertItem = 0
        Yonaguni:UpdateStateBlock("状态", "插入物品")
    end)
end

function Yonaguni:UpdateInsertItemBySuccess(spellID)
    if not insertItemId then return end
    local getItemSpell = C_Item and C_Item.GetItemSpell
    if not getItemSpell then return end
    local itemSpellID = select(2, getItemSpell(insertItemId))
    if not itemSpellID or itemSpellID ~= spellID then return end
    self:ClearInsertItem()
end

function Yonaguni:GetItemRemainingTime(itemID, isEquipped, highPrecision)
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
    local encoded = highPrecision and mathFloor(remainingTime * 10 + 0.5) or mathCeil(remainingTime)
    return mathMin(254, encoded)
end

function Yonaguni:UpdateItemCooldown()
    local items = self.blocks and self.blocks.items
    if items then
        for itemID, info in pairs(items) do
            self:CreateTexture(info.index, self:GetItemRemainingTime(itemID, info.isEquipped, info.highPrecision) / 255)
        end
    end
    self:UpdateEquippedItemCooldowns()
end

local function WriteEquippedRgbNumber(self, index, value)
    if isSec and isSec(value) then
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
    if not (isSec and isSec(milliseconds)) and type(milliseconds) == "number" then
        return mathCeil(mathMax(0, milliseconds) / 1000)
    end
    return 0
end

function Yonaguni:GetEquippedItemRemainingTime(slot)
    local itemID = GetInventoryItemID("player", slot)
    if not itemID then
        return 255
    end
    local startTimeSeconds, durationSeconds, enableCooldownTimer = GetInventoryItemCooldown("player", slot)
    if (isSec and (isSec(startTimeSeconds) or isSec(durationSeconds) or isSec(enableCooldownTimer))) then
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
    return mathMin(254, mathCeil(remainingTime))
end

local function RefreshEquippedItemSlot(self, slot, entry)
    local itemID = GetInventoryItemID("player", slot)
    local isSecretId = isSec and isSec(itemID)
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
            if not (isSec and isSec(rawSetID)) and type(rawSetID) == "number" and rawSetID > 0 then
                setID = rawSetID
            end
        end
        WriteEquippedRgbNumber(self, entry.setID, setID)
    end
end

function Yonaguni:RefreshEquippedItems(slotFilter)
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

function Yonaguni:RefreshEquippedItemByItemID(loadedItemID)
    local equipped = self.blocks and self.blocks.equippedItems
    if not equipped then return end
    for slot, entry in pairs(equipped) do
        if entry.setID then
            local itemID = GetInventoryItemID("player", slot)
            if not (isSec and isSec(itemID)) and itemID == loadedItemID then
                RefreshEquippedItemSlot(self, slot, entry)
            end
        end
    end
end

function Yonaguni:UpdateEquippedItemCooldowns(slotFilter)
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

function Yonaguni:UpdateEquippedItemEnchants()
    local equipped = self.blocks and self.blocks.equippedItems
    if not equipped then return end
    for _, slot in ipairs(WEAPON_ENCHANT_SLOTS) do
        local entry = equipped[slot]
        if entry and entry.enchantInfo then
            WriteEquippedRgbNumber(self, entry.enchantInfo, GetTemporaryWeaponEnchantSeconds(slot))
        end
    end
end
