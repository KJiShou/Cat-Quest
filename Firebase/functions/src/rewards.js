import { integer, requireThat, occurrence, dayOf, SyncError } from './merge.js';
import { awardTask, awardFocus, carryTouches } from './petBond.js';

export function level(xp) {
  requireThat(integer(xp));
  let lv = 1;
  while (xp >= 100 + (lv-1)*25) { xp -= 100 + (lv-1)*25; lv++; }
  return lv;
}
const scale = (qty, lv) => Math.floor(qty * (lv + 9) / 10);
export function credit(p, xp, fish, tickets = 0) {
  const from = level(p.experience);
  p.experience += xp;
  const to = level(p.experience);
  p.fishCoins += fish + 5 * (to-from) * (from+to+1)/2;
  p.tickets += tickets + Math.floor(to/5) - Math.floor(from/5);
  requireThat(integer(p.tickets) && integer(p.fishCoins), 'Balance limit reached.');
}
function completionDay(ctx, row) {
  const at = Date.parse(row.completedUtc);
  requireThat(Number.isFinite(at) && at <= ctx.now + 300000, 'Check the device clock.', 409);
  const zone = ctx.zoneAt(at);
  return dayOf(zone,at);
}
async function daily(ctx, day) {
  const d = await ctx.get('RewardDays',day) ?? { day, rewardRulesInitialized:true };
  for (const name of ['taskExperience','taskFishCoins','taskTickets','focusMinutes','focusTickets']) d[name] ??= 0;
  return d;
}

// A device may reconnect after the account has moved across midnight.
// Charge the original day and propagate just this late debit into the
// allowances that inherited it. Do not move its history or daily goal count.
async function allowance(ctx,day,at) {
  const later=new Set(ctx.meta.zones.filter(z=>z.at>at && z.linked?.includes(day)).map(z=>z.day));
  const boundary=ctx.meta.zones.findLast(z=>z.at<=at);
  const siblings=new Set(boundary?.day===day ? boundary.linked : []);
  const days=[await daily(ctx,day)];
  for(const next of later) {
    days.push(await daily(ctx,next));
    siblings.add(next);
  }
  return {
    siblings,
    used(field) { return Math.max(...days.map(d=>d[field])); },
    charge(delta) {
      for(const d of days) {
        for(const [field,amount] of Object.entries(delta)) d[field]+=amount;
        if('taskExperience' in delta) d.firstTaskSettled=true;
        ctx.put('RewardDays',d.day,d);
      }
    }
  };
}

// A zone jump across midnight must not mint a fresh set of allowances or
// another claim for a task just settled in the previous zone. Keep the
// original receipts on their historical dates and carry only eligibility.
export async function changeZone(ctx,zone) {
  const before=dayOf(ctx.meta.zone,ctx.now), after=dayOf(zone,ctx.now);
  const previous=ctx.meta.zones.at(-1);
  const linked=previous?.day===before ? previous.linked??[] : [];
  const entry={at:ctx.now,zone,day:after,linked:[...new Set([...linked,before])].filter(d=>d!==after)};
  if(before!==after) {
    await carryTouches(ctx,before,after);
    const old=await daily(ctx,before);
    const next=await daily(ctx,after);
    for(const name of ['taskExperience','taskFishCoins','taskTickets','focusMinutes','focusTickets'])
      next[name]=Math.max(next[name],old[name]);
    for(const name of ['questsClaimed','focusClaimed','firstQuestClaimed','firstTaskSettled'])
      if(old[name]) next[name]=true;
    ctx.put('RewardDays',after,next);
  }
  ctx.meta.zone=zone;
  ctx.meta.zones.push(entry);
}

