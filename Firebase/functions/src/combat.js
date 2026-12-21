import { integer, requireThat } from './merge.js';

// Keep these IDs, tiers and slots in sync with LootRules and EquipmentRules.
export const chests = [
  ['armor_helmgolden','armor_heavyarmor','armor_gauntletsgold','weapon_shortsword','armor_magiccrown','weapon_magicstaff_01'],
  ['armor_gauntletssteel','armor_chestarmor','armor_helmsilver','weapon_scimitar_02','weapon_speargolden','weapon_dualswords'],
  ['armor_bonearmor','armor_helmetgray','armor_skullmask','weapon_axe_01','weapon_scimitar_01','weapon_spearsilver']
];
export const slots=['weapon','body','head'];
const fields=['equippedWeaponId','equippedBodyOutfitId','equippedHeadAccessoryId'];
const stats=(hp,atk,def,aspd)=>({hp,atk,def,aspd});
const loot=new Map();
for (const [index,group] of chests.entries()) {
  for(const code of group) {
    const slot=/^weapon_|gauntlets/.test(code)?0:/armor$/.test(code)?1:2;
    loot.set('chest-'+code,{slot,tier:3-index,set:false});
  }
}
function definition(id) {
  const reward=/^boss([123])-(weapon|body|head)$/.exec(id);
  return reward?{slot:slots.indexOf(reward[2]),tier:Number(reward[1]),set:true}:loot.get(id);
}
export const fits=(id,field)=>definition(id)?.slot===fields.indexOf(field);

function bossStats(id,stage) {
  if(!stage) return [null,stats(170,13,8,1),stats(340,25,15,1),stats(650,40,24,1.1)][id];
  const progress=(stage-1)/3;
  return stats(Math.round(680+100*progress),Math.round(41+3.6*progress),Math.round(25+2*progress),1.12+.02*progress);
}

// Build the combat snapshot from the account's equipment and level. Never
// trust uploaded hit points, damage, equipment abilities or simulation result.
export async function snapshot(ctx,p,lv,{id,bossId,masterStage}) {
  const cat=stats(100+10*(lv-1),5+lv-1,5+lv-1,1);
  const equippedEquipment=[],set=[0,0,0,0];
  for(const [slot,field] of fields.entries()) {
    const key=p[field];
    if(!key) continue;
    const gear=await ctx.get('Equipment',key), def=definition(key);
    requireThat(gear && integer(gear.level) && gear.level>0 && def?.slot===slot,'Invalid equipment.');
    const offset=gear.level-1;
    if(slot===0) cat.atk+=2*def.tier+.5*offset;
    else if(slot===1) cat.def+=2*def.tier+.5*offset;
    else cat.aspd+=.05*def.tier+.01*offset;
    if(def.set) set[def.tier]++;
    equippedEquipment.push({id:key,level:gear.level});
  }
  for(let tier=1;tier<=3;tier++) {
    if(set[tier]>=2) cat.hp=Math.round(cat.hp*(100+5*tier)/100);
    if(set[tier]===3) {cat.atk+=tier;cat.def+=tier;cat.aspd+=.02*tier;}
  }
  if(p.equippedHeadAccessoryId==='chest-armor_magiccrown') cat.aspd=Math.min(100,cat.aspd*1.1);
  if(p.equippedHeadAccessoryId==='chest-armor_helmgolden') cat.hp=Math.round(cat.hp*115/100);
  return {id,bossId,masterStage,cat,boss:bossStats(bossId,masterStage),equippedEquipment,equipmentAbilityVersion:2,
    outcome:0,experience:0,fishCoins:0,startedUtc:new Date(ctx.now).toISOString(),completedUtc:''};
}

// Reproduce the fixed-step Unity BattleSimulation, including its byte order,
// unsigned integer overflow, attack tie-breaks and deterministic ability rolls.
export function simulate({cat,boss,equippedEquipment}) {
  if(![cat,boss].every(x=>x.hp>0 && x.aspd>0 && x.aspd<=100 && Number.isFinite(x.atk+x.def+x.aspd))) return 4;
  const has=code=>equippedEquipment.some(item=>item.id==='chest-'+code);
  const critical=has('armor_gauntletsgold'), guard=has('armor_heavyarmor');
  const piercing=has('weapon_shortsword'), burst=has('weapon_magicstaff_01');
  const bytes=new DataView(new ArrayBuffer(8));
  let state=2166136261;
  function mix(value,whole=false) {
    if(whole) bytes.setBigInt64(0,BigInt(value),true);
    else bytes.setFloat64(0,value,true);
    for(let i=0;i<8;i++) state=Math.imul(state^bytes.getUint8(i),16777619)>>>0;
  }
  for(const s of [cat,boss]) {mix(s.hp,true);mix(s.atk);mix(s.def);mix(s.aspd);}
  mix(critical?1:0,true);mix(guard?1:0,true);
  if(!state) state=1;
  function roll(chance) {
    do { state^=state<<13;state^=state>>>17;state=(state^(state<<5))>>>0; } while(state>=4294967200);
    return state%100<chance;
  }
  let a=1,b=1,hp=cat.hp,enemy=boss.hp;
  while(hp>0 && enemy>0) {
    const ct=a/cat.aspd, bt=b/boss.aspd;
    const player=ct<=bt+1e-9;
    if((player?ct:bt)>120+1e-9) return 4;
    if(player) {
      const damage=Math.max(1,Math.round(cat.atk-.5*(piercing?boss.def*.8:boss.def)));
      enemy-=damage*((critical && roll(20)) || (burst && a%5===0) ? 2:1);
      a++;
    } else {
      if(!guard || !roll(10)) hp-=Math.max(1,Math.round(boss.atk-.5*cat.def));
      b++;
    }
  }
  return enemy<=0 ? 1 : 2;
}
