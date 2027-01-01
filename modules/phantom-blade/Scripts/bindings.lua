-- Original reflected bindings inspected in build 26266538; retained for build 26936481 after static review.
-- See docs/phantom-blade-bindings.md. All calls run on the UE4SS game thread.
local M, T = {}, {}
T.__index = T
local PLAYER = "/Script/ProjectPBZ.PBZCharacter_Player"
local LOCAL_PLAYER = "/Script/Engine.LocalPlayer"
local BASIC = "/Script/CharacterBasics.BasicAttributeSet"
local HEALTH_LIBRARY = "/Script/ProjectPBZ.PBZRestoreQueryLibrary"
local HEALTH_DEFAULT = "/Script/ProjectPBZ.Default__PBZRestoreQueryLibrary"
local HEALTH_RESTORE = HEALTH_LIBRARY..":ResetHealthToMax"
local FUNCTION = "/Script/CoreUObject.Function"
local health_messages = {
    api="Phantom Blade Zero health restore API is unavailable.",
    values="Phantom Blade Zero health values are unavailable.",
    living="Phantom Blade Zero health restore requires a living player.",
    target="Phantom Blade Zero health restore target changed.",
    rejected="Phantom Blade Zero health restore was rejected. Choose Disable all before retrying.",
    failed="Phantom Blade Zero health restore call failed. Choose Disable all before retrying.",
    verify="Phantom Blade Zero health restore could not be verified. Choose Disable all before retrying.",
}
local C=... or dofile(assert(debug.getinfo(1,"S").source:gsub("^@",""):gsub("\\","/"):match("^(.*)/[^/]+$")).."/controls.lua")
local resources,overrides=C.resources,C.overrides
local Pack,Mobility,Progression=C.pack,C.mobility,C.progression
local function finite(v) return type(v)=="number" and v==v and math.abs(v)<math.huge end
local function close(a,b) return finite(a) and finite(b) and math.abs(a-b)<=math.max(0.01,math.abs(b)*0.00001) end
-- Keep reflected lookup inside pcall. Reuse only the Lua functions across
-- polls, never a player, attribute wrapper or result from a previous read.
local function invoke(o,method,...) return o[method](o,...) end
local function field_value(o,field) return o[field] end
local function valid(o)
    if not o then return false end
    local ok,v=pcall(invoke,o,"IsValid")
    return ok and v==true
end
local function call(o,method,...)
    if not valid(o) then return false,nil end
    return pcall(invoke,o,method,...)
end
local function read(o,property)
    if not valid(o) then return false,nil end
    return pcall(field_value,o,property)
end
local function find(path)
    local ok,o=pcall(StaticFindObject,path)
    if not ok then return nil,o end
    if not valid(o) then return nil,"object not found or invalid" end
    return o
end
local function diagnostic(value)
    local ok,text=pcall(tostring,value)
    text=ok and text or "unprintable error"
    text=text:gsub("[%z\1-\31\127]"," "):gsub("%s+"," ")
    return #text>160 and text:sub(1,157).."..." or text
end
local function address(o)
    local ok,v=call(o,"GetAddress")
    return ok and v~=nil and tostring(v) or ""
end
local function same(a,b) local key=address(a); return key~="" and key==address(b) end
local function owned(pawn,controller,class,local_class)
    if not valid(pawn) then return false,"Controlled player is unavailable" end
    if not valid(controller) then return false,"Player controller is unavailable" end
    if not valid(class) then return false,"Player class is unavailable" end
    if not valid(local_class) then return false,"Local-player class is unavailable" end
    -- These reflected links are verified in this game's live metadata. Reading
    -- possession directly avoids redundant native getter calls through ProcessEvent.
    local a,local_player=read(controller,"Player")
    if not a then return false,"Local-player lookup failed",local_player end
    if not valid(local_player) then return false,"Local player is unavailable" end
    local local_ok,is_local=call(local_player,"IsA",local_class)
    if not local_ok then return false,"Local-player class check failed",is_local end
    if is_local~=true then return false,"Controller does not belong to a local player" end
    local link_ok,local_controller=read(local_player,"PlayerController")
    if not link_ok then return false,"Local-player controller lookup failed",local_controller end
    if not same(local_controller,controller) then return false,"Local player does not own this controller" end
    local b,current=read(controller,"Pawn")
    if not b then return false,"Controlled-pawn lookup failed",current end
    if not same(current,pawn) then return false,"Controller possession does not match the player" end
    local d,owner=read(pawn,"Controller")
    if not d then return false,"Player-controller lookup failed",owner end
    if not same(owner,controller) then return false,"Player ownership does not match the controller" end
    local e,matching_class=call(pawn,"IsA",class)
    if not e then return false,"Player-class check failed",matching_class end
    if matching_class~=true then return false,"Controlled pawn is not the Phantom Blade Zero player class" end
    return true
