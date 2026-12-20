local addon, ns = ...

local type = type
local ipairs = ipairs
local tonumber = tonumber
local pcall = pcall
local mathFloor = math.floor
local mathMax = math.max
local mathMin = math.min

local function ClampByte(value)
    local num = tonumber(value) or 0
    return mathMax(0, mathMin(255, mathFloor(num)))
end

local function IsValidSpellId(spellId)
    return type(spellId) == "number" and spellId > 0 and spellId <= 0xFFFFFF and spellId % 1 == 0
end

local function ResolveEntrySpell(configID, entryID)
    if not entryID then return nil, nil end
    local entryInfo = C_Traits.GetEntryInfo(configID, entryID)
    local defInfo = entryInfo and entryInfo.definitionID
        and C_Traits.GetDefinitionInfo(entryInfo.definitionID)
    local spellId = defInfo and (defInfo.spellID or defInfo.overriddenSpellID)
    if not IsValidSpellId(spellId) then
        return nil, entryInfo
    end
    return spellId, entryInfo
end

-- ============================================================================
-- 无限服：收集 3 棵天赋树的花费与全部可见天赋节点（按树序 + 节点 ID 升序固定排列）。
-- 无限服 3 系位于同一棵 treeID 下，按可见节点 posX 的树间大间距拆分为左/中/右 3 系。
-- ============================================================================
local TRAIT_TREE_GAP_THRESHOLD = 1500

local function AssignForeverTraitTreeClusters(nodes)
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

