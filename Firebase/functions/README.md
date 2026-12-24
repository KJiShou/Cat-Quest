# Task sync functions

Firebase Auth supplies the account UID for every callable. Test fixtures provision
the account through the Admin SDK. Firestore client rules grant no access to
`taskSyncAccounts`.

- `saveSyncedTaskDefinition` accepts `taskId`, `operationId`, `baseRevision`,
  `action` (create, edit or delete), and editable `fields`. Schedule fields are
  edited as a group. Concurrent edits to distinct fields merge. A conflicting
  field returns `aborted` with the field names. Deletion leaves a tombstone.
- `completeSyncedTask` accepts `taskId`, `operationId`, `day` (YYYY-MM-DD), and
  optional `confirmIncomplete`. It settles the current account day.
- `saveSyncedTaskOccurrence` accepts current-day subtask edits and undo by receipt. Undo retains credited rewards.
- `pullSyncedTaskChanges` accepts `afterRevision` and returns up to 50 committed
  changes in revision order. Apply the page and advance its cursor together.

Account import, Daily/Todo conversion
and settlement for offline past days are pending. The Unity clients do not
call these functions yet. Keep the functions in the emulator until account
import, the offline outbox, and all shared wallet writers are wired.

Run `npm ci` with Node 22, start an isolated Firestore emulator for
`demo-catquest-task-sync`, then run `npm test` with
`FIRESTORE_EMULATOR_HOST` set to its loopback address.