end
function T:_player()
    if self.pawn or self.controller then
        local is_owned,reason,detail=owned(self.pawn,self.controller,self.player_class,self.local_player_class)
        if is_owned then
            local ok,world=call(self.pawn,"GetWorld")
            if ok and valid(world) then
                self.discovery_reason,self.discovery_detail=nil,nil
                return self.pawn,self.controller,world
            end
            reason=ok and "Player world is unavailable" or "Player-world lookup failed"
            detail=not ok and world or nil
        end
        self.discovery_reason,self.discovery_detail=reason,detail
    end
    -- Failed discovery is throttled; stable sessions never scan the object array.
    -- Retain the failed stage between scans instead of replacing it with a load-save hint.
    local function failed(reason,detail)
        if reason then self.discovery_reason,self.discovery_detail=reason,detail end
        self.discovery_reason=self.discovery_reason or "Player controller is unavailable"
        return nil,nil,nil,self.discovery_reason,self.discovery_detail
    end
    local now=os.time()
    if now<self.next_discovery then return failed() end
    self.next_discovery=now+1
    local class,reason=find(PLAYER)
    self.player_class=class
    if not class then return failed("Player class is unavailable",reason) end
    self.local_player_class,reason=find(LOCAL_PLAYER)
    if not self.local_player_class then return failed("Local-player class is unavailable",reason) end
    local ok,list=pcall(FindAllOf,"PlayerController")
    if not ok then return failed("Player-controller discovery failed",list) end
    if type(list)~="table" or #list==0 then return failed("Player controller is unavailable") end
    local pawn,controller,world,detail
    reason="Player controller is unavailable"
    for _,candidate in ipairs(list) do
        local got,p=read(candidate,"Pawn")
        if not got then reason,detail="Controlled-pawn lookup failed",p
        else
            local is_owned,unavailable,error_detail=owned(p,candidate,self.player_class,self.local_player_class)
            if not is_owned then reason,detail=unavailable,error_detail
            else
                local w,context=call(p,"GetWorld")
                if not w then reason,detail="Player-world lookup failed",context
                elseif not valid(context) then reason,detail="Player world is unavailable",nil
                else
                    if pawn then return failed("More than one locally controlled Phantom Blade Zero player is available") end
                    pawn,controller,world=p,candidate,context
                end
            end
        end
    end
    if not pawn then return failed(reason,detail) end
    self.discovery_reason,self.discovery_detail=nil,nil
    return pawn,controller,world
end
function T:_attribute_set(pawn)
    if not valid(pawn) then return nil end
    if not valid(self.basic_class) then self.basic_class=find(BASIC) end
    if not valid(self.basic_class) then return nil end
    local ok,set=pcall(field_value,pawn,"AttributeSetBase")
    if not ok or not valid(set) then return nil end
    local a,class=call(set,"IsA",self.basic_class)
    local b,owner=call(set,"GetOuter")
    return a and class==true and b and same(owner,pawn) and set or nil
end
function T:_data(name,pawn,expected_set)
    local set=self:_attribute_set(pawn or self.pawn)
    if not set or expected_set and not same(set,expected_set) then return nil end
    local ok,data=pcall(field_value,set,name)
    if not ok or not valid(data) then return nil end
    local a,mapped=call(data,"IsMappedToObject")
    local b,property=call(data,"IsMappedToProperty")
    return a and mapped==true and b and property==true and data or nil
end
function T:_value(name,field,pawn,set)
    local data=self:_data(name,pawn,set)
    if not data then return nil end
    local ok,value=pcall(field_value,data,field)
    return ok and finite(value) and value>=0 and value<=100000000 and value or nil
