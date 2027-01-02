-- Steam 27809419 and 27142092, UE 5.8.3. Only reflected properties and game functions are used.
local M, Trainer = {}, {}
Trainer.__index = Trainer
local function invoke(obj, name, ...) return obj[name](obj, ...) end
local function fieldValue(obj, name) return obj[name] end
local function assign(obj, name, value) obj[name] = value end
local function valid(obj)
    if not obj then return false end
    local ok, alive = pcall(invoke, obj, "IsValid")
    return ok and alive == true
end
local function call(obj, name, ...)
    if not valid(obj) then return nil end
    local ok, result = pcall(invoke, obj, name, ...)
    if ok then return result end
end
local function read(obj, name)
    if not valid(obj) then return nil end
    local ok, value = pcall(fieldValue, obj, name)
    if ok then return value end
end
local function typed(obj, class)
    if call(obj, "IsA", "/Script/" .. class) then return obj end
end
local function address(obj)
    return tostring(call(obj, "GetAddress") or 0)
end
local function finite(n)
    return type(n) == "number" and n == n and math.abs(n) < math.huge
end
local function near(x, y)
    return finite(x) and finite(y) and math.abs(x - y) < 0.0001
end
local function set(obj, field, value)
    return valid(obj) and pcall(assign, obj, field, value) and read(obj, field) == value
end

local function controller()
    local ok, list = pcall(FindAllOf, "MainPlayerController")
    if not ok or type(list) ~= "table" then return end
    local localPlayer
    for _, pc in ipairs(list) do
        if typed(pc, "LogisticsIsland.MainPlayerController") and call(pc, "IsLocalController") then
            if localPlayer then return end
            localPlayer = pc
        end
    end
    return localPlayer
end

local function mission(self, pollTime)
    if not valid(self.statics) then
        self.statics = StaticFindObject("/Script/Engine.Default__GameplayStatics")
    end
    local pc = self.pc
    if not valid(pc) or not call(pc, "IsLocalController") then
        -- A menu or partially loaded mission has no usable context. Avoid
        -- walking the entire object array on all ten polls in that second.
        if pollTime and self.lastScan == pollTime then return end
        self.lastScan = pollTime
        pc = controller()
    end
    if not pc then return end
    local mode = typed(call(self.statics, "GetGameMode", pc), "LogisticsIsland.LogisticsIslandGameMode")
    if not mode or not call(mode, "CheckIsLoaded") then return end
    local player = call(self.statics, "GetPlayerController", mode, 0)
    if not valid(player) or address(player) ~= address(pc) then return end
    local relay = typed(read(pc, "relay"), "EconCore.HoldingsRelay")
    local clock = typed(read(relay, "clock"), "EconCore.ClockComponent")
    local bank = typed(read(mode, "m_playerBank"), "LogisticsIsland.PlayerBank")
    local research = typed(read(relay, "research"), "EconCore.UnlockResearchComponent")
    return {pc=pc, mode=mode, bank=bank, clock=clock, research=research, relay=relay}
end

local function selectedSpeed(context) return context.pc.m_state.m_userSelectedGameSpeed end
local function nativeSpeed(context)
    local ok, speed = pcall(selectedSpeed, context)
    if ok and finite(speed) and speed >= 0 and speed <= 3 then return speed end
end

local function dilation(self)
    return call(self.statics, "GetGlobalTimeDilation", self.ctx.mode)
end

local function changeDilation(self, value)
    if not valid(self.ctx.mode) then return false end
    call(self.statics, "SetGlobalTimeDilation", self.ctx.mode, value)
    return near(dilation(self), value)
end

local function pause(self, enabled)
    local c = self.ctx
    local speed = nativeSpeed(c)
    if enabled then
        if self.resume and speed == 0 then return true end
        if not speed or speed == 0 then return false, "Resume RAILGRADE with its time controls before enabling Pause simulation." end
        call(c.pc, "SetPlayerGameSpeed", 0)
        if nativeSpeed(c) ~= 0 then return false, "RAILGRADE refused pause. Close the menu and return to normal play." end
        self.resume = speed
    elseif self.resume then
        if speed == 0 then
            call(c.pc, "SetPlayerGameSpeed", self.resume)
            if nativeSpeed(c) ~= self.resume then return false, "Use the in-game time controls to resume RAILGRADE." end
        end
        self.resume = nil
    end
    return true
end

local function speed(self, enabled, multiplier)
    local value = dilation(self)
    if enabled then
        if not finite(value) or value <= 0 or nativeSpeed(self.ctx) == 0 then return false, "Resume simulation before changing speed." end
        if not changeDilation(self, multiplier) then
            changeDilation(self, value)
            return false, "RAILGRADE did not accept the selected speed."
        end
        self.originalSpeed = self.originalSpeed or value
    elseif self.originalSpeed then
        if near(value, self.multiplier) and not changeDilation(self, self.originalSpeed) then
            return false, "Could not restore the previous game speed."
        end
        self.originalSpeed = nil
    end
    return true
end

local function freeze(self, enabled)
    local clock = self.ctx.clock
    local base = read(clock, "baseTimeSpeed")
    if enabled then
        if not finite(base) or not valid(read(clock, "smallHold")) or not set(clock, "baseTimeSpeed", 0) then
            return false, "Could not freeze the mission clock."
        end
        self.base = self.base or base
    elseif self.base then
        if base == 0 and not set(clock, "baseTimeSpeed", self.base) then return false, "Could not restore the mission clock." end
        self.base = nil
    end
    return true
end

local function money(self, amount)
    local bank = self.ctx.bank
    if not finite(read(bank, "m_money")) or not set(bank, "m_money", amount) then return false, "Could not update the mission bank." end
    return true
