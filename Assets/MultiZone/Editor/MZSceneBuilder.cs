using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MultiZone.View;
using TMPro;
using Unity.PolySpatial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using Object = UnityEngine.Object;

namespace MultiZone.EditorTools
{
    /// <summary>
    /// Builds the MultiZone scenes: generates the sprite PNGs and the unbounded volume camera configuration, saves
    /// MultiZone Part 1.unity and MultiZone Part 2.unity, and lists them in Build Profiles with Part 1 first. It also
    /// deletes scenes from older versions and holds the editor tools that render preview screenshots.
    /// </summary>
    public static class MZSceneBuilder
    {
        public const string Root = "Assets/MultiZone";
        public const string GeneratedDir = Root + "/Generated";
        public const string ScenesDir = Root + "/Scenes";
        /// <summary>
        /// Part 1: the spatial system (MZSpaceWorld), built on DuoZone's way of working: a held pinch opens the
        /// gesture menu, which makes zones from DuoZone's six templates and opens apps; zones move and resize, and
        /// windows snap into cells. First in Build Profiles.
        /// </summary>
        public const string SpaceScenePath = ScenesDir + "/MultiZone Part 1.unity";
        /// <summary>
        /// MultiZone Part 2: the spatial system of Part 1 with a story. Bob and Carol share zones with Alice, the AI agent
        /// suggests where each one goes and points out a conflict, and Alice shares back (MZSpaceWorld with story on).
        /// Second in Build Profiles.
        /// </summary>
        public const string ScenePath = ScenesDir + "/MultiZone Part 2.unity";
        public const string Part2ScenePath = ScenePath;
        /// <summary>The earlier Part 2 (the guided agent run on fixed canvases). No longer made; the builder deletes it.</summary>
        public const string ClassicScenePath = ScenesDir + "/MultiZone Part 2 Classic.unity";
        /// <summary>The simple scene's name before it was split into Part 1 and Part 2 (December 7, 2026). The builder deletes it.</summary>
        public const string OldScenePath = ScenesDir + "/MultiZone.unity";
        /// <summary>The full 17-step demo. It is not in Build Profiles; open it in the Editor and press Play.</summary>
        public const string FullScenePath = ScenesDir + "/MultiZoneFull.unity";
        /// <summary>
        /// The unbounded volume camera configuration. PolySpatial's scene check wants it inside a Resources folder,
        /// because a visionOS build declares its windows from the configurations it finds in Resources folders.
        /// </summary>
        public const string ConfigPath = GeneratedDir + "/Resources/MZUnboundedConfig.asset";
        /// <summary>Where the builder kept the configuration before November 8, 2026. CreateVolumeConfig moves it from there.</summary>
        const string OldConfigPath = GeneratedDir + "/MZUnboundedConfig.asset";
        public const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        const string RoundedPath = GeneratedDir + "/mz_rounded.png";
        const string OutlinePath = GeneratedDir + "/mz_outline.png";
        const string DashedPath = GeneratedDir + "/mz_dashed.png";
        const string CirclePath = GeneratedDir + "/mz_circle.png";
        const string ShadowPath = GeneratedDir + "/mz_shadow.png";
        const string PillPath = GeneratedDir + "/mz_pill.png";
        // The simple demo
        const string SoftPath = GeneratedDir + "/mz_soft.png";
        const string RingPath = GeneratedDir + "/mz_ring.png";
        const string SwirlPath = GeneratedDir + "/mz_swirl.png";
        const string IconLockPath = GeneratedDir + "/mz_icon_lock.png";
        const string IconChevronPath = GeneratedDir + "/mz_icon_chevron.png";
        const string IconMailPath = GeneratedDir + "/mz_icon_mail.png";
        const string IconSlidesPath = GeneratedDir + "/mz_icon_slides.png";
        const string IconPlayPath = GeneratedDir + "/mz_icon_play.png";
        const string IconPhonePath = GeneratedDir + "/mz_icon_phone.png";
        const string IconPagePath = GeneratedDir + "/mz_icon_page.png";
        const string IconPageFoldPath = GeneratedDir + "/mz_icon_pagefold.png";
        const string OutlineThinPath = GeneratedDir + "/mz_outline_thin.png";
        const string OutlineThickPath = GeneratedDir + "/mz_outline_thick.png";
        /// <summary>
        /// The simple demo's material for dark text: a copy of the font's own material (same Mobile Distance Field
        /// shader, same atlas, no new texture) with heavier weights. PolySpatial passes both weights to the headset.
        /// </summary>
        public const string InkMaterialPath = GeneratedDir + "/LiberationSans SDF - Ink.mat";
        public const float InkWeightNormal = 0.1f, InkWeightBold = 1.1f;

        /// <summary>
        /// The simple scene's Editor camera matches the approved mockups: a 42 degree vertical field of view, turned
        /// 5.2 degrees down, so the zones, the orb, and the demo bar fill a 16:9 frame. The light background stands in
        /// for a room. On the headset the camera and its background do not show.
        /// </summary>
        public const float SimpleFieldOfView = 42f;
        public const float SimplePitch = 5.2f;
        public static readonly Color SimpleBackground = MZPalette.Hex("D6CEC4");

        [MenuItem("MultiZone/Build Scenes")]
        public static void BuildDemoSceneMenu() => BuildAll();

        /// <summary>Generates everything and saves the scene. Logs "[MZ] build ok", or exits with code 1 in batch mode on failure.</summary>
        public static void BuildAll()
        {
            try
            {
                EnsureFolder(Root, "Generated");
                EnsureFolder(Root, "Scenes");

                GenerateSprites();
                CreateVolumeConfig();
                if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath) == null) throw new Exception("TMP font not found at " + FontPath);

