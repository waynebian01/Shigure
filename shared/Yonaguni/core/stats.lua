local addon, ns = ...

local UnitStat = UnitStat
local UnitAttackPower = UnitAttackPower
local UnitDefenseSkill = UnitDefenseSkill
local UnitDefense = UnitDefense
local UnitArmor = UnitArmor
local UnitDamage = UnitDamage
local UnitAttackSpeed = UnitAttackSpeed
local GetCritChance = GetCritChance
local GetSpellCritChance = GetSpellCritChance
local GetRangedCritChance = GetRangedCritChance
local GetMasteryEffect = GetMasteryEffect
local GetHaste = GetHaste
local GetMeleeHaste = GetMeleeHaste
local GetRangedHaste = GetRangedHaste
local GetCombatRating = GetCombatRating
local GetCombatRatingBonus = GetCombatRatingBonus
local GetVersatilityBonus = GetVersatilityBonus
local GetSpellBonusDamage = GetSpellBonusDamage
local GetSpellBonusHealing = GetSpellBonusHealing
local GetDodgeChance = GetDodgeChance
local CR_DEFENSE_SKILL = CR_DEFENSE_SKILL or 2
local CR_HASTE_SPELL = CR_HASTE_SPELL or 20
local CR_VERSATILITY_DAMAGE_DONE = CR_VERSATILITY_DAMAGE_DONE or 29
local isSec = issecretvalue
local pcall = pcall
local type = type
local pairs = pairs
local select = select
local mathFloor = math.floor
local mathMax = math.max

local function SafeNumber(value)
    if isSec and isSec(value) then return nil end
    if type(value) ~= "number" or value ~= value then return nil end
    return value
end

local function WriteStatInt(self, index, value)
    if isSec and isSec(value) then
        self:RefreshRgbNumberPixel(index, value)
        return
    end
    local n = SafeNumber(value) or 0
    self:ClearRgbSpellPixel(index)
    self:CreateNumberTexture(index, mathFloor(mathMax(0, n) + 0.5))
end

local function WriteStatCentiseconds(self, index, value)
    local n = SafeNumber(value) or 0
    self:ClearRgbSpellPixel(index)
    self:CreateNumberTexture(index, mathFloor(mathMax(0, n) * 100 + 0.5))
end

local function ReadPrimaryStat(statIndex)
    if type(UnitStat) ~= "function" then return 0 end
    local ok, _, effective = pcall(UnitStat, "player", statIndex)
    return ok and effective or 0
end

local function ReadMaxCritChance()
    local best = 0
    if type(GetCritChance) == "function" then
        local ok, v = pcall(GetCritChance)
        local n = ok and SafeNumber(v)
        if n and n > best then best = n end
    end
    if type(GetRangedCritChance) == "function" then
        local ok, v = pcall(GetRangedCritChance)
        local n = ok and SafeNumber(v)
        if n and n > best then best = n end
    end
    if type(GetSpellCritChance) == "function" then
        for school = 2, 7 do
            local ok, v = pcall(GetSpellCritChance, school)
            local n = ok and SafeNumber(v)
            if n and n > best then best = n end
        end
    end
    return best
end

local function ReadHaste()
    local best = 0
    if type(GetHaste) == "function" then
        local ok, v = pcall(GetHaste)
        local n = ok and SafeNumber(v)
        if n and n > best then best = n end
    end
    if type(GetMeleeHaste) == "function" then
        local ok, v = pcall(GetMeleeHaste)
        local n = ok and SafeNumber(v)
        if n and n > best then best = n end
    end
    if type(GetRangedHaste) == "function" then
        local ok, v = pcall(GetRangedHaste)
        local n = ok and SafeNumber(v)
        if n and n > best then best = n end
    end
    if type(GetCombatRatingBonus) == "function" then
        local ok, v = pcall(GetCombatRatingBonus, CR_HASTE_SPELL)
        local n = ok and SafeNumber(v)
        if n and n > best then best = n end
    end
    return best
end

local function ReadVersatility()
    local total = 0
    if type(GetCombatRatingBonus) == "function" then
        local ok, v = pcall(GetCombatRatingBonus, CR_VERSATILITY_DAMAGE_DONE)
        local n = ok and SafeNumber(v)
        if n then total = total + n end
    end
    if type(GetVersatilityBonus) == "function" then
        local ok, v = pcall(GetVersatilityBonus, CR_VERSATILITY_DAMAGE_DONE)
        local n = ok and SafeNumber(v)
        if n then total = total + n end
    end
    return total
