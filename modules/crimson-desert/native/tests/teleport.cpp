// Actual production hooks against fixture-owned memory and fake engine calls.
// No game process, binary, worker, injection, or live hook installation is used.
#include "../trainer.cpp"
#include <cassert>

namespace fixture {
struct Block {
    std::array<unsigned char,0x600> bytes{};
    uintptr_t address() { return reinterpret_cast<uintptr_t>(bytes.data()); }
    template<class T> void Put(std::size_t offset,const T& value) {
        assert(offset+sizeof(value)<=bytes.size());
        std::memcpy(bytes.data()+offset,&value,sizeof(value));
    }
};
struct Body {
    Block owner,actor,marker,root,stats,descriptor,possessor;
    Player Build() {
        owner.Put(0x68,actor.address()); owner.Put(0x88,descriptor.address());
        descriptor.Put(1,std::uint8_t{1}); owner.Put(0xA0,possessor.address());
        possessor.Put(0xD0,owner.address()); actor.Put(0x20,marker.address());
        marker.Put(0x18,root.address()); root.Put(0,marker.address());
        root.Put(0x58,stats.address()); stats.Put(0,std::uint16_t{0});
        root.Put(0x60,std::uint32_t{20});
        stats.Put(2,std::uint16_t{0xBEEF});
        return {owner.address(),actor.address(),marker.address(),root.address(),stats.address()};
    }
};
Position start{10,20,30},marker{100,0,300},destination{100,20,300};
uintptr_t componentAddress{},proxyAddress{},navAddress{};
unsigned syncCalls{},outerCalls{},locoCalls{};
float observedDt{};
float observedVelocity[3]{};
bool recurse{},insideRecursion{},immediateCorrection{};
enum class Action { None,CorrectLater,NearMotion,FarMotion,Clear,Disable,ExpireLease,SwapClient,SwapSelfUser,Replace,Rebase };
Action action{};
std::vector<Position> writes;
void Sync(uintptr_t proxy) {
    assert(proxy==proxyAddress); ++syncCalls;
    Position value{}; assert(Read(proxy+0x90,value)); writes.push_back(value);
    if(immediateCorrection) assert(Write(proxy+0x90,start));
}
void Loco(uintptr_t,float dt,float* velocity,std::uint64_t a4,std::uint64_t a5,std::uint64_t a6,std::uint64_t a7) {
    ++locoCalls; observedDt=dt;
    std::copy(velocity,velocity+3,observedVelocity);
    assert(a4==4 && a5==5 && a6==6 && a7==7);
}
void Outer(uintptr_t component,float dt) {
    ++outerCalls; observedDt=dt;
    if(component!=componentAddress) return;
    Position entry{},origin{};
    assert(Read(proxyAddress+0x90,entry) && Read(g_game+kOriginRva,origin));
    const auto before=syncCalls;
    alignas(16) float velocity[4]{2,3,4,0};
    for(unsigned substep=0;substep<5;++substep) LocoHook(component,dt,velocity,4,5,6,7);
    if(recurse && !insideRecursion) {
        insideRecursion=true; OuterMoveHook(component,dt); insideRecursion=false;
    }
    assert(syncCalls==before); // Neither Loco substeps nor recursive outers consume a write.
    assert(Write(proxyAddress+0x90,entry)); // Native saved-start rollback shape.
    if(insideRecursion) return;
    const auto currentAction=action; action=Action::None;
    switch(currentAction) {
    case Action::CorrectLater: assert(Write(proxyAddress+0x90,start)); break;
    case Action::NearMotion: entry.x+=0.3f; entry.y+=0.4f; assert(Write(proxyAddress+0x90,entry)); break;
    case Action::FarMotion: entry.x+=2; assert(Write(proxyAddress+0x90,entry)); break;
    case Action::Clear: {
        assert(Write(navAddress+kDestinationOffset,Position{}));
        std::lock_guard<std::mutex> lock(g_warpMutex);
        ++g_markerRevision; CancelWarpLocked("fixture marker cleared"); break;
    }
    case Action::Disable: DisableAll(); break;
    case Action::ExpireLease: g_leaseDeadline=0; break;
    case Action::SwapClient: g_clientOwner=0; break;
    case Action::SwapSelfUser: assert(Write(g_clientService.load()+0x58,uintptr_t{})); break;
    case Action::Replace: {
        const Position replacement{400,0,500}; assert(Write(navAddress+kDestinationOffset,replacement));
        std::string message; assert(ManualTeleport(message)); break;
    }
    case Action::Rebase: {
        const Position newOrigin{100,-200,300};
        entry={entry.x+origin.x-newOrigin.x,entry.y+origin.y-newOrigin.y,entry.z+origin.z-newOrigin.z};
        assert(Write(g_game+kOriginRva,newOrigin) && Write(proxyAddress+0x90,entry)); break;
    }
    default: break;
    }
}
void Cache(const Player& server,const Client& client) {
    g_actor=server.actor; g_marker=server.marker; g_root=server.root; g_stats=server.stats; g_owner=server.owner;
    g_clientRoot=client.anchor.root; g_clientService=client.anchor.service; g_clientSelfUser=client.anchor.selfUser;
    g_clientActor=client.player.actor; g_clientMarker=client.player.marker;
    g_clientVitalRoot=client.player.root; g_clientStats=client.player.stats; g_clientOwner=client.player.owner;
    g_leaseValid=true; g_leaseDeadline=GetTickCount64()+60000;
    g_clientBindingReady=true; g_clientReady=true; g_playerReady=true;
    g_locoReady=true; g_outerReady=true; g_markerReady=true;
}
void Begin(const Player& server,const Client& client) {
    DisableAll(); Cache(server,client);
    assert(Write(client.anchor.service+0x58,client.anchor.selfUser));
    syncCalls=0; outerCalls=0; locoCalls=0; writes.clear();
    recurse=false; immediateCorrection=false; action=Action::None;
    assert(Write(g_game+kOriginRva,Position{}) && Write(proxyAddress+0x90,start) && Write(navAddress+kDestinationOffset,marker));
    std::string result;
    assert(ManualTeleport(result) && result.find("queued")!=std::string::npos);
    assert(syncCalls==0 && g_warpWrites==0 && g_warpObservation==WarpObservation::Queued);
}
void SixUpdates() {
    for(unsigned update=0;update<crimson_logic::MarkerWarpQueue::HoldUpdates;++update) {
        OuterMoveHook(componentAddress,0.125f);
        assert(g_warpWrites==update+1 && syncCalls==update+1);
        assert(g_warpPending.load() && g_warpObservation!=WarpObservation::ObservedNearMarker);
        assert(!g_hasWarpObserved);
    }
    assert(g_warpQueue.AwaitingObservation() && g_warpObservation==WarpObservation::AwaitingUpdate);
}
}

