-- Exercise the shipped loop and wire format without opening a real game mailbox.
local scripts = "modules/railgrade/Scripts/"
local client, other = ("a"):rep(32), ("b"):rep(32)
local files, now, world = {}, 1800000000, "mission-A"
local poll, job, inGame, dropStatus
local publications, commandRead = 0, false
local game = {calls=0, money=0, resets=0, cleanups=0, frozen=false}

function game:connect(pollTime)
    assert(inGame)
    assert(not files["command.txt"], "Commands are consumed before any game work")
    assert(commandRead and not pollTime or not commandRead and pollTime == now)
    commandRead = false
    if self.world ~= world then self.world, self.frozen = world, false end
    return self.world
end
function game:active() assert(inGame); return self.frozen end
function game:maintain() assert(inGame and not self.blockRestore) end
function game:disable()
    assert(inGame)
    if self.blockRestore then
        self.attempts = (self.attempts or 0) + 1
        return false, "Temporarily busy"
    end
    self.cleanups, self.frozen = self.cleanups + 1, false
    return true
end
function game:status()
    assert(inGame)
    return true, "Ready", {money=self.money}, {rg_freeze=true,rg_money=true}, {rg_freeze=self.frozen}
end
function game:apply(cmd)
    assert(inGame)
    self.calls = self.calls + 1
    if self.fail then error("Native operation failed") end
    if cmd.action == "rg_money" then self.money = assert(tonumber(cmd.value))
    elseif cmd.action == "rg_freeze" then self.frozen = cmd.enabled
    elseif cmd.action == "rg_reset" then self.resets = self.resets + 1
    elseif cmd.action == "rg_research" then return false, "Select a topic"
    elseif cmd.action == "disable_all" then self:disable()
    else error("Unexpected action " .. cmd.action) end
    return true, "Applied"
end