end
function T:_read(name,pawn,set) return self:_value(name,"CurrentValue",pawn,set) end
function T:_base(pawn,set) return self:_value("Attack","BaseValue",pawn,set) end
function T:_write(pawn,name,value,set)
    -- Raw CurrentValue writes cannot update health's GAS base/aggregator or notifications.
    if name=="Health" then return false end
    if not finite(value) or value<0 or value>100000000 then return false end
    local data=self:_data(name,pawn,set)
    if not data then return false end
    -- UE4SS's remote UScriptStruct __newindex writes this one reflected float.
    -- Never copy a struct or write BaseValue; normal game recalculation remains authoritative.
    return pcall(function() data.CurrentValue=value end)
end
function T:_health_api()
    local names={health_library=HEALTH_LIBRARY,health_default=HEALTH_DEFAULT,
        health_restore=HEALTH_RESTORE,function_class=FUNCTION}
    for key,path in pairs(names) do
        if not valid(self[key]) then
            local object,reason=find(path)
            self[key]=object
            if not object then return nil,nil,path..": "..diagnostic(reason) end
        end
    end
    local a,default_class=call(self.health_default,"IsA",self.health_library)
    local b,function_class=call(self.health_restore,"IsA",self.function_class)
    local c,owner=call(self.health_restore,"GetOuter")
    if not a or default_class~=true or not b or function_class~=true or not c or not same(owner,self.health_library) then
        return nil,nil,"Health restore function or default-object class does not match its library"
    end
    return self.health_restore,self.health_default
end
function T:_health_failure(kind,detail,retain)
    self.flags.pbz_health=false; self.available.pbz_health=false
    self.health_reason=health_messages[kind]
    self.health_error=detail and diagnostic(detail) or nil
    if retain then self.health_fault={reason=self.health_reason,detail=self.health_error} end
    return false,self.health_reason
end
function T:_health_available(current,maximum)
    self.health_reason,self.health_error=nil,nil
    if self.health_fault then
        self.health_reason,self.health_error=self.health_fault.reason,self.health_fault.detail
        self.flags.pbz_health=false; self.available.pbz_health=false
        return false
    end
    local base=self:_value("Health","BaseValue")
    if base==nil or current==nil or maximum==nil or maximum<=0 or current>maximum+0.01 then
        return self:_health_failure("values","Health base/current/maximum values could not be validated")
    end
    if base<=0 or current<=0 then return self:_health_failure("living") end
    local restore,_,reason=self:_health_api()
    if not restore then return self:_health_failure("api",reason) end
    return true
end
function T:_health_context(pawn,controller,world,set,identity)
    if identity=="" or self.identity~=identity or not same(self.pawn,pawn) or not same(self.controller,controller) then return false end
    if not owned(pawn,controller,self.player_class,self.local_player_class) then return false end
    local ok,current_world=call(pawn,"GetWorld")
    return ok and same(current_world,world) and same(self.world,world) and same(self:_attribute_set(pawn),set)
end
function T:_restore_health()
    if self.health_fault then return false,self.health_fault.reason end
    local pawn,controller,world,identity=self.pawn,self.controller,self.world,self.identity
    local set=self:_attribute_set(pawn)
    local restore,context,reason=self:_health_api()
    if not restore then return self:_health_failure("api",reason) end
    if not self:_health_context(pawn,controller,world,set,identity) then return self:_health_failure("target",nil,true) end
    local base=self:_value("Health","BaseValue",pawn,set)
    local current,maximum=self:_read("Health",pawn,set),self:_read("Health_Max",pawn,set)
    if base==nil or current==nil or maximum==nil or maximum<=0 or current>maximum+0.01 then
        return self:_health_failure("values","Health base/current/maximum values could not be validated")
    end
    if base<=0 or current<=0 then return self:_health_failure("living") end
    -- Revalidate possession, world and the owned set after reading the arguments.
    if not self:_health_context(pawn,controller,world,set,identity) then return self:_health_failure("target",nil,true) end
    if close(base,maximum) and close(current,maximum) then return true end
    -- Resolve the UFunction by exact path, then pass its CDO context and the target.
    -- This bypasses the broken per-object reflected-function member lookup and lets
    -- the game update its own Health base, aggregator and change notifications.
    local called,result=pcall(function() return restore(context,pawn) end)
    if not called then return self:_health_failure("failed",result,true) end
    if result~=true then return self:_health_failure("rejected","ResetHealthToMax did not return true",true) end
    if not self:_health_context(pawn,controller,world,set,identity) then return self:_health_failure("target",nil,true) end
    local observed_base=self:_value("Health","BaseValue",pawn,set)
    local observed_current,observed_max=self:_read("Health",pawn,set),self:_read("Health_Max",pawn,set)
    if not self:_health_context(pawn,controller,world,set,identity) then return self:_health_failure("target",nil,true) end
    if observed_base==nil or observed_base<=0 or observed_current==nil or observed_current<=0
        or observed_max==nil or observed_max<=0 or not close(observed_base,observed_max) or not close(observed_current,observed_max) then
        return self:_health_failure("verify","Native health restore returned true without confirmed base/current/maximum values",true)
    end
    self.health_reason,self.health_error=nil,nil
    return true
