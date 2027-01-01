-- Execute actual bindings at mocked reflected-UObject boundaries. These fixtures
-- validate trainer decisions, not native loader compatibility or gameplay effects.
local checks, failures, next_address = 0, 0, 100
local function equal(actual, expected, label)
    checks = checks + 1
    assert(actual == expected, (label or "Mismatch") .. ": " .. tostring(actual) .. " ~= " .. tostring(expected))
end
local function object()
    next_address = next_address + 1
    local value = {valid=true,address=next_address}
    function value:IsValid() return self.valid end
    function value:GetAddress() return self.address end
    return value
end
local paths = {
    player="/Script/ProjectPBZ.PBZCharacter_Player",
    local_player="/Script/Engine.LocalPlayer",
    basic="/Script/CharacterBasics.BasicAttributeSet",
    health_library="/Script/ProjectPBZ.PBZRestoreQueryLibrary",
    health_default="/Script/ProjectPBZ.Default__PBZRestoreQueryLibrary",
    health_restore="/Script/ProjectPBZ.PBZRestoreQueryLibrary:ResetHealthToMax",
    function_class="/Script/CoreUObject.Function",
}
local function make_player(class, world)
    local f=class.fixture
    local pawn, controller, set, local_player = object(), object(), object(), object()
    pawn.base = {Health=50,Health_Max=100,Shachi=20,Shachi_Max=80,Attack=100,ShachiRegen=10}
    pawn.authoritative_health=50; pawn.health_notifications=0
    pawn.values = {}
    for key,value in pairs(pawn.base) do pawn.values[key] = value end
    pawn.Controller, pawn.world = controller, world
    pawn.AttributeSetBase=set; set.owner=pawn
    controller.Player, controller.Pawn = local_player, pawn
    local_player.PlayerController=controller
    function local_player:IsA(wanted) return wanted==f.local_class and self.correct_class~=false end
    function pawn:IsA(wanted) return wanted == class and self.correct_class ~= false end
    function pawn:GetWorld() return self.world end
    function set:IsA(wanted) return wanted==f.basic and self.correct_class~=false end
    function set:GetOuter() return self.owner end
    local movement=object()
    movement.owner=pawn
    function movement:IsA(wanted) return wanted==f.movement_class and self.correct_class~=false end
    function movement:GetOuter() return self.owner end
    pawn.CharacterMovement=movement
    local function properties(target,values)
        target.properties=values
        setmetatable(target,{
            __index=function(_,key)
                if f.property_read_error==key then error("fixture property read failed") end
                return values[key]
            end,
            __newindex=function(_,key,value)
                if values[key]==nil then rawset(target,key,value); return end
                f.property_writes=(f.property_writes or 0)+1
                if f.property_write_error==key then error("fixture property setter failed") end
                if f.property_noop~=key then values[key]=value end
                if f.after_property_write then f.after_property_write(target,key,value) end
            end,
        })
    end
    properties(pawn,{bCanBeDamaged=true,CustomTimeDilation=1})
    properties(movement,{MaxWalkSpeed=600,JumpZVelocity=420,GravityScale=1})
    setmetatable(set,{__index=function(_,name)
        if pawn.base[name]==nil or f.missing_data[name] then return nil end
        f.data_reads=f.data_reads+1
        -- This models only the demonstrated remote-property LuaUScriptStruct
        -- boundary. It does not fake a native MakeAttribute return or FieldPath.
        local remote={}
        return setmetatable(remote,{
            __index=function(_,field)
                if field=="IsValid" then return function() return set.valid and not f.invalid_data[name] end end
                if field=="IsMappedToObject" then return function() return not f.unmapped_object[name] end end
                if field=="IsMappedToProperty" then return function() return not f.unmapped_property[name] end end
                if field=="CurrentValue" then
                    if f.read_errors[name] then error("fixture current read failed") end
                    return pawn.values[name]
                end
                if field=="BaseValue" then
                    if f.base_errors[name] then error("fixture base read failed") end
                    if f.base_missing then return nil end
                    return pawn.base[name]
                end
                error("Unexpected struct member: "..field)
            end,
            __newindex=function(_,field,value)
                equal(field,"CurrentValue","Only remote CurrentValue may be written")
                assert(name~="Health","Health must use the native restore API, never a raw reflected write")
                if f.setter_error==name then error("fixture setter rejected operation") end
                f.writes[#f.writes+1]={pawn=pawn,set=set,key=name,value=value,base=pawn.base[name]}
                if f.noop~=name then pawn.values[name]=value end
                if f.after_write then f.after_write(pawn,name,value) end
            end,
        })
    end})
    return pawn, controller
end
local function fixture(metrics)
    local f = {writes={},native_calls={},missing={},read_errors={},base_errors={},scans=0,finds={},now=1000,
        data_reads=0,missing_data={},invalid_data={},unmapped_object={},unmapped_property={}}
    f.class, f.local_class, f.basic, f.world, f.movement_class = object(), object(), object(), object(), object()
    f.class.fixture=f
    f.pawn, f.controller = make_player(f.class, f.world)
    f.controllers, f.attrs = {f.controller}, f.pawn.values
    f.health_library,f.health_default,f.health_restore,f.function_class=object(),object(),object(),object()
    function f.health_default:IsA(wanted) return wanted==f.health_library and self.correct_class~=false end
    function f.health_restore:IsA(wanted) return wanted==f.function_class and self.correct_class~=false end
    function f.health_restore:GetOuter()
        if f.api_probe then f.api_probe() end
        return self.owner or f.health_library
    end
    setmetatable(f.health_default,{__index=function(_,name)
        if name=="ResetHealthToMax" then error("Per-object reflected function member lookup is broken") end
    end})
    setmetatable(f.health_restore,{__call=function(_,context,target)
        f.native_calls[#f.native_calls+1]={context=context,target=target}
        equal(context,f.health_default,"Unbound UFunction receives its explicit CDO context")
        equal(target,f.pawn,"Native health restore receives only the validated local pawn")
        if f.native_error then error(f.native_error) end
        if f.native_result==false then return false end
        if f.native_mode~="noop" then
            local maximum=target.values.Health_Max
            if f.native_mode~="current_only" then target.base.Health=maximum end
            if f.native_mode~="base_only" then target.values.Health=maximum end
            target.authoritative_health=maximum; target.health_notifications=target.health_notifications+1
        end
        if f.after_native then f.after_native(target) end
        return f.native_after_result~=false
    end})
    f.objects = {[paths.player]=f.class,[paths.local_player]=f.local_class,[paths.basic]=f.basic,
        ["/Script/Engine.CharacterMovementComponent"]=f.movement_class,
        [paths.health_library]=f.health_library,[paths.health_default]=f.health_default,
        [paths.health_restore]=f.health_restore,[paths.function_class]=f.function_class}
    local env = setmetatable({
        os={time=function() return f.now end},
        StaticFindObject=function(path)
            assert(f.objects[path]~=nil,"Unexpected native helper or object lookup")
            f.finds[path] = (f.finds[path] or 0) + 1
            if f.find_error then error(f.find_error) end
            if not f.missing[path] then return f.objects[path] end
        end,
        FindAllOf=function(class)
            f.scans = f.scans + 1
            assert(class=="PlayerController", "Unexpected broad object scan")
            if f.scan_error then error(type(f.scan_error)=="string" and f.scan_error or "fixture player discovery failed") end
            return f.controllers
        end,
    },{__index=_G})
    if metrics then
        -- Instrument only these bindings, leaving the runtime and fixtures alone.
        env.table=setmetatable({pack=function(...)
            metrics.packs=metrics.packs+1
            return table.pack(...)
        end},{__index=table})
        env.pcall=function(fn,...)
            if not metrics.seen[fn] then
                metrics.seen[fn]=true
                metrics.callbacks=metrics.callbacks+1
            end
            return pcall(fn,...)
        end
    end
    f.trainer = assert(loadfile("modules/phantom-blade/Scripts/bindings.lua","t",env))().new()
    return f
end
local function ready(f)
    local is_ready, message, values, available = f.trainer:refresh()
    equal(is_ready, true, "Ready local player: "..tostring(message))
    return values, available
end
local function test(name, body)
    local ok, reason = xpcall(body, debug.traceback)
    if ok then print("PASS Phantom Blade binding: "..name)
    else failures=failures+1; print("FAIL Phantom Blade binding: "..name.."\n"..reason) end
end

test("talisman toggles accept Off before the first player session",function()
    local f=fixture()
    for _,id in ipairs({"pbz_items","pbz_reforge"}) do
        equal(f.trainer:apply(id,false),true)
        equal(f.trainer:enabled()[id],false)
    end
    equal(#f.writes,0)
    equal(#f.native_calls,0)
end)

test("read-only startup and idle refresh never enable a cheat", function()
    local f=fixture()
    equal(#f.writes,0,"Constructing bindings is inert")
    equal(#f.native_calls,0,"Constructing bindings never invokes health restoration")
    local values,available=ready(f)
    equal(tonumber(values.pbz_health),50); equal(tonumber(values.pbz_stamina),20)
    for _,id in ipairs({"pbz_health","pbz_stamina","pbz_damage"}) do equal(available[id],true,id.." availability") end
    for _=1,5 do f.trainer:tick() end
    equal(#f.writes,0)
    equal(#f.native_calls,0,"Idle refresh never invokes health restoration")
    local flags=f.trainer:enabled(); flags.pbz_health=true
    equal(f.trainer:enabled().pbz_health,false,"Returned flags cannot mutate trainer")
end)

test("idle polling reuses protected read functions without packing method arguments",function()
    local metrics={packs=0,callbacks=0,seen={}}
    local f=fixture(metrics)
    ready(f)
    local scans,callbacks=f.scans,metrics.callbacks
    assert(callbacks>0,"Fixture did not observe protected calls")
    metrics.packs=0
    for i=1,10 do
        f.attrs.Shachi=i
        local values=ready(f)
        equal(tonumber(values.pbz_stamina),i,"Every poll still reads the current value")
        f.trainer:tick(true)
    end
    equal(metrics.packs,0,"No temporary argument tables")
    equal(metrics.callbacks,callbacks,"No new protected-call closures per idle poll")
    equal(f.scans,scans,"No extra global searches")
    equal(#f.writes,0); equal(#f.native_calls,0)
end)

for _,spec in ipairs({{"pbz_health","Health","Health_Max"},{"pbz_stamina","Shachi","Shachi_Max"}}) do
    test(spec[1].." follows current capacity and explicit off",function()
        local f=fixture(); ready(f)
        equal(f.trainer:apply(spec[1],true),true)
        equal(f.attrs[spec[2]],f.attrs[spec[3]])
        equal(f.pawn.base[spec[2]],spec[2]=="Health" and 100 or 20,"Health uses the canonical base setter; stamina retains its existing path")
        equal(f.trainer:enabled()[spec[1]],true)
        f.attrs[spec[2]]=1; f.attrs[spec[3]]=120
        f.trainer:tick(); equal(f.attrs[spec[2]],120,"Refill follows capacity changes")
        local count=#f.writes+#f.native_calls; f.trainer:tick()
        equal(#f.writes+#f.native_calls,count,"No redundant full-resource writes")
        equal(f.trainer:apply(spec[1],false),true)
        f.attrs[spec[2]]=1; f.trainer:tick()
        equal(f.attrs[spec[2]],1); equal(#f.writes+#f.native_calls,count)
    end)
end

test("native health restores depleted base even when raw current already looks full",function()
    local f=fixture(); f.attrs.Health=100; f.pawn.base.Health=15; f.pawn.authoritative_health=15
    ready(f); equal(f.trainer:apply("pbz_health",true),true)
    equal(#f.native_calls,1); equal(#f.writes,0)
    equal(f.pawn.base.Health,100); equal(f.attrs.Health,100)
    equal(f.pawn.authoritative_health,100,"Canonical setter reaches the modeled gameplay aggregator")
    equal(f.pawn.health_notifications,1,"Canonical setter emits modeled gameplay change notification")
    f.attrs.Health=70; f.pawn.base.Health=70; f.pawn.authoritative_health=70
    f.trainer:tick()
    equal(#f.native_calls,2); equal(f.pawn.authoritative_health,100)
    equal(f.pawn.health_notifications,2)
    f.trainer:tick(); equal(#f.native_calls,2,"Both base/current full avoids redundant native calls")
    f.trainer:disable_all(); f.attrs.Health=20; f.pawn.base.Health=20; f.pawn.authoritative_health=20
    f.trainer:tick(); equal(#f.native_calls,2); equal(f.pawn.authoritative_health,20)
end)

test("missing or invalid health API disables only health and can recover without auto activation",function()
    for _,change in ipairs({
        function(f) f.missing[paths.health_library]=true end,
        function(f) f.missing[paths.health_default]=true end,
        function(f) f.missing[paths.health_restore]=true end,
        function(f) f.missing[paths.function_class]=true end,
        function(f) f.health_default.correct_class=false end,
        function(f) f.health_restore.correct_class=false end,
        function(f) f.health_restore.owner=object() end,
    }) do
        local f=fixture(); change(f)
        local values,available=ready(f)
        equal(available.pbz_health,false); equal(available.pbz_stamina,true); equal(available.pbz_damage,true)
        equal(values.reason_pbz_health,"Phantom Blade Zero health restore API is unavailable.")
        equal(f.trainer:apply("pbz_health",true),false); equal(#f.native_calls,0)
        equal(f.trainer:apply("pbz_stamina",true),true); equal(f.attrs.Shachi,80)
    end
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_health",true),true)
    f.health_restore.valid=false; f.missing[paths.health_restore]=true
    f.attrs.Health=40; f.pawn.base.Health=40; f.pawn.authoritative_health=40
    f.trainer:tick(); equal(f.trainer:enabled().pbz_health,false); equal(#f.native_calls,1)
    f.health_restore.valid=true; f.missing[paths.health_restore]=nil
    local values,available=ready(f)
    equal(available.pbz_health,true); equal(values.reason_pbz_health,nil)
    f.trainer:tick(); equal(#f.native_calls,1); equal(f.pawn.authoritative_health,40)
    equal(f.trainer:apply("pbz_health",true),true); equal(f.pawn.authoritative_health,100)
end)

test("invalid or defeated health base cannot be resurrected behind full raw current",function()
    for _,base in ipairs({0,-1,0/0,math.huge,100000001}) do
        local f=fixture(); f.attrs.Health=100; f.pawn.base.Health=base
        local values,available=ready(f)
        equal(available.pbz_health,false); equal(available.pbz_stamina,true)
        equal(values.reason_pbz_health,base==0 and "Phantom Blade Zero health restore requires a living player."
            or "Phantom Blade Zero health values are unavailable.")
        equal(f.trainer:apply("pbz_health",true),false); equal(#f.native_calls,0); equal(#f.writes,0)
    end
    local f=fixture(); f.base_errors.Health=true
    local _,available=ready(f); equal(available.pbz_health,false); equal(available.pbz_damage,true)
    equal(f.trainer:apply("pbz_health",true),false); equal(#f.native_calls,0)
end)

test("health requires native true and independently confirmed base/current values",function()
    for _,case in ipairs({
        {"noop","Phantom Blade Zero health restore could not be verified. Choose Disable all before retrying."},
        {"current_only","Phantom Blade Zero health restore could not be verified. Choose Disable all before retrying."},
        {"base_only","Phantom Blade Zero health restore could not be verified. Choose Disable all before retrying."},
        {"false","Phantom Blade Zero health restore was rejected. Choose Disable all before retrying."},
        {"error","Phantom Blade Zero health restore call failed. Choose Disable all before retrying."},
    }) do
        local f=fixture(); ready(f)
        if case[1]=="false" then f.native_result=false
        elseif case[1]=="error" then f.native_error="fixture native failure\n\t\0"..string.rep("x",500)
        else f.native_mode=case[1] end
        local ok,message=f.trainer:apply("pbz_health",true)
        equal(ok,false); equal(message,case[2]); equal(f.trainer:enabled().pbz_health,false)
        local values,available=ready(f)
        equal(available.pbz_health,false); equal(available.pbz_stamina,true); equal(available.pbz_damage,true)
        equal(values.reason_pbz_health,case[2]); equal(#f.native_calls,1); equal(#f.writes,0)
        equal(#values.diagnostic_pbz_health_error<=160,true)
        equal(values.diagnostic_pbz_health_error:find("[%z\1-\31\127]"),nil)
        for _=1,3 do f.trainer:tick() end
        equal(f.trainer:apply("pbz_health",true),false); equal(#f.native_calls,1,"Uncertain native call never retries in the same session")
    end
end)

test("explicit off and Disable all clear a health fault without retrying native writes",function()
    for _,action in ipairs({"pbz_health","disable_all"}) do
        local f=fixture(); ready(f); f.native_result=false
        equal(f.trainer:apply("pbz_health",true),false); equal(#f.native_calls,1)
        f.native_result=nil
        equal(f.trainer:apply(action,false),true); equal(#f.native_calls,1)
        local values,available=ready(f)
        equal(values.reason_pbz_health,nil); equal(available.pbz_health,true)
        equal(f.trainer:enabled().pbz_health,false)
        f.trainer:tick(); equal(#f.native_calls,1,"Clearing a fault never silently enables healing")
        equal(f.trainer:apply("pbz_health",true),true); equal(#f.native_calls,2)
        equal(f.pawn.authoritative_health,100)
    end
end)

test("native false or error after applying health does not roll back or retry",function()
    for _,throws in ipairs({false,true}) do
        local f=fixture(); ready(f)
        if throws then f.after_native=function() error("native result unavailable after mutation") end
        else f.native_after_result=false end
        equal(f.trainer:apply("pbz_health",true),false)
        equal(f.pawn.base.Health,100); equal(f.attrs.Health,100); equal(f.pawn.authoritative_health,100)
        equal(f.pawn.health_notifications,1); equal(#f.writes,0)
        f.after_native=nil; f.native_after_result=nil
        for _=1,3 do f.trainer:tick() end
        equal(f.trainer:apply("pbz_health",true),false); equal(#f.native_calls,1)
        equal(f.trainer:apply("pbz_health",false),true); equal(#f.native_calls,1,"Turning off does not undo real healing")
    end
end)

test("a running native health failure turns off and remains visible without tick retries",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_health",true),true)
    f.attrs.Health=10; f.pawn.base.Health=10; f.pawn.authoritative_health=10; f.native_after_result=false
    f.trainer:tick()
    equal(f.trainer:enabled().pbz_health,false); equal(#f.native_calls,2)
    equal(f.pawn.authoritative_health,100,"The failed result can still follow an applied native change")
    local values,available=ready(f)
    equal(available.pbz_health,false)
    equal(values.reason_pbz_health,"Phantom Blade Zero health restore was rejected. Choose Disable all before retrying.")
    f.trainer:tick(); equal(#f.native_calls,2)
end)

test("health call revalidates the target after API resolution and before native dispatch",function()
    for _,change in ipairs({
        function(f) f.controller.Pawn=object() end,
        function(f) f.pawn.Controller=object() end,
        function(f) f.pawn.world=object() end,
        function(f) f.pawn.AttributeSetBase.owner=object() end,
        function(f) f.trainer.identity="changed-during-call-preparation" end,
    }) do
        local f=fixture(); ready(f); local probes=0
        f.api_probe=function() probes=probes+1; if probes==2 then change(f) end end
        local ok,message=f.trainer:apply("pbz_health",true)
        equal(ok,false); equal(message,"Phantom Blade Zero health restore target changed.")
        equal(#f.native_calls,0); equal(#f.writes,0); equal(f.pawn.authoritative_health,50)
    end
end)

test("health readback loss and target changes after native execution remain unconfirmed",function()
    for _,change in ipairs({
        function(f) f.base_errors.Health=true end,
        function(f) f.read_errors.Health=true end,
        function(f) f.attrs.Health_Max=200 end,
        function(f) f.attrs.Health_Max=0.005; f.attrs.Health=0; f.pawn.base.Health=0 end,
        function(f) f.controller.Pawn=object() end,
        function(f) f.pawn.world=object() end,
        function(f) f.pawn.AttributeSetBase.owner=object() end,
    }) do
        local f=fixture(); ready(f); f.after_native=function() change(f) end
        equal(f.trainer:apply("pbz_health",true),false)
        equal(f.trainer:enabled().pbz_health,false); equal(#f.native_calls,1); equal(#f.writes,0)
        equal(f.pawn.authoritative_health,100,"Unconfirmed real healing is not rolled back")
    end
end)

test("new gameplay session clears a failed health call without carrying its toggle",function()
    local f=fixture(); ready(f); f.native_result=false
    equal(f.trainer:apply("pbz_health",true),false); equal(#f.native_calls,1)
    local old=f.pawn; old.Controller=nil; f.now=f.now+1
    f.pawn,f.controller=make_player(f.class,object()); f.controllers={f.controller}; f.attrs=f.pawn.values
    f.native_result=nil
    local values,available=ready(f)
    equal(available.pbz_health,true); equal(values.reason_pbz_health,nil)
    equal(f.trainer:enabled().pbz_health,false); f.trainer:tick(); equal(#f.native_calls,1)
    equal(f.trainer:apply("pbz_health",true),true); equal(#f.native_calls,2)
    equal(f.native_calls[2].target,f.pawn); equal(old.authoritative_health,50)
end)

test("unowned, wrong-class, invalid and ambiguous pawns cannot receive writes",function()
    for _,change in ipairs({
        function(f) f.controller.Player=nil end,
        function(f) f.controller.Player.valid=false end,
        function(f) f.controller.Player.correct_class=false end,
        function(f) f.controller.Player.PlayerController=object() end,
        function(f) f.controller.Pawn=nil end,
        function(f) f.pawn.Controller=object() end,
        function(f) f.pawn.correct_class=false end,
        function(f) f.pawn.valid=false end,
        function(f) f.pawn.world=nil end,
        function(f) f.scan_error=true end,
        function(f) local _,other=make_player(f.class,f.world); f.controllers[2]=other end,
    }) do
        local f=fixture(); change(f)
        equal(f.trainer:refresh(),false)
        equal(f.trainer:apply("pbz_health",true),false)
        equal(f.trainer:apply("pbz_damage",false,2),false)
        equal(#f.writes,0)
    end
    local f=fixture(); local foreign,controller=make_player(f.class,f.world)
    controller.Player.correct_class=false; f.controllers={controller,f.controller}
    ready(f); equal(f.trainer:apply("pbz_health",true),true)
    equal(foreign.values.Health,50,"Foreign pawn unchanged"); equal(f.attrs.Health,100)
end)

test("cached ownership revalidates and irrelevant controllers do not reject a local player",function()
    local f=fixture(); ready(f); local scans=f.scans
    for _=1,20 do f.trainer:refresh(); f.trainer:tick(true) end
    equal(f.scans,scans,"Valid cached possession avoids repeated global scans")
    f.controller.Player.correct_class=false; equal(f.trainer:refresh(),false)
    equal(f.trainer:apply("pbz_health",true),false); equal(#f.writes,0)
    f=fixture(); f.controllers={}
    for i=1,32 do
        local _,controller=make_player(f.class,f.world)
        controller.Player.correct_class=false; f.controllers[i]=controller
    end
    f.controllers[33]=f.controller
    ready(f); equal(f.trainer:apply("pbz_health",true),true)
    equal(f.attrs.Health,100)
    for i=1,32 do equal(f.controllers[i].Pawn.values.Health,50,"Remote player is untouched") end
end)

test("reflected ownership works without redundant native getter calls",function()
    local f=fixture(); ready(f)
    local function forbidden() error("Redundant native getter must not be called") end
    f.controller.IsLocalController=forbidden; f.controller.K2_GetPawn=forbidden
    f.pawn.IsPlayerControlled=forbidden; f.pawn.GetController=forbidden
    ready(f); equal(f.trainer:apply("pbz_stamina",true),true)
    equal(f.attrs.Shachi,80)
end)

test("cached reflected possession is checked before every refill",function()
    for _,change in ipairs({
        function(f) f.controller.Player=nil end,
        function(f) f.controller.Player.PlayerController=object() end,
        function(f) f.controller.Pawn=object() end,
        function(f) f.pawn.Controller=object() end,
    }) do
        local f=fixture(); ready(f); equal(f.trainer:apply("pbz_stamina",true),true)
        f.attrs.Shachi=3; local count=#f.writes
        change(f); f.trainer:tick()
        equal(f.trainer.ready,false); equal(f.trainer:enabled().pbz_stamina,false)
        equal(f.attrs.Shachi,3); equal(#f.writes,count,"Changed ownership cannot receive a cached refill")
    end
end)

local function fail_property(object,name)
    object[name]=nil
    setmetatable(object,{__index=function(_,key)
        if key==name then error("fixture "..name.." property read failed") end
    end})
end

test("failed player detection names its stage and preserves it while throttled",function()
    for _,case in ipairs({
        {function(f) f.missing[paths.player]=true end,"Player class is unavailable"},
        {function(f) f.missing[paths.local_player]=true end,"Local-player class is unavailable"},
        {function(f) f.find_error="fixture class lookup failed" end,"Player class is unavailable"},
        {function(f) f.controllers=nil end,"Player controller is unavailable"},
        {function(f) f.controllers={} end,"Player controller is unavailable"},
        {function(f) f.scan_error=true end,"Player-controller discovery failed"},
        {function(f) fail_property(f.controller,"Pawn") end,"Controlled-pawn lookup failed"},
        {function(f) f.controller.Pawn=nil end,"Controlled player is unavailable"},
        {function(f) fail_property(f.controller,"Player") end,"Local-player lookup failed"},
        {function(f) f.controller.Player=nil end,"Local player is unavailable"},
        {function(f) f.controller.Player.correct_class=false end,"Controller does not belong to a local player"},
        {function(f) f.controller.Player.IsA=function() error("fixture local class check") end end,"Local-player class check failed"},
        {function(f) fail_property(f.controller.Player,"PlayerController") end,"Local-player controller lookup failed"},
        {function(f) f.controller.Player.PlayerController=object() end,"Local player does not own this controller"},
        {function(f) fail_property(f.pawn,"Controller") end,"Player-controller lookup failed"},
        {function(f) f.pawn.Controller=object() end,"Player ownership does not match the controller"},
        {function(f) f.pawn.IsA=function() error("fixture class check") end end,"Player-class check failed"},
        {function(f) f.pawn.correct_class=false end,"Controlled pawn is not the Phantom Blade Zero player class"},
        {function(f) f.pawn.GetWorld=function() error("fixture world lookup") end end,"Player-world lookup failed"},
        {function(f) f.pawn.world=nil end,"Player world is unavailable"},
        {function(f) local _,second=make_player(f.class,f.world); f.controllers[2]=second end,"More than one locally controlled"},
    }) do
        local f=fixture(); case[1](f)
        local available,message,values=f.trainer:refresh()
        equal(available,false)
        equal(message:find("Phantom Blade Zero player detection: ",1,true),1)
        equal(message:find(case[2],1,true)~=nil,true,message)
        equal(message:sub(-1),"."); equal(#message<=160,true,"Status remains a short sentence")
        equal(message:find("fixture",1,true),nil,"Runtime errors cannot become status text")
        local scans=f.scans
        local again,repeated,repeated_values=f.trainer:refresh()
        equal(again,false); equal(repeated,message,"Throttled discovery retains the exact failed stage")
        equal(repeated_values.pbz_discovery,values.pbz_discovery,"Throttling retains the detailed diagnostic")
        equal(f.scans,scans); equal(#f.writes,0)
    end
end)

test("cached ownership failure explains the pause and later detection recovers",function()
    local f=fixture(); ready(f)
    f.controller.Player.correct_class=false
    local available,message=f.trainer:refresh()
    equal(available,false); equal(message:find("Controller does not belong to a local player",1,true)~=nil,true)
    f.controller.Player.correct_class=true; f.now=f.now+1
    ready(f)
    equal(f.trainer.discovery_reason,nil,"Successful detection clears stale failure details")
    equal(f.trainer.discovery_detail,nil)
    equal(#f.writes,0)
end)

test("player-detection API errors are bounded printable diagnostics",function()
    local f=fixture(); f.scan_error="failed\n\t\0"..string.rep("x",1000)
    local _,message,values=f.trainer:refresh()
    equal(message,"Phantom Blade Zero player detection: Player-controller discovery failed.")
    equal(values.pbz_discovery:find("[%z\1-\31\127]"),nil,"Diagnostics cannot inject control characters")
    equal(#values.pbz_discovery<=160,true,"Runtime details are bounded separately from status")
    equal(values.pbz_discovery:sub(-3),"...")
    f=fixture(); f.pawn.GetWorld=function() error(setmetatable({},{__tostring=function() error("unprintable") end})) end
    local _,unprintable,details=f.trainer:refresh()
    equal(unprintable,"Phantom Blade Zero player detection: Player-world lookup failed.")
    equal(details.pbz_discovery,"unprintable error")
    equal(#f.writes,0)
end)

test("death cannot be reversed by a previously enabled refill",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_health",true),true)
    f.attrs.Health=0; local count=#f.writes; local native_count=#f.native_calls
    f.trainer:tick(); equal(f.trainer:enabled().pbz_health,false)
    equal(f.attrs.Health,0); equal(#f.writes,count,"Dead pawn is never refilled")
    equal(#f.native_calls,native_count,"Dead pawn never reaches the native health setter")
    equal(f.trainer:apply("pbz_health",true),false)
    f.attrs.Health=20; f.trainer:tick()
    equal(f.attrs.Health,20); equal(f.trainer:enabled().pbz_health,false,"Recovery needs explicit activation")
end)

test("player transition rejects stale mutation and clears old toggles",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_stamina",true),true)
    local previous,old=f.trainer:session_key(),f.pawn
    old.Controller=nil; f.now=f.now+1
    f.pawn,f.controller=make_player(f.class,f.world); f.controllers={f.controller}; f.attrs=f.pawn.values
    local count=#f.writes
    equal(f.trainer:apply("pbz_stamina",true),false,"Old-session request cannot follow new pawn")
    equal(#f.writes,count); equal(f.trainer:enabled().pbz_stamina,false)
    equal(f.trainer:session_key()~=previous,true)
    equal(old.values.Shachi,80); equal(f.attrs.Shachi,20)
    equal(f.trainer:apply("pbz_stamina",true),true,"Fresh action can target replacement pawn")
end)

test("world transition rotates session even if pawn address is retained",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_health",true),true)
    local previous=f.trainer:session_key(); f.pawn.world=object()
    equal(f.trainer:apply("pbz_health",true),false)
    equal(f.trainer:session_key()~=previous,true); equal(f.trainer:enabled().pbz_health,false)
end)

test("missing essential binding fails closed before any mutation",function()
    for _,path in ipairs({paths.player,paths.local_player,paths.basic}) do
        local f=fixture(); f.missing[path]=true
        f.trainer:refresh()
        equal(f.trainer:apply("pbz_health",true),false)
        equal(f.trainer:apply("pbz_damage",false,2),false)
        equal(#f.writes,0)
    end
end)

test("temporary attribute binding loss disables toggles instead of silently resuming",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_stamina",true),true)
    f.attrs.Shachi=1; f.basic.valid=false; f.missing[paths.basic]=true
    local count=#f.writes; f.trainer:tick()
    equal(f.trainer:enabled().pbz_stamina,false,"Lost attribute class clears ongoing toggle")
    equal(#f.writes,count)
    f.basic.valid=true; f.missing[paths.basic]=nil; f.trainer:tick()
    equal(f.attrs.Shachi,1,"Recovered attribute class cannot silently resume old toggle")
end)

test("invalid capacities and nonfinite readings never become resource writes",function()
    for _,value in ipairs({0/0,math.huge,-math.huge,-1,0,1000000001}) do
        local f=fixture(); f.attrs.Shachi_Max=value
        local _,available=ready(f); equal(available.pbz_stamina,false)
        equal(f.trainer:apply("pbz_stamina",true),false); equal(#f.writes,0)
    end
    for _,value in ipairs({0/0,math.huge,-math.huge,-1}) do
        local f=fixture(); f.attrs.Shachi=value
        local _,available=ready(f); equal(available.pbz_stamina,false)
        equal(f.trainer:apply("pbz_stamina",true),false); equal(#f.writes,0)
    end
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_stamina",true),true)
    f.read_errors.Shachi=true; local count=#f.writes; f.trainer:tick()
    equal(f.trainer:enabled().pbz_stamina,false); equal(#f.writes,count)
end)

test("silent or throwing setters never report a resource toggle enabled",function()
    for _,mode in ipairs({"noop","setter_error"}) do
        local f=fixture(); ready(f); f[mode]="Shachi"
        equal(f.trainer:apply("pbz_stamina",true),false)
        equal(f.trainer:enabled().pbz_stamina,false); equal(f.attrs.Shachi,20)
    end
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_stamina",true),true)
    f.attrs.Shachi=20; f.noop="Shachi"
    equal(f.trainer:apply("pbz_stamina",true),false)
    equal(f.trainer:enabled().pbz_stamina,false,"Failed repeated enable cannot retain old enabled state")
end)

test("damage scales attack from captured base without compounding and restores",function()
    local f=fixture(); ready(f)
    equal(f.trainer:apply("pbz_damage",false,3),true)
    equal(f.attrs.Attack,300); equal(f.writes[#f.writes].key,"Attack")
    equal(f.pawn.base.Attack,100,"Applying a multiplier leaves BaseValue untouched")
    equal(f.trainer:apply("pbz_damage",false,4),true)
    equal(f.attrs.Attack,400,"Change uses original base, not already scaled value")
    local count=#f.writes
    equal(f.trainer:apply("pbz_damage",false,4),true)
    f.trainer:tick(); equal(f.attrs.Attack,400,"Repeated multiplier does not compound")
    equal(#f.writes,count,"Repeated owned multiplier does not restore and rewrite")
    equal(f.trainer:apply("pbz_damage",false,1),true)
    equal(f.attrs.Attack,100); equal(f.pawn.base.Attack,100)
    equal(f.trainer:apply("pbz_damage",false,20),true); equal(f.attrs.Attack,2000)
    equal(f.trainer:disable_all(),true); equal(f.attrs.Attack,100)
end)

test("damage rejects invalid amounts and unknown actions at binding boundary",function()
    for _,value in ipairs({0,-1,1.5,21,0/0,math.huge,"2",{}}) do
        local f=fixture(); ready(f)
        equal(f.trainer:apply("pbz_damage",false,value),false,"Invalid multiplier rejected")
        equal(#f.writes,0)
    end
    local f=fixture(); ready(f)
    equal(f.trainer:apply("unknown",true),false); equal(#f.writes,0)
end)

test("rejected damage writes and excessive results cannot appear successful",function()
    for _,mode in ipairs({"noop","setter_error"}) do
        local f=fixture(); ready(f); f[mode]="Attack"
        equal(f.trainer:apply("pbz_damage",false,3),false)
        equal(f.pawn.base.Attack,100); equal(f.trainer:enabled().pbz_damage,false)
        equal(f.trainer:disable_all(),true)
    end
    local f=fixture(); f.pawn.base.Attack=10000000; f.attrs.Attack=10000000; ready(f)
    equal(f.trainer:apply("pbz_damage",false,20),false)
    equal(#f.writes,0,"Out-of-range resulting base is rejected before mutation")
end)

test("damage refuses ambiguous effective/base attributes",function()
    local f=fixture(); f.attrs.Attack=125
    local _,available=ready(f); equal(available.pbz_damage,false)
    equal(f.trainer:apply("pbz_damage",false,2),false); equal(#f.writes,0)
    f=fixture(); f.base_missing=true
    local _,_,_,availability=f.trainer:refresh()
    equal(availability.pbz_damage,false); equal(f.trainer:apply("pbz_damage",false,2),false)
    equal(#f.writes,0)
end)

test("foreign base changes survive trainer cleanup",function()
    for _,tick_first in ipairs({false,true}) do
        local f=fixture(); ready(f); equal(f.trainer:apply("pbz_damage",false,3),true)
        f.pawn.base.Attack=125; f.attrs.Attack=125
        local count=#f.writes
        if tick_first then f.trainer:tick() end
        equal(f.trainer:disable_all(),true)
        equal(f.attrs.Attack,125); equal(#f.writes,count,"Foreign mutation is preserved")
    end
end)

test("foreign current recalculation survives cleanup without overwriting game state",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_damage",false,3),true)
    f.attrs.Attack=325
    equal(f.trainer:disable_all(),true)
    equal(f.pawn.base.Attack,100); equal(f.attrs.Attack,325,"Game current recalculation is preserved")
end)

test("write-success readback failure retains restoration lease",function()
    for _,failed_read in ipairs({"base","effective"}) do
        local f=fixture(); ready(f)
        f.after_write=function(_,name)
            if name=="Attack" then
                if failed_read=="base" then f.base_errors.Attack=true else f.read_errors.Attack=true end
            end
        end
        equal(f.trainer:apply("pbz_damage",false,3),false,"Unconfirmed mutation is not reported successful")
        equal(f.writes[1].value,300,"Fixture actually accepted the requested write")
        equal(f.pawn.base.Attack,100,"BaseValue is never written")
        equal(f.attrs.Attack,300,"Unreadable ownership leaves current restoration pending")
        f.after_write=nil; f.base_errors.Attack=nil; f.read_errors.Attack=nil
        f.trainer:tick()
        equal(f.attrs.Attack,100,"Lease survives failed readback and restores later")
        equal(f.pawn.base.Attack,100,"Restoration leaves BaseValue untouched")
    end
end)

test("temporary restoration read failures remain pending",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_damage",false,3),true)
    f.base_errors.Attack=true
    equal(f.trainer:disable_all(),false,"Unreadable ownership cannot be claimed restored")
    equal(f.attrs.Attack,300); equal(f.pawn.base.Attack,100)
    local _,_,pending=f.trainer:refresh()
    equal(pending.pbz_damage,nil,"Pending restoration cannot report a confirmed 1x reset")
    f.base_errors.Attack=nil; f.trainer:tick()
    equal(f.pawn.base.Attack,100); equal(f.attrs.Attack,100,"Pending current restoration completed")
    local _,_,restored=f.trainer:refresh()
    equal(tonumber(restored.pbz_damage),1,"Completed restoration confirms normal multiplier")
end)

test("session cleanup targets original pawn and never replacement pawn",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_damage",false,3),true)
    local old=f.pawn
    old.Controller=nil; f.now=f.now+1
    f.pawn,f.controller=make_player(f.class,object()); f.controllers={f.controller}; f.attrs=f.pawn.values
    f.pawn.base.Attack=75; f.attrs.Attack=75
    local count=#f.writes
    equal(f.trainer:apply("pbz_damage",false,2),false,"Stale action cannot move multiplier to new player")
    equal(f.attrs.Attack,75,"Replacement player stays unchanged")
    equal(old.values.Attack,100,"Still-valid original pawn restored")
    for i=count+1,#f.writes do equal(f.writes[i].pawn,old,"Cleanup writes only leased original pawn") end
end)

test("cleanup remains available after gameplay readiness is lost",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_damage",false,3),true)
    equal(f.trainer:apply("pbz_health",true),true)
    f.controllers={}; f.controller.Player.correct_class=false; f.trainer:tick()
    equal(f.trainer:enabled().pbz_health,false); equal(f.attrs.Attack,100)
    equal(f.trainer:apply("pbz_health",false),true)
    equal(f.trainer:apply("pbz_damage",false,1),true)
    equal(f.trainer:disable_all(),true)
end)

test("unowned sets and detached struct values fail closed",function()
    for _,change in ipairs({
        function(f) f.pawn.AttributeSetBase=nil end,
        function(f) f.pawn.AttributeSetBase.valid=false end,
        function(f) f.pawn.AttributeSetBase.correct_class=false end,
        function(f) f.pawn.AttributeSetBase.owner=object() end,
        function(f) f.missing_data.Health=true end,
        function(f) f.invalid_data.Health=true end,
        function(f) f.unmapped_object.Health=true end,
        function(f) f.unmapped_property.Health=true end,
    }) do
        local f=fixture(); change(f)
        equal(f.trainer:refresh(),false)
        equal(f.trainer:apply("pbz_health",true),false)
        equal(f.trainer:apply("pbz_damage",false,2),false)
        equal(#f.writes,0)
    end
    local f=fixture(); f.unmapped_object.Attack=true
    local _,available=ready(f)
    equal(available.pbz_damage,false); equal(available.pbz_health,true)
    equal(f.trainer:apply("pbz_damage",false,2),false); equal(#f.writes,0)
end)

test("remote property values are reacquired after each change",function()
    local f=fixture(); ready(f)
    equal(f.trainer:apply("pbz_stamina",true),true)
    local reads=f.data_reads; f.attrs.Shachi=4
    f.trainer:tick(); equal(f.attrs.Shachi,80)
    equal(f.data_reads>reads,true,"Refill reacquires remote data instead of retaining raw struct pointers")
    local count=#f.writes; f.unmapped_property.Shachi=true; f.attrs.Shachi=5
    f.trainer:tick()
    equal(f.attrs.Shachi,5); equal(#f.writes,count)
    equal(f.trainer:enabled().pbz_stamina,false,"Detached property cannot retain a running refill")
end)

test("game attack recomputation ends the multiplier without reapplying it",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_damage",false,3),true)
    f.attrs.Attack=100; local count=#f.writes
    f.trainer:tick()
    equal(f.trainer:enabled().pbz_damage,false)
    local values=ready(f); equal(tonumber(values.pbz_damage),1)
    equal(#f.writes,count); equal(f.attrs.Attack,100); equal(f.pawn.base.Attack,100)
end)

test("restoration retries rejected writes and never uses a detached owner",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_damage",false,3),true)
    f.noop="Attack"
    equal(f.trainer:disable_all(),false); equal(f.attrs.Attack,300)
    f.noop=nil; local set=f.pawn.AttributeSetBase; set.owner=object()
    local count=#f.writes
    equal(f.trainer:disable_all(),false); equal(#f.writes,count)
    set.owner=f.pawn; equal(f.trainer:disable_all(),true)
    equal(f.attrs.Attack,100); equal(f.pawn.base.Attack,100)
end)

test("replacement attribute sets never inherit an old multiplier lease",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_damage",false,3),true)
    local original=f.pawn.AttributeSetBase
    local replacement=make_player(f.class,f.world)
    replacement.values.Attack=300
    replacement.AttributeSetBase.owner=f.pawn
    f.pawn.AttributeSetBase=replacement.AttributeSetBase
    local count=#f.writes
    f.trainer:tick()
    equal(f.trainer:enabled().pbz_damage,false,"Identical values do not confer ownership of another set")
    equal(f.trainer:disable_all(),true)
    equal(#f.writes,count,"Old lease cannot restore through a replacement property")
    equal(replacement.values.Attack,300); equal(replacement.base.Attack,100)
    equal(original.owner,f.pawn)
end)

test("manual resource actions refill once without latching or automatic replay",function()
    local f=fixture(); ready(f)
    equal(f.trainer:apply("pbz_heal"),true)
    equal(f.attrs.Health,100); equal(#f.native_calls,1)
    equal(f.trainer:enabled().pbz_health,false)
    f.attrs.Health=60; f.pawn.base.Health=60
    f.trainer:tick(); equal(f.attrs.Health,60); equal(#f.native_calls,1)
    equal(f.trainer:apply("pbz_refill_shachi"),true); equal(f.attrs.Shachi,80)
    equal(f.trainer:enabled().pbz_stamina,false)
    f.attrs.Shachi=10; f.trainer:tick(); equal(f.attrs.Shachi,10)
    equal(f.trainer:apply("pbz_heal",true),false)
    equal(f.trainer:apply("pbz_refill_shachi",nil,2),false)
end)
test("damage guard preserves both boolean states and respects later game changes",function()
    for _,original in ipairs({true,false}) do
        local f=fixture(); f.pawn.bCanBeDamaged=original; ready(f)
        equal(f.trainer:apply("pbz_guard",true),true)
        equal(f.pawn.bCanBeDamaged,false); equal(f.trainer:enabled().pbz_guard,true)
        equal(f.trainer:apply("pbz_guard",false),true)
        equal(f.pawn.bCanBeDamaged,original)
    end
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_guard",true),true)
    f.pawn.bCanBeDamaged=true; f.trainer:tick()
    equal(f.trainer:enabled().pbz_guard,false)
    local writes=f.property_writes; equal(f.trainer:disable_all(),true); equal(f.property_writes,writes)
end)
for _,spec in ipairs({{"pbz_speed","CustomTimeDilation",false},{"pbz_walk","MaxWalkSpeed",true},
    {"pbz_jump","JumpZVelocity",true},{"pbz_gravity","GravityScale",true}}) do
    test(spec[1].." scales once, restores its captured value and preserves recalculation",function()
        local f=fixture(); ready(f)
        local target=spec[3] and f.pawn.CharacterMovement or f.pawn
        local original=target[spec[2]]
        equal(f.trainer:apply(spec[1],nil,3),true)
        equal(target[spec[2]],spec[1]=="pbz_gravity" and original/3 or original*3)
        equal(f.trainer:apply(spec[1],nil,3),true,"Same request must not compound")
        equal(f.trainer:apply(spec[1],nil,1),true); equal(target[spec[2]],original)
        for _,amount in ipairs({0,-1,1.5,6,math.huge}) do equal(f.trainer:apply(spec[1],nil,amount),false) end
        equal(f.trainer:apply(spec[1],nil,2),true)
        target[spec[2]]=original*1.5; f.trainer:tick()
        equal(f.trainer:enabled()[spec[1]],false)
        equal(f.trainer:disable_all(),true); equal(target[spec[2]],original*1.5)
    end)
end
test("regen multiplier keeps GAS base untouched and releases on game recalculation",function()
    local f=fixture(); ready(f)
    equal(f.trainer:apply("pbz_regen",nil,4),true)
    equal(f.attrs.ShachiRegen,40); equal(f.pawn.base.ShachiRegen,10)
    equal(f.trainer:apply("pbz_regen",nil,1),true); equal(f.attrs.ShachiRegen,10)
    equal(f.trainer:apply("pbz_regen",nil,11),false)
    f.attrs.ShachiRegen=12; equal(f.trainer:apply("pbz_regen",nil,2),false)
    f.attrs.ShachiRegen=10; equal(f.trainer:apply("pbz_regen",nil,2),true)
    f.pawn.base.ShachiRegen=15; f.attrs.ShachiRegen=15; f.trainer:tick()
    equal(f.trainer:enabled().pbz_regen,false); equal(f.trainer:disable_all(),true)
    equal(f.attrs.ShachiRegen,15)
end)
test("movement requires the exact component class and its player owner",function()
    for _,alter in ipairs({function(f) f.pawn.CharacterMovement.owner=object() end,
        function(f) f.pawn.CharacterMovement.correct_class=false end,
        function(f) f.pawn.CharacterMovement.valid=false end}) do
        local f=fixture(); alter(f); ready(f)
        equal(f.trainer:apply("pbz_walk",nil,2),false)
        equal(f.property_writes,nil)
        equal(f.trainer:apply("pbz_guard",true),true,"Unrelated working control remains usable")
    end
end)
test("failed player property writes stay unconfirmed and restoration retries are bounded",function()
    local f=fixture(); ready(f); f.property_noop="CustomTimeDilation"
    equal(f.trainer:apply("pbz_speed",nil,2),false); equal(f.trainer:enabled().pbz_speed,false)
    f.property_noop=nil; equal(f.trainer:apply("pbz_speed",nil,2),true)
    f.property_write_error="CustomTimeDilation"
    equal(f.trainer:apply("pbz_speed",nil,1),false)
    for _=1,20 do f.trainer:tick() end
    local writes=f.property_writes
    for _=1,20 do f.trainer:tick() end
    equal(f.property_writes,writes,"No unbounded restoration dispatch loop")
    f.property_write_error=nil; equal(f.trainer:disable_all(),true); equal(f.pawn.CustomTimeDilation,1)
end)
test("session and movement replacement never transfer leases to replacement targets",function()
    local f=fixture(); ready(f); local old=f.pawn; local movement=old.CharacterMovement
    equal(f.trainer:apply("pbz_walk",nil,2),true)
    old.CharacterMovement=object(); f.trainer:tick()
    equal(f.trainer:enabled().pbz_walk,false); equal(movement.MaxWalkSpeed,1200)
    equal(f.trainer:apply("pbz_guard",true),true)
    local replacement,controller=make_player(f.class,f.world)
    f.pawn,f.controller,f.controllers=replacement,controller,{controller}
    f.trainer.pawn=nil; f.trainer.controller=nil; f.trainer.next_discovery=0
    ready(f); equal(old.bCanBeDamaged,true); equal(replacement.bCanBeDamaged,true)
    equal(f.trainer:enabled().pbz_guard,false)
end)
test("component replacement between baseline read and dispatch cannot inherit the baseline",function()
    local f=fixture(); ready(f)
    local old=f.pawn.CharacterMovement
    local original=f.trainer._override_value
    local replacement=object(); replacement.MaxWalkSpeed=900
    replacement.owner=f.pawn
    function replacement:IsA(wanted) return wanted==f.movement_class end
    function replacement:GetOuter() return self.owner end
    function f.trainer:_override_value(id,pawn,set,target)
        local value=original(self,id,pawn,set,target)
        if id=="pbz_walk" and target then pawn.CharacterMovement=replacement end
        return value
    end
    equal(f.trainer:apply("pbz_walk",nil,2),false)
    equal(old.MaxWalkSpeed,600); equal(replacement.MaxWalkSpeed,900)
    equal(f.trainer:enabled().pbz_walk,false)
end)
test("unreadable effects are unconfirmed and dead-player cleanup cannot bypass retry cap",function()
    local f=fixture(); ready(f); equal(f.trainer:apply("pbz_speed",nil,2),true)
    f.property_read_error="CustomTimeDilation"; f.trainer:refresh()
    equal(f.trainer:enabled().pbz_speed,false)
    f.property_read_error=nil; f.property_write_error="CustomTimeDilation"
    f.attrs.Health=0
    for _=1,20 do f.trainer:tick() end
    local writes=f.property_writes
    for _=1,20 do f.trainer:tick() end
    equal(f.property_writes,writes)
    f.property_write_error=nil; equal(f.trainer:disable_all(),true); equal(f.pawn.CustomTimeDilation,1)
end)
test("same-controller possession replacement restores the old guard before enabling the new player",function()
    local f=fixture(); ready(f)
    local old,controller=f.pawn,f.controller
    equal(f.trainer:apply("pbz_guard",true),true)
    equal(old.bCanBeDamaged,false)
    local replacement=make_player(f.class,f.world)
    controller.Pawn=replacement; replacement.Controller=controller; old.Controller=nil
    f.pawn,f.attrs=replacement,replacement.values
    f.trainer.next_discovery=0
    local _,available=ready(f)
    equal(old.valid,true,"The old pawn survives after its controller changes possession")
    equal(old.bCanBeDamaged,true,"Cleanup restores only the captured old pawn")
    equal(replacement.bCanBeDamaged,true,"Replacement starts with its own unmodified value")
    equal(f.trainer.overrides.pbz_guard,nil,"Retired pawn lease cannot block the new player")
    equal(available.pbz_guard,true)
    equal(f.trainer:enabled().pbz_guard,false)
    equal(f.trainer:apply("pbz_guard",true),true)
    equal(old.bCanBeDamaged,true); equal(replacement.bCanBeDamaged,false)
end)
test("an exhausted restoration lease is purged after its original pawn becomes invalid",function()
    local f=fixture(); ready(f)
    local old,controller=f.pawn,f.controller
    equal(f.trainer:apply("pbz_guard",true),true)
    f.property_write_error="bCanBeDamaged"
    equal(f.trainer:apply("pbz_guard",false),false)
    for _=1,20 do f.trainer:tick() end
    equal(f.trainer.overrides.pbz_guard.attempts,3,"Failed restoration exhausts the bounded write attempts")
    local writes=f.property_writes
    for _=1,20 do f.trainer:tick() end
    equal(f.property_writes,writes,"Exhausted lease cannot issue further writes")
    old.valid=false
    local replacement=make_player(f.class,f.world)
    controller.Pawn=replacement; replacement.Controller=controller
    f.pawn,f.attrs=replacement,replacement.values
    f.trainer.next_discovery=0
    local _,available=ready(f)
    equal(f.trainer.overrides.pbz_guard,nil,"Invalid old pawn is retired even after the write cap")
    equal(f.property_writes,writes,"Purging an invalid lease never writes a replacement")
    equal(available.pbz_guard,true,"New player does not require another manual Off")
    equal(replacement.bCanBeDamaged,true)
    f.property_write_error=nil
    equal(f.trainer:apply("pbz_guard",true),true)
    equal(replacement.bCanBeDamaged,false)
end)
local C=dofile("modules/phantom-blade/Scripts/controls.lua")
local function attribute(f,key,value) f.pawn.base[key]=value; f.attrs[key]=value end
for id,spec in pairs(C.resources) do
    if id~="pbz_health" and id~="pbz_stamina" then
        test(id.." follows its own cap and never repeats a manual refill",function()
            local f=fixture(); attribute(f,spec[1],1); attribute(f,spec[2],5)
            local _,available=ready(f); equal(available[id],true); equal(available[spec[3]],true)
            equal(f.trainer:apply(spec[3]),true); equal(f.attrs[spec[1]],5)
            f.attrs[spec[1]]=2; f.trainer:tick(); equal(f.attrs[spec[1]],2)
            equal(f.trainer:apply(id,true),true); equal(f.attrs[spec[1]],5)
            f.attrs[spec[2]]=9; f.trainer:tick(); equal(f.attrs[spec[1]],9)
            f.trainer:tick(); equal(#f.writes,3)
            f.attrs[spec[1]]=1; f.noop=spec[1]; f.trainer:tick()
            equal(f.trainer:enabled()[id],false); f.trainer:tick(); equal(#f.writes,4)
            f.noop=nil; f.attrs[spec[2]]=0; local _,missing=ready(f)
            equal(missing[id],false); equal(missing[spec[3]],false)
            equal(f.trainer:apply(spec[3]),false); equal(#f.writes,4)
            equal(f.trainer:apply(id,false),true)
        end)
    end
end
for id,spec in pairs(C.overrides) do
    if spec.bonus or spec.fixed~=nil and not spec.boolean or spec.integer
        or id=="pbz_shachi_attack" or id=="pbz_charge_rate" or id=="pbz_sprint" or id=="pbz_acceleration" then
        test(id.." reads back, restores and yields to game recalculation",function()
            local f=fixture()
            local target=spec.attribute and f.attrs or spec.movement and f.pawn.CharacterMovement.properties or f.pawn.properties
            local original=(spec.bonus or id=="pbz_floor" or id=="pbz_air") and 0 or 2
            if spec.attribute then attribute(f,spec.field,original) else target[spec.field]=original end
            local function change(on)
                if spec.fixed~=nil then return f.trainer:apply(id,on) end
                return f.trainer:apply(id,nil,on and (spec.bonus and 1 or 3) or C.amounts[id].reset)
            end
            local _,available=ready(f); equal(available[id],true)
            equal(change(true),true); equal(target[spec.field],spec.fixed or spec.bonus and 0.01 or 6)
            local values=ready(f); equal(f.trainer:enabled()[id],true)
            if spec.bonus then equal(values[id],"1") end
            equal(change(false),true); equal(target[spec.field],original)
            equal(change(true),true); equal(f.trainer:disable_all(),true)
            equal(target[spec.field],original); equal(f.trainer:enabled()[id],false)
            equal(change(true),true); target[spec.field]=spec.integer and 4 or 0.25
            f.trainer:tick(); equal(f.trainer:enabled()[id],false)
            equal(f.trainer:disable_all(),true); equal(target[spec.field],spec.integer and 4 or 0.25)
            if spec.attribute then equal(f.pawn.base[spec.field],original) end
        end)
    end
end

test("status buildup preflights all fields and stops immediately after loss of ownership",function()
    local f=fixture()
    for _,field in ipairs(C.buildup) do attribute(f,field,8) end
    f.missing_data[C.buildup[8]]=true
    ready(f); equal(f.trainer:apply("pbz_cleanse"),false); equal(#f.writes,0)
    f.missing_data={}; equal(f.trainer:apply("pbz_cleanse"),true); equal(#f.writes,8)
    f.attrs[C.buildup[1]]=2; f.trainer:tick(); equal(#f.writes,8)
    equal(f.trainer:apply("pbz_clean_guard",true),true); equal(#f.writes,9)
    f.attrs[C.buildup[1]]=2; f.attrs[C.buildup[2]]=3
    f.after_write=function() f.controller.Pawn=nil end
    f.trainer:tick(); equal(#f.writes,10); equal(f.attrs[C.buildup[2]],3)
    equal(f.trainer:enabled().pbz_clean_guard,false)
end)
test("jump count rejects excessive and non-integer caps",function()
    local f=fixture(); f.pawn.properties.JumpMaxCount=30; ready(f)
    equal(f.trainer:apply("pbz_jumps",nil,10),false)
    f.pawn.properties.JumpMaxCount=1.2
    equal(f.trainer:apply("pbz_jumps",nil,2),false); equal(f.property_writes,nil)
end)
test("health floor never reduces an existing higher floor",function()
    local f=fixture(); attribute(f,"Health_Min",5); ready(f)
    equal(f.trainer:apply("pbz_floor",true),false); equal(f.attrs.Health_Min,5)
end)
assert(failures==0,tostring(failures).." Phantom Blade binding fixture(s) failed")
print("Phantom Blade Zero bindings: "..checks.." assertions passed")
