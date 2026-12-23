import { dayOf, validDay, validId, requireThat } from './merge.js';

const cap = 300;
const unitMs = 600000;

async function inherit(ctx) {
  let tasks = 0, seconds = 0;
  for await (const item of ctx.history('History')) {
    if (!item.revoked && ++tasks * 3 >= 20) return 20;
  }
  for await (const s of ctx.history('FocusSessions')) {
    if (s.status !== 1 && s.status !== 2) continue;
    const duration = s.eligibleSeconds > 0 ? s.eligibleSeconds : s.eligibleMinutes * 60;
    if (Number.isFinite(duration) && duration > 0) seconds += duration;
    if (tasks * 3 + 2 * Math.floor(seconds / 600) >= 20) return 20;
  }
  return tasks * 3 + 2 * Math.floor(seconds / 600);
}

export async function initializeBond(ctx) {
  const profile = await ctx.get('Profile','profile');
  requireThat(profile);
  if (!profile.petBond?.initialized) {
    profile.petBond = { initialized:true, points:await inherit(ctx), day:'', touches:0, touchIds:'', seconds:0 };
    ctx.put('Profile','profile',profile);
  }
  return profile;
}

export function awardTask(profile) {
  profile.petBond.points = Math.min(cap, profile.petBond.points + 3);
}

// Only the current day travels in the existing portable profile. Keep older
// buckets in this save, so out-of-order offline uploads never reset today's quota.
async function bucket(ctx,bond,day) {
  const stored = await ctx.get('PetDays',day);
  if (stored) return stored;
  const seed = bond.day === day ? bond : {};
  return { day, touches:seed.touches || 0, touchIds:seed.touchIds || '',
    milliseconds:Math.round((seed.seconds || 0) * 1000), taps:[] };
}

function mirror(bond,data) {
  bond.day = data.day;
  bond.touches = data.touches;
  bond.touchIds = data.touchIds;
  bond.seconds = data.milliseconds / 1000;
}

async function save(ctx,bond,data) {
  ctx.put('PetDays',data.day,data);
  const today = dayOf(ctx.meta.zone,ctx.now);
  if (data.day !== today && (bond.day === today || data.day < bond.day)) return;
  if (bond.day && bond.day !== data.day) {
    // A freshly uploaded Mac save can have a day's allowance only in its
    // profile. Preserve it before the first event on a different date.
    const old = await bucket(ctx,bond,bond.day);
    ctx.put('PetDays',old.day,old);
  }
  mirror(bond,data);
}

export async function awardFocus(ctx,profile,day,novelMs) {
  const bond = profile.petBond;
  if (!novelMs || bond.points >= cap) return;
  const data = await bucket(ctx,bond,day);
  data.milliseconds += novelMs;
  bond.points = Math.min(cap,bond.points + 2 * Math.floor(data.milliseconds / unitMs));
  data.milliseconds %= unitMs;
  await save(ctx,bond,data);
}

export async function carryTouches(ctx,before,after) {
  const profile = await ctx.get('Profile','profile');
  const bond = profile.petBond;
  if (!bond?.initialized) return;
  const old = await bucket(ctx,bond,before);
  const next = await bucket(ctx,bond,after);
  if (old.touches > next.touches) {
    next.touches = old.touches;
    next.touchIds = old.touchIds;
    next.taps = old.taps;
  }
  // Carry the consumed taps. Focus remainders still belong to their original dates.
  ctx.put('PetDays',before,old);
  ctx.put('PetDays',after,next);
  mirror(bond,next);
  ctx.put('Profile','profile',profile);
}

// The original Mac client journals a before/after profile. Extract just one
// new interaction ID, never its proposed rank, balances or other profile fields.
export async function touch(ctx,op,rows,profile) {
  const record = rows.find(r => r.kind === 'Profile');
  const before = record?.base?.petBond?.touchIds || '';
  const after = record?.value?.petBond?.touchIds || '';
  const ids = typeof after === 'string' && typeof before === 'string' && after.length <= 410 && before.length <= 410
    ? after.split('|').filter(id => id && !before.includes('|' + id + '|')) : [];
  const id = ids[0], bond = profile.petBond;
  // Return the canonical profile even if a stale prediction earned nothing.
  ctx.put('Profile','profile',profile);
  if (ids.length !== 1 || !validId(id) || id.length > 80 || bond.points >= cap ||
      !after.includes('|' + id + '|') || bond.touchIds?.includes('|' + id + '|')) return;
  const at = Date.parse(op.petUtc);
  const today = dayOf(ctx.meta.zone,ctx.now);
  if (op.petUtc && (!Number.isFinite(at) || at > ctx.now + 300000)) return;
  const day = op.petUtc ? dayOf(ctx.zoneAt(at),at) : validDay(op.day) && op.day <= today ? op.day : today;
  const data = await bucket(ctx,bond,day);
  if (data.touches >= 5 || data.touchIds.includes('|' + id + '|') || await ctx.get('PetTouches',id)) return;
  const later = new Set(ctx.meta.zones.filter(z => z.at > at && z.linked?.includes(day)).map(z => z.day));
  const buckets = [data];
  for (const next of later) buckets.push(await bucket(ctx,bond,next));
  // Older clients already group rapid clicks but have no UTC timestamp.
  if (buckets.some(d => d.touches >= 5 || (op.petUtc && d.taps.some(t => Math.abs(t - at) < 2000)))) return;
  for (const d of buckets) {
    d.touchIds += '|' + id + '|';
    d.touches++;
    if (op.petUtc) d.taps.push(at);
    await save(ctx,bond,d);
  }
  bond.points++;
  ctx.put('PetTouches',id,{ day });
  ctx.put('Profile','profile',profile);
}
