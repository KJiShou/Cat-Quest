# Master Loke tutorial and feature access

[English](TUTORIAL_SYSTEM.md) | [简体中文](TUTORIAL_SYSTEM.zh-CN.md)

## Product behavior

Tasks are available from Lv.1. Focus opens at Lv.2. Boss and Leaderboard open at Lv.5. These rules apply to existing and new saves independently of tutorial completion. Dashboard, Tasks, Settings, Chat and the existing equipment-unlock rule are unchanged. Later bosses retain their previous-victory and Lv.10/Lv.20 requirements. Master still requires a Boss 3 victory.

The sidebar retains each entry with a SimpleCasual lock and hover/keyboard explanation. Dashboard Focus and leaderboard cards display locked content until eligible. Navigation, Focus creation, Boss entry and leaderboard readers enforce the same access rule. Existing live Focus and battle results can still settle, cancel or recover. restarting after an unverifiable interruption keeps the existing interruption semantics.

New players meet Master Loke and create a real task. Saving advances the guide. tutorial completion never marks work complete or grants rewards. The first real reward explains the actual receipt. Focus and Boss/leaderboard introductions become available with the level gates. Unlock notices wait for reward/level-up presentation and never navigate without the user's choice. Daily Reward and equipment-access explanations observe real eligibility and claims.

Teaching uses Back, Continue and Skip. Back returns to the preceding explanation within the current guide and is hidden on its first step. It changes explanation progress only: task drafts, saved tasks, rewards, equipment and active sessions remain intact. Continue is hidden while a required target click or task save is pending. Skip disables automatic teaching without bypassing locks. Settings > Tutorial provides topic explanations and Tasks start/resume. Locked-topic explanations do not open the underlying feature. Old saves do not automatically replay already-unlocked introductions.

## Ownership and authored UI

- `TaskService.Tutorial.cs` defines shared feature access and the versioned tutorial progress model. The application saves tutorial progress through `SqlitePlayerService`. Legacy saves can omit `PlayerData.tutorial`.
- `TutorialController`: observes committed state and coordinates the guide. it never grants rewards or confirms gameplay actions.
- `StoryDialogueView`: shared unscaled text reveal used by StoryController and the tutorial. Existing Story movement, camera, input and ending are preserved.
- `Assets/Prefabs/Tutorial/MasterTutorial.prefab`: editable guide, Master Loke preview, dialogue, help and highlighter. Canvas contains an instance with serialized page references. No runtime whole-page generation.
- `FeatureLockUI`: authored lock/tooltip/card presentation, including keyboard interaction restrictions on locked dashboard controls.
- `CharacterHomePreview`: optional fixed framing and animation settings for the mentor. existing callers retain their default settings.

`TutorialSpotlight` draws an authored dimming overlay around the current target and blocks other pointer input. Keyboard selection and navigation stay within the permitted target controls and visible Back/Continue/Skip buttons. The previous selection/navigation are restored on close, disable or focus loss. Explanatory steps (including the task completion checkbox) highlight without enabling the underlying action. Task creation and Focus setting/start steps permit only the relevant controls.

During text reveal, a full-screen transparent input shield owns pointer clicks. Clicking anywhere reveals the complete sentence without forwarding that click to a control below. The task input keeps its keyboard focus during the next sentence so that entering the guide does not cancel its draft. A SimpleCasual Tutorial_Focus_Icon_Up pointer marks actionable targets. Task tabs, + and History, Boss stage selection and Challenge, and Focus Start require the player's actual target click. Pure explanations keep Continue. The task completion checkbox is never forced.

While the Tasks guide owns input, moving focus or revisiting a tab does not save the quick-add draft; Enter still saves explicitly. Back therefore preserves unfinished text. Closing the guide releases this ownership and restores ordinary blur/tab/page-leave saving.

Leaderboard teaching uses three Continue-driven explanations on the existing Account view. They cover the display name, Google sign-in and the five rankings, including Equipment Chest draws from the Cat Home Shop, optional uploads and removal, and which data is shared. The controls are read-only during the guide. The tutorial closes only the Account view it opened and saves `leaderboardStep` through the existing atomic path.

Tasks uses 29 page explanations. After the add button, real save and completion checkbox, the guide covers quick-add options and the right-click menu. It then covers Today, Daily, Todo, Tags, Search and filters, Calendar, and History with eligible Undo. Continue cannot bypass required target clicks or a successful real save. The receipt waits for Continue and the completion checkbox is explanation-only. Quick-add options and Calendar use new IDs 28 and 27 respectively. Existing step IDs and real task receipts retain their meaning.

