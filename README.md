# Cat Quest

[English](README.md) | [简体中文](README.zh-CN.md)

**Turn everyday tasks and focused work into progress for your cat.**

Cat Quest is a Windows desktop productivity application built with Unity and C# as a final-year project. It combines task management and Focus timers with a cat companion, experience, equipment and deterministic boss battles. The aim is to make steady effort visible and rewarding while keeping everyday planning straightforward.

Tasks and progress are saved locally. You can create and complete tasks without an account, AI connection or network access. Optional ChatGPT assistance helps you plan. An optional Google/Firebase connection lets you share selected statistics on a leaderboard.

> **Release:** [Download the latest Cat Quest release for Windows x64](https://github.com/KJiShou/Cat-Quest/releases/latest). Extract the entire ZIP and run `CatQuest.exe`, keeping all accompanying files together. This student project remains under active development. This repository contains the Unity source project and is not distributed under an open-source license.

> **Browser demo:** [Try the existing itch.io demo](https://kjishou.itch.io/cat-quest). The current source uses session-only in-memory SQLite: refreshing starts a new session. Windows is the supported option for lasting progress and device transfer. This Windows release does not update the hosted Web build; see [platform differences](docs/web-release.md).

![Cat Quest Dashboard showing the cat, task overview and daily rewards](docs/images/dashboard.png)

## New in v1.4.0

- **Faster saves as history grows:** background SQLite transactions update affected records instead of rewriting the whole JSON save.
- **Automatic upgrade:** existing JSON saves migrate on first launch; the original is retained. Later launches and saves use SQLite exclusively.
- **Portable backups:** export/import `.catquestbackup` files through Settings; old JSON imports remain supported. Account credentials and sharing authorization do not travel with progress.
- **Smoother interaction:** scoped page refreshes preserve selection and scrolling, with refined task feedback and equipment text layout.

Before updating, close Focus/battles and keep a backup. The retained JSON represents **pre-migration progress only**; older applications cannot read new SQLite progress. See [release notes](docs/releases/v1.4.0.md) and [verification results and limits](SQLITE_VERIFICATION_REPORT.md).

## Contents

- [Why Cat Quest?](#why-cat-quest)
- [Features](#features)
- [Screenshots](#screenshots)
- [Your first session](#your-first-session)
- [Progression and rewards](#progression-and-rewards)
- [Run the Unity project](#run-the-unity-project)
- [Build for Windows](#build-for-windows)
- [Optional online features](#optional-online-features)
- [Architecture](#architecture)
- [Data and privacy](#data-and-privacy)
- [Verification](#verification)
- [Troubleshooting](#troubleshooting)
- [Project documentation](#project-documentation)
- [Contributing and support](#contributing-and-support)
- [Credits and rights](#credits-and-rights)

## Why Cat Quest?

A task list records what needs to be done, but it does not always make small, repeated effort feel meaningful. Cat Quest connects real work to a visible progression loop:

**Plan a task → complete it or spend time focusing → earn progress → strengthen your cat → challenge bosses.**

The intended audience is students and desktop users who want task organization and a little game-like encouragement in the same application. Gameplay is an optional motivation layer: you do not need to win a battle or connect an AI service to maintain your task list. The project explores this design. It does not claim a measured improvement in productivity.

## Features

| Area | What you can do |
| --- | --- |
| **Dashboard** | See your cat, level, task overview, daily rewards, Focus shortcut and ranking preview. Choose which cards appear in Settings. |
| **Task management** | Create one-off Todo items and recurring Daily Tasks. Add descriptions, subtasks, dates, tags and manual difficulty. Search, filter, edit, complete and review history. |
| **Focus** | Choose Pomodoro, count-up or countdown timing. Track Focus statistics and use explicit End Early, Cancel and save-retry actions. |
| **Desktop Companion** | At Level 2, turn on Pet Widget for a floating cat on Windows and Apple Silicon Macs. Windows also offers the original Training Window in Settings. Both use the same Focus session. |
| **Cat and equipment** | Earn EXP and Fish Coins, level up, inspect stats, equip three slots, upgrade owned items and use Auto Select. |
| **Boss progression** | Challenge Cyclope, Orc and Demon. Collect mastery equipment and unlock the repeating Master Stage sequence. |
| **AI Chat — optional** | Ask questions about tasks and review proposed new tasks or edits before saving them. Difficulty remains your choice. |
| **Leaderboard — optional** | Browse Boss Stage, Tasks Completed, Focus Minutes and Power rankings after account setup and sign-in. Publishing your own statistics requires a separate opt-in. |
| **Settings and onboarding** | Adjust sound/music, Focus notifications, Dashboard visibility and tags. Use the introduction and in-app tutorial/help. |

### Task behavior

**Today** brings together today's work and overdue scheduled Todo items. **Daily Tasks** tracks recurring tasks, **Todo** groups unfinished one-off and daily tasks by date, **Tags** groups active tasks, and **History** preserves completion records.

Daily occurrences reset at local midnight. Unfinished occurrences become Missed without rewards. An overdue Todo remains active until completed or deleted. Schedules use dates rather than time-of-day appointments. Undoing and completing the same occurrence again does not grant a second reward.

Tasks also offers **List / Calendar**. The month view shows scheduled Todo items, **No Date** items and Daily entries. Future Daily entries are read-only previews; past days show only saved records. Click a date to create or manage tasks in its drawer. List and Calendar keep separate filters. Settings selects the default List tab; the current view and browsed month are remembered within the running session. See [Task system](TASK_SYSTEM.md#calendar-view).

### Focus behavior

| Mode | Timing | After successful settlement |
| --- | --- | --- |
| Pomodoro | Focus and Rest are each configurable from 1–60 minutes. Defaults are 25/5 | Starts Rest |
| Count-up | Runs until you end it | Finishes without automatic Rest |
| Countdown | Configurable from 1–180 minutes | Finishes without automatic Rest |

Switching pages or working in another application does not stop the main timer. The current Pomodoro UI offers a confirmed **Cancel**, not an early-settlement button. Stopwatch and Countdown offer **End Focus** with confirmation before settling earned time. Underlying and historical End Early settlement remains supported and is distinct from cancellation. Cancel grants no rewards and does not start Rest. Invalid/interrupted sessions and Rest grant no EXP, Fish Coins or tickets.

If saving a completed session fails, settlement waits for **Retry Save**. Reward animations and the Companion never grant rewards independently of the main application's saved result.

## Screenshots

These are actual Unity-rendered screens using synthetic demonstration data, not design mockups or personal task records. Capture details and any historical images are identified in the [image notes](docs/images/README.md).

### Task management

![Task management with demonstration tasks and colored tags](docs/images/tasks.png)

### Calendar

![Tasks month calendar with scheduled Todo items, Daily previews and No Date access](docs/images/calendar.png)

Switch between List and Calendar to review dates, open a day, or add a task. Future Daily entries are previews; they cannot be completed early.

### Focus

![Focus page with timer controls and the cat training scene](docs/images/focus.png)

### Boss battles

![Boss page with the arena preview and progression controls](docs/images/boss.png)

### Settings

![Settings with sound, music and Dashboard preferences](docs/images/settings.png)

### Equipment

![Cat equipment page with equipped items and character stats](docs/images/equipment.png)

### Optional AI Chat

![Chat page before connecting an AI account](docs/images/chat.png)

## Your first session

1. Run the project and follow the introduction to name your cat.
2. Open **Tasks**, add something you actually intend to do, and choose its difficulty. Add a date, tags or subtasks if useful.
3. Complete the task when finished. Your cat earns locally calculated rewards, subject to daily limits.
4. Return to **Dashboard** to claim available daily goal rewards.
5. At **Cat Lv.2**, use Focus to work through a session. Start with the default 25-minute Pomodoro or choose another mode.
6. At **Cat Lv.5**, Boss and Leaderboard become available. Boss entry still requires a ticket. Online ranking reads require account configuration and sign-in.
7. Claim a qualifying daily reward to unlock equipment, then earn boss mastery items and spend Fish Coins on upgrades.

You can keep using tasks throughout this progression. Google sign-in and ChatGPT sign-in are separate optional connections.

## Progression and rewards

**EXP** raises Cat Level, **Fish Coins** pay for equipment upgrades, and **Boss Tickets** pay for battle entry. The UI presents current rewards and remaining allowances. The following describes the current implementation, not a permanent balance promise.

| Source | Current base rules |
| --- | --- |
| Task completion | Easy / Medium / Hard: **15 / 25 / 40 EXP** and **6 / 10 / 16 Fish Coins** at Lv.1. Daily base allowances: **150 EXP / 60 Fish Coins**. |
| Valid Focus | Base **0.5 EXP per complete minute**, **1 Fish Coin per complete 5 minutes**, and **1 ticket per complete 25 minutes**. Intervals are calculated within each session. |
| Focus limits | EXP/Fish eligibility is limited to the first **240 minutes per session** and **480 minutes per day**. Focus tickets have a separate **10-per-day** limit. |
| Daily Mission Rewards | Claim **1 Boss Ticket** after **1 task**, then **3 more** after **3 distinct task occurrences**, alongside the existing EXP and Fish bonuses. The **25-minute Focus mission** has its own reward. |

Task reward amounts and task currency caps scale by `1 + 0.1 × (Cat Level − 1)`, using the level before settlement. Focus currency uses the level at session start. Scaled amounts are rounded down. Task completion still counts after its currency cap is reached. Eligible End Early time contributes to the Focus goal.

### Equipment and battles

There are three equipment slots: **Weapon (ATK)**, **Armour (DEF)** and **Head Accessory (ASPD)**. Each of the three normal bosses has its own three-piece set. Equipment can be upgraded with Fish Coins, but its level cannot exceed Cat Level. Set bonuses and equipped stats feed into battle calculations.

Confirmed battle entry consumes one ticket. A valid defeat consumes that entry. A valid victory progresses. The result is calculated deterministically from the saved stats/configuration. Technical interruption uses the existing recovery path instead of inventing a victory.

- **Boss 2:** defeat Boss 1 and reach Lv.10.
- **Boss 3:** defeat Boss 2 and reach Lv.20.
- **Master Stage:** unlock with the first valid Boss 3 victory. Only victories advance the stage.
- **Normal mastery:** each boss tracks its own 5/10/15-win equipment milestones. Master Stage does not grant normal-boss mastery equipment.

See [Boss battle details](BOSS_BATTLE.md) and [equipment details](EQUIPMENT.md). The current claim code and UI determine which component is available at a milestone.

## Run the Unity project

### Offline demo

In the Windows Unity Editor, select **Tools → Cat Quest → Test Account → Start Fresh Demo Run**, then press **Play**. Complete **Review the presentation slides** to go from Cat Lv.24 to Lv.25 and unlock the third-task reward.

- **Inbox and rankings** — Claim Fish Coins and Boss Tickets from the envelope. All four ranking categories include sample players, player details, and a **Your Rank** row based on this run's saved progress.
- **App updates** — Open the update announcement in the Inbox, select **Simulate download → Apply demo update**, then claim the version gift. The simulated update writes only to this demo save.
- **Equipment and battles** — Upgrade the equipped Demon Weapon, try Legendary gear, open shop chests, claim the Cyclope mastery reward, and enter all three normal Bosses and Master Stage.
- **Tasks, Focus and Chat** — Browse recurring tasks, subtasks, tags, the calendar, and history. Focus statistics contain seven days of sample sessions, with the current day's 25-minute goal ready to claim. Ask Chat for a task in English or Chinese, then edit and confirm the offline draft.

**Use Demo Account** resumes the most recent run. **Start Fresh Demo Run** creates a separate save and retains earlier runs. **Use Original Account** returns to the regular save. Use **Reset Beginner Account** for the opening story and tutorial. Pet Widget can open the companion window using the project's `Builds/Windows/CatQuest.exe`. Live Google sign-in and rankings use the regular account flow.

### Requirements

| Requirement | Project configuration |
| --- | --- |
| Operating system | Windows for the full application, native Companion and credential storage |
| Unity Editor | **6000.3.10f1**, as recorded in [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt) |
| Unity Hub modules | Windows Build Support for the backend selected in your build profile |
| Source tools | Git. A C# editor is useful for development |
| Network | Needed for initial dependency import and optional online features, not ordinary local task use |

The project uses Unity UI/TextMesh Pro, URP and Unity 2D packages. Exact declared package versions are in [Packages/manifest.json](Packages/manifest.json), with resolved dependencies in [Packages/packages-lock.json](Packages/packages-lock.json). Do not upgrade the Editor or packages just to open the project.

Third-party art, UI, fonts and runtime components retain their own terms. Repository visibility does not grant a license to reuse those assets. See [third-party notices](THIRD_PARTY_NOTICES.md).

### Open and play

```powershell
git clone https://github.com/KJiShou/Cat-Quest.git
```

1. In **Unity Hub**, add the cloned folder containing `Assets`, `Packages` and `ProjectSettings`.
2. Open it with **Unity 6000.3.10f1**. Allow package resolution, asset import and script compilation to finish.
3. Open [`Assets/Scenes/CatQuestBootstrap.unity`](Assets/Scenes/CatQuestBootstrap.unity) and enter Play Mode for the startup route.
4. For direct UI development, [`Assets/Scenes/CharacterHome.unity`](Assets/Scenes/CharacterHome.unity) contains the main application. It bypasses the normal startup route. Use Bootstrap when reviewing onboarding.
5. Resolve Console errors before testing. A missing account configuration disables online sign-in, not local tasks.

Normal Editor Play Mode uses the application's normal local save unless an existing verifier redirects it. Use an isolated verification flow for experiments. Do not delete your player data to recreate a new-user screenshot.

## Build for Windows

1. Open the project and wait for compilation/import to complete.
2. Open **File → Build Profiles** and select the Windows platform/profile, installing required build support through Unity Hub if necessary.
3. Preserve the enabled scene order in [EditorBuildSettings.asset](ProjectSettings/EditorBuildSettings.asset): **CatQuestBootstrap → IntroStory → CharacterHome**. Bootstrap must start the built app.
4. Build to an ignored output folder such as `Builds/Windows/CatQuest.exe`. Keep the executable together with its generated data folder and runtime files.
5. Launch the executable and review the startup flow. Use a Development Build when collecting diagnostics.

In **Settings → Pet Widget Mode**, select **Desktop Pet** or **Training Window**. The floating cat uses `Assets/Plugins/CatQuestWindowsPet.dll` inside the main process. Closing the main window sends it to the tray while this pet is visible. Only the training window starts another Windows player. Its Editor preview requires `Builds/Windows/CatQuest.exe`. Verify both modes in a Windows build using the [companion guide](FOCUS_COMPANION.md).

## Optional online features

### AI Chat

Open Chat or **Settings → AI** to connect through the system browser. The implementation uses ChatGPT browser authorization and the connected account's available models/usage. Availability depends on successful authorization and account/service access. This repository does not supply a working account or guarantee access.

Chat may request relevant task information and propose new tasks or edits. You review and confirm every proposal locally. It cannot complete or delete tasks, set rewards or silently change difficulty. Disconnecting or losing network access leaves manual task management available.

See [AI implementation and verification](AI_IMPLEMENTATION.md) for the actual connection/storage behavior and isolated test procedures. Do not paste account credentials into source files or issue reports.

### Google account and leaderboard

The online leaderboard requires your own Google/Firebase configuration. It uses browser Google sign-in, Firebase Authentication REST and Firestore REST. No Firebase Unity SDK is required by this implementation.

Follow [Firebase setup](Firebase/SETUP.md). The local `Assets/Resources/AccountConnectionConfig.asset` is ignored by Git. An [example configuration](Firebase/AccountConnectionConfig.asset.example) is supplied. Configuration and cloud deployment are explicit setup steps, not something opening Unity performs.

Sign-in alone does not publish your progress. Sharing requires opt-in. Rankings use published aggregates and are not cloud saves, multiplayer combat or a cheat-resistant competitive backend.

## Architecture

The main Unity process owns task state, timing, settlement and persistence. UI components display committed state and forward input to the existing services.

```mermaid
flowchart TD
    UI[Dashboard / Tasks / Focus / Boss / Equipment] --> Services[SqlitePlayerService + FocusController]
    Services --> Store[IPlayerRepository / SQLite]
    Store --> Save[SQLite WAL + consistent backups]
    Companion[Windows Training Window] -->|validated control requests| Host[CompanionHost]
    Pet[Windows and macOS Desktop Pet] -->|actions| Host
    Host --> Services
    Services -->|presentation snapshots| Host
    Host --> Companion
    Chat[Optional AI Chat] -->|user-confirmed task drafts| Services
    Account[Optional account publication] -->|approved aggregates only| Firebase[Firebase leaderboard]
    Services --> Account
```

| Path | Responsibility |
| --- | --- |
| [Shared](Assets/Scripts/Shared) | Platform capabilities, player data, shared UI and game rules |
| [Shared/Cloud](Assets/Scripts/Shared/Cloud) | Cloud saves, conflict resolution and transfer between devices |
| [Desktop](Assets/Scripts/Desktop) | Desktop Google login, Pet Widget host and toggle |
| [Desktop/Windows](Assets/Scripts/Desktop/Windows) | Companion window, reminders, updater, file picker and protected AI storage |
| [Desktop/Companion](Assets/Scripts/Desktop/Companion) | Shared Pet Widget host, native bridge and header toggle |
| [Mobile](Assets/Scripts/Mobile) | Android and iOS sign-in and callbacks for the shared account controller |
| [`Assets/Scripts/Shared/Tasks`](Assets/Scripts/Shared/Tasks) | SQLite commands/repository, legacy migration, rewards and Focus statistics |
| [`Assets/Scripts/Shared/Battle`](Assets/Scripts/Shared/Battle) | Deterministic battle rules and battle presentation helpers |
| [`Assets/Scripts/Shared/Equipment`](Assets/Scripts/Shared/Equipment) | Equipment definitions, stats and character aura presentation |
| [`Assets/Scripts/Shared/UI`](Assets/Scripts/Shared/UI) | Page presenters, navigation, shared feedback and tutorial |
| [`Assets/Scripts/Shared/AI`](Assets/Scripts/Shared/AI) | Chat, proposal review and connection state |
| [`Assets/Scripts/Shared/Account`](Assets/Scripts/Shared/Account) / [`Leaderboard`](Assets/Scripts/Shared/Leaderboard) | Optional account publication and ranking reads |
| [`Assets/Scripts/Shared/Settings`](Assets/Scripts/Shared/Settings) | Settings, sound and the Focus notification coordinator |
| [`Assets/Prefabs`](Assets/Prefabs) / [`Assets/Scenes`](Assets/Scenes) | Editable authored UI and application scenes |
| [`Assets/Editor`](Assets/Editor) | Project verification and scoped Editor tools |
| [`Firebase`](Firebase) / [`Tools`](Tools) | Cloud setup/rules and supporting verification/audio tools |

The [Editor tools](Assets/Editor) use the same Shared, Desktop and Mobile folders. Keep native plug-ins in [Assets/Plugins](Assets/Plugins) with their Unity import settings. The folders group responsibilities within the existing assemblies. Use the existing platform guards and `AppPlatform` checks for availability. When moving a Unity asset, move its `.meta` file with it.

`GameDataManager` owns the shared `SqlitePlayerService` and `IPlayerRepository`. `PlayerData` and the legacy JSON service remain for migration, compatibility and complete transfer models, not routine full-save writes. Mutations validate and persist before publishing successful state changes. UI animations, AI responses and Companion messages are not authoritative reward sources.

## Data and privacy

The normal save is **`Application.persistentDataPath/catquest-data.sqlite3`**. With the current company/product settings, its Windows location is:

```text
%USERPROFILE%\AppData\LocalLow\DefaultCompany\Cat Quest\catquest-data.sqlite3
```

Windows uses SQLite WAL transactions with FULL synchronization and a background serial executor. Startup imports supported old JSON once, validates the result and preserves the source. A missing or damaged database after migration does not silently reload stale JSON. Recovery uses explicit backup selection.

Use Settings to export a consistent `.catquestbackup` for another device running this version or newer. Do not copy only the main database while the app is running: pending committed data can be in its WAL. Imports preserve the target device’s account association and create a recovery backup first. Local progress is not an encrypted vault. See [storage and backup details](SQLITE_STORAGE.md).

| Data | Handling |
| --- | --- |
| Tasks, schedules, subtasks, history, rewards and equipment | Saved locally. Not included in leaderboard uploads |
| AI conversation | Stored separately in `ai/chat.dpapi`, protected with Windows current-user DPAPI. Sent messages and requested task facts are sent to the connected AI service |
| AI connection | Protected local connection records. Separate from the player database |
| Google/Firebase credentials | Windows Credential Manager for refresh credentials. Access tokens remain in memory |
| Opt-in leaderboard record | Only `playerId`, `playerName`, `bossStage`, `totalTasksCompleted`, `totalFocusMinutes`, `power`, `catLevel` and server `updatedAt` |

Turning sharing off stops new uploads and requests removal. Offline removal can remain pending until connectivity and the linked account are available. Signing out does not erase local progress. Publishing aggregates does not back up your tasks or support restoring a save on another computer.

## Verification

The 2026-11-16 SQLite verification includes 636 storage/migration checks, business/UI regressions and 34,800 measured commands across 29 operations. At 1,000 active tasks and 100,000 history records, measured per-operation P95 was 33–37 ms for SQLite versus 866–1,226 ms for legacy JSON on the test machine. These are Development-build command measurements, not a hardware-independent latency guarantee. The actual old 1.2.1 executable update route remains unverified without an isolated Windows environment; the Web Development package also exceeds the upload-file size limit. [Full results](SQLITE_VERIFICATION_REPORT.md).


The repository has custom Unity Editor verifiers and Windows smoke scripts. These are available checks, **not a claim that every flow passes on every revision**. Historical reports/screenshots are not current test results.

Read [AGENTS.md](AGENTS.md) before changing code/assets. Run one flow at a time in the already-open Editor, use isolated saves, and keep results in ignored `Temp/` or `Library/` directories.

| Check | Entry point / evidence |
| --- | --- |
| Task rules | **Tools → Cat Quest → Verify Task System**. `Temp/task-system.verification` |
| Rewards and Focus | **Tools → Cat Quest → Verify Rewards and Focus**. `Temp/reward-system.verification` |
| Equipment/battle/domain aggregate | Create `Temp/verify-equipment.request`. Result: `Temp/verify-equipment.result`. This includes the battle → Focus → reward → task chain. Do not run every child redundantly. |
| Settings and rendered UI | Create `Temp/verify-settings-play.request`. Current run path: `Library/SettingsVerification/latest-run.txt` |
| Account rules with isolated mocks | **Tools → Cat Quest → Verify Settings Account**. `Temp/verify-settings-account.result` |
| Native Windows behavior | Use the applicable scripts under `Tools` and instructions in [Settings](SETTINGS.md), [Focus/Companion](FOCUS_COMPANION.md) and [Leaderboard](LEADERBOARD.md) |

For a request-driven check, wait until the Editor is stopped and compilation has finished, then create only the requested flag from the project root:

```powershell
New-Item -ItemType Directory -Path Temp -Force | Out-Null
New-Item -ItemType File -Path Temp/verify-equipment.request -Force | Out-Null
```

The open Editor consumes the request. Check the result's modification time and contents after that run. An absent or old file is not a pass. Use the relevant visual review as well as automated checks for UI changes. A successful `dotnet build` alone does not establish Unity compatibility.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Focus, Boss or Leaderboard is locked | Current Cat Level: Focus unlocks at Lv.2. Boss/Leaderboard at Lv.5. Later bosses have additional victory/level gates. |
| Pet Widget will not open from the Editor | Unlock Focus at Level 2. Check the [Windows plug-in](FOCUS_COMPANION.md) or [Mac plug-in](docs/mac-release.zh-CN.md). The Training Window also needs `Builds/Windows/CatQuest.exe`. |
| Google sign-in is unavailable | Follow the Firebase setup guide and provide the local account configuration asset. |
| Leaderboard is empty/unavailable | Check sign-in, connectivity, deployed Firestore rules/indexes and whether any players have opted in. |
| AI cannot connect or respond | Check the AI settings connection and account usage/access. Continue using manual tasks while troubleshooting. |
| A completed task awards no more currency | Daily allowances may be exhausted or that occurrence may already have been rewarded. Completion is still recorded. |
| Focus settlement shows Retry Save | Resolve the local write/storage problem and retry through the UI. Do not manually award rewards. |
| README images do not appear on GitHub | Include `docs/images` in the same pushed change as this README. The image links are relative. |

## Project documentation

| Guide | Topic |
| --- | --- |
| [Task system](TASK_SYSTEM.md) | Task UI, recurrence, persistence and reward behavior |
| [Focus and Companion](FOCUS_COMPANION.md) | Timer ownership, separate process and Windows checks |
| [Focus animation](FOCUS_ANIMATION.md) | Presentation during Focus |
| [Boss battles](BOSS_BATTLE.md) / [Equipment](EQUIPMENT.md) | Combat, progression and loadouts |
| [AI](AI_IMPLEMENTATION.md) | Chat and confirmed task proposals |
| [Browser edition / itch.io](docs/web-release.md) | Web build, platform differences, browser saves and upload steps |
| [Desktop releases (Chinese)](docs/desktop-release.zh-CN.md) | Build Windows and macOS from one commit, verify the shared draft and publish |
| [Mac local test build (Chinese)](docs/mac-release.zh-CN.md) | Apple Silicon / Mono build, native desktop pet, packaging and Mac smoke checks |
| [Leaderboard](LEADERBOARD.md) / [Firebase setup](Firebase/SETUP.md) | Optional online ranking and deployment |
| [Settings](SETTINGS.md) / [Sound](SOUND.md) | Preferences, tags, notifications and audio |
| [Tutorial](TUTORIAL_SYSTEM.md) / [Cursor](CURSOR_SYSTEM.md) | Onboarding, feature gates and cursor configuration |
| [Contributor instructions](AGENTS.md) | Authored UI and player-data migration |
| [Complete documentation index](docs/INDEX.md) | English/Chinese pairs, historical records and maintenance conventions |

Historical verification records retain their original dates and do not establish a current pass. Current implementation and approved project rules define behavior, including earned End Early rewards and Chat replacing earlier automatic difficulty advice.

## Contributing and support

Maintained by [KJiShou](https://github.com/KJiShou). For reproducible bugs or focused feature suggestions, use [GitHub Issues](https://github.com/KJiShou/Cat-Quest/issues). Include the revision, Unity/Windows version, reproduction steps and sanitized screenshots when relevant.

Read [CONTRIBUTING.md](CONTRIBUTING.md) before proposing changes and follow the [Code of Conduct](CODE_OF_CONDUCT.md). For vulnerabilities or credential exposure, follow [SECURITY.md](SECURITY.md) instead of posting sensitive details publicly. Support is best-effort for a student project. There is no guaranteed response time.

## Credits and rights

Cat Quest uses Layer Lab's **GUI Pro–SimpleCasual** UI and **2D Characters–PetPack2**, alongside other third-party artwork, fonts, audio and runtime components. The project preserves its authored Fredoka typography and the vendor resources' individual notices. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for source locations and bundled terms.

**Project-owned work: all rights reserved.** Public visibility is for project presentation and does not grant permission to reuse, redistribute or commercialize the work. Third-party materials remain under their respective owners' terms. See [LICENSE](LICENSE) and the [licensing explanation](docs/LICENSING.md).