end

local function ReadAttackPower()
    if type(UnitAttackPower) ~= "function" then return 0 end
    local ok, base, pos, neg = pcall(UnitAttackPower, "player")
    if not ok then return 0 end
    local b, p, n = SafeNumber(base), SafeNumber(pos), SafeNumber(neg)
    if b and p and n then return b + p + n end
    return 0
end

local function ReadSpellDamage()
    if type(GetSpellBonusDamage) ~= "function" then return 0 end
    local best = 0
    for school = 2, 7 do
        local ok, v = pcall(GetSpellBonusDamage, school)
        local n = ok and SafeNumber(v)
        if n and n > best then best = n end
    end
    return best
end

local function ReadDefense()
    local fn = UnitDefenseSkill or UnitDefense
    if type(fn) == "function" then
        local ok, base, mod = pcall(fn, "player")
        if ok then
            local b = SafeNumber(base)
            if b then return b + (SafeNumber(mod) or 0) end
        end
    end
    if type(GetCombatRating) == "function" then
        local ok, v = pcall(GetCombatRating, CR_DEFENSE_SKILL)
        local n = ok and SafeNumber(v)
        if n then return n end
    end
    return 0
end

function Yonaguni:RefreshPlayerStats()
    local stats = self.blocks and self.blocks.stats
    if not stats then return end

    if stats.stamina then WriteStatInt(self, stats.stamina, ReadPrimaryStat(3)) end
    if stats.strength then WriteStatInt(self, stats.strength, ReadPrimaryStat(1)) end
    if stats.agility then WriteStatInt(self, stats.agility, ReadPrimaryStat(2)) end
    if stats.intellect then WriteStatInt(self, stats.intellect, ReadPrimaryStat(4)) end
    if stats.spirit then WriteStatInt(self, stats.spirit, ReadPrimaryStat(5)) end

    if stats.attackPower then WriteStatInt(self, stats.attackPower, ReadAttackPower()) end
    if stats.spellDamage then WriteStatInt(self, stats.spellDamage, ReadSpellDamage()) end
    if stats.spellHealing then
        local v = 0
        if type(GetSpellBonusHealing) == "function" then
            local ok, raw = pcall(GetSpellBonusHealing)
            if ok then v = raw end
        end
        WriteStatInt(self, stats.spellHealing, v)
    end

    if stats.crit then WriteStatCentiseconds(self, stats.crit, ReadMaxCritChance()) end
    if stats.mastery then
        local v = 0
        if type(GetMasteryEffect) == "function" then
            local ok, raw = pcall(GetMasteryEffect)
            if ok then v = raw end
        end
        WriteStatCentiseconds(self, stats.mastery, v)
    end
    if stats.haste then WriteStatCentiseconds(self, stats.haste, ReadHaste()) end
    if stats.versatility then WriteStatCentiseconds(self, stats.versatility, ReadVersatility()) end

    if stats.defense then WriteStatInt(self, stats.defense, ReadDefense()) end
    if stats.dodge then
        local v = 0
        if type(GetDodgeChance) == "function" then
            local ok, raw = pcall(GetDodgeChance)
            if ok then v = raw end
        end
        WriteStatCentiseconds(self, stats.dodge, v)
    end
    if stats.armor then
        local v = 0
        if type(UnitArmor) == "function" then
            local ok, _, effective = pcall(UnitArmor, "player")
            if ok then v = effective end
        end
        WriteStatInt(self, stats.armor, v)
    end

    if stats.weaponDamageMin or stats.weaponDamageMax then
        local lowDmg, hiDmg = 0, 0
        if type(UnitDamage) == "function" then
            local ok, lo, hi = pcall(UnitDamage, "player")
            if ok then lowDmg, hiDmg = lo, hi end
        end
        if stats.weaponDamageMin then WriteStatInt(self, stats.weaponDamageMin, lowDmg) end
        if stats.weaponDamageMax then WriteStatInt(self, stats.weaponDamageMax, hiDmg) end
    end

    if stats.attackSpeed then
        local mainSpeed = 0
        if type(UnitAttackSpeed) == "function" then
            local ok, speed = pcall(UnitAttackSpeed, "player")
            if ok then mainSpeed = speed end
        end
        WriteStatCentiseconds(self, stats.attackSpeed, mainSpeed)
    end
end
