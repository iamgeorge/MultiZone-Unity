using System.Collections.Generic;
using System.IO;
using MultiZone.EditorTools;
using MultiZone.View;
using NUnit.Framework;
using TMPro;
using Unity.PolySpatial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.Tests
{
    /// <summary>Checks the scenes that MultiZone > Build Scenes saved.</summary>
    public class MZSceneTests
    {
        /// <summary>
        /// The saved scene has one Volume Camera, and its output configuration is MZUnboundedConfig in Unbounded mode.
        /// An empty reference would make PolySpatial fall back to the project default, which can change without notice.
        /// </summary>
        [Test]
        public void SavedScene_VolumeCameraUsesUnboundedConfig()
        {
            Assert.IsTrue(File.Exists(Path.GetFullPath(MZSceneBuilder.ScenePath)), MZSceneBuilder.ScenePath + " does not exist. Run MultiZone > Build Scenes.");
            var config = AssetDatabase.LoadAssetAtPath<VolumeCameraWindowConfiguration>(MZSceneBuilder.ConfigPath);
            Assert.IsNotNull(config, MZSceneBuilder.ConfigPath + " does not exist");
            Assert.AreEqual(VolumeCamera.PolySpatialVolumeCameraMode.Unbounded, config.Mode, MZSceneBuilder.ConfigPath + " is not Unbounded");

            // The file itself must name the config, because a lost reference is saved as "{fileID: 0}".
            string guid = AssetDatabase.AssetPathToGUID(MZSceneBuilder.ConfigPath);
            string text = File.ReadAllText(Path.GetFullPath(MZSceneBuilder.ScenePath));
            StringAssert.Contains("m_OutputConfiguration: {fileID: 11400000, guid: " + guid, text, "The scene file does not reference " + MZSceneBuilder.ConfigPath);

            var scene = EditorSceneManager.OpenScene(MZSceneBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                int found = 0;
                VolumeCamera vc = null;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var c in root.GetComponentsInChildren<VolumeCamera>(true)) { vc = c; found++; }
                Assert.AreEqual(1, found, "The scene should have exactly one Volume Camera");
                Assert.AreSame(config, vc.WindowConfiguration, "The Volume Camera does not use " + MZSceneBuilder.ConfigPath);
                Assert.AreEqual(VolumeCamera.PolySpatialVolumeCameraMode.Unbounded, vc.WindowMode);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>
        /// There are exactly two scenes, Part 1 and Part 2, and they are the scene list of Build Profiles in that order.
        /// Both run the spatial system (MZSpaceWorld), and Part 2 runs its story. Each has one Volume Camera with
        /// MZUnboundedConfig and an AR Session for hand tracking.
        /// </summary>
        [Test]
        public void SavedScenes_TwoSpatialScenes_AndSceneListAreRight()
        {
            var config = AssetDatabase.LoadAssetAtPath<VolumeCameraWindowConfiguration>(MZSceneBuilder.ConfigPath);
            Assert.IsNotNull(config, MZSceneBuilder.ConfigPath + " does not exist");
            // Leave out the "._" files macOS writes beside each file on drives that are not Apple formatted.
            var found = System.Array.FindAll(Directory.GetFiles(Path.GetFullPath(MZSceneBuilder.ScenesDir), "*.unity"),
                f => !Path.GetFileName(f).StartsWith("._"));
            Assert.AreEqual(2, found.Length, "there should be exactly two scenes:\n" + string.Join("\n", found));

            foreach (var (path, story) in new[] { (MZSceneBuilder.SpaceScenePath, false), (MZSceneBuilder.ScenePath, true) })
            {
                Assert.IsTrue(File.Exists(Path.GetFullPath(path)), path + " does not exist. Run MultiZone > Build Scenes.");
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    int cams = 0, spaces = 0, sessions = 0;
                    VolumeCamera vc = null;
                    MZSpaceWorld space = null;
                    foreach (var root in scene.GetRootGameObjects())
                    {
                        foreach (var c in root.GetComponentsInChildren<VolumeCamera>(true)) { vc = c; cams++; }
                        foreach (var w in root.GetComponentsInChildren<MZSpaceWorld>(true)) { space = w; spaces++; }
                        foreach (var c in root.GetComponentsInChildren<Component>(true)) if (c != null && c.GetType().Name == "ARSession") sessions++;
                    }
                    Assert.AreEqual(1, cams, path + " should have exactly one Volume Camera");
                    Assert.AreSame(config, vc.WindowConfiguration, "The Volume Camera of " + path + " does not use " + MZSceneBuilder.ConfigPath);
                    Assert.AreEqual(VolumeCamera.PolySpatialVolumeCameraMode.Unbounded, vc.WindowMode, path);
                    Assert.AreEqual(1, spaces, path + " should have exactly one MZSpaceWorld");
                    Assert.AreEqual(story, space.story, path + (story ? " should run the story" : " should not run the story"));
                    Assert.AreEqual(1, sessions, path + " needs one AR Session for hand tracking");
                }
                finally
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }

            var list = EditorBuildSettings.scenes;
            Assert.AreEqual(2, list.Length, "Build Profiles should list exactly Part 1 and Part 2");
            Assert.AreEqual(MZSceneBuilder.SpaceScenePath, list[0].path, "Part 1 is not the first scene in Build Profiles");
            Assert.AreEqual(MZSceneBuilder.ScenePath, list[1].path, "Part 2 is not the second scene in Build Profiles");
            Assert.IsTrue(list[0].enabled && list[1].enabled);
        }

        /// <summary>
        /// Builds both scenes in edit mode, opens what they show (the menu's three pages, a new zone, a window, Bob's
        /// shared zone placed in the room, and the agent's bubble), and walks every component with the rules of
        /// MZPlatformChecks.Inspect: no Collider, stencil Mask, RawImage, legacy Text, Shadow or Outline effect, or
        /// Filled or Tiled Image, every root canvas in world space, every TextMeshPro material on
        /// TextMeshPro/Mobile/Distance Field, and every object on the UI layer.
        /// </summary>
        [Test]
        public void BothScenes_EveryObjectTheyMake_PassesThePlatformRules()
        {
            var problems = new SortedDictionary<string, string>();

            WithSpaceWorld(MZSceneBuilder.SpaceScenePath, world =>
            {
                Assert.IsFalse(world.story);
                world.Menu.OpenAt(world.Ahead(0.75f));
                foreach (var page in new[] { MZSpaceMenu.Page.Root, MZSpaceMenu.Page.Templates, MZSpaceMenu.Page.Apps })
                {
                    world.Menu.Show(page);
                    Inspect(world.Root, "Part 1 menu page " + page, problems);
                }
                world.Menu.Close();
                var zone = world.CreateZoneAt(MZTemplate.TLeft1Right2, world.Ahead(1.45f));
                var window = world.OpenAppAt("app_mail", world.Ahead(1.1f));
                Assert.IsNotNull(zone);
                Assert.IsNotNull(window);
                world.FlushNow();
                Inspect(world.Root, "Part 1 with a zone and a floating window", problems);
            });

            WithSpaceWorld(MZSceneBuilder.ScenePath, world =>
            {
                Assert.IsTrue(world.story);
                Assert.IsNotNull(world.ZoneFor(MZSimpleScenario.StoryDesk), "Alice's desk is open at the start");
                Assert.IsNotNull(world.WindowFor("app_mail"), "her Mail is in her desk");
                // Bob shares Code review; it waits until it is placed, and then shows his windows labeled as his.
                var s = world.State;
                var z = s.CreateZone(MZIds.Bob, "Code review");
                s.TryMove(MZIds.Bob, MZIds.BobCode, z.id, 0);
                s.SetZoneMembers(MZIds.Bob, z.id, new[] { MZIds.Bob, MZIds.Alice });
                world.FlushNow();
                Assert.IsTrue(world.IsPending(z.id), "a shared zone waits until Alice places it");
                Assert.IsNull(world.WindowFor(MZIds.BobCode), "its windows do not show before it is placed");
                world.PlaceArrival(z.id, world.Ahead(1.45f) + UnityEngine.Vector3.right);
                world.FlushNow();
                var code = world.WindowFor(MZIds.BobCode);
                Assert.IsNotNull(code, "Bob's window shows once his zone is placed");
                Assert.AreEqual("From Bob", code.Audience);
                Assert.IsFalse(code.Owned);
                world.Agent.Say("Bob shared Code review with you. Put it on your right?", ("Put it there", null), ("I'll place it", null));
                Inspect(world.Root, "Part 2 with Bob's zone placed and the agent speaking", problems);
            });

            var lines = new List<string>();
            foreach (var kv in problems) lines.Add(kv.Key + " (first seen at " + kv.Value + ")");
            Assert.IsEmpty(lines, "Objects that PolySpatial cannot show as they are:\n" + string.Join("\n", lines));
        }

        /// <summary>
        /// The space sphere: the photo's middle is straight ahead at the sphere's radius, the top is straight up, and
        /// the lower half lies flat on the floor (eye height below the center) out to the sphere.
        /// </summary>
        [Test]
        public void SpaceSphere_PhotoAheadAndFloorFlat()
        {
            const float eyeHeight = 1.3f;
            var mesh = MZSpaceEnvironment.BuildMesh(eyeHeight);
            try
            {
                var v = mesh.vertices;
                var uv = mesh.uv;
                int ahead = -1, top = -1;
                float lowest = 0f;
                for (int i = 0; i < v.Length; i++)
                {
                    if (Mathf.Abs(uv[i].x - 0.5f) < 1e-4f && Mathf.Abs(uv[i].y - 0.5f) < 1e-4f) ahead = i;
                    if (uv[i].y > 0.9999f && top < 0) top = i;
                    lowest = Mathf.Min(lowest, v[i].y);
                    Assert.GreaterOrEqual(v[i].y, -eyeHeight - 1e-3f, "a vertex is below the floor");
                    Assert.LessOrEqual(v[i].magnitude, MZSpaceEnvironment.Radius + 1e-3f, "a vertex is outside the sphere");
                }
                Assert.GreaterOrEqual(ahead, 0, "no vertex at the photo's middle");
                Assert.Less(Vector3.Distance(v[ahead], new Vector3(0f, 0f, MZSpaceEnvironment.Radius)), 0.01f, "the photo's middle is not straight ahead");
                Assert.Less(Vector3.Distance(v[top], new Vector3(0f, MZSpaceEnvironment.Radius, 0f)), 0.01f, "the photo's top is not straight up");
                Assert.AreEqual(-eyeHeight, lowest, 1e-3f, "the floor is not eye height below the center");
                // A quarter turn to the right (u = 0.75) is +x, so the photo is not mirrored.
                for (int i = 0; i < v.Length; i++)
                    if (Mathf.Abs(uv[i].x - 0.75f) < 1e-4f && Mathf.Abs(uv[i].y - 0.5f) < 1e-4f)
                        Assert.Greater(v[i].x, MZSpaceEnvironment.Radius * 0.99f, "u = 0.75 should be on the right");
                // The triangles face inward: seen from the center, each one winds clockwise (Unity's front faces).
                var tris = mesh.triangles;
                int inward = 0, outward = 0;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = v[tris[i]], b = v[tris[i + 1]], c = v[tris[i + 2]];
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    if (n.sqrMagnitude < 1e-10f) continue;
                    if (Vector3.Dot(n, (a + b + c) / 3f) < 0f) inward++; else outward++;
                }
                Assert.AreEqual(0, outward, "some triangles face outward");
                Assert.Greater(inward, 0);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>Opens a scene next to the test scene, builds its spatial world in edit mode, runs a check, and closes it again.</summary>
        static void WithSpaceWorld(string path, System.Action<MZSpaceWorld> check)
        {
            Assert.IsTrue(File.Exists(Path.GetFullPath(path)), path + " does not exist. Run MultiZone > Build Scenes.");
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                MZSpaceWorld world = null;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var w in root.GetComponentsInChildren<MZSpaceWorld>(true)) world = w;
                Assert.IsNotNull(world, path + " has no MZSpaceWorld");
                world.Build();
                check(world);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>The rules of MZPlatformChecks.Inspect: what PolySpatial shows on visionOS as it is.</summary>
        static void Inspect(Transform root, string where, SortedDictionary<string, string> problems)
        {
            Assert.IsNotNull(root, where + ": the world has no runtime root");
            foreach (var c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                string n = c.GetType().Name;
                string issue = null;
                switch (c)
                {
                    case Collider _: issue = "a Collider on " + c.name; break;
                    case Mask _: issue = "a stencil Mask on " + c.name; break;
                    case RawImage _: issue = "a RawImage on " + c.name; break;
                    case Text _: issue = "a legacy Text on " + c.name; break;
                    case Shadow _: issue = "a " + n + " effect on " + c.name; break;
                    case Canvas canvas when canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace:
                        issue = "a " + canvas.renderMode + " canvas " + c.name; break;
                    case Image img when img.type != Image.Type.Simple && img.type != Image.Type.Sliced:
                        issue = "a " + img.type + " Image on " + c.name; break;
                    case TMP_Text text when text.fontSharedMaterial != null && text.fontSharedMaterial.shader.name != "TextMeshPro/Mobile/Distance Field":
                        issue = "the TextMeshPro shader " + text.fontSharedMaterial.shader.name + " on " + c.name; break;
                }
                if (c.gameObject.layer != MZUI.UILayer && !(c is Transform && c.transform == root))
                    issue = issue ?? "an object on layer " + c.gameObject.layer + " instead of " + MZUI.UILayer + ": " + c.name;
                if (issue != null && !problems.ContainsKey(issue)) problems[issue] = where;
            }
        }
    }
}
