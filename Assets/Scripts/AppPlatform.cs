using UnityEngine;

// Cloud access is independent of Windows-only desktop features.
public static class AppPlatform
{
    public static bool CloudSupported => WindowsDesktop || Application.platform == RuntimePlatform.OSXPlayer
        || Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.Android
        || Application.platform == RuntimePlatform.IPhonePlayer;
    public static bool WindowsDesktop => Application.platform == RuntimePlatform.WindowsPlayer
        || Application.platform == RuntimePlatform.WindowsEditor;
    public static bool Browser => Application.platform == RuntimePlatform.WebGLPlayer;
    public const string DesktopMessage = "Available in the Windows desktop version. Local tasks and progress remain available.";
}
