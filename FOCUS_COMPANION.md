# Focus page and desktop companions

[English](FOCUS_COMPANION.md) | [简体中文](FOCUS_COMPANION.zh-CN.md)

## Desktop Pet on Windows and Apple Silicon Macs

Focus unlocks at Level 2. Use **Pet Widget** in the header to show or hide your companion. In Windows **Settings → Pet Widget Mode**, choose **Desktop Pet** for the floating island or **Training Window** for the original view. Switching keeps the current session and its remaining time. The first choice defaults to Desktop Pet unless this device has a previous `PetWidgetEnabled` record, including an off setting. Your explicit choice takes priority.

Drag the cat or island to move it. The cat turns at the edge and returns to an available display if a monitor is disconnected. It stays above normal windows and hides temporarily in full screen. Right-click (or Control-click on Mac) to start Focus, confirm an early end, finish Rest or retry a failed save. Choose **S**, **M** or **L** in that menu. **Hide pet** leaves the session running.

For **Timer**, select **Hover** (default) to see the clock over the cat or island, or **Always** to keep it visible. Near the top of the screen, the clock moves below the island. Each device remembers the switch, display, position, size and timer choice.

The cat follows your pointer, responds to head and body taps, grooms, sleeps and wakes up. After five quiet minutes, or 45 seconds during Rest, the cat sheathes its sword and rests its masked face on its paws. Tap it to wake it up. During Focus it practices sword strikes and spars with an acorn. A saved completion can trigger a celebration. Reduce Motion uses still poses and expression changes.

Open **Pet profile** to see the five bond ranks. The thresholds are 0, 20, 60, 150 and 300 points. New reactions include nuzzles, paw greetings, rolls and a victory salute. The first five effective taps per day each add 1 point. Rapid taps count together. A first qualifying task completion adds 3 points. Every 10 minutes of eligible Focus settled within the same day adds 2 points. Tasks and Focus still count with the pet hidden.

For profiles without a bond, the first calculation counts 3 points per non-revoked completion and 2 per 10 minutes of historical eligible Focus, up to 20 points. Existing progress is preserved. Bond travels with the player backup and, when enabled, the [cloud save](Firebase/CLOUD_SYNC.md).

### Windows tray and rendering

While Desktop Pet is open, **×** hides the main window in the system tray. Focus, the pet and sync keep running. Click the icon or launch Cat Quest again to restore the window. Right-click the icon to show or hide the cat or exit through the usual save and confirmation flow. The icon remains available with reminders off, even after hiding the pet from the tray. The normal close flow applies in Training Window mode or with the pet off.

[DesktopPetWidget](Assets/Scripts/Desktop/Companion/DesktopPetWidget.cs) connects the Win32 layered window and Mac AppKit panels to the same `CompanionHost` and `FocusController`. The Windows renderer runs on its own thread. Both native renderers use [the same pose calculations](Tools/MacPet/PetPose.inc), motion data and artwork. See the [Mac build guide](docs/mac-release.zh-CN.md).

The project ships the Windows x64 plug-in. To rebuild, close any Editor using it and run `python -B Tools/WindowsPet/build.py` with Python 3, CMake and Visual Studio C++ tools. Set `CQ_PET_HIT_TEST=1` to check transparent clicks on a private Windows desktop. For player tests, run Unity's `AppUpdateReleaseBuild.BuildWindowsVerificationBatch` with `CATQUEST_BUILD_DIR` set to a new absolute path that does not exist yet and `CATQUEST_UNITY_VERSION` matching the Editor. Run `Tools/Verify-DesktopPetWindows.ps1 -Executable Builds/WindowsPet/PetQA/CatQuest.exe` with the corresponding project-relative path. This test requires the isolated development product. To exercise the fallback, pass `-ExpectMissingPlugin` and point `-Executable` at a separate copy of that build made without `CatQuestWindowsPet.dll`.

## Focus and the Windows companion