                CreateInkMaterial();
                // Two scenes: Part 1 (the spatial system) and Part 2 (the same system with the story and the agent).
                BuildScene(SpaceScenePath, MZDemoMode.Simple, true);
                BuildScene(ScenePath, MZDemoMode.Simple, true, true);
                foreach (var old in new[] { OldScenePath, ClassicScenePath, FullScenePath })
                    if (AssetDatabase.LoadAssetAtPath<SceneAsset>(old) != null) AssetDatabase.DeleteAsset(old);
                UpdateBuildSettings();
                EnableHandTracking();
                AssetDatabase.SaveAssets();
                // Leave Part 1 open. Play and Play to Device run the open scene, not the first scene in Build Profiles.
                EditorSceneManager.OpenScene(SpaceScenePath, OpenSceneMode.Single);
                Debug.Log("[MZ] build ok: " + SpaceScenePath + " (Part 1, the spatial system) and " + ScenePath + " (Part 2, the agent)");
            }
            catch (Exception e)
            {
                Debug.LogError("[MZ] build ERROR: " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        // ------------------------------------------------------------------ sprites

        sealed class SpriteSet
        {
            public Sprite rounded, outline, dashed, circle, shadow, pill;
            public Sprite soft, ring, swirl, iconLock, iconChevron, iconMail, iconSlides, iconPlay, iconPhone, iconPage, iconPageFold;
            public Sprite outlineThin, outlineThick;
        }

        static void GenerateSprites()
        {
            const float r = MZTheme.RoundedRadiusPx;
            const float stroke = MZTheme.OutlineStrokePx;
            const float blur = MZTheme.ShadowBlurPx;

            // Rounded rect: 128 px, 24 px radius, 9-slice border 32.
            WriteSprite(RoundedPath, 128, 128, (x, y) => Cover(SdRoundRect(x, y, 64f, 64f, 64f, 64f, r)), new Vector4(32, 32, 32, 32));

            // Rounded outline: 128 px, 24 px radius, 6 px stroke inside the edge, 9-slice border 32.
            WriteSprite(OutlinePath, 128, 128, (x, y) =>
            {
                float d = SdRoundRect(x, y, 64f, 64f, 64f, 64f, r);
                return Cover(d) * Mathf.Clamp01(0.5f + d + stroke);
            }, new Vector4(32, 32, 32, 32));

            // Dashed rounded outline: 256 px, solid corners, 16 px dashes and 10 px gaps on the edges, 9-slice border 48.
            WriteSprite(DashedPath, 256, 256, (x, y) =>
            {
                float d = SdRoundRect(x, y, 128f, 128f, 128f, 128f, r);
                float a = Cover(d) * Mathf.Clamp01(0.5f + d + stroke);
                if (a <= 0f) return 0f;
                bool corner = (x < r || x > 256f - r) && (y < r || y > 256f - r);
                if (corner) return a;
                bool horizontalEdge = y < stroke + 1f || y > 256f - stroke - 1f;
                float t = horizontalEdge ? x - r : y - r;
                float m = Mathf.Repeat(t, 26f);
                return m < 16f ? a : 0f;
            }, new Vector4(48, 48, 48, 48));

            // Circle: 128 px.
            WriteSprite(CirclePath, 128, 128, (x, y) =>
            {
                float dx = x - 64f, dy = y - 64f;
                return Cover(Mathf.Sqrt(dx * dx + dy * dy) - 64f);
            }, Vector4.zero);

            // Soft shadow: 128 px, a rounded rect inset by the blur, faded over the blur on both sides, 9-slice border 48.
            WriteSprite(ShadowPath, 128, 128, (x, y) =>
            {
                float d = SdRoundRect(x, y, 64f, 64f, 64f - blur, 64f - blur, r);
                float t = Mathf.Clamp01((d + blur) / (2f * blur));
                float a = 1f - Mathf.SmoothStep(0f, 1f, t);
                return a * a;
            }, new Vector4(48, 48, 48, 48));

            // Pill: 128 x 64, fully rounded, 9-slice border 32.
            WriteSprite(PillPath, 128, 64, (x, y) => Cover(SdRoundRect(x, y, 64f, 32f, 64f, 32f, 32f)), new Vector4(32, 32, 32, 32));

            GenerateSimpleSprites();
        }

        // ------------------------------------------------------------------ sprites of the simple demo

        /// <summary>
        /// The orb's three sprites and eight white icons. The icons are drawn with y growing downward, from top to
        /// bottom, so Icon() turns the texture's rows over.
        /// </summary>
        static void GenerateSimpleSprites()
        {
            // Thin and thick rounded outlines: 128 px, a 40 px radius, strokes of 4 and 8 px inside the edge, 9-slice
            // border 48. Their stroke is a tenth and a fifth of the radius, so a zone with soft 30 mm corners gets a 3 mm
            // frame, and one solid 6 mm band while it is the drop target. The first outline sprite ties its stroke to a
            // quarter of its radius, which gave the zones nearly square corners.
            const float wr = MZTheme.WideOutlineRadiusPx, wb = MZTheme.WideOutlineBorderPx;
            foreach (var (path, stroke) in new[] { (OutlineThinPath, MZTheme.ThinOutlineStrokePx), (OutlineThickPath, MZTheme.ThickOutlineStrokePx) })
            {
                float st = stroke;
                WriteSprite(path, 128, 128, (x, y) =>
                {
                    float d = SdRoundRect(x, y, 64f, 64f, 64f, 64f, wr);
                    return Cover(d) * Mathf.Clamp01(0.5f + d + st);
                }, new Vector4(wb, wb, wb, wb));
            }

            // Soft disc: 256 px, white, alpha (1 - smoothstep(r)) ^ 1.5, where r is 0 at the center and 1 at the edge.
            WriteSprite(SoftPath, 256, 256, (x, y) =>
            {
                float r = Mathf.Clamp01(Radius01(x, y, 256f));
                float sm = r * r * (3f - 2f * r);
                return Mathf.Pow(1f - sm, 1.5f);
            }, Vector4.zero);

            // Ring: 256 px, white, a band from r 0.90 to 0.96 with soft edges.
            WriteSprite(RingPath, 256, 256, (x, y) =>
            {
                float d = Radius01(x, y, 256f) * 128f;
                return Mathf.Clamp01(d - 0.90f * 128f + 0.5f) * Mathf.Clamp01(0.96f * 128f - d + 0.5f);
            }, Vector4.zero);

            // Swirl: 256 px in color. The hue goes around from magenta to blue to cyan to orange and back to magenta,
            // mixed toward white near the center. Alpha is 1 inside r 0.7 and fades to 0 at r 1.
            var stops = new[] { MZTheme.AgentMagenta, MZTheme.AgentBlue, MZTheme.AgentCyan, MZTheme.AgentOrange };
            WriteColorSprite(SwirlPath, 256, 256, (x, y) =>
            {
                float dx = x - 128f, dy = y - 128f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / 128f;
                float turn = Mathf.Repeat(Mathf.Atan2(dy, dx) / (2f * Mathf.PI), 1f) * stops.Length;
                int i = Mathf.FloorToInt(turn) % stops.Length;
                float t = turn - Mathf.Floor(turn);
                t = t * t * (3f - 2f * t);
                Color hue = Color.Lerp(stops[i], stops[(i + 1) % stops.Length], t);
                Color c = Color.Lerp(Color.white, hue, Mathf.Pow(Mathf.Clamp01(r / 0.8f), 0.8f));
                c.a = r <= 0.7f ? 1f : Mathf.Clamp01(1f - (r - 0.7f) / 0.3f) * Mathf.Clamp01((128f - r * 128f) + 0.5f);
                return c;
            });

            const float s = 10f;   // stroke width of the line icons, in pixels of a 128 px icon
            Icon(IconLockPath, (x, y) =>
            {
                float body = SdRoundRect(x, y, 64f, 80f, 36f, 30f, 8f);
                // The shackle: the top half of a ring, then two short legs into the body.
                float ring = Mathf.Abs(Mathf.Sqrt((x - 64f) * (x - 64f) + (y - 50f) * (y - 50f)) - 22f) - 5.5f;
                if (y > 50f) ring = Mathf.Min(SdSegment(x, y, 42f, 50f, 42f, 62f) - 5.5f, SdSegment(x, y, 86f, 50f, 86f, 62f) - 5.5f);
                float hole = Mathf.Min(Mathf.Sqrt((x - 64f) * (x - 64f) + (y - 76f) * (y - 76f)) - 7f, SdSegment(x, y, 64f, 76f, 64f, 92f) - 3.5f);
                return Mathf.Min(Mathf.Max(body, -hole), ring);
            });
            Icon(IconChevronPath, (x, y) =>
                Mathf.Min(SdSegment(x, y, 30f, 46f, 64f, 82f), SdSegment(x, y, 64f, 82f, 98f, 46f)) - 8f);
            Icon(IconMailPath, (x, y) =>
            {
                float box = Mathf.Abs(SdRoundRect(x, y, 64f, 64f, 46f, 34f, 9f)) - s * 0.5f;
                float flap = Mathf.Min(SdSegment(x, y, 24f, 38f, 64f, 70f), SdSegment(x, y, 64f, 70f, 104f, 38f)) - s * 0.5f;
                return Mathf.Min(box, flap);
            });
            Icon(IconSlidesPath, (x, y) =>
            {
                float screen = Mathf.Abs(SdRoundRect(x, y, 64f, 56f, 48f, 36f, 7f)) - s * 0.45f;
                float stand = Mathf.Min(SdSegment(x, y, 64f, 92f, 64f, 108f), SdSegment(x, y, 46f, 110f, 82f, 110f)) - s * 0.45f;
                float bars = Mathf.Min(SdRoundRect(x, y, 46f, 62f, 5f, 12f, 2f), Mathf.Min(SdRoundRect(x, y, 64f, 54f, 5f, 20f, 2f), SdRoundRect(x, y, 82f, 58f, 5f, 16f, 2f)));
                return Mathf.Min(Mathf.Min(screen, stand), bars);
            });
            Icon(IconPlayPath, (x, y) => SdTriangle(x, y, 42f, 26f, 42f, 102f, 104f, 64f) - 4f);
            Icon(IconPhonePath, (x, y) =>
            {
                float body = Mathf.Abs(SdRoundRect(x, y, 64f, 64f, 28f, 50f, 12f)) - s * 0.45f;
                float home = SdSegment(x, y, 56f, 100f, 72f, 100f) - 3.5f;
                return Mathf.Min(body, home);
            });
            Icon(IconPagePath, (x, y) =>
            {
                float page = Mathf.Abs(SdRoundRect(x, y, 64f, 64f, 36f, 48f, 8f)) - s * 0.45f;
                float lines = Mathf.Min(SdSegment(x, y, 46f, 46f, 82f, 46f), Mathf.Min(SdSegment(x, y, 46f, 64f, 82f, 64f), SdSegment(x, y, 46f, 82f, 70f, 82f))) - 4f;
                return Mathf.Min(page, lines);
            });
            Icon(IconPageFoldPath, (x, y) =>
            {
                // A page with its top right corner folded over.
                float edges = Mathf.Min(
                    Mathf.Min(SdSegment(x, y, 30f, 16f, 74f, 16f), SdSegment(x, y, 74f, 16f, 98f, 40f)),
                    Mathf.Min(Mathf.Min(SdSegment(x, y, 98f, 40f, 98f, 112f), SdSegment(x, y, 98f, 112f, 30f, 112f)), SdSegment(x, y, 30f, 112f, 30f, 16f)));
                float fold = Mathf.Min(SdSegment(x, y, 74f, 16f, 74f, 40f), SdSegment(x, y, 74f, 40f, 98f, 40f));
                return Mathf.Min(edges, fold) - s * 0.45f;
            });
        }

        /// <summary>Distance from the center of a square sprite of the given size, as a share of its half width.</summary>
        static float Radius01(float x, float y, float size)
        {
            float h = size * 0.5f, dx = x - h, dy = y - h;
            return Mathf.Sqrt(dx * dx + dy * dy) / h;
        }

        /// <summary>Writes a 128 px white icon from a signed distance (negative inside) given with y growing downward.</summary>
        static void Icon(string path, Func<float, float, float> sd) =>
            WriteSprite(path, 128, 128, (x, y) => Cover(sd(x, 128f - y)), Vector4.zero);

        /// <summary>Distance from a point to a line segment.</summary>
        static float SdSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float pax = px - ax, pay = py - ay, bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Signed distance from a point to a triangle (negative inside).</summary>
        static float SdTriangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d = Mathf.Min(SdSegment(px, py, ax, ay, bx, by), Mathf.Min(SdSegment(px, py, bx, by, cx, cy), SdSegment(px, py, cx, cy, ax, ay)));
            float c1 = (bx - ax) * (py - ay) - (by - ay) * (px - ax);
            float c2 = (cx - bx) * (py - by) - (cy - by) * (px - bx);
            float c3 = (ax - cx) * (py - cy) - (ay - cy) * (px - cx);
            bool inside = (c1 >= 0f && c2 >= 0f && c3 >= 0f) || (c1 <= 0f && c2 <= 0f && c3 <= 0f);
            return inside ? -d : d;
        }

        /// <summary>Anti-aliased coverage from a signed distance in pixels (negative inside).</summary>
        static float Cover(float d) => Mathf.Clamp01(0.5f - d);

        /// <summary>Signed distance from a point to a rounded rect given by center, half size, and radius.</summary>
        static float SdRoundRect(float px, float py, float cx, float cy, float hx, float hy, float rad)
        {
            float qx = Mathf.Abs(px - cx) - (hx - rad);
            float qy = Mathf.Abs(py - cy) - (hy - rad);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - rad;
        }

        static void WriteSprite(string assetPath, int w, int h, Func<float, float, float> alpha, Vector4 border) =>
            WriteSprite(assetPath, w, h, (x, y) => new Color(1f, 1f, 1f, alpha(x, y)), border);

        /// <summary>Writes a sprite whose pixels have their own colors, such as the orb's swirl. It is not sliced.</summary>
        static void WriteColorSprite(string assetPath, int w, int h, Func<float, float, Color> color) =>
            WriteSprite(assetPath, w, h, color, Vector4.zero);

        static void WriteSprite(string assetPath, int w, int h, Func<float, float, Color> color, Vector4 border)
        {
            // Editor-only texture used to encode the PNG file. The runtime never creates textures.
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color c = color(x + 0.5f, y + 0.5f);
                    c.r = Mathf.Clamp01(c.r); c.g = Mathf.Clamp01(c.g); c.b = Mathf.Clamp01(c.b); c.a = Mathf.Clamp01(c.a);
                    px[y * w + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            string full = Path.GetFullPath(assetPath);
            bool same = File.Exists(full) && SameBytes(File.ReadAllBytes(full), png);
            if (!same) File.WriteAllBytes(full, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

            var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (imp == null) throw new Exception("No texture importer for " + assetPath);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = 100f;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = true;
            imp.sRGBTexture = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.npotScale = TextureImporterNPOTScale.None;
            var ts = new TextureImporterSettings();
            imp.ReadTextureSettings(ts);
            ts.spriteMeshType = SpriteMeshType.FullRect;
            ts.spriteBorder = border;
            ts.spriteAlignment = (int)SpriteAlignment.Center;
            ts.spriteGenerateFallbackPhysicsShape = false;
            imp.SetTextureSettings(ts);
            imp.spriteBorder = border;
            imp.SaveAndReimport();
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static SpriteSet LoadSprites()
        {
            var set = new SpriteSet
            {
                rounded = LoadSprite(RoundedPath),
                outline = LoadSprite(OutlinePath),
                dashed = LoadSprite(DashedPath),
                circle = LoadSprite(CirclePath),
                shadow = LoadSprite(ShadowPath),
                pill = LoadSprite(PillPath),
                soft = LoadSprite(SoftPath),
                ring = LoadSprite(RingPath),
                swirl = LoadSprite(SwirlPath),
                iconLock = LoadSprite(IconLockPath),
                iconChevron = LoadSprite(IconChevronPath),
                iconMail = LoadSprite(IconMailPath),
                iconSlides = LoadSprite(IconSlidesPath),
                iconPlay = LoadSprite(IconPlayPath),
                iconPhone = LoadSprite(IconPhonePath),
                iconPage = LoadSprite(IconPagePath),
                iconPageFold = LoadSprite(IconPageFoldPath),
                outlineThin = LoadSprite(OutlineThinPath),
                outlineThick = LoadSprite(OutlineThickPath),
            };
            return set;
        }

        static Sprite LoadSprite(string path)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null) throw new Exception("Sprite did not import: " + path);
            return s;
        }

        // ------------------------------------------------------------------ volume camera configuration

        static void CreateVolumeConfig()
        {
            EnsureFolder(GeneratedDir, "Resources");
            // Move a configuration from the old place, so it keeps its GUID and the scene keeps its reference.
            if (AssetDatabase.LoadAssetAtPath<VolumeCameraWindowConfiguration>(ConfigPath) == null
                && AssetDatabase.LoadAssetAtPath<VolumeCameraWindowConfiguration>(OldConfigPath) != null)
            {
                string error = AssetDatabase.MoveAsset(OldConfigPath, ConfigPath);
                if (!string.IsNullOrEmpty(error)) throw new Exception("Could not move " + OldConfigPath + " to " + ConfigPath + ": " + error);
                Debug.Log("[MZ] build moved " + OldConfigPath + " to " + ConfigPath);
            }
            var cfg = AssetDatabase.LoadAssetAtPath<VolumeCameraWindowConfiguration>(ConfigPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<VolumeCameraWindowConfiguration>();
                AssetDatabase.CreateAsset(cfg, ConfigPath);
            }
            // Mode has no public setter, so set the serialized field.
            var so = new SerializedObject(cfg);
            var mode = so.FindProperty("m_Mode");
            if (mode == null) throw new Exception("VolumeCameraWindowConfiguration has no m_Mode field");
            mode.intValue = (int)VolumeCamera.PolySpatialVolumeCameraMode.Unbounded;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssets();
            if (cfg.Mode != VolumeCamera.PolySpatialVolumeCameraMode.Unbounded) throw new Exception("Could not set the volume camera configuration to Unbounded");
        }

        static VolumeCameraWindowConfiguration LoadVolumeConfig()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<VolumeCameraWindowConfiguration>(ConfigPath);
            if (cfg == null) throw new Exception("Volume camera configuration not found at " + ConfigPath);
            if (cfg.Mode != VolumeCamera.PolySpatialVolumeCameraMode.Unbounded) throw new Exception(ConfigPath + " is not Unbounded");
            return cfg;
        }

        // ------------------------------------------------------------------ scene

        /// <summary>Builds and saves one scene. Both scenes have the same objects; MZWorld.mode picks the demo.</summary>
        static void BuildScene(string scenePath, MZDemoMode mode, bool space, bool story = false)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Load the assets only after NewScene. NewScene unloads assets that no open scene uses, and a reference to
            // an unloaded asset is saved as empty. The first builder loaded the config before NewScene, so the scene
            // was saved without it.
            var sprites = LoadSprites();
            var config = LoadVolumeConfig();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null) throw new Exception("TMP font not found at " + FontPath);
            var ink = AssetDatabase.LoadAssetAtPath<Material>(InkMaterialPath);
            if (ink == null) throw new Exception("The ink material was not found at " + InkMaterialPath);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetPositionAndRotation(MZWorld.ViewerPoint, Quaternion.identity);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            bool simple = mode == MZDemoMode.Simple;
            cam.backgroundColor = simple ? SimpleBackground : MZPalette.Ink;
            cam.fieldOfView = simple ? SimpleFieldOfView : 60f;
            if (simple) camGo.transform.rotation = Quaternion.Euler(SimplePitch, 0f, 0f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 50f;
            camGo.AddComponent<AudioListener>();

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            ForgetUnloadedDefaultActions();
            var module = esGo.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();

            var vcGo = new GameObject("Volume Camera");
            var vc = vcGo.AddComponent<VolumeCamera>();
            vc.WindowConfiguration = config;
            EditorUtility.SetDirty(vc);

            var themeGo = new GameObject("MZ Theme");
            var theme = themeGo.AddComponent<MZTheme>();
            theme.roundedRect = sprites.rounded;
            theme.roundedOutline = sprites.outline;
            theme.dashedOutline = sprites.dashed;
            theme.circle = sprites.circle;
            theme.shadow = sprites.shadow;
            theme.pill = sprites.pill;
            theme.soft = sprites.soft;
            theme.ring = sprites.ring;
            theme.swirl = sprites.swirl;
            theme.iconLock = sprites.iconLock;
            theme.iconChevron = sprites.iconChevron;
            theme.iconMail = sprites.iconMail;
            theme.iconSlides = sprites.iconSlides;
            theme.iconPlay = sprites.iconPlay;
            theme.iconPhone = sprites.iconPhone;
            theme.iconPage = sprites.iconPage;
            theme.iconPageFold = sprites.iconPageFold;
            theme.outlineThin = sprites.outlineThin;
            theme.outlineThick = sprites.outlineThick;
            theme.font = font;
            theme.inkMaterial = ink;
            theme.ResetColors();

            var worldGo = new GameObject("MZ World");
            if (space)
            {
                var spaceWorld = worldGo.AddComponent<MZSpaceWorld>();
                spaceWorld.theme = theme;
                spaceWorld.viewCamera = cam;
                spaceWorld.story = story;
                // Hand tracking (the middle finger pinch that opens the menu) needs an AR Session in the scene, on the headset and in Play to Device.
                var arGo = new GameObject("AR Session");
                arGo.AddComponent<UnityEngine.XR.ARFoundation.ARSession>();
            }
            else
            {
                var world = worldGo.AddComponent<MZWorld>();
                world.theme = theme;
                world.viewCamera = cam;
                world.mode = mode;
                world.freePlay = false;
                // Part 2 starts at its step 1, which shows Carol's view.
                world.startViewer = simple ? MZIds.Carol : MZIds.Alice;
            }

            // Check before saving, and fail the build when a reference is missing.
            if (vc.WindowConfiguration == null || AssetDatabase.GetAssetPath(vc.WindowConfiguration) != ConfigPath)
                throw new Exception("The Volume Camera does not use " + ConfigPath + ", so the scene is not saved");
            if (theme.font == null || theme.roundedRect == null || theme.roundedOutline == null || theme.dashedOutline == null
                || theme.circle == null || theme.shadow == null || theme.pill == null
                || theme.soft == null || theme.ring == null || theme.swirl == null || theme.iconLock == null || theme.iconChevron == null
                || theme.iconMail == null || theme.iconSlides == null || theme.iconPlay == null || theme.iconPhone == null
                || theme.iconPage == null || theme.iconPageFold == null || theme.outlineThin == null || theme.outlineThick == null
                || theme.inkMaterial == null)
                throw new Exception("The theme is missing a sprite or the font, so the scene is not saved");

            if (!EditorSceneManager.SaveScene(scene, scenePath)) throw new Exception("Could not save " + scenePath);
            CheckSavedConfig(scenePath);
        }

