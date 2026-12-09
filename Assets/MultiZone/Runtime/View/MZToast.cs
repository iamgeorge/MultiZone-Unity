using TMPro;
using UnityEngine;

namespace MultiZone.View
{
    /// <summary>
    /// A short message that appears on a panel and fades away, for example "Only Carol can move this window".
    /// It is a dark rounded box with white text, 30 mm in front of its parent, drawn above the zone canvases.
    /// It never catches the pointer. In edit mode it stays until its parent is rebuilt.
    /// </summary>
    public sealed class MZToast : MonoBehaviour
    {
        public const float FadeIn = 0.15f;
        public const float Hold = 1.8f;
        /// <summary>The text size when Show is not given one.</summary>
        public const float TextSize = 17f;
        public const float FadeOut = 0.3f;
        public const float Lift = 30f;
        public const int SortingOrder = 40;

        /// <summary>The message shown.</summary>
        public string Text { get; private set; }

        CanvasGroup group;
        float age;
        float hold = Hold;

        /// <summary>How long this toast stays at full strength, between its fade in and its fade out.</summary>
        public float HoldTime => hold;
        /// <summary>The whole time this toast is on screen, fades included.</summary>
        public float Lifetime => FadeIn + hold + FadeOut;

        /// <summary>
        /// Shows a toast centered on a point given in the parent's top-left coordinates (millimeters, y down).
        /// An earlier toast on the same parent is replaced. The text size and the hold time are optional; the full demo
        /// uses the defaults (17 mm and 1.8 s), and the simple demo asks for larger text that stays longer.
        /// </summary>
        public static MZToast Show(Transform parent, string text, Vector2 center, float maxWidth, float textSize = TextSize, float holdTime = Hold)
        {
            if (parent == null || string.IsNullOrEmpty(text)) return null;
            for (int i = parent.childCount - 1; i >= 0; i--)
                if (parent.GetChild(i).GetComponent<MZToast>() != null) MZUI.Kill(parent.GetChild(i).gameObject);

            var theme = MZTheme.Current;
            var rt = MZUI.Node("Toast", parent);
            MZUI.Overlay(rt.gameObject, SortingOrder, false);
            var g = rt.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            g.interactable = false;

            const float padX = 20f, padY = 11f;
            float size = textSize > 0f ? textSize : TextSize;
            // Opaque, so the text under the toast never shows through it.
            var bg = MZUI.Rounded(rt, "Background", theme.ink, 14f);
            var edge = MZUI.Outline(bg.transform, "Edge", MZTheme.WithAlpha(theme.lightColor, 0.35f), 14f);
            MZUI.Stretch(edge.rectTransform);
            var label = MZUI.Label(bg.transform, "Text", text, size, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
            float w = Mathf.Min(maxWidth, Mathf.Ceil(MZUI.MeasureWidth(label)) + 2f * padX);
            if (MZUI.MeasureWidth(label) + 2f * padX > maxWidth) label.textWrappingMode = TextWrappingModes.Normal;
            float th = Mathf.Ceil(MZUI.Measure(label, w - 2f * padX).y);
            float h = th + 2f * padY;
            MZUI.Stretch(bg.rectTransform);
            MZUI.Stretch(label.rectTransform, padX, padY, padX, padY);

            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition3D = new Vector3(center.x, -center.y, -Lift);

            var toast = rt.gameObject.AddComponent<MZToast>();
            toast.group = g;
            toast.Text = text;
            toast.hold = holdTime > 0f ? holdTime : Hold;
            g.alpha = Application.isPlaying ? 0f : 1f;
            return toast;
        }

        void Update()
        {
            age += MZTime.Delta;
            if (group != null)
            {
                if (age < FadeIn) group.alpha = age / FadeIn;
                else if (age < FadeIn + hold) group.alpha = 1f;
                else group.alpha = Mathf.Clamp01(1f - (age - FadeIn - hold) / FadeOut);
            }
            if (age >= FadeIn + hold + FadeOut) MZUI.Kill(gameObject);
        }
    }
}