Open `Assets/Scenes/CharacterHome.unity` and select Focus. Choose Pomodoro (default), Stopwatch or Countdown. Stopwatch counts up until End Focus, including beyond three hours. Countdown accepts 1–180 whole minutes (default 25) and finishes automatically. Only Pomodoro enters Rest. Choose Focus and Rest durations with whole-minute sliders (each 1–60 minutes, defaults 25/5), and one optional tag from the Tasks tag catalog. Start Focus is inside the lake training view. All modes offer End Focus with confirmation. Confirming saves earned focus time and rewards under the existing rules; Pomodoro then starts Rest only after persistence succeeds. Actual cancellation and technical interruption still grant no rewards. Tags are optional and do not affect rewards or complete tasks.

In the portrait mobile Focus flow, the app returns to Home once it saves the session. Stopping early skips Rest and keeps earned rewards. When Pomodoro finishes on its own, the configured Rest timer continues on Home. A failed save keeps the session on Focus for Retry Save.

The training scene fills the main Focus background with rounded clipping. The page heading and Return to Dashboard button are hidden. Use the shared sidebar to navigate. Focus and Rest each have a floating white duration card, shown according to mode. The sky shows the timer. The tags field opens a dropdown and filters tags by name as you type (case-insensitive). Choosing a tag replaces the previous selection and closes the list. No tags clears the selection for free focus. Clicking outside or pressing Escape closes the dropdown. Reward tiles reuse the blue Fish/EXP boxes from Task Details, plus a matching Boss Ticket tile, with numeric previews and settled session values. The allowance card shows daily usage and session/daily reward-limit messages.

Select **Training Window** and enable Pet Widget to open a 420×300 always-on-top companion. The rounded window uses a light title bar with the player name centered and Pin, Minimize and Close buttons. Close is copied from SimpleCasual Lobby_Popup_User_Info. Pin/Unpin and Minimize use Lucide icons (license in Assets/Generated/Icons/WindowControls). Pin toggles always-on-top and remains unchanged when resizing. The companion keeps a taskbar entry while open, minimized and restored. Minimize does not end the Focus session. The name is published by the main program. The companion does not read the player save. Both the Unity UI mask and native Windows window region have 16-pixel rounded corners, refreshed when resized. The game view fills all space below the bar. The timer overlays the sky and the current session action overlays the water. No quest, reward, preset details or hover tooltips are shown.

At every size, the session action stays hidden while the pointer is outside unless keyboard navigation is active in the focused companion. Entering the window fades the action in over roughly 0.32 seconds. Leaving fades it out over roughly 0.24 seconds. Start, End Focus (all modes), Finish Rest and Retry Save use the same fade behavior. Animation framing stays fixed during the transition. Use the title bar to move the window, or any of its four edges and four corners to resize with standard Windows sizing cursors (minimum 240×180). Edge drags use captured native mouse messages, including the final release position, so quick gestures do not depend on Unity frame timing. The opposite edge stays anchored at the minimum size. UI raycasts stay blocked through the resize input frame so a moving session button cannot receive the drag as a click. Escape restores the starting bounds; loss of capture, deactivation, hiding and shutdown release an active resize. Close hides the native window immediately and retains the process for the next opening. Focus remains running in the main app. App shutdown/update closes the companion; loss of host contact for 15 seconds also exits the orphaned process.

## Keyboard and repeated input

Tab enters keyboard navigation at Pin. Tab and Shift+Tab cycle through Pin, Minimize, Close and the available session action, skipping inactive or disabled controls. Arrow keys use Unity navigation. Enter activates the selected control. Keyboard navigation keeps the session action visible even with the pointer outside. Escape clears selection and returns to pointer-driven fading. The End Focus confirmation owns Tab, Enter and Escape while open.

With the widget focused, the pointer across the whole window drives the same layered scene motion as the Focus page. The scene recenters on focus loss, hide, minimize or native resize. Reduce Motion stops the parallax. The session timer and Acorn animation continue.

