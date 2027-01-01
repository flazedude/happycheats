-- Exercise the real timer, mailbox, protocol and bindings against a simulated player.
local scans,lookups,reads,writes,grants=0,0,0,0,0
local function object(address)
    return {IsValid=function() return true end,GetAddress=function() return address end}
end
local controller,pawn,class,lib,gm=object(1),object(2),object(3),object(4),object(5)
local attrs={[151]=100,[1]=100,[152]=70,[2]=70,[158]=90,[8]=90,[186]=1,[36]=5,[191]=0,[39]=3,[153]=60,[53]=0}
controller.pawn=pawn
local player,viewport,instance=object(7),object(8),object(9)
controller.Player,player.PlayerController,player.ViewportClient=player,controller,viewport
viewport.GameInstance=instance
instance.LocalPlayers={player,GetArrayNum=function(self) return #self end}
function controller:IsLocalController() return true end
function controller:K2_GetPawn() return self.pawn end
function pawn:IsPlayerControlled() return true end
function pawn:GetController() return controller end
function pawn:IsA(wanted) return wanted==class end
function lib:BGUIsUnitDead() return false end
function lib:GetAttrValue(_,key) reads=reads+1; return attrs[key] end
function lib:BGUSetAttrValue(_,key,value) writes=writes+1; attrs[key]=value end
function gm:RunScriptGM(command,owner)
    assert(command=="AddExp 123" and owner==controller)
    grants=grants+1
end
local objects={
    ["/Script/b1-Managed.BGUPlayerCharacterCS"]=class,
    ["/Script/b1-Managed.Default__BGUFunctionLibraryCS"]=lib,
    ["/Script/b1-Managed.Default__BGUFunctionLibraryManaged"]=gm,
    ["/Script/b1-Managed.BGUFunctionLibraryManaged:RunScriptGM"]=object(6),
}
local timer,keys,files=nil,{},{}
local ticks,publications=0,0
local env=setmetatable({os={},io={},Key={},print=function() end},{__index=_G})
function env.dofile(path) return assert(loadfile(path,"t",env))() end
function env.StaticFindObject(path) lookups=lookups+1; return objects[path] end
function env.FindAllOf(name)
    scans=scans+1
    assert(name=="PlayerController")
    return {controller}
end
function env.os.time() return 1000+ticks//10 end
local function name(path) return path:match("([^/]+)$") end
function env.io.open(path,mode)
    local key=name(path)
    if mode=="rb" and not files[key] then return nil end
    return {read=function(_,limit) return files[key]:sub(1,limit) end,
        write=function(_,data) files[key]=data; return true end,close=function() return true end}
end
function env.os.remove(path) files[name(path)]=nil; return true end
function env.os.rename(from,to)
    files[name(to)],files[name(from)]=files[name(from)],nil
    publications=publications+1
    return true
end
for i=1,10 do env.Key["F"..i]=i end
function env.RegisterKeyBind(key,callback) keys[key]=callback end
function env.ExecuteInGameThread(callback) callback() end
function env.LoopInGameThreadWithDelay(delay,callback) assert(delay==100); timer=callback end
local function tick() ticks=ticks+1; timer() end
local function minute(label)
    local s,l,r,p=scans,lookups,reads,publications
    for _=1,600 do tick() end
    print(string.format("Wukong %s in 60 simulated seconds: %d controller scans, %d attribute reads",
        label,scans-s,reads-r))
    assert(publications-p>=60 and files["status.json"]:find('"ready":true'),"Missing ready heartbeats")
    assert(writes==0 and grants==0,"Full resources require no writes")
    assert(lookups==l,"Stable player should reuse valid reflected bindings")
    return scans-s,reads-r
end

env.dofile("modules/wukong/Scripts/main.lua")
timer() -- Warm up at the start of a simulated second.
local idleScans,idleReads=minute("idle")
local hotkeyScans={}
for key=1,3 do
    local before=scans
    keys[key]()
    hotkeyScans[key]=scans-before
end
local activeScans,activeReads=minute("health, mana and stamina")
local session=assert(files["status.json"]:match('"session_id":"([^"]+)"'))
local command=table.concat({"schema_version=1","session_id="..session,"request_id="..string.rep("a",32),
    "action=wukong_xp","amount=123","enabled=0","created_utc="..env.os.time()},"\n")
local before=scans
files["command.txt"]=command; tick()
local commandScans=scans-before
assert(grants==1 and files["status.json"]:find('"last_success":true'),"Immediate grant acknowledgement")
files["command.txt"]=command; tick()
for _=1,10 do
    attrs[151],attrs[152],attrs[158]=1,1,1
    tick()
    assert(attrs[151]==100 and attrs[152]==70 and attrs[158]==90,"Missed 100 ms refill")
end
controller.pawn=nil -- Old pawn still reports a valid owner between heartbeats.
attrs[151],attrs[152],attrs[158]=1,1,1
local previous=writes
tick()
assert(writes==previous,"Lost possession must stop writes immediately")
assert(grants==1,"Duplicate request or timer replayed progression")
assert(idleScans==0 and activeScans==0,"Stable players must not trigger global scans")
assert(idleReads<=60*13 and activeReads<=60*80,"Too many background attribute reads")
assert(commandScans==1,"Expected one fresh scan per mailbox command")
for _,count in ipairs(hotkeyScans) do assert(count==1,"Expected one fresh scan per hotkey") end

-- No valid player during a load. Retry once a second, then recognize recovery.
before=scans
for _=1,100 do tick() end
assert(scans-before==10,"Missing player caused a scan storm or stalled recovery")
controller.pawn=pawn
for _=1,10 do tick() end
assert(files["status.json"]:find('"ready":true') and writes==previous and grants==1)
-- A profile without a readable local-player list still bounds stale ownership.
viewport.GameInstance=nil
before=scans
for _=1,300 do tick() end
assert(scans-before==2,"Fallback discovery should be bounded to once every 15 seconds")
assert(grants==1 and writes==previous)

-- The old controller and pawn still point at each other, but the active
-- game instance now belongs to a different local player.
viewport.GameInstance=instance
keys[2]()
local enabledWrites=writes
attrs[152]=1
instance.LocalPlayers[1]=object(10)
ticks=(ticks//10+1)*10
timer()
assert(files["status.json"]:find('"ready":false') and writes==enabledWrites and attrs[152]==1)
assert(grants==1)
