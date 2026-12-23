import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { initializeApp } from 'firebase-admin/app';
import { getFirestore } from 'firebase-admin/firestore';
import { dispatch, hash } from '../src/store.js';
import { merge, dayOf, members } from '../src/merge.js';
import { insertInterval } from '../src/rewards.js';
import { snapshot, simulate, fits } from '../src/combat.js';

const id=()=>randomBytes(16).toString('hex');
const db=process.env.FIRESTORE_EMULATOR_HOST?.match(/^(localhost|127\.0\.0\.1):\d+$/)
  ? getFirestore(initializeApp({ projectId:'demo-catquest-sync' })) : null;
const integration=(name,fn)=>test(name,{skip:db?false:'Run with the local Firestore emulator'},fn);
const task={id:'t',title:'Read',description:'',difficulty:1,subtasks:[],tagIds:[],daily:true,date:'2026-01-01'};
const profile={experience:100,fishCoins:100,tickets:2,lastTicketExchangeId:'',equipmentUnlocked:true,masterStage:1};
const row=(kind,id,value,base)=>({kind,id,json:value?JSON.stringify(value):'',before:base?JSON.stringify(base):''});
const read=(out,kind)=>JSON.parse(out.rows.find(r=>r.kind===kind)?.json||'null');
const now=Date.parse('2026-08-08T09:00:00Z');
async function issue() {
  const code=id();
  await db.collection('syncCodes').doc(hash(code.toUpperCase())).create({createdAt:now});
  return code;
}
async function setup(player=profile,other=[]) {
  const uid=id(), epoch=id();
  const send=req=>dispatch(db,uid,req,now);
  const push=(command,rows,extra={})=>send({action:'push',epoch,id:id(),command,rows,rev:0,...extra});
  await send({action:'redeem',code:await issue()});
  const seed={epoch:'',rev:0,stage:epoch,zone:'Asia/Kuala_Lumpur'};
  await send({...seed,action:'stage',page:0,rows:[row('Profile','profile',player),row('Tasks','t',task),...other]});
  await send({...seed,action:'activate',page:1});
  return {send,push,epoch,uid};
}
test('three-way merge preserves unrelated changes, subtask identity and membership',()=>{
  const a={id:'a',title:'A'}, b={id:'b',title:'B'};
  const out=merge(task,{...task,title:'Read a book',subtasks:[a]},{...task,description:'Tonight',subtasks:[b]});
  assert.deepEqual(out.conflicts,[]);
  assert.deepEqual(out.value,{...task,title:'Read a book',description:'Tonight',subtasks:[b,a]});
  assert.deepEqual(members(['a'],['b'],['a','c']),['c','b']);
  assert.deepEqual(merge(task,null,{...task,title:'Updated'}).conflicts,['delete / edit']);
});
test('interval union and account-local calendar are independent of device clock zone',()=>{
  assert.deepEqual(insertInterval([[0,25]],10,35),{novel:10,merged:[[0,35]]});
  assert.deepEqual(insertInterval([[1,2],[4,5]],0,6),{novel:4,merged:[[0,6]]});
  assert.equal(dayOf('Asia/Kuala_Lumpur',Date.parse('2026-01-05T15:30Z')),'2026-01-05');
  assert.equal(dayOf('UTC+09:00',Date.parse('2026-01-05T15:30Z')),'2026-01-06');
});
test('incompatible start and end date edits require a choice instead of invalidating the schedule',()=>{
  const base={...task,repeatUntil:'2026-08-20'};
  const later={...base,date:'2026-08-17'};
  const shorter={...base,repeatUntil:'2026-08-12'};
  const out=merge(base,later,shorter);
  assert.deepEqual(out.conflicts,['schedule']);
  assert.deepEqual(out.value,shorter);
  assert.deepEqual(merge(base,shorter,later).value,later);
});
integration('locked accounts cannot read a snapshot, submit a change, or claim a different account save',async()=>{
  const {epoch,push}=await setup();
  const uid=id();
  const request={action:'snapshot',epoch,rev:0};
  await assert.rejects(dispatch(db,uid,request),e=>e.status===403);
  await assert.rejects(dispatch(db,uid,{action:'push',epoch,id:id()}),e=>e.status===403);
  await dispatch(db,uid,{action:'redeem',code:await issue()});
  await assert.rejects(dispatch(db,uid,request),e=>e.status===409);
  await assert.rejects(push('ImportTasks',[row('Profile','profile',{...profile,fishCoins:50000})]));
  await assert.rejects(push('DeleteAsync',[row('RewardDays','2026-08-08',null)]));
  await assert.rejects(push('SqlUpsertAsync',[row('Tasks','t',{...task,date:'2026-02-30'},task)]));
});
integration('undo, a delayed duplicate and explicit redo keep the original receipt and daily goal count',async()=>{
  const {push,send,epoch}=await setup();
  const rows=completion(), h=JSON.parse(rows[0].json);
  const first=read(await push('CompleteAsync',rows),'History');
  const revoked=read(await push('UndoCompletionAsync',[row('History',h.id,{...first,revoked:true},first)]),'History');
  assert.equal(revoked.revoked,true);
  const delayed=read(await push('CompleteAsync',completion()),'History');
  assert.equal(delayed.revoked,true);
  const restored=read(await push('CompleteAsync',[row('History',h.id,first,revoked)]),'History');
  assert.equal(restored.revoked,false);
  assert.equal(restored.id,h.id);
  const data=await send({action:'snapshot',epoch,rev:4});
  assert.equal(read(data,'Profile').experience,127);
  assert.equal(read(data,'Profile').petBond.points,3);
  assert.equal(data.rows.filter(r=>r.kind==='History').length,1);
});
integration('two starts expose one shared timer and two devices ending it receive one settlement',async()=>{
  const {push,send,epoch}=await setup();
  const begin=async()=>{
    const s={id:id(),status:0,mode:0,focusDurationSeconds:1500,startedUtc:new Date(now-1500000).toISOString()};
    await push('BeginFocusAsync',[row('FocusSessions',s.id,s)]);
    return s;
  };
  const sessions=await Promise.all([begin(),begin()]);
  const snapshot=await send({action:'snapshot',epoch,rev:2});
  assert.equal(snapshot.rows.filter(r=>r.kind==='FocusSessions').length,1);
  const s=sessions.find(x=>x.id===snapshot.timer);
  const finish=()=>push('FinishFocusAsync',[row('FocusSessions',s.id,
    {...s,status:1,completedUtc:new Date(now).toISOString(),elapsedSeconds:1500},s)]);
  await Promise.all([finish(),finish()]);
  const done=await send({action:'snapshot',epoch,rev:4});
  assert.equal(done.timer,'');
  assert.equal(read(done,'Profile').tickets,3);
  assert.equal(read(done,'RewardDays').focusMinutes,25);
  assert.equal(done.rows.filter(r=>r.kind==='FocusSessions').length,1);
});
integration('crossing midnight by changing the account time zone does not refresh earned rewards',async()=>{
  const {push,send,epoch,uid}=await setup();
  const h=JSON.parse(completion()[0].json);
  h.day='2026-08-08';
  h.completedUtc=new Date(now-60000).toISOString();
  await push('CompleteAsync',[row('History',h.id,h)]);
  await push('zone',[],{zone:'UTC-12:00',rev:1});
  const later={...h,id:id(),day:'2026-08-07',completedUtc:new Date(now+1000).toISOString()};
  await dispatch(db,uid,{action:'push',epoch,id:id(),command:'CompleteAsync',rows:[row('History',later.id,later)]},now+2000);
  const result=await send({action:'snapshot',epoch,rev:3});
  assert.equal(read(result,'Profile').experience,127);
  const receipts=result.rows.filter(r=>r.kind==='History').map(r=>JSON.parse(r.json));
  assert.equal(receipts.find(r=>r.id===h.id).rewardedLocalDay,'2026-08-08');
  assert.equal(receipts.find(r=>r.id===later.id).experience,0);
});
integration('an offline completion from before a time zone change cannot pay again after the new date settles',async()=>{
  const {push,send,epoch,uid}=await setup();
  const h={id:id(),taskId:task.id,snapshot:task,day:'2026-08-08',completedUtc:new Date(now-60000).toISOString()};
  await push('zone',[],{zone:'UTC-12:00'});
  const first={...h,id:id(),day:'2026-08-07',completedUtc:new Date(now+1000).toISOString()};
  await dispatch(db,uid,{action:'push',epoch,id:id(),command:'CompleteAsync',rows:[row('History',first.id,first)]},now+2000);
  const offline=await push('CompleteAsync',[row('History',h.id,h)]);
  assert.equal(read(offline,'History').experience,0);
  assert.equal(read(offline,'History').completedLocalDay,h.day);
  assert.equal(read(await send({action:'snapshot',epoch,rev:3}),'Profile').experience,127);
});
integration('late pre-change work counts toward the new reset allowance without moving its history',async()=>{
  const {push,send,epoch}=await setup();
  const h={id:id(),taskId:task.id,snapshot:task,day:'2026-08-08',completedUtc:new Date(now-60000).toISOString()};
  await push('zone',[],{zone:'UTC-12:00'});
  await push('CompleteAsync',[row('History',h.id,h)]);
  const data=await send({action:'snapshot',epoch,rev:2});
  assert.equal(read(data,'History').completedLocalDay,h.day);
  assert.equal(JSON.parse(data.rows.find(r=>r.kind==='RewardDays' && r.id==='2026-08-07').json).taskExperience,27);
});
integration('a task edited while another device deletes it can be explicitly restored',async()=>{
  const {push,send,epoch}=await setup();
  await push('DeleteAsync',[row('Tasks','t',null,task)]);
  const out=await push('SqlUpsertAsync',[row('Tasks','t',{...task,title:'Saved later'},task)]);
  const conflict=read(out,'Conflicts');
  assert.equal(conflict.remote,'');
  assert.equal(read(out,'Tasks'),null);
  await push('resolve',[],{choice:'mine',conflict:conflict.id});
  assert.equal(read(await send({action:'snapshot',epoch,rev:3}),'Tasks').title,'Saved later');
});
integration('two accounts redeem one code simultaneously and only the winner can retry',async()=>{
  const code=await issue(), accounts=[id(),id()];
  const redeem=uid=>dispatch(db,uid,{action:'redeem',code});
  const results=await Promise.allSettled(accounts.map(redeem));
  assert.equal(results.filter(r=>r.status==='fulfilled').length,1);
  assert.equal((await redeem(accounts[results.findIndex(r=>r.status==='fulfilled')])).unlocked,true);
  await assert.rejects(dispatch(db,id(),{action:'snapshot'}),e=>e.status===403);
});
integration('concurrent different fields merge; same field remains resolvable, including a stale dialog',async()=>{
  const {push,send,epoch}=await setup();
  const edit=(data,base=task)=>push('SqlUpsertAsync',[row('Tasks','t',data,base)]);
  await Promise.all([edit({...task,title:'A'}),edit({...task,description:'B'})]);
  const first=await send({action:'snapshot',epoch,rev:2});
  assert.deepEqual(read(first,'Tasks'),{...task,title:'A',description:'B'});
  const result=await edit({...task,title:'C'});
  const conflict=read(result,'Conflicts');
  assert.deepEqual(conflict.fields,['title']);
  assert.equal(JSON.parse(conflict.mine).description,'B');
  const old=read(first,'Tasks');
  await edit({...old,title:'D'},old);
  const again=await push('resolve',[],{conflict:conflict.id,choice:'mine'});
  assert.equal(JSON.parse(read(again,'Conflicts').remote).title,'D');
  const final=await push('resolve',[],{conflict:conflict.id,choice:'mine'});
  assert.equal(read(final,'Tasks').title,'C');
  assert.equal(read(final,'Conflicts'),null);
  await assert.rejects(push('resolve',[],{conflict:conflict.id,choice:'remote'}));
});
function tap(token,base=profile) {
  const old=base.petBond?.touchIds||'';
  return [row('Profile','profile',{...base,fishCoins:9999,petBond:{
    initialized:true,points:300,touches:5,touchIds:old+'|'+token+'|'}},base)];
}
integration('historical bond initializes once before new rewards, including concurrent first access',async()=>{
  const history=Array.from({length:7},(_,i)=>{
    const day='2026-07-'+(10+i);
    return row('History','h'+i,{taskId:'t',id:'h'+i,day,snapshot:task,revoked:i===6});
  });
  const {push,send,epoch}=await setup(profile,history);
  await Promise.all([push('InitializePetBond',[]),push('CompleteAsync',completion())]);
  const out=await send({action:'snapshot',epoch,rev:2});
  assert.equal(out.petBondVersion,1);
  assert.equal(read(out,'Profile').petBond.points,21);
  await push('InitializePetBond',[]);
  assert.equal(read(await send({action:'snapshot',epoch,rev:3}),'Profile').petBond.points,21);
  const full=await setup(profile,[...history,row('FocusSessions','f',{
    id:'f',status:2,startedUtc:new Date(now).toISOString(),eligibleMinutes:35})]);
  assert.equal(read(await full.push('InitializePetBond',[]),'Profile').petBond.points,20);
});
integration('legacy touch payloads preserve balances, cap growth, and ignore replayed interaction IDs',async()=>{
  const master={...profile,petBond:{initialized:true,points:298,touches:0,seconds:0}};
  const {push}=await setup(master);
  const op={id:id(),day:'2026-08-08'};
  const first=read(await push('PetTouchAsync',tap('old-mac-1',master),op),'Profile');
  assert.equal(first.fishCoins,profile.fishCoins);
  assert.equal(first.petBond.points,299);
  for (const options of [op,{}, {day:'2026-08-07'}])
    assert.equal(read(await push('PetTouchAsync',tap('old-mac-1',master),options),'Profile').petBond.points,299);
  assert.equal(read(await push('PetTouchAsync',tap('old-mac-2',first)),'Profile').petBond.points,300);
  assert.equal(read(await push('CompleteAsync',completion()),'Profile').petBond.points,300);
});
integration('Windows and Mac offline touches share a calendar, daily cap and rapid-click filter',async()=>{
  const {push,send,epoch}=await setup();
  const post=(name,offset)=>push('PetTouchAsync',tap(name),{petUtc:new Date(now+offset).toISOString()});
  for (let i=0;i<3;i++) {
    await Promise.all([post('windows-'+i,i*6000),post('mac-'+i,i*6000+3000)]);
    if(i===0) {
      const rapid=read(await post('rapid',1000),'Profile');
      assert.equal(rapid.petBond.points,2);
    }
  }
  const today=read(await send({action:'snapshot',epoch,rev:7}),'Profile').petBond;
  assert.equal(today.points,5);
  assert.equal(today.touches,5);
  const yesterday=read(await post('delayed',-86400000),'Profile').petBond;
  assert.equal(yesterday.points,6);
  assert.equal(yesterday.day,'2026-08-08');
  assert.equal(yesterday.touches,5);
  const replay=read(await post('another',-86400000+1500),'Profile').petBond;
  assert.equal(replay.points,6);
  assert.equal(read(await post('sixth',60000),'Profile').petBond.points,6);
});
integration('a zone change cannot reset touch allowance or move a Focus remainder to another day',async()=>{
  const master={...profile,petBond:{initialized:true,points:33,day:'2026-08-08',touches:4,
    touchIds:'|one||two||three||four|',seconds:444}};
  const {push}=await setup(master);
  const changed=read(await push('zone',[],{zone:'UTC-12:00',rev:0}),'Profile').petBond;
  assert.equal(changed.day,'2026-08-07');
  assert.equal(changed.seconds,0);
  assert.equal(changed.touches,4);
  const late=await push('PetTouchAsync',tap('before-flight'),{petUtc:new Date(now-9000).toISOString()});
  assert.equal(read(late,'Profile').petBond.points,34);
  const extra=await push('PetTouchAsync',tap('after-flight'),{petUtc:new Date(now+3000).toISOString()});
  assert.equal(read(extra,'Profile').petBond.points,34);
  const back=read(await push('zone',[],{zone:'Asia/Kuala_Lumpur',rev:3}),'Profile').petBond;
  assert.equal(back.seconds,444);
  assert.equal(back.touches,5);
});
integration('the first online event preserves a seeded daily quota for later offline uploads',async()=>{
  const master={...profile,petBond:{initialized:true,points:42,day:'2026-08-07',touches:5,
    touchIds:'|a||b||c||d||e|',seconds:320}};
  const {push}=await setup(master);
  const first=await push('PetTouchAsync',tap('today'),{petUtc:new Date(now).toISOString()});
  assert.equal(read(first,'Profile').petBond.points,43);
  const late=await push('PetTouchAsync',tap('sixth'),{petUtc:new Date(now-86400000).toISOString()});
  assert.deepEqual(read(late,'Profile').petBond,read(first,'Profile').petBond);
});
integration('backfill pages past revoked tasks and counts only completed or early eligible time',async()=>{
  const revoked=Array.from({length:45},(_,i)=>{
    const day=new Date(now-(i+2)*86400000).toISOString().slice(0,10);
    return row('History','r'+i,{taskId:'t',id:'r'+i,day,snapshot:task,revoked:true});
  });
  const sessions=[1,2,3,4].map((status,i)=>row('FocusSessions','f'+i,{
    id:'f'+i,startedUtc:new Date(now-1000000).toISOString(),status,eligibleSeconds:i===0?330:0,
    eligibleMinutes:i===1?5:100}));
  const {push}=await setup(profile,[...revoked,...sessions]);
  const bond=read(await push('InitializePetBond',[]),'Profile').petBond;
  assert.equal(bond.points,2);
  assert.equal(bond.seconds,0);
});
integration('bond uses eligible disjoint seconds and never pays for a cancel, replay or overlap',async()=>{
  const {push,send,epoch}=await setup();
  async function session(id,start,seconds,status) {
    const s={id,mode:1,status:0,startedUtc:new Date(now-start*1000).toISOString()};
    await push('BeginFocusAsync',[row('FocusSessions',id,s)]);
    const op=row('FocusSessions',id,{...s,status,elapsedSeconds:seconds,
      completedUtc:new Date(now-(start-seconds)*1000).toISOString()},s);
    return push(status===3?'CancelFocusAsync':'FinishFocusAsync',[op]);
  }
  await session('cancelled',4500,1200,3);
  await session('a',1200,450,2);
  await session('b',1200,450,1);
  const settled=await session('c',850,300,1);
  const bond=read(settled,'Profile').petBond;
  assert.equal(bond.points,2);
  assert.equal(bond.seconds,50);
  const old=read(settled,'FocusSessions');
  await push('FinishFocusAsync',[row('FocusSessions','c',old)]);
  const out=await send({action:'snapshot',epoch,rev:9});
  assert.deepEqual(read(out,'Profile').petBond,bond);
  assert.equal(out.rows.some(r=>r.kind.startsWith('Pet')),false);
});

