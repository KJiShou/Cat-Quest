import { createHash } from "node:crypto";
import { HttpsError } from "firebase-functions/v2/https";

const identity = /^[a-zA-Z0-9_-]{1,128}$/;
const dayMilliseconds = 86_400_000;
const maxBalance = 2_147_483_647;

function dayKey(instant, timeZone) {
  const parts = new Intl.DateTimeFormat("en", { timeZone, calendar: "gregory",
    year: "numeric", month: "2-digit", day: "2-digit" }).formatToParts(instant);
  const part = (type) => parts.find((entry) => entry.type === type).value;
  return [part("year").padStart(4, "0"), part("month"), part("day")].join("-");
}

function dateFromKey(key) {
  if (typeof key !== "string" || !/^\d{4}-\d{2}-\d{2}$/.test(key)) return null;
  const date = new Date(key);
  return Number.isFinite(date.valueOf()) && date.toISOString().slice(0, 10) === key ? date : null;
}

export function repeatsOn(task, key) {
  const start = dateFromKey(task.date);
  const day = dateFromKey(key);
  const until = task.repeatUntil ? dateFromKey(task.repeatUntil) : null;
  if (!start || !day || day < start || (task.repeatUntil && (!until || day > until))) return false;
  const interval = Math.max(1, task.repeatInterval ?? 1);
  const distance = (day - start) / dayMilliseconds;
  const months = (day.getUTCFullYear() - start.getUTCFullYear()) * 12 + day.getUTCMonth() - start.getUTCMonth();
  const weekday = (date) => (date.getUTCDay() + 6) % 7;
  switch (task.repeatUnit ?? 0) {
    case 0: return distance % interval === 0;
    case 1: {
      const startWeekday = weekday(start);
      const mask = task.repeatWeekdays || (1 << startWeekday);
      return Math.floor((distance + startWeekday) / 7) % interval === 0 && (mask & (1 << weekday(day))) !== 0;
    }
    case 2: return months % interval === 0 && day.getUTCDate() === start.getUTCDate();
    case 3: return months % (12 * interval) === 0 && day.getUTCDate() === start.getUTCDate();
    case 4: return weekday(day) < 5;
    case 5: return months % interval === 0 && weekday(day) === weekday(start)
      && Math.floor((day.getUTCDate() - 1) / 7) === Math.floor((start.getUTCDate() - 1) / 7);
    default: return false;
  }
}

function catLevel(experience) {
  let level = 1;
  for (let cost = 100; experience >= cost; cost += 25) {
    experience -= cost;
    level++;
  }
  return level;
}

function requireCounter(value) {
  if (!Number.isInteger(value) || value < 0 || value > maxBalance) {
    throw new HttpsError("failed-precondition", "The synced profile or daily total is invalid.");
  }
  return value;
}

function award(profile, totals, difficulty) {
  const bases = [[15, 6], [25, 10], [40, 16]];
  const base = Number.isInteger(difficulty) ? bases[difficulty] : null;
  if (!base) throw new HttpsError("failed-precondition", "The task difficulty is invalid.");
  const level = catLevel(requireCounter(profile.experience));
  const scale = (amount) => Math.floor(amount * (level + 9) / 10);
  const allowance = (amount, cap, consumed) =>
    Math.max(0, Math.min(scale(amount), scale(cap) - requireCounter(consumed)));
  const experience = allowance(base[0], 150, totals.taskExperience);
  const fishCoins = allowance(base[1], 60, totals.taskFishCoins);
  const nextExperience = requireCounter(profile.experience + experience);
  const nextLevel = catLevel(nextExperience);
  const levelFishCoins = 5 * (nextLevel - level) * (nextLevel + level + 1) / 2;
  const levelTickets = Math.floor(nextLevel / 5) - Math.floor(level / 5);
  return {
    experience, fishCoins, levelFishCoins, levelTickets,
    profile: {
      experience: nextExperience,
      fishCoins: requireCounter(requireCounter(profile.fishCoins) + fishCoins + levelFishCoins),
      tickets: requireCounter(requireCounter(profile.tickets) + levelTickets),
    },
  };
}

