-- Real position actions with mocked UE4SS exact-path UFunctions, no game or save files.
local total=0
local function equal(a,b)
    total=total+1
    assert(a==b,("Expected %s, got %s"):format(tostring(b),tostring(a)))
end
local serial=0
local function object()
    serial=serial+1
    local o={address=serial}
    function o:GetAddress() return self.address end
    function o:IsValid() return not self.gone end
    function o:GetOuter() return self.outer end
    function o:IsA(class) return self.class==class end
    return o
end
local ACTOR="/Script/Engine.Actor"
local PAWN="/Script/Engine.Pawn"
local MOVEMENT="/Script/Engine.CharacterMovementComponent"
local FUNCTION="/Script/CoreUObject.Function"
local function fixture()
    local f={calls=0,queries=0,position={X=50,Y=100,Z=200},angle={pitch=0,Yaw=90,Roll=0},health=50}
    local registry={[ACTOR]=object(),[PAWN]=object(),[MOVEMENT]=object(),[FUNCTION]=object()}
    local pawn,controller,world,set,movement=object(),object(),object(),object(),object()
    local t={pawn=pawn,controller=controller,world=world,identity="first",ready=true,available={}}
    pawn.CharacterMovement,pawn.CapsuleComponent=movement,object()
    pawn.RootComponent=pawn.CapsuleComponent
    movement.class,movement.CharacterOwner,movement.outer=registry[MOVEMENT],pawn,pawn
    movement.MovementMode,movement.WalkableFloorZ=1,0.71
    function t:_attribute_set(p) if p==pawn then return set end end
    function t:_health_context(p,c,w,s,id)
        return p==self.pawn and c==self.controller and w==self.world and s==set and id==self.identity and not f.replaced
    end
    function t:_read(field,p,s) assert(field=="Health" and p==pawn and s==set); return f.health end
    local function bind(path,name,context,work)
        local fn=object()
        fn.class,fn.outer=registry[FUNCTION],registry[path]
        registry[path..":"..name]=setmetatable(fn,{__call=function(_,receiver,...)
            equal(receiver,context)
            return work(...)
        end})
    end
    bind(PAWN,"IsMoveInputIgnored",pawn,function() return f.blocked==true end)
    bind(ACTOR,"K2_GetActorLocation",pawn,function() return f.position end)
    bind(ACTOR,"K2_GetActorRotation",pawn,function() return f.angle end)
    bind(MOVEMENT,"K2_FindFloor",movement,function(where,out)
        f.queries=f.queries+1
        out.FloorDist=2
        out.HitResult={ImpactNormal={Z=0.95},Time=0.075,PenetrationDepth=0}
        if f.probe then f.probe(out,where) end
    end)
    bind(ACTOR,"K2_TeleportTo",pawn,function(where,rotation)
        f.calls=f.calls+1
        equal(rotation.pitch,f.angle.pitch)
        equal(rotation.Yaw,f.angle.Yaw)
        if f.teleport then return f.teleport(where) end
        f.position=where
        return true
    end)
    local env=setmetatable({StaticFindObject=function(path) return registry[path] end},{__index=_G})
    local m=assert(loadfile("modules/phantom-blade/Scripts/mobility.lua","t",env))()
    m.refresh(t)
    for id in pairs(m.actions) do equal(t.available[id],true) end
    f.t,f.registry,f.movement,f.api=t,registry,movement,m
    function f:request(action,expected,...)
        local ok,message=m.apply(t,"pbz_"..action,...)
        equal(ok,expected)
        assert(type(message)=="string" and #message>0)
        return message
    end
    return f
end

-- Both slots hold independent coordinate copies. The current facing survives a return.
local f=fixture()
f:request("return_1",false)
f:request("undo",false)
f:request("save_1",true)
f.position.X=700
f:request("save_2",true)
f:request("return_2",false) -- already here
equal(f.calls,0)
f:request("return_1",true)
equal(f.position.X,50)
f:request("undo",true)
equal(f.position.X,700)
f:request("undo",false)
f:request("return_1",true)
f:request("return_2",true)
equal(f.position.X,700)
equal(f.calls,4)
f:request("forward",true)
assert(math.abs(f.position.X-700)<0.001)
equal(f.position.Y,400)
equal(f.position.Z,200)
f:request("undo",true)
equal(f.position.Y,100)
f.api.reset(f.t)
f.api.refresh(f.t)
f:request("return_2",false)
f:request("save_1",true)
f:request("forward",true)
f.t.identity="second"
f.api.refresh(f.t)
f:request("return_1",false)
f:request("undo",false)
equal(f.calls,7)

local function refuses(prepare)
    local g=fixture()
    prepare(g)
    g:request("forward",false)
    equal(g.calls,0)
end
refuses(function(g) g.t.ready=false end)
refuses(function(g) g.health=0 end)
refuses(function(g) g.blocked=true end)
refuses(function(g) g.movement.MovementMode=3 end)
refuses(function(g) g.movement.outer=object() end)
refuses(function(g) g.t.pawn.RootComponent=object() end)
refuses(function(g) g.registry[ACTOR..":K2_TeleportTo"]=nil end)
refuses(function(g) g.registry[ACTOR..":K2_TeleportTo"].outer=object() end)
refuses(function(g) g.registry[MOVEMENT..":K2_FindFloor"].class=object() end)
refuses(function(g) g.position.X=0/0 end)
refuses(function(g) g.angle.Yaw=math.huge end)
refuses(function(g) g.angle.Pitch=0 end) -- ambiguous FName casing
refuses(function(g) g.probe=function(out) out.HitResult=nil end end)
refuses(function(g) g.probe=function(out) out.HitResult.ImpactNormal.Z=0.32 end end)
refuses(function(g) g.probe=function(out) out.HitResult.Time=1 end end)
refuses(function(g) g.probe=function(out) out.HitResult.PenetrationDepth=1 end end)
refuses(function(g) g.probe=function(out) out.FloorDist=50 end end)
refuses(function(g) g.probe=function() g.blocked=true end end)
refuses(function(g) g.probe=function() g.t.world=object() end end)
refuses(function(g) g.probe=function() g.t.controller=object() end end)
refuses(function(g) g.probe=function() g.t.pawn.CharacterMovement=object() end end)
refuses(function(g) g.probe=function() g.health=0 end end)
refuses(function(g) g.probe=function() g.api.reset(g.t) end end)
f=fixture()
f:request("forward",false,true)
f:request("forward",false,nil,50)
f:request("save_3",false)
equal(f.queries,0)

-- No success or implicit return on a rejected, uncertain or unobserved movement.
for _,handler in ipairs({
    function() return false end,
    function() return true end,
    function(g,where) g.position=where; error("native fault") end,
    function(g,where) g.position=where; g.replaced=true; return true end,
    function(g,where) g.position=where; g.position.Z=0; return true end,
}) do
    local g=fixture()
    g.teleport=function(where) return handler(g,where) end
    g:request("forward",false)
    g.replaced=nil
    g:request("undo",false)
    equal(g.calls,1)
end
f=fixture()
f.movement.MovementMode=2
f.teleport=function(where)
    f:request("forward",false)
    f.position=where
    return true
end
f:request("forward",true)
equal(f.calls,1)

-- Test the production parser and binding dispatcher, including rejection of any
-- attempt to encode a position action as a restorable toggle or a value.
local protocol=dofile("modules/phantom-blade/Scripts/protocol.lua")
f=fixture()
protocol.controls.mobility=f.api
local bindings=assert(loadfile("modules/phantom-blade/Scripts/bindings.lua"))(protocol.controls).new()
function f.t:refresh() f.api.refresh(self) end
for id in pairs(f.api.actions) do
    local wire="schema_version=1\nsession_id=first\nrequest_id=0123456789abcdef0123456789abcdef\ncreated_utc=50\naction="..id.."\nenabled="
    local parsed=assert(protocol.parse(wire.."0","first",50))
    equal(parsed.action,id)
    equal(protocol.controls.toggles[id],nil)
    equal(protocol.controls.amounts[id],nil)
    equal(protocol.parse(wire.."0","second",50),nil)
    equal(protocol.parse(wire.."1","first",50),nil)
    equal(protocol.parse(wire.."0\namount=1","first",50),nil)
    equal(bindings.apply(f.t,id,true,nil),false)
    equal(bindings.apply(f.t,id,nil,1),false)
end
equal(bindings.apply(f.t,"pbz_save_1"),true)
equal(bindings.apply(f.t,"pbz_forward"),true)
equal(bindings.apply(f.t,"pbz_return_1"),true)
equal(f.calls,2)
equal(f.position.Y,100)
print("PASS Phantom Blade mobility: "..total.." fixture checks")