// Editing the repeat rule can move today's checkbox between two keys. Keep
// the original history ID and date, and carry only its state to the new key.
export async function carryCompletion(ctx,task,day) {
  const from=occurrence(task.id,task.daily?'once':day);
  const toDay=task.daily?day:'once';
  const to=occurrence(task.id,toDay);
  const history=await ctx.get('Receipts',from);
  if(!history || await ctx.get('Receipts',to)) return;
  const paid=await ctx.get('History',history.id);
  if(!paid || paid.completedLocalDay!==day) return;
  const prior=await ctx.get('Occurrences',from);
  ctx.put('Occurrences',to,{taskId:task.id,day:toDay,completed:!paid.revoked,rewardGranted:true,
    completedSubtaskIds:prior?.completedSubtaskIds??[]});
}

export async function complete(ctx, h, undo, base) {
  const day = completionDay(ctx,h);
  const task = await ctx.get('Tasks',h.taskId,true);
  requireThat(task && task.id===h.taskId && (h.day==='once')===!h.snapshot.daily, 'Task date changed.',409);
  const shifted=h.day!=='once' && h.day!==day;
  if(shifted) {
    // Another device changed the account zone while this device was offline.
    // Send the authoritative old slot too, to undo the local prediction.
    const original=occurrence(h.taskId,h.day);
    ctx.put('Occurrences',original,await ctx.get('Occurrences',original));
    h.day=day;
  }
  const oid = occurrence(h.taskId,h.day);
  const receipt = await ctx.get('Receipts',oid);
  const o = await ctx.get('Occurrences',oid) ?? { taskId:h.taskId, day:h.day };
  const existing = receipt && await ctx.get('History',receipt.id);
  const converted=task.daily!==h.snapshot.daily;
  if(!existing && (converted || o.rewardGranted)) {
    const otherDay=h.day==='once'?day:'once';
    const otherReceipt=await ctx.get('Receipts',occurrence(h.taskId,otherDay));
    const other=otherReceipt && await ctx.get('History',otherReceipt.id);
    if(other?.completedLocalDay===day) {
      // Two offline predictions may have distinct IDs *and* distinct keys.
      // Remove the unconfirmed prediction on every device, including its author.
      if(h.id!==other.id && !await ctx.get('History',h.id)) ctx.put('History',h.id,null);
      ctx.put('History',other.id,other);
      ctx.put('Occurrences',oid,{...o,completed:!other.revoked,rewardGranted:true,
        completedSubtaskIds:other.snapshot.subtasks.map(s=>s.id)});
      return;
    }
  }
  // Undo doesn't refund the daily allowance. Re-completing reuses the receipt.
  if (existing) {
    // A late duplicate from a different device is not an explicit redo.
    if ((undo && !existing.revoked) || (!undo && existing.revoked && base?.revoked)) {
      if (undo) {
        const old = await ctx.get('Progress',existing.completedLocalDay) ?? { count:0, seconds:0 };
        old.count = Math.max(0,old.count-1);
        ctx.put('Progress',existing.completedLocalDay,old);
      } else {
        const next = await ctx.get('Progress',day) ?? { count:0, seconds:0 };
        next.count++;
        ctx.put('Progress',day,next);
        existing.completedUtc = h.completedUtc;
        existing.completedLocalDay = day;
        existing.snapshot=h.snapshot;
        existing.tagNames=h.tagNames??[];
        existing.tagColors=h.tagColors??[];
      }
      existing.revoked = undo;
      o.completed = !undo;
    }
    ctx.put('History',existing.id,existing);
    // Normal duplicates are replaced by occurrence in SQLite. Only a clock
    // correction can leave a prediction under a different occurrence key.
    if(shifted && h.id!==existing.id && !await ctx.get('History',h.id)) ctx.put('History',h.id,null);
    ctx.put('Occurrences',oid,o);
    if(converted) await carryCompletion(ctx,task,day);
    return;
  }
  requireThat(!undo && !await ctx.get('History',h.id), 'Completion is no longer current.', 409);
  const p = await ctx.get('Profile','profile'), lv = level(p.experience);
  const quota=await allowance(ctx,day,Date.parse(h.completedUtc));
  const difficulty = task.difficulty;
  // A change from one-off to daily may carry a previously settled occurrence.
  let granted = o.rewardGranted === true;
  if(h.snapshot.daily) {
    for(const other of quota.siblings) {
      if((await ctx.get('Occurrences',occurrence(h.taskId,other)))?.rewardGranted) { granted=true; break; }
    }
  }
  const xp = granted ? 0 : Math.max(0, Math.min(scale([15,25,40][difficulty],lv),scale(150,lv)-quota.used('taskExperience')));
  const fish = granted ? 0 : Math.max(0, Math.min(scale([6,10,16][difficulty],lv),scale(60,lv)-quota.used('taskFishCoins')));
  credit(p,xp,fish);
  if(!granted) awardTask(p);
  quota.charge({taskExperience:xp,taskFishCoins:fish});
  Object.assign(h,{ completedLocalDay:day, rewardedLocalDay:day, experience:xp, fishCoins:fish, tickets:0, revoked:false });
  Object.assign(o,{ completed:true,rewardGranted:true,completedSubtaskIds:h.snapshot.subtasks.map(s=>s.id) });
  const progress = await ctx.get('Progress',day) ?? { count:0,seconds:0 };
  progress.count++;
  ctx.put('Progress',day,progress);
  ctx.put('Receipts',oid,{ id:h.id });
  ctx.put('History',h.id,h);
  ctx.put('Occurrences',oid,o);
  ctx.put('Profile','profile',p);
  if(converted) await carryCompletion(ctx,task,day);
}

