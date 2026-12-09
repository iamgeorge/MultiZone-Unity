using UnityEngine;

namespace MultiZone.View
{
    /// <summary>
    /// The clock of every animation and timer in the views: tweens, the orb's loops, the bubble's timers, toasts,
    /// pickers, the click guard, and Play. It is Unity's unscaled time, so the demo runs at the speed of real time.
    ///
    /// The recorder of the talk clips (MZClipRecorder) sets FixedStep to 1/30. The clock then moves exactly 1/30 s
    /// per frame, however long a frame takes to render and save, so a clip plays at the right speed. Time.captureFramerate
    /// does this for Time.time but not for unscaled time. When FixedStep goes back to 0, the clock follows unscaled time
    /// again from where it was, so it never jumps and never runs backward.
    /// </summary>
    public static class MZTime
    {
        static float fixedStep;
        static float fixedBase;
        static int fixedBaseFrame;
        static float offset;

        /// <summary>The current time in seconds. It is the same for the whole frame.</summary>
        public static float Now => fixedStep > 0f
            ? fixedBase + (Time.frameCount - fixedBaseFrame) * fixedStep
            : Time.unscaledTime + offset;

        /// <summary>The seconds since the last frame.</summary>
        public static float Delta => fixedStep > 0f ? fixedStep : Time.unscaledDeltaTime;

        /// <summary>When above 0, the clock moves exactly this many seconds per frame. The default, 0, follows unscaled time.</summary>
        public static float FixedStep
        {
            get => fixedStep;
            set
            {
                float now = Now;
                float step = Mathf.Max(0f, value);
                if (step > 0f)
                {
                    fixedBase = now;
                    fixedBaseFrame = Time.frameCount;
                }
                else offset = now - Time.unscaledTime;
                fixedStep = step;
            }
        }
    }
}
