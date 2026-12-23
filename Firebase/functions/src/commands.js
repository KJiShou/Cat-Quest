import { isDeepStrictEqual as same } from 'node:util';
import { requireThat, checkRecord, parse, merge, key, zoneOffset, members, occurrence, validDay, dayOf, SyncError } from './merge.js';
import { changeZone, complete, carryCompletion, focus } from './rewards.js';
import { economy, onlineCommands } from './economy.js';
import { fits } from './combat.js';
import { initializeBond, touch } from './petBond.js';

export function readRows(data) {
  requireThat(Array.isArray(data) && data.length<=375);
  const seen=new Set();
  return data.map(r=>{
    const value=parse(r), base=parse(r,'before');
    checkRecord(r.kind,r.id,value);
    if(base) checkRecord(r.kind,r.id,base);
    requireThat(!seen.has(key(r.kind,r.id)));
    seen.add(key(r.kind,r.id));
    return {kind:r.kind,id:r.id,value,base};
  });
}

const gearFields=['equippedWeaponId','equippedBodyOutfitId','equippedHeadAccessoryId'];

// Currency and receipt fields must never be copied from a profile choice.
// Compare only the changed name or individual loadout slot.
async function mergeProfile(ctx,op,profile,field,base,mine,conflictId) {
  requireThat(typeof mine==='string');
  if(field==='username')
    requireThat(mine.trim().length>0 && mine.length<=20 && !/[<>\x00-\x1f]/.test(mine));
  else
    requireThat(gearFields.includes(field) && (!mine || profile.equipmentUnlocked && fits(mine,field) && await ctx.get('Equipment',mine)));
  const current=profile[field]??'';
  const merged=merge(base??'',mine,current,field);
  if(merged.conflicts.length) {
    const id=conflictId??(op.id+'-'+ctx.conflictIndex++);
    const part=v=>JSON.stringify({[field]:v??''});
    ctx.put('Conflicts',id,{id,kind:'Profile',target:'profile',fields:[field],
      original:part(base),mine:part(mine),remote:part(current)});
  } else if(conflictId) ctx.put('Conflicts',conflictId,null);
  profile[field]=merged.value;
}

async function saveEdit(ctx,op,kind,id,remote,value) {
  if(value) checkRecord(kind,id,value);
  if(kind==='Tasks' && value && remote && value.daily!==remote.daily)
    await carryCompletion(ctx,value,validDay(op.day)?op.day:dayOf(ctx.meta.zone,ctx.now));
  ctx.put(kind,id,value);
}

async function editable(ctx,op,{kind,id,base,value}) {
  const remote=await ctx.get(kind,id);
  if(kind==='Profile') {
    requireThat(remote && base && value);
    const fields=op.command==='RenamePlayerAsync'?['username']:gearFields;
    const next={...remote};
    for(const k of fields) if((value[k]??'')!==(base[k]??''))
      await mergeProfile(ctx,op,next,k,base[k],value[k]??'');
    ctx.put(kind,id,next);
    return;
  }
  if(kind==='Tutorial') {
    if (value) ctx.put(kind,id,remote?{...value,read:[...new Set([...(remote.read??[]),...(value.read??[])])],
      taskStep:Math.max(remote.taskStep??0,value.taskStep??0),dismissed:!!(remote.dismissed||value.dismissed)}:value);
    return;
  }
  if(kind==='Mail') {
    requireThat(value?.state===1);
    ctx.put(kind,id,{state:Math.max(remote?.state??0,1)});
    return;
  }
  if(kind==='Occurrences') {
    if(!value) return;
    const o=remote ?? {taskId:value.taskId,day:value.day,completed:false,rewardGranted:false,completedSubtaskIds:[]};
    if(!o.completed) o.completedSubtaskIds=members(base?.completedSubtaskIds,value.completedSubtaskIds,o.completedSubtaskIds);
    if(value.rewardGranted && !o.rewardGranted) {
      const other=await ctx.get('Occurrences',occurrence(value.taskId,value.day==='once'?op.day:'once'));
      if(other?.rewardGranted) { o.rewardGranted=true; o.completed=other.completed; }
    }
    ctx.put(kind,id,o);
    return;
  }
  requireThat(['Tasks','Tags'].includes(kind),'Unexpected edit.');
  const result=merge(base,value,remote);
  if(result.conflicts.length) {
    // Save both candidates with the independently merged fields already applied.
    const mine=merge(base,remote,value).value;
    const cid=op.id+'-'+ctx.conflictIndex++;
    ctx.put('Conflicts',cid,{id:cid,kind,target:id,fields:result.conflicts,
      original:JSON.stringify(base),mine:mine?JSON.stringify(mine):'',remote:result.value?JSON.stringify(result.value):''});
  }
  await saveEdit(ctx,op,kind,id,remote,result.value);
}