        /// <summary>
        /// Makes or updates the ink material: a copy of the font's own material with _WeightNormal 0.1 and _WeightBold
        /// 1.1 (the font's material has 0 and 0.75). It keeps the font's shader and atlas, so it adds no texture.
        /// </summary>
        static void CreateInkMaterial()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null || font.material == null) throw new Exception("TMP font or its material not found at " + FontPath);
            var src = font.material;
            var ink = AssetDatabase.LoadAssetAtPath<Material>(InkMaterialPath);
            if (ink == null)
            {
                ink = new Material(src) { name = Path.GetFileNameWithoutExtension(InkMaterialPath) };
                AssetDatabase.CreateAsset(ink, InkMaterialPath);
            }
            else
            {
                ink.shader = src.shader;
                ink.CopyPropertiesFromMaterial(src);
            }
            ink.SetFloat("_WeightNormal", InkWeightNormal);
            ink.SetFloat("_WeightBold", InkWeightBold);
            EditorUtility.SetDirty(ink);
            AssetDatabase.SaveAssets();
            if (ink.shader == null || ink.shader.name != "TextMeshPro/Mobile/Distance Field")
                throw new Exception("The ink material does not use TextMeshPro/Mobile/Distance Field");
        }

        /// <summary>
        /// The Input System keeps its default UI actions in a private static field of InputSystemUIInputModule. Their
        /// action asset lives only in memory, and the saved scene keeps its own copy, so opening the next scene unloads
        /// it. A second AssignDefaultActions in the same Editor session would then fail with "Action 'UI/Point' must
        /// be part of an InputActionAsset". This forgets the unloaded actions, so the module makes a fresh set. It
        /// does nothing when the actions are still loaded, or when a later Input System renames the field.
        /// </summary>
        static void ForgetUnloadedDefaultActions()
        {
            var field = typeof(InputSystemUIInputModule).GetField("defaultActions", BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null || !(field.GetValue(null) is DefaultInputActions actions)) return;
            if (actions.asset == null) field.SetValue(null, null);
        }

        /// <summary>
        /// Reads the saved scene file and checks that the Volume Camera's output configuration is MZUnboundedConfig.
        /// A reference that is lost on the way to the file is saved as "{fileID: 0}", so this check reads the file itself.
        /// </summary>
        static void CheckSavedConfig(string scenePath)
        {
            string guid = AssetDatabase.AssetPathToGUID(ConfigPath);
            if (string.IsNullOrEmpty(guid)) throw new Exception("No GUID for " + ConfigPath);
            string line = null;
            foreach (var l in File.ReadAllLines(Path.GetFullPath(scenePath)))
                if (l.TrimStart().StartsWith("m_OutputConfiguration:", StringComparison.Ordinal)) { line = l.Trim(); break; }
            if (line == null) throw new Exception(scenePath + " has no m_OutputConfiguration line");
            if (line.IndexOf("guid: " + guid, StringComparison.Ordinal) < 0)
                throw new Exception(scenePath + " was saved with \"" + line + "\" instead of a reference to " + ConfigPath + " (guid " + guid + ")");
            Debug.Log("[MZ] build check ok: the Volume Camera of " + scenePath + " uses " + ConfigPath + " (guid " + guid + ")");
        }

        /// <summary>True when Standalone (the Editor and Play to Device) loads the PolySpatial XR loader, which streams hands.</summary>
        public static bool HandTrackingReady()
        {
            const string key = "com.unity.xr.management.loader_settings";
            if (!EditorBuildSettings.TryGetConfigObject(key, out UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget per) || per == null) return true;
            var manager = per.ManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (manager == null) return false;
            foreach (var loader in manager.activeLoaders)
                if (loader != null && loader.GetType().FullName == "Unity.PolySpatial.XR.Internals.PolySpatialXRLoader") return true;
            return false;
        }

        /// <summary>
        /// Lets Play to Device stream hand tracking into the Editor: the Standalone build target uses the PolySpatial
        /// XR loader (and not XR Simulation), as PolySpatial's Play to Device guide asks. The visionOS loader is
        /// already set. The fist gesture that opens the menu needs it.
        /// </summary>
        [MenuItem("MultiZone/Enable Hand Tracking for Play to Device")]
        public static void EnableHandTracking()
        {
            const string key = "com.unity.xr.management.loader_settings";
            if (!EditorBuildSettings.TryGetConfigObject(key, out UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget per) || per == null)
            {
                Debug.LogWarning("[MZ] No XR settings asset; open Project Settings > XR Plug-in Management once.");
                return;
            }
            var group = BuildTargetGroup.Standalone;
            if (!per.HasSettingsForBuildTarget(group)) per.CreateDefaultSettingsForBuildTarget(group);
            if (!per.HasManagerSettingsForBuildTarget(group)) per.CreateDefaultManagerSettingsForBuildTarget(group);
            var manager = per.ManagerSettingsForBuildTarget(group);
            UnityEditor.XR.Management.Metadata.XRPackageMetadataStore.RemoveLoader(manager, "UnityEngine.XR.Simulation.SimulationLoader", group);
            bool ok = UnityEditor.XR.Management.Metadata.XRPackageMetadataStore.AssignLoader(manager, "Unity.PolySpatial.XR.Internals.PolySpatialXRLoader", group);
            EditorUtility.SetDirty(per);
            AssetDatabase.SaveAssets();
            Debug.Log("[MZ] hand tracking for Play to Device: PolySpatial XR loader on Standalone " + (ok ? "set" : "already set or not found"));
        }

        /// <summary>Part 1 (the spatial system) is first in Build Profiles, so device builds open it, and Part 2 is second. The full scene stays out.</summary>
        static void UpdateBuildSettings()
        {
            var list = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(SpaceScenePath, true), new EditorBuildSettingsScene(ScenePath, true),
            };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != ScenePath && s.path != SpaceScenePath && s.path != FullScenePath && s.path != OldScenePath) list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();
        }

        static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        // ------------------------------------------------------------------ preview screenshots

        /// <summary>
        /// Opens the scene without entering play mode, builds the world in edit mode, renders the main camera to
        /// 1920 x 1080 PNGs in the folder named by MZ_SHOTS_DIR (or Temp/MZShots), then destroys the temporary
        /// objects without saving the scene. preview_alice.png and preview_bob.png show story step MZ_PREVIEW_STEP
        /// (default 5, numbered from 0); the other files show other steps.
        /// </summary>
        public static void RenderPreview()
        {
            MZWorld world = null;
            try
            {
                string dir = ShotsDir();
                if (!File.Exists(Path.GetFullPath(FullScenePath))) BuildAll();

                // The preview shows the full 17-step demo.
                EditorSceneManager.OpenScene(FullScenePath, OpenSceneMode.Single);
                world = Object.FindAnyObjectByType<MZWorld>();
                if (world == null) throw new Exception("No MZWorld in " + FullScenePath);
                world.BuildNow();
                var cam = world.Camera;
                if (cam == null) throw new Exception("No camera");

                bool details = Environment.GetEnvironmentVariable("MZ_PREVIEW_DETAIL") != "0";
                int step = 5;
                string env = Environment.GetEnvironmentVariable("MZ_PREVIEW_STEP");
                if (!string.IsNullOrEmpty(env) && int.TryParse(env, out var parsed)) step = parsed;

                var shots = new List<(int step, string viewer, string file)>
                {
                    (step, MZIds.Alice, "preview_alice.png"),
                    (step, MZIds.Bob, "preview_bob.png"),
                    (0, MZIds.Carol, "preview_step00_carol.png"),
                    (9, MZIds.Carol, "preview_step09_carol.png"),
                    (14, MZIds.Alice, "preview_step14_alice.png"),
                    (16, MZIds.Bob, "preview_step16_bob.png"),
                };
                foreach (var s in shots)
                {
                    if (world.Story.Current != s.step) world.Story.GoTo(s.step);
                    world.FlushNow();
                    world.SetViewer(s.viewer);
                    world.FlushNow();
                    string path = Path.Combine(dir, s.file);
                    RenderCamera(cam, path, 1920, 1080);
                    Debug.Log("[MZ] preview " + s.file + " step " + s.step + " as " + s.viewer);
                    if (details && (s.step == step || s.step == 14 || s.step == 16))
                        RenderDetails(world, cam, dir, "detail_s" + s.step.ToString("00") + "_" + s.viewer + "_");
                }

                CheckViews(world);
                world.Teardown();
                Debug.Log("[MZ] preview ok: " + dir);
            }
            catch (Exception e)
            {
                Debug.LogError("[MZ] preview ERROR: " + e);
                if (world != null) world.Teardown();
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Checks that a "Viewing as" chip switches the viewer, and that every panel shown is one the viewer may see:
        /// their own window, a window public to them, or a view of a window every teammate can see.
        /// </summary>
        static void CheckViews(MZWorld world)
        {
            world.Story.GoTo(9);
            world.FlushNow();
            world.SetViewer(MZIds.Alice);
            world.FlushNow();
            UnityEngine.UI.Button chip = null;
            foreach (var b in world.Hud.GetComponentsInChildren<UnityEngine.UI.Button>(true)) if (b.name == "View as Bob") chip = b;
            if (chip == null) throw new Exception("No View as Bob chip in the HUD");
            chip.onClick.Invoke();
            world.FlushNow();
            if (world.Viewer != MZIds.Bob) throw new Exception("The View as Bob chip did not switch the viewer");
            Debug.Log("[MZ] chip check ok: viewer is now " + world.Viewer);

            int problems = 0;
            for (int step = 0; step < world.Story.Count; step++)
            {
                world.Story.GoTo(step);
                foreach (var viewer in MZIds.UserIds)
                {
                    world.SetViewer(viewer);
                    world.FlushNow();
                    var s = world.State;
                    foreach (var p in world.Panels)
                    {
                        var app = s.App(p.AppId);
                        bool ok = app != null && (p.IsView ? s.IsVisibleToAll(app) : s.CanView(viewer, app));
                        if (!ok)
                        {
                            problems++;
                            Debug.LogError("[MZ] privacy FAIL: step " + step + ", " + viewer + " sees panel " + p.Key);
                        }
                    }
                }
            }
            if (problems > 0) throw new Exception(problems + " panels were shown to a viewer who may not see them");
            Debug.Log("[MZ] privacy check ok: every panel in every step and view is visible to its viewer");
        }

        /// <summary>
        /// Renders one close-up per slot: the camera stays at the viewer point, turns to the slot's center, and
        /// narrows its field of view until the slot fills the frame. Used to check text and layout in detail.
        /// </summary>
        static void RenderDetails(MZWorld world, Camera cam, string dir, string prefix)
        {
            var pos = cam.transform.position;
            var rot = cam.transform.rotation;
            float fov = cam.fieldOfView;
            try
            {
                foreach (MZSlot slot in Enum.GetValues(typeof(MZSlot)))
                {
                    if (world.CanvasFor(slot) == null) continue;
                    Vector3 c = MZWorld.SlotCenter(slot);
                    Vector2 size = MZWorld.SlotSize(slot) * MZWorld.CanvasScale;
                    float dist = Vector3.Distance(c, pos);
                    float halfH = Mathf.Max(size.y * 0.5f, size.x * 0.5f * 9f / 16f) * 1.08f;
                    cam.transform.rotation = Quaternion.LookRotation(c - pos, Vector3.up);
                    cam.fieldOfView = 2f * Mathf.Atan(halfH / dist) * Mathf.Rad2Deg;
                    RenderCamera(cam, Path.Combine(dir, prefix + slot + ".png"), 1920, 1080);
                }
            }
            finally
            {
                cam.transform.rotation = rot;
                cam.fieldOfView = fov;
            }
        }

        static string ShotsDir()
        {
            string dir = Environment.GetEnvironmentVariable("MZ_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath("Temp/MZShots");
            Directory.CreateDirectory(dir);
            return dir;
        }

        // ------------------------------------------------------------------ story screenshots and interaction checks

        sealed class StoryShot
        {
            public int step;
            public string viewer;
            public string file;
            public MZSlot[] slots;
            public Action<MZWorld> before;

            public StoryShot(int step, string viewer, string file, params MZSlot[] slots)
            {
                this.step = step;
                this.viewer = viewer;
                this.file = file;
                this.slots = slots;
            }
        }

        /// <summary>
        /// Renders story states that show the interactive parts (cards, the source picker, the comparison zone
        /// controls, the plan window, the pair zone footprint, and the HUD) to MZ_SHOTS_DIR as story_*.png, with
        /// close-ups of the slots that matter. Then it checks that every card appears only to its recipient, and
        /// it drives the controls through the same handlers a pointer would use: a drag into the Project zone,
        /// a refused drag, card buttons, the source picker, the comparison zone buttons, the Decisions and plan
        /// window buttons, Say, and Follow story. Logs "[MZ] story ok", or exits with code 1 in batch mode.
        /// </summary>
        public static void RenderStory()
        {
            MZWorld world = null;
            try
            {
                string dir = ShotsDir();
                if (!File.Exists(Path.GetFullPath(FullScenePath))) BuildAll();
                // The story shots show the full 17-step demo.
                EditorSceneManager.OpenScene(FullScenePath, OpenSceneMode.Single);
                world = Object.FindAnyObjectByType<MZWorld>();
                if (world == null) throw new Exception("No MZWorld in " + FullScenePath);
                world.BuildNow();
                var cam = world.Camera;
                if (cam == null) throw new Exception("No camera");
                bool details = Environment.GetEnvironmentVariable("MZ_PREVIEW_DETAIL") != "0";

                var shots = new List<StoryShot>
                {
                    new StoryShot(2, MZIds.Bob, "story_s02_bob", MZSlot.Left, MZSlot.Center),
                    new StoryShot(2, MZIds.Carol, "story_s02_carol", MZSlot.Left),
                    new StoryShot(2, MZIds.Alice, "story_s02_alice", MZSlot.Left),
                    new StoryShot(4, MZIds.Bob, "story_s04_bob", MZSlot.UpperRight, MZSlot.Left),
                    new StoryShot(7, MZIds.Carol, "story_s07_carol", MZSlot.Left),
                    new StoryShot(7, MZIds.Carol, "story_s07_carol_picker", MZSlot.Left) { before = OpenCarolPicker },
                    new StoryShot(9, MZIds.Carol, "story_s09_carol", MZSlot.Left, MZSlot.LowerRight),
                    new StoryShot(11, MZIds.Alice, "story_s11_alice", MZSlot.Right, MZSlot.LowerRight),
                    new StoryShot(12, MZIds.Bob, "story_s12_bob", MZSlot.Left, MZSlot.UpperLeft),
                    new StoryShot(14, MZIds.Alice, "story_s14_alice", MZSlot.UpperLeft, MZSlot.LowerCenter),
                };
                foreach (var shot in shots)
                {
                    Show(world, shot.step, shot.viewer);
                    if (shot.before != null)
                    {
                        shot.before(world);
                        world.FlushNow();
                    }
                    RenderCamera(cam, Path.Combine(dir, shot.file + ".png"), 1920, 1080);
                    Debug.Log("[MZ] story shot " + shot.file + " (step " + shot.step + " as " + shot.viewer + ")");
                    if (details)
                        foreach (var slot in shot.slots)
                            RenderSlot(world, cam, slot, Path.Combine(dir, shot.file + "_" + slot + ".png"));
                }

                CheckCards(world);
                CheckInteraction(world, cam, details ? dir : null);
                world.Teardown();
                Debug.Log("[MZ] story ok: " + dir);
            }
            catch (Exception e)
            {
                Debug.LogError("[MZ] story ERROR: " + e);
                if (world != null) world.Teardown();
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        // ------------------------------------------------------------------ simple demo screenshots

        /// <summary>
        /// Renders the simple demo in edit mode with the orb frozen: simple_step1_carol.png (the outline lifted over
        /// Everyone, as in a drag), simple_step2_carol.png (the "Share with" picker), simple_step3_alice.png (the
        /// bubble), simple_step4_carol.png (the "Change to" card), simple_step5_bob.png (the bubble), and step 5 as
        /// Alice and Carol. It checks that the bubble shows only to its listener, that no viewer sees a window they
        /// may not see, and that Bob's view at step 5 has no panel for the report. Logs "[MZ] simple ok".
        /// </summary>
        public static void RenderSimple()
        {
            MZWorld world = null;
            bool frozen = MZOrbView.Frozen;
            try
            {
                string dir = ShotsDir();
                if (!File.Exists(Path.GetFullPath(ScenePath))) BuildAll();
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                world = Object.FindAnyObjectByType<MZWorld>();
                if (world == null || !world.IsSimple) throw new Exception("No simple MZWorld in " + ScenePath);
                MZOrbView.Frozen = true;
                world.BuildNow();
                var cam = world.Camera;
                int fails = 0;
                void Expect(bool ok, string what)
                {
                    if (ok) Debug.Log("[MZ] simple check ok: " + what);
                    else { fails++; Debug.LogError("[MZ] simple check FAIL: " + what); }
                }
                void Shot(string file)
                {
                    world.FlushNow();
                    RenderCamera(cam, Path.Combine(dir, file), 1920, 1080);
                    Debug.Log("[MZ] simple shot " + file);
                }

                ShowSimple(world, 0);
                var outline = world.PanelFor(MZIds.CarolOutline);
                Expect(outline != null && outline.PlayScriptedDrag(MZIds.TeamProject, 0, null, true), "the scripted drag lifts Talk outline over Everyone");
                Expect(outline != null && outline.DropLabelText == "Everyone will see this", "the drop pill says \"Everyone will see this\"");
                Shot("simple_step1_carol.png");
                if (outline != null) outline.ReleaseScriptedDrag();
                world.FlushNow();
                Expect(world.State.ZoneOf(MZIds.CarolOutline).id == MZIds.TeamProject, "the outline lands in Everyone");

                ShowSimple(world, 1);
                var report = world.PanelFor(MZIds.CarolReport);
                Expect(report != null && report.OpenSharePicker() != null, "the \"Share with\" picker opens on Report");
                Shot("simple_step2_carol.png");

                ShowSimple(world, 2);
                var aliceLine = MZSimpleScenario.Line(world.State, MZIds.Alice, MZIds.AliceEmail);
                Expect(aliceLine != null && world.Caption.Open(aliceLine.id), "Alice's bubble opens");
                world.FlushNow();
                Expect(world.PanelFor(MZIds.AliceEmail) != null && world.PanelFor(MZIds.AliceEmail).IsGlowing
                    && world.PanelFor(MZIds.CarolOutline) != null && world.PanelFor(MZIds.CarolOutline).IsGlowing, "the email and the outline glow");
                Shot("simple_step3_alice.png");

                ShowSimple(world, 3);
                var carolOutline = world.PanelFor(MZIds.CarolOutline);
                Expect(carolOutline != null && carolOutline.OpenValuePicker() != null, "the \"Change to\" card opens on Talk outline");
                Shot("simple_step4_carol.png");

                ShowSimple(world, 4);
                var bobLine = MZSimpleScenario.Line(world.State, MZIds.Bob, MZIds.BobDemo);
                Expect(bobLine != null && world.Caption.Open(bobLine.id), "Bob's bubble opens");
                Expect(world.PanelFor(MZIds.CarolReport) == null, "Bob's view has no panel for the report");
                Shot("simple_step5_bob.png");
                foreach (var v in new[] { MZIds.Alice, MZIds.Carol })
                {
                    world.SetViewer(v);
                    world.FlushNow();
                    Expect(!world.Caption.IsOpen, "the bubble does not show in " + v + "'s view");
                    Shot("simple_step5_" + v + ".png");
                }

                // Every panel in every step and view is one the viewer may see.
                for (int step = 0; step < world.Story.Count; step++)
                {
                    ShowSimple(world, step);
                    foreach (var viewer in MZIds.UserIds)
                    {
                        world.SetViewer(viewer);
                        world.FlushNow();
                        foreach (var p in world.Panels)
                        {
                            var app = world.State.App(p.AppId);
                            Expect(app != null && world.State.CanView(viewer, app), "step " + (step + 1) + ": " + viewer + " may see " + p.Key);
                        }
                    }
                }
                world.Teardown();
                if (fails > 0) throw new Exception(fails + " simple checks failed");
                Debug.Log("[MZ] simple ok: " + dir);
            }
            catch (Exception e)
            {
                Debug.LogError("[MZ] simple ERROR: " + e);
                if (world != null) world.Teardown();
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
            finally
            {
                MZOrbView.Frozen = frozen;
            }
        }

        /// <summary>Shows a step of the simple demo as its own viewer, with every earlier step done.</summary>
        static void ShowSimple(MZWorld world, int step)
        {
            world.Story.GoTo(step);
            world.FlushNow();
            var s = world.Story.CurrentStep;
            if (s != null && !string.IsNullOrEmpty(s.viewAs)) world.SetViewer(s.viewAs);
            world.FlushNow();
        }

        static void Show(MZWorld world, int step, string viewer)
        {
            world.Story.GoTo(step);
            world.FlushNow();
            world.SetViewer(viewer);
            world.FlushNow();
        }

        static MZCardView FirstCard(MZPanelView panel)
        {
            if (panel == null) return null;
            foreach (var v in panel.CardViews.Values) if (v != null) return v;
            return null;
        }

        static void OpenCarolPicker(MZWorld world)
        {
            var card = FirstCard(world.PanelFor(MZIds.CarolScript));
            if (card == null) throw new Exception("Carol has no card on her talk script at step 7");
            card.FindButton(MZButtons.ChangeMine).onClick.Invoke();
        }

        /// <summary>
        /// For every step and viewer: every card view on screen belongs to the viewer, and every open card of the
        /// viewer is on screen, on the panel of the window it is about.
        /// </summary>
        static void CheckCards(MZWorld world)
        {
            int problems = 0, shown = 0;
            for (int step = 0; step < world.Story.Count; step++)
            {
                foreach (var viewer in MZIds.UserIds)
                {
                    Show(world, step, viewer);
                    var s = world.State;
                    var onScreen = new HashSet<string>();
                    foreach (var p in world.Panels)
                    {
                        if (p == null) continue;
                        foreach (var kv in p.CardViews)
                        {
                            if (kv.Value == null) continue;
                            var c = s.Card(kv.Key);
                            if (c == null || c.recipient != viewer || !c.IsOpen || c.anchorAppId != p.AppId)
                            {
                                problems++;
                                Debug.LogError("[MZ] card FAIL: step " + step + ", " + viewer + " sees card " + kv.Key + " on " + p.Key);
                            }
                            onScreen.Add(kv.Key);
                        }
                    }
                    foreach (var c in s.CardsFor(viewer, true))
                    {
                        if (onScreen.Contains(c.id)) { shown++; continue; }
                        problems++;
                        Debug.LogError("[MZ] card FAIL: step " + step + ", " + viewer + " does not see their open card " + c.id + " on " + c.anchorAppId);
                    }
                }
            }
            if (problems > 0) throw new Exception(problems + " card display problems");
            Debug.Log("[MZ] card check ok: " + shown + " card views across all steps, each shown only to its recipient");
        }

        /// <summary>Drives every control through the handlers a pointer or a click would call, and checks the state after each.</summary>
        static void CheckInteraction(MZWorld world, Camera cam, string shotsDir)
        {
            int fails = 0;
            void Expect(bool ok, string what)
            {
                if (ok) Debug.Log("[MZ] check ok: " + what);
                else { fails++; Debug.LogError("[MZ] check FAIL: " + what); }
            }
            void Click(UnityEngine.UI.Button b, string what)
            {
                if (b == null) { Expect(false, "button exists: " + what); return; }
                b.onClick.Invoke();
                world.FlushNow();
            }

            // 1. Bob drags the grading rubric into Project cell 1, as in story step 1.
            Show(world, 0, MZIds.Bob);
            var rubric = world.PanelFor(MZIds.BobRubric);
            var project = world.ZoneViewFor(MZIds.TeamProject);
            Expect(rubric != null && project != null, "drag setup: Bob sees the grading rubric and the Project zone");
            if (rubric != null && project != null)
            {
                Vector2 a = cam.WorldToScreenPoint(rubric.transform.position);
                var r = project.PanelRect(0);
                Vector2 b = cam.WorldToScreenPoint(project.Grid.TransformPoint(new Vector3(r.center.x, -r.center.y, 0f)));
                var e = new PointerEventData(null) { position = a };
                rubric.OnPointerDown(e);
                for (int i = 1; i <= 40; i++)
                {
                    e.position = Vector2.Lerp(a, b, i / 40f);
                    rubric.OnDrag(e);
                }
                Expect(rubric.IsDragging, "the dragged panel follows the pointer");
                Expect(project.HighlightedCell == 0, "Project cell 1 lights up under the dragged panel (lit: " + project.HighlightedCell + ")");
                if (shotsDir != null)
                {
                    RenderCamera(cam, Path.Combine(shotsDir, "story_drag_bob.png"), 1920, 1080);
                    RenderSlot(world, cam, MZSlot.Center, Path.Combine(shotsDir, "story_drag_bob_Center.png"), 0f);
                }
                rubric.OnPointerUp(e);
                world.FlushNow();
                var z = world.State.ZoneOf(MZIds.BobRubric);
                Expect(z != null && z.id == MZIds.TeamProject && world.State.CellOf(MZIds.BobRubric) == 0, "the drop moved the grading rubric into Project cell 1");
                var moved = world.PanelFor(MZIds.BobRubric);
                Expect(moved != null && moved.ZoneId == MZIds.TeamProject && !moved.IsDragging, "the panel now sits in the Project zone");
                Expect(project.HighlightedCell == -1, "the highlight is cleared after the drop");
            }

            // 2. Bob tries to drag Carol's talk outline. It does not move, and a toast says who can move it.
            Show(world, 2, MZIds.Bob);
            var outline = world.PanelFor(MZIds.CarolOutline);
            Expect(outline != null, "Bob sees Carol's talk outline in the Project zone");
            if (outline != null)
            {
                Vector2 a = cam.WorldToScreenPoint(outline.transform.position);
                var e = new PointerEventData(null) { position = a };
                outline.OnPointerDown(e);
                e.position = a + new Vector2(40f, -30f);
                outline.OnDrag(e);
                outline.OnPointerUp(e);
                world.FlushNow();
                var toast = outline.GetComponentInChildren<MZToast>(true);
                Expect(world.State.ZoneOf(MZIds.CarolOutline).id == MZIds.TeamProject && !outline.IsDragging, "Bob cannot move Carol's window");
                Expect(toast != null && toast.Text == "Only Carol can move this window", "the toast says \"Only Carol can move this window\"");
            }

            // 3. Bob's card: Compare with team opens the comparison zone.
            var demoCard = FirstCard(world.PanelFor(MZIds.BobDemo));
            Expect(demoCard != null, "Bob's card sits on his demo plan");
            if (demoCard != null) Click(demoCard.FindButton(MZButtons.CompareWithTeam), MZButtons.CompareWithTeam);
            var cmp = world.State.ComparisonFor(MZIds.TalkMinutes);
            Expect(cmp != null && world.ZoneViewFor(cmp.id) != null, "Compare with team opened the comparison zone");
            Expect(FirstCard(world.PanelFor(MZIds.BobDemo)) == null, "the card is gone after Compare with team");

            if (cmp != null)
            {
                // 4. The comparison zone buttons. Talk length is not a limit topic, so there is no options button.
                var controls = world.ComparisonViewFor(cmp.id);
                // The zone holds no source yet (cell 3 is empty), so the settle button says so.
                Expect(controls != null && controls.FindButton(MZButtons.SettleWithoutSource) != null && controls.FindButton(MZButtons.WellHandleIt) != null
                    && controls.FindButton(MZButtons.Close) != null && controls.FindButton(MZButtons.AskForOptions) == null,
                    "the comparison zone shows Settle without a source, We'll handle it, and Close, and no options button");
                if (controls != null) Click(controls.FindButton(MZButtons.SettleWithoutSource), MZButtons.SettleWithoutSource);
                var dec = world.State.Plan.DecisionFor(MZIds.TalkMinutes);
                Expect(cmp.settled && dec != null, "Settled drafted a decision");

                // 5. The Decisions window: Confirm, Mine, and Done as Bob.
                if (dec != null)
                {
                    Click(MZUI.FindButton(world.PanelFor(MZIds.DecisionsWindow).transform, MZButtons.Confirm), "Confirm");
                    Expect(dec.IsConfirmedBy(MZIds.Bob), "Confirm counts Bob");
                    Click(MZUI.FindButton(world.PanelFor(MZIds.DecisionsWindow).transform, MZButtons.Mine), "Mine");
                    Expect(dec.steps.Exists(st => st.owner == MZIds.Bob), "Mine gives Bob his step");
                    Click(MZUI.FindButton(world.PanelFor(MZIds.DecisionsWindow).transform, MZButtons.Done), "Done");
                    Expect(MZNumber.Same(world.State.App(MZIds.BobDemo).Fact(MZIds.TalkMinutes).number, dec.value), "Done put the decided value into Bob's demo plan");
                }

                // 6. Close returns Bob's demo plan to his private zone.
                Click(world.ComparisonViewFor(cmp.id) != null ? world.ComparisonViewFor(cmp.id).FindButton(MZButtons.Close) : null, MZButtons.Close);
                Expect(world.State.ComparisonFor(MZIds.TalkMinutes) == null && world.State.ZoneOf(MZIds.BobDemo).id == MZIds.PrivBob,
                    "Close removed the comparison zone and returned the demo plan to Bob");
            }

            // 7. A limit topic: Alice compares her slide deck with the grading rubric and asks the mediator for options.
            Show(world, 1, MZIds.Alice);
            var slidesCard = FirstCard(world.PanelFor(MZIds.AliceSlides));
            Expect(slidesCard != null, "Alice's slide count card sits on her slide deck");
            if (slidesCard != null) Click(slidesCard.FindButton(MZButtons.CompareWithTeam), MZButtons.CompareWithTeam);
            var cmp2 = world.State.ComparisonFor(MZIds.SlideCount);
            var limitControls = cmp2 != null ? world.ComparisonViewFor(cmp2.id) : null;
            Expect(limitControls != null && limitControls.FindButton(MZButtons.AskForOptions) != null, "a limit topic shows Ask the mediator for options");
            if (limitControls != null)
            {
                Click(limitControls.FindButton(MZButtons.AskForOptions), MZButtons.AskForOptions);
                limitControls = world.ComparisonViewFor(cmp2.id);
                Expect(cmp2.options.Count > 0 && limitControls != null && limitControls.OptionsNote != null, "the options note shows the mediator's options");
                if (shotsDir != null)
                {
                    RenderCamera(cam, Path.Combine(shotsDir, "story_options_alice.png"), 1920, 1080);
                    RenderSlot(world, cam, MZSlot.UpperRight, Path.Combine(shotsDir, "story_options_alice_UpperRight.png"), MZComparisonView.NoteGap + MZComparisonView.NoteWidth + 20f, 0f);
                }
            }

            // 8. The source picker: Carol copies the decided value into her talk script.
            Show(world, 7, MZIds.Carol);
            var scriptCard = FirstCard(world.PanelFor(MZIds.CarolScript));
            Expect(scriptCard != null, "Carol's follow-through card sits on her talk script");
            if (scriptCard != null)
            {
                string id = scriptCard.CardId;
                Click(scriptCard.FindButton(MZButtons.ChangeMine), MZButtons.ChangeMine);
                scriptCard = FirstCard(world.PanelFor(MZIds.CarolScript));
                Expect(world.State.Card(id).pickerOpen && scriptCard != null && scriptCard.FindButton("option:" + MZIds.DecisionsWindow) != null,
                    "Change mine opens the source picker with the Decisions window");
                if (scriptCard != null) Click(scriptCard.FindButton("option:" + MZIds.DecisionsWindow), "the Decisions window option");
                Expect(MZNumber.Same(world.State.App(MZIds.CarolScript).Fact(MZIds.TalkMinutes).number, 10f) && world.State.Card(id).state == MZCardState.Done,
                    "the picker copied 10 minutes into the talk script and closed the card");
            }

            // 9. The plan window as Bob: Confirm plan, Accept, Mine, Start, Done.
            Show(world, 11, MZIds.Bob);
            var plan = world.State.Plan;
            Click(MZUI.FindButton(world.PanelFor(MZIds.PlanWindow).transform, MZButtons.ConfirmPlan), "Confirm plan");
            Expect(plan.confirmedBy.Contains(MZIds.Bob) && !plan.planConfirmed, "Confirm plan counts Bob, and the plan waits for the others");
            Click(MZUI.FindButton(world.PanelFor(MZIds.PlanWindow).transform, MZButtons.Accept), "Accept");
            Expect(plan.GrayCount == 0, "Accept turned the gray line into a plan line");
            Expect(MZUI.FindButton(world.PanelFor(MZIds.PlanWindow).transform, MZButtons.Mine) == null, "no Mine buttons before the plan is confirmed");
            Show(world, 12, MZIds.Bob);
            plan = world.State.Plan;
            Click(MZUI.FindButton(world.PanelFor(MZIds.PlanWindow).transform, MZButtons.Mine), "Mine");
            var mineItem = plan.items.Find(i => i.owner == MZIds.Bob);
            Expect(mineItem != null, "Mine gives Bob a plan line");
            Click(MZUI.FindButton(world.PanelFor(MZIds.PlanWindow).transform, MZButtons.Start), "Start");
            Expect(mineItem != null && mineItem.status == MZStepStatus.Doing, "Start marks Bob's line in progress");
            Click(MZUI.FindButton(world.PanelFor(MZIds.PlanWindow).transform, MZButtons.Done), "Done");
            Expect(mineItem != null && mineItem.status == MZStepStatus.Done, "Done marks Bob's line done");

            // 10. Say as Bob before step 9: only Carol gets a card about the TA's notes.
            Show(world, 8, MZIds.Bob);
            Click(FindNamed(world.Root, "Say"), "Say");
            bool said = world.State.Log.transcript.Exists(t => t.userId == MZIds.Bob && t.text == MZScenario.BobNeedLine);
            var taCard = world.State.CardsFor(MZIds.Carol).Find(c => c.anchorAppId == MZIds.CarolTa);
            Expect(said && taCard != null && world.State.CardsFor(MZIds.Bob).Count == 0, "Say as Bob puts his line in the transcript, and only Carol gets a card");
            var sayAgain = FindNamed(world.Root, "Say");
            Expect(sayAgain != null && !sayAgain.interactable, "the Say button turns off after the line is said");

            // 11. Folded cards: at step 2 Alice sees her talk length card in full and her other cards as tabs. A tap on a tab opens it.
            Show(world, 2, MZIds.Alice);
            var slidesTab = FirstCard(world.PanelFor(MZIds.AliceSlides));
            var emailView = FirstCard(world.PanelFor(MZIds.AliceEmail));
            Expect(slidesTab != null && slidesTab.Compact && emailView != null && !emailView.Compact, "Alice sees one card in full and the others as tabs");
            if (slidesTab != null) Click(slidesTab.FindButton("tab"), "the slide count tab");
            slidesTab = FirstCard(world.PanelFor(MZIds.AliceSlides));
            emailView = FirstCard(world.PanelFor(MZIds.AliceEmail));
            Expect(slidesTab != null && !slidesTab.Compact && emailView != null && emailView.Compact, "a tap on a tab opens that card and folds the other one");

            // 12. Follow story.
            bool follow = world.followStoryViewer;
            Click(FindNamed(world.Hud.transform, "Follow story"), "Follow story");
            Expect(world.followStoryViewer != follow, "the Follow story switch toggles");
            world.SetFollowStory(follow);

            if (fails > 0) throw new Exception(fails + " interaction checks failed");
            Debug.Log("[MZ] interaction check ok");
        }

        static UnityEngine.UI.Button FindNamed(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var b in root.GetComponentsInChildren<UnityEngine.UI.Button>(true)) if (b.name == name) return b;
            return null;
        }

        /// <summary>
        /// Renders a close-up of one slot. The region can grow to the right (cards hang off the right edge of a
        /// zone, and the options note sits beside a comparison zone) or downward. By default the Left slot grows 380 mm to the right.
        /// </summary>
        static void RenderSlot(MZWorld world, Camera cam, MZSlot slot, string path, float extraRight = -1f, float extraBottom = 0f)
        {
            var canvas = world.CanvasFor(slot);
            if (canvas == null) return;
            if (extraRight < 0f) extraRight = slot == MZSlot.Left ? 380f : 0f;
            Vector2 size = MZWorld.SlotSize(slot) + new Vector2(extraRight, extraBottom);
            Vector3 c = canvas.transform.TransformPoint(new Vector3(extraRight * 0.5f, -extraBottom * 0.5f, 0f));
            var pos = cam.transform.position;
            var rot = cam.transform.rotation;
            float fov = cam.fieldOfView;
            try
            {
                Vector2 m = size * MZWorld.CanvasScale;
                float dist = Vector3.Distance(c, pos);
                float halfH = Mathf.Max(m.y * 0.5f, m.x * 0.5f * 9f / 16f) * 1.06f;
                cam.transform.rotation = Quaternion.LookRotation(c - pos, Vector3.up);
                cam.fieldOfView = 2f * Mathf.Atan(halfH / dist) * Mathf.Rad2Deg;
                RenderCamera(cam, path, 1920, 1080);
            }
            finally
            {
                cam.transform.rotation = rot;
                cam.fieldOfView = fov;
            }
        }

        /// <summary>Renders a camera at twice the size and scales it down, then writes a PNG.</summary>
        public static void RenderCamera(Camera cam, string path, int width, int height)
        {
            Canvas.ForceUpdateCanvases();
            foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) t.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();

            var big = new RenderTexture(width * 2, height * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var small = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            big.Create();
            small.Create();
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = big;
                cam.aspect = (float)width / height;
                cam.Render();
                Graphics.Blit(big, small);
                RenderTexture.active = small;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                cam.ResetAspect();
                RenderTexture.active = prevActive;
                big.Release();
                small.Release();
                Object.DestroyImmediate(big);
                Object.DestroyImmediate(small);
            }
        }
    }
}
