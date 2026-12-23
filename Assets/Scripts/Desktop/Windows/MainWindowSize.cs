using UnityEngine;

public sealed class MainWindowSize : MonoBehaviour
{
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    const string PreferenceKey = "CatQuest.MainWindowSize";
    const double SaveDelay = 0.5;
    static readonly Vector2Int DefaultSize = new(1280, 720);

    Vector2Int startupSize;
    Vector2Int observedSize;
    Vector2Int savedSize;
    double startupDeadline;
    double lastChange;
    bool ready;
    bool pending;

    internal static void Install()
    {
        if (CompanionProtocol.HasArgument("-screen-width") || CompanionProtocol.HasArgument("-screen-height")
            || CompanionProtocol.HasArgument("-screen-fullscreen")) return;

        var host = new GameObject(nameof(MainWindowSize));
        DontDestroyOnLoad(host);
        host.AddComponent<MainWindowSize>().Restore();
    }

    void Restore()
    {
        string[] parts = PlayerPrefs.GetString(PreferenceKey, "").Split('x');
        if (parts.Length == 2 && int.TryParse(parts[0], out int width) && int.TryParse(parts[1], out int height)
            && width > 0 && height > 0)
            savedSize = new Vector2Int(width, height);

        startupSize = WindowsAppWindow.FitClientSizeToDisplay(savedSize != default ? savedSize : DefaultSize);
        startupDeadline = Time.realtimeSinceStartupAsDouble + 2;
        Screen.SetResolution(startupSize.x, startupSize.y, FullScreenMode.Windowed);
    }

    void Update()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        Observe(now);
        if (pending && now - lastChange >= SaveDelay) Save();
    }

    void Observe(double now)
    {
        if (!WindowsAppWindow.TryGetNormalClientSize(out var size)) return;
        if (!ready)
        {
            // Wait for Unity's deferred resize. Treat the applied size as the baseline,
            // including when the display or Windows constrains the requested dimensions.
            if (size != startupSize && now < startupDeadline) return;
            observedSize = size;
            ready = true;
            return;
        }

        if (size == observedSize) return;
        observedSize = size;
        lastChange = now;
        pending = size != savedSize;
    }

    void OnApplicationQuit()
    {
        Observe(Time.realtimeSinceStartupAsDouble);
        if (pending) Save();
    }

    void Save()
    {
        PlayerPrefs.SetString(PreferenceKey, $"{observedSize.x}x{observedSize.y}");
        PlayerPrefs.Save();
        savedSize = observedSize;
        pending = false;
    }
#endif
}