end
function T:_restore_damage(automatic)
    local lease=self.damage
    self.flags.pbz_damage=false
    if not lease then return true end
    lease.attempts=lease.attempts or 0
    if not valid(lease.pawn) then self.damage=nil; return true end
    if not valid(lease.set) then self.damage=nil; return true end
    local ok,world=call(lease.pawn,"GetWorld")
    if not ok or not valid(world) then return false end
    if not same(world,lease.world) then self.damage=nil; return true end
    local set=self:_attribute_set(lease.pawn)
    if not set then return false end
    if not same(set,lease.set) then self.damage=nil; return true end
    local base=self:_base(lease.pawn,lease.set)
    local current=self:_read("Attack",lease.pawn,lease.set)
    if base==nil or current==nil then return false end
    if not close(base,lease.base) or close(current,lease.original) or not close(current,lease.applied) then
        -- The game owns any later base/current change. Preserve its recalculation.
        self.damage=nil; return true
    end
    if automatic and lease.attempts>=3 then return false end
    lease.attempts=lease.attempts+1
    self:_write(lease.pawn,"Attack",lease.original,lease.set)
    local restored=self:_read("Attack",lease.pawn,lease.set)
    if restored==nil or close(restored,lease.applied) then return false end
    self.damage=nil
    return close(restored,lease.original)
end
function T:_override_target(id,pawn)
    if not overrides[id].movement then return pawn end
    local ok,target=read(pawn,"CharacterMovement")
    if not ok or not valid(target) then return nil end
    if not valid(self.movement_class) then self.movement_class=find("/Script/Engine.CharacterMovementComponent") end
    local a,class=call(target,"IsA",self.movement_class)
    local b,owner=call(target,"GetOuter")
    return a and class==true and b and same(owner,pawn) and target or nil
end
function T:_override_value(id,pawn,set,expected_target)
    local spec=overrides[id]
    if spec.attribute then return self:_read(spec.field,pawn,set) end
    local target=self:_override_target(id,pawn)
    if expected_target and not same(target,expected_target) then return nil end
    local ok,value=read(target,spec.field)
    if not ok then return nil end
    if spec.boolean then if type(value)=="boolean" then return value end; return nil end
    if not finite(value) or value<0 or value>(spec.ceiling or (spec.movement and 100000 or 10)) then return nil end
    if value==0 and spec.fixed==nil or spec.integer and value%1~=0 then return nil end
    return value
end
-- Keep 0.01 stat increments distinct while allowing one float32 round trip.
local function matching(a,b)
    if type(a)=="boolean" then return a==b end
    return finite(a) and finite(b) and math.abs(a-b)<=math.max(0.000001,math.abs(b)*0.0000001)
end
local function compatible_stat(spec,current,base)
    if current==nil or base==nil then return false end
    if spec.bonus or spec.fixed~=nil then return true end
    return base>0 and close(current,base)
end
function T:_override_write(id,pawn,set,value,expected_target)
    local spec=overrides[id]
    if spec.attribute then return self:_write(pawn,spec.field,value,set) end
    local target=self:_override_target(id,pawn)
    if not valid(target) or expected_target and not same(target,expected_target) then return false end
    local wrote=pcall(function() target[spec.field]=value end)
    return wrote and same(self:_override_target(id,pawn),target)
