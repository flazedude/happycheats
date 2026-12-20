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
    local info_class=object()
    paths["/Script/ProjectPBZ.PBZInventoryInfo"]=info_class
    local map=object()
    bag.Inventories=map
    t.stacks={}; t.writes=0; t.scans=0
    function map:ForEach(visit)
        t.scans=t.scans+1
        t.iterating=true
        for name,info in pairs(t.stacks) do
            visit({get=function() return item(name) end},{get=function() return info end})
        end
        t.iterating=false
    end
    function t:stack(name,amount)
        local info=object(info_class,bag)
        info.id=name
        info.HasMaxAmount=amount
        info.amount=amount
        self.stacks[name:lower()]=info
        return setmetatable(info,{
            __index=function(x,key)
                if key=="CurrentAmount" then return x.amount end
                if key=="ItemID" then return item(x.id) end
            end,
            __newindex=function(x,key,value)
                assert(key=="CurrentAmount" and not t.iterating and value==x.amount+1)
                t.writes=t.writes+1
                if not t.noop then x.amount=value end
                if t.after_write then t.after_write(x) end
            end,
        })
    end
    t.get_item=method("GetUsePropAmount",function(context,id)
        assert(context==t.bag and not t.iterating)
        local info=t.stacks[id:ToString():lower()]
        if t.on_item then t.on_item(info) end
        return t.override or (info and info.amount or 0)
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

-- Only the original, positive stacks for the requested talismans are eligible.
t,p=fixture()
local travel=t:stack("Item_Traversing",1)
local weapon=t:stack("Return_Weapon_1",1)
local phantom=t:stack("Return_ShaqiWeapon_1",4)
local unrelated=t:stack("Item_Traversing_1",1)
p.refresh(t,{})
p.tick(t)
assert(t.calls==0 and t.scans==0 and t.writes==0)
assert(not p.apply(t,"pbz_items",nil) and not p.apply(t,"pbz_reforge",true,1))
assert(p.apply(t,"pbz_items",true))
assert(travel.amount==2 and travel.HasMaxAmount==1 and t.writes==1 and weapon.amount==1)
local scans=t.scans
for _=1,10 do p.tick(t) end
assert(t.scans==scans and t.writes==1)
for _=1,8 do
    travel.amount=1
    p.tick(t)
    assert(travel.amount==2 and travel.HasMaxAmount==1)
end
travel.amount=7; p.tick(t)
travel.amount=6; p.tick(t)
assert(travel.amount==7 and t.writes==10)
assert(p.apply(t,"pbz_reforge",true) and weapon.amount==2 and phantom.amount==4)
assert(p.apply(t,"pbz_items",false))
travel.amount=6; weapon.amount=1; phantom.amount=3
p.tick(t)
assert(travel.amount==6 and weapon.amount==2 and phantom.amount==4 and unrelated.amount==1)
p.reset(t)
weapon.amount=1; p.tick(t)
assert(weapon.amount==1 and not t.flags.pbz_reforge and next(t.pack_items)==nil)
-- Re-enable against a new inventory after travel, discarding the old count.
t.identity="new"
travel=t:stack("Item_Traversing",1)
assert(p.apply(t,"pbz_items",true) and travel.amount==2)
t.ready=false
assert(p.apply(t,"pbz_items",false) and not t.pack_items.pbz_items)

t,p=fixture()
t:stack("Item_Traversing_2",1)
assert(not p.apply(t,"pbz_items",true))
t:stack("Item_Traversing",0)
assert(not p.apply(t,"pbz_items",true) and t.writes==0)
t:stack("Return_Weapon_1",0)
local only=t:stack("Return_ShaqiWeapon_1",1)
assert(p.apply(t,"pbz_reforge",true) and only.amount==2 and t.writes==1)
t.get_item.outer=object()
p.refresh(t,{})
assert(not t.available.pbz_items and not t.available.pbz_reforge and t.available.pbz_medicine)

for _,change in ipairs({
    function(x,i) i.outer=object() end,
    function(x,i) i.class=object() end,
    function(x,i) i.valid=false end,
    function(x,i) i.id="Quest" end,
    function(x,i) i.amount=1.5 end,
    function(x,i) i.amount=-1 end,
    function(x,i) i.amount=0/0 end,
    function(x,i) i.HasMaxAmount=-1 end,
    function(x) x.bag.Inventories.valid=false end,
    function(x) x.health=0 end,
    function(x) x.override=2 end,
    function(x) x.on_item=function() x.identity="changed" end end,
    function(x) x.on_item=function() x:stack("Item_Traversing",1) end end,
    function(x) x.on_item=function() x.bag=object(x.bag.class,x.world) end end,
}) do
    t,p=fixture()
    change(t,t:stack("Item_Traversing",1))
    assert(not p.apply(t,"pbz_items",true) and t.writes==0 and not t.flags.pbz_items)
end
for _,failure in ipairs({
    function(x) x.noop=true end,
    function(x) x.after_write=function(i) i.HasMaxAmount=20 end end,
    function(x) x.after_write=function() x.world=object() end end,
    function(x) x.after_write=function() x.override=1 end end,
    function(x) x.after_write=function() error("unknown result") end end,
}) do
    t,p=fixture()
    travel=t:stack("Item_Traversing",2)
    assert(p.apply(t,"pbz_items",true) and t.writes==0)
    assert(p.apply(t,"pbz_medicine",true))
    failure(t)
    travel.amount=1
    p.tick(t)
    local values={}
    p.refresh(t,values)
    assert(not t.flags.pbz_items and values.reason_pbz_items)
    for _=1,5 do p.tick(t) end
    assert(t.writes==1)
    assert(p.apply(t,"pbz_items",false) and not t.pack_faults.pbz_items)
end
for _,change in ipairs({
    function(x,i) i.amount=0 end,
    function(x,i) i.amount=2 end,
    function(x,i) x.identity="changed" end,
    function(x,i) x:stack("Item_Traversing",3) end,
}) do
    t,p=fixture()
    travel=t:stack("Item_Traversing",4)
    assert(p.apply(t,"pbz_items",true))
    travel.amount=3
    change(t,travel)
    p.tick(t)
    assert(not t.flags.pbz_items and t.writes==0)
end
print("PASS Phantom Blade independent traversal and reforge talisman fixtures")
