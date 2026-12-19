-- The fixture models UE4SS's explicit UFunction context and named scalar outs.
local CLASS="/Script/ProjectPBZ.PBZBackPackSubsystem"
local DEFAULT="/Script/ProjectPBZ.Default__PBZBackPackSubsystem"
local function object(class,outer)
    local value={class=class,outer=outer,valid=true}
    function value:GetAddress() return self end
    function value:IsValid() return self.valid end
    function value:GetOuter() return self.outer end
    function value:IsA(expected) return self.class==expected end
    return value
end
local function item(id,current,max)
    return {current=current,max=max,ToString=function() return id end}
end
local function fresh_name(object,field)
    -- Consecutive reads of a reflected FName create independent wrappers.
    local value=object[field]
    object[field]=nil
    setmetatable(object,{__index=function(_,key)
        if key==field then return setmetatable({},{__index=value,__newindex=value,
            __eq=function() error("FName wrapper equality is unreliable") end}) end
    end})
end
local function fixture()
    local class,fn_class,world=object(),object(),object()
    local default,bag=object(class),object(class,world)
    bag.BottomMedicineID=item("Herb",1,5)
    bag.TopMedicineID=item("None")
    bag.CurrentShaqiWeaponIndex=0
    bag.ShaqiWeapons={item("Blade"),item("Bow")}
    local t={world=world,pawn=object(),controller=object(),identity="a",ready=true,set=object(),
        available={},flags={},health=20,ammo=4,calls=0,adds=0,restores=0,bag=bag}
    function t:_attribute_set(pawn) return pawn==self.pawn and self.set or nil end
    function t:_health_context(pawn,controller,w,set,id)
        return self.pawn==pawn and self.controller==controller and w==self.world and set==self.set and self.identity==id
    end
    function t:_read(name,pawn,set)
        assert(name=="Health" and pawn==self.pawn and set==self.set)
        return self.health
    end
    local paths={[CLASS]=class,[DEFAULT]=default,["/Script/CoreUObject.Function"]=fn_class}
    local function method(name,body)
        local fn=object(fn_class,class)
        paths[CLASS..":"..name]=fn
        setmetatable(fn,{__call=function(_,context,...)
            t.calls=t.calls+1
            return body(context,...)
        end})
        return fn
    end
    method("GetBackPackSubsytemByContextObject",function(context,pawn)
        assert(context==default and pawn==t.pawn)
        return t.bag
    end)
    method("GetCurrentMedicineNum",function(context,medicine,a,b,c)
        assert(context==t.bag)
        if t.on_read then t.on_read() end
        a.CurrentNum,b.MaxNum,c.DisplayTime=medicine.current,medicine.max,7
        return true
    end)
    t.add=method("AddMedicineAmount",function(context,medicine,amount)
        assert(context==t.bag and amount>0 and amount==medicine.max-medicine.current)
        t.adds=t.adds+1
        if not t.noop then medicine.current=medicine.current+amount end
        if t.on_add then t.on_add() end
        return not t.rejected
    end)
    method("GetCurrentShaqiWeaponBulletNum",function(context)
        assert(context==t.bag)
        if t.on_ammo then t.on_ammo() end
        return t.ammo
    end)
    method("RestoreShaqiWeaponBullet",function(context,...)
        assert(context==t.bag and select("#",...)==0)
        t.restores=t.restores+1
        if not t.noop then t.ammo=9 end
        if t.on_restore then t.on_restore() end
    end)
    local env=setmetatable({StaticFindObject=function(path) return paths[path] end},{__index=_G})
    local pack=assert(loadfile("modules/phantom-blade/Scripts/pack.lua","t",env))()
    pack.reset(t)
    return t,pack
end

local t,p=fixture()
p.refresh(t,{})
for id in pairs(p.actions) do assert(t.available[id]) end
p.tick(t)
assert(not p.apply(t,"pbz_refill_medicine",true))
assert(not p.apply(t,"pbz_medicine",nil))
assert(not p.apply(t,"pbz_ammo",true,2))
assert(not p.apply(t,"pbz_refill_ammo",nil,1))
assert(t.calls==0)
t.add.outer=object()
p.refresh(t,{})
assert(not t.available.pbz_medicine and t.available.pbz_ammo)
assert(not p.apply(t,"pbz_refill_medicine") and t.calls==0)