export function insertInterval(intervals,start,end) {
  let novel = end-start;
  const merged = [];
  for (const [a,b] of intervals) {
    novel -= Math.max(0,Math.min(end,b)-Math.max(start,a));
  }
  for (const pair of [...intervals,[start,end]].sort((a,b)=>a[0]-b[0])) {
    const last = merged.at(-1);
    if (last && pair[0]<=last[1]) last[1] = Math.max(pair[1],last[1]);
    else merged.push([...pair]);
  }
  return { novel:Math.max(0,novel), merged };
}

export async function focus(ctx,s,command) {
  const old = await ctx.get('FocusSessions',s.id) ?? await ctx.get('OfflineFocus',s.id);
  if (old && old.status !== 0) { ctx.put('FocusSessions',s.id,old); return; }
  if (command === 'BeginFocusAsync') {
    if (old) return;
    requireThat(s.status === 0 && Date.parse(s.startedUtc)<=ctx.now+300000 &&
      (s.mode===1 || integer(s.focusDurationSeconds,s.mode===2?10800:3600) && s.focusDurationSeconds>=60));
    s.rewardLevel = level((await ctx.get('Profile','profile')).experience);
    Object.assign(s,{experience:0,fishCoins:0,tickets:0,eligibleSeconds:0,eligibleMinutes:0,rewardedMinutes:0});
    if(ctx.meta.timer && ctx.meta.timer!==s.id) {
      // If this was a completed offline session its finish is still in the
      // journal. Keep its start privately without broadcasting a second timer.
      ctx.put('OfflineFocus',s.id,s);
      ctx.put('FocusSessions',s.id,null);
    } else {
      ctx.meta.timer = s.id;
      ctx.put('FocusSessions',s.id,s);
    }
    return;
  }
  requireThat(old && (command === 'FinishFocusAsync' || command === 'CancelFocusAsync'));
  if (ctx.meta.timer === s.id) ctx.meta.timer = '';
  else ctx.put('OfflineFocus',s.id,null);
  if (command === 'CancelFocusAsync') {
    old.status = 3; old.completedUtc=s.completedUtc;
    ctx.put('FocusSessions',old.id,old);
    return;
  }
  requireThat([1,2].includes(s.status) && Number.isFinite(s.elapsedSeconds) && s.elapsedSeconds>=0);
  const started=Date.parse(old.startedUtc);
  // Resuming a suspended app may deliver a fully elapsed countdown hours
  // after its scheduled end. Stopwatch and early-stop actions keep their times.
  if(s.status===1 && old.mode!==1) {
    const due=started+old.focusDurationSeconds*1000;
    if(Date.parse(s.completedUtc)>due) s.completedUtc=new Date(due).toISOString();
  }
  const day = completionDay(ctx,s), end = Date.parse(s.completedUtc);
  const seconds = Math.min(s.elapsedSeconds,14400,old.mode===1 ? 14400 : old.focusDurationSeconds,
    Math.max(0,(end-started)/1000 + 1));
  const start = started, finish=started+Math.round(seconds*1000);
  let novel = 0;
  // Use UTC-day intervals even when an account crosses midnight or travels.
  for (let a=start; a<finish;) {
    const bucket = Math.floor(a/86400000), b=Math.min(finish,(bucket+1)*86400000);
    const slots = await ctx.get('Intervals',String(bucket));
    const added = insertInterval(slots?.items ?? [],a,b);
    ctx.put('Intervals',String(bucket),{items:added.merged});
    novel+=added.novel; a=b;
  }
  const quota=await allowance(ctx,day,end), p = await ctx.get('Profile','profile');
  const minutes=Math.floor(novel/60000), eligible=Math.min(minutes,Math.max(0,480-quota.used('focusMinutes')));
  const tickets=Math.min(Math.floor(minutes/25),Math.max(0,10-quota.used('focusTickets')));
  const xp=Math.floor(eligible*(old.rewardLevel+9)/20), fish=scale(Math.floor(eligible/5),old.rewardLevel);
  credit(p,xp,fish,tickets);
  await awardFocus(ctx,p,day,novel);
  quota.charge({focusMinutes:eligible,focusTickets:tickets});
  Object.assign(old,{status:s.status,completedUtc:s.completedUtc,rewardDay:day,elapsedSeconds:novel/1000,
    eligibleMinutes:minutes,eligibleSeconds:novel/1000,rewardedMinutes:eligible,rawTickets:Math.floor(minutes/25),
    experience:xp,fishCoins:fish,tickets});
  const progress = await ctx.get('Progress',day) ?? { count:0,seconds:0 };
  progress.seconds+=novel/1000;
  ctx.put('Progress',day,progress);
  ctx.put('FocusSessions',s.id,old);
  ctx.put('Profile','profile',p);
}

