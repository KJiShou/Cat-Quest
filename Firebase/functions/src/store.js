import { createHash } from 'node:crypto';
import { FieldPath } from 'firebase-admin/firestore';
import { key, kinds, validId, integer, occurrence, zoneOffset, requireThat, SyncError } from './merge.js';
import { readRows, apply } from './commands.js';
import { onlineCommands } from './economy.js';

export const hash = value => createHash('sha256').update(value).digest('hex');
const opId = id => typeof id === 'string' && /^[a-f0-9]{32}$/.test(id);
const visible = kind => kinds.has(kind) || kind==='Conflicts';
const docFor = (ref,kind,id) => ref.collection('records').doc(hash(key(kind,id)));
const newMeta = () => ({epoch:'',rev:0,zone:'UTC',zones:[],timer:'',battle:''});
const publicState = (meta,now) => ({unlocked:true,petBondVersion:1,epoch:meta.epoch,rev:meta.rev,zone:meta.zone,
  offset:zoneOffset(meta.zone,now),timer:meta.timer||'',battle:meta.battle||'',serverUtc:new Date(now).toISOString()});
function wire({kind,id,json,removed}) { return {kind,id,json:removed?'':json}; }
function current(meta,req) {
  requireThat(meta.epoch === (req.epoch || ''),'The active save changed. Review both saves.',409);
}
function match(meta,req) {
  current(meta,req);
  requireThat(meta.rev===req.rev,'Progress changed. Refresh and try again.',409);
}

async function redeem(db,owner,uid,code,now) {
  requireThat(typeof code==='string' && code.length<=100);
  code=(code||'').replace(/[-\s]/g,'').toUpperCase();
  requireThat(/^[A-F0-9]{32}$/.test(code),'Enter the 32-character developer code.');
  const token=db.collection('syncCodes').doc(hash(code));
  const result=await db.runTransaction(async tx=>{
    const account=(await tx.get(owner)).data();
    if(account?.unlocked) return publicState(account,now);
    const attempts=account?.window>now-60000 ? account.attempts : 0;
    requireThat(attempts<8,'Too many attempts. Try again in a minute.',429);
    const record=(await tx.get(token)).data();
    if(!record || record.uid || record.disabled) {
      tx.set(owner,{attempts:attempts+1,window:attempts?account.window:now},{merge:true});
      return null;
    }
    const meta={...newMeta(),unlocked:true,redeemedAt:now};
    tx.update(token,{uid,redeemedAt:now});
    tx.set(owner,meta);
    return publicState(meta,now);
  });
  if(!result) throw new SyncError('This code is invalid or already used.',400);
  return result;
}

function context(db,tx,ref,meta,now) {
  const pending=new Map(), cache=new Map();
  return {
    meta,now,conflictIndex:0,
    zoneAt(at) {
      return meta.zones.findLast(z=>z.at<=at)?.zone ?? meta.zones[0]?.zone ?? meta.zone;
    },
    // Old saves have no lifetime totals. Read only committed events, stopping as
    // soon as the inheritance cap is reached. New events are still pending here.
    async *history(kind) {
      const query=ref.collection('records').where('kind','==',kind).orderBy(FieldPath.documentId()).limit(32);
      let cursor='';
      for (;;) {
        const page=await tx.get(cursor?query.startAfter(cursor):query);
        for(const doc of page.docs) {
          const record=doc.data();
          if(!record.removed && record.json) yield JSON.parse(record.json);
          cursor=doc.id;
        }
        if(page.size<32) return;
      }
    },
    async gift(id) {
      return (await tx.get(db.collection('syncGifts').doc(hash(id)))).data();
    },
    async get(kind,id,allowRemoved=false) {
      const name=key(kind,id);
      let row=pending.get(name) ?? cache.get(name);
      if(!row) {
        const doc=await tx.get(docFor(ref,kind,id));
        row=doc.data()??{removed:true};
        cache.set(name,row);
      }
      return row.json && (allowRemoved || !row.removed) ? JSON.parse(row.json) : null;
    },
    put(kind,id,value) {
      const name=key(kind,id);
      // Keep the last task snapshot for a late offline completion, never return
      // it as an active task in a feed or snapshot.
      const last=pending.get(name)??cache.get(name);
      const json=value?JSON.stringify(value):kind==='Tasks'?(last?.json||''):'';
      requireThat(Buffer.byteLength(json)<780000,'Record too large.');
      pending.set(name,{kind,id,json,removed:!value,visible:visible(kind)});
    },
    flush() {
      const rows=[];
      requireThat(pending.size<=490,'Too many changes. Import fewer tasks at a time.');
      for(const row of pending.values()) {
        tx.set(docFor(ref,row.kind,row.id),row);
        if(row.visible) rows.push(wire(row));
      }
      return rows;
    }
  };
}