end
function T:_restore_override(id,automatic)
    self.flags[id]=false
    local lease=self.overrides[id]
    if not lease then return true end
    if not valid(lease.pawn) or not valid(lease.world) then self.overrides[id]=nil; return true end
    local ok,world=call(lease.pawn,"GetWorld")
    if not ok then return false end
    if not same(world,lease.world) then self.overrides[id]=nil; return true end
    local target=self:_override_target(id,lease.pawn)
    if not target then return false end
    if not same(target,lease.target) then self.overrides[id]=nil; return true end
    if overrides[id].attribute then
        local set=self:_attribute_set(lease.pawn)
        if not set then return false end
        if not same(set,lease.set) then self.overrides[id]=nil; return true end
        local base=self:_value(overrides[id].field,"BaseValue",lease.pawn,set)
        if base==nil then return false end
        if not matching(base,lease.base) then self.overrides[id]=nil; return true end
    end
    local current=self:_override_value(id,lease.pawn,lease.set,lease.target)
    if current==nil then return false end
    if matching(current,lease.original) then self.overrides[id]=nil; return true end
    if not matching(current,lease.applied) then self.overrides[id]=nil; return true end
    -- Cleanup owns the captured field lease, even after the controller possesses
    -- a replacement pawn. It never writes the replacement actor/component.
    local checked,is_player=call(lease.pawn,"IsA",self.player_class)
    if not checked or is_player~=true then return false end
    if automatic and lease.attempts>=3 then return false end
    lease.attempts=lease.attempts+1
    local wrote=self:_override_write(id,lease.pawn,lease.set,lease.original,lease.target)
    if wrote and matching(self:_override_value(id,lease.pawn,lease.set,lease.target),lease.original) then
        self.overrides[id]=nil; return true
    end
    return false
end
function T:_apply_override(id,amount)
    local spec=overrides[id]
    if spec.fixed==nil and (not finite(amount) or amount%1~=0 or amount<C.amounts[id].min or amount>spec.limit) then
        return false,"Choose a whole number within this control's displayed range."
    end
    local lease=self.overrides[id]
    if self.flags[id] and lease and lease.multiplier==amount then return true,"Control is already applied." end
    if not self:_restore_override(id) then return false,spec.label..": restoration pending; choose the reset value or Disable all to retry." end
    local pawn,controller,world,identity=self.pawn,self.controller,self.world,self.identity
    local set=self:_attribute_set(pawn)
    if not self:_health_context(pawn,controller,world,set,identity) then return false,"Player target changed; retry after connecting." end
    local target=self:_override_target(id,pawn)
    if not valid(target) then return false,spec.label..": owned target is unavailable." end
    local original=self:_override_value(id,pawn,set,target)
    local base=spec.attribute and self:_value(spec.field,"BaseValue",pawn,set) or nil
    if original==nil or spec.attribute and not compatible_stat(spec,original,base) then
        return false,spec.label..": owned field is unavailable or game modifiers are active."
    end
    local applied
    if spec.fixed~=nil then applied=spec.fixed
    elseif spec.bonus then applied=original+amount/100
    elseif spec.divide then applied=original/amount
    else applied=original*amount end
    if id=="pbz_floor" and (original>1 or (self:_read("Health_Max",pawn,set) or 0)<1) then
        return false,"Health minimum cannot be safely changed. / 无法安全修改最低生命。"
    end
    local ceiling=spec.ceiling or (spec.attribute and 100000000 or spec.movement and 100000 or 10)
    if not spec.boolean and (not finite(applied) or applied<0 or applied>ceiling or spec.integer and applied%1~=0) then
        return false,"Requested player value exceeds the supported range."
    end
    if spec.fixed==nil and matching(original,applied) then return false,"The change is too small to verify." end
    if not self:_health_context(pawn,controller,world,set,identity) then return false,"Player target changed; retry after connecting." end
    lease={pawn=pawn,controller=controller,world=world,set=set,target=target,base=base,original=original,applied=applied,multiplier=amount,attempts=0}
    self.overrides[id]=lease
    local wrote=self:_override_write(id,pawn,set,applied,target)
    if not wrote or not self:_health_context(pawn,controller,world,set,identity)
        or not matching(self:_override_value(id,pawn,set,target),applied)
        or spec.attribute and not matching(self:_value(spec.field,"BaseValue",pawn,set),base) then
        self:_restore_override(id)
        return false,spec.label..": write could not be verified; choose the reset value or Disable all to restore."
    end
    self.flags[id]=true
    return true,spec.label..": applied; gameplay effects remain unverified."
