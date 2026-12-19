-- Exercise one-shot editors with real ownership and attribute access from bindings.lua.
local dir="modules/phantom-blade/Scripts/"
local protocol=dofile(dir.."protocol.lua")
local P=protocol.controls.progression
local Bindings=assert(loadfile(dir.."bindings.lua"))(protocol.controls)
PropertyTypes={IntProperty={}}
local next_address=0
local function object()
    next_address=next_address+1
    return {address=next_address,IsValid=function(t) return not t.invalid end,GetAddress=function(t) return t.address end}
end
local function fixture()
    local t=Bindings.new()
    local f={trainer=t,writes=0,
        integers={Coin=400,RemainingDays=60,ConsciousnessDust=25},
        current={Health=100,Level=4,XP=7,Awakening=15,Awakening_Max=120,PowerScore=101,Corrosion=0,Coin=90}}
    t.pawn,t.world,t.controller,t.basic_class,t.local_player_class,t.player_class=object(),object(),object(),object(),object(),object()
    t.identity,t.ready=t.world.address..":"..t.controller.address..":"..t.pawn.address,true
    local pawn,controller,set=t.pawn,t.controller,object()
    f.set=set
    controller.Player=object()
    controller.Player.PlayerController=controller
    function controller.Player:IsA(kind) return kind==t.local_player_class end
    controller.Pawn,pawn.Controller=pawn,controller
    pawn.AttributeSetBase,pawn.world=set,t.world
    function pawn:GetWorld() return self.world end
    f.renewal,f.lookups=object(),0
    StaticFindObject=function(path)
        if path=="/Game/RenewalContent/Prototypes/Character/BP_RenewalPlayer.BP_RenewalPlayer_C" then
            f.lookups=f.lookups+1
            return f.renewal
        end
    end
    function pawn:IsA(kind)
        return kind==t.player_class or (not f.wrong_class and kind==f.renewal)
    end
    function pawn:Reflection()
        if f.reflection_error then error("lookup failure") end
        return {GetProperty=function(_,name)
            local property=object()
            property.invalid=f.missing==name
            function property:IsA(kind)
                assert(self:IsValid())
                return kind==PropertyTypes.IntProperty and f.wrong_type~=name
            end
            return property
        end}
    end
    local function write(dest,key,value)
        f.writes=f.writes+1
        if not f.noop then dest[key]=value end
        if f.after then f.after() end
        if f.setter_error then error("setter threw after write") end
    end
    setmetatable(pawn,{
        __index=function(_,key)
            if f.integers[key]~=nil then
                f.last_integer_read=key
                if f.before_read then f.before_read() end
                return f.integers[key]
            end
        end,
        __newindex=function(_,key,value)
            assert(f.integers[key]~=nil and math.type(value)=="integer")
            write(f.integers,key,value)
        end,
    })
    set.owner=pawn
    function set:GetOuter() return self.owner end
    function set:IsA(kind) return kind==t.basic_class end
    f.base={}
    for key,value in pairs(f.current) do
        f.base[key]=value
        local remote=object()
        function remote:IsMappedToObject() return f.unmapped~=key end
        function remote:IsMappedToProperty() return true end
        set[key]=setmetatable(remote,{
            __index=function(_,member)
                if member=="CurrentValue" then return f.current[key] end
                if member=="BaseValue" then return f.base[key] end
            end,
            __newindex=function(_,member,value)
                assert(member=="CurrentValue","BaseValue must not be changed")
                write(f.current,key,value)
            end,
        })
    end
    return f
end