Leaving the native window explicitly clears pointer hover/press feedback while retaining keyboard selection. Losing application focus or minimizing clears keyboard selection and resets feedback. When the companion is already the Windows foreground window but has no native keyboard focus, it repairs that missing focus; it never activates itself over another application. This prevents Enter from being delivered as an unintended system-key/fullscreen command. Rapid session submissions remain guarded by the existing pending request and authoritative host; feedback does not submit additional commands or settle rewards.

## Authoring and build

The seven companion buttons (Start, End Focus, Finish Rest, Retry Save, Pin, Minimize and Close) reuse the project's `JuicyButton` / `JuicyButtonMesh` feedback for hover, press/release and keyboard selection/submit, keeping their hit areas and authored layout stationary. The companion keeps its taskbar entry from opening through minimize and restore. Rebuild `Builds/Windows/CatQuest.exe` after changing the companion prefab to update Editor-launched previews.

Focus and Rest sliders reuse the Quantity row from SimpleCasual Light/Material_Level_Up, including its blue fill, triangle markers and cyan plus/minus artwork. Drag or click the bar to choose whole minutes. Plus/minus changes one minute and disables at the selected mode's boundaries. The serialized mode selector presents three side-by-side icon cards adapted from SimpleCasual `Btn_MenuButton_Rectangle01_Light` in `Btn_MenuButton_Rectangle01-Group.prefab`. It keeps the existing exclusive Toggle group and native hover/press/keyboard transitions, with project typography and a blue underline for the selected mode. Circular-arrow, stopwatch and hourglass icons accompany Pomodoro (Focus + rest), Stopwatch (Count up) and Countdown (Count down). Stopwatch hides duration cards. Countdown hides Rest. Settings lock after Focus starts. Modify existing serialized controls directly. Do not regenerate the page.

The Window root retains a `CanvasRenderer` required by its existing `CompanionRoundedMask` / `Mask`. Feedback uses mesh animation when no child visual is assigned; it does not move the button RectTransform or own its click action. Native taskbar registration is set once during window configuration, rather than toggled during minimize/restore.

- Whole-page and companion builders are legacy creation tools. Do not run them to modify existing authored UI.

- Build Windows x64 with the enabled scenes, starting with CatQuestBootstrap, then IntroStory and CharacterHome. The companion is launched from the same executable with a separate startup argument. Distribute the entire Windows build folder together.

- The generated executable is `Builds/Windows/CatQuest.exe`. Editor Training Window previews use that build, with the Editor remaining the session authority.

[FocusController](Assets/Scripts/Shared/Tasks/FocusController.cs) owns timing and settlement. [CompanionHost](Assets/Scripts/Desktop/Companion/CompanionHost.cs) owns the companion connection. [Focus verification](Assets/Editor/Shared/FocusImplementationVerification.cs) exercises settlement boundaries and retries.

## Verification

`Tools > Cat Quest > Verify Rewards and Focus` covers existing rewards and Dashboard behavior. FocusImplementationVerification additionally checks boundary/custom slider-duration combinations, save failure/retry, early end, cancellation, duplicate settlement, quest snapshots, invalid presets and legacy data. The standalone smoke harness only runs with explicit --focus-smoke and --smoke-dir arguments and uses an isolated test save.

Windows integration artifacts, screenshots, checks and logs are in Library/FocusCompanionVerification. The test uses actual separate Windows processes and native controls to verify topmost behavior, hover, drag/resize, minimized timing and session synchronization.

`Temp/verify-focus-layout.request` runs the optional FocusLayoutVerification check against an isolated save. It checks background containment, hidden page header/navigation, slider bindings, searchable tag selection, session setting locks, Rest and reward display, and captures 1920x1080 and 1280x720 previews in `Library/FocusLayoutVerification`.

### Companion shutdown cleanup

Windows companions are launched with `-force-d3d11`. On the current Unity 6000.3.10f1 build, D3D12Core.dll crashes with 0xc0000005 during tool-window shutdown. D3D11 exits normally. This argument applies only to the child process, not the main application's graphics settings.

