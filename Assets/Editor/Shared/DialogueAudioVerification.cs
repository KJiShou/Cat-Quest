using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using static SqlitePlayVerificationSupport;

// Bounded verification only: no asset generation or authored-scene saves.
[InitializeOnLoad]
public static class DialogueAudioVerification
{
    const string Flag = "CatQuest.DialogueAudioVerification";
    const string Request = "Temp/verify-dialogue-audio.request";
    const string ReturningRequest = "Temp/verify-intro-returning.request";
    const string MusicRequest = "Temp/verify-background-music.request";
    const string SkipRequest = "Temp/verify-intro-skip.request";
    static IEnumerator flow;
    static double next;
    static string Folder => SessionState.GetString(Flag + ".folder", "");
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
    static MethodInfo GameViewResolution => typeof(SettingsPlayVerification).GetMethod("Resolution", StaticPrivate);
    static PropertyInfo GameViewSize => (PropertyInfo)typeof(SettingsPlayVerification).GetProperty("SizeProperty", StaticPrivate).GetValue(null);
    static EditorWindow GameView => (EditorWindow)typeof(SettingsPlayVerification).GetProperty("GameView", StaticPrivate).GetValue(null);
    static DialogueAudioVerification()
    {
        EditorApplication.update += Poll;
        EditorApplication.playModeStateChanged += state => {
            if (!SessionState.GetBool(Flag, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                flow = Flatten(SessionState.GetBool(Flag + ".returning", false) ? RunReturning()
                    : SessionState.GetBool(Flag + ".musicOnly", false) ? RunBackgroundMusic()
                    : SessionState.GetBool(Flag + ".skip", false) ? RunSkipPopup() : Run());
                next = EditorApplication.timeSinceStartup + 3;
            }
            if (state == PlayModeStateChange.EnteredEditMode) Restore();
        };
    }
    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (SessionState.GetBool(Flag, false))
        {
            if (DateTime.UtcNow.Ticks > long.Parse(SessionState.GetString(Flag + ".deadline", "0"))) { Finish("FAIL: timeout"); return; }
            if (!EditorApplication.isPlaying || flow == null || EditorApplication.timeSinceStartup < next) return;
            try { if (!flow.MoveNext()) { Finish("PASS"); return; } next = EditorApplication.timeSinceStartup + Convert.ToDouble(flow.Current); }
            catch (Exception e) { Finish("FAIL: " + e); }
            return;
        }
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var request = File.Exists(SkipRequest) ? SkipRequest
            : File.Exists(ReturningRequest) ? ReturningRequest : File.Exists(MusicRequest) ? MusicRequest : Request;
        if (!File.Exists(request)) return;
        File.Delete(request);
        SessionState.SetBool(Flag + ".musicOnly", request == MusicRequest);
        SessionState.SetBool(Flag + ".returning", request == ReturningRequest);
        SessionState.SetBool(Flag + ".skip", request == SkipRequest);
        bool priorPaused = EditorApplication.isPaused;
        SessionState.SetBool(Flag + ".capturing", request == Request || request == SkipRequest);
        if (SessionState.GetBool(Flag + ".capturing", false))
        {
            SessionState.SetInt(Flag + ".size", (int)GameViewSize.GetValue(GameView));
            RememberCustomSizes(Flag);
        }
        string folder = "Library/DialogueAudioVerification/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        Directory.CreateDirectory(folder); SessionState.SetString(Flag + ".folder", folder);
        var store = Environment.GetEnvironmentVariable("CATQUEST_TASK_TEST_STORE");
        SessionState.SetBool(Flag + ".hadStore", store != null); SessionState.SetString(Flag + ".store", store ?? "");
        SessionState.SetString(Flag + ".scene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        SessionState.SetBool(Flag + ".paused", priorPaused);
        SessionState.SetString(Flag + ".deadline", DateTime.UtcNow.AddSeconds(120).Ticks.ToString());
        SessionState.SetBool(Flag, true);
        File.WriteAllText(folder + "/result.txt", DateTime.UtcNow.ToString("O") + " RUNNING");
        try {
            string savePath = Path.GetFullPath(folder + "/save.json");
            if (request == ReturningRequest)
                File.WriteAllText(savePath, "{\"version\":6,\"experience\":550,\"fishCoins\":123,\"account\":{\"playerName\":\"Returning cat\"}}");
            Environment.SetEnvironmentVariable("CATQUEST_TASK_TEST_STORE", savePath);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/IntroStory.unity");
            EditorApplication.isPaused = false; EditorApplication.isPlaying = true;
        } catch (Exception e) { Finish("FAIL: " + e); }
    }
    static void Restore()
    {
        flow = null;
        Environment.SetEnvironmentVariable("CATQUEST_TASK_TEST_STORE", SessionState.GetBool(Flag + ".hadStore", false) ? SessionState.GetString(Flag + ".store", "") : null);
        string scene = SessionState.GetString(Flag + ".scene", "");
        EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(scene) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(scene);
        if (SessionState.GetBool(Flag + ".capturing", false))
        {
            GameViewSize.SetValue(GameView, SessionState.GetInt(Flag + ".size", 0));
            RestoreCustomSizes(Flag);
        }
        EditorApplication.isPaused = SessionState.GetBool(Flag + ".paused", false);
        SessionState.SetBool(Flag, false);
        File.WriteAllText(Folder + "/restored.txt", DateTime.UtcNow.ToString("O") + " Restored isolated save environment, Play Mode start scene and pause state. Game View size restored if changed.");
    }
    static void Finish(string result)
    {
        File.WriteAllText(Folder + "/result.txt", DateTime.UtcNow.ToString("O") + " " + result);
        flow = null;
        if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying = false; else Restore();
    }
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        File.AppendAllText(Folder + "/checks.txt", "PASS: " + message + "\n");
    }
    static AudioSource Voice(SettingsAudio audio) => (AudioSource)typeof(SettingsAudio).GetField("dialogueSource", Private).GetValue(audio);
    static void Invoke(object instance, string method) => instance.GetType().GetMethod(method, Private).Invoke(instance, null);
    static void SetApplicationFocus(SettingsAudio audio, bool focused) =>
        typeof(SettingsAudio).GetMethod("OnApplicationFocus", Private).Invoke(audio, new object[] { focused });
    static void ClickSkipControl(StorySkipUI owner, string field)
    {
        var button = (Button)typeof(StorySkipUI).GetField(field, Private).GetValue(owner);
        ClickControl(button, field);
    }