end
function T:disable_all(automatic)
    for id in pairs(resources) do self.flags[id]=false end
    self.flags.pbz_clean_guard=false
    Pack.reset(self)
    self.health_fault,self.health_reason,self.health_error=nil,nil,nil
    local restored=self:_restore_damage(automatic)
    local extra=true
    for id in pairs(overrides) do if not self:_restore_override(id,automatic) then extra=false end end
    return restored and extra,not extra and "Player control restoration failed; choose Disable all to retry."
        or restored and "All Phantom Blade Zero controls reset." or "Attack restoration is pending; keep HappyCheats connected."
end
function T:enabled()
    local copy={}; for name,value in pairs(self.flags) do copy[name]=value end; return copy
end
function T:session_key() return self.identity end
function T:refresh()
    local pawn,controller,world,discovery,discovery_detail=self:_player()
    local identity=valid(pawn) and (address(world)..":"..address(controller)..":"..address(pawn)) or ""
    if identity~=self.identity then
        self:disable_all(true)
        Mobility.reset(self)
        self.identity=identity
    end
    self.pawn,self.controller,self.world=pawn,controller,world
    self.ready=false; self.available={pbz_health=false,pbz_stamina=false,pbz_damage=false}
    -- An unverified restoration must not publish 1 as a confirmed reset.
    local values=self.damage and {} or {pbz_damage="1"}
    if not valid(pawn) then
        -- Keep the UI sentence stable and translatable; runtime details stay in telemetry.
        values.pbz_discovery=diagnostic(discovery_detail or discovery)
        return false,"Phantom Blade Zero player detection: "..discovery..".",values,self.available
    end
    local active_set=self:_attribute_set(pawn)
    if not active_set then
        Mobility.reset(self)
        self:disable_all(true)
        return false,"Phantom Blade Zero owned attribute set is unavailable.",values,self.available
    end
    local health=self:_read("Health")
    if health==nil or health<=0 then
        Mobility.reset(self)
        self:disable_all(true)
        return false,"Waiting for a living Phantom Blade Zero player.",values,self.available
    end
    local health_current,health_max
    for feature,spec in pairs(resources) do
        local current,maximum=self:_read(spec[1]),self:_read(spec[2])
        self.available[feature]=current~=nil and maximum~=nil and maximum>0 and current<=maximum+0.01
        self.available[spec[3]]=self.available[feature]
        if feature=="pbz_health" then health_current,health_max=current,maximum end
        if feature=="pbz_health" or feature=="pbz_stamina" then
            if current~=nil then values[feature]=string.format("%.3f",current) end
            if maximum~=nil then values[feature.."_max"]=string.format("%.3f",maximum) end
        end
    end
    self.available.pbz_health=self:_health_available(health_current,health_max)==true
    self.available.pbz_heal=self.available.pbz_health
    self.available.pbz_cleanse=self:_buildup(false)
    self.available.pbz_clean_guard=self.available.pbz_cleanse
    Mobility.refresh(self)
    Pack.refresh(self,values)
    Progression.refresh(self,values)
    if self.health_reason then values.reason_pbz_health=self.health_reason; values.reason_pbz_heal=self.health_reason end
    if self.health_error then values.diagnostic_pbz_health_error=self.health_error end
    local attack=self:_read("Attack")
    local base=self:_base(pawn)
    if self.damage and self.flags.pbz_damage then
        if not same(self:_attribute_set(pawn),self.damage.set) then
            self.flags.pbz_damage=false; self.damage=nil
        elseif not close(base,self.damage.base) or not close(attack,self.damage.applied) then
            self.flags.pbz_damage=false
            if base~=nil and attack~=nil then self.damage=nil end
        end
    end
    self.available.pbz_damage=attack~=nil and base~=nil and base>0 and (close(attack,base) or self.flags.pbz_damage)
        and (self.damage==nil or self.flags.pbz_damage)
    if attack~=nil then values.pbz_attack=string.format("%.3f",attack) end
    if self.flags.pbz_damage and self.damage then values.pbz_damage=tostring(self.damage.multiplier)
    elseif not self.damage then values.pbz_damage="1" end
    local pending_override=false
    for id,spec in pairs(overrides) do
        local set=active_set
        local current=self:_override_value(id,pawn,set)
        local target=self.overrides[id] and self:_override_target(id,pawn)
        local base=spec.attribute and self:_value(spec.field,"BaseValue",pawn,set) or nil
        local lease=self.overrides[id]
        if lease and self.flags[id] and (not same(pawn,lease.pawn)
            or target~=nil and not same(target,lease.target)
            or spec.attribute and not same(set,lease.set)
            or current~=nil and not matching(current,lease.applied)
            or spec.attribute and base~=nil and not matching(base,lease.base)) then
            self.flags[id]=false; self.overrides[id]=nil; lease=nil
        end
        if lease and (current==nil or spec.attribute and base==nil) then self.flags[id]=false end
        self.available[id]=current~=nil and (not spec.attribute or compatible_stat(spec,current,base) or base~=nil and self.flags[id]==true)
            and (lease==nil or self.flags[id]==true)
        if spec.fixed==nil then
            if self.flags[id] and lease then values[id]=tostring(lease.multiplier)
            elseif not lease then values[id]=tostring(C.amounts[id].reset) end
        end
        if lease and not self.flags[id] then
            pending_override=true
            values["reason_"..id]=spec.label..": restoration pending; choose the reset value or Disable all to retry."
        end
    end
    self.ready=true
    return true,pending_override and "Player control restoration failed; choose Disable all to retry."
        or self.damage and not self.flags.pbz_damage and "Attack restoration is pending; keep HappyCheats connected."
        or values.reason_pbz_items or values.reason_pbz_reforge
        or "Experimental Phantom Blade Zero trainer connected. Gameplay effects are unverified.",values,self.available
