# Private cloud saves

[English](CLOUD_SYNC.md) | [简体中文](CLOUD_SYNC.zh-CN.md) · [Google accounts and public rankings](SETUP.md)

On a phone, open **Settings → Cloud sync**. On desktop, open **Settings → Account → Cloud sync**. Sign in with Google and redeem one Developer Code. The entitlement belongs to the Firebase UID. Other devices using that account can turn on their own sync switch. Every device starts with sync off. This version has no RM10 checkout.

## Player experience

When independent saves exist on both sides, pick a primary save. Optionally import unfinished tasks with their subtasks and tags. The primary save's tag wins when names match. Currency, equipment, claims and history come from the primary save. The same review appears after deliberately disabling sync and making independent progress. A routine offline reconnect automatically sends queued edits.

Before switching, the app writes a portable SQLite backup next to the database under `CloudBackups/before-cloud-*.sqlite3`. Treat backups as private. Resolve pending changes and disable sync on that device before restoring a backup through the in-game import flow.

If another device replaces the primary save while this one is offline, open **Review saves**. Cancel to keep the current save, or join the new save and optionally import unfinished tasks. Pending rewards from the old save stay with that save. When edits or conflicts are pending, the app also keeps a local recovery copy at `CloudBackups/unsynced-*.sqlite3`. It contains the original queue and account identifier. Keep this copy private and use the portable backup for imports.

- Shared data includes tasks, recurrence, occurrences, history, daily rewards, focus, currency, inventory, upgrades, chests, battles, tutorial and mail state. Device preferences, account credentials, notification settings and public leaderboard consent stay local.
- Offline task edits, completions and focus records use a transactional SQLite outbox. The service settles rewards for the actual completion date in the account time zone. Purchases, claims, upgrades and battles require connectivity. Finish active sessions and settle pending changes before turning off sync.
- Independent fields merge automatically. If both devices edit the same field, choose a version or merge the edits in **Review edits**. On a phone, **Review conflicting edits** in task details opens that task's two versions. **Settings → Review sync → Review edits** also includes conflicts for deleted tasks. Other tasks keep syncing while you decide.
- Deletion plus completion keeps the task deleted and records one result. One online timer is shared. Offline focus intervals are deduplicated in UTC.
- The initial device zone becomes the account zone. A fixed offset is used for unknown system identifiers. Use **Time zone** to choose an IANA zone such as `America/New_York` for daylight saving changes or an offset such as `UTC+08:00`.

## Desktop pet bond

Windows and Mac read the same `Profile.petBond`. A device keeps its mode, visibility, size, position and clock settings locally. When sync is off, SQLite holds the bond. When sync is on, offline taps are provisional and other growth is calculated when task and Focus commands are accepted.

Deploy the compatible Functions handler before releasing clients. It advertises `petBondVersion: 1` in save replies. A desktop client waits for that capability before adding a tap to its journal. The server accepts the original Mac before/after profile format, extracts one interaction ID and ignores proposed point totals or unrelated profile edits. New journal entries include `petUtc`. Each save generation keeps private `PetDays` quotas and `PetTouches` receipts. Account dates, a two-second filter and five effective taps per day are shared across devices. A zone change carries spent taps forward. Focus remainders stay on their original date.

An uninitialized profile triggers `InitializePetBond` after the client drains the feed or a backfill in the first relevant server transaction. Count non-revoked task completions and eligible time from completed and early-ended sessions before that event. The one-time credit is capped at 20. Existing initialized profiles skip it. Each first qualifying task adds 3 points and every 600 seconds of non-overlapping eligible Focus in one day adds 2 points, up to 300 total. Run the emulator tests and `Tools/Verify-CloudSync.ps1` before deploying. No bulk rewrite is required.

## Test and configure

Use the [account guide](SETUP.md) for Firebase Authentication with Google and for the local [configuration asset](AccountConnectionConfig.asset.example). The file used by the app is `Assets/Resources/AccountConnectionConfig.asset`.

