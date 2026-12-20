if not Yonaguni.isForever then return end
local addon, ns = ...

local isSec = issecretvalue
local GetTime = GetTime
local type = type
local wipe = wipe
local mathMax = math.max
local mathMin = math.min

local state = Yonaguni.state
local swingDeadlines = {}
local eagleDeadlines = { 0, 0 }
local behindTargetTimer = nil

function Yonaguni:GetEaglePixels()
    local now = GetTime()
    local first = mathMax(0, eagleDeadlines[1] - now)
    local second = mathMax(0, eagleDeadlines[2] - now)
    local count = (first > 0 and 1 or 0) + (second > 0 and 1 or 0)
    return count / 255, mathMax(first, second) / 25.5
end

function Yonaguni:RefreshEaglePixels()
    local needs = self.pixelUpdateNeeds
    local fields = self.blocks and self.blocks.state
    local countIndex = (needs and needs.eagleCountIndex) or (fields and fields["雄鹰数量"])
    local timeIndex = (needs and needs.eagleTimeIndex) or (fields and fields["雄鹰时间"])
    if not countIndex and not timeIndex then return end
    local count, remaining = self:GetEaglePixels()
    if countIndex then self:CreateTexture(countIndex, count) end
    if timeIndex then self:CreateTexture(timeIndex, remaining) end
end

function Yonaguni:RecordEagleCast(spellID)
    if spellID ~= 1293241 then return end
    local index = eagleDeadlines[1] <= eagleDeadlines[2] and 1 or 2
    eagleDeadlines[index] = GetTime() + 18
    self:RefreshEaglePixels()
end

function Yonaguni:GetSwingRemainingPixel(swingType)
    local deadline = swingDeadlines[swingType]
    if not deadline then return 0 end
    return mathMin(25.5, mathMax(0, deadline - GetTime())) / 25.5
end

function Yonaguni:ResetSwingTimers()
    wipe(swingDeadlines)
end

function Yonaguni:PLAYER_SWING(_, duration, swingType)
    if isSec(duration) or isSec(swingType) then return end
    if type(duration) ~= "number" or duration ~= duration or duration <= 0 or duration == math.huge then return end
    if swingType ~= 0 and swingType ~= 1 and swingType ~= 2 then return end
    swingDeadlines[swingType] = GetTime() + duration
end

function Yonaguni:PLAYER_LEAVE_COMBAT()
    swingDeadlines[0], swingDeadlines[1] = nil, nil
end

function Yonaguni:STOP_AUTOREPEAT_SPELL()
    swingDeadlines[2] = nil
end

function Yonaguni:MarkNotBehindTarget()
    state.behindTarget = false
    if behindTargetTimer then
        behindTargetTimer:Cancel()
        behindTargetTimer = nil
    end
    behindTargetTimer = C_Timer.NewTimer(1, function()
        state.behindTarget = true
        behindTargetTimer = nil
        Yonaguni:UpdateStateBlock("特殊", "在背后")
    end)
    self:UpdateStateBlock("特殊", "在背后")
end
