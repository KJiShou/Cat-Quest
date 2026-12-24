import { initializeApp } from 'firebase-admin/app';
import { getAuth } from 'firebase-admin/auth';
import { getFirestore } from 'firebase-admin/firestore';
import { HttpsError, onCall, onRequest } from 'firebase-functions/v2/https';
import { dispatch } from './src/store.js';
import { SyncError } from './src/merge.js';

import { completeTask, pullTaskChanges, saveTaskDefinition, saveTaskOccurrence } from "./task-sync.js";

initializeApp();
const db=getFirestore();
export const catQuestSync=onRequest({region:'asia-southeast1',maxInstances:8,timeoutSeconds:60,invoker:'public'},async(req,res)=>{
  res.set('Cache-Control','no-store');
  if(req.method!=='POST' || !req.is('application/json') || req.rawBody.length>2400000) {
    res.status(400).json({message:'Invalid sync request.'}); return;
  }
  let identity;
  try {
    const token=/^Bearer ([^\s]+)$/i.exec(req.get('Authorization')??'')?.[1];
    if(token) identity=await getAuth().verifyIdToken(token);
  } catch { /* Return the same response for invalid, expired, and missing tokens. */ }
  if(!identity || identity.firebase.sign_in_provider!=='google.com') {
    res.status(401).json({message:'Sign in with Google again.'}); return;
  }
  try {
    res.json(await dispatch(db,identity.uid,req.body));
  } catch(error) {
    if(error instanceof SyncError) {res.status(error.status).json({message:error.message});return;}
    // Do not log task data, user credentials, codes, or the request body.
    console.error('Cloud sync transaction failed',error.code??error.name);
    res.status(503).json({message:'Sync unavailable. Changes remain on this device.'});
  }
});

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
