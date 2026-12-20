local addon, ns = ...

local state = Yonaguni.state
local bossTokens = Yonaguni.unitTokens.boss
local BOSS_UNIT_COUNT = 5
local BOSS_UNIT_SET = {
    boss1 = true,
    boss2 = true,
    boss3 = true,
    boss4 = true,
    boss5 = true,
}

function Yonaguni:IsBossUnit(unit)
    return BOSS_UNIT_SET[unit] == true
end

function Yonaguni:RefreshBossUnitStates()
    for index = 1, BOSS_UNIT_COUNT do
        local unit = bossTokens[index]
        self:RefreshUnitState(unit)
        self:RefreshUnitRangeState(unit)
    end
end

function Yonaguni:RefreshBossReactionAndRangeStates()
    for index = 1, BOSS_UNIT_COUNT do
        local unit = bossTokens[index]
        self:RefreshUnitIdentityState(unit)
        self:RefreshUnitRangeState(unit)
    end
end

function Yonaguni:RefreshBossAuraContainers()
    for index = 1, BOSS_UNIT_COUNT do
        self:UpdateUnitAuraContainer(bossTokens[index])
    end
end

function Yonaguni:RefreshBossCastStateBlocks()
    for index = 1, BOSS_UNIT_COUNT do
        self:RefreshUnitCastStateBlocks(bossTokens[index])
    end
end

function Yonaguni:SetEncounterState(encounterID, difficultyID)
    state.encounterID = encounterID or 0
    self:UpdateStateBlock("区域", "首领战")

    state.encounterDifficultyID = difficultyID
    self:UpdateStateBlock("区域", "首领战难度")
end
