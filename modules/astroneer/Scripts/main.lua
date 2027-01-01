-- HappyCheats Astroneer 0.3.1. All Unreal access occurs on the game thread.
local source = debug.getinfo(1, "S").source:gsub("^@", ""):gsub("\\", "/")
local scripts = assert(source:match("^(.*)/[^/]+$"), "Cannot locate trainer scripts")
local bridge = scripts .. "/../bridge/"
local P = dofile(scripts .. "/protocol.lua")
local Bindings = dofile(scripts .. "/bindings.lua")
local trainer = Bindings.new()
local serial = 0
local boot = tostring(os.time()) .. "-" .. tostring({}):gsub("[^%w]", "")
local session, identity = boot .. "-0", nil
local last_command, last_success, last_message = "", false, ""
local seen = {}
local status = {schema_version=1, version="0.3.1", session_id=session, ready=false,
    message="Connected · load a world hosted on this PC to use Astroneer controls.", enabled={}, values={}, available={}}

local published_at, published_controls
local function publish()
    status.session_id = session
    status.enabled = trainer:enabled()
    status.last_command, status.last_success, status.last_message = last_command, last_success, last_message
    local now = os.time()
    local controls = P.json({session=session, ready=status.ready, message=status.message,
        enabled=status.enabled, available=status.available, last_command=last_command,
        last_success=last_success, last_message=last_message,
        speed=status.values.run_speed_multiplier, pending=status.values.restoration_pending})
    if now == published_at and controls == published_controls then return end
    -- Windows rename cannot replace an existing file; readers tolerate the brief replacement gap.
    local f = io.open(bridge .. "status.tmp", "wb")
    if not f then return end
    local wrote = f:write(P.json(status))
    if not f:close() or not wrote then return end
    published_at, published_controls = nil, nil
    os.remove(bridge .. "status.json")
    if os.rename(bridge .. "status.tmp", bridge .. "status.json") then
        published_at, published_controls = now, controls
    end
end
local function refresh(allow_cached)
    status.ready, status.message, status.values, status.available = trainer:refresh(allow_cached)
    local current = trainer:session_key()
    if identity ~= current then
        identity = current; serial = serial + 1; session = boot .. "-" .. serial
        seen = {}; last_command, last_success, last_message = "", false, ""
        trainer:disable_all()
    end
end
local function tick(hotkey)
    local f = io.open(bridge .. "command.txt", "rb")
    local raw
    if f then
        raw = f:read(2049); f:close()
        -- Consume before applying. Retried/duplicate requests cannot repeat a one-shot.
        if not os.remove(bridge .. "command.txt") then raw = nil end
    end
    refresh(not raw and not hotkey)
    if raw then
        local command, reason = P.parse(raw, session, os.time())
        if command and not seen[command.request_id] then
            seen[command.request_id] = true
            last_command = command.request_id
            if not status.ready and command.action ~= "disable_all" then
                last_success, last_message = false, status.message
            else
                last_success, last_message = trainer:apply(command.action, command.enabled, command.multiplier, true)
                -- A rejected action may still turn a flag off or retain a
                -- pending restoration. Publish its observed state with the
                -- original acknowledgement result, without replaying it.
                refresh(true)
            end
        elseif reason then
            print("[HappyCheats] Ignored command: " .. reason .. "\n")
        end
    end
    publish()
end
local pending = false
local function poll()
    local ok, err = pcall(tick)
    if not ok then
        pcall(trainer.disable_all, trainer)
        status.ready = false; status.message = "Astroneer trainer paused: " .. tostring(err)
        pcall(publish)
        print("[HappyCheats] " .. status.message .. "\n")
    end
    pending = false
end
LoopAsync(250, function()
    if pending then return false end
    pending = true
    ExecuteInGameThread(poll)
    return false
end)
-- UE4SS delivers these only when the game has focus. The launcher handles its
-- own focused shortcuts, so one press cannot toggle twice across both windows.
for _, shortcut in ipairs({ {Key.F1, "resource_collection_10x"}, {Key.F2, "unlimited_oxygen"},
    {Key.F3, "unlimited_power"}, {Key.F4, "add_bytes"}, {Key.F5, "invulnerability"},
    {Key.F6, "player_run_speed"}, {Key.F10, "disable_all"} }) do
    local action = shortcut[2]
    RegisterKeyBind(shortcut[1], function()
        ExecuteInGameThread(function()
            local ok, err = pcall(function()
                tick(true) -- Refresh lifecycle/session before accepting a key.
                if not status.ready and action ~= "disable_all" then return end
                local flags = trainer:enabled()
                local success, message = trainer:apply(action, flags[action] == false, nil, true)
                refresh(true)
                status.message = message
                publish()
                if not success then print("[HappyCheats] " .. tostring(message) .. "\n") end
            end)
            if not ok then print("[HappyCheats] Shortcut failed: " .. tostring(err) .. "\n") end
        end)
    end)
end
print("[HappyCheats] Astroneer 0.3.1 loaded; all cheats start off.\n")
