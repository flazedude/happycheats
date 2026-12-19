-- Session-local, explicit one-shots only. See docs/phantom-blade-mobility-evidence.md.
local M={actions={pbz_save_1=true,pbz_save_2=true,pbz_return_1=true,pbz_return_2=true,pbz_forward=true,pbz_undo=true}}
local saves={pbz_save_1=1,pbz_save_2=2}
local returns={pbz_return_1=1,pbz_return_2=2}
local ACTOR="/Script/Engine.Actor"
local MOVEMENT="/Script/Engine.CharacterMovementComponent"

function M.reset(self) self.positions=nil end

function M.refresh(self)
    if not self.positions or self.positions.identity~=self.identity then
        self.positions={identity=self.identity}
    end
    -- Defer all engine calls to the click. An empty slot has its own actionable error.
    for id in pairs(M.actions) do self.available[id]=true end
end

local function valid(o) return o and o:IsValid()==true end
local function same(a,b)
    if not valid(a) or not valid(b) then return false end
    local address=a:GetAddress()
    return address~=nil and address~=0 and address==b:GetAddress()
end
local function require_target(ok,message)
    if not ok then error({message=message},0) end
end
local function resolve(owner,name)
    local class=StaticFindObject(owner)
    local kind=StaticFindObject("/Script/CoreUObject.Function")
    local fn=StaticFindObject(owner..":"..name)
    require_target(valid(class) and valid(kind) and valid(fn) and fn:IsA(kind) and same(fn:GetOuter(),class),
        "Movement function unavailable / 移动函数不可用 "..name)
    return fn
end

local function bounded(n,limit) return type(n)=="number" and n>=-limit and n<=limit end
-- UE4SS uses the actual FName casing for table keys in both directions.
local function triple(value,required,limit)
    local result,keys={},{}
    if type(value)~="table" then return nil end
    for key,n in pairs(value) do
        local axis=type(key)=="string" and key:lower()
        if required[axis] then
            if keys[axis] or not bounded(n,limit) then return nil end
            keys[axis],result[key]=key,n
        end
    end
    for axis in pairs(required) do if not keys[axis] then return nil end end
    return result,keys
end
local function position(get,pawn)
    local v,k=triple(get(pawn),{x=true,y=true,z=true},100000000)
    require_target(v,"Player position unavailable. / 无法读取玩家位置。")
    return {x=v[k.x],y=v[k.y],z=v[k.z]},k
end
local function distance_sq(a,b)
    return (a.x-b.x)^2+(a.y-b.y)^2+(a.z-b.z)^2
end
local function member(t,key)
    if type(t)~="table" then return nil end
    for name,value in pairs(t) do
        if type(name)=="string" and name:lower()==key then return value end
    end
end
local function supported(movement,destination)
    local floor={}
    resolve(MOVEMENT,"K2_FindFloor")(movement,destination,floor)
    -- The loader's local table conversion does not mask packed booleans.
    -- Require a non-penetrating sweep hit with a sufficiently flat surface.
    local hit=member(floor,"hitresult")
    local z=member(member(hit,"impactnormal"),"z")
    local time,dist=member(hit,"time"),member(floor,"floordist")
    local slope=movement.WalkableFloorZ
    return bounded(time,1) and time>0 and time<1
        and member(hit,"penetrationdepth")==0 and bounded(dist,30) and dist>=0
        and bounded(slope,1) and slope>0 and bounded(z,1.0001) and z>=slope
end

local function dispatch(self,action)
    local pawn,controller,world,identity=self.pawn,self.controller,self.world,self.identity
    local slots=self.positions
    local set=self:_attribute_set(pawn)
    local function owned()
        return self.ready and slots and self.positions==slots and slots.identity==identity
            and self:_health_context(pawn,controller,world,set,identity)
            and (self:_read("Health",pawn,set) or 0)>0
    end
    local changed="Player or world changed. / 玩家或场景已变化。"
    require_target(owned(),changed)
    local movement,capsule=pawn.CharacterMovement,pawn.CapsuleComponent
    local class=StaticFindObject(MOVEMENT)
    local function check()
        require_target(owned() and valid(class) and same(pawn.CharacterMovement,movement)
            and movement:IsA(class) and same(movement:GetOuter(),pawn) and same(movement.CharacterOwner,pawn)
            and same(pawn.RootComponent,capsule) and same(pawn.CapsuleComponent,capsule),changed)
    end
    local blocked=resolve("/Script/Engine.Pawn","IsMoveInputIgnored")
    local function grounded()
        check()
        local enabled=blocked(pawn)==false
        check()
        local mode=movement.MovementMode
        require_target(enabled and (mode==1 or mode==2),
            "Stand on the ground with movement enabled. / 请在可自由移动时站在地面上。")
    end
    grounded()
    local get=resolve(ACTOR,"K2_GetActorLocation")
    local origin,keys=position(get,pawn)
    check()
    if saves[action] then
        slots[saves[action]]=origin
        return "Position saved for this session. / 已在本次会话保存位置。"
    end
    local destination
    if returns[action] then
        destination=slots[returns[action]]
        require_target(destination,"Save this slot first. / 请先保存此位置。")
    elseif action=="pbz_undo" then
        destination=slots.undo
        require_target(destination,"No confirmed teleport to undo. / 没有可撤销的传送。")
    end
    local orientation,k=triple(resolve(ACTOR,"K2_GetActorRotation")(pawn),{pitch=true,yaw=true,roll=true},360000)
    require_target(orientation,"Player facing unavailable. / 无法读取玩家朝向。")
    if action=="pbz_forward" then
        local yaw=math.rad(orientation[k.yaw])
        destination={x=origin.x+300*math.cos(yaw),y=origin.y+300*math.sin(yaw),z=origin.z}
    end
    require_target(bounded(destination.x,100000000) and bounded(destination.y,100000000)
        and bounded(destination.z,100000000),"Destination out of range. / 目标位置超出范围。")
    require_target(distance_sq(origin,destination)>25^2,"Already at that position. / 已在目标位置。")
    local target={[keys.x]=destination.x,[keys.y]=destination.y,[keys.z]=destination.z}
    check()
    require_target(supported(movement,target),"No nearby walkable floor at destination. / 目标位置没有可行走的地面。")
    local teleport=resolve(ACTOR,"K2_TeleportTo")
    grounded()
    -- Never replay an uncertain move, including an undo. Only a verified move creates a new undo.
    slots.undo=nil
    local accepted=teleport(pawn,target,orientation)
    require_target(accepted==true,"Teleport rejected or unconfirmed. / 传送被拒绝或未确认。")
    check()
    local observed=position(get,pawn)
    check()
    require_target(distance_sq(observed,destination)<=25^2 and distance_sq(origin,observed)>1,
        "Teleport position unconfirmed. / 无法确认传送位置。")
    if action~="pbz_undo" then slots.undo=origin end
    return "Teleport position confirmed. / 已确认传送位置。"
end

function M.apply(self,action,enabled,amount)
    if not M.actions[action] or enabled~=nil or amount~=nil then
        return false,"Use a position action without values. / 位置操作不接受参数。"
    end
    if self.moving then return false,"Teleport in progress. / 正在传送。" end
    self.moving=true
    local ok,message=pcall(dispatch,self,action)
    self.moving=nil
    if ok then return true,message end
    -- Only display our own errors. Never include a native path or traceback.
    local detail=type(message)=="table" and message.message
    return false,detail or "Position action failed. Check your location. / 位置操作失败，请检查当前位置。"
end
return M