end
function T:_refill(feature)
    if feature=="pbz_health" then return self:_restore_health() end
    local spec=resources[feature]
    local pawn,controller,world,identity=self.pawn,self.controller,self.world,self.identity
    local set=self:_attribute_set(pawn)
    local function owned_now() return set and self:_health_context(pawn,controller,world,set,identity) end
    if not owned_now() or (self:_read("Health",pawn,set) or 0)<=0 then return false end
    local current,maximum=self:_read(spec[1],pawn,set),self:_read(spec[2],pawn,set)
    if current==nil or maximum==nil or maximum<=0 or current>maximum+0.01 or not owned_now() then return false end
    if matching(current,maximum) then return true end
    return self:_write(pawn,spec[1],maximum,set) and owned_now()
        and matching(self:_read(spec[1],pawn,set),maximum) and matching(self:_read(spec[2],pawn,set),maximum) and owned_now()
end

-- Preflight the full group before clearing any buildup. Check the captured
-- player, world and attribute set between writes and never replay a failure.
function T:_buildup(clear)
    local pawn,controller,world,identity=self.pawn,self.controller,self.world,self.identity
    local set=self:_attribute_set(pawn)
    if not set then return false end
    for _,name in ipairs(C.buildup) do
        if self:_read(name,pawn,set)==nil then return false end
    end
    if not clear then return true end
    local function verify()
        return self:_health_context(pawn,controller,world,set,identity) and (self:_read("Health",pawn,set) or 0)>0
    end
    for _,name in ipairs(C.buildup) do
        local value=self:_read(name,pawn,set)
        if not value or not verify() then return false end
        if value>0 and (not self:_write(pawn,name,0,set) or self:_read(name,pawn,set)~=0) then return false end
    end
    return verify()
end