`SpriteSkinShutdown` registers the 2D Animation 13.0.4 fallback-buffer cleanup on `Application.quitting`. The package allocates a static ComputeBuffer after scene load even without SpriteSkin instances, but only releases it through deformation-system cleanup. Our sprite-sequence companion does not create that owner. The workaround calls the package's existing idempotent `ClearFallbackBuffer` method. `Assets/Scripts/Shared/UI/link.xml` preserves that internal method in stripped builds. Recheck and remove the workaround when upgrading to a package that cleans up the fallback buffer itself.

### Three-mode presentation and verification

Main page, Dashboard and Companion use MM:SS below an hour and H:MM:SS thereafter. Stopwatch rounds down. Countdowns round up. Companion snapshots add mode and elapsedSeconds while retaining remainingSeconds. Main and companion must be rebuilt together. The companion remains presentation/control only and freezes on heartbeat loss.

FocusImplementationVerification includes three modes, four-hour Stopwatch/three-hour rewards, mixed-mode daily limits, retries, duplicate settlement, interruption, legacy usage and zero-Rest reload. FocusLayoutVerification captures all three modes at 1920x1080 and 1280x720 using an isolated save and restores the prior environment, Play Mode start scene and Game View. Current evidence is saved in timestamped Library/FocusLayoutVerification subfolders.

`pwsh -NoProfile -File Tools/Verify-FocusModesWindows.ps1 -Executable Builds/FocusModes/CatQuest.exe` exercises an existing Windows development build with isolated data. It tests main/companion state, save failure/retry, duplicate/stale/wrong-owner requests, daily limits, heartbeat freeze, native sizing/minimizing and companion shutdown. It restores PlayerPrefs and closes only its own processes. Native pointer checks are explicitly reported as unverified when Windows rejects cursor movement. They are not counted as passes. Evidence is written under `Library/FocusModesVerification/native-*`.

### End Focus confirmation

The main page and Companion share Assets/Prefabs/Focus/FocusCancelConfirmation.prefab, adapted from the existing Boss Skip / SimpleCasual two-button popup. Keep focus is selected by default. Escape or backdrop dismisses without changing the session. Timing continues while the prompt is open. Confirm validates the captured session. Completion, session change, page closure or Companion disconnection dismisses stale prompts. Host accepts session-validated `end` commands in every mode, while rejecting wrong-owner, stale-session and duplicate requests. End Early saves earned time and rewards; actual cancellation remains an atomic no-reward settlement. Failures use Retry Save.

Temp/verify-pomodoro-cancel.request exercises main UI and stale-session/host guards using an isolated save at 1920x1080 and 1280x720. Tools/Verify-PomodoroCancelWindows.ps1 -Executable <development build> checks the actual main/Companion processes, main and Companion confirmation, normal/minimum window sizes, stale/wrong-owner commands, natural completion and clean close. Smoke-only UI requests are accepted solely with --companion-smoke.

Write `notice` to `Temp/verify-focus-layout.request` to check the visible Pomodoro End Focus action, persisted earned minutes, duplicate confirmation, Rest, and long tag popup separation from Insights at four sizes with both sidebar states.

For the tag picker alone, write `tags` to `Temp/verify-focus-layout.request` after Unity finishes compilation. This bounded flow checks search, single-tag replacement, keyboard selection/clear, page reopen, session locking and snapshots at both standard resolutions. It restores the test environment and does not replace the full mode/feedback verifier.

The full Focus layout verifier explicitly confirms that queued level-up modals block the background, then clicks Continue through the topmost EventSystem raycast before testing mode controls. It must not disable modal raycasts or bypass the modal by invoking a covered control. Full runs now exercise mode/tag/slider pointer routing and unscaled button hover, press, release, rapid-input and reset behavior at 1920x1080 and 1280x720. `interactions.txt`, `motion.csv` and `pointer-motion-*.png` record this coverage. Mouse events are dispatched through EventSystem. Physical OS mouse input and OS focus switching are not covered by this runner.

