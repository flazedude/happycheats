local game = dofile("modules/railgrade/Scripts/bindings.lua").new()
local serial = 0
local function object(class, fields)
    serial = serial + 1
    local id = serial
    local obj = fields or {}
    function obj:IsValid() return not self.destroyed end
    function obj:IsA(path) return path == "/Script/" .. class end
    function obj:GetAddress() return id end
    return obj
end
local statics = object("Engine.GameplayStatics")
local mode, pc, clock, bank, research, rate
local function mission()
    rate = 1.25
    local hold = object("SystemCore.SmallHoldComponent")
    clock = object("EconCore.ClockComponent", {smallHold=hold, baseTimeSpeed=1, runtimeTimeSpeed=1, elapsed=123})
    function clock:ResetTime() self.elapsed = 0 end
    function clock:GetPlaytime() return self.elapsed end
    bank = object("LogisticsIsland.PlayerBank", {m_money=500})
    research = object("EconCore.UnlockResearchComponent", {smallHold=hold, unlockMan=object("UnlockMan"),
        treeTable=object("DataTable"), selected=true, points=85, calls=0})
    function research:HasResearchTopic() return self.selected end
    function research:GetResearchTopic() return "test" end
    function research:GetResearchPointsRequired(topic) assert(topic == "test"); return 120 end
    function research:GetResearchPoints(topic) assert(topic == "test"); return self.points end
    function research:AddResearchPoints(n)
        self.calls = self.calls + 1
        self.points = self.points + n
        self.selected = self.points < 120
        return true
    end
    function research:IsResearched(topic) return topic == "test" and self.points == 120 end
    local relay = object("EconCore.HoldingsRelay", {clock=clock, research=research})
    mode = object("LogisticsIsland.LogisticsIslandGameMode", {m_playerBank=bank, loaded=true})
    function mode:CheckIsLoaded() return self.loaded end
    pc = object("LogisticsIsland.MainPlayerController", {relay=relay, m_state={m_userSelectedGameSpeed=2}})
    function pc:IsLocalController() return true end
    function pc:SetPlayerGameSpeed(v) if not self.busy then self.m_state.m_userSelectedGameSpeed = v end end
end
function StaticFindObject(path) assert(path == "/Script/Engine.Default__GameplayStatics"); return statics end
local scans = 0
function FindAllOf(class) assert(class == "MainPlayerController"); scans = scans + 1; return {pc} end
function statics:GetPlayerController(m, index) if m == mode and index == 0 then return pc end end
function statics:GetGameMode(player) if player == pc then return mode end end
function statics:GetGlobalTimeDilation(m) if m == mode then return rate end end
function statics:SetGlobalTimeDilation(m, v) if m == mode then rate = v end end
local function apply(action, enabled, value)
    return game:apply({action=action, enabled=enabled, value=value})
end
assert(not game:connect() and not game:status())
assert(apply("disable_all"))
local function minute(loaded)
    local before = scans
    for i = 0, 599 do
        assert((game:connect(1000 + i // 10) ~= nil) == loaded)
    end
    return scans - before
end
assert(minute(false) == 60, "Menu should scan once per second")
mission()
mode.loaded = false
assert(minute(false) == 60, "Incomplete missions should also back off")
mode.loaded = true
local key = assert(game:connect())
assert(minute(true) == 0, "Stable mission should use direct ownership checks")
local ready, _, values, available = game:status()
assert(ready and values.rg_multiplier == "2" and values.rg_balance == 500 and available.rg_research)
assert(apply("rg_freeze",true))
assert(clock.baseTimeSpeed == 0 and clock.elapsed == 123 and clock.runtimeTimeSpeed == 1 and rate == 1.25)
assert(apply("rg_reset") and clock.elapsed == 0)
assert(apply("rg_multiplier",nil,3) and rate == 1.25)
assert(apply("rg_speed",true) and rate == 3)
assert(apply("rg_multiplier",nil,5) and rate == 5)
assert(apply("rg_pause",true) and pc.m_state.m_userSelectedGameSpeed == 0)
assert(apply("rg_pause",false) and pc.m_state.m_userSelectedGameSpeed == 2)
pc.busy = true
assert(not apply("rg_pause",true))
pc.busy = false
assert(apply("rg_money",nil,9000000) and bank.m_money == 9000000)
assert(apply("rg_rich",true) and bank.m_money == 9000000)
bank.m_money = 10
game:maintain()
assert(bank.m_money == 1000000 and not apply("rg_money",nil,0))
assert(apply("rg_research") and research.points == 120 and research.calls == 1)
assert(not apply("rg_research") and research.calls == 1)
assert(apply("disable_all") and not game:active() and rate == 1.25 and clock.baseTimeSpeed == 1)
assert(bank.m_money == 1000000 and clock.elapsed == 0 and not research.selected)
assert(apply("rg_money",nil,0))
game:maintain()
assert(bank.m_money == 0)
assert(apply("rg_freeze",true) and apply("rg_speed",true))
clock.baseTimeSpeed, rate = 4, 0.5
assert(apply("disable_all") and clock.baseTimeSpeed == 4 and rate == 0.5)
clock.smallHold.destroyed = true
assert(not apply("rg_reset") and not apply("rg_freeze",true))
assert(apply("rg_money",nil,100))
clock.smallHold.destroyed = nil
assert(apply("rg_rich",true) and apply("rg_pause",true))
mode.loaded = false
assert(not game:connect() and not game:active() and pc.m_state.m_userSelectedGameSpeed == 2)
assert(not apply("rg_money",nil,100))
mission()
assert(game:connect() ~= key)
game:maintain()
assert(not game:active() and bank.m_money == 500 and research.calls == 0 and clock.elapsed == 123)
assert(select(3,game:status()).rg_multiplier == "5")
assert(apply("rg_speed",true) and rate == 5)
assert(apply("rg_freeze",true))
assert(apply("rg_rich",true))
local oldClock = clock
mode.m_playerBank = nil
assert(game:connect() and not game:active() and rate == 1.25 and oldClock.baseTimeSpeed == 1)
assert(not apply("rg_money",nil,100) and apply("rg_freeze",true))
assert(apply("disable_all"))
