using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>The orb's states.</summary>
    public enum MZOrbState
    {
        /// <summary>The viewer has no open line.</summary>
        Rest,
        /// <summary>An open line that the viewer has not seen. The orb grows, glows, and sends out ripples.</summary>
        HasLine,
        /// <summary>The first 1.2 s after the bubble opens.</summary>
        Speaking,
        /// <summary>The bubble is open and has no answer yet.</summary>
        Waiting,
        /// <summary>Right after the viewer pressed a button in the bubble.</summary>
        Done,
        /// <summary>20 s passed with no answer, and the bubble closed. A pinch opens it again.</summary>
        Folded,
    }

    /// <summary>
    /// The agent's orb in the simple demo: a small glowing disc under the Everyone zone whose colors swirl slowly.
    /// It exists only in the viewer's own space, and it shows the viewer's own state, read from their open cards and
    /// their spoken flag (MZCard.spoken). When it has a line, it grows, glows, and ripples, and 2 s later the bubble
    /// (MZCaptionView) shows the line. A pinch on it (its rim is the target) opens the bubble at once, or brings back a
    /// line the viewer put away with "Not now".
    ///
    /// It is made of layered images on one nested canvas (sorting order 35), from back to front: halo, ripple, base,
    /// swirl, three color blobs on rotors, core, rim, and shine. uGUI blends colors and cannot add light, so the
    /// colors sit on a dark base. Each blob's radius plus its offset stays inside the base, and the soft sprite
    /// fades to nothing at its edge, so no color spills past the disc and no mask is needed.
    ///
    /// Update drives every loop (rotors, swirl, pulse, float, and ripples) with sine waves on MZTime (unscaled time). A loop
    /// never goes through MZTween, because the PlayMode tests wait until MZTween.ActiveCount is 0. Loops change only
    /// transforms; colors change only in the short tweens between states and during each 1.2 s ripple, because
    /// PolySpatial sends a new mesh to the headset each time a graphic's color changes. Frozen stops every loop at
    /// phase 0, so screenshots are the same on every run.
    /// </summary>
    public sealed class MZOrbView : MonoBehaviour
    {
        public const int SortingOrder = 35;
        public const float BaseSize = 100f;
        public const float RestScale = 0.85f;
        public const float LineScale = 1.15f;
        public const float FoldedScale = 1f;
        public const float SpeakingTime = 1.2f;
        public const float DoneTime = 0.55f;
        public const float RippleTime = 1.2f;
        public const float RippleGap = 4f;
        public const int RippleCount = 3;
        /// <summary>The canvas is square and this wide, room for the halo at its largest.</summary>
        public const float CanvasSize = 260f;

        // Alphas. The spec's values were chosen for sRGB mockups, but the scene blends colors in linear space, where
        // a magenta halo at 0.30 vanished on a light room and white layers over the navy base came out pale gray.
        // These values give about the look of the mockups.
        public const float HaloLine = 0.85f, HaloWaiting = 0.60f, HaloFolded = 0.45f;
        public const float CoreAlpha = 0.25f, RimAlpha = 0.12f, ShineAlpha = 0.35f;

        /// <summary>Stops every loop at phase 0, for screenshots that are the same on every run.</summary>
        public static bool Frozen;

        public MZOrbState State { get; private set; } = MZOrbState.Rest;
        /// <summary>MZTime.Now when the current state began.</summary>
        public float StateSince { get; private set; }
        /// <summary>The viewer's line that the orb holds, or null.</summary>
        public string CardId { get; private set; }
        public RectTransform Root { get; private set; }
        /// <summary>The dark disc under the colors.</summary>
        public Image Base { get; private set; }
        /// <summary>
        /// The pinch target: the thin white rim, as large as the base, on its own object, because PolySpatial does not
        /// make a graphic on the same object as a Canvas a pinch target. The system's gaze highlight brightens the
        /// rim, so a person can see that the orb takes a pinch; on the dark base under the colors it would not show.
        /// </summary>
        public Image Target { get; private set; }
        public Button TargetButton { get; private set; }
        public CanvasGroup Group { get; private set; }
        /// <summary>How fast the rotors turn now, as a multiple of their base speed.</summary>
        public float RotorSpeed => rotorSpeed;
        public float SwirlAngle => swirlAngle;

        MZWorld world;
        RectTransform pulse, rotorA, rotorB, rotorC, swirl, core, shine, ripple;
        Image halo, rippleImage;
        float angleA, angleB, angleC, swirlAngle;
        float rotorSpeed = 0.6f, rotorTarget = 0.6f;
        float rippleStart = -1f, nextRipple;
        int ripplesLeft;
        float doneUntil = -1f;
        float haloAlpha;
        string viewer;

        /// <summary>Builds the orb on its canvas (the LowerCenter slot of the simple demo).</summary>
        public static MZOrbView Create(MZWorld world, RectTransform canvasRoot)
        {
            var v = canvasRoot.gameObject.AddComponent<MZOrbView>();
            v.world = world;
            v.Build(canvasRoot);
            return v;
        }

        void Build(RectTransform canvasRoot)
        {
            var theme = MZTheme.Current;
            Root = MZUI.Node("Orb", canvasRoot);
            Root.anchorMin = Root.anchorMax = Root.pivot = new Vector2(0.5f, 0.5f);
            Root.sizeDelta = new Vector2(BaseSize, BaseSize);
            Root.anchoredPosition3D = Vector3.zero;
            MZUI.Overlay(Root.gameObject, SortingOrder, true);
            Group = Root.gameObject.AddComponent<CanvasGroup>();

            pulse = Centered(Root, "Pulse", BaseSize);
            halo = Layer(pulse, "Halo", theme.soft, MZTheme.WithAlpha(theme.agentMagenta, 0f), 210f);
            rippleImage = Layer(pulse, "Ripple", theme.ring, new Color(1f, 1f, 1f, 0f), 100f);
            ripple = rippleImage.rectTransform;
            ripple.gameObject.SetActive(false);
            Base = Layer(pulse, "Base", theme.circle, MZTheme.WithAlpha(theme.orbBase, 0.95f), BaseSize);
            swirl = Layer(pulse, "Swirl", theme.swirl, new Color(1f, 1f, 1f, 0.9f), 94f).rectTransform;
            rotorA = Rotor(pulse, "Rotor A", theme.soft, MZTheme.WithAlpha(theme.agentMagenta, 0.8f), 64f, new Vector2(16f, 0f));
            rotorB = Rotor(pulse, "Rotor B", theme.soft, MZTheme.WithAlpha(theme.agentCyan, 0.75f), 58f, new Vector2(-12.7f, 12.7f));
            rotorC = Rotor(pulse, "Rotor C", theme.soft, MZTheme.WithAlpha(theme.agentOrange, 0.6f), 50f, new Vector2(-10f, -17.3f));
            core = Layer(pulse, "Core", theme.soft, new Color(1f, 1f, 1f, CoreAlpha), 40f).rectTransform;
            // The rim is white, and the button's colors give it its alpha: RimAlpha at rest, full white under the
            // gaze highlight.
            Target = Layer(pulse, "Rim", theme.ring, Color.white, 102f);
            TargetButton = MZUI.AddButton(Target, OnPinch);
            var colors = TargetButton.colors;
            colors.normalColor = new Color(1f, 1f, 1f, RimAlpha);
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(1f, 1f, 1f, 0.6f);
            TargetButton.colors = colors;
            shine = Layer(pulse, "Shine", theme.soft, new Color(1f, 1f, 1f, ShineAlpha), 26f).rectTransform;
            shine.anchoredPosition = new Vector2(-20f, 22f);

            Snap();
        }

        static RectTransform Centered(Transform parent, string name, float size)
        {
            var rt = MZUI.Node(name, parent);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        static Image Layer(Transform parent, string name, Sprite sprite, Color color, float size)
        {
            var img = MZUI.Img(parent, name, sprite, color, false);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = Vector2.zero;
            return img;
        }

        /// <summary>An empty rotor at the center with one color blob at an offset. Turning the rotor swirls the blob around the center.</summary>
        static RectTransform Rotor(Transform parent, string name, Sprite sprite, Color color, float size, Vector2 offset)
        {
            var rotor = Centered(parent, name, 1f);
            var blob = Layer(rotor, "Blob", sprite, color, size);
            blob.rectTransform.anchoredPosition = offset;
            return rotor;
        }

        // ------------------------------------------------------------------ state

        /// <summary>The state the model and the bubble call for now, and the line it is about.</summary>
        MZOrbState Desired(out MZCard line)
        {
            line = world != null ? world.LineFor(world.Viewer) : null;
            var caption = world != null ? world.Caption : null;
            float now = MZTime.Now;
            if (caption != null && caption.HasLine)
            {
                if (State == MZOrbState.Waiting) return MZOrbState.Waiting;
                return State == MZOrbState.Speaking && now - StateSince >= SpeakingTime ? MZOrbState.Waiting : MZOrbState.Speaking;
            }
            if (now < doneUntil) return MZOrbState.Done;
            if (line == null) return MZOrbState.Rest;
            return line.spoken ? MZOrbState.Folded : MZOrbState.HasLine;
        }

        /// <summary>Reads the state again from the viewer's open cards and the bubble, and moves to it with a short tween.</summary>
        public void Refresh()
        {
            if (world == null || Root == null) return;
            if (viewer != world.Viewer) { Snap(); return; }
            var want = Desired(out var line);
            CardId = line != null ? line.id : null;
            if (want != State) Enter(want, Application.isPlaying);
        }

        /// <summary>Takes the state of the current viewer at once, with no tween. Used after a viewer change.</summary>
        public void Snap()
        {
            if (world == null || Root == null) return;
            viewer = world.Viewer;
            doneUntil = -1f;
            State = MZOrbState.Rest;
            var want = Desired(out var line);
            CardId = line != null ? line.id : null;
            Enter(want, false);
        }

        void Enter(MZOrbState s, bool animate)
        {
            var theme = MZTheme.Current;
            var old = State;
            State = s;
            StateSince = MZTime.Now;
            float scale, alpha, haloTo;
            switch (s)
            {
                case MZOrbState.HasLine: scale = LineScale; alpha = 1f; haloTo = HaloLine; rotorTarget = 1f; break;
                case MZOrbState.Speaking: scale = LineScale; alpha = 1f; haloTo = HaloLine; rotorTarget = 1.5f; break;
                case MZOrbState.Waiting: scale = LineScale; alpha = 1f; haloTo = HaloWaiting; rotorTarget = 1.2f; break;
                case MZOrbState.Folded: scale = FoldedScale; alpha = 1f; haloTo = HaloFolded; rotorTarget = 1f; break;
                case MZOrbState.Done: scale = RestScale; alpha = 0.75f; haloTo = 0f; rotorTarget = 0.6f; break;
                default: scale = RestScale; alpha = 0.75f; haloTo = 0f; rotorTarget = 0.6f; break;
            }
            ripplesLeft = s == MZOrbState.HasLine ? RippleCount : 0;
            nextRipple = MZTime.Now + 0.25f;
            if (s != MZOrbState.HasLine) StopRipple();

            Color haloColor = MZTheme.WithAlpha(theme != null ? theme.agentMagenta : MZTheme.AgentMagenta, haloTo);
            if (!animate)
            {
                MZTween.KillTree(Root);
                Root.localScale = Vector3.one * scale;
                Group.alpha = alpha;
                if (Mathf.Abs(haloAlpha - haloTo) > 0.001f || halo.color != haloColor) halo.color = haloColor;
                haloAlpha = haloTo;
                shine.localScale = Vector3.one;
                rotorSpeed = rotorTarget;
                return;
            }

            if (s == MZOrbState.HasLine)
            {
                // Grows to 115 mm in 0.45 s with a small overshoot.
                MZTween.Scale(Root, Vector3.one * (LineScale + 0.06f), 0.3f, () => { if (Root != null) MZTween.Scale(Root, Vector3.one * LineScale, 0.15f); });
            }
            else if (s == MZOrbState.Done)
            {
                // A nod to 1.1 times, then down to 85 mm, and one flash of the shine.
                float from = Root.localScale.x;
                MZTween.Scale(Root, Vector3.one * (from * 1.1f), 0.12f, () => { if (Root != null) MZTween.Scale(Root, Vector3.one * RestScale, 0.4f); });
                MZTween.Scale(shine, Vector3.one * 1.8f, 0.12f, () => { if (shine != null) MZTween.Scale(shine, Vector3.one, 0.13f); });
            }
            else if (Mathf.Abs(Root.localScale.x - scale) > 0.001f) MZTween.Scale(Root, Vector3.one * scale, old == MZOrbState.Done ? 0.3f : 0.4f);
            if (Mathf.Abs(Group.alpha - alpha) > 0.001f) MZTween.Alpha(Group, alpha, s == MZOrbState.Done ? 0.4f : 0.35f);
            if (Mathf.Abs(haloAlpha - haloTo) > 0.001f) MZTween.Tint(halo, haloColor, s == MZOrbState.Done ? 0.4f : 0.35f);
            haloAlpha = haloTo;
        }

        /// <summary>The viewer pressed a button in the bubble: the orb nods, flashes, and settles to rest.</summary>
        public void PlayDone()
        {
            doneUntil = MZTime.Now + DoneTime;
            Enter(MZOrbState.Done, Application.isPlaying);
        }

        // ------------------------------------------------------------------ the pinch

        /// <summary>
        /// A pinch on the orb: with a line, the bubble opens at once. At rest, it brings back the newest line the
        /// viewer put away with "Not now", if that line still holds, or else the bubble says "Nothing new for you right now."
        /// </summary>
        void OnPinch() => Pinch();

        public void Pinch()
        {
            var caption = world != null ? world.Caption : null;
            var s = world != null ? world.State : null;
            if (caption == null || s == null || caption.IsOpen) return;
            var line = world.LineFor(world.Viewer);
            if (line != null && caption.Open(line.id)) return;
            var cards = s.CardsFor(world.Viewer, false);
            for (int i = cards.Count - 1; i >= 0; i--)
            {
                var c = cards[i];
                if (c.state != MZCardState.Snoozed || c.rule != 1) continue;
                if (world.Mediator.Reopen(c.id, world.Viewer))
                {
                    caption.Open(c.id);
                    return;
                }
            }
            caption.ShowNothingNew();
        }

        // ------------------------------------------------------------------ loops

        void Update()
        {
            if (Root == null) return;
            float now = MZTime.Now;
            if (State == MZOrbState.Done && now >= doneUntil) Refresh();
            else if (State == MZOrbState.Speaking && now - StateSince >= SpeakingTime) Refresh();

            if (Frozen)
            {
                angleA = angleB = angleC = swirlAngle = 0f;
                ApplyLoops(1f, 0f, 0f);
                StopRipple();
                return;
            }

            float dt = MZTime.Delta;
            float target = rotorTarget;
            // Speaking: the rotors jump to 2.5 times for 0.6 s, then 1.5 times. Other changes of speed ease over a moment.
            if (State == MZOrbState.Speaking) rotorSpeed = target = now - StateSince < 0.6f ? 2.5f : 1.5f;
            else rotorSpeed = Mathf.MoveTowards(rotorSpeed, target, dt * 3f);
            // Clockwise is a negative turn around z in a canvas that faces the viewer.
            angleA -= 360f / 9f * rotorSpeed * dt;
            angleB += 360f / 7f * rotorSpeed * dt;
            angleC -= 360f / 13f * rotorSpeed * dt;
            // The swirl keeps its own pace, one turn in 10 s, in every state.
            swirlAngle -= 360f / 10f * dt;

            float amp, period;
            switch (State)
            {
                case MZOrbState.HasLine: amp = 0.06f; period = 1.2f; break;
                case MZOrbState.Speaking: amp = 0.07f; period = 0.3f; break;
                case MZOrbState.Waiting: amp = 0.04f; period = 3f; break;
                case MZOrbState.Done: amp = 0f; period = 5f; break;
                default: amp = 0.03f; period = 5f; break;
            }
            float phase = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * (now - StateSince) / period);
            float floatY = 2f * Mathf.Sin(2f * Mathf.PI * now / 6f);
            ApplyLoops(1f + amp * phase, phase, floatY);

            if (State == MZOrbState.HasLine && ripplesLeft > 0 && now >= nextRipple && rippleStart < 0f)
            {
                ripplesLeft--;
                rippleStart = now;
                nextRipple = now + RippleGap;
                ripple.gameObject.SetActive(true);
            }
            if (rippleStart >= 0f)
            {
                float k = (now - rippleStart) / RippleTime;
                if (k >= 1f) StopRipple();
                else
                {
                    ripple.localScale = Vector3.one * Mathf.Lerp(1f, 2.2f, k);
                    rippleImage.color = new Color(1f, 1f, 1f, 0.5f * (1f - k));
                }
            }
        }

        void ApplyLoops(float pulseScale, float phase, float floatY)
        {
            pulse.localScale = Vector3.one * pulseScale;
            pulse.anchoredPosition = new Vector2(0f, floatY);
            core.localScale = Vector3.one * Mathf.Lerp(0.9f, 1.1f, phase);
            rotorA.localRotation = Quaternion.Euler(0f, 0f, angleA);
            rotorB.localRotation = Quaternion.Euler(0f, 0f, angleB);
            rotorC.localRotation = Quaternion.Euler(0f, 0f, angleC);
            swirl.localRotation = Quaternion.Euler(0f, 0f, swirlAngle);
        }

        void StopRipple()
        {
            rippleStart = -1f;
            if (ripple != null && ripple.gameObject.activeSelf)
            {
                ripple.gameObject.SetActive(false);
                ripple.localScale = Vector3.one;
            }
        }
    }
}
