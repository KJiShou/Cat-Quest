using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

// Unity owns time, session identity, preferences and settlement. The platform renderer sees
// the current action, clock, rank and presentation settings.
internal sealed class DesktopPetWidget
{
    public bool IsOpen { get; private set; }
    public bool RestoreOnLaunch { get; }

#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || ((UNITY_STANDALONE_OSX || UNITY_STANDALONE_WIN) && !UNITY_EDITOR)
    [Serializable, StructLayout(LayoutKind.Sequential)]
    struct Placement
    {
        public uint screen;
        public float x, y;
        public int size;
        // Matches the native int. Old preferences omit this and default to hover.
        public int alwaysShowTimer;
    }

    // Matches CQAction in Tools/MacPet/PetMenu.h.
    enum Action { Busy, Start, End, Rest, Retry, Hide }
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
    const string Library = "CatQuestWindowsPet";
    const string Key = "WindowsPetWidget";
    const string FileName = "windows-pet.json";
#else
    const string Library = "CatQuestMacPet";
    const string Key = "MacPetWidget";
    const string FileName = "mac-pet.json";
#endif
    [DllImport(Library)] static extern int CQPetOpenV4(ref Placement placement);
    [DllImport(Library)] static extern Action CQPetTickV4(Action action, int revision, int reduced,
        string time, string label, ref Placement placement, int rank, int completed,
        double elapsed, int goal, int greet, out int touch);
    readonly string touchPrefix = Guid.NewGuid().ToString("N");
    int touchIndex;
    bool firstPoll;
    string celebrated;
    static async void RecordTouch(SqlitePlayerService service, string id)
    {
        try {
            var result = await service.PetTouchAsync(id);
            if (!result.Succeeded) Debug.LogWarning("Pet bond could not be saved.");
        } catch (Exception ex) { Debug.LogException(ex); }
    }
    [DllImport(Library)] static extern void CQPetClose(ref Placement placement);

    [Serializable] sealed class Preferences
    {
        public bool enabled;
        public string lastGreeting;
        public Placement placement = new Placement { size = 1 };
    }

    readonly Preferences preferences;
    readonly string testFile;
    readonly bool usePlayerPrefs;
    Action lastAction;
    string lastSession, lastLabel;
    int revision, lastSecond = -1;
    int widgetFrameRate;