export async function claimGoal(ctx,row) {
  const today=dayOf(ctx.meta.zone,ctx.now);
  requireThat(row.day === today,'Daily goals have refreshed.',409);
  const d=await daily(ctx,today), p=await ctx.get('Profile','profile');
  const progress=await ctx.get('Progress',today) ?? {count:0,seconds:0};
  const goal=['quests','focus','firstQuest'].find(g=>row[g+'Claimed']&&!d[g+'Claimed']);
  if (!goal) throw new SyncError('Already collected. Sync and try again.');
  const ok = goal === 'focus' ? progress.seconds>=1500 : progress.count >= (goal==='quests'?3:1);
  requireThat(ok,'Finish the daily goal before collecting.',409);
  const lv=level(p.experience), xp=scale(goal==='quests'?20:10,lv), fish=scale(goal==='quests'?10:5,lv);
  const tickets=goal==='quests'?3:goal==='firstQuest' && !d.taskTickets?1:0;
  credit(p,xp,fish,tickets);
  p.equipmentUnlocked=true;
  d[goal+'Claimed']=true;
  const prefix=goal==='focus'?'focusGoal':goal;
  d[prefix+'Experience']=xp;
  d[prefix+'FishCoins']=fish;
  if (goal==='firstQuest') d.taskTickets+=tickets;
  if (goal==='quests') d.questsTickets=tickets;
  ctx.put('RewardDays',today,d);
  ctx.put('Profile','profile',p);
}
