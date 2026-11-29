# Leaderboard

[English](LEADERBOARD.md) | [简体中文](LEADERBOARD.zh-CN.md)

The existing sidebar opens an editable `Assets/Prefabs/Leaderboard/LeaderboardContent.prefab` nested in the original Canvas page. Its tabs, row frames and medals come from SimpleCasual's Light `Ranking.prefab`. Typography remains Fredoka and buttons reuse `JuicyButton`. No vendor asset or unrelated page is regenerated.

The page keeps its title without a subtitle or published-player count caption. Category and Account/Refresh buttons have bounded heights. The fixed Your Rank frame reserves separate space for its heading and player row. Loading, empty, error and participation messages remain in their existing content areas. Refresh uses a mint accent and Account a pale gold accent. Account opened from Leaderboard closes back to Leaderboard through Back, Escape, backdrop or close, restoring focus to its Account button. Opening Account from Settings still returns to Settings.

The Dashboard's lower-right card previews the first three published entries, using compact copies of the existing ranking rows. In **Settings → Dashboard leaderboard**, choose exactly one of **Boss Stage**, **Tasks Completed**, **Focus Minutes**, **Power** or **Chests Opened**. The choice commits immediately through the existing local settings service and survives reopening/restarting. Existing saves default to Focus Minutes. The card's heading, scores and icons update to the selected category, and **View All** opens that same category. An unsuccessful save restores the previously committed selection. The preview uses the same account checks, ordering and reader. It refreshes on opening, a selected-category change or account context changes, and cancels its own read on closing. Late responses from an older category cannot overwrite the current selection. Loading, signed-out, empty and failed-read states replace the rows with an explicit message. Statistics are cumulative, not weekly. The card replaces the Dashboard's old allowance summary. Reward rules and the Focus page's allowance display are unchanged.

In **Settings → Show on Dashboard**, independent switches show or hide **Tasks**, **Daily rewards**, **Focus**, **Leaderboard** and **Character**. All five are visible by default, including for older saves. Each choice saves immediately and survives reopening/restarting. Failed saves restore the committed switch states. Hidden cards leave the layout, remaining cards share the available space, and empty rows collapse. If every card is hidden, a short message points back to Settings. Hiding a card only changes its Dashboard presentation: tasks, daily rewards, equipment, Focus timing/settlement and sidebar pages still work. Hiding the leaderboard cancels its preview read and retains its selected category for the next time it is shown.

## Ranking behaviour

- Boss Stage, Tasks Completed, Focus Minutes, Power and Chests Opened are independent descending rankings.
- Chests Opened counts successful Equipment Chest draws from the Cat Home Shop, including duplicates and existing receipts. A ten-draw counts as ten. Daily Reward and Boss mastery chests are excluded.
- Power ties use higher Cat Level, then ascending stable player ID. Other ties use ascending player ID.
- Boss progression 1–3 displays Boss 1–3. 4 onwards displays Master 1 onwards.
- The scrollable list shows the leading 50 published records. A fixed **Your Rank** row shows the signed-in participant's exact position, including outside the first 50. If present in the leading list, the player is also marked **(You)** there.
- The participant's rank, name, Cat Level and score use bold black text in both rows and the shared Dashboard preview. Reused rows restore their authored styling when displaying another player.
- Outside the first 50, the reader fetches the player's published record and counts records before its full ordering cursor. All reads use the first query's server `readTime`. It never substitutes unsent local statistics or invents rank zero.
- Opening the page, changing category, pressing Refresh, or a change in account/publication state refreshes the ranking. There is no continuous polling. Closing the page cancels its own requests without cancelling publication.
- Signed-in users can view rankings without participating. Signed-out, empty, unpublished, opted-out, wrong-account and failed-read states are explicit. Account opens the existing Settings account modal.

Tasks, Focus, rewards and progression remain local and authoritative. The nine aggregate fields include the lifetime chest count. Six equipped-item fields (ID and level for Weapon, Body and Head) are also read and published. Inventory, unequipped items and private productivity data are not uploaded. The display name is user-selected. Google names, emails and private productivity content are not ranking fields. This is not a cheat-resistant server-authoritative competition.

## Firebase deployment