async function readAccount(transaction, reference) {
  const account = (await transaction.get(reference)).data();
  if (account?.enabled !== true || account.initialized !== true) {
    throw new HttpsError("permission-denied", "Task sync is not enabled for this account.");
  }
  return account;
}

function occurrenceReference(account, taskId, day) {
  const id = createHash("sha256").update(JSON.stringify([taskId, day])).digest("hex");
  return account.collection("occurrences").doc(id);
}

function requestPayload(data) {
  if (!data || typeof data.taskId !== "string" || !identity.test(data.taskId) ||
      typeof data.operationId !== "string" || !identity.test(data.operationId) ||
      !dateFromKey(data.day) || (data.confirmIncomplete !== undefined && typeof data.confirmIncomplete !== "boolean")) {
    throw new HttpsError("invalid-argument", "A task ID, operation ID and completion date are required.");
  }
  return { taskId: data.taskId, day: data.day, confirmIncomplete: data.confirmIncomplete === true };
}

export async function completeTask(db, uid, data, now = new Date()) {
  const request = requestPayload(data);
  const account = db.collection("taskSyncAccounts").doc(uid);
  const operation = account.collection("operations").doc(data.operationId);
  const taskRef = account.collection("tasks").doc(request.taskId);
  const timestamp = now.toISOString();

  return db.runTransaction(async (transaction) => {
    const accountData = await readAccount(transaction, account);
    const previous = (await transaction.get(operation)).data();
    if (previous) {
      if (previous.taskId !== request.taskId || previous.day !== request.day ||
          previous.confirmIncomplete !== request.confirmIncomplete) {
        throw new HttpsError("already-exists", "This operation ID belongs to a different request.");
      }
      return previous.result;
    }
    const task = (await transaction.get(taskRef)).data();
    if (!task || task.deleted === true) throw new HttpsError("not-found", "This task no longer exists.");

    const occurrenceDay = task.daily === true ? request.day : "once";
    const occurrenceRef = occurrenceReference(account, request.taskId, occurrenceDay);
    const occurrence = (await transaction.get(occurrenceRef)).data();
    if (occurrence?.completed && occurrence.receipt) {
      const result = { ...occurrence.receipt, newlyAwarded: false };
      transaction.create(operation, { ...request, result });
      return result;
    }
    if (request.day !== dayKey(now, accountData.timeZone ?? "UTC")) {
      throw new HttpsError("failed-precondition", "This endpoint only settles the current account day.");
    }
    if (task.daily === true && !repeatsOn(task, request.day)) {
      throw new HttpsError("failed-precondition", "This task is not scheduled for the requested day.");
    }
    const subtasks = (task.subtasks ?? []).map((subtask) => subtask.id);
    if (!request.confirmIncomplete && subtasks.some((id) => !occurrence?.completedSubtaskIds?.includes(id))) {
      throw new HttpsError("failed-precondition", "Confirm completing the remaining subtasks first.");
    }
    const revision = requireCounter(requireCounter(accountData.revision ?? 0) + 1);
    const change = account.collection("changes").doc(String(revision));
    let profile = { experience: accountData.experience, fishCoins: accountData.fishCoins, tickets: accountData.tickets };
    let receipt = occurrence?.receipt;
    const newlyAwarded = !occurrence?.rewardGranted;
    if (!newlyAwarded && !receipt) {
      throw new HttpsError("failed-precondition", "The original reward receipt must be restored before completing this task again.");
    }
    if (newlyAwarded) {
      const dayRef = account.collection("rewardDays").doc(request.day);
      const totals = (await transaction.get(dayRef)).data() ?? { taskExperience: 0, taskFishCoins: 0 };
      const reward = award(accountData, totals, task.difficulty);
      receipt = {
        id: occurrenceRef.id, taskId: request.taskId, day: occurrenceDay, rewardedLocalDay: request.day,
        experience: reward.experience, fishCoins: reward.fishCoins, tickets: 0,
        levelFishCoins: reward.levelFishCoins, levelTickets: reward.levelTickets,
      };
      profile = reward.profile;
      transaction.set(dayRef, { firstTaskSettled: true, rewardRulesInitialized: true,
        taskExperience: totals.taskExperience + receipt.experience,
        taskFishCoins: totals.taskFishCoins + receipt.fishCoins,
      }, { merge: true });
    }
    const snapshot = { ...task };
    delete snapshot.fieldRevisions;
    delete snapshot.revision;
    receipt = { ...receipt, snapshot, completedUtc: timestamp, completedLocalDay: request.day, revoked: false };
    const result = { ...receipt, newlyAwarded };
    const completed = {
      taskId: request.taskId, day: occurrenceDay, completed: true, completedSubtaskIds: subtasks,
      completedUtc: timestamp, completedLocalDay: request.day, rewardGranted: true, receipt,
    };
    transaction.update(account, { ...profile, revision });
    transaction.set(occurrenceRef, completed, { merge: true });
    transaction.create(change, { revision, occurrence: completed, profile });
    transaction.create(operation, { ...request, result });
    return result;
  });
}

