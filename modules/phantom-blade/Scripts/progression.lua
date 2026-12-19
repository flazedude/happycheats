-- Explicit, one-shot edits of the current player's reflected fields. No saved
-- requests, timers or retry path. See docs/phantom-blade-progression-evidence.md.
local Progression = {}
local RENEWAL = "/Game/RenewalContent/Prototypes/Character/BP_RenewalPlayer.BP_RenewalPlayer_C"
Progression.editors = {
    pbz_set_level={field="Level", min=1, max=999},
    pbz_set_xp={field="XP", min=0, max=9999999},
    pbz_set_awakening={field="Awakening", min=0, max=999999, cap="Awakening_Max"},
    pbz_set_power={field="PowerScore", min=0, max=9999999},
    pbz_set_corrosion={field="Corrosion", min=0, max=999999},
    pbz_set_days={field="RemainingDays", min=1, max=66, blueprint=true},
    pbz_set_dust={field="ConsciousnessDust", min=0, max=9999999, blueprint=true},
    pbz_set_coin={field="Coin", min=0, max=9999999, blueprint=true},
}

local function in_range(spec,value)
    return type(value)=="number" and value>=spec.min and value<=spec.max and value%1==0
end

local function player_schema(self,pawn)
    local ok,schema=pcall(function()
        if not pawn:IsValid() then return nil end
        -- IsA(string) calls StaticFindObject on every invocation. Cache even
        -- a missing class per player, but recheck validity and ancestry.
        local class=self.renewal_class
        if self.renewal_identity~=self.identity or (class and not class:IsValid()) then
            self.renewal_identity,self.renewal_class=self.identity,nil
            class=StaticFindObject(RENEWAL)
            if not class or not class:IsValid() then return nil end
            self.renewal_class=class
        end
        if class and pawn:IsA(class) then return pawn:Reflection() end
    end)
    return ok and schema or nil
end

local function player_integer(pawn,field,schema)
    -- Cooked Blueprint fields can change independently of PBZ.exe. Check the
    -- actual class and type before any indexing, including on a failed lookup.
    local property=schema:GetProperty(field)
    if not property or not property:IsValid() or not property:IsA(PropertyTypes.IntProperty) then return nil end
    return pawn[field]
end

local function snapshot(self,spec,pawn,set,schema)
    if not set then return nil end
    if spec.blueprint then
        if not schema then return nil end
        local ok,value=pcall(player_integer,pawn,spec.field,schema)
        if ok and in_range(spec,value) then return value end
        return nil
    end
    local base=self:_value(spec.field,"BaseValue",pawn,set)
    local current=self:_read(spec.field,pawn,set)
    if base==nil or current==nil then return nil end
    local cap
    if spec.cap then
        cap=self:_read(spec.cap,pawn,set)
        if not cap or cap<=0 or current>cap then return nil end
    end
    return current,base,cap
end

function Progression.refresh(self,values)
    local set=self:_attribute_set(self.pawn)
    local schema=player_schema(self,self.pawn)
    for id,spec in pairs(Progression.editors) do
        local current=snapshot(self,spec,self.pawn,set,schema)
        self.available[id]=current~=nil
        -- Do not round a fractional live stat to a misleading editable value.
        values[id]=in_range(spec,current) and string.format("%d",current) or nil
    end
end

function Progression.apply(self,action,enabled,amount)
    local spec=Progression.editors[action]
    if not spec or enabled~=nil or not in_range(spec,amount) then
        return false,"Enter a whole number in the displayed range. / 请输入范围内的整数。"
    end
    local pawn,controller,world,identity=self.pawn,self.controller,self.world,self.identity
    local set=self:_attribute_set(pawn)
    local function owned()
        return self.ready and set and self:_health_context(pawn,controller,world,set,identity)
    end
    local changed=spec.field.." target changed. Reconnect to a living player. / 目标已变化，请重新连接存活的玩家。"
    if not owned() or (self:_read("Health",pawn,set) or 0)<=0 then return false,changed end
    local original,base,cap=snapshot(self,spec,pawn,set,spec.blueprint and player_schema(self,pawn))
    if original==nil then
        return false,spec.field.." is unavailable on the current player. / 当前玩家缺少可用的目标属性。"
    end
    if cap and amount>cap then
        return false,"Awakening exceeds the current limit. / 觉醒值超过当前上限。"
    end
    if not owned() then return false,changed end
    if original==amount then return true,spec.field.." already has that value. / 当前值已符合要求。" end
    local wrote
    if spec.blueprint then
        wrote=pcall(function() pawn[spec.field]=math.tointeger(amount) end)
    else
        wrote=self:_write(pawn,spec.field,amount,set)
    end
    -- A failed setter or verification can still mean the game saw the write.
    -- Never issue a compensating write, retry or schedule a replay.
    local uncertain=spec.field.." edit could not be confirmed. Check in game. / 无法确认修改结果，请在游戏内核对。"
    if not wrote or not owned() then return false,uncertain end
    local value,observed_base,observed_cap=snapshot(self,spec,pawn,set,spec.blueprint and player_schema(self,pawn))
    if not owned() or value~=amount or observed_base~=base or observed_cap~=cap then return false,uncertain end
    return true,spec.field.." updated once. The game may recalculate it. / 已单次修改，游戏可能重新计算。"
end
return Progression
