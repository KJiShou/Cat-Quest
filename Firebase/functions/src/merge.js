import { isDeepStrictEqual as same } from 'node:util';

export class SyncError extends Error {
  constructor(message, status = 409) { super(message); this.status = status; }
}
export function requireThat(ok, message = 'Invalid save data.', status = 400) {
  if (!ok) throw new SyncError(message, status);
}

export const kinds = new Set(['Profile','Tasks','Tags','Occurrences','History','RewardDays',
  'FocusSessions','Equipment','EquipmentUpgrades','LootReceipts','Battles','BossProgress','Tutorial','Mail']);
export const occurrence = (id, day) => id.length + ':' + id + day;
export const key = (kind, id) => kind + '/' + id;
export const validId = id => typeof id === 'string' && id.length > 0 && id.length <= 300 && !/[\x00-\x1f]/.test(id);
export const integer = (v, max = 2147483647) => Number.isSafeInteger(v) && v >= 0 && v <= max;
export function validDay(value) {
  if (typeof value!=='string' || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const time=Date.parse(value+'T00:00:00Z');
  return Number.isFinite(time) && new Date(time).toISOString().slice(0,10)===value;
}
const schedule=['daily','scheduled','date','repeatUnit','repeatInterval','repeatWeekdays','repeatUntil'];
function validSchedule(t) {
  return (!t.scheduled || validDay(t.date)) && (!t.daily || (
    validDay(t.date) && t.scheduled!==false && integer(t.repeatUnit??0,5) &&
    integer(t.repeatInterval??0,999) && integer(t.repeatWeekdays??0,127) &&
    (!t.repeatUntil || validDay(t.repeatUntil) && t.repeatUntil>=t.date)));
}
export function parse(row, field = 'json') {
  requireThat(row && typeof row==='object');
  if (!row[field]) return null;
  requireThat(typeof row[field] === 'string' && Buffer.byteLength(row[field]) <= 212000);
  let value;
  try { value = JSON.parse(row[field]); } catch { throw new SyncError('Invalid record.', 400); }
  requireThat(value && typeof value === 'object' && !Array.isArray(value));
  return value;
}
export function checkTask(task) {
  requireThat(task && validId(task.id) && validSchedule(task) && typeof task.title === 'string' && task.title.trim() &&
    task.title.length <= 100 && typeof task.description === 'string' && task.description.length <= 500 &&
    integer(task.difficulty, 2) && Array.isArray(task.subtasks) && Array.isArray(task.tagIds) &&
    task.tagIds.every(validId) && new Set(task.tagIds).size === task.tagIds.length &&
    task.subtasks.every(s => s && validId(s.id) && typeof s.title === 'string' && s.title.trim() && s.title.length <= 150) &&
    new Set(task.subtasks.map(s => s.id)).size === task.subtasks.length);
}
export function checkRecord(kind, id, value) {
  requireThat(kinds.has(kind) && validId(id));
  if (!value) return;
  if (kind==='Occurrences' || kind==='History')
    requireThat(validId(value.taskId) && (value.day==='once' || validDay(value.day)));
  const expected = { Profile:'profile', Tutorial:'tutorial', RewardDays:value.day,
    BossProgress:String(value.bossId), Mail:id }[kind] ??
    (kind === 'Occurrences' ? occurrence(value.taskId, value.day) : value.id);
  requireThat(id === expected, 'Invalid record identity.');
  if (kind === 'Tasks') checkTask(value);
  if (kind === 'Tags') requireThat(typeof value.name === 'string' && value.name.trim() && value.name.length <= 30);
  if (kind === 'Profile') requireThat(['fishCoins','tickets','experience'].every(k => integer(value[k])));
  if (kind === 'History') {
    checkTask(value.snapshot);
    requireThat(value.taskId === value.snapshot.id && validId(value.day));
  }
  if (kind === 'Mail') requireThat([1,2].includes(value.state));
  if (kind === 'RewardDays') requireThat(validDay(id) &&
    ['taskExperience','taskFishCoins','taskTickets','focusTickets','focusMinutes'].every(k=>integer(value[k]??0)));
  if (kind === 'FocusSessions') requireThat(integer(value.status,4) && integer(value.mode??0,2) &&
    Number.isFinite(Date.parse(value.startedUtc)));
  if (kind === 'Occurrences') requireThat(Array.isArray(value.completedSubtaskIds) && value.completedSubtaskIds.every(validId));
}

// Apply membership changes independently, so an old editor cannot remove an
// element it has never seen. Subtask identity is its id, not its list offset.
export function members(base = [], mine = [], remote = []) {
  const from = new Set(base), to = new Set(mine);
  return [...new Set([...remote.filter(x => !from.has(x) || to.has(x)), ...mine.filter(x => !from.has(x))])];
}

export function merge(base, mine, remote, path = '') {
  if (same(mine, remote) || same(base, mine)) return { value: remote, conflicts: [] };
  if (same(base, remote)) return { value: mine, conflicts: [] };
  if (['tagIds','completedSubtaskIds','read'].includes(path) && [base,mine,remote].every(Array.isArray))
    return { value: members(base, mine, remote), conflicts: [] };
  const conflicts = [];
  if (path === 'subtasks' && [base,mine,remote].every(Array.isArray)) {
    const [b,m,r] = [base,mine,remote].map(items => new Map(items.map(s => [s.id,s])));
    const value = [];
    for (const id of new Set([...r.keys(),...m.keys()])) {
      const out = merge(b.get(id),m.get(id),r.get(id),'subtask ' + id);
      if (out.value) value.push(out.value);
      conflicts.push(...out.conflicts);
    }
    return { value, conflicts };
  }
  if ([base,mine,remote].every(v => v && typeof v === 'object' && !Array.isArray(v))) {
    const value = { ...remote };
    for (const k of new Set([...Object.keys(base), ...Object.keys(mine)])) {
      requireThat(!['__proto__','constructor','prototype'].includes(k));
      const out = merge(base[k], mine[k], remote[k], path ? path + '.' + k : k);
      if (out.value === undefined) delete value[k]; else value[k] = out.value;
      conflicts.push(...out.conflicts);
    }
    // A valid change to a start date and a valid change to an end date
    // can still produce an impossible range when combined.
    if(!path && !validSchedule(value)) {
      for (const field of schedule) {
        if(field in remote) value[field]=remote[field]; else delete value[field];
      }
      conflicts.push('schedule');
    }
    return { value, conflicts };
  }
  return { value:remote, conflicts:[path || 'delete / edit'] };
}

export function zoneOffset(zone, at) {
  if (/^UTC[+-]\d\d:\d\d$/.test(zone)) {
    const minutes = Number(zone.slice(4,6)) * 60 + Number(zone.slice(7));
    requireThat(minutes <= 840 && Number(zone.slice(7)) < 60);
    return (zone[3] === '-' ? -1 : 1) * minutes;
  }
  requireThat(typeof zone === 'string' && zone.length > 0 && zone.length <= 80);
  try {
    const f = new Intl.DateTimeFormat('en', {timeZone:zone,timeZoneName:'longOffset'});
    const value = f.formatToParts(at).find(x => x.type === 'timeZoneName').value;
    return value === 'GMT' ? 0 : zoneOffset(value.replace('GMT','UTC'), at);
  } catch { throw new SyncError('Unknown time zone.', 400); }
}

export function dayOf(zone, at) {
  return new Date(at + zoneOffset(zone,at) * 60000).toISOString().slice(0,10);
}