## Focus insights

Open **Insights** from the Focus page. Today sits immediately left of the period tabs in the header. Focus-time and session totals sit above the date/previous/next row, which is confined to the graph width immediately above Trend; the By tag heading and list sit higher in the right column. Day shows hourly bars, Week uses Monday to Sunday, Month uses calendar days, and Year uses months. Previous/next and Today navigate calendar periods. Future periods are disabled. All tags are shown together as colour-coded stacked bars by default, with matching By tag legend icons and relative duration bars. Duplicate catalog colours receive distinct display colours without changing the saved tag colours. Colour assignments use the full catalog/history and remain consistent across periods. Hover/tap a coloured segment for its tag and duration. Clicking a legend row optionally isolates one tag. The layers icon (All focus) restores the stacked comparison. The calendar icon returns to the current period. Icon controls expose foreground hover/keyboard hints. The close icon or Escape closes the view. Changing pages also closes it.

Only committed Completed and EndedEarly receipts contribute. The view uses actual elapsedSeconds (including time beyond reward caps), falling back to legacy eligibleSeconds/minutes only if actual time is absent. Intervals end at completedUtc and extend backwards by the recorded active duration. Overlaps are split across local-time hours/days/months. Totals are not rewards and never write or reprice receipts. Running, cancelled, interrupted/invalid and Rest time are excluded. Sessions touching a period are counted once there. Exact seconds are aggregated before the duration label rounds down to whole minutes. Sub-minute results display <1 min.

Each new Focus session accepts at most one distinct tag. Old untagged receipts appear under No tag. Tag IDs own grouping, current catalog names/colors are used when available, and deleted tags retain their saved names. Historical multi-tag receipts remain intact and count under their original tags. Tag totals overlap while All focus counts each receipt once. The About this data button and explanation area have been removed. The chart and tag list use the freed space. Today is blue while viewing the current period and pale blue while viewing another period.

Authored UI: Assets/Prefabs/Focus/FocusStatistics.prefab, nested additively under the existing Focus page. Runtime: FocusStatistics (pure receipt query), FocusStatisticsUI (display/input), FocusStatisticsGraph (batched grid/bar mesh). Buttons adapt the actual SimpleCasual Btn_MenuButton_Rectangle01_Light component with the project's existing font and JuicyButton feedback. Relative tag bars use the SimpleCasual Slider_Green fill from SliderGroup_UserInfo_WhiteCustom, scaled against the longest tag rather than unique-time percentages. Static bindings/templates remain editable. The one-time authoring helper is retired after verification. No chart package, schema migration or live-save reset is required.

Write an empty Temp/verify-focus-statistics.request after Unity compilation to run isolated domain + Play Mode checks. Timestamped evidence is saved in Library/FocusStatisticsVerification. The runner restores save environment, start scene, pause and Game View. It does not author or repair assets. Pointer tests route through EventSystem raycasts, not physical OS mouse input.

## Companion input regression

Run `pwsh -NoProfile -File Tools/Verify-CompanionInputWindows.ps1 -Executable Builds/Windows/CatQuest.exe` against a freshly built Windows player. Use an available interactive Windows desktop: the runner sends real keyboard/mouse input and physically clicks the taskbar button, without a ShowWindow restore fallback. It uses an unlocked synthetic save, checks normal/minimum sizes, keyboard focus/navigation, rapid input, pending-request deduplication, save failure/retry and confirmation behavior, and restores PlayerPrefs, cursor and foreground window. Results and screenshots go to `Library/CompanionInputVerification/native-*`. A missing taskbar target or rejected native input fails the run. It does not replace the broader reward suite.


Focus in-app notices share NotificationReveal with Task notifications: a 0.24-second centered horizontal reveal with constant height and full-size fading text. Unchanged timer refreshes do not replay it. Existing transient notice lifetime and persistent save errors are preserved; Reduced Motion reveals immediately. Windows desktop notifications retain system-owned animation.
