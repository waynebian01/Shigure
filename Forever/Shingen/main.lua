local addon, ns = ...

function Shingen:RefreshPlayerState()
    self.isInitialized = false
    self.state.isDead = UnitIsDeadOrGhost("player")
    self.state.isChatOpen = false
    self.state.drinkStatus = false
    self.state.mountCasting = false
    self:RefreshPlayerMountedState()
    self:RefreshPlayerPetState()
    self:RefreshPlayerCombatState()
    self:SetPlayerMoving(IsPlayerMoving())
    self:UpdateStateBlock("状态", "自动射击")
    self:UpdateStateBlock("状态", "自动攻击")
    self:RefreshPlayerCastStateBlocks()
    self:UpdatePlayerHealth()
    self:RefreshAssistedCombatSuggestion()
    self:RefreshTrackedUnitIdentityStates()
    self:RefreshGroupTypeState()
    self:RefreshGroupCountState()
    self:RefreshPlayerMapState()
    self:UpdateStateBlock("区域", "首领战")
    self:UpdateStateBlock("区域", "首领战难度")
    self:RefreshMythicPlusState()
    self:RefreshPlayerBars()
    self:RefreshShapeshiftFormState()
    self:UpdateStateBlock("特殊", "在背后")
    self:UpdatePlayerStagger()
    self:UpdateRune()
    self:RefreshTargetRangeState()
    self:RefreshFocusRangeState()
    self:RefreshTargetHealthState()
    self:RefreshFocusHealthState()
    self:RefreshTargetPowerState()
    self:RefreshFocusPowerState()
    self:RefreshBossUnitStates()
    self:RefreshRawValueStateBlocks()
    self:RebuildGroupRoster()
    self:RefreshAllPlayerPowers()
    C_Timer.After(1, function()
        self:RefreshPlayerConfigStateBlocks()
        self.isInitialized = true
    end)
end

