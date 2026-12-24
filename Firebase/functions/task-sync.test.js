import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { test } from "node:test";
import { initializeApp, deleteApp } from "firebase-admin/app";
import { getFirestore } from "firebase-admin/firestore";
import { completeTask, pullTaskChanges, repeatsOn, saveTaskDefinition, saveTaskOccurrence } from "./task-sync.js";

if (!/^127\.0\.0\.1:\d+$/.test(process.env.FIRESTORE_EMULATOR_HOST ?? "")) {
  throw new Error("Run these tests against an isolated loopback Firestore emulator.");
}

const projectId = "demo-catquest-task-sync";
const instant = new Date("2026-11-28T16:10:00Z");
const day = "2026-11-29";

async function fixture(run) {
  const app = initializeApp({ projectId }, randomUUID());
  const db = getFirestore(app);
  const uid = randomUUID();
  const account = db.collection("taskSyncAccounts").doc(uid);
  try {
    await account.set({ enabled: true, initialized: true, timeZone: "Asia/Kuala_Lumpur",
      experience: 0, fishCoins: 0, tickets: 0 });
    await run(db, uid, account);
  } finally {
    await deleteApp(app);
  }
}

test("concurrent devices settle a Daily once and each retry returns its own stored result", async () => {
  await fixture(async (db, uid, account) => {
    await account.collection("tasks").doc("study").set({ daily: true, date: day, difficulty: 0 });
    const requests = ["phone", "desktop"].map((operationId) => ({ taskId: "study", day, operationId }));
    const results = await Promise.all(requests.map((request) => completeTask(db, uid, request, instant)));
    assert.equal(results.filter((result) => result.newlyAwarded).length, 1);
    assert.equal(results[0].id, results[1].id);
    for (let index = 0; index < requests.length; index++) {
      assert.deepEqual(await completeTask(db, uid, requests[index], new Date("2026-11-30T12:00Z")), results[index]);
    }
    await assert.rejects(completeTask(db, uid, { ...requests[0], confirmIncomplete: true }, instant),
      { code: "already-exists" });
    const profile = (await account.get()).data();
    assert.equal(profile.experience, 15);
    assert.equal(profile.fishCoins, 6);
  });
});

test("different tasks compete for the last allowance without dropping completion", async () => {
  await fixture(async (db, uid, account) => {
    await account.collection("rewardDays").doc(day).set({ taskExperience: 148, taskFishCoins: 59 });
    await Promise.all(["a", "b"].map((id) => account.collection("tasks").doc(id).set({ difficulty: 2 })));
    const results = await Promise.all(["a", "b"].map((taskId) =>
      completeTask(db, uid, { taskId, day, operationId: taskId }, instant)));
    assert.deepEqual(results.map((result) => result.experience).sort(), [0, 2]);
    assert.deepEqual(results.map((result) => result.fishCoins).sort(), [0, 1]);
    const completed = await account.collection("occurrences").where("completed", "==", true).get();
    assert.equal(completed.size, 2);
  });
});

test("a restored Todo keeps its original receipt and never pays again", async () => {
  await fixture(async (db, uid, account) => {
    await account.collection("tasks").doc("once").set({ difficulty: 1 });
    const first = await completeTask(db, uid, { taskId: "once", day, operationId: "first" }, instant);
    const undo = { taskId: "once", day, operationId: "undo", action: "undo", receiptId: first.id };
    const undone = await saveTaskOccurrence(db, uid, undo, instant);
    assert.equal(undone.occurrence.completed, false);
    assert.equal(undone.occurrence.receipt.revoked, true);
    assert.deepEqual(await saveTaskOccurrence(db, uid, undo, instant), undone);
    const second = await completeTask(db, uid, { taskId: "once", day, operationId: "again" }, instant);
    assert.equal(second.id, first.id);
    assert.equal(second.newlyAwarded, false);
    const profile = (await account.get()).data();
    assert.equal(profile.experience, 25);
    assert.equal(profile.fishCoins, 10);
  });
});

