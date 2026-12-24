using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Observes saved authored assets. This verifier never generates or repairs UI.
[InitializeOnLoad]
public static class SettingsPlayVerification
{
    static IEnumerator Flatten(IEnumerator source)
    {
        using var cleanup = source as IDisposable;
        while (source.MoveNext()) {
            if (source.Current is IEnumerator child) {
                var nested = Flatten(child);
                using var disposeNested = nested as IDisposable;
                while (nested.MoveNext()) yield return nested.Current;
            } else yield return source.Current;
        }
    }
    static IEnumerator ReadyFlow(IEnumerator source)
    {
        using var cleanup=source as IDisposable;
        yield return Wait(GameDataManager.EnsureInstance().Ready);
        while(source.MoveNext())yield return source.Current;
    }
    static IEnumerator Wait<T>(Task<OperationResult<T>> task)
    {
        double deadline = EditorApplication.timeSinceStartup + 10;
        while (!task.IsCompleted && EditorApplication.timeSinceStartup < deadline) yield return .02;
        Check(task.IsCompleted, "SQLite fixture operation timed out.");
        Check(task.Result.Succeeded, task.Result.Message);
    }
    static IEnumerator WaitSettings(SettingsPanelUI panel)
    {
        var task = panel.FlushPendingSettingsAsync(); double deadline = EditorApplication.timeSinceStartup + 10;
        while (!task.IsCompleted && EditorApplication.timeSinceStartup < deadline) yield return .02;
        Check(task.IsCompleted && task.Result, "Settings did not finish saving.");
    }
    static async Task<OperationResult<bool>> SetFixtureExperience(GameDataManager manager, int experience)
    {
        Check(Path.GetFullPath(manager.SavePath) == Path.GetFullPath(Folder + "/save.sqlite3"), "Experience fixture requires this run's isolated database.");
        return await SqlitePlayVerificationSupport.FixtureAsync(profile=>profile.experience=experience);

    }
    static AppSettings ReadSettingsOnDisk(string path)
    {
        using var db = new SQLite.SQLiteConnection(path, SQLite.SQLiteOpenFlags.ReadOnly);
        return JsonUtility.FromJson<AppSettings>(db.ExecuteScalar<string>("SELECT payload FROM cq_Settings WHERE id=?", "settings"));
    }
    const string Flag = "CatQuest.SettingsPlayVerification";
    const string Request = "Temp/verify-settings-play.request";
    const string StoreVariable = "CATQUEST_TASK_TEST_STORE";
    const string Output = "Library/SettingsVerification";
    const string PrefabPath = "Assets/Prefabs/Settings/Settings.prefab";
    const string Vendor = "Assets/Packages/UI/Layer Lab/GUI Pro-SimpleCasual/";
    const string ReferencePath = Vendor + "Prefabs/Prefabs_DemoScene_Panels/Light/Settings.prefab";
    static IEnumerator run;
    static double next;
    static string context, loggedError;
    static RewardScreenshotCapture capture;
    static readonly List<string> evidence = new List<string>();
    static readonly List<string> checks = new List<string>();
    static string Folder => SessionState.GetString(Flag + ".folder", Output);

    static SettingsPlayVerification()
    {
        EditorApplication.update += Poll;
        EditorApplication.playModeStateChanged += StateChanged;
        AssemblyReloadEvents.beforeAssemblyReload += BeforeReload;
        EditorApplication.delayCall += RecoverAfterReload;
        Application.logMessageReceived += (message, stack, type) =>
        {
            // The registry UI can report an editor-only error during Play Mode on this project.
            if (SessionState.GetBool(Flag + ".backgroundMusic", false)
                && message == "[Package Manager Window] The \"path\" argument must be of type string. Received undefined"
                && stack.Contains("UnityEditor.EditorApplication:Internal_CallUpdateFunctions"))
                return;
            if (SessionState.GetBool(Flag, false) && (type == LogType.Error || type == LogType.Exception))
                loggedError = message + "\n" + stack;
        };
    }

    static void BeforeReload()
    {
        if (SessionState.GetBool(Flag, false) && SessionState.GetBool(Flag + ".enteredPlay", false)
            && !SessionState.GetBool(Flag + ".finished", false))
            Finish("FAIL: script compilation/domain reload interrupted the running verification at " + context + ". Run again after code changes finish.");
    }

    static void RecoverAfterReload()
    {
        if (!SessionState.GetBool(Flag, false) || !SessionState.GetBool(Flag + ".enteredPlay", false) || run != null) return;
        if (!SessionState.GetBool(Flag + ".finished", false))
            Finish("FAIL: a domain reload discarded the running verification. Run again after code changes finish.");
        else if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying = false;
        else Restore();
    }

