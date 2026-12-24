using UnityEngine;
using UnityEngine.InputSystem;

// Shared shortcuts for the phone UI and the editor. Android Back arrives as Escape.
internal static class UiInput
{
    public static bool BackPressed => Keyboard.current?.escapeKey.wasPressedThisFrame == true;
    public static bool TabPressed => Keyboard.current?.tabKey.wasPressedThisFrame == true;
    public static bool ShiftHeld => Keyboard.current?.shiftKey.isPressed == true;
    public static bool PageUpPressed => Keyboard.current?.pageUpKey.wasPressedThisFrame == true;
    public static bool PageDownPressed => Keyboard.current?.pageDownKey.wasPressedThisFrame == true;

    // Android can add a keyboard on the very first Back gesture. Register the
    // controls before a down and up can both arrive in one input update.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void InitializeDevices()
    {
        StopTracking();
        InputSystem.onDeviceChange += OnDeviceChange;
        Application.quitting += StopTracking;
        foreach (var device in InputSystem.devices)
            OnDeviceChange(device, InputDeviceChange.Added);
    }

    private static void StopTracking()
    {
        InputSystem.onDeviceChange -= OnDeviceChange;
        Application.quitting -= StopTracking;
#if UNITY_ANDROID && !UNITY_EDITOR
        MobileAutoRotation.Stop();
#endif
    }

    private static void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (change != InputDeviceChange.Added) return;
        // ButtonControl starts tracking within-frame transitions on its first read.
        if (device is Keyboard keyboard) _ = keyboard.escapeKey.wasPressedThisFrame;
        if (device is Touchscreen screen) _ = screen.primaryTouch.press.wasPressedThisFrame;
#if UNITY_ANDROID && !UNITY_EDITOR
        if (device is Accelerometer sensor) MobileAutoRotation.Start(sensor);
#endif
    }

    // One primary press even if both a touchscreen and a mouse are connected.
    public static bool TryGetPrimaryPress(out Vector2 position)
    {
        var touch = Touchscreen.current?.primaryTouch;
        if (touch?.press.wasPressedThisFrame == true)
        {
            position = touch.startPosition.ReadValue();
            return true;
        }

        var mouse = Mouse.current;
        if (mouse?.leftButton.wasPressedThisFrame == true)
        {
            position = mouse.position.ReadValue();
            return true;
        }

        position = default;
        return false;
    }
}
