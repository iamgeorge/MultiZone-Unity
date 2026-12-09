using System.IO;
using UnityEditor;
using UnityEngine;

namespace MultiZone.EditorTools
{
    /// <summary>
    /// Makes ASTC 4x4 copies (with mipmaps) of the app screenshots and thumbnails, in Resources/AppShotsASTC and
    /// Resources/AppThumbsASTC, and the app loads those first (MZPanelView.ShotTexture and ThumbSprite).
    ///
    /// Why: Play to Device sends every texture the app shows to the headset. An uncompressed screenshot is 5 to 7 MB
    /// and made opening an app take 2 to 3 seconds. The headset takes ASTC as it is, so a screenshot is about
    /// 1.7 MB and the headset does not convert it. The texture importer in this project produced uncompressed
    /// images even when set to ASTC, so the copies are compressed here with EditorUtility.CompressTexture.
    /// Runs by itself when a copy is missing or older than its PNG, and from MultiZone > Bake Compressed Screenshots.
    /// It also bakes the 360 degree photos of the menu's Space page (see BakeEnvironment).
    /// </summary>
    [InitializeOnLoad]
    static class MZShotBake
    {
        const string Root = "Assets/MultiZone/Resources/";
        static readonly (string from, string to)[] Folders = { ("AppShots", "AppShotsASTC"), ("AppThumbs", "AppThumbsASTC") };

        /// <summary>
        /// Full screenshots are made this wide at most. A floating window of 420 mm at 1.25 m covers about 700 pixels
        /// on Vision Pro, so 1024 keeps text sharp, and the 24 screenshots come to about 18 MB instead of 40 MB, which
        /// the headset receives when the scene starts.
        /// </summary>
        public const int MaxShotWidth = 1024;

        /// <summary>Raise this when the bake changes, so every copy is made again once. Kept in a hidden file beside the copies.</summary>
        const string BakeVersion = "2";
        const string VersionFile = Root + "AppShotsASTC/.bake-version";

        static MZShotBake()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                Bake(false);
            };
        }

        [MenuItem("MultiZone/Bake Compressed Screenshots")]
        static void BakeAll() => Bake(true);

        public static int Bake(bool force)
        {
            // Never during Play: deleting the copies would pull the textures out from under the running app.
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[MZ] Stop Play before baking the compressed screenshots.");
                return 0;
            }
            if (!File.Exists(VersionFile) || File.ReadAllText(VersionFile).Trim() != BakeVersion) force = true;
            int made = 0;
            foreach (var (from, to) in Folders)
            {
                string src = Root + from, dst = Root + to;
                if (!Directory.Exists(src)) continue;
                if (!Directory.Exists(dst)) Directory.CreateDirectory(dst);
                foreach (var png in Directory.GetFiles(src, "*.png"))
                {
                    // Skip the "._" metadata files macOS writes on drives that are not Apple formatted.
                    if (Path.GetFileName(png).StartsWith("._")) continue;
                    if (BakeOne(png, dst, force)) made++;
                }
            }
            // The 360 degree photos of the Space page (MZSpaceEnvironment).
            if (Directory.Exists(EnvironmentSource))
            {
                if (!Directory.Exists(EnvironmentTarget)) Directory.CreateDirectory(EnvironmentTarget);
                foreach (var jpg in Directory.GetFiles(EnvironmentSource, "*.jpg"))
                {
                    if (Path.GetFileName(jpg).StartsWith("._")) continue;
                    if (BakeEnvironment(jpg, EnvironmentTarget, force)) made++;
                }
            }
            if (made > 0)
            {
                AssetDatabase.SaveAssets();
                Debug.Log("[MZ] Baked " + made + " ASTC screenshots, thumbnails, and space photos.");
            }
            if (Directory.Exists(Root + "AppShotsASTC")) File.WriteAllText(VersionFile, BakeVersion);
            return made;
        }

        static bool BakeOne(string png, string dst, bool force)
        {
            string name = Path.GetFileNameWithoutExtension(png);
            string asset = dst + "/" + name + ".asset";
            if (!force && File.Exists(asset) && File.GetLastWriteTimeUtc(asset) >= File.GetLastWriteTimeUtc(png)) return false;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!tex.LoadImage(File.ReadAllBytes(png), false)) { Debug.LogError("[MZ] Could not read " + png); return false; }
            if (dst.EndsWith("AppShotsASTC")) tex = Downscale(tex, MaxShotWidth);
            tex.name = name;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            EditorUtility.CompressTexture(tex, TextureFormat.ASTC_4x4, TextureCompressionQuality.Best);
            tex.Apply(false, false);
            if (File.Exists(asset)) AssetDatabase.DeleteAsset(asset);
            AssetDatabase.CreateAsset(tex, asset);
            return true;
        }

        /// <summary>
        /// The space photos: 4096 x 2048 JPGs in a folder Unity does not import (its name ends in "~"), baked to ASTC
        /// 6x6 with mipmaps, about 5 MB each. They wrap around left and right and not at the top and bottom.
        /// </summary>
        const string EnvironmentSource = "Assets/MultiZone/EnvironmentSource~";
        const string EnvironmentTarget = Root + "EnvironmentsASTC";
        public const int MaxEnvironmentWidth = 4096;

        static bool BakeEnvironment(string jpg, string dst, bool force)
        {
            string name = Path.GetFileNameWithoutExtension(jpg);
            string asset = dst + "/" + name + ".asset";
            if (!force && File.Exists(asset) && File.GetLastWriteTimeUtc(asset) >= File.GetLastWriteTimeUtc(jpg)) return false;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!tex.LoadImage(File.ReadAllBytes(jpg), false)) { Debug.LogError("[MZ] Could not read " + jpg); return false; }
            tex = Downscale(tex, MaxEnvironmentWidth);
            tex.Apply(true, false);
            tex.name = name;
            tex.wrapModeU = TextureWrapMode.Repeat;
            tex.wrapModeV = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            EditorUtility.CompressTexture(tex, TextureFormat.ASTC_6x6, TextureCompressionQuality.Normal);
            tex.Apply(false, false);
            if (File.Exists(asset)) AssetDatabase.DeleteAsset(asset);
            AssetDatabase.CreateAsset(tex, asset);
            Debug.Log("[MZ] Baked the space photo " + name + ": " + tex.width + " x " + tex.height + ", " + tex.format + ", " + tex.mipmapCount + " mip levels.");
            return true;
        }

        /// <summary>A copy of the image at most maxWidth wide, with mipmaps, made on the GPU with bilinear filtering.</summary>
        static Texture2D Downscale(Texture2D src, int maxWidth)
        {
            if (src.width <= maxWidth) return src;
            int w = maxWidth, h = Mathf.RoundToInt(src.height * (maxWidth / (float)src.width));
            src.filterMode = FilterMode.Bilinear;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var dst = new Texture2D(w, h, TextureFormat.RGBA32, true);
            dst.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            dst.Apply(true, false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(src);
            return dst;
        }
    }
}