    public DesktopPetWidget()
    {
        if (CompanionProtocol.HasArgument("--focus-smoke"))
        {
            // GameDataManager validates this isolated directory before creating the host.
            testFile = Path.Combine(CompanionProtocol.Argument("--smoke-dir"), FileName);
            preferences = CompanionProtocol.Read<Preferences>(testFile);
        }
        else if (!AccountBuildSmoke.Enabled && !AiBuildSmoke.Enabled && !DemoProfile.IsActive
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CATQUEST_TASK_TEST_STORE")))
        {
            usePlayerPrefs = true;
            try { preferences = JsonUtility.FromJson<Preferences>(PlayerPrefs.GetString(Key, "")); }
            catch (ArgumentException) { Debug.LogWarning("Ignoring invalid desktop pet preferences."); }
        }
        preferences ??= new Preferences();
        RestoreOnLaunch = preferences.enabled;
    }

    void Save(bool enabled)
    {
        preferences.enabled = enabled;
        if (testFile != null) CompanionProtocol.Write(testFile, preferences);
        else if (usePlayerPrefs)
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(preferences));
            PlayerPrefs.Save();
        }
    }

    public bool Open(out string error)
    {
        error = null;
        if (IsOpen) return true;
        try
        {
            IsOpen = CQPetOpenV4(ref preferences.placement) != 0;
            if (!IsOpen) { error = "Could not load the desktop pet artwork."; return false; }
            // An uncapped Unity host would
            // otherwise poll the pet over a thousand times/sec even at rest.
            if (AppPlatform.MacDesktop && !Application.isEditor && QualitySettings.vSyncCount == 0 && Application.targetFrameRate == -1)
            {
                SetFrameRate(Application.isFocused);
                Application.focusChanged += SetFrameRate;
            }
            lastSecond = -1; firstPoll = true;
            Save(true);
            return true;
        }
        catch (Exception exception) when (exception is DllNotFoundException ||
            exception is EntryPointNotFoundException || exception is BadImageFormatException)
        {
            Debug.LogException(exception);
            error = "The desktop pet plug-in is unavailable. Check the installation.";
            return false;
        }
    }

    void SetFrameRate(bool focused)
    {
        if (widgetFrameRate != 0 && Application.targetFrameRate != widgetFrameRate) return;
        widgetFrameRate = focused ? 60 : 30;
        Application.targetFrameRate = widgetFrameRate;
    }

    public void Close(bool rememberOpen)
    {
        if (widgetFrameRate != 0)
        {
            Application.focusChanged -= SetFrameRate;
            if (Application.targetFrameRate == widgetFrameRate) Application.targetFrameRate = -1;
            widgetFrameRate = 0;
        }
        if (IsOpen) CQPetClose(ref preferences.placement);
        if (IsOpen || !rememberOpen) Save(rememberOpen);
        IsOpen = false;
    }

    public CompanionCommand Poll(FocusController focus, string ownerId)
    {
        Action action = focus.OperationPending ? Action.Busy : focus.Phase switch
        {
            FocusPhase.Focusing => Action.End,
            FocusPhase.Resting => Action.Rest,
            FocusPhase.Saving => Action.Retry,
            _ => Action.Start
        };
        string session = focus.SessionId ?? "";
        // A change invalidates an open menu, pending click or confirmation before
        // the plug-in can submit it against a different session.
        if (session != lastSession || lastAction != action)
        {
            lastSession = session;
            lastAction = action;
            revision++;
        }
        int second = FocusController.DisplaySecond(focus.DisplaySeconds, focus.CountsUp);
        string label = action == Action.Rest ? "Rest" : action == Action.Retry ? "Retry save"
            : action == Action.Busy ? "Saving" : action == Action.Start ? "Ready" : focus.CountsUp ? "Stopwatch" : "Focus";
        bool changed = second != lastSecond || label != lastLabel;
        lastSecond = second;
        lastLabel = label;
        Placement prior = preferences.placement;
        var service = GameDataManager.Instance?.Service;
        bool completed = focus.LastResult?.status == FocusSessionStatus.Completed &&
            (focus.Phase == FocusPhase.Finished || focus.Phase == FocusPhase.Resting) &&
            !focus.OperationPending && celebrated != focus.LastResult.id;
        if (completed) celebrated = focus.LastResult.id;
        string today = firstPoll ? TaskService.DateKey(DateTime.Now) : null;
        bool greet = firstPoll && action == Action.Start && preferences.lastGreeting != today;
        if (greet) { preferences.lastGreeting = today; Save(true); }
        Action selected = CQPetTickV4(action, revision, UiMotion.Reduced ? 1 : 0,
            changed ? FocusController.FormatTime(second, focus.CountsUp) : null,
            changed ? label : null, ref preferences.placement,
            service?.Bond.Rank ?? 0, completed && !firstPoll ? 1 : 0,
            focus.ElapsedSeconds, focus.FocusSeconds, greet ? 1 : 0, out int touch);
        firstPoll = false;
        if ((int)selected < 0) {
            Close(false);
            return null;
        }
        if (touch != 0 && service != null && service.IsReady && !DemoProfile.IsActive)
            RecordTouch(service, touchPrefix + "-" + (++touchIndex));
        Placement current = preferences.placement;
        if (prior.alwaysShowTimer != current.alwaysShowTimer || prior.size != current.size
            || prior.screen != current.screen || prior.x != current.x || prior.y != current.y)
            Save(true);
        if (selected == Action.Busy || (selected != Action.Hide && selected != action)) return null;
        return new CompanionCommand {
            ownerId = ownerId, sessionId = session, requestId = Guid.NewGuid().ToString("N"),
            action = selected.ToString().ToLowerInvariant()
        };
    }
#else
    public bool Open(out string error) { error = AppPlatform.DesktopMessage; return false; }
    public void Close(bool rememberOpen) { }
    public CompanionCommand Poll(FocusController focus, string ownerId) => null;
#endif
}
