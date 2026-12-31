local addon, ns = ...

local GetSpellCooldown = C_Spell.GetSpellCooldown
local GetSpellChargeDuration = C_Spell.GetSpellChargeDuration
local GetSpellCooldownDuration = C_Spell.GetSpellCooldownDuration
local IsCurrentSpell = C_Spell.IsCurrentSpell
local IsSpellUsable = C_Spell and C_Spell.IsSpellUsable or IsUsableSpell
local EvaluateColorFromBoolean = C_CurveUtil.EvaluateColorFromBoolean
local IsSpellKnown = C_SpellBook.IsSpellKnown
local IsSpellInSpellBook = C_SpellBook.IsSpellInSpellBook
local isSec = issecretvalue
local pcall = pcall
local type = type
local pairs = pairs
local ipairs = ipairs

local state = Yonaguni.state

local spells = {}
local insertSpellTimer, insertSpellIndex = nil, nil

local ColorValue255 = CreateColor(0, 0, 1, 1)

local overrideSpells = {
    [432459] = 1289728, -- 神圣壁垒
    [432472] = 1289728, -- 圣洁武器
    [444995] = 455630,  -- 涌动图腾
    [1242173] = 228260, -- 虚空齐射
    [1241413] = 31884,  -- 愤怒之锤
    [24275] = 31884,    -- 愤怒之锤
    [1241288] = 31884,  -- 愤怒之锤
    [1277026] = 31884,  -- 愤怒之锤
    [1279408] = 31884,  -- 愤怒之锤
}

function Yonaguni:IsSpellKnown(spellID)
    local isKnown = IsSpellKnown(spellID)
    if isKnown then
        return isKnown
    end
    if self.isRetail then
        local overrideSpellID = overrideSpells[spellID]
        if overrideSpellID then
            isKnown = IsSpellKnown(overrideSpellID)
        end
    end
    return isKnown
end

-- 技能名称仅用于查询；像素和配置身份仍使用原始 spellId。
function Yonaguni:ResolveCooldownSpell(spellID, info)
    if info.useSpellName and type(info.name) == "string" and info.name:match("%S") then
        local spellInfo = C_Spell.GetSpellInfo(info.name)
        return info.name, spellInfo and spellInfo.spellID
    end
    return spellID, spellID
end

function Yonaguni:ClearInsertSpell()
    if insertSpellTimer then
        insertSpellTimer:Cancel()
        insertSpellTimer = nil
    end
    insertSpellIndex = nil
    state.insertSpell = 0
    self:UpdateStateBlock("状态", "插入法术")
end

--- index: spellsList 中的宏序号；spellName/spellId 仅用于提示
function Yonaguni:SetInsertSpell(index, spellName, spellId)
    if insertSpellTimer then
        insertSpellTimer:Cancel()
        insertSpellTimer = nil
    end
    insertSpellIndex = index
    state.insertSpell = index / 255
    self:UpdateStateBlock("状态", "插入法术")
    local msg = "|cff00ff00[Yonaguni]|r 插入法术: |cff00ff00" .. (spellName or "?") .. "|r"
        .. "（spellId: " .. (spellId or "?") .. "，序号: " .. index .. "）"
    print(msg)
    insertSpellTimer = C_Timer.NewTimer(1.5, function()
        insertSpellTimer = nil
        insertSpellIndex = nil
        state.insertSpell = 0
        Yonaguni:UpdateStateBlock("状态", "插入法术")
    end)
end

function Yonaguni:UpdateInsertSpellBySuccess(spellID)
    if not insertSpellIndex then return end
    local info = self.spellsList and self.spellsList[spellID]
    if not info or info.index ~= insertSpellIndex then return end
    self:ClearInsertSpell()
end

local function UpdateCooldownSpellKnown()
    spells = {}
    if not Yonaguni.blocks or not Yonaguni.blocks.spells then return end
    C_Timer.After(1, function()
        local blocks = Yonaguni.blocks
        if not blocks or not blocks.spells then return end
        for spellID, info in pairs(blocks.spells) do
            local _, knownSpellID = Yonaguni:ResolveCooldownSpell(spellID, info)
            local isKnown = knownSpellID and Yonaguni:IsSpellKnown(knownSpellID)
            if info.inSpellBook then
                isKnown = knownSpellID and IsSpellInSpellBook(knownSpellID)
            end
            if isKnown or info.forcedKnown then
                spells[spellID] = info
            else
                if info.index then
                    Yonaguni:CreateTexture(info.index, 1)
                end
                if info.charge then
                    Yonaguni:CreateTexture(info.charge, 1)
                end
                if info.duration then
                    Yonaguni:CreateTexture(info.duration, 1)
                end
            end
        end
    end)
end

function Yonaguni:UpdateSpellKnown()
    UpdateCooldownSpellKnown()

    self.includeDispelTypes = {
        Magic = true,
        Curse = true,
        Disease = true,
        Poison = true,
        Bleed = true,
    }
    self.includeOffensiveDispelTypes = {
        Magic = true,
        Enrage = true,
    }
end

function Yonaguni:UpdateSpellCooldown()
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

-- 直接判断配置的法术 ID，不使用会查询替换技的 IsSpellKnown 包装。
function Yonaguni:RefreshTalents()
    local talents = self.blocks and self.blocks.talents
    if not talents then return end
    for _, talent in ipairs(talents) do
        self:CreateTexture(talent.index, IsSpellKnown(talent.spellId) and 1 / 255 or 0)
    end
end

-- 返回固定目标槽位 1–5；原始技能、未知替换和无法读取的结果均清零。
function Yonaguni:RefreshOverrideSpells()
    local overrides = self.blocks and self.blocks.overrides
    if not overrides then return end
    local getOverride = C_Spell and C_Spell.GetOverrideSpell
    for originalID, info in pairs(overrides) do
        local value = 0
        if type(getOverride) == "function" then
            local ok, spellID = pcall(getOverride, originalID)
            if ok and not (isSec and isSec(spellID)) and type(spellID) == "number"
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
function Yonaguni:RefreshCurrentSpells()
    local current = self.blocks and self.blocks.current
    if not current then return end
    for _, entry in ipairs(current) do
        local color = EvaluateColorFromBoolean(IsCurrentSpell(entry.identifier), currentTrueColor, currentFalseColor)
        local _, _, blue = color:GetRGB()
        self:CreateTexture(entry.index, blue)
    end
end

-- 技能可用：秘密布尔值不参与 Lua 逻辑判断，勾选 insufficientPower 时通过嵌套 EvaluateColorFromBoolean 实现 isUsable 或 insufficientPower。
function Yonaguni:RefreshUsableSpells()
    local usable = self.blocks and self.blocks.usable
    if not usable or not IsSpellUsable then return end
    for _, entry in ipairs(usable) do
        local isUsable, insufficientPower = IsSpellUsable(entry.identifier)
        local color
        if entry.insufficientPower then
            local fallback = EvaluateColorFromBoolean(insufficientPower, currentTrueColor, currentFalseColor)
            color = EvaluateColorFromBoolean(isUsable, currentTrueColor, fallback)
        else
            color = EvaluateColorFromBoolean(isUsable, currentTrueColor, currentFalseColor)
        end
        local _, _, blue = color:GetRGB()
        self:CreateTexture(entry.index, blue)
    end
end