This order is a usability design change, not a measured user-study result. Time to first save, skip rate and comprehension have not yet been measured with new users.

Boss has seven explanations covering the selected enemy, Ticket sources and Fish Coin exchange, cat health and stats, the stage selector, later-boss requirements, mastery, Master Stage and Challenge confirmation. The player clicks the stage selector and Challenge. The existing confirmation controls entry and spending. Resuming restores the same `bossStep`.

The Boss mastery and Cat Home Backpack explanations state the fixed rewards for each normal Boss: Weapon at 5 wins, Body Armour at 10, and Head Accessory at 15. Their matching offline mentor clips use the same wording. These explanations do not offer a choice of reward or change claim requirements.

Focus has nine steps covering Pomodoro, timer modes, Focus and Rest durations, optional tags, End Focus and the per-session 25-minute Ticket rule, Focus Statistics, the Windows Pet Widget and Start. Statistics and Pet Widget use new IDs 7 and 8 and appear before the existing Start step (ID 6). Short saved sessions count toward the daily goal. Tickets count whole 25-minute blocks within each individual session. Only a click on Start Focus can start a session. Settings > Tutorial can restart the guide.

Rewards explains the Dashboard's task and Focus claims, then the header Inbox. It continues into seven spoken Cat Home explanations covering the Backpack and mastery rewards, slots, filters, equip/unequip, bulk upgrades, Auto Select, set bonuses and Shop. Back reviews the previous explanation within each guide. The navigation explanation waits for Continue before opening Cat Home. Equipment actions remain blocked during explanations. Reopening Rewards restarts the equipment guide. Existing read receipts remain respected.

The tutorial highlight retains all three SimpleCasual rounded layers, using project-owned copies with nine-slice borders and Sliced Images so corners are not stretched. The dimming overlay and input restrictions are unchanged.

The dialogue copy comes from IntroStory's DialoguePanel, retaining the original font/artwork. Reference components are SimpleCasual Light/Lobby_Tutorial_Message, Light/Popup_Tutorial, Tutorial_Focus_RoundSquare and PictoIcon_Lock_1. Buttons reuse the existing Settings button style and JuicyButton. Master Loke uses Sensei Sprites with sensei-talk while revealing text and sensei-idle afterward.

## Compatibility and backup

No balances, history, equipment or progression values are reset. Before the first tutorial-state write to a valid old save, PlayerDataStore preserves `catquest-data.json.before-tutorial.bak` once, alongside its existing rolling atomic `.bak`. Failed writes leave committed gameplay and tutorial state intact. Null legacy tutorial fields are explicitly preserved through JsonUtility copies.

Tests use isolated saves under Library. Never run tutorial demonstrations by resetting the user's live save.

## Verification

- `Temp/verify-tutorial.request`: bounded tutorial rules + Play Mode flow. results and screenshots in timestamped `Library/TutorialVerification/` directories. Restores prior save environment, start scene, pause and Game View settings.
- Use the request value `settings` for the isolated ten-step Settings guide at 1920×1080 and 1280×720, including blocked controls, layout and unchanged preferences.
- `Temp/tutorial-rules.result`: narrow level-gate, save-failure, task receipt, duplicate settlement, legacy continuation/recovery, boss prerequisites, migration/backup/reload checks plus existing TaskSystemVerification.
- Existing aggregate: `Temp/verify-battle-rules.request`, which includes FocusImplementationVerification and RewardSystemVerification. Focus fixtures now enter at Lv.2 and assert the unchanged level-scaled rewards explicitly.

Screenshots alone do not establish animation or interaction quality. Review the current run's images/capture, logs and result files. historical PASS files are not current evidence.

Settings keeps the actual panel visible and spotlights ten sections. They cover notifications and pet preload, sound and mute, background music and focus loss, Dashboard ranking selection including Chests Opened, the default Tasks tab, Dashboard visibility and Reduce motion, tags, Account, ChatGPT task review, and JSON backup import/export. Finish or Skip returns to usable Settings. Focus loss closes the guide-owned modal and resumes the same step on return.

The Tasks guide now explains the right-click menu after task creation and the completion checkbox, before the tab tour. Eighteen spoken steps cover Edit, each difficulty, Save, tags, scheduling shortcuts/calendar/clear date, Complete, Delete and Cancel/dismissal. It uses a tutorial-owned instance of the existing TaskContextMenu prefab with no persistence/action callbacks; the spotlight blocks menu input. Back/Continue/Skip and focus loss release the preview, and explanation progress retains the existing step IDs. New IDs 9–26 do not reset completed guides. Missing task rows use an unsaved example preview.
