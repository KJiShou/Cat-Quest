using System.Diagnostics;
using UnityEngine;

// Lives on the persistent data manager, so page switches never stop the timer.
public sealed class FocusRunner : MonoBehaviour
{
    private FocusController controller;
    private SqlitePlayerService service;
    private WindowsFocusNotificationSink notificationSink;
    private FocusNotificationCoordinator notifications;
    private bool notificationsEnabled;
    private bool paused;
    private int? previousSleepTimeout;
    public int NotificationAttempts => notifications?.Attempts ?? 0;
    public int NotificationsAccepted => notifications?.Accepted ?? 0;
    public int NotificationsShown => notificationSink?.Shown ?? 0;
    public int NotificationActivations => notificationSink?.Activations ?? 0;
    public bool NotificationsRegistered => notificationSink?.Registered ?? false;
    public string LastNotificationSessionId => notifications?.LastSessionId;
    public string LastNotificationKind => notifications?.LastSessionId == null ? "" : notifications.LastKind.ToString();
    public string NotificationError => notifications?.LastError ?? notificationSink?.LastError;
    public FocusController Controller
    {
        get { Initialize(); return controller; }
    }
    private double lastTime;
    private static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
    public static FocusRunner EnsureInstance()
    {
        var manager = GameDataManager.EnsureInstance();
        return manager.GetComponent<FocusRunner>() ?? manager.gameObject.AddComponent<FocusRunner>();
    }
    private void Awake() => Initialize();
    private void OnEnable() => Initialize();
    private void Initialize()
    {
        if (controller != null) return;
        service = GameDataManager.EnsureInstance().Service;
        controller = new FocusController(service);
        if (!CompanionProtocol.HasArgument("--companion"))
        {
            controller.Changed += RefreshAudio;
            controller.FocusCompleted += PlayFocusComplete;
            controller.RestCompleted += PlayRestComplete;
            RefreshAudio();
            notificationSink = new WindowsFocusNotificationSink();
            notifications = new FocusNotificationCoordinator(controller, () => notificationsEnabled, notificationSink);
            service.Changed += RefreshNotificationSettings;
            service.SharedFocusChanged += controller.FollowSharedSession;
            if (service.IsReady && service.CloudEnabled) controller.FollowSharedSession(service.SharedFocus);
            RefreshNotificationSettings();
        }
        Application.runInBackground = true;
        if (!GetComponent<FocusExitGuard>()) gameObject.AddComponent<FocusExitGuard>();
        lastTime = Now;
    }
    private void Update()
    {
        double now = Now;
        Controller.Advance(now - lastTime);
        SetKeepAwake(Application.isMobilePlatform && !paused && controller.Phase == FocusPhase.Focusing);
        lastTime = now;
        notificationSink?.Tick();
    }
    private void RefreshAudio() => SettingsAudio.Instance?.SetFocusPhase(controller.Phase);
    private void PlayFocusComplete(string sessionId) => SettingsAudio.Instance?.PlayFocusComplete();
    private void PlayRestComplete(string sessionId) => SettingsAudio.Instance?.PlayRestComplete();
    private void RefreshNotificationSettings()
    {
        notificationsEnabled = service.Settings.notificationsEnabled;
        notificationSink?.SetEnabled(notificationsEnabled);
    }
    private void OnApplicationPause(bool paused)
    {
        this.paused = paused;
        if (paused) SetKeepAwake(false);
        if (service?.CloudEnabled == true) {
            if (!paused) controller?.FollowSharedSession(service.SharedFocus);
        } else if (paused && controller != null) _ = controller.CancelAsync(true);
        lastTime = Now;
    }
    private void SetKeepAwake(bool awake)
    {
        if (awake == previousSleepTimeout.HasValue) return;
        if (awake)
        {
            previousSleepTimeout = Screen.sleepTimeout;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }
        else
        {
            Screen.sleepTimeout = previousSleepTimeout.Value;
            previousSleepTimeout = null;
        }
    }
    private void OnDisable() => SetKeepAwake(false);
    private void OnApplicationQuit() { SetKeepAwake(false); DisposeNotifications(); }
    private void OnDestroy() { DisposeNotifications(); }
    private void DisposeNotifications()
    {
        if (service != null) service.Changed -= RefreshNotificationSettings;
        if (controller != null)
        {
            if (service != null) service.SharedFocusChanged -= controller.FollowSharedSession;
            controller.Changed -= RefreshAudio;
            controller.FocusCompleted -= PlayFocusComplete;
            controller.RestCompleted -= PlayRestComplete;
        }
        notifications?.Dispose(); notificationSink?.Dispose();
    }
}
