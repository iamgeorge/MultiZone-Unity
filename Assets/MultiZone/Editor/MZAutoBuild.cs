using System.IO;
using UnityEditor;

namespace MultiZone.EditorTools
{
    /// <summary>
    /// When the Editor loads the scripts and a scene that the builder makes is missing (for example right after the
    /// simple scene was split into Part 1 and Part 2), it runs MultiZone > Build Scenes once, so nobody has to
    /// close the Editor or press the menu item. It does nothing in batch mode or while Play is on.
    /// </summary>
    [InitializeOnLoad]
    static class MZAutoBuild
    {
        static MZAutoBuild()
        {
            if (UnityEngine.Application.isBatchMode) return;
            EditorApplication.update += Check;
        }

        // Waits until the Editor has finished compiling and importing, then checks once.
        static void Check()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= Check;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            // Build when a scene is missing, when Part 1 is not yet the spatial system, or when Part 1 has no
            // AR Session (hands need it). Otherwise only switch on hand tracking for Play to Device if it is off.
            string part1 = Path.GetFullPath(MZSceneBuilder.SpaceScenePath);
            string text = File.Exists(part1) ? File.ReadAllText(part1) : "";
            string spaceGuid = AssetDatabase.AssetPathToGUID("Assets/MultiZone/Runtime/Space/MZSpaceWorld.cs");
            string part2 = File.Exists(Path.GetFullPath(MZSceneBuilder.ScenePath)) ? File.ReadAllText(Path.GetFullPath(MZSceneBuilder.ScenePath)) : "";
            bool missing = part2.Length == 0 || text.Length == 0
                || (!string.IsNullOrEmpty(spaceGuid) && !text.Contains(spaceGuid))
                || !text.Contains("m_Name: AR Session")
                // Part 2 is the story on the spatial system, and the old extra scenes are gone.
                || !part2.Contains("story: 1")
                || File.Exists(Path.GetFullPath(MZSceneBuilder.ClassicScenePath))
                || File.Exists(Path.GetFullPath(MZSceneBuilder.FullScenePath));
            if (missing) MZSceneBuilder.BuildAll();
            else if (!MZSceneBuilder.HandTrackingReady()) MZSceneBuilder.EnableHandTracking();
        }
    }
}
