using System.Reflection;
using Unity.PolySpatial;
using UnityEditor;
using UnityEngine;

namespace MultiZone.EditorTools
{
    /// <summary>
    /// Play to Device settings for the lowest delay between the hand and the headset. Runs when the Editor loads the
    /// scripts and logs a line when it changes something.
    ///
    /// - "Dynamically Adjust FPS" is turned off. It halves the Editor's frame rate whenever the headset falls a few
    ///   frames behind (for example while it receives an image), blocks any increase for 5 seconds, and then climbs
    ///   back 20% per second. On Wi-Fi this kept the Editor slow, and every slow Editor frame is delay.
    /// - "Limit Frames Per Second" stays on, at 60. PolySpatial asks for a limit below the headset's rate (90), so
    ///   the Editor does not flood the network with frames the headset cannot show.
    ///
    /// The settings are PolySpatial's own (UserSettings/PolySpatialUserSettings.asset). Their setters are internal,
    /// so this sets them by reflection, which also saves the file.
    /// </summary>
    [InitializeOnLoad]
    static class MZPlayToDeviceSpeed
    {
        public const int FrameLimit = 60;

        static MZPlayToDeviceSpeed()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += Apply;
        }

        [MenuItem("MultiZone/Set Play to Device for Speed")]
        static void Apply()
        {
            var s = PolySpatialUserSettings.Instance;
            if (s == null) return;
            bool changed = false;
            changed |= Set(s, "PlayToDeviceDynamicallyAdjustFPSEnable", false);
            changed |= Set(s, "PlayToDeviceLimitFPSEnable", true);
            changed |= Set(s, "PlayToDeviceLimitFPS", FrameLimit);
            if (changed) Debug.Log("[MZ] Play to Device: fixed " + FrameLimit + " frames per second, dynamic frame rate off.");
        }

        static bool Set<T>(object target, string property, T value)
        {
            var p = target.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (p == null) { Debug.LogWarning("[MZ] PolySpatial setting not found: " + property); return false; }
            var now = p.GetValue(target);
            if (Equals(now, value)) return false;
            p.SetValue(target, value);
            return true;
        }
    }
}