local controls={
    {"pbz_set_level","Level",999},{"pbz_set_xp","XP",9999999},
    {"pbz_set_awakening","Awakening",120},{"pbz_set_power","PowerScore",0},
    {"pbz_set_corrosion","Corrosion",999999},{"pbz_set_days","RemainingDays",66},
    {"pbz_set_dust","ConsciousnessDust",0},{"pbz_set_coin","Coin",9999999},
}
for _,test in ipairs(controls) do
    local id,field,amount=table.unpack(test)
    local f=fixture()
    local t,spec,values=f.trainer,assert(P.editors[id]),{}
    local dest=spec.blueprint and f.integers or f.current
    local command="schema_version=1\nsession_id=player\nrequest_id="..string.rep("a",32)
        .."\ncreated_utc=10\nenabled=0\naction="..id.."\n"
    assert(not protocol.parse(command,"player",10),"edit must have an amount")
    assert(not protocol.parse(command.."amount="..(spec.max+1),"player",10))
    assert(not protocol.controls.cleanup(id,false,spec.min),"minimum is an edit, never cleanup")
    local edit=assert(protocol.parse(command.."amount="..amount,"player",10))
    assert(edit.amount==amount and not edit.enabled and not protocol.controls.toggles[id])
    P.refresh(t,values)
    assert(t.available[id] and values[id]==tostring(dest[field]),id)
    assert(f.writes==0)
    for _,bad in ipairs({spec.min-1,spec.max+1,1.5,"2",math.huge,0/0}) do
        assert(not P.apply(t,id,nil,bad),id)
    end
    assert(not P.apply(t,id,false,amount))
    assert(not P.apply(t,id,true,amount))
    assert(not P.apply(t,id,nil,nil))
    assert(f.writes==0)
    local base=f.base[field]
    assert(t:apply(edit.action,nil,edit.amount))
    assert(f.writes==1 and dest[field]==amount and f.base[field]==base and f.current.Coin==90,id)
    assert(P.apply(t,id,nil,amount) and f.writes==1)
    local ready,_,observed,available=t:refresh()
    assert(ready and available[id] and observed[id]==tostring(amount) and not t.flags[id])
    dest[field]=5
    t:tick()
    P.refresh(t,values)
    t:disable_all()
    assert(values[id]=="5" and dest[field]==5 and f.writes==1,"no replay or restore")
    assert(f.lookups==1,"no repeated class lookup on stable player")
end

do
    local f=fixture()
    local t=f.trainer
    P.refresh(t,{})
    f.renewal.invalid=true
    P.refresh(t,{})
    P.refresh(t,{})
    assert(f.lookups==2 and not t.available.pbz_set_coin and t.available.pbz_set_power)
    t.identity,f.renewal="replacement",object()
    P.refresh(t,{})
    assert(f.lookups==3 and t.available.pbz_set_coin)
end

local function reject(id,mutate,attempts)
    local f=fixture()
    P.refresh(f.trainer,{})
    mutate(f,f.trainer)
    local success,reason=P.apply(f.trainer,id,nil,80)
    assert(success==false and type(reason)=="string" and #reason>0,id)
    assert(f.writes==(attempts or 0),id)
    return f
end
for _,id in ipairs({"pbz_set_xp","pbz_set_coin"}) do
    reject(id,function(_,t) t.identity="" end)
    reject(id,function(_,t) t.controller.Pawn=object() end)
    reject(id,function(f) f.set.owner=object() end)
    reject(id,function(f) f.current.Health=0 end)
    reject(id,function(f) f.noop=true end,1)
    reject(id,function(f) f.setter_error=true end,1)
    reject(id,function(f,t) f.after=function() t.pawn.world=object() end end,1)
end
reject("pbz_set_xp",function(f) f.unmapped="XP" end)
reject("pbz_set_xp",function(f) f.base.XP=0/0 end)
reject("pbz_set_xp",function(f) f.after=function() f.base.XP=19 end end,1)
reject("pbz_set_awakening",function(f) f.current.Awakening_Max=79 end)
reject("pbz_set_awakening",function(f) f.current.Awakening_Max=nil end)
reject("pbz_set_coin",function(f) f.wrong_class=true end)
reject("pbz_set_coin",function(f) f.integers.Coin=2.5 end)
reject("pbz_set_coin",function(f) f.reflection_error=true end)
reject("pbz_set_coin",function(f,t) f.before_read=function() t.controller.Pawn=object() end end)
for _,failure in ipairs({"missing","wrong_type"}) do
    local f=reject("pbz_set_coin",function(f) f.last_integer_read=nil; f[failure]="Coin" end)
    assert(f.last_integer_read==nil,"do not index a missing or different property")
    local values={pbz_set_coin="10"}
    f.current.Corrosion=3.5
    P.refresh(f.trainer,values)
    assert(not f.trainer.available.pbz_set_coin and not values.pbz_set_coin)
    assert(f.trainer.available.pbz_set_dust and f.trainer.available.pbz_set_xp)
    assert(f.trainer.available.pbz_set_corrosion and not values.pbz_set_corrosion)
end
print("PASS Phantom Blade progression: eight bounded one-shot editors, ownership, type and exact readback checks")
