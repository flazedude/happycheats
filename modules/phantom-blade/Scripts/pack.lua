-- Refills through the current world's PBZBackPackSubsystem.
local M={actions={pbz_refill_medicine=true,pbz_refill_ammo=true}}
local INFO="/Script/ProjectPBZ.PBZInventoryInfo"
-- Exact row names only. Travel and reforging are independently opt-in.
local talismans={
    pbz_items={item_traversing=true},
    pbz_reforge={return_weapon_1=true,return_shaqiweapon_1=true},
}
local CLASS="/Script/ProjectPBZ.PBZBackPackSubsystem"
local DEFAULT="/Script/ProjectPBZ.Default__PBZBackPackSubsystem"
local methods={
    pbz_medicine={"GetCurrentMedicineNum","AddMedicineAmount"},
    pbz_ammo={"GetCurrentShaqiWeaponBulletNum","RestoreShaqiWeaponBullet"},
}
for kind in pairs(talismans) do methods[kind]={"GetUsePropAmount"} end
for kind in pairs(methods) do M.actions[kind]=true end
local labels={pbz_medicine="Medicine / 药品",pbz_ammo="Sha-Chi ammo / 杀气武器弹药",
    pbz_items="Traversal Talisman / 穿行符",pbz_reforge="Reforge talismans / 逆炼符与消退符"}
local function require_target(ok,message)
    if not ok then error({message=message},0) end
end
local function valid(o) return o and o:IsValid()==true end
local function same(a,b)
    if not valid(a) or not valid(b) then return false end
    local address=a:GetAddress()
    return address~=nil and address~=0 and address==b:GetAddress()
end
local function resolve(self,path)
    local cache=self.pack_api
    if not cache then cache={}; self.pack_api=cache end
    if not valid(cache[path]) then
        -- Missing reflection metadata must not trigger a global search every frame.
        local now=os.time()
        self.pack_missing=self.pack_missing or {}
        if self.pack_missing[path]~=now then
            self.pack_missing[path]=now
            cache[path]=StaticFindObject(path)
            if valid(cache[path]) then self.pack_missing[path]=nil end
        end
        require_target(valid(cache[path]),"Backpack API unavailable. / 背包接口不可用。")
    end
    return cache[path]
end
local function api(self,kind)
    local class=resolve(self,CLASS)
    local default=resolve(self,DEFAULT)
    local function_class=resolve(self,"/Script/CoreUObject.Function")
    require_target(default:IsA(class),"Invalid backpack default object. / 背包默认对象无效。")
    local function method(name)
        local fn=resolve(self,CLASS..":"..name)
        require_target(fn:IsA(function_class) and same(fn:GetOuter(),class),"Invalid backpack method / 背包方法无效 "..name)
        return fn
    end
    -- The game spells this reflected method "Subsytem".
    return class,default,method("GetBackPackSubsytemByContextObject"),
        method(methods[kind][1]),talismans[kind] and resolve(self,INFO) or method(methods[kind][2])
end
local function count(n)
    return type(n)=="number" and n>=0 and n<=1000000 and n%1==0
end
local function current_pack(self,kind)
    local class,default,lookup,get,refill=api(self,kind)
    local pawn,controller,world,identity=self.pawn,self.controller,self.world,self.identity
    local set=self:_attribute_set(pawn)
    local pack
    local function check()
        require_target(self.ready and set and self:_health_context(pawn,controller,world,set,identity)
            and (self:_read("Health",pawn,set) or 0)>0,"Living player unavailable. / 存活玩家不可用。")
        local current=lookup(default,pawn)
        require_target(valid(current) and current:IsA(class) and same(current:GetOuter(),world)
            and (not pack or same(current,pack)),"Player backpack changed or unavailable. / 玩家背包已变化或不可用。")
        require_target(self:_health_context(pawn,controller,world,set,identity),"Player changed during lookup. / 玩家已变化。")
        pack=current
    end
    check()
    return pack,check,get,refill