local function CollectForeverTraitsData(configID, treeIDs)
    local spent = { 0, 0, 0 }
    local entries = {}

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
                local rank = ClampByte(nodeInfo.ranksPurchased)
                local entryID = (nodeInfo.activeEntry and nodeInfo.activeEntry.entryID)
                    or (nodeInfo.entryIDs and nodeInfo.entryIDs[1])
                local spellId = ResolveEntrySpell(configID, entryID)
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
            spent[treeIndex] = mathMin(255, treeSpent)
        end
        return spent, entries, 0
    end

    local allNodes = ReadTreeNodes(treeIDs[1])
    local clusters = AssignForeverTraitTreeClusters(allNodes)
    local byTree = { {}, {}, {} }
    for _, node in ipairs(allNodes) do
        local treeIndex = nil
        if type(node.posX) == "number" then
            for c = 1, mathMin(#clusters, 3) do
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
        spent[treeIndex] = mathMin(255, spent[treeIndex])
        for _, entry in ipairs(byTree[treeIndex]) do
            entries[#entries + 1] = entry
        end
    end
    return spent, entries, 0
end

-- ============================================================================
-- 正式服：收集「通用天赋（Tree 1）」与「专精天赋（Tree 2）」花费及每个天赋加点。
-- 排除英雄天赋子树（subTreeID ~= nil / SubTreeSelection）；兼容二选一 Choice 节点、
-- 多阶 Tiered/Apex 节点与免费起始节点；使用 activeRank 忽略未提交的草稿点击。
-- ============================================================================
local function FindRetailSplitX(nodes, classMaxX, specMinX)
    if type(classMaxX) == "number" and type(specMinX) == "number" and classMaxX < specMinX then
        return (classMaxX + specMinX) * 0.5
    end
    local xSeen, xs = {}, {}
    for i = 1, #nodes do
        local x = nodes[i].posX
        if type(x) == "number" and not xSeen[x] then
            xSeen[x] = true
            xs[#xs + 1] = x
        end
    end
    table.sort(xs)
    if #xs < 2 then
        return nil
    end
    local bestGap = -1
    local splitX = nil
    for i = 1, #xs - 1 do
        local diff = xs[i + 1] - xs[i]
        if diff > bestGap then
            bestGap = diff
            splitX = (xs[i] + xs[i + 1]) * 0.5
        end
    end
    return splitX
end

local function ExtractRetailNodeEntries(configID, nodeInfo)
    local items = {}
    local activeRank = ClampByte(
        nodeInfo.activeRank ~= nil and nodeInfo.activeRank
        or nodeInfo.currentRank ~= nil and nodeInfo.currentRank
        or nodeInfo.ranksPurchased)
    local activeEntryID = nodeInfo.activeEntry and nodeInfo.activeEntry.entryID
    local entryIDs = nodeInfo.entryIDs
    local tieredType = Enum and Enum.TraitNodeType and Enum.TraitNodeType.Tiered

    if type(entryIDs) == "table" and #entryIDs > 1 then
        if tieredType and nodeInfo.type == tieredType then
            -- 多阶节点（如 12.0 顶峰天赋）：按阶顺序分配 activeRank；同 spellID 累加，不同 spellID 分别记录。
            local remaining = activeRank
            local bySpell = {}
            for i = 1, #entryIDs do
                local spellId, entryInfo = ResolveEntrySpell(configID, entryIDs[i])
                local tierMax = mathMax(1, mathFloor(tonumber(entryInfo and entryInfo.maxRanks) or 1))
                local tierRank = mathMin(remaining, tierMax)
                remaining = remaining - tierRank
                if spellId then
                    local existing = bySpell[spellId]
                    if existing then
                        existing.rank = mathMin(255, existing.rank + tierRank)
                    else
                        local entry = { spellId = spellId, rank = tierRank }
                        bySpell[spellId] = entry
                        items[#items + 1] = entry
                    end
                end
            end
        else
            -- 二选一/多选节点（Selection）：展开每个候选天赋，选中项记 activeRank，未选项记 0。
            for i = 1, #entryIDs do
                local entryID = entryIDs[i]
                local spellId = ResolveEntrySpell(configID, entryID)
                if spellId then
                    local rank = (activeEntryID == entryID) and activeRank or 0
                    items[#items + 1] = { spellId = spellId, rank = rank }
                end
            end
        end
    else
        local entryID = activeEntryID or (type(entryIDs) == "table" and entryIDs[1])
        local spellId = ResolveEntrySpell(configID, entryID)
        if spellId then
            items[#items + 1] = { spellId = spellId, rank = activeRank }
        end
    end

    return items
end

local function AppendUniqueEntries(target, seen, list)
    for i = 1, #list do
        local item = list[i]
        local existing = seen[item.spellId]
        if existing then
            if item.rank > existing.rank then
                existing.rank = item.rank
            end
        else
            local entry = { spellId = item.spellId, rank = item.rank }
            seen[item.spellId] = entry
            target[#target + 1] = entry
        end
    end
end

local function CollectRetailTraitsData(configID, treeIDs)
    local spent = { 0, 0 }
    local entries = {}
    local treeID = treeIDs[1]
    if not treeID then
        return spent, entries, 0
    end

    -- 1. 读取通用天赋货币（第 1 项）与专精天赋货币（第 2 项），排除含 subTreeID 的英雄天赋货币。
    local classCurrencyID, specCurrencyID = nil, nil
    local currencySpent = { nil, nil }
    if C_Traits.GetTreeCurrencyInfo then
        local ok, currencies = pcall(C_Traits.GetTreeCurrencyInfo, configID, treeID, true)
        if ok and type(currencies) == "table" then
            local idx = 0
            for i = 1, #currencies do
                local info = currencies[i]
                if type(info) == "table" and info.subTreeID == nil then
                    idx = idx + 1
                    if idx == 1 then
                        classCurrencyID = info.traitCurrencyID
                        if type(info.spent) == "number" then
                            currencySpent[1] = ClampByte(info.spent)
                        end
                    elseif idx == 2 then
                        specCurrencyID = info.traitCurrencyID
                        if type(info.spent) == "number" then
                            currencySpent[2] = ClampByte(info.spent)
                        end
                        break
                    end
                end
            end
        end
    end

    -- 2. 收集全部当前专精可见且不属于英雄天赋子树的节点。
    local rawNodes = C_Traits.GetTreeNodes(treeID)
    if type(rawNodes) ~= "table" then
        spent[1] = currencySpent[1] or 0
        spent[2] = currencySpent[2] or 0
        return spent, entries, 0
    end
    local nodeIDs = {}
    for i = 1, #rawNodes do
        nodeIDs[i] = rawNodes[i]
    end
    table.sort(nodeIDs)

    local subTreeSelType = Enum and Enum.TraitNodeType and Enum.TraitNodeType.SubTreeSelection
    local nodes = {}
    local classMaxX, specMinX = nil, nil

    for _, nodeID in ipairs(nodeIDs) do
        local nodeInfo = C_Traits.GetNodeInfo(configID, nodeID)
        local isHeroNode = nodeInfo and (
            nodeInfo.subTreeID ~= nil
            or (subTreeSelType and nodeInfo.type == subTreeSelType)
            or (type(nodeInfo.subTreeIDs) == "table" and #nodeInfo.subTreeIDs > 0)
        )
        if nodeInfo and not isHeroNode and (nodeInfo.maxRanks or 0) > 0 and nodeInfo.isVisible ~= false then
            local treeIndex = nil
            if (classCurrencyID or specCurrencyID) and C_Traits.GetNodeCost then
                local ok, costs = pcall(C_Traits.GetNodeCost, configID, nodeID)
                if ok and type(costs) == "table" then
                    for c = 1, #costs do
                        local cost = costs[c]
                        local cid = cost and (cost.ID or cost.traitCurrencyID or cost.currencyID)
                        if cid then
                            if classCurrencyID and cid == classCurrencyID then
                                treeIndex = 1
                                break
                            elseif specCurrencyID and cid == specCurrencyID then
                                treeIndex = 2
                                break
                            end
                        end
                    end
                end
            end

            local posX = nodeInfo.posX
            if type(posX) == "number" then
                if treeIndex == 1 then
                    if classMaxX == nil or posX > classMaxX then classMaxX = posX end
                elseif treeIndex == 2 then
                    if specMinX == nil or posX < specMinX then specMinX = posX end
                end
            end

            nodes[#nodes + 1] = {
                nodeID = nodeID,
                posX = posX,
                treeIndex = treeIndex,
                purchased = ClampByte(nodeInfo.ranksPurchased),
                info = nodeInfo,
            }
        end
    end

    -- 3. 免费起始节点（GetNodeCost 为空）或无货币信息时，按左右横坐标分界归入通用/专精树。
    local splitX = FindRetailSplitX(nodes, classMaxX, specMinX)
    local byTree = { {}, {} }
    local seenByTree = { {}, {} }
    local purchasedSpent = { 0, 0 }

    for i = 1, #nodes do
        local node = nodes[i]
        local treeIndex = node.treeIndex
        if not treeIndex and type(node.posX) == "number" and splitX then
            treeIndex = (node.posX <= splitX) and 1 or 2
        end
        treeIndex = treeIndex or 1
        purchasedSpent[treeIndex] = purchasedSpent[treeIndex] + node.purchased
        local nodeEntries = ExtractRetailNodeEntries(configID, node.info)
        AppendUniqueEntries(byTree[treeIndex], seenByTree[treeIndex], nodeEntries)
    end

    spent[1] = currencySpent[1] ~= nil and currencySpent[1] or ClampByte(purchasedSpent[1])
    spent[2] = currencySpent[2] ~= nil and currencySpent[2] or ClampByte(purchasedSpent[2])

    -- 通用天赋排在前，专精天赋排在后；同 spellId 跨树出现时合并保大值，保证像素流唯一键。
    local emitted = {}
    local classCount = 0
    for i = 1, #byTree[1] do
        local item = byTree[1][i]
        local entry = { spellId = item.spellId, rank = item.rank }
        emitted[item.spellId] = entry
        entries[#entries + 1] = entry
        classCount = classCount + 1
    end
    for i = 1, #byTree[2] do
        local item = byTree[2][i]
        local existing = emitted[item.spellId]
        if existing then
            if item.rank > existing.rank then
                existing.rank = item.rank
            end
        else
            local entry = { spellId = item.spellId, rank = item.rank }
            emitted[item.spellId] = entry
            entries[#entries + 1] = entry
        end
    end

    return spent, entries, mathMin(classCount, 255)
end

function Yonaguni:CollectTraitsData()
    local defaultSpent = self.isRetail and { 0, 0 } or { 0, 0, 0 }
    if not (C_ClassTalents and C_ClassTalents.GetActiveConfigID and C_Traits and C_Traits.GetConfigInfo) then
        return defaultSpent, {}, 0
    end
    local configID = C_ClassTalents.GetActiveConfigID()
    if not configID or configID <= 0 then
        return defaultSpent, {}, 0
    end
    local configInfo = C_Traits.GetConfigInfo(configID)
    local treeIDs = configInfo and configInfo.treeIDs
    if type(treeIDs) ~= "table" or #treeIDs == 0 then
        return defaultSpent, {}, 0
    end
    if self.isRetail then
        return CollectRetailTraitsData(configID, treeIDs)
    end
    return CollectForeverTraitsData(configID, treeIDs)
end

-- traits 像素块：
-- 无限服：1 格总天赋数 + 可选 3 格树花费 + 可选 N*(2 格 spellId + 1 格花费)。
-- 正式服：1 格总天赋数 + 可选 2 格树花费（通用/专精）+ 可选 [1 格通用天赋数 + N*(2 格 spellId + 1 格加点)]。
function Yonaguni:RefreshTraits(allowRebuild)
    local traits = self.blocks and self.blocks.traits
    if not traits then return end
    local spent, entries, classCount = self:CollectTraitsData()
    local count = mathMin(#entries, 255)
    if allowRebuild ~= false and traits.hasRanks and count ~= traits.count then
        self:RebuildSpecializationState()
        return
    end
    self:CreateTexture(traits.countIndex, count / 255)
    if traits.hasSpent and traits.spentStart then
        local spentCount = traits.spentCount or (self.isRetail and 2 or 3)
        for i = 1, spentCount do
            self:CreateTexture(traits.spentStart + i - 1, mathMin(255, spent[i] or 0) / 255)
        end
    end
    if traits.classCountIndex then
        self:CreateTexture(traits.classCountIndex, mathMin(count, classCount or 0) / 255)
    end
    if traits.hasRanks and traits.ranksStart then
        for i = 1, traits.count do
            local entry = entries[i]
            local base = traits.ranksStart + (i - 1) * 3
            self:CreateNumberTexture(base, entry and entry.spellId or 0)
            self:CreateTexture(base + 2, mathMin(255, entry and entry.rank or 0) / 255)
        end
    end
end
