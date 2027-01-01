-- All reflected game access is serialized on the engine thread, including during pause.
local source = debug.getinfo(1, "S").source:gsub("^@", ""):gsub("\\", "/")
local scripts = assert(source:match("^(.*)/[^/]+$"))
local bridge = scripts .. "/../bridge/"
local P = dofile(scripts .. "/protocol.lua")
local game = dofile(scripts .. "/bindings.lua").new()
local boot = tostring(os.time()) .. "-" .. tostring({}):gsub("[^%w]", "")
local serial, identity, owner, seen = 0, nil, nil, {}
local cleanup, missed = 0, false
local status = {schema_version=1, version="1.0.0", session_id=boot .. "-0"}

local function read(name, limit)
    local f = io.open(bridge .. name, "rb")
    if not f then return end
    local value, err = f:read(limit)
    f:close()
    if not err then return value or "" end
end

local function alive(client, now)
    local t = tonumber(read(client .. ".alive", 32) or "")
    return t and t >= now - 7 and t <= now + 1
end

local publishedAt, publishedControls
local function publish()
    local now = os.time()
    local controls = P.json({session=status.session_id, ready=status.ready, message=status.message,
        enabled=status.enabled, available=status.available, last_command=status.last_command,
        last_success=status.last_success, last_message=status.last_message})
    if now == publishedAt and controls == publishedControls then return end
    local f = io.open(bridge .. "status.tmp", "wb")
    if not f then return end
    local wrote = f:write(P.json(status))
    if f:close() and wrote then
        publishedAt, publishedControls = nil, nil
        os.remove(bridge .. "status.json")
        if os.rename(bridge .. "status.tmp", bridge .. "status.json") then
            publishedAt, publishedControls = now, controls
        end
    end
end

local function refresh()
    status.ready, status.message, status.values, status.available, status.enabled = game:status()
end

local function tick()
    local raw = read("command.txt", 1025)
    if raw and not os.remove(bridge .. "command.txt") then raw = nil end
    local key = game:connect(not raw and os.time())
    local now = os.time()
    if identity ~= key then
        identity, serial, seen, owner = key, serial + 1, {}, nil
        cleanup, missed = 0, false
        status.session_id = boot .. "-" .. serial
        status.last_command, status.last_message, status.last_success = "", "", false
    end
    local missing = owner and not alive(owner, now)
    if missing and missed then
        owner, cleanup = nil, 3
    end
    missed = missing
    if cleanup > 0 then
        cleanup = game:disable() and 0 or cleanup - 1
    elseif owner and not missing then
        game:maintain()
    end
    if raw then
        local cmd = P.parse(raw, status.session_id, os.time())
        if cmd and not seen[cmd.request_id] then
            seen[cmd.request_id] = true
            status.last_command, status.last_success = cmd.request_id, false
            if cleanup > 0 and cmd.enabled ~= false and cmd.action ~= "disable_all" then
                status.last_message = "Still restoring the previous game settings. Try again shortly."
            elseif owner and owner ~= cmd.client then
                status.last_message = "Another HappyCheats client controls RAILGRADE. Close that client first."
            elseif cmd.enabled and not alive(cmd.client, now) then
                status.last_message = "HappyCheats session expired. Reconnect before enabling controls."
            else
                status.last_success, status.last_message = game:apply(cmd)
                if status.last_success and cmd.enabled then owner = cmd.client end
            end
        end
    end
    refresh()
    if not game:active() then owner, cleanup = nil, 0 end
    publish()
end

local queued = false
local function poll()
    local ok, err = pcall(tick)
    if not ok then
        owner, cleanup = nil, 3
        local restored, success = pcall(game.disable, game)
        if restored and success then cleanup = 0 end
        status.ready, status.last_success = false, false
        status.enabled, status.values, status.available = {}, {}, {}
        status.message = "RAILGRADE control failed. " .. tostring(err)
        status.last_message = status.message
        pcall(publish)
    end
    queued = false
end
LoopAsync(100, function()
    if queued then return false end
    queued = true
    ExecuteInGameThread(poll)
    return false
end)