t,p=fixture()
local herb=t.bag.BottomMedicineID
fresh_name(t.bag,"BottomMedicineID")
t.bag.TopMedicineID=item("Tonic",0,3)
assert(p.apply(t,"pbz_refill_medicine"))
assert(t.adds==2 and herb.current==5 and t.bag.TopMedicineID.current==3)
herb.current=1
p.tick(t)
assert(herb.current==1 and not t.flags.pbz_medicine)
t.bag.TopMedicineID=herb
assert(p.apply(t,"pbz_medicine",true))
p.tick(t)
assert(t.adds==3 and t.flags.pbz_medicine)
herb.current=2
p.tick(t)
assert(t.adds==4 and herb.current==5)
t.ready=false
assert(p.apply(t,"pbz_medicine",false))
herb.current=1
p.tick(t)
assert(t.adds==4 and not t.flags.pbz_medicine)

for _,change in ipairs({
    function(x) x.health=0 end,
    function(x) x.bag.outer=object() end,
    function(x) x.bag.class=object() end,
    function(x) x.bag.TopMedicineID=item("Unknown",-1,5) end,
    function(x) x.bag.BottomMedicineID=item("None") end,
    function(x) x.bag.BottomMedicineID.current=6 end,
    function(x) x.bag.BottomMedicineID.current=0/0 end,
    function(x) x.on_read=function() x.identity="b" end end,
    function(x) x.on_read=function() x.bag.BottomMedicineID=item("Other",1,5) end end,
    function(x) x.on_read=function() x.bag=object(x.bag.class,x.world) end end,
}) do
    t,p=fixture()
    change(t)
    assert(not p.apply(t,"pbz_medicine",true))
    assert(t.adds==0 and not t.flags.pbz_medicine)
end
for _,failure in ipairs({
    function(x) x.noop=true end,
    function(x) x.rejected=true end,
    function(x) x.on_add=function() x.world=object() end end,
    function(x) x.on_add=function() error("unconfirmed") end end,
}) do
    t,p=fixture()
    t.bag.BottomMedicineID.current=5
    assert(p.apply(t,"pbz_medicine",true) and t.adds==0)
    failure(t)
    t.bag.BottomMedicineID.current=3
    p.tick(t)
    local values={}
    p.refresh(t,values)
    assert(not t.flags.pbz_medicine and values.reason_pbz_medicine)
    t.bag.BottomMedicineID.current=2
    p.tick(t)
    assert(t.adds==1)
end

t,p=fixture()
assert(p.apply(t,"pbz_refill_ammo") and t.ammo==9 and t.restores==1)
t.ammo=2
p.tick(t)
assert(not t.flags.pbz_ammo and t.ammo==2)
assert(p.apply(t,"pbz_ammo",true))
p.tick(t)
assert(t.restores==1)
t.bag.ShaqiWeapons[1]=item("Claw")
t.ammo=1
p.tick(t)
assert(t.restores==1)
t.ammo=4
p.tick(t)
t.bag.CurrentShaqiWeaponIndex=1
t.ammo=1
p.tick(t)
assert(t.restores==1)
t.ammo=0
p.tick(t)
assert(t.restores==2 and t.ammo==9)
t.ammo=4
p.tick(t)
assert(t.restores==3 and t.ammo==9)
assert(p.apply(t,"pbz_ammo",false))
t.ammo=0
p.tick(t)
assert(t.restores==3)
assert(p.apply(t,"pbz_ammo",true) and t.restores==4)
p.reset(t)
t.ammo=1
p.tick(t)
assert(t.restores==4 and not t.flags.pbz_ammo and not t.pack_ammo)

t,p=fixture()
t.on_ammo=function() t.controller=object() end
assert(not p.apply(t,"pbz_refill_ammo") and t.restores==0)
t,p=fixture()
t.on_ammo=function() t.bag.ShaqiWeapons[1]=item("Other") end
assert(not p.apply(t,"pbz_refill_ammo") and t.restores==0)
t,p=fixture()
local indexed=false
t.bag.ShaqiWeapons=setmetatable({},{__index=function() indexed=true end})
assert(not p.apply(t,"pbz_refill_ammo") and not indexed and t.restores==0)
for _,failure in ipairs({
    function(x) x.noop=true end,
    function(x) x.on_restore=function() x.bag.CurrentShaqiWeaponIndex=2 end end,
    function(x) x.on_restore=function() error("unconfirmed") end end,
}) do
    t,p=fixture()
    failure(t)
    t.ammo=0
    assert(not p.apply(t,"pbz_ammo",true))
    t.ammo=0
    for _=1,5 do p.tick(t) end
    assert(t.restores==1 and not t.flags.pbz_ammo)
end
print("PASS Phantom Blade equipped medicine and weapon ammunition fixtures")
