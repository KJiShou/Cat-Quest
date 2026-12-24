#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.InputSystem;

// With only the new input backend, this Unity Android player stays at its
// startup orientation. Use the phone's raw axes so rotating the UI cannot
// feed the new orientation back into the sensor reading.
internal static class MobileAutoRotation
{
    private static Accelerometer sensor;
    private static bool enabledHere, landscapeDevice;
    private static ScreenOrientation? pending;
    private static double lastSample, nextRequest;

    public static void Start(Accelerometer device)
    {
        Stop();
        sensor = device;
        enabledHere = !device.enabled;
        if (enabledHere) InputSystem.EnableDevice(device);
        lastSample = nextRequest = 0;
        pending = null;
        InputSystem.onAfterUpdate += ReadOrientation;
    }

    public static void Stop()
    {
        if (sensor == null) return;
        InputSystem.onAfterUpdate -= ReadOrientation;
        if (enabledHere && sensor.added) InputSystem.DisableDevice(sensor);
        sensor = null;
    }

    private static void ReadOrientation()
    {
        if (!sensor.added || sensor.lastUpdateTime <= lastSample) return;
        if (!Application.isFocused)
        {
            pending = null;
            return;
        }
        try
        {
            if (lastSample == 0)
            {
                // Some tablets have landscape as their natural (rotation zero) orientation.
                using var manager = AndroidApplication.currentActivity.Call<AndroidJavaObject>("getWindowManager");
                using var display = manager.Call<AndroidJavaObject>("getDefaultDisplay");
                bool sideways = (display.Call<int>("getRotation") & 1) != 0;
                landscapeDevice = (Screen.width > Screen.height) != sideways;
            }
            lastSample = sensor.lastUpdateTime;
            var raw = sensor.acceleration.ReadUnprocessedValue();
            var direction = landscapeDevice ? new Vector3(raw.y, raw.x, raw.z) : raw;
            var target = GetOrientation(direction);

            // Require a stable direction, even on devices sampling faster than 5 Hz.
            if (target != pending)
            {
                pending = target;
                nextRequest = lastSample + 0.15;
                return;
            }
            if (!target.HasValue || target == Screen.orientation || lastSample < nextRequest) return;

            // Only query Android if a rotation is due. Recheck when the user
            // unlocks rotation without moving the device.
            nextRequest = lastSample + 1;
            using var settings = new AndroidJavaClass("android.provider.Settings$System");
            using var resolver = AndroidApplication.currentActivity.Call<AndroidJavaObject>("getContentResolver");
            if (settings.CallStatic<int>("getInt", resolver, "accelerometer_rotation", 0) != 0)
                Screen.orientation = target.Value;
        }
        catch (AndroidJavaException e)
        {
            Debug.LogWarning("Android auto-rotation unavailable: " + e.Message);
            Stop();
        }
    }

    private static ScreenOrientation? GetOrientation(Vector3 gravity)
    {
        // Hold the previous view when flat or close to a diagonal.
        float x = Mathf.Abs(gravity.x), y = Mathf.Abs(gravity.y);
        float length = gravity.magnitude;
        if (Mathf.Max(x, y) < length * .6f || Mathf.Abs(x - y) <= length * .16f)
            return null;
        if (x > y) return gravity.x > 0 ? ScreenOrientation.LandscapeLeft : ScreenOrientation.LandscapeRight;
        return gravity.y > 0 ? ScreenOrientation.Portrait : ScreenOrientation.PortraitUpsideDown;
    }
}
#endif
