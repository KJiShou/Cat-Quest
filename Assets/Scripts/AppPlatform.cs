using UnityEngine;

// Capabilities are separate: the Mac pet doesn't enable Windows services.
public static class AppPlatform
{
    public static bool WindowsDesktop => Application.platform == RuntimePlatform.WindowsPlayer
        || Application.platform == RuntimePlatform.WindowsEditor;
    public static bool MacDesktop => Application.platform == RuntimePlatform.OSXPlayer
        || Application.platform == RuntimePlatform.OSXEditor;
    public static bool SupportsPetWidget => WindowsDesktop || MacDesktop;
    public static bool Browser => Application.platform == RuntimePlatform.WebGLPlayer;
    public const string DesktopMessage = "Available in the Windows desktop version. Local tasks and progress remain available.";
}