export async function pullTaskChanges(db, uid, afterRevision) {
  if (!Number.isInteger(afterRevision) || afterRevision < 0 || afterRevision > maxBalance) {
    throw new HttpsError("invalid-argument", "A nonnegative integer sync revision is required.");
  }
  const account = db.collection("taskSyncAccounts").doc(uid);
  return db.runTransaction(async (transaction) => {
    const profile = await readAccount(transaction, account);
    const latest = requireCounter(profile.revision ?? 0);
    if (afterRevision > latest) {
      throw new HttpsError("failed-precondition", "The saved revision is ahead of this account.");
    }
    if (afterRevision === latest) return { changes: [], nextRevision: latest, hasMore: false };

    const query = account.collection("changes").where("revision", ">", afterRevision).orderBy("revision").limit(50);
    const records = await transaction.get(query);
    const changes = records.docs.map((document) => document.data());
    const nextRevision = afterRevision + changes.length;
    if (changes.length === 0 || changes.some((change, index) => change.revision !== afterRevision + index + 1)) {
      throw new HttpsError("failed-precondition", "The account change history has a missing revision.");
    }
    return { changes, nextRevision, hasMore: nextRevision < latest };
  }, { readOnly: true });
}
const taskFields = {
  title: (value) => typeof value === "string" && value.trim().length > 0 && value.trim().length <= 100,
  description: (value) => typeof value === "string" && value.length <= 500,
  difficulty: (value) => Number.isInteger(value) && value >= 0 && value <= 2,
  tagIds: (value) => Array.isArray(value) && value.length <= 100 &&
    value.every((id) => typeof id === "string" && identity.test(id)) && new Set(value).size === value.length,
  subtasks: (value) => Array.isArray(value) && value.length <= 100 && value.every((subtask) =>
    subtask && typeof subtask.id === "string" && identity.test(subtask.id)
    && typeof subtask.title === "string" && subtask.title.trim().length > 0 && subtask.title.trim().length <= 150)
    && new Set(value.map((subtask) => subtask.id)).size === value.length,
  schedule: (value) => value && typeof value.daily === "boolean" && typeof value.scheduled === "boolean"
    && (value.scheduled || value.daily ? Boolean(dateFromKey(value.date)) : value.date === "")
    && Number.isInteger(value.repeatUnit) && value.repeatUnit >= 0 && value.repeatUnit <= 5
    && Number.isInteger(value.repeatInterval) && value.repeatInterval >= 0 && value.repeatInterval <= 999
    && Number.isInteger(value.repeatWeekdays) && value.repeatWeekdays >= 0 && value.repeatWeekdays <= 127
    && (value.repeatUntil === "" || Boolean(dateFromKey(value.repeatUntil)) && value.repeatUntil >= value.date),
};