function completion() {
  const h={id:id(),taskId:'t',snapshot:task,day:'2026-08-07',completedUtc:'2026-08-07T12:00:00Z',experience:999999};
  return [row('History',h.id,h)];
}
integration('deleted task never resurrects, offline completion and retries pay once on original date',async()=>{
  for(const first of ['delete','finish']) {
    const {send,push,epoch}=await setup();
    const op=id(), rows=completion();
    const remove=()=>push('DeleteAsync',[row('Tasks','t',null,task)]);
    const finish=()=>push('CompleteAsync',rows,{id:op});
    if(first==='delete') { await remove(); await finish(); }
    else { await finish(); await remove(); }
    await Promise.all([finish(),push('CompleteAsync',completion())]);
    const result=await send({action:'snapshot',epoch,rev:3});
    assert.equal(read(result,'Tasks'),null);
    assert.equal(read(result,'Profile').experience,127);
    assert.equal(read(result,'History').rewardedLocalDay,'2026-08-07');
    assert.equal(result.rows.filter(r=>r.kind==='History').length,1);
    assert.equal(read(result,'RewardDays').taskFishCoins,11);
  }
});
integration('converting a task between daily and once during completion keeps one receipt in either order',async()=>{
  const day='2026-08-08';
  for(const daily of [false,true]) for(const first of ['edit','finish','new-finish']) {
    const {push,send,epoch}=await setup();
    const initial={...task,daily}, changed={...task,daily:!daily};
    let rev=0;
    if(!daily) {
      await push('SqlUpsertAsync',[row('Tasks','t',initial,task)],{day});
      rev++;
    }
    const edit=()=>push('SqlUpsertAsync',[row('Tasks','t',changed,initial)],{day});
    const finish=snapshot=>{
      const h={id:id(),taskId:'t',snapshot,day:snapshot.daily?day:'once',completedUtc:new Date(now).toISOString()};
      return push('CompleteAsync',[row('History',h.id,h)],{day});
    };
    if(first==='finish') await finish(initial);
    await edit();
    if(first==='new-finish') await finish(changed);
    if(first!=='finish') await finish(initial);
    if(first!=='new-finish') await finish(changed);
    const result=await send({action:'snapshot',epoch,rev:rev+3});
    assert.equal(read(result,'Profile').experience,127,'one payout');
    assert.equal(result.rows.filter(r=>r.kind==='History').length,1,'one completion');
    const active=result.rows.filter(r=>r.kind==='Occurrences').map(r=>JSON.parse(r.json))
      .find(o=>o.day===(changed.daily?day:'once'));
    assert.ok(active?.completed && active.rewardGranted,'current task stays complete');
  }
});
integration('conflicting player names require a choice and choosing cannot modify a balance',async()=>{
  const starting={...profile,username:'Mochi'};
  const {push,send,epoch}=await setup(starting);
  const rename=name=>push('RenamePlayerAsync',[row('Profile','profile',{...starting,username:name},starting)]);
  await rename('Mika');
  const pending=await rename('Maru');
  const conflict=read(pending,'Conflicts');
  assert.deepEqual(conflict?.fields,['username']);
  assert.equal(JSON.parse(conflict.mine).username,'Maru');
  const changed=await push('resolve',[],{conflict:conflict.id,choice:'edit',json:JSON.stringify({username:'Kiki',fishCoins:999999})});
  assert.equal(read(changed,'Profile').username,'Kiki');
  assert.equal(read(changed,'Profile').fishCoins,100);
  assert.equal(read(await send({action:'snapshot',epoch,rev:3}),'Conflicts'),null);
});
integration('concurrent equipment edits merge per slot and a conflicting slot never replaces other progress',async()=>{
  const items=['boss1-weapon','boss1-body','boss2-weapon'].map(id=>row('Equipment',id,{id,level:1}));
  const p={...profile,equippedWeaponId:'',equippedBodyOutfitId:''};
  const {push}=await setup(p,items);
  const wear=data=>push('EquipAsync',[row('Profile','profile',{...p,...data},p)]);
  await wear({equippedWeaponId:'boss1-weapon'});
  const body=await wear({equippedBodyOutfitId:'boss1-body'});
  assert.equal(read(body,'Profile').equippedWeaponId,'boss1-weapon');
  const pending=await wear({equippedWeaponId:'boss2-weapon'});
  const conflict=read(pending,'Conflicts');
  assert.deepEqual(conflict?.fields,['equippedWeaponId']);
  await assert.rejects(push('resolve',[],{conflict:conflict.id,choice:'edit',json:JSON.stringify({equippedWeaponId:'boss1-body'})}));
  const done=read(await push('resolve',[],{conflict:conflict.id,choice:'mine'}),'Profile');
  assert.equal(done.equippedBodyOutfitId,'boss1-body');
  assert.equal(done.equippedWeaponId,'boss2-weapon');
});
integration('concurrent spend serializes; lost acknowledgement cannot debit twice',async()=>{
  const {push,send,epoch}=await setup();
  const exchange=()=>{const req=id(); return ()=>push('ExchangeBossTicketAsync',
    [row('Profile','profile',{...profile,lastTicketExchangeQuantity:1,lastTicketExchangeId:req},profile)],{id:req});};
  const requests=[exchange(),exchange()];
  const results=await Promise.allSettled(requests.map(f=>f()));
  assert.equal(results.filter(x=>x.status==='fulfilled').length,1);
  assert.match(results.find(x=>x.status==='rejected').reason.message,/Insufficient balance/);
  await requests[results.findIndex(x=>x.status==='fulfilled')]();
  const updated=await send({action:'pull',epoch,rev:0});
  assert.equal(read(updated,'Profile').fishCoins,0);
  assert.equal(read(updated,'Profile').tickets,3);
});
integration('two devices claiming the same letter and a lost reply credit only its registered gift',async()=>{
  const {push,send,epoch}=await setup();
  const key='reward:'+id();
  const gift={experience:7,fishCoins:35,bossTickets:1};
  await db.collection('syncGifts').doc(hash(key)).create(gift);
  const claim=(request,rev)=>push('ClaimLetterAsync',[
    row('Profile','profile',{...profile,fishCoins:50000},profile),row('Mail',key,{state:2})
  ],{id:request,rev});
  const requests=[id(),id()];
  const attempts=await Promise.allSettled(requests.map(request=>claim(request,0)));
  assert.equal(attempts.filter(r=>r.status==='fulfilled').length,1);
  const winner=requests[attempts.findIndex(r=>r.status==='fulfilled')];
  assert.equal((await claim(winner,0)).rev,1);
  await assert.rejects(claim(id(),1),e=>e.status===409);
  const result=await send({action:'snapshot',epoch,rev:1});
  assert.deepEqual(read(result,'Profile'),{...profile,experience:107,fishCoins:135,tickets:3});
  assert.equal(read(result,'Mail').state,2);
});
integration('daily goals count settled work on its account date and pay once per goal',async()=>{
  const {push,send,epoch}=await setup();
  const claim=(day,rev)=>push('ClaimDailyGoalAsync',[row('RewardDays',day,{day,firstQuestClaimed:true})],{rev});
  await push('CompleteAsync',completion());
  await assert.rejects(claim('2026-08-07',1),e=>e.status===409);
  await assert.rejects(claim('2026-08-08',1),e=>e.status===409);
  const h={id:id(),taskId:'t',snapshot:task,day:'2026-08-08',completedUtc:new Date(now).toISOString()};
  await push('CompleteAsync',[row('History',h.id,h)]);
  const attempts=await Promise.allSettled([claim(h.day,2),claim(h.day,2)]);
  assert.equal(attempts.filter(r=>r.status==='fulfilled').length,1);
  await assert.rejects(claim(h.day,3),e=>e.status===409);
  const result=await send({action:'snapshot',epoch,rev:3});
  assert.equal(read(result,'Profile').tickets,3);
  const today=result.rows.find(r=>r.kind==='RewardDays' && r.id===h.day);
  assert.equal(JSON.parse(today.json).firstQuestClaimed,true);
});
integration('concurrent upgrades serialize and replaying an upgrade receipt cannot spend twice',async()=>{
  const item={id:'boss1-weapon',level:1};
  const {push,send,epoch}=await setup(profile,[row('Equipment',item.id,item)]);
  const upgrade=(request,rev)=>push('UpgradeEquipmentAsync',[
    row('EquipmentUpgrades',request,{id:request,itemId:item.id,fromLevel:1,toLevel:0})
  ],{id:request,rev});
  const requests=[id(),id()];
  const results=await Promise.allSettled(requests.map(request=>upgrade(request,0)));
  assert.equal(results.filter(x=>x.status==='fulfilled').length,1);
  await upgrade(requests[results.findIndex(x=>x.status==='fulfilled')],0);
  await assert.rejects(upgrade(id(),1),e=>e.status===409);
  const state=await send({action:'snapshot',epoch,rev:1});
  assert.equal(read(state,'Equipment').level,2);
  assert.equal(read(state,'Profile').fishCoins,85);
  assert.equal(state.rows.filter(r=>r.kind==='EquipmentUpgrades').length,1);
});
test('equipment snapshots apply only the correct slots, bonuses and combat abilities',async()=>{
  const ctx={now,get:async(_,id)=>({id,level:5})};
  const hero=await snapshot(ctx,{equippedWeaponId:'boss1-weapon',equippedBodyOutfitId:'boss1-body',
    equippedHeadAccessoryId:'boss1-head'},5,{id:id(),bossId:1,masterStage:0});
  assert.deepEqual(hero.cat,{hp:147,atk:14,def:14,aspd:1.11});
  assert.equal(simulate(hero),1);
  assert.equal(fits('chest-armor_heavyarmor','equippedBodyOutfitId'),true);
  assert.equal(fits('chest-armor_gauntletsgold','equippedWeaponId'),true);
  assert.equal(fits('boss1-head','equippedWeaponId'),false);
  assert.equal(fits('unknown','equippedHeadAccessoryId'),false);
});
integration('forged combat stats do not give a victory and duplicate starts cannot spend two tickets',async()=>{
  const {push,send,epoch}=await setup({...profile,experience:550});
  const b={id:id(),bossId:1,masterStage:0,outcome:0,cat:{hp:99999,atk:99999}};
  const started=await push('BeginBattleAsync',[row('Battles',b.id,b)]);
  assert.equal(read(started,'Battles').cat.hp,140);
  const other=id();
  await assert.rejects(push('BeginBattleAsync',[row('Battles',other,{...b,id:other})],{rev:1}));
  const resolve=()=>push('ResolveBattleAsync',[row('Battles',b.id,{...b,outcome:1})],{rev:1});
  const results=await Promise.allSettled([resolve(),resolve()]);
  assert.equal(results.filter(r=>r.status==='fulfilled').length,1);
  const all=await send({action:'snapshot',epoch,rev:2});
  assert.equal(read(all,'Profile').tickets,1);
  assert.equal(read(all,'Profile').experience,550);
  assert.equal(read(all,'Battles').outcome,2);
  assert.equal(all.battle,'');
});
integration('offline days have distinct caps and a capped completion still has a history row',async()=>{
  const {push,send,epoch}=await setup();
  const tasks=Array.from({length:14},(_,n)=>({...task,id:'task-'+n}));
  await push('SqlUpsertAsync',tasks.map(t=>row('Tasks',t.id,t)));
  for(let n=0;n<tasks.length;n++){
    const day=n===tasks.length-1?'2026-08-08':'2026-08-07', t=tasks[n];
    const h={id:id(),taskId:t.id,snapshot:t,day,completedUtc:day+'T00:15:00Z'};
    await push('CompleteAsync',[row('History',h.id,h)]);
  }
  const all=await send({action:'snapshot',epoch,rev:1+tasks.length});
  const history=all.rows.filter(r=>r.kind==='History').map(r=>JSON.parse(r.json));
  assert.equal(history.length,tasks.length);
  assert.equal(history.find(h=>h.taskId==='task-12').experience,0);
  assert.ok(history.find(h=>h.taskId==='task-13').experience>0);
  assert.equal(all.rows.filter(r=>r.kind==='RewardDays').length,2);
});
integration('a countdown that expired before midnight keeps its finish day when the phone wakes the next day',async()=>{
  const {push}=await setup();
  const s={id:id(),startedUtc:'2026-08-07T15:30:00.000Z',mode:0,focusDurationSeconds:1500,status:0};
  await push('BeginFocusAsync',[row('FocusSessions',s.id,s)]);
  const delayed={...s,status:1,completedUtc:'2026-08-08T01:00:00.000Z',elapsedSeconds:1500};
  const response=await push('FinishFocusAsync',[row('FocusSessions',s.id,delayed,s)]);
  const session=read(response,'FocusSessions');
  assert.equal(session.completedUtc,'2026-08-07T15:55:00.000Z');
  assert.equal(session.rewardDay,'2026-08-07');
  assert.equal(read(response,'RewardDays').day,session.rewardDay);
  assert.equal(session.tickets,1);
});
integration('overlapping 25-minute sessions count 35 minutes, a single ticket, and no duplicate finish',async()=>{
  const {push,send,epoch}=await setup();
  async function session(start) {
    const s={id:id(),startedUtc:new Date(now+(start-60)*60000).toISOString(),mode:0,focusDurationSeconds:1500,status:0};
    await push('BeginFocusAsync',[row('FocusSessions',s.id,s)]);
    const finish={...s,status:1,completedUtc:new Date(now+(start-35)*60000).toISOString(),elapsedSeconds:1500};
    return ()=>push('FinishFocusAsync',[row('FocusSessions',s.id,finish,s)]);
  }
  const a=await session(0),b=await session(10);
  await a();await b();await a();
  const out=await send({action:'snapshot',epoch,rev:5});
  assert.equal(read(out,'RewardDays').focusMinutes,35);
  assert.equal(read(out,'Profile').tickets,3);
  assert.equal(out.timer,'');
});
integration('stale replacement must never publish; old generation writes are rejected',async()=>{
  const {push,send,epoch}=await setup();
  const stage={stage:id(),epoch,rev:0,rows:[row('Profile','profile',profile)],page:0,action:'stage'};
  await send(stage);
  await push('SqlUpsertAsync',[row('Tasks','t',{...task,title:'New'},task)]);
  await assert.rejects(send({...stage,action:'activate',page:1}));
  const fresh={...stage,stage:id(),rev:1};
  await send(fresh);
  await send({...fresh,action:'activate',page:1});
  await assert.rejects(push('DeleteAsync',[row('Tasks','t',null,task)]));
});