test("rejects disabled accounts, backdated settlement and unconfirmed completion of subtasks", async () => {
  await fixture(async (db, uid, account) => {
    await account.collection("tasks").doc("read").set({ difficulty: 0, subtasks: [{ id: "chapter" }] });
    const request = { taskId: "read", day, operationId: "read" };
    await assert.rejects(completeTask(db, uid, request, instant), { code: "failed-precondition" });
    await assert.rejects(completeTask(db, uid, { ...request, day: "2026-11-28" }, instant),
      { code: "failed-precondition" });
    await account.update({ enabled: false });
    await assert.rejects(completeTask(db, uid, { ...request, confirmIncomplete: true }, instant),
      { code: "permission-denied" });
    assert.equal((await account.collection("operations").get()).size, 0);
  });
});

test("repeat rules handle invalid dates, weekday masks and ordinal months", () => {
  assert.equal(repeatsOn({ date: "2026-02-30" }, day), false);
  assert.equal(repeatsOn({ date: "2026-11-23", repeatUnit: 1, repeatWeekdays: 64 }, day), true);
  assert.equal(repeatsOn({ date: "2026-09-27", repeatUnit: 5 }, day), false);
  assert.equal(repeatsOn({ date: "2026-09-27", repeatUnit: 5 }, "2026-11-22"), true);
});

test("level-up bonuses and the receipt commit atomically", async () => {
  await fixture(async (db, uid, account) => {
    await account.update({ experience: 95 });
    await account.collection("tasks").doc("level").set({ difficulty: 0 });
    const request = { taskId: "level", day, operationId: "level" };
    const result = await completeTask(db, uid, request, instant);
    assert.equal(result.experience, 15);
    assert.equal(result.fishCoins, 6);
    assert.equal(result.levelFishCoins, 10);
    assert.deepEqual(await completeTask(db, uid, request, instant), result);
    const profile = (await account.get()).data();
    assert.equal(profile.experience, 110);
    assert.equal(profile.fishCoins, 16);
  });
});

test("the second device sees one committed delta, including profile and completion", async () => {
  await fixture(async (db, uid, account) => {
    assert.deepEqual(await pullTaskChanges(db, uid, 0), { changes: [], nextRevision: 0, hasMore: false });
    await account.collection("tasks").doc("read").set({ difficulty: 0 });
    const request = { taskId: "read", day, operationId: "phone" };
    await completeTask(db, uid, request, instant);
    await completeTask(db, uid, request, instant);
    await completeTask(db, uid, { ...request, operationId: "desktop" }, instant);
    const pulled = await pullTaskChanges(db, uid, 0);
    assert.equal(pulled.nextRevision, 1);
    assert.equal(pulled.hasMore, false);
    assert.equal(pulled.changes.length, 1);
    assert.equal(pulled.changes[0].occurrence.completed, true);
    assert.deepEqual(pulled.changes[0].profile, { experience: 15, fishCoins: 6, tickets: 0 });
    assert.deepEqual(await pullTaskChanges(db, uid, pulled.nextRevision), {
      changes: [], nextRevision: 1, hasMore: false,
    });
    await assert.rejects(pullTaskChanges(db, uid, 2), { code: "failed-precondition" });
    await assert.rejects(pullTaskChanges(db, "another-user", 0), { code: "permission-denied" });
  });
});