    static void ClickControl(Button button, string field)
    {
        ExecuteEvents.Execute(button.gameObject, PointerForControl(button, field), ExecuteEvents.pointerClickHandler);
    }

    static PointerEventData PointerForControl(Button button, string field)
    {
        Check(button && button.IsActive() && button.IsInteractable(), field + " is available: " + (button ? button.name + " active=" + button.gameObject.activeInHierarchy + " enabled=" + button.enabled + " interactable=" + button.IsInteractable() : "missing binding"));
        Canvas.ForceUpdateCanvases();
        var rect = (RectTransform)button.transform;
        var canvas = button.GetComponentInParent<Canvas>();
        var pointer = new PointerEventData(EventSystem.current) {
            position = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, rect.TransformPoint(rect.rect.center))
        };
        var hits = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        Check(hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == button.gameObject,
            field + " raycast; first hit: " + (hits.Count > 0 ? hits[0].gameObject.name : "none"));
        return pointer;
    }
    static IEnumerator CaptureIntro(GameObject popup, Button button)
    {
        const string source = "Assets/Packages/UI/Layer Lab/GUI Pro-SimpleCasual/Prefabs/Prefabs_DemoScene_Panels/Light/Popup_NameChange.prefab";
        var reference = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(source), popup.transform.parent, false);
        reference.SetActive(false);
        var capture = popup.AddComponent<RewardScreenshotCapture>();
        try
        {
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720) })
            {
                GameViewResolution.Invoke(null, new object[] { size });
                yield return .35;
                Check(Screen.width == size.x && Screen.height == size.y, "Intro Game View resolution " + size);
                PointerForControl(button, "Username OK " + size);
                capture.Begin(Folder + $"/intro-{size.x}x{size.y}.png");
                while (capture.Pending) { EditorApplication.QueuePlayerLoopUpdate(); GameView.Repaint(); yield return .05; }
            }
            reference.SetActive(true);
            capture.Begin(Folder + "/simplecasual-reference-1280x720.png");
            while (capture.Pending) { EditorApplication.QueuePlayerLoopUpdate(); GameView.Repaint(); yield return .05; }
        }
        finally
        {
            if (reference) UnityEngine.Object.DestroyImmediate(reference);
            if (capture) UnityEngine.Object.DestroyImmediate(capture);
        }
    }

    static IEnumerator RunSkipPopup()
    {
        var manager = GameDataManager.Instance;
        Check(manager && manager.SavePath.Contains("DialogueAudioVerification"), "Skip popup uses isolated storage");
        yield return Command(manager.Ready);
        var input = UnityEngine.Object.FindFirstObjectByType<UsernameInputController>();
        var name = (TMP_InputField)typeof(UsernameInputController).GetField("usernameInput", Private).GetValue(input);
        name.text = "Skip layout";
        input.ConfirmUsername();
        yield return Ui(manager.Service);
        var skip = UnityEngine.Object.FindFirstObjectByType<StorySkipUI>(FindObjectsInactive.Include);
        var dim = skip.transform.Find("ScreenDim").GetComponent<Image>();
        float timeScale = Time.timeScale;
        ClickSkipControl(skip, "skipButton");
        Check(dim.isActiveAndEnabled && Time.timeScale == 0, "Skip displays the overlay and pauses the story");
        var capture = manager.gameObject.AddComponent<RewardScreenshotCapture>();
        var uncovered = new System.Collections.Generic.List<Vector2Int>();
        var hits = new System.Collections.Generic.List<RaycastResult>();
        foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720),
            new Vector2Int(1024, 768), new Vector2Int(2560, 1080) })
        {
            GameViewResolution.Invoke(null, new object[] { size });
            yield return .4;
            Check(Screen.width == size.x && Screen.height == size.y, "Skip Game View resolution " + size);
            capture.Begin(Folder + $"/skip-{size.x}x{size.y}.png");
            while (capture.Pending) { EditorApplication.QueuePlayerLoopUpdate(); GameView.Repaint(); yield return .05; }
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(EventSystem.current);
            foreach (var corner in new[] { new Vector2(1, 1), new Vector2(size.x - 2, 1),
                new Vector2(1, size.y - 2), new Vector2(size.x - 2, size.y - 2) })
            {
                pointer.position = corner;
                EventSystem.current.RaycastAll(pointer, hits);
                if (hits.Count > 0 && hits[0].gameObject == dim.gameObject) continue;
                uncovered.Add(size);
                break;
            }
            PointerForControl((Button)typeof(StorySkipUI).GetField("laterButton", Private).GetValue(skip), "Later " + size);
            PointerForControl((Button)typeof(StorySkipUI).GetField("yesButton", Private).GetValue(skip), "Yes " + size);
        }
        const string source = "Assets/Packages/UI/Layer Lab/GUI Pro-SimpleCasual/Prefabs/Prefabs_DemoScene_Panels/Light/Popup_Message_common.prefab";
        GameViewResolution.Invoke(null, new object[] { new Vector2Int(1280, 720) });
        var reference = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(source), skip.transform.parent, false);
        skip.gameObject.SetActive(false);
        yield return .4;
        capture.Begin(Folder + "/skip-simplecasual-reference-1280x720.png");
        while (capture.Pending) { EditorApplication.QueuePlayerLoopUpdate(); GameView.Repaint(); yield return .05; }
        UnityEngine.Object.DestroyImmediate(reference);
        skip.gameObject.SetActive(true);
        Check(uncovered.Count == 0, "Backdrop fills and blocks all four corners at all sizes. Uncovered: " + string.Join(", ", uncovered));
        var later = (Button)typeof(StorySkipUI).GetField("laterButton", Private).GetValue(skip);
        later.Select();
        ExecuteEvents.Execute(later.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
        Check(!dim.isActiveAndEnabled && Time.timeScale == timeScale, "Keyboard submit on Later closes the overlay and resumes the story");
        ClickSkipControl(skip, "skipButton");
        ClickSkipControl(skip, "yesButton");
        Check(!dim.isActiveAndEnabled && Time.timeScale == timeScale, "Yes closes the overlay and restores time");
        yield return 3;
        Check(SceneManager.GetActiveScene().name == "CharacterHome", "Confirming Skip loads CharacterHome");
        UnityEngine.Object.Destroy(capture);
    }

    static IEnumerator RunReturning()
    {
        var manager = GameDataManager.Instance;
        Check(manager && manager.SavePath.Contains("DialogueAudioVerification"), "Returning player uses isolated storage");
        while (!manager.Ready.IsCompleted) yield return .1;
        var repo = (SqlitePlayerRepository)typeof(GameDataManager).GetField("repository", Private).GetValue(manager);
        Check(manager.Ready.Result.Succeeded, "Returning JSON save opened: " + manager.Ready.Result.Message
            + (manager.Ready.Result.Succeeded ? "" : "\n" + repo.LastVerificationDiagnostic));
        Check(manager.GetUsername() == "Returning cat"
            && manager.Service.Experience == 550 && manager.Service.FishCoins == 123, "Returning JSON player name and progress load");
        double deadline = EditorApplication.timeSinceStartup + 10;
        while (SceneManager.GetActiveScene().name != "CharacterHome" && EditorApplication.timeSinceStartup < deadline)
            yield return .1;
        Check(SceneManager.GetActiveScene().name == "CharacterHome" && !UnityEngine.Object.FindFirstObjectByType<StoryController>(),
            "Returning JSON player reaches CharacterHome without starting the intro");
    }

    static IEnumerator RunBackgroundMusic()
    {
        Check(GameDataManager.Instance.SavePath.Contains("DialogueAudioVerification"), "Isolated save path");
        while (!GameDataManager.Instance.Ready.IsCompleted) yield return .1;
        Check(GameDataManager.Instance.Ready.Result.Succeeded, "Isolated SQLite storage ready");
        var initialAudio = SettingsAudio.Instance;
        var music = initialAudio.musicSource;
        SetApplicationFocus(initialAudio, true);
        yield return .5;
        Check(music.isPlaying && music.timeSamples > 0, "Foreground menu music advances");
        SetApplicationFocus(initialAudio, false);
        int pausedSample = music.timeSamples;
        initialAudio.SetFocusPhase(FocusPhase.Ready);
        yield return .3;
        Check(!music.isPlaying && music.timeSamples == pausedSample, "Background menu music stays paused after refresh");
        SetApplicationFocus(initialAudio, true);
        yield return .3;
        Check(music.isPlaying && music.timeSamples > pausedSample, "Foreground resumes menu music from its paused position");
        initialAudio.SetFocusPhase(FocusPhase.Focusing);
        SetApplicationFocus(initialAudio, false);
        initialAudio.SetFocusPhase(FocusPhase.Resting);
        Check(!music.isPlaying && music.clip == initialAudio.restMusic, "Background Focus-to-Rest switch stays silent");
        SetApplicationFocus(initialAudio, true);
        Check(music.isPlaying && music.clip == initialAudio.restMusic, "Foreground plays the current Rest track");
        initialAudio.SetFocusPhase(FocusPhase.Ready);
        SetApplicationFocus(initialAudio, Application.isFocused);
    }
    static IEnumerator Run()
    {
        Check(GameDataManager.Instance.SavePath.Contains("DialogueAudioVerification"), "Isolated save path");
        var manager = GameDataManager.Instance;
        var repository = (SqlitePlayerRepository)Repository();
        foreach (var delay in Wait(manager.Ready)) yield return delay;
        Check(manager.Ready.Result.Succeeded, "Isolated SQLite storage ready: " + manager.Ready.Result.Message
            + (manager.Ready.Result.Succeeded ? "" : "\n" + repository.LastVerificationDiagnostic));
        var service = manager.Service;
        var defaults = service.Settings;
        var initialAudio = SettingsAudio.Instance;
        Check(defaults.soundVolume == 1f && defaults.musicVolume == 1f
            && initialAudio.soundSource.volume == 1f && initialAudio.musicSource.volume == 1f,
            "New user music and SFX start at 100 percent");
        var muted = service.Settings; muted.soundVolume = 0; muted.musicVolume = 0;
        yield return Command(service.SaveSettingsAsync(muted));
        var reloaded = ReloadAsync();
        foreach (var delay in Wait(reloaded)) yield return delay;
        Check(reloaded.Result.settings.soundVolume == 0 && reloaded.Result.settings.musicVolume == 0,
            "Existing saved music/SFX mute survives reload");
        yield return Command(service.SaveSettingsAsync(defaults));
        Check(initialAudio.soundSource.volume == 1f && initialAudio.musicSource.volume == 1f,
            "Restore isolated default volumes");
        var story = UnityEngine.Object.FindFirstObjectByType<StoryController>();
        Check(story, "Story scene loaded");
        var serialized = new SerializedObject(story);
        var steps = serialized.FindProperty("storySteps");
        int dialogueCount = 0;
        for (int i = 0; i < steps.arraySize; i++)
        {
            var step = steps.GetArrayElementAtIndex(i);
            if (step.FindPropertyRelative("type").enumValueIndex != 1) continue;
            var character = (StoryCharacter)step.FindPropertyRelative("character").objectReferenceValue;
            var line = DialogueAudioLibrary.Find(step.FindPropertyRelative("dialogueText").stringValue, character.DisplayName == "Player");
            Check(line != null && Resources.Load<AudioClip>(line.clip), "Story dialogue asset " + i);
            dialogueCount++;
        }
        Check(dialogueCount > 0, "All actual serialized Story dialogue steps covered");
        Check(DialogueAudioLibrary.Find("Well done. This task earned 7 EXP and 3 Fish Coins. EXP grows your cat. Fish Coins can upgrade equipment.", false) != null, "Dynamic reward amounts match template");
        Check(DialogueAudioLibrary.Find("Disk full Your tasks are safe. Try again.", false) != null, "Dynamic save error matches template");
        var input = UnityEngine.Object.FindFirstObjectByType<UsernameInputController>();
        var field = (TMP_InputField)typeof(UsernameInputController).GetField("usernameInput", Private).GetValue(input);
        var button = input.GetComponentInChildren<Button>();
        var error = (TMP_Text)typeof(UsernameInputController).GetField("errorText", Private).GetValue(input);
        var early = UnityEngine.Object.Instantiate(input);
        try
        {
            var earlyField = (TMP_InputField)typeof(UsernameInputController).GetField("usernameInput", Private).GetValue(early);
            earlyField.text = "Too soon";
            early.ConfirmUsername();
            Check(!earlyField.interactable && !early.GetComponentInChildren<Button>().interactable
                && string.IsNullOrEmpty(service.PlayerName), "Confirmation before Start cannot accept input");
        }
        finally { UnityEngine.Object.DestroyImmediate(early.gameObject); }
        yield return CaptureIntro(input.gameObject, button);

        field.text = "<Invalid>";
        ClickControl(button, "Username OK with invalid name");
        yield return Ui(service);
        Check(button.interactable && field.interactable && !string.IsNullOrEmpty(error.text)
            && string.IsNullOrEmpty(service.PlayerName), "Rejected username gives feedback and permits retry");
        field.text = "Audio Apprentice";
        ClickControl(button, "Username OK after retry");
        Check(!button.interactable && !field.interactable, "Confirmation disables repeat input while saving");
        input.ConfirmUsername();
        var audio = SettingsAudio.Instance;
        double voiceDeadline = EditorApplication.timeSinceStartup + 10;
        while (!(Voice(audio) && Voice(audio).clip) && EditorApplication.timeSinceStartup < voiceDeadline)
            yield return 0;
        Check(Voice(audio) && Voice(audio).isPlaying && Voice(audio).clip && Voice(audio).clip.name.StartsWith("player-"),
            "Story starts approved B voice; clip="+(Voice(audio)&&Voice(audio).clip?Voice(audio).clip.name:"none")
            +"; playing="+(Voice(audio)&&Voice(audio).isPlaying)+"; focused="+Application.isFocused);
        Check(service.PlayerName == "Audio Apprentice", "Only the valid username is committed before story");
        Check(audio.musicSource.clip == audio.musicClip && audio.musicSource.loop, "Story reuses menu BGM loop");
        yield return Voice(audio).clip.length + .3;
        Check(!Voice(audio).clip, "Natural Story completion stops and releases voice");
        Invoke(story, "HandleAdvanceInput"); yield return .1;
        Check(Voice(audio).isPlaying, "Next line starts after natural completion");
        Invoke(story, "HandleAdvanceInput");
        Check(!Voice(audio).clip, "Complete typing stops voice");
        int guard = 0;
        while (guard++ < 160)
        {
            var current = (StoryStep)typeof(StoryController).GetField("currentStep", Private).GetValue(story);
            if (current?.character?.DisplayName == "Master Loke" && Voice(audio).clip) break;
            Invoke(story, "HandleAdvanceInput"); yield return .03;
        }
        Check(guard < 160 && Voice(audio).clip.name.StartsWith("mentor-"), "Story reaches approved D mentor voice");
        var skipUI = UnityEngine.Object.FindFirstObjectByType<StorySkipUI>(FindObjectsInactive.Include);
        float timeScale = Time.timeScale;
        ClickSkipControl(skipUI, "skipButton"); yield return .2;
        Check(!Voice(audio).clip && Time.timeScale == 0, "Skip confirmation stops voice and preserves pause behavior");
        ClickSkipControl(skipUI, "laterButton");
        Check(Time.timeScale == timeScale, "Cancel skip restores time scale");
        ClickSkipControl(skipUI, "skipButton"); yield return .2;
        ClickSkipControl(skipUI, "yesButton");
        Check(!Voice(audio).clip && Time.timeScale == timeScale, "Skip stops Story voice immediately and restores time"); yield return 4;
        var tutorial = UnityEngine.Object.FindFirstObjectByType<TutorialController>();
        Check(tutorial && tutorial.IsTyping && Voice(audio).clip && Voice(audio).clip.name.StartsWith("mentor-"), "Tutorial welcome plays approved D voice");
        var key = tutorial.CurrentTopic; tutorial.CompleteTyping();
        Check(!Voice(audio).clip && !tutorial.IsTyping && tutorial.CurrentTopic == key, "Tutorial typing skip stops without advancing");
        tutorial.OpenTopic(0); yield return .5;
        Check(Voice(audio).clip, "Reopened tutorial plays voice again");
        audio.StopDialogue(story); Check(Voice(audio).clip, "Stale Story owner cannot stop Tutorial voice");
        audio.Preview(new AppSettings { soundVolume = 0, musicVolume = .2f });
        Check(Voice(audio).volume == 0 && Mathf.Approximately(audio.musicSource.volume, .2f), "Sound mute and Music volumes stay independent");
        audio.Preview(new AppSettings { soundVolume = .4f, musicVolume = .2f });
        Check(Mathf.Approximately(Voice(audio).volume, .4f), "Live Sound volume applies to voice");
        SetApplicationFocus(audio, false);
        Check(!Voice(audio).clip, "Focus loss stops voice");
        SetApplicationFocus(audio, Application.isFocused);
        tutorial.CompleteTyping(); tutorial.OpenTopic(0); yield return .5;
        tutorial.enabled = false; Check(!Voice(audio).clip, "Disabling tutorial stops voice");
        tutorial.enabled = true; tutorial.OpenTopic(0); yield return .5;
        Check(Voice(audio).clip, "Disable/re-enable recovers voice");
        UnityEngine.Object.FindFirstObjectByType<MainMenuNavigation>().ShowPage(MainMenuPage.Tasks);
        Check(!Voice(audio).clip, "Page change immediately stops current voice");
        yield return .5;
        tutorial.Skip(); yield return Ui(service);
        Check(service.Tutorial.dismissed && !Voice(audio).clip, "Skip tutorial stops voice");
        tutorial.SendMessage("OnApplicationFocus", true);
        tutorial.OpenTopic(5);
        for(int step = 0; step < 10; step++) {
            yield return .2;
            Check(tutorial.CurrentTopic == "help-settings-" + step, "Settings guide step " + step);
            var line = DialogueAudioLibrary.Find(tutorial.dialogue.body.text, false);
            Check(line != null && Voice(audio).clip == Resources.Load<AudioClip>(line.clip)
                && Voice(audio).isPlaying && Voice(audio).pitch == 1f,
                "Settings step " + step + " plays its approved mentor clip");
            tutorial.CompleteTyping();
            Check(!Voice(audio).clip && !tutorial.IsTyping, "Settings typing skip stops voice at step " + step);
            tutorial.Continue();
        }
        Check(!tutorial.panel.activeSelf && tutorial.settings.gameObject.activeSelf && !Voice(audio).clip,
            "Finishing Settings guide returns to Settings without lingering voice");
        tutorial.OpenTopic(5); yield return .2;
        Check(Voice(audio).isPlaying, "Reopening Settings guide restarts voice");
        tutorial.CompleteTyping();tutorial.Continue();yield return .2;tutorial.GoBack();yield return .2;
        Check(tutorial.CurrentTopic=="help-settings-0" && !tutorial.back.gameObject.activeSelf && Voice(audio).isPlaying,"Settings Back restores the preceding spoken step and hides at first step");
        tutorial.Skip(); yield return Ui(service);
        Check(!tutorial.panel.activeSelf && !Voice(audio).clip, "Skipping Settings guide stops voice");
        yield return Command(FixtureAsync(data => data.equipmentUnlocked = true));
        tutorial.OpenHelp();tutorial.OpenTopic(2);yield return .2;tutorial.CompleteTyping();tutorial.Continue();yield return .2;
        Check(tutorial.CurrentTopic=="help-inbox" && Voice(audio).isPlaying,"Inbox explanation plays mentor voice");
        tutorial.CompleteTyping();tutorial.Continue();yield return .2;
        if(tutorial.CurrentTopic=="equipment-open") {
            Check(Voice(audio).isPlaying,"Equipment navigation explanation has a voice");
            tutorial.CompleteTyping();tutorial.Continue();yield return .2;
        }
        for(int step=0;step<7;step++) {
            Check(tutorial.CurrentTopic=="equipment-step-"+step,"Equipment audio step "+step);
            var line=DialogueAudioLibrary.Find(tutorial.dialogue.body.text,false);
            Check(line!=null && Voice(audio).clip==Resources.Load<AudioClip>(line.clip) && Voice(audio).isPlaying && Voice(audio).pitch==1f,"Equipment step "+step+" plays approved mentor voice");
            if(step==1) {
                tutorial.GoBack();yield return .2;
                var previous=DialogueAudioLibrary.Find(tutorial.dialogue.body.text,false);
                Check(tutorial.CurrentTopic=="equipment-step-0" && previous!=null && Voice(audio).clip==Resources.Load<AudioClip>(previous.clip),"Back replaces the current voice with the previous line");
                tutorial.CompleteTyping();tutorial.Continue();yield return .2;
            }
            tutorial.CompleteTyping();Check(!Voice(audio).clip,"Equipment typing skip stops voice");
            tutorial.Continue();yield return .2;
        }
        Check(!tutorial.panel.activeSelf && !Voice(audio).clip,"Equipment completion releases dialogue voice");
        yield return Command(FixtureAsync(data => data.experience = 550));
        var progress = service.Tutorial;
        progress.announcedLevel = 5;
        yield return Command(service.SaveTutorialAsync(progress));
        Check(UnityEngine.Object.FindFirstObjectByType<MainMenuNavigation>().ShowPage(MainMenuPage.Boss),"Boss available for mastery voice check");
        yield return 1;
        // The fixture's EXP jump raises normal reward feedback on Changed. Respect
        // its priority instead of opening a guide while that presentation owns UI.
        for(int wait=0;wait<80&&(tutorial.rewards.IsAnimating||tutorial.celebration.IsShowing||tutorial.celebration.PendingCount>0);wait++)yield return .1;
        Check(!tutorial.rewards.IsAnimating&&!tutorial.celebration.IsShowing&&tutorial.celebration.PendingCount==0,"Fixture reward feedback settles before Boss guide");
        tutorial.OpenTopic(3);yield return .2;
        for(int step=0;step<4;step++) {
            Check(tutorial.CurrentTopic=="boss-step-"+step,"Boss voice guide reaches step "+step+"; actual="+tutorial.CurrentTopic);
            tutorial.CompleteTyping();
            if(step==2)tutorial.bossPage.stageButton.onClick.Invoke();else tutorial.Continue();
            yield return .3;
        }
        var mastery=DialogueAudioLibrary.Find(tutorial.dialogue.body.text,false);
        Check(tutorial.CurrentTopic=="boss-step-4" && mastery!=null
            && Voice(audio).clip==Resources.Load<AudioClip>(mastery.clip) && Voice(audio).isPlaying,
            "Fixed-order Boss mastery explanation plays its matching mentor voice");
        tutorial.Skip(); yield return Ui(service);
        Check(!tutorial.panel.activeSelf && !Voice(audio).clip, "Skipping mastery explanation releases voice");
        var focus = FocusRunner.EnsureInstance().Controller;
        var focusPhase = focus.Phase; string focusSession = focus.SessionId;
        tutorial.OpenTopic(1); yield return .2;
        for(int step=0;step<5;step++) {
            Check(tutorial.CurrentTopic=="focus-step-"+step,"Focus voice guide reaches step "+step);
            tutorial.CompleteTyping();tutorial.Continue();yield return .2;
        }
        var ticketRule=DialogueAudioLibrary.Find(tutorial.dialogue.body.text,false);
        Check(tutorial.CurrentTopic=="focus-step-5" && tutorial.dialogue.body.text.Contains("full 25 minutes")
            && tutorial.dialogue.body.text.Contains("daily Focus goal") && ticketRule!=null
            && Voice(audio).clip==Resources.Load<AudioClip>(ticketRule.clip) && Voice(audio).isPlaying && Voice(audio).pitch==1f,
            "Per-session Ticket and End Early explanation plays its matching approved mentor voice");
        tutorial.CompleteTyping();
        Check(!Voice(audio).clip && !tutorial.IsTyping && tutorial.CurrentTopic=="focus-step-5",
            "Completing Focus rule typing stops voice without advancing the guide");
        tutorial.GoBack();yield return .2;tutorial.CompleteTyping();tutorial.Continue();yield return .2;
        Check(tutorial.CurrentTopic=="focus-step-5" && Voice(audio).clip==Resources.Load<AudioClip>(ticketRule.clip)
            && Voice(audio).isPlaying,"Revisiting the Focus rule restarts its matching voice");
        foreach(int step in new[]{7,8}) {
            tutorial.CompleteTyping(); tutorial.Continue(); yield return .2;
            var extra = DialogueAudioLibrary.Find(tutorial.dialogue.body.text, false);
            Check(tutorial.CurrentTopic=="focus-step-"+step && extra!=null
                && Voice(audio).clip==Resources.Load<AudioClip>(extra.clip) && Voice(audio).isPlaying,
                "Additional Focus step "+step+" plays its matching mentor voice");
        }
        tutorial.Skip(); yield return Ui(service);
        Check(!Voice(audio).clip && focus.Phase==focusPhase && focus.SessionId==focusSession,
            "Skipping the Focus rule stops voice without starting or ending a real session");
        Check(audio.PlayDialogue(tutorial, "Uncatalogued future text", false) == 0 && !Voice(audio).clip, "Unknown text remains silent and clears previous voice");
    }
}
