local addon, ns = ...

Fuyutsui.units = {}

local units = Fuyutsui.units

local function refreshUnit(unit)
    if not UnitExists(unit) then
        Fuyutsui.units.unit = nil
    end
    units[unit] = {
        exists = true,
        connected = UnitIsConnected(unit),
        dead = UnitIsDeadOrGhost(unit),
        playerControlled = UnitPlayerControlled(unit),
        inRange = UnitInRange(unit),
    }
end
