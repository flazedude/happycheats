-- A single game-side allowlist for the mailbox, cleanup, and engine dispatch.
local scripts = assert(debug.getinfo(1,"S").source:gsub("^@",""):gsub("\\","/"):match("^(.*)/[^/]+$"))
local C = {
    mobility=dofile(scripts.."/mobility.lua"),
    progression=dofile(scripts.."/progression.lua"),
    pack=dofile(scripts.."/pack.lua"),
    resources={
        pbz_health={"Health","Health_Max","pbz_heal"},
        pbz_stamina={"Shachi","Shachi_Max","pbz_refill_shachi"},
        pbz_shield={"Shield","Shield_Max","pbz_refill_shield"},
        pbz_ultimate={"UltimateCharge","UltimateCharge_Max","pbz_refill_ultimate"},
        pbz_charges={"UltimateChargeCount","UltimateChargeCount_Max","pbz_refill_charges"},
        pbz_shadow={"SpiritShadow","SpiritShadow_Max","pbz_refill_shadow"},
    },
    buildup={"Ignite_Accumulation","Poison_Accumulation","Frost_Accumulation","Thunder_Accumulation",
        "Electrified_Accumulation","Bleed_Accumulation","BloodBurst_Accumulation","Water_Accumulation"},
    overrides={
        pbz_guard={field="bCanBeDamaged",boolean=true,fixed=false,label="Player damage guard / 玩家伤害防护"},
        pbz_speed={field="CustomTimeDilation",limit=5,label="Player actor speed / 玩家动作速度"},
        pbz_regen={field="ShachiRegen",attribute=true,limit=10,label="Sha-Chi regeneration / 杀气恢复"},
        pbz_walk={field="MaxWalkSpeed",movement=true,limit=5,label="Movement speed limit / 移动速度上限"},
        pbz_jump={field="JumpZVelocity",movement=true,limit=5,label="Jump velocity / 跳跃初速度"},
        pbz_gravity={field="GravityScale",movement=true,divide=true,limit=5,label="Reduced gravity / 降低重力"},
        pbz_floor={field="Health_Min",attribute=true,fixed=1,label="Health floor / 最低生命"},
        pbz_shachi_attack={field="ShachiAttack",attribute=true,limit=20,label="Sha-Chi attack / 杀气攻击"},
        pbz_physical={field="Amplification_Physical",attribute=true,bonus=true,limit=100,label="Physical amplification / 物理增幅"},
        pbz_elemental={field="Amplification_Elemental",attribute=true,bonus=true,limit=100,label="Elemental amplification / 元素增幅"},
        pbz_resist_physical={field="Resistance_Physical",attribute=true,bonus=true,limit=100,label="Physical resistance / 物理抗性"},
        pbz_resist_elemental={field="Resistance_Elemental",attribute=true,bonus=true,limit=100,label="Elemental resistance / 元素抗性"},
        pbz_resist_poise={field="Resistance_Poise",attribute=true,bonus=true,limit=100,label="Poise resistance / 韧性抗性"},
        pbz_heavy={field="HeavyAttack_ShachiCostReduction",attribute=true,bonus=true,limit=100,label="Heavy attack cost reduction / 重击杀气减耗"},
        pbz_no_delay={field="ShachiRegenCooldown",attribute=true,fixed=0,label="Recovery delay / 恢复延迟"},
        pbz_charge_rate={field="UltimateChargeGainRateMultiplier",attribute=true,limit=10,label="Charge gain / 充能速率"},
        pbz_dust_bonus={field="MindDustAdditiveMultiplier",attribute=true,bonus=true,limit=900,label="Dust gain / 残尘获取"},
        pbz_sprint={field="SprintSpeed",attribute=true,limit=5,label="Sprint speed / 冲刺速度"},
        pbz_jumps={field="JumpMaxCount",integer=true,ceiling=255,limit=10,label="Jump count / 跳跃次数"},
        pbz_acceleration={field="MaxAcceleration",movement=true,limit=5,label="Acceleration / 加速度"},
        pbz_air={field="AirControl",movement=true,fixed=1,ceiling=1,label="Air control / 空中操控"},
    },
    toggles={pbz_clean_guard=true,pbz_medicine=true,pbz_ammo=true,pbz_items=true,pbz_reforge=true},
    actions={pbz_cleanse=true,disable_all=true},
    refills={},
    amounts={pbz_damage={min=1,max=20,reset=1,default=2}},
}
for id,spec in pairs(C.resources) do
    C.toggles[id]=true
    C.refills[spec[3]]=id
    C.actions[spec[3]]=true
end
local legacy={pbz_speed=true,pbz_regen=true,pbz_walk=true,pbz_jump=true,pbz_gravity=true}
for id,spec in pairs(C.overrides) do
    if spec.fixed~=nil then C.toggles[id]=true
    else
        local reset=spec.bonus and 0 or 1
        C.amounts[id]={min=reset,max=spec.limit,reset=reset,default=legacy[id] and 2 or nil}
    end
end
for id,spec in pairs(C.progression.editors) do C.amounts[id]=spec end
for _,group in ipairs({C.toggles,C.amounts,C.mobility.actions,C.pack.actions}) do
    for id in pairs(group) do C.actions[id]=true end
end
function C.cleanup(action,enabled,amount)
    local range=C.amounts[action]
    return action=="disable_all" or C.toggles[action] and enabled==false
        or range and range.reset~=nil and amount==range.reset
end
return C
