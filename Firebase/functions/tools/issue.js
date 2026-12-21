import { randomBytes } from 'node:crypto';
import { writeFile, unlink } from 'node:fs/promises';
import { initializeApp } from 'firebase-admin/app';
import { getFirestore } from 'firebase-admin/firestore';
import { hash } from '../src/store.js';

const [projectId,quantity,destination]=process.argv.slice(2);
const count=Number(quantity);
if(!projectId || !Number.isInteger(count) || count<1 || count>400 || !destination?.endsWith('.codes'))
  throw Error('Usage: npm run codes -- <project-id> <1-400> <new-file.codes>');
if(projectId.startsWith('demo-') && !process.env.FIRESTORE_EMULATOR_HOST)
  throw Error('Use the local Firestore emulator for demo projects.');
const db=getFirestore(initializeApp({projectId}));
const codes=Array.from({length:count},()=>randomBytes(16).toString('hex').toUpperCase());
const batch=db.batch();
for(const code of codes) batch.create(db.collection('syncCodes').doc(hash(code)),{createdAt:Date.now()});
const text=codes.map(code=>code.match(/.{4}/g).join('-')).join('\n')+'\n';
await writeFile(destination,text,{flag:'wx',mode:0o600});
try {
  await batch.commit();
  console.log('Created '+count+' one-time codes. Keep the output file private.');
} catch(error) {
  // A lost acknowledgement may mean all codes are already active.
  const snapshot=await db.collection('syncCodes').doc(hash(codes[0])).get();
  if(!snapshot.exists) {await unlink(destination); throw error;}
  console.log('Verified committed batch after connection error.');
}