local function name(path)
    local prefix = scripts .. "../bridge/"
    assert(path:sub(1, #prefix) == prefix)
    local file = path:sub(#prefix + 1)
    assert(file == "command.txt" or file == "status.tmp" or file == "status.json"
        or file == client .. ".alive" or file == other .. ".alive", path)
    return file
end
local env = setmetatable({io={}, os={time=function() return now end}}, {__index=_G})
function env.io.open(path, mode)
    local key = name(path)
    if mode == "rb" then
        local data = files[key]
        if not data then return nil end
        if key == "command.txt" then commandRead = true end
        return {
            read=function(_, n) if #data > 0 then return data:sub(1,n) end end,
            close=function() return true end
        }
    end
    assert(mode == "wb" and key == "status.tmp")
    return {
        write=function(self, text) files[key] = text; return self end,
        close=function() return true end
    }
end
function env.os.remove(path)
    local key = name(path)
    if not files[key] then return nil end
    files[key] = nil
    return true
end
function env.os.rename(from, to)
    assert(name(from) == "status.tmp" and name(to) == "status.json")
    if dropStatus then return nil, "Publication interrupted" end
    publications = publications + 1
    files["status.json"], files["status.tmp"] = assert(files["status.tmp"]), nil
    return true
end
function env.dofile(path)
    if path == scripts .. "protocol.lua" then return assert(loadfile(path, "t", env))() end
    assert(path == scripts .. "bindings.lua")
    return {new=function() return game end}
end
function env.LoopAsync(interval, fn) assert(not poll and interval == 100); poll = fn end
function env.ExecuteInGameThread(fn) assert(not job, "Queued overlapping ticks"); job = fn end
assert(loadfile(scripts .. "main.lua", "t", env))()
assert(poll and not job and not next(files) and game.calls == 0)

local function tick()
    assert(poll() == false and poll() == false and job)
    inGame = true
    job()
    job, inGame = nil, false
    assert(not files["command.txt"], "Command blocked the next request")
    if not dropStatus then assert(files["status.json"] and not files["status.tmp"]) end
end
local function has(text)
    assert(files["status.json"]:find(text, 1, true), text .. " missing from " .. files["status.json"])
end
local function session() return assert(files["status.json"]:match('"session_id":"([%w_-]+)"')) end
local function token(n) return string.format("%032x", n) end
local function send(id, body, who, created)
    files["command.txt"] = table.concat({"schema_version=1", "session_id=" .. session(), "request_id=" .. token(id),
        "client=" .. (who or client), "created_utc=" .. (created or now), "action=" .. body, ""}, "\n")
    tick()
end
local function ack(id, success)
    has('"last_command":"' .. token(id) .. '"')
    has('"last_success":' .. tostring(success))
end

tick()
has('"version":"1.0.0"')
has('"schema_version":1')
has('"ready":true')
has('"enabled":{"rg_freeze":false}')
local first = session()
assert(#first >= 8 and #first <= 96)
for i = 1, 9 do tick() end
assert(publications == 1, "Stable mission rewrote status before its heartbeat")
now = now + 1
tick()
assert(publications == 2, "Missing mission heartbeat")
files["command.txt"] = ""
tick()
send(1, "rg_money\nvalue=19\nvalue=999")
send(2, "rg_reset", client, now - 8)
send(3, "rg_reset", client, now + 2)
send(4, ("x"):rep(1100))
assert(game.calls == 0)

-- Losing the status publication must not repeat a successful one-shot.
dropStatus = true
send(5, "rg_money\nvalue=314")
dropStatus = false
tick()
ack(5, true)
has('"money":314')
send(6, "rg_reset")
ack(6, true)
send(5, "rg_money\nvalue=111")
send(6, "rg_reset")
assert(game.calls == 2 and game.money == 314 and game.resets == 1)
send(7, "rg_research")
ack(7, false)
has('"last_message":"Select a topic"')
send(7, "rg_research")
assert(game.calls == 3)

send(8, "rg_freeze\nenabled=1")
ack(8, false)
assert(not game.frozen and game.calls == 3)
files[client .. ".alive"], files[other .. ".alive"] = tostring(now), tostring(now)
send(9, "rg_freeze\nenabled=1")
ack(9, true)
has('"enabled":{"rg_freeze":true}')
send(10, "rg_reset", other)
ack(10, false)
has("Another HappyCheats client")
assert(game.resets == 1 and game.frozen)

files[client .. ".alive"] = nil
tick()
assert(game.frozen and game.cleanups == 0)
files[client .. ".alive"] = tostring(now)
tick()
assert(game.frozen)
files[client .. ".alive"] = nil
tick()
tick()
assert(game.cleanups == 1 and not game.frozen)
send(11, "rg_freeze\nenabled=1", other)
ack(11, true)
now = now + 8
tick()
tick()
assert(game.cleanups == 2 and not game.frozen)

-- A queued command belongs to the old mission, even while its timestamp is fresh.
world = "mission-B"
send(12, "rg_reset")
assert(session() ~= first and game.resets == 1)
has('"last_command":""')
files[client .. ".alive"] = tostring(now)
send(13, "rg_freeze\nenabled=1")
ack(13, true)
send(14, "disable_all")
ack(14, true)
assert(not game.frozen and game.cleanups == 3)

-- A binding exception must be acknowledged once, clean up, and allow the next tick.
send(15, "rg_freeze\nenabled=1")
game.fail = true
send(16, "rg_reset")
ack(16, false)
has("Native operation failed")
has('"ready":false')
assert(not game.frozen and game.cleanups == 4)
game.fail = false
send(16, "rg_reset")
has('"ready":true')
assert(game.resets == 1)

-- A failed restoration cannot leave an unowned effect running indefinitely.
files[client .. ".alive"] = tostring(now)
send(17, "rg_freeze\nenabled=1")
ack(17, true)
game.blockRestore = true
now = now + 8
for i = 1, 6 do tick() end
assert(game.attempts == 3)
game.blockRestore = nil
send(18, "disable_all")
ack(18, true)
assert(not game.frozen)