test("pull paginates changes and refuses to skip a missing revision", async () => {
  await fixture(async (db, uid, account) => {
    const batch = db.batch();
    batch.update(account, { revision: 51 });
    for (let revision = 1; revision <= 51; revision++) {
      batch.create(account.collection("changes").doc(String(revision)), { revision });
    }
    await batch.commit();
    const first = await pullTaskChanges(db, uid, 0);
    assert.equal(first.changes.length, 50);
    assert.equal(first.nextRevision, 50);
    assert.equal(first.hasMore, true);
    assert.deepEqual(await pullTaskChanges(db, uid, first.nextRevision), {
      changes: [{ revision: 51 }], nextRevision: 51, hasMore: false,
    });
    await account.collection("changes").doc("25").delete();
    await assert.rejects(pullTaskChanges(db, uid, 0), { code: "failed-precondition" });
  });
});
test("task edits merge across different fields and conflict across the same field", async () => {
  await fixture(async (db, uid) => {
    const taskId = "lesson";
    const create = { action: "create", operationId: "create", taskId, baseRevision: 0, fields: { title: "Read", difficulty: 1 } };
    const original = await saveTaskDefinition(db, uid, create, instant);
    assert.equal(original.revision, 1);
    assert.deepEqual(await saveTaskDefinition(db, uid, create, instant), original);
    const edit = { action: "edit", taskId, baseRevision: 1 };
    const results = await Promise.all([
      saveTaskDefinition(db, uid, { ...edit, operationId: "phone", fields: { title: "Read chapter" } }, instant),
      saveTaskDefinition(db, uid, { ...edit, operationId: "desktop", fields: { description: "Take notes" } }, instant),
    ]);
    const latest = results.sort((left, right) => right.revision - left.revision)[0];
    assert.equal(latest.task.title, "Read chapter");
    assert.equal(latest.task.description, "Take notes");
    await assert.rejects(saveTaskDefinition(db, uid, {
      ...edit, operationId: "stale", fields: { title: "Old title" },
    }, instant), (error) => error.code === "aborted" && error.details.conflicts.join() === "title");
    const changes = await pullTaskChanges(db, uid, 1);
    assert.equal(changes.nextRevision, 3);
    assert.deepEqual(changes.changes.at(-1), latest);
  });
});

test("deleted tasks stay deleted when an offline edit or creation is retried", async () => {
  await fixture(async (db, uid) => {
    const taskId = "outdated";
    const create = { action: "create", operationId: "create", taskId, baseRevision: 0, fields: { title: "Old", difficulty: 0 } };
    await saveTaskDefinition(db, uid, create, instant);
    const remove = { action: "delete", operationId: "delete", taskId, baseRevision: 1 };
    const removed = await saveTaskDefinition(db, uid, remove, instant);
    assert.deepEqual(removed, { revision: 2, task: { id: taskId, deleted: true, revision: 2 } });
    assert.deepEqual(await saveTaskDefinition(db, uid, remove, instant), removed);
    await assert.rejects(saveTaskDefinition(db, uid, { ...create, operationId: "create-again" }, instant),
      { code: "already-exists" });
    await assert.rejects(saveTaskDefinition(db, uid, {
      action: "edit", operationId: "offline", taskId, baseRevision: 1, fields: { title: "Stale edit" },
    }, instant), { code: "not-found" });
    await assert.rejects(completeTask(db, uid, { taskId, day, operationId: "complete" }, instant),
      { code: "not-found" });
  });
});

test("a subtask update from one device satisfies the other device's completion check", async () => {
  await fixture(async (db, uid, account) => {
    await account.collection("tasks").doc("read").set({ difficulty: 0, subtasks: [{ id: "chapter" }] });
    const toggle = { action: "subtask", taskId: "read", day, subtaskId: "chapter",
      isDone: true, operationId: "phone" };
    const toggled = await saveTaskOccurrence(db, uid, toggle, instant);
    assert.deepEqual(toggled.occurrence.completedSubtaskIds, ["chapter"]);
    assert.deepEqual(await saveTaskOccurrence(db, uid, toggle, instant), toggled);
    const result = await completeTask(db, uid, { taskId: "read", day, operationId: "desktop" }, instant);
    assert.equal(result.experience, 15);
    await assert.rejects(saveTaskOccurrence(db, uid, { ...toggle, isDone: false, operationId: "late" }, instant),
      { code: "failed-precondition" });
  });
});