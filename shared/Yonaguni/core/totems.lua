local addon, ns = ...

local GetTime = GetTime
local GetTotemInfo = GetTotemInfo
local GetTotemDuration = GetTotemDuration
local EvaluateColorFromBoolean = C_CurveUtil and C_CurveUtil.EvaluateColorFromBoolean
local isSec = issecretvalue
local pcall = pcall
local type = type
local pairs = pairs
local mathCeil = math.ceil
local mathMin = math.min

local ColorValue0 = CreateColor(0, 0, 0, 1)
local ColorValue1 = CreateColor(0, 0, 1 / 255, 1)

local function WriteTotemRgbNumber(self, index, value)
    if isSec and isSec(value) then
        self:RefreshRgbNumberPixel(index, value)
        return
    end
    self:ClearRgbSpellPixel(index)
    self:CreateNumberTexture(index, type(value) == "number" and value or 0)
end

local function RefreshTotemSlot(self, slot, entry)
    if type(GetTotemInfo) ~= "function" then return end
    local haveTotem, _, startTime, duration, _, _, spellID = GetTotemInfo(slot)

    if entry.haveTotem then
        if isSec and isSec(haveTotem) and EvaluateColorFromBoolean then
            local color = EvaluateColorFromBoolean(haveTotem, ColorValue1, ColorValue0)
            local _, _, b = color:GetRGB()
            self:CreateTexture(entry.haveTotem, b)
        else
            self:CreateTexture(entry.haveTotem, haveTotem and (1 / 255) or 0)
        end
    end

    if entry.spellID then
        WriteTotemRgbNumber(self, entry.spellID, spellID or 0)
    end

    if entry.duration then
        local b = 0
        if type(GetTotemDuration) == "function" then
            local ok, durObj = pcall(GetTotemDuration, slot)
            if ok and durObj and durObj.EvaluateRemainingDuration then
                local ok2, color = pcall(durObj.EvaluateRemainingDuration, durObj, self.curve255)
                if ok2 and color then
                    local _, _, blue = color:GetRGB()
                    b = blue
                end
            end
        elseif not (isSec and (isSec(haveTotem) or isSec(startTime) or isSec(duration))) then
            if haveTotem and type(startTime) == "number" and type(duration) == "number" and duration > 0 then
                local rem = duration - (GetTime() - startTime)
                if rem > 0 then
                    b = mathMin(255, mathCeil(rem)) / 255
                end
            end
        end
        self:CreateTexture(entry.duration, b)
    end
end

function Yonaguni:RefreshTotems(slotFilter)
    local totems = self.blocks and self.blocks.totems
    if not totems then return end
    if slotFilter then
        local entry = totems[slotFilter]
        if entry then
            RefreshTotemSlot(self, slotFilter, entry)
        end
        return
    end
    for slot, entry in pairs(totems) do
        RefreshTotemSlot(self, slot, entry)
    end
end
