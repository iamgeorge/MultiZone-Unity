using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// The AI agent of MultiZone Part 2 on the spatial system: a small orb with a speech bubble that only the viewer
    /// sees. It shows one message at a time with up to three buttons; a press closes the bubble and runs the button's
    /// action. The bubble appears a little below and to the right of straight ahead, facing the viewer, and waits far
    /// out of sight while it has nothing to say (it is built once, so showing it makes almost nothing new on the
    /// headset).
    /// </summary>
    public sealed class MZSpaceAgent : MonoBehaviour
    {
        /// <summary>The bubble's width, padding, the orb's size, and the button height, in millimeters.</summary>
        public const float W = 470f, Pad = 18f, OrbSize = 48f, ButtonH = 46f;
        /// <summary>Its size relative to millimeters, and where it appears: this far ahead, below, and to the right of the eye (meters).</summary>
        public const float Scale = 0.7f, Distance = 0.9f, Below = 0.2f, Right = 0.14f;
        static readonly Vector3 HiddenPoint = new Vector3(0f, -210f, 0f);

        MZSpaceWorld world;
        RectTransform card, buttonRow, orbRect;
        TextMeshProUGUI body;
        Image glow;

        /// <summary>True while the bubble shows a message.</summary>
        public bool IsShowing { get; private set; }

        /// <summary>The message on show, or empty. Tests read it.</summary>
        public string Text => IsShowing && body != null ? body.text : "";

        /// <summary>The buttons on show, by label. Tests press them.</summary>
        public readonly Dictionary<string, Button> Buttons = new Dictionary<string, Button>();

        public static MZSpaceAgent Create(MZSpaceWorld world)
        {
            var c = MZSpaceZone.NewCanvas(world, "AI agent", HiddenPoint, new Vector2(W + OrbSize + 16f, 420f));
            c.sortingOrder = 40;
            var a = c.gameObject.AddComponent<MZSpaceAgent>();
            a.world = world;
            a.Build();
            return a;
        }

        void Build()
        {
            var theme = MZTheme.Current;
            glow = MZUI.Circle(transform, "Orb glow", MZTheme.WithAlpha(theme.mediator, 0.35f));
            glow.raycastTarget = false;
            var orb = MZUI.Circle(transform, "Orb", new Color(0.12f, 0.14f, 0.17f, 0.95f));
            orb.raycastTarget = false;
            orbRect = orb.rectTransform;
            var core = MZUI.Circle(orb.transform, "Core", theme.mediator);
            core.raycastTarget = false;
            MZUI.PlaceCenter(core.rectTransform, OrbSize * 0.5f, OrbSize * 0.5f, OrbSize * 0.45f, OrbSize * 0.45f);

            var bg = MZUI.Rounded(transform, "Bubble", Color.white, 18f);
            // A pinch on the bubble itself stops there and does not reach what is behind it.
            bg.raycastTarget = true;
            card = bg.rectTransform;
            var header = MZUI.Label(card, "Header", "AI agent. Only you see this.", 13f, theme.slate, FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            MZUI.Place(header.rectTransform, Pad, Pad - 2f, W - 2f * Pad, 18f);
            body = MZUI.Label(card, "Text", "", 19f, theme.ink, FontStyles.Normal, TextAlignmentOptions.TopLeft, true);
            buttonRow = MZUI.Node("Buttons", card);
            Hide();
        }

        /// <summary>Shows a message with buttons. Each button closes the bubble, then runs its action.</summary>
        public void Say(string text, params (string label, Action act)[] choices)
        {
            var theme = MZTheme.Current;
            body.text = text;
            float textW = W - 2f * Pad;
            float textH = Mathf.Ceil(body.GetPreferredValues(text, textW, 0f).y) + 4f;
            float top = Pad + 22f;
            MZUI.Place(body.rectTransform, Pad, top, textW, textH);
            float rowY = top + textH + 14f;
            float h = rowY + ButtonH + Pad;

            MZUI.Clear(buttonRow);
            Buttons.Clear();
            MZUI.Place(buttonRow, Pad, rowY, textW, ButtonH);
            float x = 0f;
            for (int i = 0; i < choices.Length && i < 3; i++)
            {
                var (label, act) = choices[i];
                bool primary = i == 0;
                float bw = Mathf.Clamp(28f + label.Length * 10.5f, 120f, 240f);
                var pill = MZUI.Pill(buttonRow, "Button " + label, primary ? theme.team : new Color(0f, 0f, 0f, 0.07f), ButtonH);
                MZUI.Place(pill.rectTransform, x, 0f, bw, ButtonH);
                var l = MZUI.Label(pill.transform, "Label", label, 17f, primary ? Color.white : theme.ink, FontStyles.Bold, TextAlignmentOptions.Center, false);
                MZUI.Stretch(l.rectTransform);
                var run = act;
                Buttons[label] = MZUI.AddButton(pill, () => { Hide(); run?.Invoke(); });
                x += bw + 12f;
            }

            MZUI.Place(card, OrbSize + 16f, 0f, W, h);
            MZUI.PlaceCenter(orbRect, OrbSize * 0.5f, h * 0.5f, OrbSize, OrbSize);
            MZUI.PlaceCenter(glow.rectTransform, OrbSize * 0.5f, h * 0.5f, OrbSize * 1.6f, OrbSize * 1.6f);

            // A little below and to the right of straight ahead, where it does not cover the work.
            var cam = world.Camera;
            Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 at = world.Eye + fwd * Distance + Vector3.down * Below + right * Right;
            MZTween.Kill(transform);
            transform.SetPositionAndRotation(at, world.Facing(at));
            transform.localScale = Vector3.one * MZWorld.CanvasScale * Scale * 0.9f;
            if (Application.isPlaying) MZTween.Scale(transform, Vector3.one * MZWorld.CanvasScale * Scale, 0.1f);
            else transform.localScale = Vector3.one * MZWorld.CanvasScale * Scale;
            IsShowing = true;
        }

        /// <summary>Closes the bubble.</summary>
        public void Hide()
        {
            IsShowing = false;
            MZTween.Kill(transform);
            transform.position = HiddenPoint;
            Buttons.Clear();
            if (buttonRow != null) MZUI.Clear(buttonRow);
        }

        void Update()
        {
            // The orb breathes while it has something to say.
            if (!IsShowing || glow == null) return;
            float s = 1f + 0.08f * Mathf.Sin(Time.unscaledTime * 3f);
            glow.rectTransform.localScale = new Vector3(s, s, 1f);
        }
    }
}