| Platform | Google identity setup | Session storage |
| --- | --- | --- |
| Windows / macOS | Desktop OAuth ID and system browser PKCE. Only use the desktop client's own secret if required. | Windows Credential Manager / Keychain |
| Android | The release uses `com.kjishou.catquest.mobile`, local development uses `com.kjishou.catquest`, and emulator checks use `com.catquest.cloudtest`. Register SHA-1 and SHA-256 for the signing certificate of each installed build that connects to Firebase. Check the Play App Signing certificate separately when applicable. Supply the same project's Web OAuth ID in `googleWebClientId`. The Unity Gradle callback adds [Credential Manager](https://developer.android.com/identity/sign-in/credential-manager-siwg). | Android Keystore protects the refresh token |
| iOS | Supply `googleIosClientId` for the correct bundle ID and `googleWebClientId`. The Unity Xcode callback configures [Google Sign-In](https://developers.google.com/identity/sign-in/ios/start-integrating), its URL scheme and client IDs. | Keychain |

Use one Google/Firebase project per environment. Keep administrator credentials, Web client secrets and plaintext codes outside the app and repository.

Install dependencies in `Firebase/functions` with `npm ci` using Node.js 22. From `Firebase`, run `firebase emulators:start --only "auth,functions,firestore" --project demo-catquest-sync` with the Firebase CLI and a supported JDK. In a second PowerShell terminal at the repository root, run the checks below. Save and close the Unity editor for the main project before using its batch-mode verifier.

```powershell
$env:FIRESTORE_EMULATOR_HOST = '127.0.0.1:8080'
node --test Firebase/functions/test/sync.test.js
./Tools/Verify-CloudSync.ps1
./Tools/Verify-CloudPlayer.ps1 -Platform Win64
./Tools/Verify-CloudPlayer.ps1 -Platform Android -Emulator emulator-5582
./Tools/Verify-CloudPlayer.ps1 -Platform Android -Emulator emulator-5582 -SkipBuild -WithWindows "$env:TEMP/CatQuest-CloudTest-Win64"
./Tools/Verify-CloudPlayer.ps1 -Platform OSXUniversal -BuildOnly
./Tools/Verify-CloudPlayer.ps1 -Platform iOS -BuildOnly
```

Use Unity 6000.3.10f1 with the relevant build modules. Substitute the serial of an ARM64-capable Android emulator. The isolated players contain a blank test scene and synthetic credentials. The paired run uses one emulator account and two distinct native SQLite databases. See [verify-rules.mjs](verify-rules.mjs) for isolated Firestore access checks. A real Google sign-in, signed release, physical device and Apple callback test remain separate release checks.

With Unity iOS Build Support installed, the iOS command exports a separate Xcode project with placeholder client IDs. It reports `CLOUD_IOS_EXPORT_PASS` after checking the GoogleSignIn package reference, native plugin, Security.framework, callback scheme and sign-in configuration. Verify signing, Keychain access, sign-in and callback handling on a Mac and an iOS device with real client IDs before release.

## Authorized release only

Use a staging project before a live release. Cloud Functions needs [Blaze billing](https://firebase.google.com/docs/functions/get-started). Client and function use `asia-southeast1`. Review and reconcile unrelated Firestore rules on the selected project before deploying. The following commands write to that project. Run in a separate administrator shell with [Application Default Credentials](https://firebase.google.com/docs/admin/setup) and no emulator environment variables.

```powershell
Set-Location Firebase
$project = '<approved-project-id>'
firebase deploy --only "functions:catQuestSync,firestore:rules" --project $project
Set-Location functions
node tools/gifts.js $project 1.5.3
npm run codes -- $project 10 "$env:USERPROFILE/catquest-private-001.codes"
```

Use actual approved versions in place of the example when registering mail gifts. Issue 1–400 codes per batch to a new private file outside the repository. Each row is a single-use 128-bit random code. Only its digest is used as the cloud key. A [transaction](https://firebase.google.com/docs/firestore/manage-data/transactions) claims the code and grants access. Retrying on an unlocked account consumes no additional code.

## Operational notes

Only the HTTPS function with a verified Google identity accesses `syncPlayers`, `syncCodes` and `syncGifts` on behalf of a client. The app does not choose the UID used for Firestore paths. Bulk save uploads are staged and activated only at the reviewed revision. Interrupted task imports can be resumed by reviewing again. Operation receipts deduplicate retries. Keep history, inactive saves and incomplete stages in mind when setting retention policy. There is no automatic cleanup job.

Idle foreground clients check roughly every 15 seconds, active timers every 4 seconds and running background clients at intervals of at least 30 seconds. A suspended app catches up after resume. Each unchanged poll uses one function invocation and one account document read. Plan for about 240 idle or 900 timer checks per device-hour, plus edits, downloads and retries. Configure [budget alerts and monitoring](https://firebase.google.com/docs/projects/billing/avoid-surprise-bills). Alerts do not enforce a hard spending cap.

Server-side accounting protects shared balances from duplicate operations. Existing local saves chosen by players and offline event times still require trust. Account sync cannot establish that offline gameplay actually happened.
