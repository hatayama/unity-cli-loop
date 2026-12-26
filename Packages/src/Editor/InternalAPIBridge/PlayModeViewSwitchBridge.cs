using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Which kind of Play Mode view a window is. Other covers third-party PlayModeView subclasses.
    /// </summary>
    public enum PlayModeViewKind
    {
        None,
        GameView,
        Simulator,
        Other,
    }

    /// <summary>
    /// Swaps the main Play Mode view tab between the Game view and the Device Simulator the same
    /// way the Game view's own dropdown does, and drives the simulated device rotation.
    /// PlayModeView is reached directly (friend assembly); the Device Simulator module keeps its
    /// internals hidden from this assembly, so those members are reached through reflection.
    /// </summary>
    public static class PlayModeViewSwitchBridge
    {
        private const string SimulatorWindowFullName = "UnityEditor.DeviceSimulation.SimulatorWindow";
        private const string LastFocusedViewFieldName = "s_LastFocused";
        private const string DeviceLoaderFullName = "UnityEditor.DeviceSimulation.DeviceLoader";
        private const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;
        private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        public static PlayModeViewKind GetMainViewKind()
        {
            PlayModeView view = PlayModeView.GetMainPlayModeView();
            if (view == null)
            {
                return PlayModeViewKind.None;
            }

            if (view is GameView)
            {
                return PlayModeViewKind.GameView;
            }

            if (TryResolveSimulatorType(out Type simulatorType) && view.GetType() == simulatorType)
            {
                return PlayModeViewKind.Simulator;
            }

            return PlayModeViewKind.Other;
        }

        public static bool IsSimulatorAvailable()
        {
            return TryResolveSimulatorType(out _);
        }

        /// <summary>
        /// The window that currently serves as the main Play Mode view.
        /// Precondition: <see cref="GetMainViewKind"/> is not None.
        /// </summary>
        public static EditorWindow GetMainViewWindow()
        {
            PlayModeView view = PlayModeView.GetMainPlayModeView();
            if (view == null)
            {
                throw new InvalidOperationException("No Play Mode view is open.");
            }

            return view;
        }

        /// <summary>
        /// Makes Unity forget the main Play Mode view once its window has closed. Returns false when there was nothing
        /// to forget, such as when the view is still open or another one took its place.
        /// </summary>
        // Why: Unity keeps the closed window as the last focused view, and UI Toolkit in Unity 6 reads the size
        // of that window behind a null check that a destroyed window passes, so runtime panels stay laid out for a
        // window that is gone.
        public static bool ForgetClosedMainView()
        {
            PlayModeView view = PlayModeView.GetMainPlayModeView();
            bool isClosedWindow = view is object && view == null;
            if (!isClosedWindow)
            {
                return false;
            }

            FieldInfo lastFocusedView = typeof(PlayModeView).GetField(
                LastFocusedViewFieldName,
                BindingFlags.Static | BindingFlags.NonPublic);
            if (lastFocusedView == null)
            {
                throw new InvalidOperationException("This Unity version does not expose the last focused Play Mode view.");
            }

            lastFocusedView.SetValue(null, null);
            return true;
        }

        /// <summary>
        /// Replaces the main Play Mode view tab in place with a window of the target kind and
        /// returns that new window.
        /// Precondition: target is GameView or Simulator, a main view exists, and it is not already
        /// of the target kind.
        /// </summary>
        public static EditorWindow SwapMainViewTo(PlayModeViewKind target)
        {
            Type targetType = ResolveWindowType(target);
            PlayModeView main = (PlayModeView)GetMainViewWindow();
            if (main.GetType() == targetType)
            {
                throw new InvalidOperationException($"The main Play Mode view is already a {targetType.Name}.");
            }

            // SwapMainWindow returns nothing, and right after it GetMainPlayModeView can still name the
            // old window (it is destroyed later while playing), so the new window is found as the one
            // that appeared in the registry.
            HashSet<PlayModeView> before = new();
            foreach (PlayModeView window in PlayModeView.GetAllPlayModeViewWindows())
            {
                if (window != null)
                {
                    before.Add(window);
                }
            }

            main.SwapMainWindow(targetType);

            foreach (PlayModeView window in PlayModeView.GetAllPlayModeViewWindows())
            {
                if (window != null && window.GetType() == targetType && !before.Contains(window))
                {
                    return window;
                }
            }

            throw new InvalidOperationException($"The Play Mode view did not switch to {targetType.Name}.");
        }

        /// <summary>
        /// Opens a window of the target kind when no Play Mode view exists.
        /// Precondition: <see cref="GetMainViewKind"/> is None.
        /// </summary>
        public static EditorWindow OpenView(PlayModeViewKind target)
        {
            Type targetType = ResolveWindowType(target);
            // focus: false — the default overload focuses the window, which brings Unity to the front
            // and defeats the background Play focus suppression.
            return EditorWindow.GetWindow(targetType, false, null, false);
        }

        /// <summary>
        /// Rotates the simulated device and applies the change so that the rendered orientation is
        /// current when it is read next. Returns false when this Unity version exposes none of the
        /// members involved; nothing is invoked in that case.
        /// </summary>
        public static bool TrySetSimulatorRotation(EditorWindow simulatorWindow, int degrees)
        {
            Debug.Assert(simulatorWindow != null, "simulatorWindow must not be null");

            object main = GetPropertyValue(simulatorWindow, "main", PublicInstance);
            object userInterface = GetPropertyValue(main, "userInterface", PublicInstance);
            MethodInfo rotationSetter = userInterface?.GetType()
                .GetProperty("Rotation", AnyInstance)
                ?.GetSetMethod(true);
            object screenSimulation = GetPropertyValue(main, "ScreenSimulation", PublicInstance);
            MethodInfo applyChanges = screenSimulation?.GetType().GetMethod("ApplyChanges", PublicInstance);
            if (rotationSetter == null || applyChanges == null)
            {
                return false;
            }

            InvokeUnwrapped(() => rotationSetter.Invoke(userInterface, new object[] { degrees }));
            // The rotation only requests an orientation; the Simulator applies it on its next repaint,
            // which may not come while the Editor is unfocused. Applying it here makes the orientation
            // readable right away.
            InvokeUnwrapped(() => applyChanges.Invoke(screenSimulation, null));
            return true;
        }

        /// <summary>
        /// The orientation the simulated screen renders, as the ScreenOrientation member name, or null
        /// when it cannot be read.
        /// </summary>
        public static string GetSimulatorRenderedOrientation(EditorWindow simulatorWindow)
        {
            Debug.Assert(simulatorWindow != null, "simulatorWindow must not be null");

            object main = GetPropertyValue(simulatorWindow, "main", PublicInstance);
            object screenSimulation = GetPropertyValue(main, "ScreenSimulation", PublicInstance);
            object orientation = GetPropertyValue(screenSimulation, "orientation", PublicInstance);
            if (orientation is ScreenOrientation value)
            {
                return OrientationName(value);
            }

            return orientation?.ToString();
        }

        /// <summary>
        /// Friendly names of every device the Simulator can show, in the Simulator's own order.
        /// Precondition: <see cref="IsSimulatorAvailable"/>. Throws when this Unity version does not
        /// expose the device loader: selecting a device was asked for explicitly, so unlike the
        /// rotation it is not silently skipped.
        /// </summary>
        public static string[] LoadSimulatorDeviceNames()
        {
            if (!TryResolveSimulatorType(out Type simulatorType))
            {
                throw new InvalidOperationException("The Device Simulator is not available in this Editor.");
            }

            Type loader = simulatorType.Assembly.GetType(DeviceLoaderFullName);
            MethodInfo loadDevices = loader?.GetMethod("LoadDevices", PublicStatic);
            if (loadDevices == null)
            {
                throw new InvalidOperationException("The Device Simulator in this Unity version does not expose its device list.");
            }

            Array devices = (Array)InvokeUnwrapped(() => loadDevices.Invoke(null, null));
            string[] names = new string[devices.Length];
            for (int index = 0; index < devices.Length; index++)
            {
                names[index] = DeviceName(devices.GetValue(index));
            }

            return names;
        }

        /// <summary>
        /// Friendly name of the device the Simulator shows, or null when it cannot be read.
        /// </summary>
        public static string GetSimulatorDeviceName(EditorWindow simulatorWindow)
        {
            Debug.Assert(simulatorWindow != null, "simulatorWindow must not be null");

            object main = GetPropertyValue(simulatorWindow, "main", PublicInstance);
            object current = GetPropertyValue(main, "currentDevice", PublicInstance);
            return current == null ? null : DeviceName(current);
        }

        /// <summary>
        /// Closes the main Play Mode view and forgets it, so Play Mode renders without a view. Precondition: a
        /// main view is open.
        /// </summary>
        public static void CloseMainView()
        {
            EditorWindow window = GetMainViewWindow();
            Debug.Assert(window != null, "a main view must be open");
            window.Close();
            ForgetClosedMainView();
        }

        /// <summary>
        /// Dots per inch of the screen the Simulator shows, or null when this Unity version does not expose it.
        /// </summary>
        public static float? GetSimulatorScreenDpi(EditorWindow simulatorWindow)
        {
            Debug.Assert(simulatorWindow != null, "simulatorWindow must not be null");

            object main = GetPropertyValue(simulatorWindow, "main", PublicInstance);
            object screen = GetPropertyValue(main, "currentScreen", PublicInstance);
            object dpi = screen?.GetType().GetField("dpi", PublicInstance)?.GetValue(screen);
            return dpi is float value ? value : (float?)null;
        }

        /// <summary>
        /// Shows the named device. Precondition: friendlyName is one of
        /// <see cref="LoadSimulatorDeviceNames"/>. Nothing happens when it is already shown. Throws
        /// when the window's own device list does not contain the name.
        /// </summary>
        public static void SetSimulatorDevice(EditorWindow simulatorWindow, string friendlyName)
        {
            Debug.Assert(simulatorWindow != null, "simulatorWindow must not be null");
            Debug.Assert(!string.IsNullOrEmpty(friendlyName), "friendlyName must not be empty");

            object main = GetPropertyValue(simulatorWindow, "main", PublicInstance);
            Array devices = GetPropertyValue(main, "devices", PublicInstance) as Array;
            PropertyInfo deviceIndex = main?.GetType().GetProperty("deviceIndex", PublicInstance);
            if (devices == null || deviceIndex == null)
            {
                throw new InvalidOperationException("The Device Simulator in this Unity version does not expose its device selection.");
            }

            int wanted = IndexOfDevice(devices, friendlyName);
            if (wanted < 0)
            {
                throw new InvalidOperationException($"The Device Simulator has no device named \"{friendlyName}\".");
            }

            // The setter rebuilds the screen simulation even for the same index; the Simulator's own
            // dropdown skips that case too.
            int currentIndex = (int)InvokeUnwrapped(() => deviceIndex.GetValue(main));
            if (currentIndex == wanted)
            {
                return;
            }

            InvokeUnwrapped(() =>
            {
                deviceIndex.SetValue(main, wanted);
                return null;
            });
        }

        private static int IndexOfDevice(Array devices, string friendlyName)
        {
            for (int index = 0; index < devices.Length; index++)
            {
                if (string.Equals(DeviceName(devices.GetValue(index)), friendlyName, StringComparison.Ordinal))
                {
                    return index;
                }
            }

            return -1;
        }

        // DeviceInfoAsset.deviceInfo and DeviceInfo.friendlyName are public fields, not properties.
        private static string DeviceName(object deviceInfoAsset)
        {
            object info = GetFieldValue(deviceInfoAsset, "deviceInfo");
            return GetFieldValue(info, "friendlyName") as string;
        }

        private static object GetFieldValue(object target, string fieldName)
        {
            if (target == null)
            {
                return null;
            }

            FieldInfo field = target.GetType().GetField(fieldName, PublicInstance);
            if (field == null)
            {
                return null;
            }

            return field.GetValue(target);
        }

        // ScreenOrientation still declares the obsolete alias Landscape with the same value as
        // LandscapeLeft, and Enum.ToString does not promise which of two equal names it picks.
        private static string OrientationName(ScreenOrientation value)
        {
            switch (value)
            {
                case ScreenOrientation.Portrait:
                    return "Portrait";
                case ScreenOrientation.PortraitUpsideDown:
                    return "PortraitUpsideDown";
                case ScreenOrientation.LandscapeLeft:
                    return "LandscapeLeft";
                case ScreenOrientation.LandscapeRight:
                    return "LandscapeRight";
                default:
                    return value.ToString();
            }
        }

        private static object GetPropertyValue(object target, string propertyName, BindingFlags flags)
        {
            if (target == null)
            {
                return null;
            }

            PropertyInfo property = target.GetType().GetProperty(propertyName, flags);
            if (property == null)
            {
                return null;
            }

            return InvokeUnwrapped(() => property.GetValue(target));
        }

        private static Type ResolveWindowType(PlayModeViewKind kind)
        {
            if (kind == PlayModeViewKind.GameView)
            {
                return typeof(GameView);
            }

            if (kind == PlayModeViewKind.Simulator)
            {
                if (!TryResolveSimulatorType(out Type simulatorType))
                {
                    throw new InvalidOperationException("The Device Simulator is not available in this Editor.");
                }

                return simulatorType;
            }

            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only GameView and Simulator can be opened.");
        }

        private static bool TryResolveSimulatorType(out Type simulatorType)
        {
            foreach (Type windowType in PlayModeView.GetAvailableWindowTypes().Keys)
            {
                if (windowType.FullName == SimulatorWindowFullName)
                {
                    simulatorType = windowType;
                    return true;
                }
            }

            simulatorType = null;
            return false;
        }

        // Reflection wraps exceptions thrown by the target in TargetInvocationException, whose message
        // says nothing; rethrow Unity's own exception so the tool error carries its reason.
        private static object InvokeUnwrapped(Func<object> invocation)
        {
            try
            {
                return invocation();
            }
            catch (TargetInvocationException exception) when (exception.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        }
    }
}