end
local function medicine(self)
    local pack,check,get,add=current_pack(self,"pbz_medicine")
    local function amounts(item)
        -- UE4SS stores scalar out parameters under their reflected names.
        local out={}
        local ok=get(pack,item,out,out,out)
        local current,maximum
        for key,n in pairs(out) do
            if key:lower()=="currentnum" then current=n end
            if key:lower()=="maxnum" then maximum=n end
        end
        require_target(ok==true and count(current) and count(maximum) and maximum>0 and current<=maximum,
            "Cannot read equipped medicine uses. / 无法读取已装备药品的次数。")
        return current,maximum
    end
    local slots,seen={},{}
    for _,field in ipairs({"BottomMedicineID","TopMedicineID"}) do
        local item=pack[field]
        local name=item:ToString():lower()
        if name~="none" and name~="" and not seen[name] then
            seen[name]=true
            local current,maximum=amounts(item)
            slots[#slots+1]={field=field,item=item,name=name,current=current,maximum=maximum}
        end
    end
    require_target(#slots>0,"Equip a medicine before refilling. / 请先装备药品。")
    for _,slot in ipairs(slots) do
        if slot.current<slot.maximum then
            local current,maximum=amounts(slot.item)
            check()
            require_target(pack[slot.field]:ToString():lower()==slot.name and current==slot.current and maximum==slot.maximum,
                "Equipped medicine changed. / 已装备药品发生变化。")
            require_target(add(pack,slot.item,maximum-current)==true,"Medicine refill rejected. / 补充药品被拒绝。")
            check()
            local after,capacity=amounts(slot.item)
            require_target(pack[slot.field]:ToString():lower()==slot.name and capacity==maximum and after==maximum,
                "Medicine refill could not be verified. / 无法确认药品补充结果。")
        end
    end
    check()
    return "Equipped medicine uses full. / 已补满装备药品次数。"
end
local function ammunition(self,manual)
    local pack,check,get,restore=current_pack(self,"pbz_ammo")
    local slot=pack.CurrentShaqiWeaponIndex
    local function equipped()
        local weapons=pack.ShaqiWeapons
        -- This loader can grow a TArray on out-of-bounds reads. Check length
        -- before converting the zero-based game slot into a Lua index.
        if not count(slot) or slot~=pack.CurrentShaqiWeaponIndex or slot>=#weapons then return nil end
        local name=weapons[slot+1]:ToString():lower()
        if name~="" and name~="none" then return name end
    end
    local weapon=equipped()
    require_target(weapon,"Equip a Sha-Chi weapon first. / 请先装备杀气武器。")
    local before=get(pack)
    require_target(count(before),"Cannot read Sha-Chi ammunition. / 无法读取杀气武器弹药。")
    local previous=self.pack_ammo
    -- There is no exposed ammo cap. Track the last observation for this slot,
    -- and call the game's restore only on demand, on depletion or on a drop.
    if manual or before==0 or previous and same(pack,previous.pack) and previous.slot==slot
        and previous.weapon==weapon and before<previous.amount then
        check()
        require_target(get(pack)==before,"Sha-Chi ammunition changed. / 杀气武器弹药已变化。")
        check()
        require_target(equipped()==weapon,"Sha-Chi weapon changed. / 杀气武器已变化。")
        restore(pack)
        check()
        local after=get(pack)
        require_target(count(after) and after>before,
            "No ammo gain confirmed. Check the weapon and its capacity. / 未确认弹药增加，请检查武器及容量。")
        before=after
    end
    check()
    require_target(equipped()==weapon,"Sha-Chi weapon changed. / 杀气武器已变化。")
    self.pack_ammo={pack=pack,slot=slot,weapon=weapon,amount=before}
    return manual and "Sha-Chi ammo increased. / 已补充杀气武器弹药。"
        or "Watching equipped weapon for ammo use. / 已开启杀气武器弹药补充。"
end
-- UE4SS passes remote key/value parameters. Finish iteration before calling
-- game functions or writing. Never keep a remote map/entry view across ticks.
local function inventory(pack,kind)
    local map=pack.Inventories
    require_target(valid(map) and #map<=10000,"Cannot read inventory. / 无法读取背包。")
    local matched={}
    map:ForEach(function(key,value)
        local name=key:get():ToString():lower()
        if talismans[kind][name] then
            require_target(not matched[name],"Duplicate item ID. / 道具编号重复。")
            matched[name]=value:get()
        end
    end)
    return matched
end
local function maintain(self,kind)
    local pack,check,get,class=current_pack(self,kind)
    local changed="Inventory changed. Check your items and retry. / 背包已变化，请检查道具后重试。"
    local function owned(info,name)
        return valid(info) and info:IsA(class) and same(info:GetOuter(),pack)
            and info.ItemID:ToString():lower()==name
    end
    local state=self.pack_items[kind]
    if not state then
        state={pack=pack,identity=self.identity,slots={}}
        for name,info in pairs(inventory(pack,kind)) do
            require_target(owned(info,name) and count(info.CurrentAmount),changed)
            if info.CurrentAmount>0 then
                state.slots[name]={info=info,id=info.ItemID,amount=info.CurrentAmount}
            end
        end
        require_target(next(state.slots),"Obtain at least one first. / 请先获得至少一张。")
    end
    require_target(state.identity==self.identity and same(pack,state.pack),changed)
    local pending={}
    for name,slot in pairs(state.slots) do
        local amount=get(pack,slot.id)
        check()
        require_target(owned(slot.info,name) and count(amount) and amount==slot.info.CurrentAmount
            and amount>0 and amount>=slot.amount-1,changed)
        -- Keep a spare before a final use can trigger travel and unload this
        -- world. Pickups raise the baseline. Never carry it across a load.
        slot.amount=math.max(2,slot.amount,amount)
        if amount<slot.amount then pending[name]=amount end
    end
    for name,before in pairs(pending) do
        local slot=state.slots[name]
        local info=slot.info
        require_target(get(pack,slot.id)==before,changed)
        check()
        require_target(same(inventory(pack,kind)[name],info) and owned(info,name)
            and info.CurrentAmount==before,changed)
        local history=info.HasMaxAmount
        require_target(count(history),changed)
        -- Adding loot also updates acquisition history and the current cycle.
        -- Only replace one use on the same stack, then ask the game to verify.
        info.CurrentAmount=slot.amount
        check()
        local after=get(pack,slot.id)
        check()
        require_target(after==slot.amount and same(inventory(pack,kind)[name],info)
            and owned(info,name) and info.CurrentAmount==after and info.HasMaxAmount==history,
            "Refill unconfirmed. Check your stack before use. / 未确认补充结果，请先核对数量。")
    end
    self.pack_items[kind]=state
    return labels[kind].." · Keeping a spare. / 已保留备用道具。"
end
local function clear(self,kind)
    self.flags[kind]=false
    if kind=="pbz_ammo" then self.pack_ammo=nil end
    if talismans[kind] then self.pack_items[kind]=nil end
end
local function run(self,kind,manual)
    local ok,message
    if talismans[kind] then ok,message=pcall(maintain,self,kind)
    else ok,message=pcall(kind=="pbz_medicine" and medicine or ammunition,self,manual) end
    if not ok then
        clear(self,kind)
        local detail=type(message)=="table" and message.message
        message=labels[kind].." · "..(detail or "Refill failed. Check your inventory. / 补充失败，请检查背包。")
    end
    self.pack_faults=self.pack_faults or {}
    self.pack_faults[kind]=not ok and message or nil
    return ok,message
end
function M.refresh(self,values)
    -- Metadata only. Opening the menu must never invoke a game function.
    for kind in pairs(methods) do
        local available=pcall(api,self,kind)
        self.available[kind]=available
        if values and self.pack_faults then values["reason_"..kind]=self.pack_faults[kind] end
    end
    self.available.pbz_refill_medicine=self.available.pbz_medicine
    self.available.pbz_refill_ammo=self.available.pbz_ammo
end
function M.apply(self,action,enabled,amount)
    local manual=not methods[action]
    if not M.actions[action] or amount~=nil or manual and enabled~=nil or not manual and type(enabled)~="boolean" then
        return false,"Invalid backpack command. / 背包指令无效。"
    end
    local kind=manual and (action=="pbz_refill_medicine" and "pbz_medicine" or "pbz_ammo") or action
    if enabled==false then
        clear(self,kind)
        if self.pack_faults then self.pack_faults[kind]=nil end
        return true,labels[kind].." · Off / 已关闭"
    end
    local ok,message=run(self,kind,manual)
    if ok and not manual then self.flags[kind]=true end
    if kind=="pbz_ammo" and not self.flags[kind] then self.pack_ammo=nil end
    return ok,message
end
function M.tick(self)
    for kind in pairs(methods) do if self.flags[kind] then run(self,kind,false) end end
end
function M.reset(self)
    for kind in pairs(methods) do self.flags[kind]=false end
    self.pack_ammo,self.pack_faults,self.pack_items=nil,nil,{}
end
return M
