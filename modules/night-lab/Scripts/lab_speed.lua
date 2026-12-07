-- Call these methods on the UE4SS game thread. Each instance belongs to one world.
local Speed = {}
Speed.__index = Speed

local supported = { [0.5] = true, [1.5] = true, [2] = true }

local function valid(object)
    return object ~= nil and object:IsValid()
end

local function positive(value)
    return type(value) == "number" and value > 0 and value < math.huge
end

local function near(a, b)
    return positive(a) and positive(b) and math.abs(a - b) <= math.max(a, b) * 0.00001
end

local function player_world(helpers)
    local controller = helpers.GetPlayerController()
    if not valid(controller) or not valid(controller.Pawn) then
        error("Enter a single-player shift and wait for your character.", 0)
    end
    local world = controller:GetWorld()
    if not valid(world) then error("The lab world is loading.", 0) end
    return world
end

local function require_solo(system, world)
    if not valid(system) or system:IsStandalone(world) ~= true then
        error("Lab speed requires a single-player world.", 0)
    end
end

local function read_rate(statics, world)
    if not valid(statics) then error("Unreal gameplay statics are unavailable.", 0) end
    local value = statics:GetGlobalTimeDilation(world)
    if not positive(value) then error("Could not read a positive lab speed.", 0) end
    return value
end

-- A missing reflected function, invalid wrapper or loading screen is reported to the caller.
function Speed.connect(helpers)
    local ok, result = pcall(function()
        helpers = helpers or require("UEHelpers")
        local world = player_world(helpers)
        local system = helpers.GetKismetSystemLibrary()
        local statics = helpers.GetGameplayStatics()
        require_solo(system, world)
        read_rate(statics, world)
        return setmetatable({ helpers = helpers, world = world, system = system, statics = statics }, Speed)
    end)
    if ok then return result end
    return nil, tostring(result)
end

function Speed:check_current()
    local current = player_world(self.helpers)
    if not valid(self.world) or self.world:GetAddress() ~= current:GetAddress() then
        error("The lab world changed. Reconnect to the current shift.", 0)
    end
    require_solo(self.system, self.world)
end

-- Tracks an attempted write too, so Off can recover if the setter or its readback threw.
local function owns(receipt, current)
    return near(current, receipt.applied) or near(current, receipt.attempted) or near(current, receipt.before)
end

local function restore(self)
    local receipt = self.receipt
    if not receipt then return end
    if valid(self.world) then
        require_solo(self.system, self.world)
        local current = read_rate(self.statics, self.world)
        if owns(receipt, current) and not near(current, receipt.original) then
            self.statics:SetGlobalTimeDilation(self.world, receipt.original)
            if not near(read_rate(self.statics, self.world), receipt.original) then
                error("Unreal did not restore the original lab speed.", 0)
            end
        end
    end
    self.receipt = nil
end

function Speed:disable()
    return pcall(restore, self)
end

function Speed:set(rate)
    return pcall(function()
        if not supported[rate] then error("Choose 0.5x, 1.5x or 2x lab speed.", 0) end
        self:check_current()
        local current = read_rate(self.statics, self.world)
        local previous = self.receipt
        if previous and not owns(previous, current) then previous = nil end
        local receipt = {
            original = previous and previous.original or current,
            applied = previous and previous.applied,
            before = previous and current,
            attempted = rate,
        }
        self.receipt = receipt
        if not near(current, rate) then
            self.statics:SetGlobalTimeDilation(self.world, rate)
            local actual = read_rate(self.statics, self.world)
            if not near(actual, rate) then
                -- The setter is void and Unreal can clamp the value. Undo that partial write.
                receipt.attempted = actual
                if not near(actual, current) then
                    self.statics:SetGlobalTimeDilation(self.world, current)
                    if not near(read_rate(self.statics, self.world), current) then
                        error("Unreal clamped the speed and the rollback failed. Try Off.", 0)
                    end
                end
                self.receipt = previous
                error("Unreal did not accept the requested lab speed.", 0)
            end
        end
        receipt.applied, receipt.attempted, receipt.before = rate, nil, nil
    end)
end

-- Only a confirmed write to the active solo world is reported as enabled.
function Speed:is_enabled()
    if not self.receipt or not self.receipt.applied then return false end
    local ok, active = pcall(function()
        self:check_current()
        return near(read_rate(self.statics, self.world), self.receipt.applied)
    end)
    if not ok then return false, tostring(active) end
    if not active and not self.receipt.attempted then self.receipt = nil end
    return active
end

return Speed
