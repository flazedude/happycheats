local Speed = dofile("modules/night-lab/Scripts/lab_speed.lua")

local function object(fields)
    fields.alive = true
    function fields:IsValid() return self.alive end
    return fields
end

local function world(address, rate)
    local value = object({ address = address, rate = rate, standalone = true })
    function value:GetAddress() return self.address end
    return value
end

local function fixture()
    local f = { current = world(100, 0.8), writes = 0 }
    local controller = object({ Pawn = object({}) })
    function controller:GetWorld() return f.current end
    local system = object({})
    function system:IsStandalone(w) return w.standalone end
    local statics = object({})
    function statics:GetGlobalTimeDilation(w)
        if f.read_error then error("time dilation unavailable") end
        return w.rate
    end
    function statics:SetGlobalTimeDilation(w, rate)
        assert(w.standalone == true, "wrote to a network world")
        assert(w.alive, "wrote to a discarded world")
        f.writes = f.writes + 1
        if f.clamp then rate = math.min(rate, f.clamp) end
        w.rate = rate
        if f.setter_error then error("setter interrupted") end
        if f.fail_next_read then f.read_error, f.fail_next_read = true, false end
    end
    f.helpers = {
        GetPlayerController = function() return controller end,
        GetKismetSystemLibrary = function() return system end,
        GetGameplayStatics = function() return statics end,
    }
    f.controller, f.system, f.statics = controller, system, statics
    return f
end

local function fail(ok, message, expected)
    assert(not ok and type(message) == "string" and message:find(expected, 1, true), tostring(message))
end

local count = 0
local function test(name, run)
    local ok, message = pcall(run)
    assert(ok, name .. " failed: " .. tostring(message))
    count = count + 1
end

test("Off is idle and each speed restores the original", function()
    for _, rate in ipairs({0.5, 1.5, 2}) do
        local f = fixture()
        local speed = assert(Speed.connect(f.helpers))
        assert(not speed:is_enabled() and speed:disable() and f.writes == 0)
        assert(speed:set(rate) and f.current.rate == rate and speed:is_enabled())
        assert(speed:disable() and f.current.rate == 0.8 and not speed:is_enabled())
        assert(speed:disable() and f.writes == 2)
    end
end)

test("repeat and change selection preserve the first baseline", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    assert(speed:set(0.5) and speed:set(0.5) and f.writes == 1)
    assert(speed:set(2) and speed:is_enabled())
    assert(speed:disable() and f.current.rate == 0.8)
end)

test("reject unsupported values before touching the world", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    for _, value in ipairs({0, -1, 3, "2", math.huge}) do
        local ok, reason = speed:set(value)
        fail(ok, reason, "Choose")
    end
    assert(f.writes == 0)
end)

test("require a pawn and a usable Unreal clock", function()
    local f = fixture()
    f.controller.Pawn.alive = false
    local speed, reason = Speed.connect(f.helpers)
    fail(speed, reason, "character")
    f.controller.Pawn.alive = true
    f.current.rate = 0
    speed, reason = Speed.connect(f.helpers)
    fail(speed, reason, "positive")
    f.current.rate = 1
    f.statics.alive = false
    speed, reason = Speed.connect(f.helpers)
    fail(speed, reason, "unavailable")
    assert(f.writes == 0)
end)

test("require affirmative standalone at connect and at every edit", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    for _, mode in ipairs({false, "unknown"}) do
        f.current.standalone = mode
        local attached, reason = Speed.connect(f.helpers)
        fail(attached, reason, "single-player")
        local ok, message = speed:set(2)
        fail(ok, message, "single-player")
    end
    assert(f.writes == 0)
end)

test("a world that went online receives no cleanup write", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    assert(speed:set(0.5))
    f.current.standalone = false
    assert(not speed:is_enabled())
    local ok, reason = speed:disable()
    fail(ok, reason, "single-player")
    assert(f.writes == 1)
    f.current.standalone = true
    assert(speed:disable() and f.current.rate == 0.8)
end)

test("preserve a speed changed by the game", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    assert(speed:set(2))
    f.current.rate = 0.75
    assert(speed:disable() and f.current.rate == 0.75 and f.writes == 1)
    assert(speed:set(1.5))
    f.current.rate = 0.6
    assert(not speed:is_enabled())
    assert(speed:set(2) and speed:disable() and f.current.rate == 0.6)
end)

test("reject stale commands and keep each world's speed separate", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    local old = f.current
    assert(speed:set(2))
    f.current = world(200, 0.9)
    assert(not speed:is_enabled())
    local ok, reason = speed:set(0.5)
    fail(ok, reason, "world changed")
    assert(speed:disable() and old.rate == 0.8 and f.current.rate == 0.9)
    local next_speed = assert(Speed.connect(f.helpers))
    assert(not next_speed:is_enabled() and f.writes == 2)
end)

test("Off works without a pawn and tolerates a destroyed world", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    assert(speed:set(2))
    f.controller.Pawn.alive = false
    assert(speed:disable() and f.current.rate == 0.8)
    f.controller.Pawn.alive = true
    assert(speed:set(0.5))
    f.current.alive = false
    assert(speed:disable() and f.writes == 3)
end)

test("roll back a clamped selection and keep the preceding selection", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    assert(speed:set(0.5))
    f.clamp = 1.25
    local ok, reason = speed:set(2)
    fail(ok, reason, "did not accept")
    assert(f.current.rate == 0.5 and speed:is_enabled())
    assert(speed:disable() and f.current.rate == 0.8)
end)

test("recover an uncertain write after a failed readback", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    f.fail_next_read = true
    local ok, reason = speed:set(2)
    fail(ok, reason, "unavailable")
    assert(not speed:is_enabled())
    f.read_error = false
    assert(speed:disable() and f.current.rate == 0.8)
end)

test("recover an interrupted setter and retry failed cleanup", function()
    local f = fixture()
    local speed = assert(Speed.connect(f.helpers))
    f.setter_error = true
    local ok, reason = speed:set(1.5)
    fail(ok, reason, "interrupted")
    assert(not speed:is_enabled())
    ok, reason = speed:disable()
    fail(ok, reason, "interrupted")
    f.setter_error = false
    assert(speed:disable() and f.current.rate == 0.8 and f.writes == 2)
end)

print(string.format("Night Lab speed: %d offline cases passed", count))
