using UnityEditor;

namespace MultiZone.EditorTools
{
    /// <summary>
    /// Imports every image in Resources/AppShots (full screenshots for windows) and Resources/AppThumbs (small copies
    /// for the Open app page) as a single sprite, because the windows and the menu load them with
    /// Resources.Load&lt;Sprite&gt; and a plain texture would show up blank.
    ///
    /// For visionOS (the active platform, also used by Play to Device) they are ASTC 4x4. The headset takes ASTC as
    /// it is, so a screenshot is about 1.7 MB with its mipmaps instead of 5 MB, and the headset does not have to
    /// convert it on its CPU. Uncompressed images made opening an app take 2 to 3 seconds on the headset.
    /// </summary>
    sealed class MZShotImport : AssetPostprocessor
    {
        // Raise this when the settings below change, so Unity imports the images again.
        public override uint GetVersion() => 3;

        void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.Contains("/Resources/AppShots/") && !path.Contains("/Resources/AppThumbs/")) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            var vision = importer.GetPlatformTextureSettings("VisionOS");
            vision.overridden = true;
            vision.maxTextureSize = 2048;
            vision.format = TextureImporterFormat.ASTC_4x4;
            vision.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SetPlatformTextureSettings(vision);
        }

        // One line in the Editor log shows the format the screenshots really get, read after the import finishes.
        void OnPostprocessTexture(UnityEngine.Texture2D texture)
        {
            if (!assetPath.EndsWith("/AppShots/space_mail.png") && !assetPath.EndsWith("/AppThumbs/space_mail.png")) return;
            string path = assetPath;
            EditorApplication.delayCall += () =>
            {
                var t = AssetDatabase.LoadAssetAtPath<UnityEngine.Texture2D>(path);
                if (t != null) UnityEngine.Debug.Log("[MZ] " + path + " is " + t.format + " " + t.width + "x" + t.height + " mips " + t.mipmapCount);
            };
        }
    }
}