end

local function refill(self)
    local balance = read(self.ctx.bank, "m_money")
    if not finite(balance) then return false, "No mission balance found." end
    if balance < 1000000 then return money(self, 1000000) end
    return true
end

local function researchReady(r)
    return valid(read(r, "smallHold")) and valid(read(r, "unlockMan")) and valid(read(r, "treeTable"))
        and call(r, "HasResearchTopic") == true
end

local function finish(r)
    if not researchReady(r) then return false, "Select a research topic first." end
    local topic = call(r, "GetResearchTopic")
    if not topic then return false, "Could not read the active project." end
    local total = call(r, "GetResearchPointsRequired", topic)
    local current = call(r, "GetResearchPoints", topic)
    if not finite(total) or not finite(current) or current < 0 or total <= current or total > 100000000 then
        return false, "No unfinished research points found for this project."
    end
    if call(r, "AddResearchPoints", math.ceil(total - current)) ~= true then return false, "RAILGRADE rejected research points." end
    if call(r, "IsResearched", topic) ~= true and call(r, "HasResearchTopic") ~= false then
        return false, "Check the current research project. Completion was not confirmed."
    end
    return true
end

function M.new()
    return setmetatable({multiplier=2, rich=false}, Trainer)
end
function Trainer:active()
    return self.base ~= nil or self.originalSpeed ~= nil or self.resume ~= nil or self.rich
end
function Trainer:disable()
    self.rich = false
    if not self.ctx then return true end
    local ok1, err1 = pause(self, false)
    local ok2, err2 = speed(self, false)
    local ok3, err3 = freeze(self, false)
    self.failure = err1 or err2 or err3
    return ok1 and ok2 and ok3, self.failure
end
function Trainer:connect(pollTime)
    local next = mission(self, pollTime)
    local key = next and table.concat({address(next.mode), address(next.pc), address(next.relay),
        address(next.clock), address(next.bank), address(read(next.clock, "smallHold"))}, "-")
    if key ~= self.key then
        -- Restore only the old targets. The shared client reissues requested toggles
        -- once the replacement mission is ready, never one-shot operations.
        if self.ctx then
            if not valid(self.ctx.pc) or not valid(self.ctx.mode) then self.resume, self.originalSpeed = nil, nil end
            self:disable()
        end
        self.key, self.base, self.resume, self.originalSpeed, self.rich = key, nil, nil, nil, false
        self.failure = nil
    end
    self.pc, self.ctx = next and next.pc, next
    return key
end

function Trainer:maintain()
    if not self.ctx then return end
    if self.rich and not refill(self) then self.rich, self.failure = false, "Automatic money refill stopped. Check the mission bank." end
    if self.base and read(self.ctx.clock, "baseTimeSpeed") ~= 0 and not freeze(self, true) then
        self.base, self.failure = nil, "Mission clock freeze stopped. Check the current mission."
    end
    local native = nativeSpeed(self.ctx)
    if self.resume and native ~= 0 then self.resume = nil end
    if self.originalSpeed and native ~= 0 and not near(dilation(self), self.multiplier) then
        if not changeDilation(self, self.multiplier) then
            self.originalSpeed, self.failure = nil, "Speed override stopped. Choose a speed again."
        end
    end
end

function Trainer:apply(cmd)
    local id, enabled, c = cmd.action, cmd.enabled, self.ctx
    self.failure = nil
    if id == "disable_all" then return self:disable() end
    if not c then return enabled == false, "Load a RAILGRADE mission first." end
    if id == "rg_pause" then return pause(self, enabled) end
    if id == "rg_freeze" then return freeze(self, enabled) end
    if id == "rg_reset" then
        if not valid(read(c.clock, "smallHold")) then return false, "No mission clock found." end
        if not pcall(invoke, c.clock, "ResetTime") or not near(call(c.clock, "GetPlaytime"), 0) then
            return false, "RAILGRADE did not confirm the clock reset."
        end
        return true
    end
    if id == "rg_speed" then return speed(self, enabled, self.multiplier) end
    if id == "rg_multiplier" then
        if self.originalSpeed then
            local ok, err = speed(self, true, cmd.value)
            if not ok then return false, err end
        end
        self.multiplier = cmd.value
        return true
    end
    if id == "rg_money" then
        if self.rich and cmd.value < 1000000 then return false, "Turn off Unlimited money before setting less than 1,000,000." end
        return money(self, cmd.value)
    end
    if id == "rg_rich" then
        if enabled then
            local ok, err = refill(self)
            if not ok then return false, err end
        end
        self.rich = enabled
        return true
    end
    if id == "rg_research" then return finish(c.research) end
    return false, "Unknown RAILGRADE control."
end

function Trainer:status()
    local c = self.ctx
    local values = {rg_multiplier=tostring(self.multiplier)}
    if not c then return false, "Load a RAILGRADE mission. / 请进入关卡。", values, {}, {} end
    local clock = valid(read(c.clock, "smallHold")) and finite(read(c.clock, "baseTimeSpeed"))
    local balance = read(c.bank, "m_money")
    local available = {rg_freeze=clock, rg_reset=clock, rg_pause=nativeSpeed(c) ~= nil,
        rg_speed=finite(dilation(self)), rg_money=finite(balance), rg_rich=finite(balance), rg_research=researchReady(c.research)}
    local flags = {rg_freeze=self.base ~= nil, rg_pause=self.resume ~= nil, rg_speed=self.originalSpeed ~= nil, rg_rich=self.rich}
    if finite(balance) then values.rg_balance = balance end
    if self.failure then values.diagnostic_control_error = "true" end
    return true, self.failure or "RAILGRADE mission connected. / 已连接关卡。", values, available, flags
end
return M
