import { initializeApp } from "firebase-admin/app";
import { getFirestore } from "firebase-admin/firestore";
import { HttpsError, onCall } from "firebase-functions/v2/https";
import { completeTask, pullTaskChanges, saveTaskDefinition, saveTaskOccurrence } from "./task-sync.js";

initializeApp();

export const completeSyncedTask = onCall(async (request) => {
  if (!request.auth) throw new HttpsError("unauthenticated", "Sign in to complete a synced task.");
  return completeTask(getFirestore(), request.auth.uid, request.data);
});

export const pullSyncedTaskChanges = onCall(async (request) => {
  if (!request.auth) throw new HttpsError("unauthenticated", "Sign in to read synced task changes.");
  return pullTaskChanges(getFirestore(), request.auth.uid, request.data?.afterRevision);
});
export const saveSyncedTaskDefinition = onCall(async (request) => {
  if (!request.auth) throw new HttpsError("unauthenticated", "Sign in to update a synced task.");
  return saveTaskDefinition(getFirestore(), request.auth.uid, request.data);
});
export const saveSyncedTaskOccurrence = onCall(async (request) => {
  if (!request.auth) throw new HttpsError("unauthenticated", "Sign in to update a synced task.");
  return saveTaskOccurrence(getFirestore(), request.auth.uid, request.data);
});