function definitionRequest(data) {
  if (!data || typeof data.taskId !== "string" || !identity.test(data.taskId) ||
      typeof data.operationId !== "string" || !identity.test(data.operationId) ||
      !Number.isInteger(data.baseRevision) || data.baseRevision < 0 || data.baseRevision > maxBalance ||
      !["create", "edit", "delete"].includes(data.action)) {
    throw new HttpsError("invalid-argument", "A task action, task ID, operation ID and base revision are required.");
  }
  const fields = data.fields ?? {};
  if (typeof fields !== "object" || Array.isArray(fields) || Object.keys(fields).some((key) =>
    !Object.hasOwn(taskFields, key) || !taskFields[key](fields[key]))) {
    throw new HttpsError("invalid-argument", "The task definition contains an invalid field.");
  }
  if ((data.action === "create" && (data.baseRevision !== 0 || !fields.title || fields.difficulty === undefined)) ||
      (data.action === "edit" && Object.keys(fields).length === 0) ||
      (data.action === "delete" && Object.keys(fields).length !== 0)) {
    throw new HttpsError("invalid-argument", "The fields do not match the task action.");
  }
  const normalized = {};
  for (const key of Object.keys(fields).sort()) {
    const value = fields[key];
    if (key === "title") normalized.title = value.trim();
    else if (key === "subtasks") normalized.subtasks = value.map(({ id, title }) => ({ id, title: title.trim() }));
    else if (key === "schedule") {
      const { daily, scheduled, date, repeatUnit, repeatInterval, repeatWeekdays, repeatUntil } = value;
      normalized.schedule = { daily, scheduled: daily || scheduled, date, repeatUnit, repeatInterval, repeatWeekdays, repeatUntil };
    } else normalized[key] = value;
  }
  return { taskId: data.taskId, action: data.action, baseRevision: data.baseRevision, fields: normalized };
}

