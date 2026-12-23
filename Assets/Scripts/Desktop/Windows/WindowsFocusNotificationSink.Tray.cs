#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;

// The reminder icon and the route back to a hidden window have independent lifetimes.
public sealed partial class WindowsFocusNotificationSink
{
    bool menuRequested, hideRequested, interceptClose, endingSession;
    IntPtr subclassed, wake;
    double retryAt;
    static readonly UIntPtr HookId = new UIntPtr(0x4351);
    static readonly SubclassProc Hook = MainMessage;
    bool NeedsIcon => enabled || interceptClose || WindowsAppWindow.InTray;
    static bool TestPlayer => CompanionProtocol.HasArgument("--focus-smoke") || AccountBuildSmoke.Enabled ||
        AiBuildSmoke.Enabled || CompanionProtocol.HasArgument("--sqlite-crash") ||
        CompanionProtocol.HasArgument("--sqlite-performance") || CompanionProtocol.HasArgument("--save-smoke");
    static string WakeName {
        get {
#if DEVELOPMENT_BUILD
            if (CompanionProtocol.HasArgument("--focus-smoke") &&
                Guid.TryParse(CompanionProtocol.Argument("--smoke-resident"), out var run))
                return @"Local\CatQuest.TrayTest." + run.ToString("N");
#endif
            return TestPlayer ? null : @"Local\CatQuest.Restore." + Environment.UserName + "." + Application.productName;
        }
    }

    // Signal only an instance that was actually sent to the tray. A normal
    // second launch, test player or companion keeps its existing startup path.
    internal static bool WakeResident()
    {
        var name = WakeName;
        if (name == null) return false;
        var handle = OpenEventW(2, false, name);
        if (handle == IntPtr.Zero) return false;
        try { return SetEvent(handle); }
        finally { CloseHandle(handle); }
    }

    void RefreshTray()
    {
        if (CompanionProtocol.HasArgument("--companion")) return;
        var host = CompanionHost.Instance;
        interceptClose = host && host.FloatingPetOpen && GameDataManager.Instance && !GameDataManager.Instance.IsShuttingDown;
        if (!NeedsIcon) {
            if (window != IntPtr.Zero) ReleaseNative();
            return;
        }
        if (!Registered && Time.realtimeSinceStartupAsDouble >= retryAt) {
            retryAt = Time.realtimeSinceStartupAsDouble + 2;
            try {
                if (Initialize() && AddIcon()) retryAt = 0;
            } catch (Exception e) {
                LastError = "Windows tray icon unavailable: " + e.Message;
                if (WindowsAppWindow.InTray) Restore();
                ReleaseNative();
                return;
            }
        }
        IntPtr main = WindowsAppWindow.Handle;
        if (subclassed != main || !interceptClose) DetachHook();
        if (interceptClose && Registered && subclassed == IntPtr.Zero && main != IntPtr.Zero) {
            if (SetWindowSubclass(main, Hook, HookId, UIntPtr.Zero)) subclassed = main;
            else LastError = "Could not register close-to-tray.";
        }
    }

    [AOT.MonoPInvokeCallback(typeof(SubclassProc))]
    static IntPtr MainMessage(IntPtr target, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        var tray = owner;
        if (tray != null && !tray.disposed && target == tray.subclassed) {
            if (message == 0x0011) tray.endingSession = true; // WM_QUERYENDSESSION
            if (message == 0x0016) tray.endingSession = wParam != IntPtr.Zero;
            if (message == 0x0010 && !tray.endingSession && tray.interceptClose && tray.Registered) {
                tray.hideRequested = true;
                return IntPtr.Zero;
            }
        }
        return DefSubclassProc(target, message, wParam, lParam);
    }

    void ProcessTrayRequests()
    {
        if (wake != IntPtr.Zero && WaitForSingleObject(wake, 0) == 0) restoreRequested = true;
        if (hideRequested) {
            hideRequested = false;
            if (interceptClose && Registered && !endingSession && subclassed != IntPtr.Zero) {
                var name = WakeName;
                if (wake == IntPtr.Zero && name != null) wake = CreateEventW(IntPtr.Zero, false, false, name);
                WindowsAppWindow.InTray = true;
                ShowWindow(subclassed, 0);
            }
        }
        if (restoreRequested) { restoreRequested = false; Restore(); }
        if (menuRequested) {
            menuRequested = false;
            ShowTrayMenu();
        }
    }

    void Restore()
    {
        var target = WindowsAppWindow.Handle;
        if (target == IntPtr.Zero) { restoreRequested = true; return; }
        if (WindowsAppWindow.InTray || IsIconic(target))
            ShowWindow(target, IsIconic(target) ? 9 : 5);
        WindowsAppWindow.InTray = false;
        ReleaseWake();
        SetForegroundWindow(target);
    }

    void ShowTrayMenu()
    {
        if (!GetCursorPos(out var point)) return;
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero) { Restore(); return; }
        var host = CompanionHost.Instance;
        try {
            AppendMenuW(menu, 0, new UIntPtr(1), "Open Cat Quest");
            if (host && host.DesktopMode && host.IsUnlocked)
                AppendMenuW(menu, 0, new UIntPtr(2), host.IsOpen ? "Hide pet" : "Show pet");
            AppendMenuW(menu, 0x800, UIntPtr.Zero, null);
            AppendMenuW(menu, 0, new UIntPtr(3), "Exit Cat Quest");
            SetForegroundWindow(window);
            int action = TrackPopupMenu(menu, 0x102, point.x, point.y, 0, window, IntPtr.Zero);
            PostMessageW(window, 0, IntPtr.Zero, IntPtr.Zero);
            if (action == 1) Restore();
            if (action == 2 && host) host.SetEnabled(!host.IsOpen);
            if (action == 3) {
                // Let the existing exit guard display confirmation or retry a save.
                Restore();
                Application.Quit();
            }
        } finally { DestroyMenu(menu); }
    }

    void ReleaseWake()
    {
        if (wake != IntPtr.Zero) CloseHandle(wake);
        wake = IntPtr.Zero;
    }
    void DetachHook()
    {
        if (subclassed != IntPtr.Zero) RemoveWindowSubclass(subclassed, Hook, HookId);
        subclassed = IntPtr.Zero;
    }
    void DetachTray()
    {
        DetachHook();
        ReleaseWake();
        hideRequested = menuRequested = false;
    }

    delegate IntPtr SubclassProc(IntPtr w, uint msg, IntPtr wp, IntPtr lp, UIntPtr id, UIntPtr data);
    [StructLayout(LayoutKind.Sequential)] struct CursorPoint { public int x, y; }
    [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(IntPtr w, SubclassProc proc, UIntPtr id, UIntPtr data);
    [DllImport("comctl32.dll")] static extern bool RemoveWindowSubclass(IntPtr w, SubclassProc proc, UIntPtr id);
    [DllImport("comctl32.dll")] static extern IntPtr DefSubclassProc(IntPtr w, uint msg, IntPtr wp, IntPtr lp);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateEventW(IntPtr security, bool manual, bool initial, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenEventW(uint access, bool inherit, string name);
    [DllImport("kernel32.dll")] static extern bool SetEvent(IntPtr handle);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPoint point);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenuW(IntPtr menu, uint flags, UIntPtr id, string text);
    [DllImport("user32.dll")] static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr w, IntPtr rect);
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr w, uint msg, IntPtr wp, IntPtr lp);
}
#endif
