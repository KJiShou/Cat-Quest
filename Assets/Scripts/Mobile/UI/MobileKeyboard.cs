using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using TMPro;
using UnityEngine.Android;
using UnityEngine.EventSystems;
#endif

// The Android GameActivity can leave TouchScreenKeyboard.area empty even
// when the input method is covering part of the Unity surface.
internal static class MobileKeyboard
{
    public static float Height
    {
        get
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (frame != Time.frameCount)
            {
                frame = Time.frameCount;
                height = CurrentHeight();
            }
            return height;
#else
            return TouchScreenKeyboard.visible ? TouchScreenKeyboard.area.yMax : 0;
#endif
        }
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private static int frame = -1;
    private static float height, nextRead;
    private static volatile bool pending, unavailable;
    private static volatile float coveredFraction;
    private static int imeType;

    private static float CurrentHeight()
    {
        var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        bool focused = selected && selected.TryGetComponent<TMP_InputField>(out var input) && input.isFocused;
        if (!focused && !TouchScreenKeyboard.visible)
        {
            // Pressing a form button blurs the field before the pointer is
            // released. Keep the button under the finger until the click.
            var press = UnityEngine.InputSystem.Touchscreen.current?.primaryTouch.press;
            if (height > 0 && press != null && (press.isPressed || press.wasReleasedThisFrame)) return height;
            coveredFraction = 0;
            nextRead = 0;
            return 0;
        }

        float reported = TouchScreenKeyboard.visible ? TouchScreenKeyboard.area.yMax : 0;
        if (reported > 0) return reported;
        if (!pending && !unavailable && Time.unscaledTime >= nextRead)
        {
            nextRead = Time.unscaledTime + .1f;
            pending = true;
            AndroidApplication.InvokeOnUIThread(ReadInsets);
        }
        return Mathf.Round(coveredFraction * Screen.height);
    }

    private static void ReadInsets()
    {
        try
        {
            var activity = AndroidApplication.currentActivity;
            if (activity == null) return;
            using var window = activity.Call<AndroidJavaObject>("getWindow");
            using var view = window.Call<AndroidJavaObject>("getDecorView");
            int pixels = view.Call<int>("getHeight");
            if (pixels <= 0) return;
            if (imeType == 0)
            {
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                if (version.GetStatic<int>("SDK_INT") >= 30)
                {
                    using var types = new AndroidJavaClass("android.view.WindowInsets$Type");
                    imeType = types.CallStatic<int>("ime");
                }
                else imeType = -1;
            }
            if (imeType > 0)
            {
                using var root = view.Call<AndroidJavaObject>("getRootWindowInsets");
                if (root == null) return;
                using var insets = root.Call<AndroidJavaObject>("getInsets", imeType);
                coveredFraction = insets.Get<int>("bottom") / (float)pixels;
            }
            else
            {
                using var visible = new AndroidJavaObject("android.graphics.Rect");
                view.Call("getWindowVisibleDisplayFrame", visible);
                int bottom = pixels - visible.Get<int>("bottom");
                // Exclude the navigation bar on pre-Android 11 devices.
                coveredFraction = bottom > pixels * .15f ? bottom / (float)pixels : 0;
            }
        }
        catch (AndroidJavaException e)
        {
            coveredFraction = 0;
            unavailable = true;
            Debug.LogWarning("Unable to read Android keyboard insets. Using Unity keyboard bounds. " + e.Message);
        }
        finally
        {
            pending = false;
        }
    }
#endif
}
