import { randomInt } from 'node:crypto';
import { integer, requireThat, SyncError } from './merge.js';
import { claimGoal, credit, level } from './rewards.js';

import { chests, slots, snapshot, simulate } from './combat.js';

export const onlineCommands = new Set(['ExchangeBossTicketAsync','DrawLootAsync','UpgradeEquipmentAsync',
  'ClaimDailyGoalAsync','ClaimEquipmentAsync','BeginBattleAsync','ResolveBattleAsync','ClaimLetterAsync','ClaimVersionGiftAsync']);

function debit(p, currency, amount) {
  requireThat(integer(amount) && p[currency] >= amount, 'Insufficient balance. Sync and try again.',409);
  p[currency] -= amount;
}
function fresh(ok) { requireThat(ok,'Progress changed on another device. Sync and try again.',409); }
async function draw(ctx,p,request) {
  const {id,count}=request;
  requireThat(count===1 || count===10);
  fresh(!ctx.meta.battle && !await ctx.get('LootReceipts',id));
  debit(p,'tickets',count);
  const receipt={id,count,completedUtc:new Date(ctx.now).toISOString(),drops:[]};
  for(let n=0;n<count;n++) {
    const roll=randomInt(100), group=roll===0?0:roll<11?1:2;
    const itemId='chest-'+chests[group][randomInt(6)];
    const duplicateFish=await ctx.get('Equipment',itemId) ? [300,25,5][group] : 0;
    if(!duplicateFish) ctx.put('Equipment',itemId,{id:itemId,level:1});
    p.fishCoins+=duplicateFish;
    receipt.drops.push({itemId,duplicateFish});
  }
  p.equipmentUnlocked=true;
  ctx.put('LootReceipts',id,receipt);
}

async function battle(ctx,p,input,begin) {
  const old=await ctx.get('Battles',input.id);
  if(begin) {
    const {bossId,masterStage}=input;
    fresh(!old && !ctx.meta.battle);
    requireThat([1,2,3].includes(bossId) && integer(masterStage) && input.outcome===0);
    const lv=level(p.experience);
    fresh(lv>=5);
    if(masterStage>0) {
      fresh(masterStage===p.masterStage && bossId===1+(masterStage-1)%3 && (await ctx.get('BossProgress','3'))?.wins>0);
    } else if(bossId>1) {
      fresh(lv>=10*(bossId-1) && (await ctx.get('BossProgress',String(bossId-1)))?.wins>0);
    }
    debit(p,'tickets',1);
    ctx.meta.battle=input.id;
    ctx.put('Battles',input.id,await snapshot(ctx,p,lv,input));
    return;
  }
  fresh(old && old.outcome===0 && ctx.meta.battle===old.id);
  requireThat([1,2,3,4].includes(input.outcome));
  ctx.meta.battle='';
  old.outcome=input.outcome>=3 ? input.outcome : simulate(old);
  old.completedUtc=new Date(ctx.now).toISOString();
  if(old.outcome===4) p.tickets++;
  // Only a victory computed from the locked server snapshot earns rewards.
  if(old.outcome===1) {
    if(old.masterStage>0) {
      fresh(p.masterStage===old.masterStage);
      old.experience=50+10*old.masterStage;
      old.fishCoins=25+5*old.masterStage;
      p.masterStage++;
    } else {
      const id=String(old.bossId), progress=await ctx.get('BossProgress',id);
      fresh(progress);
      progress.wins++;
      old.experience=progress.wins===1 ? [0,30,60,100][old.bossId] : 10*old.bossId;
      if([5,10,15].includes(progress.wins)) progress.pendingClaims++;
      else if(progress.claimedComponents===3) old.fishCoins=10*old.bossId;
      ctx.put('BossProgress',id,progress);
    }
    credit(p,old.experience,old.fishCoins);
  }
  ctx.put('Battles',old.id,old);
}

export async function economy(ctx,command,rows) {
  const p=await ctx.get('Profile','profile');
  function read(kind) {
    const row=rows.find(r=>r.kind===kind);
    requireThat(row?.value);
    return row.value;
  }
  switch(command) {
    case 'ClaimDailyGoalAsync': return claimGoal(ctx,read('RewardDays'));
    case 'ExchangeBossTicketAsync': {
      const request=read('Profile');
      const previous=rows.find(r=>r.kind==='Profile').base;
      const {lastTicketExchangeQuantity:q,lastTicketExchangeId:id}=request;
      requireThat(integer(q) && q>0 && /^[0-9a-f]{32}$/i.test(id));
      fresh((previous?.lastTicketExchangeId||'')===(p.lastTicketExchangeId||'') && p.lastTicketExchangeId!==id);
      debit(p,'fishCoins',q*100);
      p.tickets+=q;
      p.lastTicketExchangeId=id;
      p.lastTicketExchangeQuantity=q;
      break;
    }
    case 'DrawLootAsync': await draw(ctx,p,read('LootReceipts')); break;
    case 'BeginBattleAsync':
    case 'ResolveBattleAsync': await battle(ctx,p,read('Battles'),command==='BeginBattleAsync'); break;
    case 'UpgradeEquipmentAsync': {
      const receipt=read('EquipmentUpgrades'), from=receipt.fromLevel, to=receipt.toLevel||from+1;
      const item=await ctx.get('Equipment',receipt.itemId);
      fresh(!ctx.meta.battle && p.equipmentUnlocked && item && item.level===from && !await ctx.get('EquipmentUpgrades',receipt.id));
      requireThat(integer(from) && integer(to,level(p.experience)) && to>from);
      debit(p,'fishCoins',(to-from)*(20+5*(from+to-1))/2);
      ctx.put('Equipment',item.id,{...item,level:to});
      ctx.put('EquipmentUpgrades',receipt.id,receipt);
      break;
    }
    case 'ClaimEquipmentAsync': {
      const {id}=read('Equipment');
      const parts=/^boss([123])-(weapon|body|head)$/.exec(id);
      requireThat(parts);
      const prog=await ctx.get('BossProgress',parts[1]);
      fresh(!ctx.meta.battle && p.equipmentUnlocked && !await ctx.get('Equipment',id) &&
        prog?.pendingClaims>0 && prog.wins>=5*(slots.indexOf(parts[2])+1));
      prog.pendingClaims--; prog.claimedComponents++;
      ctx.put('Equipment',id,{id,level:1});
      ctx.put('BossProgress',parts[1],prog);
      break;
    }
    case 'ClaimLetterAsync':
    case 'ClaimVersionGiftAsync': {
      const id=rows.find(r=>r.kind==='Mail')?.id;
      fresh(id && (await ctx.get('Mail',id))?.state!==2 && !await ctx.get('Mail','mail-deleted:'+id));
      const reward=await ctx.gift(id);
      fresh(reward && (!id.startsWith('version-bonus:') || await ctx.get('Mail','mail-bonus:'+id.slice(14))));
      credit(p,reward.experience,reward.fishCoins,reward.bossTickets);
      ctx.put('Mail',id,{state:2});
      break;
    }
    default: throw new SyncError('Unsupported action.',400);
  }
  requireThat(integer(p.tickets) && integer(p.fishCoins));
  ctx.put('Profile','profile',p);
}
