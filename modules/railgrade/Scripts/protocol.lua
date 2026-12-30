local P = {}
local allowed = {schema_version=true, session_id=true, request_id=true, client=true, created_utc=true,
    action=true, enabled=true, value=true}
local toggles = {rg_freeze=true, rg_rich=true, rg_speed=true, rg_pause=true}
local function token(s)
    return s and #s == 32 and s:match("^[a-f0-9]+$")
end

function P.parse(text, session, now)
    if type(text) ~= "string" or #text > 1024 or text:sub(-1) ~= "\n" then return end
    local f = {}
    for line in text:gmatch("([^\n]*)\n") do
        local key, v = line:match("^([a-z_]+)=([%w_-]+)$")
        if not allowed[key] or f[key] then return end
        f[key] = v
    end
    if f.schema_version ~= "1" or not token(f.request_id) or not token(f.client) or f.session_id ~= session then return end
    local at = f.created_utc and f.created_utc:match("^%d+$") and tonumber(f.created_utc)
    if not at or at < now - 7 or at > now + 1 then return end
    if toggles[f.action] then
        if f.value or (f.enabled ~= "1" and f.enabled ~= "0") then return end
        f.enabled = f.enabled == "1"
    elseif f.enabled then return
    elseif f.action == "rg_multiplier" then
        if f.value ~= "2" and f.value ~= "3" and f.value ~= "5" then return end
        f.value = tonumber(f.value)
    elseif f.action == "rg_money" then
        if not f.value or not f.value:match("^%d+$") or #f.value > 9 or tonumber(f.value) > 100000000 then return end
        f.value = tonumber(f.value)
    elseif (f.action ~= "rg_reset" and f.action ~= "rg_research" and f.action ~= "disable_all") or f.value then return end
    return f
end
local function quote(s)
    return '"' .. tostring(s):gsub('[%z\1-\31\\"]', function(c)
        local escape = {['"']='\\"', ['\\']='\\\\', ['\n']='\\n', ['\r']='\\r', ['\t']='\\t'}
        return escape[c] or string.format('\\u%04x', c:byte())
    end) .. '"'
end
function P.json(value)
    local t = type(value)
    if t == "string" then return quote(value) end
    if t == "boolean" then return value and "true" or "false" end
    if t == "number" then
        if value ~= value or value == math.huge or value == -math.huge then return "null" end
        return tostring(value)
    end
    if t ~= "table" then return "null" end
    local entries = {}
    for k,v in pairs(value) do entries[#entries+1] = quote(k) .. ':' .. P.json(v) end
    table.sort(entries)
    return '{' .. table.concat(entries, ',') .. '}'
end
return P