int main() {
    using namespace fixture;
    // Reserve the inspected image range: DLC globals extend beyond the old fixture's range.
    auto image=static_cast<unsigned char*>(VirtualAlloc(nullptr,crimson_build::ExpectedImageSize,MEM_RESERVE,PAGE_NOACCESS));
    assert(image); g_game=reinterpret_cast<uintptr_t>(image);
    for(const uintptr_t rva:{kOriginRva,crimson_logic::ClientRootRva,crimson_logic::StatusRegistryRva})
        assert(VirtualAlloc(image+(rva&~uintptr_t{0xFFF}),4096,MEM_COMMIT,PAGE_READWRITE));
    Block statusRegistry,statusTable,healthRow;
    statusRegistry.Put(0x20,std::uint32_t{1}); statusRegistry.Put(0x18,statusTable.address());
    statusTable.Put(0x20,healthRow.address()); healthRow.Put(0,std::uint32_t{1000000});
    assert(Write(g_game+crimson_logic::StatusRegistryRva,statusRegistry.address()));
    Body serverBody,clientBody;
    const Player server=serverBody.Build(),player=clientBody.Build();
    Block root,service,object,component,proxy,nav,npc,receiver,otherReceiver;
    const Client client{{root.address(),service.address(),player.owner,clientBody.possessor.address()},player};
    assert(Write(g_game+crimson_logic::ClientRootRva,root.address()));
    root.Put(0x30,service.address()); service.Put(0x50,player.owner);
    service.Put(0x58,clientBody.possessor.address()); clientBody.owner.Put(0x94,std::uint8_t{1});
    clientBody.owner.Put(0,g_game+crimson_logic::ClientOwnerVtableRva);
    clientBody.actor.Put(0x40,object.address()); object.Put(0x140,component.address());
    component.Put(0x2D0,proxy.address()); proxy.Put(0x38,uintptr_t{1234});
    clientBody.actor.Put(0x168,nav.address()); nav.Put(8,player.owner);
    static_assert(kServerDestination && kDestinationOffset==0x258);
    serverBody.actor.Put(0x168,receiver.address()); receiver.Put(8,server.owner);
    componentAddress=component.address(); proxyAddress=proxy.address(); navAddress=receiver.address();
    g_syncProxy=Sync; g_originalLoco=Loco; g_originalOuterMove=Outer;

    // On PE4090 the client sender stays valid but neither of its fields is
    // the accepted destination. Only the matching server nav can confirm it.
    const Position unrelated{200,0,450};
    nav.Put(0x1E8,unrelated); nav.Put(0x258,unrelated); receiver.Put(0x1E8,unrelated);
    Begin(server,client);
    assert(crimson_logic::SamePosition(g_warpRequested,destination));
    assert(g_warpContext.sender==client.player.owner && g_warpContext.nav==nav.address());
    assert(g_warpContext.destinationNav==receiver.address());
    receiver.Put(0x258,Position{});
    std::string response;
    assert(!FeatureAvailable("crimson_teleport") && !ManualTeleport(response));
    assert(SetAutoTeleport(true,response));
    WarpContext captured{};
    assert(WarpSnapshot(captured));
    const auto now=GetTickCount64();
    crimson_logic::MarkerWarpRequest request{};
    assert(g_markerPolicy.Observe({++g_markerRevision,server,crimson_logic::MarkerEventKind::CustomSet,marker,now},
        now,request)==crimson_logic::MarkerDecision::Queue);
    assert(QueueWarpLocked(request,captured,Position{},now));
    OuterMoveHook(componentAddress,0.125f);
    assert(syncCalls==0 && g_warpPending.load());
    receiver.Put(0x258,marker);
    RefreshWarpState(); SixUpdates(); OuterMoveHook(componentAddress,0.125f);
    assert(syncCalls==6 && g_warpObservation==WarpObservation::ObservedNearMarker);
    assert(crimson_logic::SamePosition(g_warpObserved,destination));
    Begin(server,client);
    otherReceiver.Put(8,server.owner); otherReceiver.Put(0x258,marker);
    serverBody.actor.Put(0x168,otherReceiver.address());
    OuterMoveHook(componentAddress,0.125f);
    assert(!g_warpPending.load() && syncCalls==0);
    serverBody.actor.Put(0x168,receiver.address());
    receiver.Put(8,client.player.owner);
    assert(!WarpSnapshot(captured) && !ManualTeleport(response));
    receiver.Put(8,server.owner);
    std::puts("PASS PE4090 client placement, delayed server acceptance, manual destination, stale and wrong receiver rejection");

    // Exercise the real mailbox and heartbeat. Both resets fit between two
    // reads, so the process token alone could not distinguish them from Off.
    g_session="fixture-session";
    g_bridge=std::filesystem::temp_directory_path()/("hc-crimson-"+std::to_string(GetCurrentProcessId())+"-"+std::to_string(GetTickCount64()));
    assert(std::filesystem::create_directory(g_bridge));
    auto command=[](const char* id,const char* feature,std::uint64_t generation,Json enabled) {
        Json message={{"schema_version",1},{"version","0.2.14"},{"session_id",g_session},{"feature",feature},
            {"request_id",id},{"context_generation",generation},{"expires_unix_ms",UnixMilliseconds()+5000}};
        if(!enabled.is_null()) message["enabled"]=enabled;
        { std::ofstream output(g_bridge/"command.json"); output<<message; assert(output); }
        Command();
        assert(g_lastCommand==id);
        return g_lastSuccess;
    };
    auto heartbeat=[]() {
        Status();
        Json result;
        std::ifstream input(g_bridge/"status.json"); input>>result;
        assert(result.at("session_id")==g_session);
        return result;
    };
    DisableAll();
    g_commitReady=true;
    const auto prior=g_contextGeneration.load();
    assert(command("on","crimson_auto_teleport",prior,true));
    assert(heartbeat()["enabled"]["crimson_auto_teleport"]==true);
    RefreshIdentityCache(true,false,Player{},true,client);
    RefreshIdentityCache(true,true,server,true,client);
    const auto reloaded=heartbeat();
    const auto after=reloaded.at("context_generation").get<std::uint64_t>();
    assert(after!=prior && reloaded["enabled"]["crimson_auto_teleport"]==false);
    assert(!command("stale","crimson_teleport",prior,nullptr) && !g_warpPending);
    assert(command("restore","crimson_auto_teleport",after,true));
    assert(g_markerPolicy.Enabled() && !g_warpPending); // No replay of the existing marker.
    assert(command("off","crimson_auto_teleport",prior,false) && !g_markerPolicy.Enabled());
    assert(command("manual","crimson_teleport",after,nullptr) && g_warpPending);
    const auto revision=g_markerRevision;
    Command();
    assert(g_markerRevision==revision); // Same request ID cannot queue twice.
    assert(command("disable","disable_all",prior,nullptr) && !g_warpPending);
    assert(command("stamina","crimson_stamina",after,true) && g_stamina);
    assert(command("cancel","crimson_stamina",prior,false) && !g_stamina && g_contextGeneration==after);
    assert(std::filesystem::remove(g_bridge/"command.json"));
    assert(std::filesystem::remove(g_bridge/"status.json"));
    assert(std::filesystem::remove(g_bridge));
    std::puts("PASS real heartbeat and mailbox: missed reset, fresh restore, stale rejection, Off, Disable all, no teleport replay");

    // Exercise both statically remapped PE4090 classes in synthetic memory.
    // ChildOnly was observed in Kliff's historical PE3424 session.
    for(const uintptr_t vtableRva:{uintptr_t{0x5B74540},uintptr_t{0x5B74048}}) {
        clientBody.owner.Put(0,g_game+vtableRva);
        Begin(server,client);
        assert(FeatureAvailable("crimson_speed") && FeatureAvailable("crimson_teleport") && FeatureAvailable("crimson_auto_teleport"));
        DisableAll();
        assert(Write(receiver.address()+kDestinationOffset,Position{}));
        assert(!FeatureAvailable("crimson_teleport") && FeatureAvailable("crimson_auto_teleport"));
        assert(std::string(FeatureUnavailableReason("crimson_teleport"))=="Place a custom map marker first.");
        std::string result; assert(SetAutoTeleport(true,result)); // No movement tick needed to arm while the map pauses movement.
        clientBody.owner.Put(0x94,std::uint8_t{0});
        assert(!FeatureAvailable("crimson_speed") && !FeatureAvailable("crimson_auto_teleport"));
        assert(std::string(FeatureUnavailableReason("crimson_auto_teleport"))=="The controlled client player is not recognized.");
        const auto generation=g_contextGeneration.load();
        RefreshWarpState(); assert(!g_markerPolicy.Enabled() && g_contextGeneration==generation+1);
        RefreshWarpState(); assert(g_contextGeneration==generation+1);
        clientBody.owner.Put(0x94,std::uint8_t{1});
        Begin(server,client); SixUpdates(); OuterMoveHook(componentAddress,0.125f);
        assert(syncCalls==6 && g_warpObservation==WarpObservation::ObservedNearMarker);
    }
    // Continue the complete correction/cancellation suite with Kliff's class.
    clientBody.owner.Put(0,g_game+uintptr_t{0x5B74048});
    Begin(server,client);
    clientBody.owner.Put(0,g_game+uintptr_t{0x5ED9A20});
    assert(!FeatureAvailable("crimson_speed") && !FeatureAvailable("crimson_teleport"));
    RefreshWarpState(); assert(!g_warpPending.load());
    clientBody.owner.Put(0,g_game+uintptr_t{0x5B74048});

    Begin(server,client);
    g_outerReady=false; assert(!FeatureAvailable("crimson_teleport") && !FeatureAvailable("crimson_auto_teleport"));
    g_outerReady=true; g_locoReady=false; assert(FeatureAvailable("crimson_teleport")); g_locoReady=true;
    SixUpdates();
    assert(locoCalls==30 && outerCalls==6 && syncCalls==6 && observedDt==0.125f);
    OuterMoveHook(npc.address(),0.125f);
    assert(outerCalls==7 && syncCalls==6 && !g_hasWarpObserved && g_warpPending.load());
    OuterMoveHook(componentAddress,0.125f);
    assert(syncCalls==6 && !g_warpPending.load() && g_warpObservation==WarpObservation::ObservedNearMarker);
    assert(g_hasWarpObserved && crimson_logic::SamePosition(g_warpObserved,destination));
    assert(g_warpMessage.find("after a later movement update")!=std::string::npos);

    Begin(server,client); recurse=true; OuterMoveHook(componentAddress,0.125f);
    assert(outerCalls==2 && locoCalls==10 && syncCalls==1 && g_warpWrites==1);

    Begin(server,client); SixUpdates(); action=Action::CorrectLater; OuterMoveHook(componentAddress,0.125f);
    assert(syncCalls==6 && !g_warpPending.load() && g_warpObservation==WarpObservation::NotRetained);
    assert(crimson_logic::SamePosition(g_warpObserved,start));
    OuterMoveHook(componentAddress,0.125f); assert(syncCalls==6); // No deferred retry.
    Begin(server,client); SixUpdates(); action=Action::NearMotion; OuterMoveHook(componentAddress,0.125f);
    assert(syncCalls==6 && g_warpObservation==WarpObservation::ObservedNearMarker);
    Begin(server,client); SixUpdates(); action=Action::FarMotion; OuterMoveHook(componentAddress,0.125f);
    assert(syncCalls==6 && g_warpObservation==WarpObservation::NotRetained);
    Begin(server,client); SixUpdates(); action=Action::Rebase; OuterMoveHook(componentAddress,0.125f);
    assert(syncCalls==6 && g_warpObservation==WarpObservation::ObservedNearMarker);
    assert(crimson_logic::SamePosition(g_warpObserved,destination));

    for(const auto cancel:{Action::Clear,Action::Disable,Action::ExpireLease,Action::SwapClient,Action::SwapSelfUser}) {
        Begin(server,client); SixUpdates(); action=cancel; OuterMoveHook(componentAddress,0.125f);
        RefreshWarpState();
        assert(syncCalls==6 && !g_warpPending.load() && g_warpObservation==WarpObservation::Canceled);
        assert(!g_hasWarpObserved); // A pre-original ticket never survives cancellation/context loss.
        Begin(server,client); action=cancel; OuterMoveHook(componentAddress,0.125f); RefreshWarpState();
        assert(syncCalls==0 && !g_warpPending.load()); // No first write after context loss either.
    }
    Begin(server,client); SixUpdates(); action=Action::Replace; OuterMoveHook(componentAddress,0.125f);
    assert(syncCalls==7 && g_warpWrites==1 && !g_hasWarpObserved && g_warpObservation==WarpObservation::Writing);
    assert(writes.back().x==400 && writes.back().z==500); // Old ticket cannot complete or write the replaced target.

    Begin(server,client); immediateCorrection=true; OuterMoveHook(componentAddress,0.125f);
    assert(syncCalls==1 && !g_warpPending.load() && g_warpObservation==WarpObservation::Canceled);
    OuterMoveHook(componentAddress,0.125f); assert(syncCalls==1);

    // Moving the teleport consumer must not change the original speed hook.
    Begin(server,client); g_speedEnabled=true; g_speed=2.0f;
    alignas(16) float input[4]{2,3,4,0};
    LocoHook(componentAddress,0.25f,input,4,5,6,7);
    assert(observedVelocity[0]==4 && observedVelocity[1]==3 && observedVelocity[2]==8 && observedDt==0.25f);
    assert(input[0]==2 && input[1]==3 && input[2]==4 && syncCalls==0);
    LocoHook(npc.address(),0.25f,input,4,5,6,7);
    assert(observedVelocity[0]==2 && observedVelocity[1]==3 && observedVelocity[2]==4 && syncCalls==0);

    assert(VirtualFree(image,0,MEM_RELEASE));
    std::puts("PASS actual outer teleport hooks: nested Loco rollback, six outer writes, later observation, corrections, reentry, cancellation, replacement, rebase, player-only speed and no off-target writes. No game accessed.");
}
