using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// Status icons: Ring for to do, RingDot for in progress, Check (a filled circle) for done, Dot for a plain marker.
    /// The simple demo adds icons drawn from the theme's sprites: Lock (only you), Chevron (open the picker), and the
    /// symbols on window tiles (Mail, Slides, Play, Phone, Page, PageFold).
    /// </summary>
    public enum MZIcon { Dot, Ring, RingDot, Check, Lock, Chevron, Mail, Slides, Play, Phone, Page, PageFold }

    /// <summary>A pill button made by MZUI.Button.</summary>
    public sealed class MZButtonHandle
    {
        public RectTransform rect;
        public Image background;
        public TextMeshProUGUI label;
        public Button button;
        public float width;
        public float height;
    }

    /// <summary>
    /// Static factory helpers for world-space uGUI built at runtime from the theme's sprites and font.
    /// Every size is in canvas units, and each canvas is scaled 0.001, so one unit is one millimeter.
    /// Positions use a top-left origin with y growing downward, which matches the template cell rects.
    /// Only Image (simple and sliced), RectMask2D, Button, and TextMeshProUGUI are used, because PolySpatial supports them.
    /// </summary>
    public static class MZUI
    {
        public const int UILayer = 5;
        const float Huge = 100000f;

        /// <summary>
        /// Extra spacing, in hundredths of an em, for every bold label that Label makes. MZWorld sets it: 0 in the
        /// full demo and a small negative value in the simple demo, which tightens TextMeshPro's faux bold.
        /// </summary>
        public static float BoldSpacing { get; set; }

        /// <summary>
        /// When true (the simple demo; MZWorld sets it), every label with dark text uses the theme's ink material, a
        /// copy of the font's material with heavier weights. The scene blends colors in linear space, which thins dark
        /// text on a light background, so dark bold titles looked regular next to the mockups. White text on color is
        /// not affected and keeps the font's own material.
        /// </summary>
        public static bool UseInkMaterial { get; set; }

        /// <summary>Text darker than this (gray value 0 to 1) counts as dark for the ink material.</summary>
        public const float InkThreshold = 0.6f;

        static MZTheme T
        {
            get
            {
                var t = MZTheme.Current;
                if (t == null) throw new InvalidOperationException("MZTheme.Current is not set. MZWorld sets it before building views.");
                return t;
            }
        }

        // ------------------------------------------------------------------ nodes and placement

        /// <summary>A new empty RectTransform under a parent, at the parent's origin, scale 1.</summary>
        public static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent != null ? parent.gameObject.layer : UILayer;
            var rt = (RectTransform)go.transform;
            if (parent != null) rt.SetParent(parent, false);
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
            rt.anchoredPosition3D = Vector3.zero;
            return rt;
        }

        /// <summary>An empty node of a fixed size, used to reserve space.</summary>
        public static RectTransform Spacer(Transform parent, float x, float y, float w, float h, string name = "Spacer") =>
            Place(Node(name, parent), x, y, w, h);

        /// <summary>Places a rect by its top-left corner inside the parent's top-left corner. y grows downward.</summary>
        public static RectTransform Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>Places a rect by its center, measured from the parent's top-left corner. The pivot is the center.</summary>
        public static RectTransform PlaceCenter(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, -cy);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>Stretches a rect to fill its parent, with insets.</summary>
        public static RectTransform Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>
        /// A hidden node under a canvas where killed objects wait for the end of the frame. MZWorld sets it. Parking
        /// them there, instead of at the scene root, means a nested canvas never becomes a root canvas, even for a frame.
        /// </summary>
        public static Transform Trash { get; set; }

        /// <summary>Removes every child. In play mode the children are hidden and parked now and destroyed at the end of the frame.</summary>
        public static void Clear(Transform t)
        {
            if (t == null) return;
            for (int i = t.childCount - 1; i >= 0; i--) Kill(t.GetChild(i).gameObject);
        }

        /// <summary>Destroys a UI object safely in edit mode and in play mode.</summary>
        public static void Kill(GameObject go)
        {
            if (go == null) return;
            MZTween.KillTree(go.transform);
            if (Application.isPlaying)
            {
                go.SetActive(false);
                // Leave the parent now, so loops over children and lookups by name never meet the dead object.
                var trash = Trash;
                if (trash != null && trash != go.transform && !trash.IsChildOf(go.transform)) go.transform.SetParent(trash, false);
                else go.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(go);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ------------------------------------------------------------------ images

        /// <summary>An Image. A sliced image uses the multiplier to set how many millimeters each sprite pixel covers.</summary>
        public static Image Img(Transform parent, string name, Sprite sprite, Color color, bool sliced, float ppuMultiplier = 1f)
        {
            var rt = Node(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = sliced && sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = Mathf.Max(0.01f, ppuMultiplier);
            img.fillCenter = true;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>A plain rectangle in one color (no sprite).</summary>
        public static Image Solid(Transform parent, string name, Color color) => Img(parent, name, null, color, false);

        /// <summary>A filled rounded rect with the given corner radius in millimeters.</summary>
        public static Image Rounded(Transform parent, string name, Color color, float radius)
        {
            return Img(parent, name, T.roundedRect, color, true, MZTheme.RoundedRadiusPx / Mathf.Max(0.5f, radius));
        }

        /// <summary>A rounded outline. The stroke is a quarter of the radius, because the sprite has a 24 px radius and a 6 px stroke.</summary>
        public static Image Outline(Transform parent, string name, Color color, float radius)
        {
            return Img(parent, name, T.roundedOutline, color, true, MZTheme.RoundedRadiusPx / Mathf.Max(0.5f, radius));
        }

        /// <summary>
        /// A rounded outline whose stroke is a tenth of its radius (the thin outline sprite), so a large corner keeps
        /// a thin frame: 3 mm at a 30 mm radius. Falls back to Outline when the theme has no thin sprite.
        /// </summary>
        public static Image OutlineThin(Transform parent, string name, Color color, float radius)
        {
            if (T.outlineThin == null) return Outline(parent, name, color, radius);
            return Img(parent, name, T.outlineThin, color, true, MZTheme.WideOutlineRadiusPx / Mathf.Max(0.5f, radius));
        }

        /// <summary>A rounded outline whose stroke is a fifth of its radius (the thick outline sprite): 6 mm at a 30 mm radius.</summary>
        public static Image OutlineThick(Transform parent, string name, Color color, float radius)
        {
            if (T.outlineThick == null) return Outline(parent, name, color, radius);
            return Img(parent, name, T.outlineThick, color, true, MZTheme.WideOutlineRadiusPx / Mathf.Max(0.5f, radius));
        }

        /// <summary>A rounded outline with the given stroke. The radius is four times the stroke.</summary>
        public static Image OutlineStroke(Transform parent, string name, Color color, float stroke) =>
            Outline(parent, name, color, stroke * MZTheme.RoundedRadiusPx / MZTheme.OutlineStrokePx);

        /// <summary>A filled circle (or ellipse when the rect is not square).</summary>
        public static Image Circle(Transform parent, string name, Color color) => Img(parent, name, T.circle, color, false);

        /// <summary>A fully rounded pill for a given height in millimeters.</summary>
        public static Image Pill(Transform parent, string name, Color color, float height)
        {
            return Img(parent, name, T.pill, color, true, MZTheme.PillHeightPx / Mathf.Max(1f, height));
        }

        /// <summary>
        /// A soft shadow behind a rect of the given size. Place it as a sibling before the rect. The returned image is
        /// centered on (cx, cy) in top-left coordinates, offset downward by drop.
        /// </summary>
        public static Image Shadow(Transform parent, float cx, float cy, float w, float h, float blur = 10f, float drop = 5f, float alpha = 0.35f)
        {
            var img = Img(parent, "Shadow", T.shadow, new Color(0f, 0f, 0f, alpha), true, MZTheme.ShadowBlurPx / Mathf.Max(1f, blur));
            // The sprite's shape starts ShadowBlurPx inside its edge, so grow the rect by the blur on each side.
            PlaceCenter(img.rectTransform, cx, cy + drop, w + 2f * blur, h + 2f * blur);
            return img;
        }

        // ------------------------------------------------------------------ text

        /// <summary>A TextMeshPro label. Rich text is off unless asked for, so model strings are shown as written.</summary>
        public static TextMeshProUGUI Label(Transform parent, string name, string text, float size, Color color,
            FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, bool wrap = true, bool rich = false)
        {
            var rt = Node(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = T.font;
            if (UseInkMaterial && T.inkMaterial != null && color.grayscale < InkThreshold) t.fontSharedMaterial = T.inkMaterial;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = style;
            t.alignment = align;
            t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = rich;
            t.raycastTarget = false;
            t.margin = Vector4.zero;
            if ((style & FontStyles.Bold) != 0 && BoldSpacing != 0f) t.characterSpacing = BoldSpacing;
            t.text = text ?? "";
            return t;
        }

        /// <summary>The preferred size of a label's text when wrapped at a width.</summary>
        public static Vector2 Measure(TMP_Text t, float width)
        {
            if (t == null || string.IsNullOrEmpty(t.text)) return Vector2.zero;
            return t.GetPreferredValues(t.text, width <= 0f ? Huge : width, Huge);
        }

        /// <summary>The width of a label's text on one line.</summary>
        public static float MeasureWidth(TMP_Text t) => Measure(t, Huge).x;

        /// <summary>Places a label at (x, y) with a width, sets its height to fit, and returns that height.</summary>
        public static float PlaceText(TMP_Text t, float x, float y, float width)
        {
            float h = Mathf.Ceil(Measure(t, width).y + 0.5f);
            Place(t.rectTransform, x, y, width, h);
            return h;
        }

        /// <summary>
        /// Joins the last two words with a no-break space, so a title or a count that wraps never leaves one word alone
        /// on its last line ("Email from Professor / Lee" becomes "Email from / Professor Lee").
        /// </summary>
        public static string KeepLastWordsTogether(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            int i = s.LastIndexOf(' ');
            return i > 0 && i < s.Length - 1 ? s.Substring(0, i) + "\u00A0" + s.Substring(i + 1) : s;
        }

        /// <summary>Wraps text so TMP shows it as written even when rich text is on.</summary>
        public static string NoParse(string s) => string.IsNullOrEmpty(s) ? "" : "<noparse>" + s.Replace("</noparse>", "") + "</noparse>";

        // ------------------------------------------------------------------ controls

        /// <summary>A pill button sized to its label. The click calls onClick; a null onClick leaves the button inert.</summary>
        public static MZButtonHandle Button(Transform parent, string name, string text, float height, Color fill, Color textColor,
            Action onClick, float fontSize = 0f, float minWidth = 0f, float padX = -1f)
        {
            float fs = fontSize > 0f ? fontSize : height * 0.42f;
            float pad = padX >= 0f ? padX : height * 0.55f;
            var bg = Pill(parent, name, fill, height);
            bg.raycastTarget = true;
            var label = Label(bg.transform, "Label", text, fs, textColor, FontStyles.Bold, TextAlignmentOptions.Center, false);
            Stretch(label.rectTransform);
            float w = Mathf.Max(minWidth, Mathf.Ceil(MeasureWidth(label) + 2f * pad));
            bg.rectTransform.sizeDelta = new Vector2(w, height);

            var b = AddButton(bg, onClick);
            return new MZButtonHandle { rect = bg.rectTransform, background = bg, label = label, button = b, width = w, height = height };
        }

        /// <summary>
        /// Makes an image clickable: adds a Button that tints the image on hover and press. A null onClick leaves it
        /// inert. The Button is an MZButton, which ignores a second pointer click within 0.25 s, because in the Editor
        /// under the visionOS build target one mouse click can reach a button twice (see MZButton).
        /// </summary>
        public static Button AddButton(Image target, Action onClick)
        {
            target.raycastTarget = true;
            var b = target.gameObject.AddComponent<MZButton>();
            b.targetGraphic = target;
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
            colors.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            colors.fadeDuration = 0.08f;
            b.colors = colors;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null) b.onClick.AddListener(() => onClick());
            target.gameObject.AddComponent<MZDragSink>();   // a drag that starts on the button stays with the button
            return b;
        }

        /// <summary>
        /// Gives a node its own nested canvas. With an order, the node draws above the zone canvases (whose order
        /// is 0), even where it overlaps another canvas; with order null it draws in place. A nested canvas needs its
        /// own GraphicRaycaster for its buttons. Call this only after the node sits under a canvas.
        /// </summary>
        public static Canvas Overlay(GameObject go, int? order, bool raycast = true)
        {
            var c = go.GetComponent<Canvas>();
            if (c == null) c = go.AddComponent<Canvas>();
            c.overrideSorting = order.HasValue;
            if (order.HasValue) c.sortingOrder = order.Value;
            if (raycast && go.GetComponent<GraphicRaycaster>() == null) go.AddComponent<GraphicRaycaster>();
            return c;
        }

        /// <summary>The first Button under a root whose label text matches. Used by the preview checks.</summary>
        public static Button FindButton(Transform root, string label)
        {
            if (root == null) return null;
            foreach (var b in root.GetComponentsInChildren<Button>(true))
            {
                var t = b.GetComponentInChildren<TMP_Text>(true);
                if (t != null && t.text == label) return b;
            }
            return null;
        }

        /// <summary>A small pill with text, sized to fit. Returns the chip; its width is in sizeDelta.x.</summary>
        public static RectTransform Chip(Transform parent, string name, string text, float height, Color fill, Color textColor, float fontSize = 0f, FontStyles style = FontStyles.Bold)
        {
            float fs = fontSize > 0f ? fontSize : height * 0.56f;
            var bg = Pill(parent, name, fill, height);
            var label = Label(bg.transform, "Label", text, fs, textColor, style, TextAlignmentOptions.Center, false);
            Stretch(label.rectTransform);
            float w = Mathf.Ceil(MeasureWidth(label) + height * 0.9f);
            bg.rectTransform.sizeDelta = new Vector2(Mathf.Max(w, height), height);
            return bg.rectTransform;
        }

        /// <summary>A colored circle with a letter, used for member chips and window owners.</summary>
        public static RectTransform Avatar(Transform parent, string name, string initial, Color color, float size, Color? textColor = null)
        {
            var c = Circle(parent, name, color);
            c.rectTransform.sizeDelta = new Vector2(size, size);
            if (!string.IsNullOrEmpty(initial))
            {
                var label = Label(c.transform, "Initial", initial, size * 0.56f, textColor ?? Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
                Stretch(label.rectTransform);
            }
            return c.rectTransform;
        }

        /// <summary>
        /// A small status icon made from circles. A ring is a colored circle with a smaller circle in the background
        /// color on top, because the 9-sliced outline sprite cannot make a true circle at small sizes.
        /// </summary>
        public static RectTransform Icon(Transform parent, MZIcon kind, Color color, float size, Color? background = null)
        {
            var root = Node("Icon " + kind, parent);
            root.sizeDelta = new Vector2(size, size);
            Color bg = background ?? Color.white;
            float ring = Mathf.Max(1.5f, size * 0.16f);
            switch (kind)
            {
                case MZIcon.Dot:
                    Stretch(Circle(root, "Dot", color).rectTransform);
                    break;
                case MZIcon.Ring:
                    Stretch(Circle(root, "Ring", color).rectTransform);
                    Stretch(Circle(root, "Hole", bg).rectTransform, ring, ring, ring, ring);
                    break;
                case MZIcon.RingDot:
                    Stretch(Circle(root, "Ring", color).rectTransform);
                    Stretch(Circle(root, "Hole", bg).rectTransform, ring, ring, ring, ring);
                    Stretch(Circle(root, "Dot", color).rectTransform, size * 0.32f, size * 0.32f, size * 0.32f, size * 0.32f);
                    break;
                case MZIcon.Check:
                    Stretch(Circle(root, "Fill", color).rectTransform);
                    break;
                default:
                    var img = Img(root, kind.ToString(), T.IconSprite(kind), color, false);
                    img.preserveAspect = true;
                    Stretch(img.rectTransform);
                    break;
            }
            return root;
        }

        /// <summary>The tile icon for an app's icon name in the simple seed ("page", "play", "mail", "slides", "phone", "pagefold").</summary>
        public static MZIcon IconFromName(string name)
        {
            switch (name)
            {
                case "mail": return MZIcon.Mail;
                case "slides": return MZIcon.Slides;
                case "play": return MZIcon.Play;
                case "phone": return MZIcon.Phone;
                case "pagefold": return MZIcon.PageFold;
                case "lock": return MZIcon.Lock;
                default: return MZIcon.Page;
            }
        }

        /// <summary>
        /// A small check mark made from two thin bars, turned 45 degrees. The font has no check mark character, and
        /// a sprite is not needed for something this small. size is the width of the square it fits in.
        /// </summary>
        public static RectTransform CheckMark(Transform parent, Color color, float size)
        {
            var root = Node("Check mark", parent);
            root.sizeDelta = new Vector2(size, size);
            float bar = Mathf.Max(1.5f, size * 0.16f);
            var shortBar = Solid(root, "Short", color);
            // From (0.18, 0.50) down to (0.42, 0.74), then up to (0.84, 0.28), with y growing downward.
            PlaceCenter(shortBar.rectTransform, size * 0.30f, size * 0.62f, size * 0.36f + bar * 0.5f, bar);
            shortBar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -45f);
            var longBar = Solid(root, "Long", color);
            PlaceCenter(longBar.rectTransform, size * 0.63f, size * 0.51f, size * 0.62f + bar * 0.5f, bar);
            longBar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 47.6f);
            return root;
        }

        // ------------------------------------------------------------------ dashed outline

        /// <summary>
        /// A dashed rounded outline that fills its parent. A 9-sliced dashed sprite would stretch its dashes along long
        /// edges, so the straight edges are built from short Image segments, and the four corners show the rounded outline
        /// sprite through a RectMask2D each. The corner radius is four times the stroke.
        /// </summary>
        public static RectTransform Dashed(Transform parent, Vector2 size, Color color, float stroke, float dash = 16f, float gap = 10f, string name = "Dashed")
        {
            var root = Stretch(Node(name, parent));
            float r = stroke * MZTheme.RoundedRadiusPx / MZTheme.OutlineStrokePx;
            r = Mathf.Min(r, Mathf.Min(size.x, size.y) * 0.5f);
            float w = size.x, h = size.y;

            // Corners
            for (int i = 0; i < 4; i++)
            {
                float ax = (i == 1 || i == 3) ? 1f : 0f;
                float ay = (i >= 2) ? 0f : 1f;
                var mask = Node("Corner", root);
                mask.anchorMin = mask.anchorMax = new Vector2(ax, ay);
                mask.pivot = new Vector2(ax, ay);
                mask.anchoredPosition = Vector2.zero;
                mask.sizeDelta = new Vector2(r, r);
                mask.gameObject.AddComponent<RectMask2D>();
                var o = Outline(mask, "Arc", color, r);
                var ort = o.rectTransform;
                ort.anchorMin = ort.anchorMax = new Vector2(ax, ay);
                ort.pivot = new Vector2(ax, ay);
                ort.anchoredPosition = Vector2.zero;
                ort.sizeDelta = new Vector2(w, h);
            }

            // Edges: gap, dash, gap, ..., dash, gap between the corners.
            DashRun(root, color, r, 0f, w - 2f * r, stroke, true, dash, gap);
            DashRun(root, color, r, h - stroke, w - 2f * r, stroke, true, dash, gap);
            DashRun(root, color, 0f, r, h - 2f * r, stroke, false, dash, gap);
            DashRun(root, color, w - stroke, r, h - 2f * r, stroke, false, dash, gap);
            return root;
        }

        static void DashRun(Transform root, Color color, float x, float y, float length, float stroke, bool horizontal, float dash, float gap)
        {
            if (length <= gap * 2f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt((length - gap) / (dash + gap)));
            float d = (length - (n + 1) * gap) / n;
            if (d <= 0.5f) return;
            for (int i = 0; i < n; i++)
            {
                float off = gap + i * (d + gap);
                var seg = Solid(root, "Dash", color);
                if (horizontal) Place(seg.rectTransform, x + off, y, d, stroke);
                else Place(seg.rectTransform, x, y + off, stroke, d);
            }
        }
    }
}
