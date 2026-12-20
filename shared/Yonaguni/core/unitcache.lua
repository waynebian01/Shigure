local addon, ns = ...

local pcall = pcall
local error = error
local wipe = wipe
local pairs = pairs
local ipairs = ipairs
local UnitCastingInfo = UnitCastingInfo
local UnitChannelInfo = UnitChannelInfo

-- 只用公开单位 token / 字段名作键；业务值原样保存，不参与缓存命中判断。
local units = {}
local tokens = { party = {}, raid = {}, boss = {}, nameplate = {} }
local unpackValues = unpack or table.unpack

local function AddUnit(token)
    units[token] = { values = {}, sampled = {}, depth = 0, castingInfo = {}, channelInfo = {} }
    return token
end

for _, token in ipairs({ "player", "target", "focus", "mouseover", "pet" }) do AddUnit(token) end
for i = 1, 4 do tokens.party[i] = AddUnit("party" .. i) end
for i = 1, 5 do tokens.boss[i] = AddUnit("boss" .. i) end
for i = 1, 40 do
    tokens.raid[i] = AddUnit("raid" .. i)
    tokens.nameplate[i] = AddUnit("nameplate" .. i)
end
Yonaguni.unitCache = units
Yonaguni.unitTokens = tokens

function Yonaguni:InvalidateUnitCache(token)
    local entry = units[token]
    if not entry then return end
    wipe(entry.values)
    wipe(entry.sampled)
    wipe(entry.castingInfo)
    wipe(entry.channelInfo)
end

function Yonaguni:ResetUnitCache()
    for token in pairs(units) do self:InvalidateUnitCache(token) end
end

-- 一次采集/绘制内复用；非批次读取总是取新值，nil 也以独立普通标记缓存。
function Yonaguni:ReadUnitValue(token, field, getter, ...)
    local entry = units[token]
    if not entry then return getter(...) end
    if entry.depth > 0 and entry.sampled[field] then return entry.values[field] end
    local value = getter(...)
    entry.values[field] = value
    entry.sampled[field] = entry.depth > 0
    return value
end

function Yonaguni:ReadUnitCastInfo(token, channel)
    local entry = units[token]
    if not entry then
        if channel then return UnitChannelInfo(token) end
        return UnitCastingInfo(token)
    end
    local field = channel and "channelInfo" or "castingInfo"
    local info = entry[field]
    if entry.depth == 0 or not entry.sampled[field] then
        if channel then
            info[1], info[2], info[3], info[4], info[5], info[6], info[7], info[8],
                info[9], info[10], info[11] = UnitChannelInfo(token)
        else
            info[1], info[2], info[3], info[4], info[5], info[6], info[7], info[8],
                info[9] = UnitCastingInfo(token)
        end
        entry.sampled[field] = entry.depth > 0
    end
    return unpackValues(info, 1, channel and 11 or 9)
end

-- 嵌套调用共享本批次；失败也恢复作用域，不能把半次采样带到下一帧。
function Yonaguni:WithUnitSample(token, callback, ...)
    local entry = units[token]
    if not entry then return callback(self, ...) end
    local depth = entry.depth
    if depth == 0 then wipe(entry.sampled) end
    entry.depth = depth + 1
    local success, result = pcall(callback, self, ...)
    entry.depth = depth
    if not success then error(result, 0) end
    return result
end