The previous owner-only read rules cannot serve this page. Deploy the updated rules and five composite indexes together, using a Firebase administrator login (separate from the game's Google login). Run from the repository root:

```powershell
Set-Location Firebase
npx firebase-tools login
npx firebase-tools deploy --only firestore:rules,firestore:indexes --project 'YOUR_FIREBASE_PROJECT_ID'
```

Use the project ID from `AccountConnectionConfig`. Wait for all five indexes to show **Enabled** in Firestore. Rules permit signed-in reads of published leaderboard aggregates, deny anonymous reads, and retain owner-only writes with the strict field allowlist. No service-account key belongs in Unity.

Local compilation/emulator tests do not deploy this configuration. A real ranking read still needs deployed rules/indexes, a signed-in player and optionally a published record. See [Firebase setup](Firebase/SETUP.md).

## Verification

- `Temp/verify-leaderboard-data.request`: isolated ordering, response parsing, top/own/count contracts, failures, opt-out, cancellation and saved prefab bindings. Results and generated REST contracts under `Library/LeaderboardVerification/Data-*`.
- `Temp/verify-leaderboard-play.request`: existing Editor, isolated save, actual reference and page captures at 1920×1080, 1280×720, 1024×768 and 2560×1080, including expanded/collapsed sidebar layouts, medal centering, button/own-rank containment, categories, rank 138, empty/error/opt-out states, rapid switching, close/reopen and Account modal. Restores Game View, start scene and environment.
- `Firebase/verify-rules.mjs`: emulator ownership/privacy validation plus all five top-50 and exact-rank queries. Set `CATQUEST_QUERY_CONTRACTS` to an absolute generated `query-contracts.json` path to additionally execute the compiled C# REST request shapes. These optional REST shape checks use the emulator-only owner token. Signed-in/anonymous policy assertions use the official rules test contexts.
- Account regression: `Temp/verify-settings-account.request`.

Emulator and Play Mode fixtures are synthetic and never publish a real player record. Keyboard/human motion review and live Firebase reads must be reported separately from automated checks.

## Windows presentation checks

Ranking row backgrounds use a Pixels Per Unit Multiplier of 2. Medal numbers use glyph-geometry alignment with a medal-face offset. Regular positions remain centered. Row icons follow the category: Boss, task checklist, timer, the equipment panel's Power fist and the Shop's blue Equipment Chest. The white Power artwork is tinted to remain readable on white rows.

Use `Tools/Verify-LeaderboardWindows.ps1 -Executable '<development build>' -Run` for isolated, visible Windows UI verification at 1920x1080 and 1280x720. It uses explicit local preview fixtures, checks full logs and Development Console state, exercises screenshots/minimize/restore, and restores PlayerPrefs. It does not authenticate or publish fixtures. `Tools/Start-AccountVerification.ps1` is the reusable interactive launcher.

On Unity 6000.3.10f1, launching the player with PowerShell `-WindowStyle Hidden` and then forcing `ShowWindow` reproduced PresentFrame/WaitForLastPresentation warnings. Normal visible startup avoided them with notifications both on and off. Interactive verification launchers therefore use Normal startup. Do not disable the Development Console or filter errors to hide a presentation failure. The graphics API, Unity version, notification implementation and rendering settings remain unchanged.

## Player details

Click a player row (including Your Rank) to open the editable `Assets/Prefabs/Leaderboard/LeaderboardPlayer.prefab`. It shows the selected category rank, Cat Level, all five published metrics and three equipped slots with item name, slot type, rarity, level, stat bonus and legendary ability where applicable. It uses the same published snapshot as the row, never another player’s local save or an invented rank in other categories. Older publications show **Not shared yet**; explicitly empty slots show **No equipment**. Close, Escape and the backdrop dismiss it and restore focus. Refresh/account changes and page closure discard the open view. The Dashboard preview remains a compact summary with View All.

The source design is SimpleCasual Light `Equipment_Popup_Detail.prefab` (preview `040_Equipment_Popup_Detail.png`), adapted with the existing `EquipmentItemDetail` card, close control and item artwork. Fredoka and shared JuicyButton feedback are retained. This is a read-only popup: it cannot equip, upgrade or grant rewards.

Deploy the updated `Firebase/firestore.rules` before releasing this client. Legacy eight-field records remain readable/writable; new publications include all six equipment fields atomically. Rules validate item/slot IDs and levels (empty slots require level zero, equipped levels cannot exceed Cat Level). Participating players must sync from the updated client before other players can see their equipment. Older publications appear in Chests Opened after their next sync from the updated client. In player details, a missing chest count is shown as a dash. Local rules tests do not deploy production rules.

The profile uses a wide Cat Home forest view above the three equipment tiles and five metric icon/value cards. Hover or keyboard-focus a tile for its label or full details; Tab/arrows stay within the profile. CharacterHomePreview renders the project-owned LeaderboardForest scenery and LeaderboardCat variant in an isolated stage, using the selected player's published equipment. The scenery is derived from CharacterHome's authored environment and camera, without its UI or gameplay objects. Original Cat Home assets are unchanged. The shared ninja-cat appearance is used; no per-player skin field exists.

Legendary chest equipment now adds one concentric gold ring per equipped Legendary piece (up to three, small to large). If any Legendary chest piece is worn, its rings take visual priority; otherwise existing mastery-set aura selection is retained. Rare/Ultra Rare chest gear does not add rings. This is presentation only and grants no mastery/stat bonuses. Legacy/empty loadouts never borrow local gear or aura. No new cloud fields are required. Reference: SimpleCasual Light Character_Detail_1 (034_Character_Detail preview), existing Cat Home forest/CharacterHomePreview and EquipmentItemDetail card; Fredoka retained.

Equipped-item hover now reuses the actual Cat Home EquipmentItemDetail prefab (SimpleCasual Light Equipment_Popup_Detail): item art, rarity ribbon, level badge, stat icon/value, ability and mastery-set progress. It follows the cursor and clamps to the viewport. Keyboard selection also opens it. Published loadout data remains authoritative; all equip/upgrade/close actions are hidden and the hover has no raycast blocking. Empty/legacy slots retain their compact explanation.