function T:apply(action,enabled,amount)
    -- Legacy multiplier calls and the F10 hotkey supply the wire's zero bit.
    if enabled==false and (action=="pbz_damage" or action=="disable_all") then enabled=nil end
    if not C.actions[action] then return false,"Unknown Phantom Blade Zero control." end
    if C.toggles[action] and (type(enabled)~="boolean" or amount~=nil)
        or not C.toggles[action] and enabled~=nil
        or not C.amounts[action] and amount~=nil then
        return false,"Use this control's explicit toggle or numeric value."
    end
    if action=="disable_all" then return self:disable_all() end
    if Pack.actions[action] and enabled==false then return Pack.apply(self,action,enabled,amount) end
    if action=="pbz_clean_guard" and enabled==false then
        self.flags[action]=false
        return true,"Status suppression off. / 异常抑制已关闭。"
    end
    if overrides[action] and C.cleanup(action,enabled,amount) then
        local restored=self:_restore_override(action)
        return restored,restored and "Player control restored." or "Player control restoration failed; choose Disable all to retry."
    end
    if resources[action] and enabled==false then
        self.flags[action]=false
        if action=="pbz_health" then self.health_fault,self.health_reason,self.health_error=nil,nil,nil end
        return true,"Phantom Blade Zero control disabled."
    end
    if action=="pbz_damage" and amount==1 then
        local ok=self:_restore_damage()
        return ok,ok and "Attack multiplier reset." or "Attack restoration is pending; keep HappyCheats connected."
    end
    local identity=self.identity
    self:refresh()
    if identity=="" or self.identity~=identity then return false,"Phantom Blade Zero session changed; reconnect before trying again." end
    if not self.ready or not self.available[action] then
        return false,(action=="pbz_health" or action=="pbz_heal") and self.health_reason or "This Phantom Blade Zero control is unavailable in the current session."
    end
    if Progression.editors[action] then return Progression.apply(self,action,enabled,amount) end
    if Pack.actions[action] then return Pack.apply(self,action,enabled,amount) end
    if Mobility.actions[action] then return Mobility.apply(self,action,enabled,amount) end
    if action=="pbz_cleanse" or action=="pbz_clean_guard" then
        local ok=self:_buildup(true)
        if enabled then self.flags[action]=ok end
        return ok,ok and "Buildup cleared. / 已清空异常积累。" or "Unable to verify all buildup meters. Check the player."
    end
    if C.refills[action] then
        local ok,message=self:_refill(C.refills[action])
        return ok,ok and "Resource refilled once. / 已单次补满。" or message or "Resource refill could not be verified."
    end
    if overrides[action] then
        return self:_apply_override(action,amount)
    end
    if resources[action] then
        if enabled~=true then return false,"An explicit toggle state is required." end
        if not self:_refill(action) then
            self.flags[action]=false
            return false,action=="pbz_health" and self.health_reason or "Resource refill could not be verified."
        end
        self.flags[action]=true; return true,"Phantom Blade Zero control enabled."
    end
    if action~="pbz_damage" then return false,"Unknown Phantom Blade Zero control." end
    if not finite(amount) or amount%1~=0 or amount<1 or amount>20 then return false,"Choose a whole-number attack multiplier from 1 to 20." end
    if self.flags.pbz_damage and self.damage and self.damage.multiplier==amount then return true,"Attack power multiplier is already applied." end
    if not self:_restore_damage() then return false,"Previous attack restoration is pending." end
    local set=self:_attribute_set(self.pawn)
    if not set then return false,"The player's owned attribute set is unavailable." end
    local original=self:_base(self.pawn,set)
    local current=self:_read("Attack",self.pawn,set)
    if original==nil or original<=0 or not close(current,original) then return false,"Attack modifiers are active or unavailable; multiplier was not applied." end
    local applied=original*amount
    if applied>100000000 then return false,"The requested attack value exceeds the supported range." end
    -- Keep the restoration lease before dispatch: a failed call/readback can still have written.
    self.damage={pawn=self.pawn,world=self.world,set=set,base=original,
        original=current,applied=applied,multiplier=amount}
    local ok=self:_write(self.pawn,"Attack",applied,set)
    if not ok or not close(self:_base(self.pawn,set),original) or not close(self:_read("Attack",self.pawn,set),applied) then
        self:_restore_damage()
        return false,"Attack multiplier could not be verified; restoration will retry while connected."
    end
    self.flags.pbz_damage=true
    return true,"Attack power multiplier applied. Final damage still follows the game's combat rules."
end
function T:tick(reuse_refresh)
    if not reuse_refresh then self:refresh() end
    if self.damage and not self.flags.pbz_damage then self:_restore_damage(true) end
    for id in pairs(overrides) do if self.overrides[id] and not self.flags[id] then self:_restore_override(id,true) end end
    if not self.ready then return end
    Pack.tick(self)
    if self.flags.pbz_clean_guard and not self:_buildup(true) then self.flags.pbz_clean_guard=false end
    for feature in pairs(resources) do
        if self.flags[feature] and (not self.available[feature] or not self:_refill(feature)) then self.flags[feature]=false end
    end
end
function M.new()
    local flags={pbz_damage=false}
    for id in pairs(C.toggles) do flags[id]=false end
    for id in pairs(overrides) do flags[id]=false end
    return setmetatable({identity="",next_discovery=0,available={},ready=false,overrides={},pack_items={},flags=flags},T)
end
return M