async function resolve(ctx,op) {
  requireThat(['remote','mine','edit'].includes(op.choice) && typeof op.conflict==='string');
  const c=await ctx.get('Conflicts',op.conflict);
  if(!c) throw new SyncError('Another device resolved this conflict. Refresh first.');
  const current=await ctx.get(c.kind,c.target);
  const base=c.remote?JSON.parse(c.remote):null;
  const value=op.choice==='remote'?base:op.choice==='mine'?(c.mine?JSON.parse(c.mine):null):parse(op);
  if(op.choice==='edit') requireThat(value);
  if(c.kind==='Profile') {
    const field=c.fields[0];
    const next={...current};
    await mergeProfile(ctx,op,next,field,base[field],value[field],c.id);
    ctx.put(c.kind,c.target,next);
    return;
  }
  checkRecord(c.kind,c.target,value);
  // A third device may have edited the same field while the dialog was open.
  if(!same(current,base)) {
    const next=merge(base,value,current);
    if(next.conflicts.length) {
      const alternative=merge(base,current,value).value;
      ctx.put('Conflicts',c.id,{...c,fields:next.conflicts,original:c.remote,
        remote:next.value?JSON.stringify(next.value):'',mine:alternative?JSON.stringify(alternative):''});
      await saveEdit(ctx,op,c.kind,c.target,current,next.value);
      return;
    }
    await saveEdit(ctx,op,c.kind,c.target,current,next.value);
  } else await saveEdit(ctx,op,c.kind,c.target,current,value);
  ctx.put('Conflicts',c.id,null);
}

export async function apply(ctx,op) {
  if(op.command==='zone') {
    zoneOffset(op.zone,ctx.now);
    if(op.zone!==ctx.meta.zone) await changeZone(ctx,op.zone);
    return;
  }
  if(op.command==='resolve') return resolve(ctx,op);
  const rows=readRows(op.rows);
  if(onlineCommands.has(op.command)) return economy(ctx,op.command,rows);
  if(op.command==='InitializePetBond' || op.command==='PetTouchAsync') {
    const profile=await initializeBond(ctx);
    if(op.command==='PetTouchAsync') return touch(ctx,op,rows,profile);
    return;
  }
  if(['CompleteAsync','UndoCompletionAsync','FinishFocusAsync'].includes(op.command)) await initializeBond(ctx);
  if(op.command==='CompleteAsync' || op.command==='UndoCompletionAsync') {
    const receipt=rows.find(r=>r.kind==='History');
    requireThat(receipt?.value);
    return complete(ctx,receipt.value,op.command==='UndoCompletionAsync',receipt.base);
  }
  if(['BeginFocusAsync','CancelFocusAsync','FinishFocusAsync'].includes(op.command)) {
    const s=rows.find(r=>r.kind==='FocusSessions')?.value;
    requireThat(s);
    return focus(ctx,s,op.command);
  }
  const allowed={
    SqlUpsertAsync:['Tasks','Occurrences','Tutorial'],DeleteAsync:['Tasks'],SetSubtaskAsync:['Occurrences'],
    SqlSaveTagAsync:['Tags'],DeleteTagAsync:['Tasks','Tags'],RenamePlayerAsync:['Profile'],
    EquipAsync:['Profile'],UnequipAsync:['Profile'],AutoEquipAsync:['Profile'],
    InitializeTutorialAsync:['Tutorial'],SaveTutorialAsync:['Tutorial'],
    ObserveMailVersionAsync:['Mail'],ReadLetterAsync:['Mail'],DeleteLetterAsync:['Mail'],
    ImportTasks:['Tasks','Occurrences','Tags']
  };
  requireThat(Object.hasOwn(allowed,op.command) && rows.length>0,'Unknown action.');
  for(const row of rows) {
    requireThat(allowed[op.command].includes(row.kind),'Unexpected record type.');
    if(op.command==='ImportTasks') requireThat(row.value && !row.base && !row.value.completed && !row.value.rewardGranted);
    await editable(ctx,op,row);
  }
}