-- 载入玩家 blocks 配置
function Shingen:LoadPlayerBlocks(specIndex)
    self:ResetUnitCache()
    self:ResetPixelWriteCache()
    if not specIndex or not self.ClassBlocks then
        return
    end
    local t = self.ClassBlocks[specIndex]
    if not t then return end
    local blocks = {
        state = {},
        items = {},
        equippedItems = {},
        auras = {},
        playerDebuffs = {},
        spells = {},
        talents = {},
        traits = nil,
        overrides = {},
        current = {},
        counts = {},
        nameplates = nil,
    }

    local index = 1

    -- states 支持分类表：状态/特殊/能量/区域/配置开关/目标/焦点/鼠标/宠物/首领1-5
    -- blocks.state 键：基础分类用名称本身；单位分类用 分类..名称（如 目标生命值）
    if type(t.states) == "table" then
        local stateCategoryOrder = {
            "状态", "特殊", "能量", "区域", "配置开关", "目标", "焦点", "鼠标", "宠物",
            "首领1", "首领2", "首领3", "首领4", "首领5",
        }
        local bareKeyCategories = {
            ["状态"] = true,
            ["特殊"] = true,
            ["能量"] = true,
            ["区域"] = true,
            ["配置开关"] = true,
        }
        local nested = t.states["状态"] or t.states["特殊"] or t.states["能量"]
            or t.states["区域"] or t.states["配置开关"] or t.states["目标"] or t.states["焦点"] or t.states["鼠标"]
            or t.states["宠物"]
            or t.states["首领1"] or t.states["首领2"] or t.states["首领3"]
            or t.states["首领4"] or t.states["首领5"]
        if nested then
            for _, category in ipairs(stateCategoryOrder) do
                local list = t.states[category]
                if type(list) == "table" then
                    for _, name in ipairs(list) do
                        if name then
                            local stateName = name == "难度" and "首领战难度" or name
                            local key = bareKeyCategories[category] and stateName or (category .. stateName)
                            blocks.state[key] = index
                            local rgbState = ((name == "当前生命值" or name == "最大生命值" or name == "治疗预估" or name == "治疗吸收")
                                and (category == "状态" or category == "目标" or category == "焦点" or category == "鼠标" or category == "宠物" or category:match("^首领[1-5]$")))
                                or ((name == "当前法力值" or name == "最大法力值") and category == "能量")
                                or (category == "特殊" and (name == "主手临时附魔" or name == "副手临时附魔"))
                                or (category == "能量" and (name:match("基础恢复$") or name:match("施法恢复$")))
                                or (name == "NPCID" and category == "目标")
                                or ((name == "地图" or name == "首领战") and category == "区域")
                                or name == "施法技能" and (category == "目标" or category == "焦点"
                                or category == "首领1" or category == "首领2" or category == "首领3"
                                or category == "首领4" or category == "首领5")
                            index = index + (rgbState and 2 or 1)
                        end
                    end
                end
            end
        else
            for _, name in ipairs(t.states) do
                if name then
                    blocks.state[name == "难度" and "首领战难度" or name] = index
                    index = index + ((name == "目标NPCID" or name == "地图" or name == "首领战" or name == "主手临时附魔" or name == "副手临时附魔" or name:match("基础恢复$") or name:match("施法恢复$")) and 2 or 1)
                end
            end
        end
    end

    -- auras 支持：
    --   旧：{ { spellId=... }, ... }  → 视为 player / HELPFUL
    --   玩家：player = { helpful = {...}, harmful = { [槽号] = {...} } }，兼容旧的 player 增益列表。
    --   目标和焦点分别配置 harmful/helpful，首领只配置 harmful。
    if type(t.auras) == "table" then
        local function AppendAuraList(list, unit, filter)
            if type(list) ~= "table" then return end
            for _, aura in ipairs(list) do
                if type(aura) == "table" and (aura.spellId or aura.spellIds) then
                    local auraFilter = filter
                    if aura.isPlayer == true then
                        auraFilter = auraFilter .. "|PLAYER"
                    end
                    local hasApplications = aura.maxApps == true
                    blocks.auras[index] = {
                        name = aura.name,
                        spellId = aura.spellId,
                        spellIds = aura.spellIds,
                        maxApps = hasApplications and aura.maxApps or nil,
                        highPrecision = aura.highPrecision == true,
                        unit = unit,
                        filter = auraFilter,
                    }
                    index = index + (hasApplications and 2 or 1)
                else
                    print("LoadPlayerBlocks: aura 缺少 spellId/spellIds，已跳过")
                end
            end
        end

        local nested = t.auras.player or t.auras.target or t.auras.focus
        if not nested then
            for bossIndex = 1, 5 do
                if t.auras["boss" .. bossIndex] then
                    nested = true
                    break
                end
            end
        end
        if nested then
            local player = t.auras.player
            if type(player) == "table" then
                if type(player.helpful) == "table" or type(player.harmful) == "table" then
                    AppendAuraList(player.helpful, "player", "HELPFUL")
                    if type(player.harmful) == "table" then
                        for rank = 1, 3 do
                            local entry = player.harmful[rank]
                            if type(entry) == "table" then
                                local slot = { isPlayer = entry.isPlayer == true }
                                if entry.remainingDuration == true then
                                    slot.remainingDuration = index
                                    index = index + 1
                                end
                                if entry.totalDurationTime == true then
                                    slot.totalDurationTime = index
                                    index = index + 1
                                end
                                if slot.remainingDuration or slot.totalDurationTime then
                                    slot.icon = index
                                    index = index + 2
                                end
                                blocks.playerDebuffs[rank] = slot
                            end
                        end
                    end
                else
                    AppendAuraList(player, "player", "HELPFUL")
                end
            end
            if type(t.auras.target) == "table" then
                AppendAuraList(t.auras.target.harmful, "target", "HARMFUL")
                AppendAuraList(t.auras.target.helpful, "target", "HELPFUL")
            end
            if type(t.auras.focus) == "table" then
                AppendAuraList(t.auras.focus.harmful, "focus", "HARMFUL")
                AppendAuraList(t.auras.focus.helpful, "focus", "HELPFUL")
            end
            for bossIndex = 1, 5 do
                local unit = "boss" .. bossIndex
                local boss = t.auras[unit]
                if type(boss) == "table" then
                    AppendAuraList(boss.harmful, unit, "HARMFUL")
                end
            end
        else
            AppendAuraList(t.auras, "player", "HELPFUL")
        end
    end

    local countSpellIds = {}
    if type(t.spells) == "table" then
        for _, spell in ipairs(t.spells) do
            if type(spell) ~= "table" or not spell.spellId then
                print("LoadPlayerBlocks: spell 缺少 spellId，已跳过")
            else
                local spellId = spell.spellId
                -- 同一技能的普通冷却和充能冷却共用精度。
                if not blocks.spells[spellId] then
                    blocks.spells[spellId] = {}
                end
                blocks.spells[spellId].highPrecision = spell.highPrecision == true
                blocks.spells[spellId].useSpellName = spell.useSpellName == true
                blocks.spells[spellId].name = spell.name
                if spell.charge then
                    blocks.spells[spellId].index = index
                    blocks.spells[spellId].charge = index + 1
                    index = index + 2
                else
                    blocks.spells[spellId].index = index
                    index = index + 1
                end
                if spell.forcedKnown then
                    blocks.spells[spellId].forcedKnown = spell.forcedKnown
                end
                if spell.inSpellBook then
                    blocks.spells[spellId].inSpellBook = spell.inSpellBook
                end
                local countType
                if spell.charge == true then
                    countType = "charge"
                elseif spell.castCount == true then
                    countType = "castCount"
                end
                if countType and not countSpellIds[spellId] then
                    countSpellIds[spellId] = true
                    blocks.spells[spellId].count = index
                    tinsert(blocks.counts, { valueType = countType, spellId = spellId, index = index, name = spell.name, useSpellName = spell.useSpellName == true })
                    index = index + 1
                end
                if spell.showDuration then
                    blocks.spells[spellId].duration = index
                    index = index + 1
                end
            end
        end
    end

    -- 天赋按配置顺序占用像素，与 Shigure 转换器保持一致。
    if type(t.talents) == "table" then
        for _, talent in ipairs(t.talents) do
            if type(talent) == "table" and type(talent.spellId) == "number" and talent.spellId > 0
                and talent.spellId % 1 == 0 then
                blocks.talents[#blocks.talents + 1] = { spellId = talent.spellId, index = index }
                index = index + 1
            else
                print("LoadPlayerBlocks: talent 缺少有效 spellId，已跳过")
            end
        end
    end

    -- 替换技与 Shigure 转换器一致，按原始 ID 升序，每行占一个像素。
    if type(t.override) == "table" then
        local originalIDs = {}
        for originalID, info in pairs(t.override) do
            if type(originalID) == "number" and originalID > 0 and originalID % 1 == 0
                and type(info) == "table" and type(info.overrideSpellID) == "table" then
                originalIDs[#originalIDs + 1] = originalID
            end
        end
        table.sort(originalIDs)
        for _, originalID in ipairs(originalIDs) do
            local info = t.override[originalID]
            blocks.overrides[originalID] = { index = index, targets = info.overrideSpellID }
            index = index + 1
        end
    end

    -- 数字 ID 升序，名称按 UTF-8 字节顺序，必须与配置转换器一致。
    if type(t.current) == "table" then
        local ids, names = {}, {}
        for identifier, enabled in pairs(t.current) do
            if enabled == true then
                if type(identifier) == "number" and identifier > 0 and identifier <= 9007199254740991 and identifier % 1 == 0 then
                    ids[#ids + 1] = identifier
                elseif type(identifier) == "string" and identifier ~= "" and not identifier:match("^%d+$") then
                    names[#names + 1] = identifier
                end
            end
        end
        table.sort(ids)
        table.sort(names, function(a, b)
            for i = 1, math.min(#a, #b) do
                local x, y = a:byte(i), b:byte(i)
                if x ~= y then return x < y end
            end
            return #a < #b
        end)
        for _, list in ipairs({ ids, names }) do
            for _, identifier in ipairs(list) do
                blocks.current[#blocks.current + 1] = { identifier = identifier, index = index }
                index = index + 1
            end
        end
    end

    if type(t.items) == "table" then
        local itemIDs = {}
        for itemID, info in pairs(t.items) do
            if type(itemID) == "number" and itemID > 0 and itemID % 1 == 0
                and type(info) == "table" and type(info.name) == "string" and info.name ~= "" then
                itemIDs[#itemIDs + 1] = itemID
            else
                print("LoadPlayerBlocks: item 缺少有效 itemId/name，已跳过")
            end
        end
        table.sort(itemIDs)
        local seenNames = {}
        for _, itemID in ipairs(itemIDs) do
            local info = t.items[itemID]
            if seenNames[info.name] then
                print("LoadPlayerBlocks: item 名称“" .. info.name .. "”重复，已跳过")
            elseif blocks.state[info.name] then
                print("LoadPlayerBlocks: item 名称“" .. info.name .. "”与状态字段重复，已跳过")
            else
                seenNames[info.name] = true
                blocks.state[info.name] = index
                blocks.items[itemID] = {
                    index = index,
                    name = info.name,
                    isEquipped = info.isEquipped == true,
                    highPrecision = info.highPrecision == true,
                }
                index = index + 1
            end
        end
    end

    if type(t.equippedItems) == "table" then
        for slot = 1, 19 do
            local info = t.equippedItems[slot]
            if type(info) == "table" then
                local entry = {}
                local hasAny = false
                if info.itemId == true then
                    entry.itemId = index
                    index = index + 2
                    hasAny = true
                end
                if info.cooldown == true then
                    entry.cooldown = index
                    index = index + 1
                    hasAny = true
                end
                if info.itemType == true then
                    entry.itemType = index
                    index = index + 1
                    hasAny = true
                end
                if info.itemSubType == true then
                    entry.itemSubType = index
                    index = index + 1
                    hasAny = true
                end
                if info.setID == true then
                    entry.setID = index
                    index = index + 2
                    hasAny = true
                end
                if (slot == 16 or slot == 17) and info.enchantInfo == true then
                    entry.enchantInfo = index
                    index = index + 2
                    hasAny = true
                end
                if hasAny then
                    blocks.equippedItems[slot] = entry
                end
            end
        end
    end

    if type(t.traits) == "table" and (t.traits.spent == true or t.traits.ranks == true) then
        local _, entries = self:CollectTraitsData()
        local count = math.min(#entries, 255)
        local hasSpent = t.traits.spent == true
        local hasRanks = t.traits.ranks == true
        local needed = 1 + (hasSpent and 3 or 0) + (hasRanks and count * 3 or 0)
        local maxPixels = self.MainPixelMaxCount or self.MainPixelCount
        if index + needed - 1 > maxPixels then
            print("LoadPlayerBlocks: traits 像素超出主像素行 " .. maxPixels .. " 格上限，已停用 traits")
        else
            blocks.traits = {
                countIndex = index,
                count = count,
                hasSpent = hasSpent,
                hasRanks = hasRanks,
                spentStart = hasSpent and (index + 1) or nil,
                ranksStart = hasRanks and (index + 1 + (hasSpent and 3 or 0)) or nil,
            }
            index = index + needed
        end
    end

    if type(t.group) == "table" then
        blocks.groups = {
            start = 0,
            num = 0,
            aura = {},
            debuffs = {},
        }
        local groups = blocks.groups
        local stateFields = t.group.state
        if type(stateFields) ~= "table" then
            stateFields = {}
            for _, field in ipairs({ "health", "healthMax", "incomingHeals", "healAbsorbs", "role", "dispel", "class", "dispelMagic", "dispelCurse", "dispelDisease", "dispelPoison", "dispelBleed" }) do
                local configured = tonumber(t.group[field])
                if configured and configured >= 0 then stateFields[#stateFields + 1] = field end
            end
        end
        local healthRowFields = { health = true, healthMax = true, incomingHeals = true, healAbsorbs = true }
        local dispelFields = { "dispelMagic", "dispelCurse", "dispelDisease", "dispelPoison", "dispelBleed" }
        local supported = { role = true, class = true,
            dispelMagic = true, dispelCurse = true, dispelDisease = true, dispelPoison = true, dispelBleed = true }
        local function AddGroupStateField(field)
            -- 旧驱散在原位置展开；与 C# 的布局迁移保持一致。
            if field == "dispel" then
                for _, dispelField in ipairs(dispelFields) do AddGroupStateField(dispelField) end
            elseif healthRowFields[field] then
                groups[field] = true
            elseif type(field) == "string" and supported[field] and not groups[field] then
                groups.num = groups.num + 1
                groups[field] = groups.num
            end
        end
        for _, field in ipairs(stateFields) do AddGroupStateField(field) end
        -- 队伍启用时 4 项生命字段（独立行）与职责（主行）始终启用；与 config 转换器保持一致。
        groups.health = true
        groups.healthMax = true
        groups.incomingHeals = true
        groups.healAbsorbs = true
        if not groups.role then
            groups.num = groups.num + 1
            groups.role = groups.num
        end
        -- 兼容旧的 [4]/[5] 光环键；按配置顺序压紧，不依赖键值作为像素偏移。
        local auraKeys = {}
        for key, aura in pairs(t.group.aura or {}) do
            if type(key) == "number" and type(aura) == "table" then
                auraKeys[#auraKeys + 1] = key
            end
        end
        table.sort(auraKeys)
        for _, key in ipairs(auraKeys) do
            local aura = t.group.aura[key]
            local hasSpell = type(aura.spellId) == "number" and aura.spellId > 0
            if type(aura.spellIds) == "table" then
                for _, spellId in ipairs(aura.spellIds) do
                    if type(spellId) == "number" and spellId > 0 then hasSpell = true end
                end
            end
            if hasSpell then
                groups.num = groups.num + 1
                groups.aura[groups.num] = aura
                if aura.maxApps == true then
                    groups.num = groups.num + 1
                end
            end
        end
        if type(t.group.debuffs) == "table" then
            for rank = 1, 3 do
                local entry = t.group.debuffs[rank]
                if type(entry) == "table" then
                    local slot = { isPlayer = entry.isPlayer == true }
                    if entry.remainingDuration == true then
                        groups.num = groups.num + 1
                        slot.remainingDuration = groups.num
                    end
                    if entry.totalDurationTime == true then
                        groups.num = groups.num + 1
                        slot.totalDurationTime = groups.num
                    end
                    if entry.icon == true then
                        groups.num = groups.num + 1
                        slot.icon = groups.num
                        groups.num = groups.num + 1
                    end
                    if slot.remainingDuration or slot.totalDurationTime or slot.icon then
                        groups.debuffs[rank] = slot
                    end
                end
            end
        else
            local legacyDebuffs = { playerDebuff1 = 1, playerDebuff2 = 2, playerDebuff3 = 3 }
            local seenLegacy = {}
            for _, field in ipairs(stateFields) do
                local rank = legacyDebuffs[field]
                if rank then seenLegacy[rank] = true end
            end
            for rank = 1, 3 do
                if seenLegacy[rank] then
                    groups.num = groups.num + 1
                    groups.debuffs[rank] = { totalDurationTime = groups.num, isPlayer = true }
                end
            end
        end
        -- 队伍独立占用队伍合并行（Row 1），索引偏移从 1 开始，预留 40 人槽位。
        if groups.num > 0 then
            local groupRequired = 40 * groups.num
            if groupRequired > (self.MainPixelMaxCount or self.MainPixelCount) then
                print("LoadPlayerBlocks: 队伍像素超出单像素行上限，已停用队伍")
                blocks.groups = nil
            end
        else
            blocks.groups = nil
        end
    end

    if type(t.nameplates) == "table" then
        -- 姓名板排在主行（Row 0）末尾：先 7 格单位映射，再每槽生命值/距离/战斗及可选字段。
        local mappingCount = self.NameplateMappingFieldCount or 7
        blocks.nameplates = {
            start = index,
            healthPercent = 1,
            range = 2,
            combat = 3,
            num = 3,
            auras = {},
        }
        blocks.nameplates.auraStart = blocks.nameplates.num + 1
        if type(t.nameplates.auras) == "table" then
            for _, aura in ipairs(t.nameplates.auras) do
                local hasSpell = type(aura) == "table" and type(aura.spellId) == "number" and aura.spellId > 0
                if type(aura) == "table" and type(aura.spellIds) == "table" then
                    for _, spellId in ipairs(aura.spellIds) do
                        if type(spellId) == "number" and spellId > 0 then hasSpell = true end
                    end
                end
                if hasSpell then
                    local valueOffset = blocks.nameplates.num + 1
                    blocks.nameplates.num = valueOffset
                    local maxApps = aura.maxApps == true and true or nil
                    tinsert(blocks.nameplates.auras, {
                        name = aura.name,
                        spellId = aura.spellId,
                        spellIds = aura.spellIds,
                        isPlayer = aura.isPlayer == true,
                        maxApps = maxApps,
                        highPrecision = aura.highPrecision == true,
                        valueOffset = valueOffset,
                    })
                    if maxApps then blocks.nameplates.num = blocks.nameplates.num + 1 end
                end
            end
        end
        if t.nameplates.threat == true then
            blocks.nameplates.num = blocks.nameplates.num + 1
            blocks.nameplates.threatOffset = blocks.nameplates.num
        end
        if t.nameplates.castSpell == true then
            blocks.nameplates.num = blocks.nameplates.num + 1
            blocks.nameplates.castSpellOffset = blocks.nameplates.num
            blocks.nameplates.num = blocks.nameplates.num + 1
        end
        if t.nameplates.castCountdown == true then
            blocks.nameplates.num = blocks.nameplates.num + 1
            blocks.nameplates.castCountdownOffset = blocks.nameplates.num
        end
        local maxPixels = self.MainPixelMaxCount or self.MainPixelCount
        local nameplateEnd = index + mappingCount + self.NameplateSlotCount * blocks.nameplates.num - 1
        if nameplateEnd > maxPixels then
            print("LoadPlayerBlocks: 姓名板像素超出主行 " .. maxPixels .. " 格上限，已停用姓名板")
            blocks.nameplates = nil
        else
            index = nameplateEnd + 1
        end
    end

    -- 先按各行实际占用选定容量档位（可能改变各行格宽），再重建光环容器，避免容器按旧格宽定位。
    self:ClearNpcIdPixel()
    if self.ApplyMainPixelCapacity then
        self:ApplyMainPixelCapacity(index - 1)
    end
    if self.ApplyGroupPixelCapacity then
        self:ApplyGroupPixelCapacity(blocks.groups and (40 * blocks.groups.num) or 0)
    end

    self.blocks = blocks
    self:RebuildPixelUpdateNeeds()
    self:RefreshTalents()
    self:RefreshTraits(false)
    self:RefreshOverrideSpells()
    self:RefreshCurrentSpells()
    self:RefreshEquippedItems()
    self:UpdateEquippedItemCooldowns()
    self:UpdateEquippedItemEnchants()
    self:UpdateStateBlock("目标", "NPCID")
    -- 容量和索引确定后重建；字段关闭时释放旧像素。
    self:ClearCreatureTypePixel()
    for category, unit in pairs({ ["目标"] = "target", ["焦点"] = "focus", ["鼠标"] = "mouseover",
        ["首领1"] = "boss1", ["首领2"] = "boss2", ["首领3"] = "boss3",
        ["首领4"] = "boss4", ["首领5"] = "boss5" }) do
        local key = category .. "生物类型"
        if blocks.state[key] then
            self:CreateCreatureTypePixel(key, unit, blocks.state[key])
        end
    end
    self:ClearPlayerLevelPixel()
    if blocks.state["等级"] then
        self:CreatePlayerLevelPixel(blocks.state["等级"])
    end
    if self.ReleaseUnitAuraContainers then
        self:ReleaseUnitAuraContainers()
    elseif self.ReleasePlayerAuraContainers then
        self:ReleasePlayerAuraContainers()
    end
    if self.ReleaseGroupAuraContainers then
        self:ReleaseGroupAuraContainers()
    end
    if self.RefreshGroupHealthBarVisibility then
        self:RefreshGroupHealthBarVisibility()
    end
    if self.LoadNameplatePixels then
        self:LoadNameplatePixels(blocks.nameplates)
        self:RefreshNameplatePixels()
    end
    -- 在旧姓名板区域恢复后再清空新光环格，防止重载时旧区域覆盖新布局。
    for auraIndex in pairs(blocks.auras) do self:ClearNameplateTexture(auraIndex) end
    for _, slot in pairs(blocks.playerDebuffs) do
        if slot.remainingDuration then self:ClearNameplateTexture(slot.remainingDuration) end
        if slot.totalDurationTime then self:ClearNameplateTexture(slot.totalDurationTime) end
        if slot.icon then
            self:ClearNameplateTexture(slot.icon)
            self:ClearNameplateTexture(slot.icon + 1)
        end
    end
    if blocks.groups then
        for slot = 1, 40 do
            for offset in pairs(blocks.groups.aura) do
                self:ClearGroupTexture(blocks.groups.start + (slot - 1) * blocks.groups.num + offset)
            end
            for _, debuff in pairs(blocks.groups.debuffs or {}) do
                if debuff.remainingDuration then self:ClearGroupTexture(blocks.groups.start + (slot - 1) * blocks.groups.num + debuff.remainingDuration) end
                if debuff.totalDurationTime then self:ClearGroupTexture(blocks.groups.start + (slot - 1) * blocks.groups.num + debuff.totalDurationTime) end
                if debuff.icon then
                    local iconIndex = blocks.groups.start + (slot - 1) * blocks.groups.num + debuff.icon
                    self:ClearGroupTexture(iconIndex)
                    self:ClearGroupTexture(iconIndex + 1)
                end
            end
        end
    end
end

-- 载入玩家宏（按当前职业选取；宏本身不再按专精分组）
function Shingen:LoadPlayerMacros()
    local classFile = UnitClassBase("player")
    local m = self.ClassMacros and self.ClassMacros[classFile]
    if not m then
        return
    end
    local dynamicSpells = m.dynamicSpells
    self.MacrosList = {
        dynamicSpells = dynamicSpells,
        staticSpells = m.staticSpells,
        specialSpells = m.specialSpells,
    }
    self:CreateMacro(dynamicSpells, m.staticSpells, m.specialSpells)
end