// Seed in immutable, numbered batches. Incomplete uploads are never live.
// A pointer swap checks BOTH the original generation and its revision.
async function seed(db,tx,owner,meta,req,now) {
  match(meta,req);
  requireThat(opId(req.stage) && req.stage!==meta.epoch && integer(req.page));
  const ref=owner.collection('saves').doc(req.stage);
  const stage=(await tx.get(ref)).data()??{pages:0,profile:false,base:meta.epoch,rev:meta.rev};
  requireThat(!stage.sealed && stage.base===meta.epoch && stage.rev===meta.rev,'Save changed.',409);
  if(req.action==='activate') {
    requireThat(stage.profile && stage.pages===req.page && req.page>0);
    requireThat(!meta.timer && !meta.battle,'Finish the active session before replacing this save.',409);
    const zone=meta.epoch?meta.zone:req.zone;
    zoneOffset(zone,now);
    const next={...meta,epoch:req.stage,rev:0,zone,zones:meta.epoch?meta.zones:[{at:0,zone}],timer:'',battle:''};
    tx.update(ref,{sealed:true,activatedAt:now});
    tx.set(owner,next);
    return publicState(next,now);
  }
  if(req.page<stage.pages) return publicState(meta,now);
  requireThat(req.page===stage.pages && req.rows?.length>0 && req.rows.length<=100);
  const ctx=context(db,tx,ref,meta,now);
  for(const {kind,id,value} of readRows(req.rows)) {
    requireThat(value && !(kind==='FocusSessions' && value.status===0) && !(kind==='Battles' && value.outcome===0),
      'Finish active sessions before switching saves.',409);
    if(kind==='Profile') stage.profile=true;
    if(kind==='History') ctx.put('Receipts',occurrence(value.taskId,value.day),{id});
    if((kind==='History' && !value.revoked) || (kind==='FocusSessions' && [1,2].includes(value.status))) {
      const day=kind==='History'?value.completedLocalDay:value.rewardDay;
      if(day) {
        const p=await ctx.get('Progress',day)??{count:0,seconds:0};
        if(kind==='History') p.count++; else p.seconds+=value.eligibleSeconds || value.eligibleMinutes*60 || 0;
        ctx.put('Progress',day,p);
      }
    }
    ctx.put(kind,id,value);
  }
  ctx.flush();
  tx.set(ref,{...stage,pages:stage.pages+1,createdAt:stage.createdAt??now});
  return publicState(meta,now);
}

async function snapshot(tx,ref,meta,req,now) {
  match(meta,req);
  let q=ref.collection('records').where('visible','==',true).orderBy(FieldPath.documentId());
  if(req.cursor) {
    requireThat(/^[a-f0-9]{64}$/.test(req.cursor));
    q=q.startAfter(req.cursor);
  }
  const page=await tx.get(q.limit(100));
  const rows=[];
  let cursor='',bytes=0;
  for(const doc of page.docs) {
    const row=doc.data();
    if(bytes>600000) return {...publicState(meta,now),rows,cursor};
    cursor=doc.id;
    if(!row.removed) {
      rows.push(wire(row)); bytes+=Buffer.byteLength(row.json);
    }
  }
  return {...publicState(meta,now),rows,cursor:page.size===100?cursor:''};
}

async function pull(tx,ref,meta,req,now) {
  requireThat(integer(req.rev) && req.rev<=meta.rev,'Check the active save.',409);
  const out=publicState(meta,now);
  out.rows=[];
  if(req.rev===meta.rev) return out;
  const data=await tx.get(ref.collection('changes').where('rev','>',req.rev).orderBy('rev').limit(20));
  let version=req.rev,size=0;
  for(const doc of data.docs) {
    const d=doc.data();
    requireThat(d.rev===version+1,'Refresh the full save.',409);
    out.rows.push(...JSON.parse(d.payload)); version=d.rev;
    size+=Buffer.byteLength(d.payload);
    if(size>=600000) break;
  }
  requireThat(version>req.rev,'Refresh the full save.',409);
  out.rev=version; out.more=meta.rev>version;
  return out;
}

export async function dispatch(db,uid,req,now=Date.now()) {
  requireThat(validId(uid) && !uid.includes('/') && req && typeof req.action==='string');
  const owner=db.collection('syncPlayers').doc(uid);
  if(req.action==='redeem') return redeem(db,owner,uid,req.code,now);
  return db.runTransaction(async tx=>{
    const meta=(await tx.get(owner)).data();
    if(!meta?.unlocked) {
      if(req.action==='status') return {unlocked:false};
      throw new SyncError('Unlock cloud sync first.',403);
    }
    if(req.action==='status') return publicState(meta,now);
    if(req.action==='stage' || req.action==='activate') return seed(db,tx,owner,meta,req,now);
    current(meta,req);
    requireThat(opId(meta.epoch),'No active save.',409);
    const ref=owner.collection('saves').doc(meta.epoch);
    if(req.action==='snapshot') return snapshot(tx,ref,meta,req,now);
    if(req.action==='pull') return pull(tx,ref,meta,req,now);
    requireThat(req.action==='push' && opId(req.id));
    const receipt=ref.collection('changes').doc(req.id);
    const committed=(await tx.get(receipt)).data();
    if(committed) return {...publicState(meta,now),accepted:true,rows:JSON.parse(committed.payload),rev:committed.rev};
    if(req.command==='ExchangeBossTicketAsync' && meta.rev!==req.rev) {
      const p=await tx.get(docFor(ref,'Profile','profile'));
      const request=readRows(req.rows).find(r=>r.kind==='Profile')?.value;
      requireThat(request && JSON.parse(p.data().json).fishCoins>=request.lastTicketExchangeQuantity*100,
        'Insufficient balance. Sync and try again.',409);
    }
    if(onlineCommands.has(req.command) || req.command==='ImportTasks' || req.command==='zone') match(meta,req);
    const ctx=context(db,tx,ref,meta,now);
    await apply(ctx,req);
    const rows=ctx.flush();
    const payload=JSON.stringify(rows);
    requireThat(Buffer.byteLength(payload)<920000,'Please sync smaller batches.');
    meta.rev++;
    tx.create(receipt,{rev:meta.rev,payload});
    tx.set(owner,meta);
    return {...publicState(meta,now),accepted:true,rows};
  });
}
