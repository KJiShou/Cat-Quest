import { readFile } from 'node:fs/promises';
import { initializeApp } from 'firebase-admin/app';
import { getFirestore } from 'firebase-admin/firestore';
import { hash } from '../src/store.js';

const [projectId,...versions]=process.argv.slice(2);
if(!projectId || !versions.every(x=>/^\d+\.\d+\.\d+$/.test(x))) throw Error('Specify project ID followed by approved release versions.');
if(projectId.startsWith('demo-')&&!process.env.FIRESTORE_EMULATOR_HOST) throw Error('Missing emulator.');
const db=getFirestore(initializeApp({projectId}));
const catalog=JSON.parse(await readFile(new URL('../../../docs/mail/catalog.json',import.meta.url),'utf8'));
const batch=db.batch();
for(const {id,experience,fishCoins,bossTickets} of catalog.letters)
  batch.set(db.collection('syncGifts').doc(hash('reward:'+id)),{experience,fishCoins,bossTickets});
for(const version of versions)
  batch.set(db.collection('syncGifts').doc(hash('version-bonus:'+version)),{experience:888,fishCoins:888,bossTickets:8});
await batch.commit();