export async function saveTaskDefinition(db, uid, data, now = new Date()) {
  const request = definitionRequest(data);
  const fingerprint = createHash("sha256").update(JSON.stringify(request)).digest("hex");
  const account = db.collection("taskSyncAccounts").doc(uid);
  const operation = account.collection("operations").doc(data.operationId);
  const taskRef = account.collection("tasks").doc(request.taskId);
  return db.runTransaction(async (transaction) => {
    const accountData = await readAccount(transaction, account);
    const previous = (await transaction.get(operation)).data();
    if (previous) {
      if (previous.fingerprint !== fingerprint) throw new HttpsError("already-exists", "This operation ID belongs to a different request.");
      return previous.result;
    }
    const current = (await transaction.get(taskRef)).data();
    const latest = requireCounter(accountData.revision ?? 0);
    if (request.baseRevision > latest) throw new HttpsError("failed-precondition", "The saved revision is ahead of this account.");
    if (request.action === "create" && current) throw new HttpsError("already-exists", "This task ID is already in use.");
    if (request.action !== "create" && (!current || current.deleted)) throw new HttpsError("not-found", "This task no longer exists.");
    if (current && request.action === "edit") {
      const conflicts = Object.keys(request.fields).filter((field) =>
        (current.fieldRevisions?.[field] ?? current.revision ?? 0) > request.baseRevision);
      if (conflicts.length) throw new HttpsError("aborted", "Some task fields changed on another device.", { conflicts });
      const today = dayKey(now, accountData.timeZone ?? "UTC");
      const occurrenceDay = current.daily ? today : "once";
      const occurrence = (await transaction.get(occurrenceReference(account, request.taskId, occurrenceDay))).data();
      if (!current.daily && occurrence?.completed) throw new HttpsError("failed-precondition", "Completed tasks are read-only.");
      if (request.fields.schedule && request.fields.schedule.daily !== Boolean(current.daily)) {
        throw new HttpsError("failed-precondition", "Changing between Daily and Todo requires occurrence migration.");
      }
    }
    if (request.action === "delete" && (current.revision ?? 0) > request.baseRevision) {
      throw new HttpsError("aborted", "The task changed after it was opened.");
    }
    const revision = requireCounter(latest + 1);
    const { schedule, ...fields } = request.fields;
    const fieldRevisions = Object.fromEntries(Object.keys(taskFields).map((field) =>
      [field, current?.fieldRevisions?.[field] ?? current?.revision ?? revision]));
    for (const field of Object.keys(request.fields)) fieldRevisions[field] = revision;
    const task = request.action === "delete" ? { id: request.taskId, deleted: true, revision } : {
      daily: false, scheduled: false, date: "", description: "", tagIds: [], subtasks: [],
      ...current, ...fields, ...schedule, fieldRevisions, id: request.taskId, revision,
    };
    const result = { revision, task };
    transaction.set(taskRef, task);
    transaction.update(account, { revision });
    transaction.create(account.collection("changes").doc(String(revision)), result);
    transaction.create(operation, { fingerprint, result });
    return result;
  });
}
export async function saveTaskOccurrence(db, uid, data, now = new Date()) {
  const request = requestPayload(data);
  const { action, subtaskId, isDone, receiptId } = data;
  if (action === "subtask") {
    if (typeof subtaskId !== "string" || !identity.test(subtaskId) || typeof isDone !== "boolean") {
      throw new HttpsError("invalid-argument", "A subtask ID and completion flag are required.");
    }
  } else if (action !== "undo" || typeof receiptId !== "string" || !identity.test(receiptId)) {
    throw new HttpsError("invalid-argument", "A completion receipt ID is required to undo the task.");
  }
  const fingerprint = createHash("sha256").update(JSON.stringify([
    action, request.taskId, request.day, action === "subtask" ? [subtaskId, isDone] : receiptId,
  ])).digest("hex");
  const account = db.collection("taskSyncAccounts").doc(uid);
  const operation = account.collection("operations").doc(data.operationId);
  return db.runTransaction(async (transaction) => {
    const profile = await readAccount(transaction, account);
    const previous = (await transaction.get(operation)).data();
    if (previous) {
      if (previous.fingerprint !== fingerprint) throw new HttpsError("already-exists", "This operation ID belongs to a different request.");
      return previous.result;
    }
    const task = (await transaction.get(account.collection("tasks").doc(request.taskId))).data();
    if (!task || task.deleted) throw new HttpsError("not-found", "This task no longer exists.");
    if (dayKey(now, profile.timeZone ?? "UTC") !== request.day) {
      throw new HttpsError("failed-precondition", "This action applies to the current account day.");
    }
    const day = task.daily ? request.day : "once";
    const reference = occurrenceReference(account, request.taskId, day);
    const current = (await transaction.get(reference)).data();
    const occurrence = { taskId: request.taskId, day, completed: false, rewardGranted: false,
      completedSubtaskIds: [], ...current };
    if (action === "undo") {
      if (occurrence.receipt?.id !== receiptId) {
        throw new HttpsError("failed-precondition", "This completion can no longer be restored.");
      }
      if (!occurrence.completed && occurrence.receipt.revoked) {
        const result = { occurrence, changed: false };
        transaction.create(operation, { fingerprint, result });
        return result;
      }
      if (!occurrence.completed) throw new HttpsError("failed-precondition", "This task is not complete.");
      occurrence.completed = false;
      occurrence.receipt = { ...occurrence.receipt, revoked: true };
    } else {
      if (task.daily && !repeatsOn(task, request.day)) {
        throw new HttpsError("failed-precondition", "This task is not scheduled for the requested day.");
      }
      if (occurrence.completed) throw new HttpsError("failed-precondition", "Completed tasks are read-only.");
      if (!(task.subtasks ?? []).some((subtask) => subtask.id === subtaskId)) {
        throw new HttpsError("not-found", "This subtask no longer exists.");
      }
      const completed = new Set(occurrence.completedSubtaskIds);
      if (isDone) completed.add(subtaskId);
      else completed.delete(subtaskId);
      occurrence.completedSubtaskIds = [...completed];
    }
    const revision = requireCounter(requireCounter(profile.revision ?? 0) + 1);
    const result = { revision, occurrence, changed: true };
    transaction.set(reference, occurrence);
    transaction.update(account, { revision });
    transaction.create(account.collection("changes").doc(String(revision)), { revision, occurrence });
    transaction.create(operation, { fingerprint, result });
    return result;
  });
}