    static void StateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetBool(Flag + ".enteredPlay", true);
            evidence.Clear(); checks.Clear(); loggedError = null;
            run = SessionState.GetBool(Flag + ".backgroundMusic", false) ? RunBackgroundMusic()
                : SessionState.GetBool(Flag + ".backupRepeat", false) ? RunBackupRepeat() : SessionState.GetBool(Flag + ".mute", false) ? RunMute() : SessionState.GetBool(Flag + ".appUpdates", false) ? AppUpdateVerification.Run(Resolution, Capture, Click) : SessionState.GetBool(Flag + ".quickUX", false) ? RunQuickUX() : SessionState.GetBool(Flag + ".taskDates", false) ? RunTaskDates() : Run();
            run = Flatten(ReadyFlow(Flatten(run))); next = EditorApplication.timeSinceStartup + 2;
            if (SessionState.GetBool(Flag + ".appUpdates", false))
                new GameObject("Update panel verification").AddComponent<UpdateVerificationTick>().advance = () => Poll(true);
        }
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            if (!SessionState.GetBool(Flag + ".finished", false)) WriteResult("FAIL: Play Mode ended before verification completed.");
            Restore();
        }
    }

    static void Poll() => Poll(false);
    static void Poll(bool playerLoop)
    {
        if (SessionState.GetBool(Flag, false))
        {
            // Entry can be requested during the Editor's transition update; recover
            // an already-entered Play Mode if its state notification was missed.
            if (EditorApplication.isPlaying && !EditorApplication.isCompiling && !EditorApplication.isUpdating
                && run == null && !SessionState.GetBool(Flag + ".enteredPlay", false)
                && !SessionState.GetBool(Flag + ".finished", false))
                StateChanged(PlayModeStateChange.EnteredPlayMode);
            if (DateTime.UtcNow > DateTime.Parse(SessionState.GetString(Flag + ".deadline", ""), null, DateTimeStyles.RoundtripKind))
            { Finish("FAIL: bounded run timed out at " + context); return; }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !EditorApplication.isPlaying || run == null) return;
            if (!playerLoop) EditorApplication.QueuePlayerLoopUpdate();
            if (SessionState.GetBool(Flag + ".appUpdates", false) != playerLoop) return;
            if (EditorApplication.timeSinceStartup < next || (capture && capture.Pending)) return;
            try
            {
                Check(loggedError == null, "Unexpected Unity error: " + loggedError);
                if (run.MoveNext())
                {
                    next = EditorApplication.timeSinceStartup + Convert.ToDouble(run.Current, CultureInfo.InvariantCulture);
                    if (SessionState.GetString(Flag + ".context", "") != context)
                    {
                        SessionState.SetString(Flag + ".context", context ?? "");
                        File.WriteAllText(Folder + "/progress.txt", DateTime.UtcNow.ToString("O") + "\n" + context);
                    }
                }
                else
                {
                    Check(evidence.All(path => File.Exists(path) && new FileInfo(path).Length > 100), "A requested screenshot is missing or empty.");
                    Finish(SessionState.GetBool(Flag + ".backgroundMusic", false) ? "PASS: background music Settings checks and captures."
                        : SessionState.GetBool(Flag + ".backupRepeat", false) ? "PASS: backup actions and custom repeat editor at both resolutions." : SessionState.GetBool(Flag + ".mute", false) ? "PASS: Sound/Music mute, unmute, independent channels, reopen, keyboard submit, rapid repeated clicks, immediate persistence/reload at both resolutions." : SessionState.GetBool(Flag + ".appUpdates", false) ? "PASS: App Update bindings, state views, modal dismissal/focus, download continuity, button motion/reset at 1920x1080 and 1280x720. Network/install are verified separately." : SessionState.GetBool(Flag + ".quickUX", false) ? "PASS: targeted UX checks and captures; see checks below." : SessionState.GetBool(Flag + ".taskDates", false) ? "PASS: task date grouping/Settings focused flow; see checks and screenshots below. Visual comparison remains separate review." : "PASS: Settings, Tags, Tag Editor and missing-configuration Account; rendered reference and 1920x1080/1280x720 captures; modal routing/focus, deferred volume commits/reload, unscaled button/toggle motion, stable IDs and unsaved task drafts, tag deletion and empty/error states. Screenshot comparison and real Windows notification/login behavior remain separate manual review.");
                }
            }
            catch (Exception e) { Finish("FAIL at " + context + ": " + e); }
            return;
        }
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Request)) return;
        string requestedMode = File.ReadAllText(Request).Trim();
        SessionState.SetBool(Flag + ".backgroundMusic", requestedMode.StartsWith("background-music", StringComparison.Ordinal));
        SessionState.SetBool(Flag + ".backgroundMusicBefore", requestedMode == "background-music-before");
        SessionState.SetBool(Flag + ".backupRepeat", File.ReadAllText(Request).Trim() == "backup-repeat");
        SessionState.SetBool(Flag + ".mute", File.ReadAllText(Request).Trim() == "mute");
        SessionState.SetBool(Flag + ".taskDates", File.ReadAllText(Request).Trim().StartsWith("task-dates"));
        SessionState.SetBool(Flag + ".appUpdates", File.ReadAllText(Request).Trim() == "app-updates");
        SessionState.SetBool(Flag + ".beforeDates", File.ReadAllText(Request).Trim() == "task-dates-before");
        SessionState.SetBool(Flag + ".quickUX", File.ReadAllText(Request).Trim().StartsWith("quick-ux"));
        SessionState.SetBool(Flag + ".quickBefore", File.ReadAllText(Request).Trim() == "quick-ux-before");
        File.Delete(Request);
        evidence.Clear(); checks.Clear(); context = "static authored bindings"; loggedError = null;
        string folder = Output + "/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(folder);
        SessionState.SetString(Flag + ".folder", folder);
        try
        {
            ValidateBindings();
            if (SessionState.GetBool(Flag + ".taskDates", false) && !SessionState.GetBool(Flag + ".beforeDates", false)) SettingsVerification.Run(folder);
            string previous = Environment.GetEnvironmentVariable(StoreVariable);
            SessionState.SetBool(Flag + ".hadStore", previous != null);
            SessionState.SetString(Flag + ".store", previous ?? "");
            SessionState.SetString(Flag + ".scene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetString(Flag + ".sceneSetup", SceneSignature());
            SessionState.SetInt(Flag + ".size", (int)SizeProperty.GetValue(GameView));
            var group = GameViewGroup();
            SessionState.SetInt(Flag + ".customCount", Count(group, "GetCustomCount"));
            SessionState.SetFloat(Flag + ".timeScale", Time.timeScale);
            SessionState.SetBool(Flag + ".paused", EditorApplication.isPaused);
            SessionState.SetString(Flag + ".deadline", DateTime.UtcNow.AddSeconds(240).ToString("O"));
            SessionState.SetBool(Flag + ".finished", false);
            SessionState.SetBool(Flag + ".enteredPlay", false);
            SessionState.SetBool(Flag, true);
            WriteResult("RUNNING");
            Environment.SetEnvironmentVariable(StoreVariable, Path.GetFullPath(folder + "/save.json"));
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/CharacterHome.unity");
            Check(EditorSceneManager.playModeStartScene, "CharacterHome scene missing.");
            EditorApplication.isPaused = false;
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            if (SessionState.GetBool(Flag, false)) Finish("FAIL starting verification: " + e);
            else WriteResult("FAIL static bindings: " + e);
        }
    }

    static void ValidateBindings()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<SettingsPanelUI>(PrefabPath);
        Check(prefab, "Authored Settings prefab is missing; verification does not create it.");
        Check(AssetDatabase.LoadAssetAtPath<GameObject>(ReferencePath), "Specified Settings reference is missing.");
        Check(File.Exists(Vendor + "Preview/100_Settings.png"), "Vendor Settings preview missing.");
        foreach (var field in typeof(SettingsPanelUI).GetFields(BindingFlags.Instance | BindingFlags.Public))
        {
            var value = field.GetValue(prefab);
            if (typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType)) Check((UnityEngine.Object)value, "Unbound Settings field: " + field.Name);
            if (value is Array array) foreach (var item in array) Check(item is UnityEngine.Object obj && obj, "Unbound Settings array: " + field.Name);
        }
        Check(prefab.colorButtons.Length == TagColors.Palette.Length && prefab.colorSelected.Length == TagColors.Palette.Length, "Palette bindings do not match the saved palette.");
        foreach (var visual in prefab.GetComponentsInChildren<SettingsSliderVisual>(true))
            Check(visual.handle && visual.fill && visual.icon && visual.enabledHandle && visual.mutedHandle && visual.enabledIcon && visual.mutedIcon, "Slider artwork binding missing.");
        Check(prefab.GetComponentsInChildren<MonoBehaviour>(true).All(component => component), "Settings prefab contains a missing script.");
        var canvas = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Canvas.prefab");
        var launcher = canvas ? canvas.GetComponentInChildren<SettingsLauncher>(true) : null;
        Check(launcher && launcher.settingsPrefab == prefab && launcher.GetComponent<Button>(), "Header Settings launcher is not bound to the authored prefab.");
        var click = launcher.GetComponent<Button>().onClick;
        Check(Enumerable.Range(0, click.GetPersistentEventCount()).Any(i => click.GetPersistentTarget(i) == launcher && click.GetPersistentMethodName(i) == "Open"), "Settings header click binding missing.");
        Check(canvas.GetComponentsInChildren<TaskSystemUI>(true).All(t => t.tagTintSprite)
            && canvas.GetComponentsInChildren<EditTaskDetailsUI>(true).All(t => t.tagTintSprite), "Neutral tag artwork bindings missing.");
        var audio = AssetDatabase.LoadAssetAtPath<SettingsAudio>("Assets/Resources/SettingsAudio.prefab");
        Check(audio && audio.soundSource && audio.musicSource && audio.soundSource != audio.musicSource, "Independent serialized audio sources missing.");
    }

    static EditorWindow GameView => EditorWindow.GetWindow(typeof(Editor).Assembly.GetType("UnityEditor.GameView"));
    static PropertyInfo SizeProperty => GameView.GetType().GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    static int Count(object group, string method) => (int)group.GetType().GetMethod(method).Invoke(group, null);
    static object GameViewGroup()
    {
        var type = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSizes");
        var singleton = typeof(ScriptableSingleton<>).MakeGenericType(type);
        var sizes = singleton.GetProperty("instance", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        var method = type.GetMethod("GetGroup");
        return method.Invoke(sizes, new[] { Enum.ToObject(method.GetParameters()[0].ParameterType, 0) });
    }
    static void Resolution(Vector2Int size)
    {
        var assembly = typeof(Editor).Assembly;
        var fixedType = assembly.GetType("UnityEditor.GameViewSizeType");
        var sizeType = assembly.GetType("UnityEditor.GameViewSize");
        var constructor = sizeType.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
            new[] { fixedType, typeof(int), typeof(int), typeof(string) }, null);
        var custom = constructor.Invoke(new[] { Enum.ToObject(fixedType, 1), (object)size.x, size.y, "Cat Quest Settings Verification" });
        var group = GameViewGroup(); group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { custom });
        SizeProperty.SetValue(GameView, Count(group, "GetBuiltinCount") + Count(group, "GetCustomCount") - 1);
        GameView.Show(); GameView.Focus();
    }
    static string SceneSignature() => string.Join("\n", Enumerable.Range(0, SceneManager.sceneCount).Select(i =>
    {
        var scene = SceneManager.GetSceneAt(i);
        return scene.path + "|" + scene.isLoaded + "|" + (scene == SceneManager.GetActiveScene()) + "|" + scene.isDirty;
    }));
    static void Restore()
    {
        try { (run as IDisposable)?.Dispose(); } catch (Exception e) { File.AppendAllText(Folder + "/result.txt", "\nCleanup error: " + e); }
        run = null; capture = null;
        try
        {
            Environment.SetEnvironmentVariable(StoreVariable, SessionState.GetBool(Flag + ".hadStore", false) ? SessionState.GetString(Flag + ".store", "") : null);
            string previousScene = SessionState.GetString(Flag + ".scene", "");
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previousScene) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previousScene);
            SizeProperty.SetValue(GameView, SessionState.GetInt(Flag + ".size", 0));
            var group = GameViewGroup(); int builtIn = Count(group, "GetBuiltinCount");
            for (int i = Count(group, "GetCustomCount") - 1; i >= SessionState.GetInt(Flag + ".customCount", 0); i--)
                group.GetType().GetMethod("RemoveCustomSize").Invoke(group, new object[] { builtIn + i });
            Time.timeScale = SessionState.GetFloat(Flag + ".timeScale", 1);
            EditorApplication.isPaused = SessionState.GetBool(Flag + ".paused", false);
            Check(SceneSignature() == SessionState.GetString(Flag + ".sceneSetup", ""), "Prior Editor scene setup/dirty state changed.");
            File.AppendAllText(Folder + "/result.txt", "\nRESTORED: prior save environment, Play Mode start scene, Game View selection/custom sizes, time scale, pause and Editor scene setup.\n");
        }
        catch (Exception e) { File.AppendAllText(Folder + "/result.txt", "\nFAIL restoring environment: " + e); }
        finally { SessionState.SetBool(Flag + ".enteredPlay", false); SessionState.SetBool(Flag, false); }
    }
    static void Finish(string result)
    {
        SessionState.SetBool(Flag + ".finished", true);
        WriteResult(result);
        try { (run as IDisposable)?.Dispose(); } catch (Exception e) { File.AppendAllText(Folder + "/result.txt", "\nFAIL disposing run: " + e); }
        run = null;
        if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying = false;
        else Restore();
    }
    static void WriteResult(string result)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Folder + "/result.txt", DateTime.UtcNow.ToString("O") + "\n" + result + "\nContext: " + context
            + "\nReference prefab: " + ReferencePath + "\nReference preview: " + Vendor + "Preview/100_Settings.png\n"
            + string.Join("\n", checks) + "\nScreenshots:\n" + string.Join("\n", evidence.Count > 0 ? evidence : Directory.GetFiles(Folder, "*.png").OrderBy(path => path).ToList()));
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "/latest-run.txt", Path.GetFullPath(Folder));
    }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static Rect Bounds(RectTransform rect)
    {
        var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var corners = new Vector3[4]; rect.GetWorldCorners(corners);
        var points = corners.Select(point => RectTransformUtility.WorldToScreenPoint(camera, point)).ToArray();
        return Rect.MinMaxRect(points.Min(p => p.x), points.Min(p => p.y), points.Max(p => p.x), points.Max(p => p.y));
    }
    static GameObject Hit(Vector2 position)
    {
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, hits);
        Check(hits.Count > 0, "No UI raycast at " + position);
        return ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
    }
    static PointerEventData Pointer(Component component) => new PointerEventData(EventSystem.current)
    { button = PointerEventData.InputButton.Left, position = Bounds((RectTransform)component.transform).center };
    static void Click(Selectable control)
    {
        Check(control && control.IsInteractable() && control.gameObject.activeInHierarchy, "Control is unavailable: " + (control ? control.name : "null"));
        var pointer = Pointer(control);
        if (control.targetGraphic) pointer.position = Bounds(control.targetGraphic.rectTransform).center;
        var target = Hit(pointer.position);
        Check(target && (target == control.gameObject || target.transform.IsChildOf(control.transform)), "Control center is blocked: " + control.name);
        ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
    }
    static void Backdrop(SettingsPanelUI ui)
    {
        var viewport = ui.GetComponentInParent<Canvas>().rootCanvas.pixelRect;
        var position = new Vector2(viewport.xMin + 8, viewport.yMin + 8);
        var target = Hit(position);
        Check(target && ui.backdropButtons.Any(button => button.gameObject == target), "Modal backdrop does not intercept the background.");
        ExecuteEvents.Execute(target, new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = position }, ExecuteEvents.pointerClickHandler);
    }
    static void Capture(string name)
    {
        Canvas.ForceUpdateCanvases();
        if (!capture) capture = new GameObject("Settings Verification Capture").AddComponent<RewardScreenshotCapture>();
        string path = Path.GetFullPath(Folder + "/" + name + ".png"); evidence.Add(path); capture.Begin(path);
    }
    static GameObject Page(SettingsPanelUI ui) => ui.CurrentView == "Tags" ? ui.tagsPage : ui.CurrentView == "TagEditor" ? ui.tagEditorPage
        : ui.CurrentView == "Account" ? ui.accountPage : ui.CurrentView == "Confirm" ? ui.confirmPage : ui.settingsPage;
    static void Layout(SettingsPanelUI ui, Vector2Int size)
    {
        Canvas.ForceUpdateCanvases();
        var viewport = TaskTabsVerification.Viewport(ui, size);
        var page = Page(ui); var popup = page.transform.Find("Popup") as RectTransform;
        Check(popup, "Active Settings popup missing.");
        var bounds = Bounds(popup);
        Check(bounds.xMin >= viewport.xMin - 2 && bounds.xMax <= viewport.xMax + 2 && bounds.yMin >= viewport.yMin - 2 && bounds.yMax <= viewport.yMax + 2,
            "Settings popup exceeds viewport: " + ui.CurrentView + " " + bounds);
        Check(new[] { ui.settingsPage, ui.tagsPage, ui.tagEditorPage, ui.accountPage, ui.confirmPage }.Count(item => item.activeSelf) == 1, "More than one Settings view is active.");
        var selected = EventSystem.current.currentSelectedGameObject;
        Check(selected && selected.transform.IsChildOf(page.transform), "Keyboard focus escaped the active modal.");
        foreach (var text in page.GetComponentsInChildren<TMP_Text>())
        {
            if (text.GetComponentInParent<ScrollRect>() || text.GetComponentInParent<TMP_InputField>()) continue;
            text.ForceMeshUpdate();
            Check(!text.isTextOverflowing, "Settings text is clipped: " + text.name + ": " + text.text);
        }
        foreach (var control in page.GetComponentsInChildren<Selectable>())
        {
            if (control.GetComponentInParent<ScrollRect>()) continue;
            var rect = Bounds((RectTransform)control.transform);
            Check(rect.xMin >= viewport.xMin - 2 && rect.xMax <= viewport.xMax + 2 && rect.yMin >= viewport.yMin - 2 && rect.yMax <= viewport.yMax + 2, "Control leaves viewport: " + control.name);
        }
    }
    static void Stable(Rect before, Component control)
    {
        var after = Bounds((RectTransform)control.transform);
        Check(Vector2.Distance(before.position, after.position) < 1 && Vector2.Distance(before.size, after.size) < 1, "Feedback moved the control's hit area: " + control.name);
    }
    static void Reset(JuicyButton feedback, string reason) => Check(Vector2.Distance(feedback.DrawScale, Vector2.one) < .005f && Mathf.Abs(feedback.DrawOffset) < .1f, reason);


    static IEnumerator RunBackupRepeat()
    {
        UnityEngine.Object.FindFirstObjectByType<TutorialController>().Skip();
        var manager = GameDataManager.EnsureInstance();
        Check(Path.GetFullPath(manager.SavePath) == Path.GetFullPath(Folder + "/save.sqlite3"), "Expected isolated save");
        var nav = UnityEngine.Object.FindFirstObjectByType<MainMenuNavigation>();
        var launcher = UnityEngine.Object.FindFirstObjectByType<SettingsLauncher>();
        foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(1280,720) })
        {
            string suffix = size.x + "x" + size.y;
            Resolution(size); nav.ShowPage(MainMenuPage.Dashboard); yield return 1;
            Click(launcher.GetComponent<Button>()); yield return .3;
            var ui = UnityEngine.Object.FindFirstObjectByType<SettingsPanelUI>();
            Layout(ui, size);
            foreach (var button in new[] { ui.importBackup, ui.exportBackup })
                Check(Hit(Bounds((RectTransform)button.transform).center) == button.gameObject, "Backup action blocked");
            Capture("backup-" + suffix); yield return .3;
            ui.Close(); nav.ShowPage(MainMenuPage.Tasks); yield return .5;
            var editor = nav.taskSystem.editor;
            editor.gameObject.SetActive(true);
            editor.LoadDraft(new QuestTask { title = "Review notes", daily = true, date = "2026-11-04" }, manager.Service.TagCatalog, Array.Empty<string>());
            yield return .3; Click(editor.repeatChoice); yield return .3;
            Check(editor.repeatChoice.IsExpanded, "Repeat menu did not open");
            Capture("repeat-options-" + suffix); yield return .3;
            editor.repeatChoice.Hide(); editor.repeatChoice.value = 6; yield return .3;
            editor.repeatInterval.text = "2"; editor.repeatUnit.value = 1; yield return .3;
            Click(editor.repeatDays); yield return .3;
            var list = editor.repeatDays.transform.Find("Dropdown List");
            var weekdays = list.GetComponentsInChildren<Toggle>(false);
            Click(weekdays[1]); yield return .25;
            Check(editor.repeatDays.value == 127 && editor.repeatDays.IsExpanded, "Select all closed the weekday menu");
            Click(weekdays[0]); Click(weekdays[2]); Click(weekdays[3]); Click(weekdays[4]); Click(weekdays[3]); yield return .25;
            Check(editor.repeatDays.value == 5 && list && editor.repeatDays.IsExpanded && weekdays[2].isOn && !weekdays[3].isOn && weekdays[4].isOn,
                "Consecutive weekday clicks must update the same open list");
            Capture("repeat-weekdays-open-" + suffix); yield return .3;
            ExecuteEvents.Execute(weekdays[4].gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.cancelHandler);
            yield return .3;
            Check(!editor.repeatDays.IsExpanded, "Cancel did not dismiss the weekday list");
            editor.repeatUntil.text = "2026-12-31";
            var draft = editor.ReadDraft(out var done);
            Check(draft.repeatWeekdays == 5 && draft.repeatUntil == "2026-12-31", "Custom weekdays or end date lost");
            Check(draft.daily && draft.repeatUnit == RepeatUnit.Weeks && draft.repeatInterval == 2, "Custom rule draft mismatch");
            yield return Wait(manager.Service.UpsertAsync(draft, done));
            yield return .2;
            Check(Hit(Bounds((RectTransform)editor.repeatUntil.transform).center) == editor.repeatUntil.gameObject, "End date input is blocked or collapsed");
            Check(editor.repeatDays.captionText.text == "Mon, Wed", "Selected weekdays missing from caption");
            Capture("repeat-custom-" + suffix); yield return .3;
            Click(editor.datePicker.dateButton); yield return .25;
            Capture("date-picker-clear-" + suffix); yield return .25;
            Click(editor.datePicker.noDate); yield return .25;
            var undated = editor.ReadDraft(out _);
            Check(!undated.scheduled && !undated.daily && editor.repeatChoice.value == 0 && !editor.datePicker.overlay.activeSelf,
                "Clearing the date must clear recurrence in the draft");
            Click(editor.datePicker.dateButton); yield return .2;
            Click(editor.datePicker.days[12]); yield return .2;
            Check(editor.ReadDraft(out _).scheduled && !editor.dailyToggle.isOn, "Selecting a date must schedule the one-time draft");
            editor.gameObject.SetActive(false);
        }
    }

    static IEnumerator RunQuickUX()
    {
        bool before = SessionState.GetBool(Flag + ".quickBefore", false);
        var manager = GameDataManager.EnsureInstance(); var service = manager.Service;
        Check(Path.GetFullPath(manager.SavePath) == Path.GetFullPath(Folder + "/save.sqlite3"), "Expected isolated save");
        var tutorial = UnityEngine.Object.FindFirstObjectByType<TutorialController>(); tutorial.Skip();
        yield return Wait(SetFixtureExperience(manager,100));
        var nav = UnityEngine.Object.FindFirstObjectByType<MainMenuNavigation>();
        var launcher = UnityEngine.Object.FindFirstObjectByType<SettingsLauncher>();
        var canvas = launcher.GetComponentInParent<Canvas>().rootCanvas;
        var blueSave = service.SaveTagAsync(service.TagCatalog.FirstOrDefault(t => t.name == "Study")?.id, "Study", "#3D5FC3"); yield return Wait(blueSave); var blue = blueSave.Result.Value;
        yield return Wait(service.SaveTagAsync(null, "Creative", "#FF9E3A"));
        yield return Wait(service.SaveTagAsync(service.TagCatalog.FirstOrDefault(t => t.name == "Personal")?.id, "Personal", "#2A3957"));
        foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(1280,720) })
        {
            string suffix = size.x + "x" + size.y;
            context = "Quick UX " + suffix; Resolution(size); nav.ShowPage(MainMenuPage.Dashboard); yield return 3;
            launcher.Open(); yield return .3;
            var ui = UnityEngine.Object.FindFirstObjectByType<SettingsPanelUI>();
            Capture("settings-" + suffix); yield return .2;
            var help = ui.GetComponentsInChildren<Button>().First(b => b.name == "TutorialHelp");
            if (!before) Check(help.GetComponentInChildren<TMP_Text>().text == "Tutorial", "Tutorial entry label");
            Click(help); yield return .3; Check(tutorial.helpPanel.activeSelf && !ui.gameObject.activeSelf, "Tutorial handoff");
            Capture("tutorial-topics-" + suffix); yield return .2;
            if (!before) {
                Check(tutorial.topics.Length == 6, "Settings topic missing");
                tutorial.SendMessage("OnApplicationFocus", true);
                Click(tutorial.topics[5]); yield return .2;
                var originalSettings = JsonUtility.ToJson(service.Settings);
                RectTransform previousTarget = null;
                for (int step = 0; step < 10; step++) {
                    Check(tutorial.CurrentTopic == "help-settings-" + step, "Settings explanation did not advance: step=" + step + ", actual=" + tutorial.CurrentTopic + ", focus=" + Application.isFocused);
                    tutorial.CompleteTyping(); yield return .2;
                    Check(ui.gameObject.activeInHierarchy && ui.CurrentView == "Settings" && ui.TutorialOwnsInput, "Settings UI must stay visible under the guide");
                    Check(tutorial.CurrentTarget && tutorial.CurrentTarget.IsChildOf(ui.settingsPage.transform) && tutorial.CurrentTarget != previousTarget, "Each Settings step needs its own real highlighted control");
                    previousTarget = tutorial.CurrentTarget;
                    Check(tutorial.highlight.gameObject.activeInHierarchy && tutorial.spotlight.gameObject.activeInHierarchy, "Settings highlight missing");
                    Check(!Bounds(tutorial.card).Overlaps(Bounds(tutorial.CurrentTarget)), "Guide covers the highlighted control");
                    Check(Hit(Bounds(tutorial.CurrentTarget).center) != tutorial.CurrentTarget.gameObject, "Explanation lets clicks change settings");
                    tutorial.dialogue.body.ForceMeshUpdate();
                    Check(tutorial.dialogue.body.textInfo.lineCount <= 4, "Settings copy overlaps footer");
                    Capture("settings-introduction-" + step + "-" + suffix); yield return .2;
                    tutorial.Continue(); yield return .2;
                }
                Check(!tutorial.panel.activeSelf && ui.gameObject.activeInHierarchy && !ui.TutorialOwnsInput, "Guide must return to usable Settings");
                Check(JsonUtility.ToJson(service.Settings) == originalSettings, "Guide changed saved settings");
                tutorial.OpenHelp(); tutorial.OpenTopic(5); tutorial.CompleteTyping(); yield return .2;
                tutorial.SendMessage("OnApplicationFocus", false); yield return .2;
                Check(!ui.gameObject.activeSelf && !ui.TutorialOwnsInput, "Focus loss left Settings input owned");
                tutorial.SendMessage("OnApplicationFocus", true); yield return .4;
                Check(ui.gameObject.activeSelf && tutorial.CurrentTopic == "help-settings-0", "Focus return did not resume Settings step");
                tutorial.Skip(); yield return .2;
                Check(ui.gameObject.activeInHierarchy && !ui.TutorialOwnsInput && !tutorial.panel.activeSelf, "Skip did not release Settings");
                ui.Close();
            }
            tutorial.CloseHelp(); tutorial.Skip();
            nav.ShowPage(MainMenuPage.Tasks); yield return .2;
            var editor = nav.taskSystem.editor;
            editor.gameObject.SetActive(true);
            editor.LoadDraft(new QuestTask { title = "Plan the project", subtasks = new System.Collections.Generic.List<QuestSubtask> {
                new QuestSubtask { id = "one", title = "Read the brief" }, new QuestSubtask { id = "two", title = "Write an outline" } } }, service.TagCatalog, Array.Empty<string>());
            yield return .3; Capture("subtasks-" + suffix); yield return .2;
            if (!before) {
                var inputs = editor.subtaskContent.GetComponentsInChildren<TMP_InputField>();
                inputs[0].onSubmit.Invoke(inputs[0].text); yield return .2;
                Check(EventSystem.current.currentSelectedGameObject == inputs[1].gameObject && editor.subtaskContent.GetComponentsInChildren<TMP_InputField>().Length == 2, "Enter must focus existing next subtask");
                inputs[1].onSubmit.Invoke(inputs[1].text); yield return .2;
                inputs = editor.subtaskContent.GetComponentsInChildren<TMP_InputField>();
                Check(inputs.Length == 3 && EventSystem.current.currentSelectedGameObject == inputs[2].gameObject, "Last Enter must append and focus");
                inputs[2].onSubmit.Invoke(""); yield return .2;
                Check(editor.subtaskContent.GetComponentsInChildren<TMP_InputField>().Length == 3, "Blank Enter created another empty row");
            }
            editor.gameObject.SetActive(false);
            nav.taskSystem.Notify("Task completed. +10 EXP, +5 Fish Coins."); yield return .5;
            Capture("notice-" + suffix); yield return .2;
            var notice = UnityEngine.Object.FindFirstObjectByType<TaskResultNotice>();
            if (!before) {
                Time.timeScale = 0; yield return 2;
                nav.taskSystem.Notify("Task completed. +20 EXP, +10 Fish Coins."); yield return 2.3;
                Check(notice.gameObject.activeSelf, "Old timeout dismissed replacement");
                yield return 2.2; Check(!notice.gameObject.activeSelf, "Notice did not expire while paused"); Time.timeScale = 1;
                notice.Show("Dismiss me"); yield return .1;
                notice.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                Check(!notice.gameObject.activeSelf, "Click dismissal failed");
            }
            notice.Dismiss(); nav.ShowPage(MainMenuPage.Focus); yield return .3;
            var focus = nav.pages[(int)MainMenuPage.Focus].GetComponentInChildren<FocusPanelUI>();
            focus.questDropdown.onClick.Invoke(); yield return .3;
            Capture("focus-tags-" + suffix); yield return .2;
            var button = focus.questList.GetComponentsInChildren<Button>().First(b => b.name == blue);
            button.onClick.Invoke(); yield return .2;
            focus.questDropdown.onClick.Invoke(); yield return .2;
            Capture("focus-tag-selected-" + suffix); yield return .2;
            if (!before) {
                button = focus.questList.GetComponentsInChildren<Button>().First(b => b.name == blue);
                Check(button.targetGraphic.color == TagColors.Background("#3D5FC3"), "Selected tag lost saved color");
                Check(button.GetComponentInChildren<TMP_Text>().text.Contains("Study"), "Selected tag lost name");
            }
            nav.ShowPage(MainMenuPage.Dashboard); yield return .2;
        }
        checks.Add(before ? "Fresh before captures at both sizes." : "Both sizes: Tutorial entry, nine visible Settings highlights, no target overlap or settings mutation, completion/Skip/input release and simulated focus-loss resume; Enter next/append/blank; unscaled notice expiry, replacement and click dismissal; Focus selected saved color. Native physical keyboard and visual/motion review remain separate.");
    }

    static IEnumerator RunTaskDates()
    {
        var nav = UnityEngine.Object.FindFirstObjectByType<MainMenuNavigation>();
        var launcher = UnityEngine.Object.FindFirstObjectByType<SettingsLauncher>();
        var service = GameDataManager.EnsureInstance().Service;
        Check(Path.GetFullPath(GameDataManager.EnsureInstance().SavePath) == Path.GetFullPath(Folder + "/save.sqlite3"), "Expected isolated save");
        UnityEngine.Object.FindFirstObjectByType<TutorialController>()?.Skip();
        yield return .3;
        var now = service.LocalNow.Date;
        foreach (var offset in new[] { -1, 0, 1, 3, 8, 18, 40, 90 })
        {
            var draft = new QuestTask { title = "Plan for " + now.AddDays(offset).ToString("MMM d",CultureInfo.InvariantCulture), scheduled = true, date = TaskService.DateKey(now.AddDays(offset)) };
            yield return Wait(service.UpsertAsync(draft, Array.Empty<string>()));
        }
        yield return Wait(service.UpsertAsync(new QuestTask { title = "Read every day", daily = true, scheduled = true, date = TaskService.DateKey(now) }, Array.Empty<string>()));
        yield return Wait(service.UpsertAsync(new QuestTask { title = "An idea for later" }, Array.Empty<string>()));
        foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(1280,720) })
        {
            var suffix = size.x + "x" + size.y;
            context = "Task date groups " + suffix;
            Resolution(size); yield return .5;
            Check(nav.ShowPage(MainMenuPage.Tasks), "Open Tasks"); yield return .3;
            nav.taskSystem.SelectTab(TaskTab.Tags); yield return .2;
            Capture("date-groups-tags-reference-" + suffix); yield return .2;
            nav.taskSystem.SelectTab(TaskTab.Todo);
            nav.taskSystem.listContent.GetComponentInParent<ScrollRect>().verticalNormalizedPosition=1;
            yield return .3;
            if (!SessionState.GetBool(Flag + ".beforeDates", false))
            {
                var tasks=nav.taskSystem;
                var expected=service.Query(TaskTab.Todo).Concat(service.Query(TaskTab.Daily).Where(v=>!v.Completed)).ToArray();
                Check(tasks.listContent.Cast<Transform>().Count(t=>t.gameObject.activeSelf && t.name.StartsWith("Task_"))==expected.Length,"Todo dropped or duplicated tasks");
                foreach(var group in expected.GroupBy(v=>TaskDateGroups.Classify(v.task,service.LocalNow)))
                    Check(tasks.listContent.Find("TagGroup_date_"+group.Key),"Missing date heading: "+group.Key);
                tasks.search.text="Read every day"; yield return .2;
                Check(tasks.listContent.Cast<Transform>().Count(t=>t.gameObject.activeSelf && t.name.StartsWith("TagGroup_date_"))==1,"Search kept empty date groups");
                tasks.search.text=""; yield return .2;
            }
            Capture("date-groups-todo-top-" + suffix); yield return .2;
            nav.taskSystem.listContent.GetComponentInParent<ScrollRect>().verticalNormalizedPosition = 0;
            yield return .2; Capture("date-groups-todo-bottom-" + suffix); yield return .2;
            Check(nav.ShowPage(MainMenuPage.Dashboard), "Open Dashboard"); yield return .3;
            var dashboardTop=UnityEngine.Object.FindFirstObjectByType<DashboardTasksUI>();
            dashboardTop.taskScroll.verticalNormalizedPosition=1; yield return .2;
            Capture("date-groups-dashboard-top-" + suffix); yield return .2;
            var dashboard = UnityEngine.Object.FindFirstObjectByType<DashboardTasksUI>();
            dashboard.taskScroll.verticalNormalizedPosition = 0;
            yield return .2; Capture("date-groups-dashboard-bottom-" + suffix); yield return .2;
            if (!SessionState.GetBool(Flag + ".beforeDates", false))
            {
                var row=dashboard.taskScroll.content.GetComponentsInChildren<DashboardTaskRow>().First(r=>r.taskTitle.text=="An idea for later");
                Click(row.GetComponent<Button>()); yield return .3;
                var task=service.Query(TaskTab.Todo).First(v=>v.task.title=="An idea for later");
                Check(nav.taskSystem.CurrentTab==TaskTab.Todo && nav.taskSystem.SelectedKey==task.Key,"Dashboard did not open the future/unscheduled task");
                Check(nav.ShowPage(MainMenuPage.Dashboard),"Return after Dashboard task navigation"); yield return .2;
            }
            Click(launcher.GetComponent<Button>()); yield return .3;
            Capture("date-groups-settings-" + suffix); yield return .2;
            var panel = UnityEngine.Object.FindFirstObjectByType<SettingsPanelUI>();
            Layout(panel, size);
            if (!SessionState.GetBool(Flag + ".beforeDates", false))
            {
                Check(panel.defaultTaskTabs.Length == 3, "Three default tab bindings required");
                var groupBounds=Bounds((RectTransform)panel.defaultTaskTabs[0].transform.parent);
                foreach(var button in panel.defaultTaskTabs)
                {
                    var buttonBounds=Bounds((RectTransform)button.transform);
                    Check(buttonBounds.xMin>=groupBounds.xMin-1 && buttonBounds.xMax<=groupBounds.xMax+1,"Default choice leaves its group");
                }
                for(int i=0;i<3;i++)
                {
                    var choice = panel.defaultTaskTabs[i];
                    Click(choice); yield return .2;
                    Check(service.Settings.DefaultTaskTab == (TaskTab)i && ReadSettingsOnDisk(GameDataManager.EnsureInstance().SavePath).DefaultTaskTab == (TaskTab)i, "Default tab selection/reload failed");
                    Check(panel.defaultTaskTabs.Count(button => ((Image)button.targetGraphic).sprite == panel.rankingSelected) == 1,"Default tab selected visuals not exclusive");
                    var effect=choice.GetComponent<JuicyButton>(); var bounds=Bounds((RectTransform)choice.transform);
                    ExecuteEvents.Execute(choice.gameObject,Pointer(choice),ExecuteEvents.pointerEnterHandler);
                    yield return .15; Check(effect.DrawScale.y>1.01f,"Default choice hover has no motion");
                    Capture("default-tab-hover-"+i+"-"+suffix); yield return .15;
                    ExecuteEvents.Execute(choice.gameObject,Pointer(choice),ExecuteEvents.pointerExitHandler);
                    ExecuteEvents.Execute(choice.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.deselectHandler);
                    yield return .3; Reset(effect,"Default choice did not settle"); Stable(bounds,choice);
                    for(int repeat=0;repeat<5;repeat++) Click(choice);
                    ExecuteEvents.Execute(choice.gameObject,Pointer(choice),ExecuteEvents.pointerDownHandler);
                    yield return .15;
                    Check(effect.DrawScale.y<.99f,"Default choice press has no feedback");
                    ExecuteEvents.Execute(choice.gameObject,Pointer(choice),ExecuteEvents.pointerExitHandler);
                    yield return .3; Reset(effect,"Pointer exit left choice pressed");
                    effect.SendMessage("OnApplicationFocus",false,SendMessageOptions.RequireReceiver);
                    Reset(effect,"Focus loss did not reset choice"); Stable(bounds,choice);
                    choice.interactable=false; yield return .2;
                    Check(!choice.IsInteractable(),"Disabled choice accepts input");
                    choice.interactable=true;
                    EventSystem.current.SetSelectedGameObject(choice.gameObject);
                    ExecuteEvents.Execute(choice.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.submitHandler);
                    yield return .2;
                    Click(panel.close); yield return .2;
                    Reset(effect,"Closing Settings retained button motion");
                    Check(nav.ShowPage(MainMenuPage.Tasks),"Open default task tab"); yield return .2;
                    Check(nav.taskSystem.CurrentTab==(TaskTab)i,"Entering Tasks ignored selected default");
                    Check(nav.ShowPage(MainMenuPage.Dashboard),"Return Dashboard"); yield return .2;
                    Click(launcher.GetComponent<Button>()); yield return .2;
                }
            }
            Click(panel.close); yield return .2;
        }
        if (!SessionState.GetBool(Flag + ".beforeDates", false))
        {
            foreach(var task in service.Query(TaskTab.Todo).Concat(service.Query(TaskTab.Daily)).ToArray())
                yield return Wait(service.DeleteAsync(task.task.id));
            Check(nav.ShowPage(MainMenuPage.Dashboard),"Show empty Dashboard"); yield return .2;
            var dashboard=UnityEngine.Object.FindFirstObjectByType<DashboardTasksUI>();
            var titles=dashboard.taskScroll.content.GetComponentsInChildren<TMP_Text>().Select(t=>t.text).ToArray();
            Check(titles.Contains("Daily Tasks") && titles.Contains("Today's Tasks") && !titles.Contains("Tomorrow") && !titles.Contains("No Date"),"Empty Dashboard retained optional date headings");
            checks.Add("Date boundaries, legacy/default preference, failed save/retry and reload; Todo grouping/count/search, Dashboard navigation and empty groups; three default tabs, real raycast clicks, keyboard submit, hover/press/exit/reset, repeated clicks, simulated focus loss, disabled/re-enabled and page close at both resolutions.");
        }
    }

    static IEnumerator CheckMute(SettingsPanelUI ui, GameDataManager manager, SettingsLauncher launcher, string suffix)
    {
        var audio = SettingsAudio.EnsureInstance();
        foreach (var muteButton in new[] { ui.soundMute, ui.musicMute })
        {
            bool isSound = muteButton == ui.soundMute;
            var slider = isSound ? ui.sound : ui.music;
            var other = isSound ? ui.music : ui.sound;
            var source = isSound ? audio.soundSource : audio.musicSource;
            float original = slider.value, otherVolume = other.value;
            Check(muteButton && muteButton.GetComponent<JuicyButton>(), "Mute button/feedback binding missing.");
            var feedback = muteButton.GetComponent<JuicyButton>();
            var bounds = Bounds((RectTransform)muteButton.transform);
            ExecuteEvents.Execute(muteButton.gameObject, Pointer(muteButton), ExecuteEvents.pointerEnterHandler);
            yield return .15;
            Check(feedback.DrawScale.y > 1.01f, "Mute hover feedback missing.");
            Capture((isSound ? "sound" : "music") + "-hover-" + suffix); yield return .1;
            ExecuteEvents.Execute(muteButton.gameObject, Pointer(muteButton), ExecuteEvents.pointerDownHandler);
            yield return .15;
            Check(feedback.DrawScale.y < .99f, "Mute press feedback missing.");
            Capture((isSound ? "sound" : "music") + "-press-" + suffix); yield return .1;
            ExecuteEvents.Execute(muteButton.gameObject, Pointer(muteButton), ExecuteEvents.pointerExitHandler);
            feedback.SendMessage("OnApplicationFocus", false);
            Reset(feedback, "Mute focus loss did not reset feedback.");
            Stable(bounds, muteButton);
            Click(muteButton);
            Check(slider.value == 0 && source.volume == 0 && other.value == otherVolume, "Mute did not silence only the selected channel.");
            yield return WaitSettings(ui);
            var mutedReload = ReadSettingsOnDisk(manager.SavePath);
            Check((isSound ? mutedReload.soundVolume : mutedReload.musicVolume) == 0, "Mute was not saved immediately.");
            Capture((isSound ? "sound" : "music") + "-muted-" + suffix); yield return .15;
            ui.Close(); ui.Open(launcher.gameObject);
            EventSystem.current.SetSelectedGameObject(muteButton.gameObject);
            ExecuteEvents.Execute(muteButton.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            Check(Mathf.Abs(slider.value - original) < .001f && Mathf.Abs(source.volume - original) < .001f, "Keyboard unmute/reopen did not restore the prior volume.");
            for (int repeat = 0; repeat < 4; repeat++) Click(muteButton);
            Check(Mathf.Abs(slider.value - original) < .001f && other.value == otherVolume, "Repeated mute toggles drifted or changed the other channel.");
            yield return .3;
        }

    }
    static IEnumerator RunMute()
    {
        var manager = GameDataManager.EnsureInstance();
        Check(Path.GetFullPath(manager.SavePath) == Path.GetFullPath(Folder + "/save.sqlite3"), "Mute checks require an isolated save.");
        UnityEngine.Object.FindFirstObjectByType<TutorialController>()?.Skip();
        yield return .2;
        var launcher = UnityEngine.Object.FindFirstObjectByType<SettingsLauncher>();
        foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720) })
        {
            string suffix = size.x + "x" + size.y;
            context = "Mute controls " + suffix;
            Resolution(size); yield return .5;
            Click(launcher.GetComponent<Button>()); yield return .2;
            var ui = UnityEngine.Object.FindFirstObjectByType<SettingsPanelUI>();
            ui.sound.value = .33f; ui.music.value = .25f;
            ui.soundCommit.Flush(); ui.musicCommit.Flush();
            Layout(ui, size); Capture("mute-before-" + suffix); yield return .15;
            CheckAudioCursors(ui, launcher);
            var muteChecks = CheckMute(ui, manager, launcher, suffix);
            while (muteChecks.MoveNext()) yield return muteChecks.Current;
            Layout(ui, size); Capture("mute-restored-" + suffix); yield return .15;
            Click(ui.close); yield return .2;
        }
    }

    static IEnumerator RunBackgroundMusic()
    {
        var manager = GameDataManager.EnsureInstance();
        Check(Path.GetFullPath(manager.SavePath) == Path.GetFullPath(Folder + "/save.sqlite3"), "Expected isolated save.");
        var service = manager.Service;
        UnityEngine.Object.FindFirstObjectByType<TutorialController>()?.Skip();
        yield return Wait(service.FlushAsync());
        var launcher = UnityEngine.Object.FindFirstObjectByType<SettingsLauncher>();
        bool before = SessionState.GetBool(Flag + ".backgroundMusicBefore", false);
        var legacy = JsonUtility.FromJson<AppSettings>("{\"musicVolume\":0.4}");
        Check(!legacy.playMusicInBackground && Mathf.Approximately(legacy.musicVolume, .4f),
            "Older settings default to pausing and preserve music volume.");

        foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720) })
        {
            string suffix = size.x + "x" + size.y;
            context = "Background music " + suffix;
            Resolution(size);
            yield return .5;
            if (before)
            {
                var canvas = launcher.GetComponentInParent<Canvas>().rootCanvas;
                var reference = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ReferencePath), canvas.transform);
                reference.SetActive(true);
                TaskUIBuilder.Stretch((RectTransform)reference.transform);
                var panel = (RectTransform)reference.transform.Find("Popup");
                panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
                panel.anchoredPosition = Vector2.zero;
                var canvasRect = ((RectTransform)canvas.transform).rect;
                panel.localScale = Vector3.one * Mathf.Min(1, (canvasRect.width - 100) / panel.rect.width,
                    (canvasRect.height - 140) / (panel.rect.height + 120));
                Capture("vendor-settings-reference-" + suffix);
                yield return .15;
                UnityEngine.Object.Destroy(reference);
                yield return .15;
            }

            Click(launcher.GetComponent<Button>());
            yield return .25;
            var ui = UnityEngine.Object.FindFirstObjectByType<SettingsPanelUI>();
            Check(ui && ui.CurrentView == "Settings", "Header opens Settings.");
            if (before)
            {
                Capture("settings-before-" + suffix);
                yield return .15;
                Click(ui.close);
                yield return .15;
                continue;
            }

            var binding = new SerializedObject(ui).FindProperty("pauseMusicWhenUnfocused");
            var toggle = (Toggle)binding.objectReferenceValue;
            Check(toggle && toggle.isOn && !service.Settings.playMusicInBackground, "Pause defaults to on.");
            var row = (RectTransform)toggle.transform.parent;
            var motion = ui.reduceMotion;
            var preload = (Toggle)new SerializedObject(ui).FindProperty("preloadPetWidget").objectReferenceValue;
            var motionRow = (RectTransform)motion.transform.parent;
            var label = row.GetComponentInChildren<TMP_Text>();
            var popup = ui.settingsPage.transform.Find("Popup");
            Layout(ui, size);
            Check(!preload.isOn && !legacy.preloadPetWidget, "Pet preload defaults off for new and older settings.");
            var modeRow = (RectTransform)popup.Find("PetWidgetMode");
            var modes = modeRow.GetComponentsInChildren<Button>();
            Check(modes.Length == 2 && !CompanionHost.Ensure().DesktopMode,
                "Isolated settings fixture starts with the legacy training window.");
            Click(modes[0]);
            yield return .25;
            Check(CompanionHost.Ensure().DesktopMode && !preload.gameObject.activeInHierarchy
                && !CompanionHost.Ensure().IsOpen && modes[1].FindSelectableOnDown() == ui.accountButton,
                "Desktop mode hides preload, skips its keyboard target and leaves the widget closed.");
            Capture("desktop-pet-" + suffix);
            yield return .15;
            Click(modes[1]);
            yield return .25;
            Check(!CompanionHost.Ensure().DesktopMode && preload.gameObject.activeInHierarchy,
                "Training mode restores the preload control.");
            var preloadRow = (RectTransform)preload.transform.parent;
            var preloadLabel = preloadRow.GetComponentInChildren<TMP_Text>();
            var preloadVisual = preload.GetComponent<SettingsToggleVisual>();
            var preloadBounds = Bounds((RectTransform)preload.transform);
            var updatesBounds = Bounds((RectTransform)popup.Find("AppUpdates"));
            var taskTabBounds = Bounds((RectTransform)popup.Find("DefaultTaskTab"));
            Check(!preloadLabel.isTextOverflowing && Bounds(modeRow).xMax < Bounds(preloadRow).xMin
                && Bounds(preloadRow).yMin > taskTabBounds.yMax && updatesBounds.yMin > Bounds(preloadRow).yMax,
                "Widget modes and preload share the row below Updates and above task defaults.");
            Check(Bounds((RectTransform)ui.exportBackup.transform).yMin > updatesBounds.yMax
                && taskTabBounds.yMin > Bounds((RectTransform)popup.Find("DashboardRanking")).yMax,
                "Updates follows backup actions and task defaults precede dashboard settings.");
            Click(preload);
            yield return WaitSettings(ui);
            Check(preload.isOn && ReadSettingsOnDisk(manager.SavePath).preloadPetWidget, "Pet preload click persists.");
            yield return .3;
            Check(Mathf.Abs(preloadVisual.handle.anchoredPosition.x - preloadVisual.travel) < .5f,
                "Preload switch settles in the on position.");
            Stable(preloadBounds, preload);
            Capture("pet-preload-on-" + suffix);
            yield return .15;
            EventSystem.current.SetSelectedGameObject(preload.gameObject);
            ExecuteEvents.Execute(preload.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return WaitSettings(ui);
            Check(!preload.isOn && !ReadSettingsOnDisk(manager.SavePath).preloadPetWidget, "Pet preload keyboard submit persists off.");
            for (int i = 0; i < 4; i++) Click(preload);
            yield return WaitSettings(ui);
            yield return .3;
            Check(!preload.isOn && !ReadSettingsOnDisk(manager.SavePath).preloadPetWidget
                && Mathf.Abs(preloadVisual.handle.anchoredPosition.x + preloadVisual.travel) < .5f,
                "Rapid preload toggles settle off without moving the hit area.");
            Stable(preloadBounds, preload);
            var leftRows = new[] { "Alarm_Group(Clone)", "Sound_Group(Clone)", "Music_Group(Clone)", "ReduceMotion", row.name, modeRow.name }
                .Select(name => Bounds((RectTransform)popup.Find(name))).ToArray();
            for (int i = 1; i < leftRows.Length; i++)
                Check(Mathf.Abs(leftRows[i].xMin - leftRows[0].xMin) < 1 && leftRows[i - 1].yMin > leftRows[i].yMax,
                    "Audio and preference controls share one aligned left column.");
            Check(label.text == "Pause music when unfocused" && !label.isTextOverflowing
                && !Bounds(motionRow).Overlaps(Bounds(ui.musicValue.rectTransform))
                && !Bounds(row).Overlaps(Bounds((RectTransform)popup.Find("DashboardRanking"))),
                "Both switches clear the music percentage label and the ranking.");
            Check(toggle.FindSelectableOnUp() == motion && motion.FindSelectableOnDown() == toggle
                && toggle.FindSelectableOnDown() == modes[0] && modes[0].FindSelectableOnDown() == modes[1]
                && modes[1].FindSelectableOnDown() == preload && preload.FindSelectableOnDown() == ui.accountButton,
                "Keyboard navigation follows the preference switches before the management actions.");
            var visual = toggle.GetComponent<SettingsToggleVisual>();
            var bounds = Bounds((RectTransform)toggle.transform);
            var motionBounds = Bounds((RectTransform)motion.transform);
            Click(motion);
            yield return WaitSettings(ui);
            Check(motion.isOn && service.Settings.reduceMotion && toggle.isOn, "Moved Reduce motion switch still saves on click.");
            EventSystem.current.SetSelectedGameObject(motion.gameObject);
            ExecuteEvents.Execute(motion.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return WaitSettings(ui);
            Check(!motion.isOn && !service.Settings.reduceMotion && toggle.isOn, "Keyboard submit restores Reduce motion independently of music.");
            Stable(motionBounds, motion);
            var audio = SettingsAudio.Instance;
            void Focus(bool focused) => audio.SendMessage("OnApplicationFocus", focused, SendMessageOptions.RequireReceiver);
            Focus(true);
            yield return .3;
            Focus(false);
            Check(!audio.musicSource.isPlaying, "Default switch pauses BGM on focus loss.");
            Capture("settings-pause-on-" + suffix);
            yield return .15;

            float volume = service.Settings.musicVolume;
            float priorTimeScale = Time.timeScale;
            Time.timeScale = 0;
            Click(toggle);
            yield return .04;
            Capture("switch-moving-" + suffix);
            yield return WaitSettings(ui);
            yield return .4;
            Time.timeScale = priorTimeScale;
            Check(!toggle.isOn && service.Settings.playMusicInBackground && audio.musicSource.isPlaying
                && audio.musicSource.volume == volume && ReadSettingsOnDisk(manager.SavePath).playMusicInBackground,
                "Turning pause off resumes background BGM and persists the choice without changing volume.");
            Check(Mathf.Abs(visual.handle.anchoredPosition.x + visual.travel) < .5f, "Switch settles using unscaled time.");
            Stable(bounds, toggle);
            Capture("settings-pause-off-" + suffix);
            yield return .15;
            Focus(true);
            Focus(false);
            Check(audio.musicSource.isPlaying, "BGM keeps playing on subsequent focus loss.");

            ui.Close();
            ui.Open(launcher.gameObject);
            Check(!toggle.isOn, "Reopening Settings reads the saved switch state.");
            EventSystem.current.SetSelectedGameObject(toggle.gameObject);
            toggle.interactable = false;
            ExecuteEvents.Execute(toggle.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            Check(!toggle.isOn, "Disabled switch rejects keyboard submit.");
            Capture("switch-disabled-" + suffix);
            yield return .15;
            toggle.interactable = true;
            using (TaskCalendarPlayVerification.FailSqliteWrites())
            {
                ExecuteEvents.Execute(toggle.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
                var failed = ui.FlushPendingSettingsAsync();
                foreach (var delay in SqlitePlayVerificationSupport.Wait(failed)) yield return delay;
                Check(!failed.Result && !toggle.isOn && audio.musicSource.isPlaying && !string.IsNullOrEmpty(ui.settingsStatus.text),
                    "Failed write restores committed control and playback, with an error.");
            }
            ExecuteEvents.Execute(toggle.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return WaitSettings(ui);
            Check(toggle.isOn && !audio.musicSource.isPlaying && !ReadSettingsOnDisk(manager.SavePath).playMusicInBackground,
                "Keyboard retry restores foreground-only playback and commits.");
            for (int i = 0; i < 4; i++) Click(toggle);
            yield return WaitSettings(ui);
            yield return .3;
            Check(toggle.isOn && !service.Settings.playMusicInBackground && !audio.musicSource.isPlaying,
                "Rapid repeated toggles settle on the final selection.");
            Stable(bounds, toggle);
            Focus(Application.isFocused);
            Backdrop(ui);
            Check(!ui.gameObject.activeSelf && EventSystem.current.currentSelectedGameObject == launcher.gameObject,
                "Backdrop dismisses Settings and restores opener focus.");
            checks.Add("Background music persistence, rollback, playback, layout, navigation and input checks passed at " + suffix + ".");
        }
    }

    static void CheckAudioCursors(SettingsPanelUI ui, SettingsLauncher launcher)
    {
        var cursor = UnityEngine.Object.FindFirstObjectByType<AppCursor>();
        Check(cursor, "Shared application cursor is missing.");
        var query = typeof(AppCursor).GetMethod("IsOverControl", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(query != null, "Cursor hit query is missing.");
        bool Hover(Vector2 point) => (bool)query.Invoke(cursor, new object[] { point });
        foreach (var control in new Selectable[] { ui.soundMute, ui.musicMute, ui.sound, ui.music, ui.notifications, ui.close })
        {
            var point = Bounds((RectTransform)control.transform).center;
            Check(Hover(point), "Interactable control did not select the hover cursor: " + control.name);
            control.interactable = false;
            try { Check(!Hover(point), "Disabled control still selected the hover cursor: " + control.name); }
            finally { control.interactable = true; }
            Check(Hover(point), "Re-enabled control did not restore the hover cursor.");
            if (control is Slider slider)
            {
                var handle = Bounds(slider.handleRect).center;
                Check(Hover(handle), "Slider handle did not select the hover cursor.");
                var pointer = Pointer(slider); pointer.position = handle;
                ExecuteEvents.Execute(slider.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                Check(Hover(handle), "Held slider lost the hover cursor.");
                ExecuteEvents.Execute(slider.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            }
        }
        Check(!Hover(Bounds((RectTransform)ui.settingsStatus.transform).center), "Noninteractive text selected the hover cursor.");
        // The backdrop is itself a dismiss button and legitimately uses a hand.
        // It must remain the input owner rather than exposing the gear beneath it.
        Check(Hit(Bounds((RectTransform)launcher.transform).center) != launcher.gameObject, "Modal exposed the gear beneath it.");
        checks.Add("Cursor raycasts: Sound/Music icon, track and handle; held slider, disabled/re-enabled controls, ordinary buttons/toggle, noninteractive text and modal occlusion passed at " + Screen.width + "x" + Screen.height + ". OS cursor appearance requires manual inspection.");
    }

    static IEnumerator Run()
    {
        UnityEngine.Object.FindFirstObjectByType<TutorialController>()?.Skip();
        yield return .2;
        var nav = UnityEngine.Object.FindFirstObjectByType<MainMenuNavigation>();
        var launcher = UnityEngine.Object.FindFirstObjectByType<SettingsLauncher>();
        Check(nav && nav.taskSystem && launcher && EventSystem.current, "CharacterHome Settings/navigation bindings missing.");
        var manager = GameDataManager.EnsureInstance(); var service = manager.Service;
        Check(Path.GetFullPath(manager.SavePath) == Path.GetFullPath(Folder + "/save.sqlite3") && service.TaskSnapshot.tasks.Count == 0, "Run is not using its fresh isolated save.");
        // These settings cases exercise unlocked ranking and Focus controls.
        // A fresh Lv.1 fixture correctly rejects both under the product rules.
        yield return Wait(SetFixtureExperience(manager,550));
        Check(service.CanAccess(ProgressionFeature.Leaderboard), "Ranking fixture must satisfy the existing Lv.5 gate.");
        var account = AccountController.EnsureInstance();
        var originalConfig = account.configuration;
        var blankConfig = ScriptableObject.CreateInstance<AccountConnectionConfig>();
        account.configuration = blankConfig;
        GameObject reference = null;
        try
        {
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720) })
            {
                string suffix = size.x + "x" + size.y;
                context = suffix + " baseline/reference";
                Resolution(size); Check(nav.ShowPage(MainMenuPage.Dashboard), "Cannot open Dashboard."); yield return 1;
                Capture("baseline-" + suffix); yield return .15;
                var canvas = launcher.GetComponentInParent<Canvas>().rootCanvas;
                reference = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ReferencePath), canvas.transform);
                reference.name = "VerificationOnly_VendorSettings"; reference.SetActive(true);
                TaskUIBuilder.Stretch((RectTransform)reference.transform); reference.transform.SetAsLastSibling();
                var referencePanel = (RectTransform)reference.transform.Find("Popup");
                referencePanel.anchorMin = referencePanel.anchorMax = referencePanel.pivot = new Vector2(.5f, .5f);
                referencePanel.anchoredPosition = Vector2.zero;
                var canvasRect = ((RectTransform)canvas.transform).rect;
                float fit = Mathf.Min(1, (canvasRect.width - 100) / referencePanel.rect.width, (canvasRect.height - 140) / (referencePanel.rect.height + 120));
                referencePanel.localScale = Vector3.one * fit;
                yield return .3; Capture("vendor-settings-reference-" + suffix); yield return .15;
                UnityEngine.Object.Destroy(reference); reference = null; yield return .1;
                Click(launcher.GetComponent<Button>()); yield return .25;
                var ui = UnityEngine.Object.FindFirstObjectByType<SettingsPanelUI>();
                Check(ui && ui.CurrentView == "Settings", "Header did not open Settings.");
                Layout(ui, size); Check(Hit(Bounds((RectTransform)launcher.transform).center) != launcher.gameObject, "Modal leaves the header gear clickable behind it.");
                Capture("settings-" + suffix); yield return .15;

                context = suffix + " Dashboard ranking preference";
                var preview = nav.pages[0].GetComponentInChildren<DashboardLeaderboardUI>();
                var rankingSource = new RankingFixture(); preview.SetSource(rankingSource);
                foreach (LeaderboardKind kind in Enum.GetValues(typeof(LeaderboardKind)))
                {
                    var choice = ui.dashboardRankings[(int)kind];
                    Click(choice); yield return .2;
                    Check(service.Settings.DashboardRanking == kind && ReadSettingsOnDisk(manager.SavePath).DashboardRanking == kind, "Ranking preference was not committed/reloaded: " + kind);
                    Check(preview.CurrentKind == kind && rankingSource.last == kind && preview.rows.All(row => row.gameObject.activeSelf), "Dashboard did not load chosen ranking: " + kind);
                    Check(ui.dashboardRankings.Count(button => ((Image)button.targetGraphic).sprite == ui.rankingSelected) == 1, "Ranking choices are not mutually exclusive");
                    Check(preview.rows[0].score.text == LeaderboardQuery.Display(RankingFixture.Row, kind) && preview.rows[0].metricIcon.sprite == preview.rows[0].metricIcons[(int)kind], "Ranking score/icon uses wrong category");
                    Check(preview.title.text.Contains(kind == LeaderboardKind.FocusMinutes ? "Focus" : LeaderboardQuery.Title(kind)), "Dashboard heading uses wrong category");
                    Layout(ui, size);
                    var effect = choice.GetComponent<JuicyButton>(); var choiceBounds = Bounds((RectTransform)choice.transform);
                    var choicePointer = Pointer(choice); effect.OnPointerEnter(choicePointer); yield return .18;
                    Check(effect.DrawScale.y > 1.01f, "Ranking choice hover did not animate");
                    for (int press = 0; press < 6; press++) { effect.OnPointerDown(choicePointer); effect.OnPointerUp(choicePointer); }
                    effect.OnPointerDown(choicePointer); yield return .1; effect.OnPointerExit(choicePointer); effect.OnDeselect(new BaseEventData(EventSystem.current));
                    choice.interactable = false; yield return .3; choice.interactable = true; yield return .3;
                    Reset(effect, "Ranking feedback did not reset"); Stable(choiceBounds, choice);
                    EventSystem.current.SetSelectedGameObject(choice.gameObject);
                    int loads = rankingSource.loads; ExecuteEvents.Execute(choice.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler); yield return .2;
                    Check(rankingSource.loads == loads, "Submitting the selected preference duplicated a ranking load");
                    Capture("ranking-" + kind + "-" + suffix); yield return .15;
                }
                ui.Close(); yield return .2;
                Capture("dashboard-ranking-chests-" + suffix); yield return .15;
                Click(preview.viewAll); yield return .2;
                Check(nav.CurrentPage == MainMenuPage.Leaderboard && preview.fullPanel.CurrentKind == LeaderboardKind.ChestsOpened, "View All did not follow Dashboard preference");
                nav.ShowPage(MainMenuPage.Dashboard); yield return .2;
                Click(launcher.GetComponent<Button>()); yield return .2;
                Check(((Image)ui.dashboardRankings[(int)LeaderboardKind.ChestsOpened].targetGraphic).sprite == ui.rankingSelected, "Reopening Settings lost selection");
                // A late callback from a cancelled category must not replace the new one.
                rankingSource.hold = true;
                Click(ui.dashboardRankings[0]); yield return .15; var late = rankingSource.pending;
                rankingSource.hold = false; Click(ui.dashboardRankings[2]); yield return .2;
                late?.Invoke(RankingFixture.Result(LeaderboardKind.BossStage));
                Check(preview.CurrentKind == LeaderboardKind.FocusMinutes && preview.rows[0].score.text == LeaderboardQuery.Display(RankingFixture.Row, LeaderboardKind.FocusMinutes), "Cancelled category overwrote the selected ranking");
                checks.Add("PASS " + suffix + ": five exclusive Dashboard ranking choices, local save/reload, heading/score/icon refresh, View All routing, reopen, duplicate submit, cancelled response rejection and shared button feedback.");
                preview.SetSource(null);

                context = suffix + " Dashboard component switches";
                var display = nav.pages[0].GetComponent<DashboardVisibilityUI>();
                var componentSwitches = new[] { ui.showDashboardTasks, ui.showDashboardDailyRewards, ui.showDashboardFocus, ui.showDashboardRanking, ui.showDashboardCharacter };
                var componentCards = new[] { display.tasks, display.dailyRewards, display.focus, display.ranking, display.character };
                for (int component = 0; component < componentSwitches.Length; component++)
                {
                    var control = componentSwitches[component];var componentVisual = control.GetComponent<SettingsToggleVisual>();
                    var hit = Bounds((RectTransform)control.transform);
                    int commits = 0; Action countCommit = () => commits++;service.Changed += countCommit;
                    Click(control);yield return .04;
                    Check(!control.isOn && !componentCards[component].activeSelf && commits == 1, "Visibility switch did not hide exactly once: " + component);
                    Capture("component-switch-moving-" + component + "-" + suffix);yield return .3;
                    Check(Mathf.Abs(componentVisual.handle.anchoredPosition.x + componentVisual.travel) < .5f, "Visibility switch did not settle");
                    Check(componentVisual.handle.GetComponent<Image>().color.b>componentVisual.handle.GetComponent<Image>().color.r,"Switch off handle is not blue");
                    Stable(hit, control);
                    control.interactable = false;ExecuteEvents.Execute(control.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);yield return .1;
                    Check(!control.isOn && commits == 1, "Disabled visibility switch changed settings");control.interactable = true;
                    EventSystem.current.SetSelectedGameObject(control.gameObject);
                    ExecuteEvents.Execute(control.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);yield return .3;
                    Check(control.isOn && componentCards[component].activeSelf && commits == 2, "Keyboard submit failed to show component");
                    Check(componentVisual.handle.GetComponent<Image>().color.b>componentVisual.handle.GetComponent<Image>().color.r,"Switch on handle is not blue");
                    for (int repeat = 0; repeat < 6; repeat++) Click(control);
                    yield return .3;Stable(hit,control);Check(control.isOn && componentCards[component].activeSelf,"Repeated input lost component state");
                    service.Changed -= countCommit;
                }
                var focusController = FocusRunner.EnsureInstance().Controller;
                var focusStart = focusController.StartAsync(); foreach(var wait in SqlitePlayVerificationSupport.Wait(focusStart)) yield return wait; Check(focusStart.Result,"Could not start isolated Focus for visibility check");
                Click(ui.showDashboardFocus);yield return .2;
                Check(focusController.Phase == FocusPhase.Focusing && !display.focus.activeSelf, "Hiding Focus interrupted its session");
                var focusCancel = focusController.CancelAsync(); foreach(var wait in SqlitePlayVerificationSupport.Wait(focusCancel)) yield return wait; Check(focusCancel.Result,"Could not cancel isolated Focus"); Click(ui.showDashboardFocus);yield return .2;
                Click(ui.showDashboardRanking);Click(ui.dashboardRankings[3]);yield return .2;
                ui.Close();Click(launcher.GetComponent<Button>());yield return .2;
                Check(!ui.showDashboardRanking.isOn && !display.ranking.activeSelf && service.Settings.DashboardRanking==LeaderboardKind.Power,"Closing/reopening lost hidden ranking/preference");
                Click(ui.showDashboardRanking);yield return .2;
                Check(preview.CurrentKind==LeaderboardKind.Power,"Showing ranking did not restore chosen category");
                Click(ui.dashboardRankings[2]);yield return .2;
                Layout(ui,size);Capture("dashboard-components-settings-"+suffix);yield return .15;
                checks.Add("PASS " + suffix + ": five independent Dashboard switches, blue on/off handles, exactly-once saves, pointer/keyboard/disabled/repeated-input motion, reopen, hidden ranking preference and uninterrupted Focus.");

                context = suffix + " controls/motion";
                var feedback = ui.accountButton.GetComponent<JuicyButton>();
                Check(feedback && feedback.enabled && ui.accountButton.GetComponents<JuicyButton>().Length == 1, "Account button does not reuse one shared feedback owner.");
                var originalHit = Bounds((RectTransform)ui.accountButton.transform);
                var pointer = Pointer(ui.accountButton); EventSystem.current.SetSelectedGameObject(null);
                Time.timeScale = 0;
                ExecuteEvents.Execute(ui.accountButton.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                foreach (float delay in new[] { .04f, .12f, .25f })
                {
                    yield return delay; Stable(originalHit, ui.accountButton);
                    Capture("button-hover-" + delay.ToString("0.00", CultureInfo.InvariantCulture) + "-" + suffix); yield return .05;
                }
                Check(feedback.DrawScale.y > 1.005f, "Button hover did not animate with timeScale zero.");
                ExecuteEvents.Execute(ui.accountButton.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                yield return .25; Check(feedback.DrawScale.y < .98f, "Button press feedback missing."); Stable(originalHit, ui.accountButton);
                Capture("button-pressed-" + suffix); yield return .1;
                ExecuteEvents.Execute(ui.accountButton.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(ui.accountButton.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                yield return .6; Reset(feedback, "Button failed to settle after release/exit.");
                ui.accountButton.interactable = false;
                ExecuteEvents.Execute(ui.accountButton.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(ui.accountButton.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                yield return .2; Check(ui.CurrentView == "Settings", "Disabled button navigated."); Reset(feedback, "Disabled button retained feedback.");
                ui.accountButton.interactable = true;
                ExecuteEvents.Execute(ui.accountButton.gameObject, pointer, ExecuteEvents.pointerEnterHandler); yield return .2;
                feedback.SendMessage("OnApplicationFocus", false, SendMessageOptions.RequireReceiver); Reset(feedback, "Simulated focus loss retained feedback.");
                Time.timeScale = 1;

                var toggleVisual = ui.notifications.GetComponent<SettingsToggleVisual>();
                Check(toggleVisual && toggleVisual.handle, "Notification switch visual missing.");
                bool previousNotifications = service.Settings.notificationsEnabled;
                var toggleBounds = Bounds((RectTransform)ui.notifications.transform);
                Click(ui.notifications);
                yield return .04; Capture("notification-moving-" + suffix); yield return .12;
                Check(service.Settings.notificationsEnabled != previousNotifications, "Notification toggle did not commit.");
                yield return .3;
                Check(Mathf.Abs(toggleVisual.handle.anchoredPosition.x - (ui.notifications.isOn ? toggleVisual.travel : -toggleVisual.travel)) < .5f, "Notification handle did not settle.");
                Stable(toggleBounds, ui.notifications); Capture("notification-settled-" + suffix); yield return .1;

                var audio = SettingsAudio.EnsureInstance(); Check(audio && audio.soundSource && audio.musicSource, "Settings audio sources missing.");
                float beforeVolume = service.Settings.soundVolume;
                var sliderPointer = Pointer(ui.sound);
                ExecuteEvents.Execute(ui.sound.gameObject, sliderPointer, ExecuteEvents.pointerDownHandler);
                ui.sound.value = .23f;
                yield return .1;
                Check(Mathf.Abs(service.Settings.soundVolume - beforeVolume) < .001f && Mathf.Abs(audio.soundSource.volume - .23f) < .001f, "Slider did not preview without committing during drag.");
                int volumeCommits = 0; Action countedCommit = () => volumeCommits++;
                service.Changed += countedCommit;
                try
                {
                    for (int i = 0; i < 4; i++) ExecuteEvents.Execute(ui.sound.gameObject, sliderPointer, ExecuteEvents.pointerUpHandler);
                    yield return WaitSettings(ui);
                }
                finally { service.Changed -= countedCommit; }
                yield return WaitSettings(ui);
                Check(Mathf.Abs(service.Settings.soundVolume - .23f) < .001f, "Slider pointer release did not commit.");
                Check(volumeCommits == 1, "Repeated slider release duplicated the settings commit.");
                ui.sound.value = 0;
                ExecuteEvents.Execute(ui.sound.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.deselectHandler);
                var soundVisual = ui.sound.GetComponent<SettingsSliderVisual>();
                Check(audio.soundSource.volume == 0 && soundVisual && !soundVisual.fill.enabled && soundVisual.handle.sprite == soundVisual.mutedHandle, "Muted slider audio/artwork state did not update.");
                ui.sound.value = .23f;
                ExecuteEvents.Execute(ui.sound.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.deselectHandler);
                ui.music.value = .41f;
                ExecuteEvents.Execute(ui.music.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.deselectHandler);
                yield return WaitSettings(ui);
                Check(Mathf.Abs(service.Settings.musicVolume - .41f) < .001f && Mathf.Abs(audio.musicSource.volume - .41f) < .001f, "Keyboard/deselect volume commit failed.");
                var reloaded = ReadSettingsOnDisk(manager.SavePath);
                Check(Mathf.Abs(reloaded.soundVolume - .23f) < .001f && Mathf.Abs(reloaded.musicVolume - .41f) < .001f, "Settings controls did not persist through disk reload.");

                var muteChecks = CheckMute(ui, manager, launcher, suffix);
                while (muteChecks.MoveNext()) yield return muteChecks.Current;

                EventSystem.current.SetSelectedGameObject(ui.tagsButton.gameObject);
                ExecuteEvents.Execute(ui.tagsButton.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
                yield return .3; Check(ui.CurrentView == "Tags" && EventSystem.current.currentSelectedGameObject == ui.addTag.gameObject, "Keyboard submit did not route/focus Tag Manage.");
                Layout(ui, size); Capture("tags-" + suffix); yield return .15;
                var firstTag = service.TagCatalog.First();
                var firstRow = ui.tagList.GetComponentsInChildren<SettingsTagRow>().Single(row => row.name == "Tag_" + firstTag.id);
                Click(firstRow.edit); yield return .2;
                Layout(ui, size); Capture("tag-editor-" + suffix); yield return .15;
                int oldCount = service.TagCatalog.Count;
                ui.tagName.text = " "; Click(ui.saveTag);
                yield return SqlitePlayVerificationSupport.Ui(service);
                Check(ui.CurrentView == "TagEditor" && !string.IsNullOrEmpty(ui.tagError.text) && service.TagCatalog.Count == oldCount, "Invalid tag name did not preserve the editor/catalog.");
                Capture("tag-error-" + suffix); yield return .1;
                Click(ui.tagCancel); yield return .1;
                Backdrop(ui); yield return .1; Check(ui.CurrentView == "Settings", "Tag backdrop did not return to Settings.");
                Click(ui.accountButton); yield return .2;
                Check(!account.State.configured && !ui.googleSignIn.interactable && !ui.upload.interactable && !string.IsNullOrEmpty(ui.accountStatus.text), "Missing configuration was not shown without enabling sign-in/upload.");
                Layout(ui, size); Capture("account-unconfigured-" + suffix); yield return .15;
                // Visual-only identity fixture: configuration remains blank, so no HTTP or credential write can occur.
                var identityFields = new[] { "uid", "refreshToken", "email", "conflict", "comparison" }.Select(name => typeof(AccountController).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)).ToArray();
                var previousIdentity = identityFields.Select(field => field.GetValue(account)).ToArray();
                try
                {
                    object[] visualIdentity = { "visual-fixture", "unused-fixture", "Fixture account", true, "Published statistics differ. Choose the record to keep." };
                    for(int field=0;field<identityFields.Length;field++)identityFields[field].SetValue(account,visualIdentity[field]);
                    ui.OpenAccount();yield return .2;
                    Check(ui.signOut.gameObject.activeSelf && ui.retryUpload.gameObject.activeSelf && ui.replaceStatistics.gameObject.activeSelf,"Account visual controls missing");
                    ui.upload.SetIsOnWithoutNotify(true);yield return .2;Layout(ui,size);Capture("account-blue-on-"+suffix);yield return .15;
                    var uploadVisual=ui.upload.GetComponent<SettingsToggleVisual>();
                    Check(uploadVisual.handle.GetComponent<Image>().color.b>uploadVisual.handle.GetComponent<Image>().color.r,"Account on handle is not blue");
                    ui.upload.SetIsOnWithoutNotify(false);yield return .2;Capture("account-blue-off-"+suffix);yield return .15;
                    Check(uploadVisual.handle.GetComponent<Image>().color.b>uploadVisual.handle.GetComponent<Image>().color.r,"Account off handle is not blue");
                }
                finally
                {
                    for(int field=0;field<identityFields.Length;field++)identityFields[field].SetValue(account,previousIdentity[field]);
                    ui.OpenAccount();
                }
                Click(ui.accountBack); yield return .1;
                for (int i = 0; i < 3; i++) ExecuteEvents.Execute(ui.tagsButton.gameObject, Pointer(ui.tagsButton), ExecuteEvents.pointerClickHandler);
                yield return .2;
                Check(ui.tagList.GetComponentsInChildren<SettingsTagRow>().Length == service.TagCatalog.Count, "Rapid navigation duplicated tag rows.");
                Check(UnityEngine.Object.FindObjectsByType<SettingsPanelUI>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "Opening Settings duplicated modal instances.");
                Backdrop(ui); yield return .1; Backdrop(ui); yield return .1;
                Check(!ui.gameObject.activeSelf && EventSystem.current.currentSelectedGameObject == launcher.gameObject, "Backdrop close failed to restore header focus.");
                Reset(feedback, "Page closure retained button feedback.");

                context = suffix + " stable tag IDs and unsaved draft";
                var savedTask = service.UpsertAsync(new QuestTask { title = "Saved task " + suffix, tagIds = new List<string> { firstTag.id } }, null); yield return Wait(savedTask); var taskId = savedTask.Result.Value;
                var unrelatedTask = service.UpsertAsync(new QuestTask { title = "Unrelated task " + suffix }, null); yield return Wait(unrelatedTask); var unrelatedId = unrelatedTask.Result.Value;
                Check(nav.ShowPage(MainMenuPage.Tasks), "Cannot open Tasks."); yield return .5;
                var tasks = nav.taskSystem; tasks.SelectTab(TaskTab.Todo); yield return .1;
                Click(tasks.filterButton); yield return .1;
                var taskModal = canvas.GetComponentInChildren<TaskFilterDialog>();
                Check(taskModal && taskModal.gameObject.activeInHierarchy, "Task filter modal did not open.");
                Click(taskModal.tagsTab); yield return .1;
                var tagFilter = taskModal.tagContent.GetComponentsInChildren<Toggle>().Single(toggle => toggle.name == "Tag_" + firstTag.id);
                Click(tagFilter);
                Click(taskModal.apply); yield return .1;
                Check(tasks.listContent.GetComponentsInChildren<Button>().Any(button => button.name == "Task_" + taskId)
                    && !tasks.listContent.GetComponentsInChildren<Button>().Any(button => button.name == "Task_" + unrelatedId), "Selected ID filter did not isolate the tagged task.");
                tasks.SelectTask(taskId); yield return .1;
                Click(tasks.detailsRoot.Find("Button/Edit Button").GetComponentInChildren<Button>()); yield return .2;
                var editor = tasks.editor;
                editor.taskTitle.text = "Unsaved draft " + suffix;
                editor.formScroll.verticalNormalizedPosition = 0; yield return .2;
                Click(editor.addSubtask); yield return .3;
                int blankRows = editor.subtaskContent.GetComponentsInChildren<TMP_InputField>().Count(field => field.text == "");
                Check(blankRows > 0, "Blank unsaved subtask fixture missing.");
                Click(launcher.GetComponent<Button>()); yield return .1; Click(ui.tagsButton); yield return .1;
                firstRow = ui.tagList.GetComponentsInChildren<SettingsTagRow>().Single(row => row.name == "Tag_" + firstTag.id);
                Click(firstRow.edit); yield return .1;
                string renamed = "Updated " + suffix;
                ui.tagName.text = renamed; Click(ui.colorButtons[1]); Click(ui.saveTag); yield return .2;
                var draft = editor.ReadDraft(out _);
                Check(draft.title == "Unsaved draft " + suffix && draft.tagIds.SequenceEqual(new[] { firstTag.id })
                    && editor.subtaskContent.GetComponentsInChildren<TMP_InputField>().Count(field => field.text == "") == blankRows, "Tag edit lost task draft identity/content/blank rows.");
                Check(service.Query(TaskTab.Todo, renamed, null, new[] { firstTag.id }).Any(view => view.task.id == taskId), "Rename broke lookup by the retained tag ID.");
                Check(tasks.listContent.GetComponentsInChildren<Button>().Any(button => button.name == "Task_" + taskId)
                    && !tasks.listContent.GetComponentsInChildren<Button>().Any(button => button.name == "Task_" + unrelatedId), "Renaming lost the active ID filter.");
                var chip = editor.tagContent.GetComponentsInChildren<TMP_Text>().Single(text => text.text == renamed + " \u00d7");
                Check(chip.GetComponentInParent<Image>().color == TagColors.Background(TagColors.Palette[1]), "Unsaved draft chip did not update its color.");
                Click(ui.tagsBack); yield return .1; Click(ui.close); yield return .1;
                editor.formScroll.verticalNormalizedPosition = 1; yield return .2;
                Capture("task-editor-renamed-color-" + suffix); yield return .15;
                Click(launcher.GetComponent<Button>()); yield return .1; Click(ui.tagsButton); yield return .1;
                firstRow = ui.tagList.GetComponentsInChildren<SettingsTagRow>().Single(row => row.name == "Tag_" + firstTag.id);
                Click(firstRow.delete); yield return .1;
                Check(ui.CurrentView == "Confirm", "Tag delete skipped confirmation.");
                Click(ui.cancelDelete); yield return .1;
                Check(service.TagCatalog.Any(tag => tag.id == firstTag.id), "Cancelling delete removed the tag.");
                firstRow = ui.tagList.GetComponentsInChildren<SettingsTagRow>().Single(row => row.name == "Tag_" + firstTag.id);
                Click(firstRow.delete); yield return .1; Click(ui.confirmDelete); yield return .2;
                Check(service.TaskSnapshot.tasks.Any(task => task.id == taskId) && !service.TaskSnapshot.tasks.Single(task => task.id == taskId).tagIds.Contains(firstTag.id)
                    && editor.ReadDraft(out _).tagIds.Count == 0 && editor.taskTitle.text == "Unsaved draft " + suffix, "Tag deletion removed the task or damaged the unsaved draft.");
                Click(ui.tagsBack); yield return .1; Click(ui.close); yield return .1;
                tasks.CancelDraft(); yield return Wait(service.DeleteAsync(taskId)); yield return Wait(service.DeleteAsync(unrelatedId));
                checks.Add("PASS " + suffix + ": raycasts, modal focus/close, real pointer/keyboard controls, motion/reset, slider preview/commit/reload, tag validation, stable-ID filter/draft rename/recolor/delete, account missing configuration.");
            }
            context = "empty tag state";
            Click(launcher.GetComponent<Button>()); yield return .1;
            var panel = UnityEngine.Object.FindFirstObjectByType<SettingsPanelUI>(); Click(panel.tagsButton); yield return .1;
            foreach (var tag in service.TagCatalog.ToArray()) yield return Wait(service.DeleteTagAsync(tag.id));
            yield return .2; Check(panel.emptyTags.gameObject.activeSelf && panel.tagList.GetComponentsInChildren<SettingsTagRow>().Length == 0, "Empty tag state missing.");
            Capture("tags-empty-1280x720"); yield return .15;
            Click(panel.addTag); yield return .1; panel.tagName.text = "New tag"; Click(panel.colorButtons[4]); Click(panel.saveTag); yield return .2;
            Check(service.TagCatalog.Count == 1 && service.TagCatalog[0].colorHex == TagColors.Palette[4], "New colored tag could not be created from empty state.");
            Click(panel.tagsBack); yield return .1; Click(panel.close); yield return .1;
            checks.Add("PASS: empty tag catalog and adding a new colored tag; all verification state stayed in the isolated save.");
            context = "long names and multiple tag colors at 1280x720";
            var multiIds = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                var tagSave = service.SaveTagAsync(null, new string('W', 29) + i, TagColors.Palette[i + 1]); yield return Wait(tagSave); var id = tagSave.Result.Value;
                multiIds.Add(id);
            }
            var multiSave = service.UpsertAsync(new QuestTask { title = "Multiple long colored tags", tagIds = multiIds }, null); yield return Wait(multiSave); var multiTask = multiSave.Result.Value;
            var taskUi = nav.taskSystem;
            taskUi.SelectTab(TaskTab.Todo); yield return .2;
            Click(taskUi.filterButton); yield return .2;
            var filterModal = launcher.GetComponentInParent<Canvas>().rootCanvas.GetComponentInChildren<TaskFilterDialog>();
            Check(filterModal && filterModal.gameObject.activeInHierarchy,"Long-tag filter modal did not open.");
            Click(filterModal.clear); yield return .2;
            taskUi.SelectTask(multiTask); yield return .2;
            Capture("task-multiple-tags-details-1280x720"); yield return .15;
            var taskRow = taskUi.listContent.Find("Task_" + multiTask);
            var rowBounds = Bounds((RectTransform)taskRow);
            foreach (var label in taskRow.GetComponentsInChildren<TMP_Text>().Where(label => label.text.StartsWith(new string('W', 29))))
            {
                var chipBounds = Bounds((RectTransform)label.transform.parent);
                Check(chipBounds.xMin >= rowBounds.xMin && chipBounds.xMax <= rowBounds.xMax, "Long task tag escapes its row.");
            }
            Click(taskUi.detailsRoot.Find("Button/Edit Button").GetComponentInChildren<Button>()); yield return .2;
            Capture("task-multiple-tags-editor-1280x720"); yield return .15;
            Check(taskUi.editor.ReadDraft(out _).tagIds.Count == 3, "Multiple tag assignments were lost.");
            var tagBounds = Bounds(taskUi.editor.tagContent);
            var selectorBounds = Bounds((RectTransform)taskUi.editor.tagSelection.transform);
            Check(tagBounds.xMax <= selectorBounds.xMax + 1, "Long tags widen their content beyond the selector.");
            var chips = taskUi.editor.tagContent.GetComponentsInChildren<TMP_Text>();
            Check(chips.Length == 3, "Multiple colored editing chips missing.");
            foreach (var label in chips)
            {
                var chipBounds = Bounds((RectTransform)label.transform.parent);
                Check(chipBounds.xMin >= tagBounds.xMin - 1 && chipBounds.xMax <= tagBounds.xMax + 1, "Long editing tag escapes its wrapping area.");
            }
            taskUi.CancelDraft();
            checks.Add("PASS: maximum-length tag names, independent colors, bounded task chips and multiple wrapping editing chips.");
            nav.ShowPage(MainMenuPage.Dashboard);yield return .3;
            var layoutDisplay=nav.pages[0].GetComponent<DashboardVisibilityUI>();
            var sidebar=UnityEngine.Object.FindFirstObjectByType<ResisesSideMenuInLayoutGroup>();
            var expander=(Toggle)typeof(ResisesSideMenuInLayoutGroup).GetField("expander",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sidebar);
            bool oldExpanded=expander.isOn;
            Task<OperationResult<bool>> restoreSettings = null;
            try
            {
                foreach(var layoutSize in new[]{new Vector2Int(1920,1080),new Vector2Int(1280,720),new Vector2Int(1024,768),new Vector2Int(2560,1080)})
                {
                    Resolution(layoutSize);yield return .5;
                    foreach(bool expanded in new[]{false,true})
                    {
                        expander.isOn=expanded;yield return .5;
                        for(int mask=0;mask<32;mask++)
                        {
                            context=layoutSize+" Dashboard mask "+mask+" expanded="+expanded;
                            var preference=service.Settings;
                            preference.hideDashboardTasks=(mask&1)!=0;preference.hideDashboardDailyRewards=(mask&2)!=0;
                            preference.hideDashboardFocus=(mask&4)!=0;preference.hideDashboardRanking=(mask&8)!=0;
                            preference.hideDashboardCharacter=(mask&16)!=0;
                            yield return Wait(service.SaveSettingsAsync(preference));yield return .07;
                            Canvas.ForceUpdateCanvases();
                            Check(layoutDisplay.tasks.activeSelf==((mask&1)==0) && layoutDisplay.dailyRewards.activeSelf==((mask&2)==0) && layoutDisplay.focus.activeSelf==((mask&4)==0) && layoutDisplay.ranking.activeSelf==((mask&8)==0) && layoutDisplay.character.activeSelf==((mask&16)==0),"Visibility combination mismatch");
                            Check(layoutDisplay.bottomRow.activeSelf==((mask&12)!=12),"Empty bottom row did not collapse");
                            Check(layoutDisplay.topRow.activeSelf==((mask&19)!=19),"Empty top row did not collapse");
                            Check(layoutDisplay.emptyState.activeSelf==(mask==31),"All-hidden Dashboard prompt mismatch");
                            var pageBounds=Bounds((RectTransform)nav.pages[0].transform);
                            foreach(var card in new[]{layoutDisplay.tasks,layoutDisplay.dailyRewards,layoutDisplay.focus,layoutDisplay.ranking,layoutDisplay.character,layoutDisplay.emptyState})
                            {
                                if(!card.activeInHierarchy)continue;var cardBounds=Bounds((RectTransform)card.transform);
                                Check(cardBounds.width>20 && cardBounds.height>20 && cardBounds.xMin>=pageBounds.xMin-2 && cardBounds.xMax<=pageBounds.xMax+2 && cardBounds.yMin>=pageBounds.yMin-2 && cardBounds.yMax<=pageBounds.yMax+2,"Visible card leaves Dashboard");
                            }
                            if(mask==0 || mask==16 || mask==19 || mask==31){Capture("dashboard-layout-"+layoutSize.x+"-"+(expanded?"expanded":"collapsed")+"-mask"+mask);yield return .15;}
                        }
                    }
                }
            }
            finally
            {
                var preference=service.Settings;preference.hideDashboardTasks=preference.hideDashboardDailyRewards=preference.hideDashboardFocus=preference.hideDashboardRanking=preference.hideDashboardCharacter=false;
                restoreSettings = service.SaveSettingsAsync(preference);expander.isOn=oldExpanded;
            }
            yield return Wait(restoreSettings);
            checks.Add("PASS: all 32 Dashboard visibility combinations at 1920x1080, 1280x720, 1024x768 and 2560x1080 with expanded/collapsed sidebar; visible card containment, empty-row collapse and all-hidden prompt.");
        }
        finally
        {
            if (reference) UnityEngine.Object.Destroy(reference);
            if (account) account.configuration = originalConfig;
            if (blankConfig) UnityEngine.Object.Destroy(blankConfig);
        }
    }
    sealed class RankingFixture : ILeaderboardSource
    {
        public LeaderboardKind last; public int loads; public bool hold;
        public Action<LeaderboardSnapshot> pending;
        public static AccountAggregate Row => new AccountAggregate { playerId="ranking-fixture",playerName="Mochi",bossStage=8,totalTasksCompleted=123,totalFocusMinutes=456,power=789,catLevel=10,hasChestCount=true,totalChestsOpened=11 };
        public static LeaderboardSnapshot Result(LeaderboardKind kind)
        {
            var result=new LeaderboardSnapshot{kind=kind,success=true};
            for(int i=0;i<3;i++)result.leaders.Add(Row);
            return result;
        }
        public IEnumerator Load(LeaderboardKind kind,Action<LeaderboardSnapshot> done)
        {
            last=kind;loads++;yield return null;
            if(hold)pending=done;else done(Result(kind));
        }
        public void Cancel(){}
    }
}
