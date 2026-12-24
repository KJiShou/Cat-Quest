using UnityEngine;

// Cloud access and the pet widget are independent of Windows-only services.
public static class AppPlatform
{
    public static bool CloudSupported => WindowsDesktop || MacDesktop || Application.isEditor
        || Application.platform == RuntimePlatform.Android
        || Application.platform == RuntimePlatform.IPhonePlayer;
    public static bool WindowsDesktop => Application.platform == RuntimePlatform.WindowsPlayer
        || (Application.platform == RuntimePlatform.WindowsEditor && !MobileMainNavigation.UseAdaptiveLayout);
    public static bool MacDesktop => Application.platform == RuntimePlatform.OSXPlayer
        || (Application.platform == RuntimePlatform.OSXEditor && !MobileMainNavigation.UseAdaptiveLayout);
    public static bool DesktopUpdates => WindowsDesktop || MacDesktop;
    public static bool SupportsPetWidget => WindowsDesktop || MacDesktop;
    public static bool Browser => Application.platform == RuntimePlatform.WebGLPlayer;
    public const string DesktopMessage = "Available in the Windows desktop version. Local tasks and progress remain available.";
}
