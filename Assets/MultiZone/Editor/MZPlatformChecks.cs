using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MultiZone.View;
using TMPro;
using Unity.PolySpatial;
using Unity.XR.CoreUtils.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.VisionOS;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MultiZone.EditorTools
{
    /// <summary>
    /// Checks that the project is ready for Play to Device and for RealityKit mode on Apple Vision Pro.
    ///
    /// RunValidation does three things. First it checks each setting that Play to Device and RealityKit mode need,
    /// such as the build target, the App Mode, the XR loaders, the PolySpatial settings, and the Input System
    /// settings. Second it opens the demo scene and builds every story step in edit mode, so that the PolySpatial
    /// scene checks also see the windows, cards, and buttons that the demo makes while it runs. Third it runs every
    /// project validation rule that the XR, visionOS, and PolySpatial packages register for the visionOS build
    /// target, which are the rules that Project Settings > XR Plug-in Management > Project Validation shows.
    ///
    /// Each result is one log line that starts with "[MZ] p2d". A line with "FAIL" is a requirement or an error
    /// rule that fails, and a line with "WARN" is a warning rule that fails. A few warning rules fail on purpose,
    /// because they are about features MultiZone does not use (NotForMultiZone); they are logged as notes with the
    /// reason. In batch mode the run exits with code 1 when anything fails. The method changes nothing in the
    /// project and does not save the scene.
    /// </summary>
    public static class MZPlatformChecks
    {
        /// <summary>The PolySpatial version of the packages. The Play to Device Host app must have exactly this version.</summary>
        public const string PolySpatialVersion = "3.4.1";

        // The ports that the Play to Device Host app uses. They are PolySpatial's defaults, and the host app cannot change them.
        const int ServerPort = 9876;
        const int DiscoveryPort = 9877;
        const int UtpUdpPort = 8777;
        const int UtpTcpPort = 8778;

        // The Editor preference behind Preferences > General > Script Changes While Playing.
        const string ScriptChangesKey = "ScriptCompilationDuringPlay";
        const int RecompileAfterFinishedPlaying = 1;

        /// <summary>
        /// Warning rules that fail in this project on purpose, by category, with the reason they do not matter for
        /// MultiZone. They are logged as notes. Any other failing warning rule is logged as WARN.
        /// </summary>
        static readonly Dictionary<string, string> NotForMultiZone = new Dictionary<string, string>
        {
            ["VisionOS - ARSession"] = "MultiZone uses no ARKit data (no planes, meshes, images, or hand joints), so it needs no ARSession."
                + " A pinch on a window comes from visionOS input, not from ARKit.",
            ["VisionOS - World Sensing Usage Description"] = "MultiZone uses no world sensing.",
            ["VisionOS - Hand Tracking Usage Description"] = "MultiZone uses no hand tracking. Pinches arrive as system input events.",
            ["PolySpatial XR - Play To Device"] = "PolySpatial XR only sends AR data from the headset to the Editor, and MultiZone uses none.",
        };

        const string ValidationAssembly = "Unity.PolySpatial.Validation.Editor";
        const string ProjectValidatorType = "UnityEditor.PolySpatial.Validation.PolySpatialProjectValidator";
        const string SceneValidatorType = "UnityEditor.PolySpatial.Validation.PolySpatialSceneValidator";

        /// <summary>The menu item. It opens the demo scene, so it first offers to save the open scenes, and it does not run in Play mode.</summary>
        [MenuItem("MultiZone/Check Play to Device Setup")]
        public static void RunValidationMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[MZ] p2d: stop Play mode first, then run MultiZone > Check Play to Device Setup again.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            RunValidation();
        }

        [MenuItem("MultiZone/Recompile Scripts Only After Play Ends")]
        public static void ApplyEditorPreferenceMenu() => ApplyEditorPreference();

        /// <summary>
        /// Sets Preferences > General > Script Changes While Playing to "Recompile After Finished Playing". PolySpatial
        /// stops when Unity reloads scripts during Play mode, so with this setting a script change takes effect the
        /// next time you press Play. The setting belongs to the Unity Editor on this Mac, not to the project.
        /// </summary>
        public static void ApplyEditorPreference()
        {
            int before = EditorPrefs.GetInt(ScriptChangesKey, 0);
            EditorPrefs.SetInt(ScriptChangesKey, RecompileAfterFinishedPlaying);
            Debug.Log("[MZ] p2d editor preference: Script Changes While Playing was " + ScriptChangesName(before)
                      + " and is now " + ScriptChangesName(RecompileAfterFinishedPlaying));
        }

        /// <summary>Runs every check and logs the results. In batch mode it exits with code 1 when anything fails.</summary>
        public static void RunValidation()
        {
            var r = new Results();
            MZWorld world = null;
            try
            {
                CheckBuildSettings(r);
                CheckPackages(r);
                CheckPolySpatialSettings(r);
                CheckXRLoaders(r);
                CheckInput(r);
                CheckEditor(r);
                CheckPlayToDeviceWindow(r);

                EnsurePolySpatialValidators(r);
                world = OpenScene(r);
                // The rules that exist now are the project rules and the rules for the saved scene.
                var rules = VisionOSRules();
                RefreshSceneValidator();
                int projectRules = EvaluateRules(r, rules, 0, "project and saved scene");
                r.Note("ran " + projectRules + " validation rules for the project and the saved scene (the others do not apply to this setup)");
                if (world != null) CheckRuntimeObjects(r, world);
            }
            catch (Exception e)
            {
                r.Fail("the check stopped early: " + e);
            }
            finally
            {
                if (world != null) world.Teardown();
            }

            r.Print();
            if (Application.isBatchMode && r.Failures > 0) EditorApplication.Exit(1);
        }

        // ------------------------------------------------------------------ requirements

        static void CheckBuildSettings(Results r)
        {
            var target = EditorUserBuildSettings.activeBuildTarget;
            r.Check(target == BuildTarget.VisionOS, "active build target is " + target
                + ". The Play To Device window and the PolySpatial runtime in the Editor work only with VisionOS.");
            r.Note("selected build target group is " + EditorUserBuildSettings.selectedBuildTargetGroup);

            var vs = VisionOSSettings.currentSettings;
            r.Check(vs != null && vs.appMode == VisionOSSettings.AppMode.RealityKit,
                "App Mode is " + (vs != null ? vs.appMode.ToString() : "missing")
                + ". Play to Device needs RealityKit with PolySpatial.");

            int sdk = ReadProjectSetting("VisionOSSdkVersion");
            r.Note("visionOS Target SDK is " + (sdk == 0 ? "Device" : sdk == 1 ? "Simulator" : sdk.ToString())
                + ". Play to Device does not use it. A device build needs Device.");
            r.Check(PlayerSettings.runInBackground, "Run In Background is " + PlayerSettings.runInBackground
                + ". The Editor must keep running while you wear the headset.");

            var scenes = EditorBuildSettings.scenes;
            r.Check(scenes.Length > 0 && scenes[0].enabled && scenes[0].path == MZSceneBuilder.SpaceScenePath,
                "first enabled scene in the scene list is " + (scenes.Length > 0 ? scenes[0].path : "none"));
        }

        static void CheckPackages(Results r)
        {
            foreach (var name in new[] { "com.unity.polyspatial", "com.unity.polyspatial.visionos", "com.unity.polyspatial.xr", "com.unity.xr.visionos" })
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + name);
                string version = info != null ? info.version : "missing";
                r.Check(version == PolySpatialVersion, name + " is " + version
                    + ". The Play to Device Host app on the headset must be version " + PolySpatialVersion + ".");
            }
            r.Check(InternalEditorUtility.HasPro(), "the Unity license includes Pro features: " + InternalEditorUtility.HasPro()
                + ". PolySpatial needs Unity Pro, Enterprise, or Industry.");
        }

        static void CheckPolySpatialSettings(Results r)
        {
            var settings = PolySpatialSettings.Instance;
            if (settings == null) { r.Fail("there are no PolySpatial settings"); return; }
            r.Note("PolySpatial settings asset: " + AssetDatabase.GetAssetPath(settings));
            var so = new SerializedObject(settings);

            bool disabled = Bool(so, "m_DisablePolySpatial");
            r.Check(!disabled, "PolySpatial is " + (disabled ? "disabled" : "enabled") + " in the PolySpatial settings");
            int runtimeMode = Int(so, "m_RuntimeMode");
            r.Check(runtimeMode == 0, "PolySpatial runtime mode is " + runtimeMode + " (0 is Auto, which turns PolySpatial on for visionOS)");
            r.Check(Str(so, "m_PackageVersion") == PolySpatialVersion, "PolySpatial settings were saved by version " + Str(so, "m_PackageVersion"));

            r.Check(Int(so, "m_ServerPort") == ServerPort, "server port is " + Int(so, "m_ServerPort") + " (the host app listens on " + ServerPort + ")");
            r.Check(Int(so, "m_ConnectionDiscoveryPort") == DiscoveryPort, "discovery port is " + Int(so, "m_ConnectionDiscoveryPort")
                + " (the host app sends its address to " + DiscoveryPort + ")");
            r.Check(Int(so, "m_UtpUdpServerPort") == UtpUdpPort && Int(so, "m_UtpTcpServerPort") == UtpTcpPort,
                "Unity Transport ports are " + Int(so, "m_UtpUdpServerPort") + " and " + Int(so, "m_UtpTcpServerPort"));

            r.Check(Bool(so, "m_ForceRunInBackground"), "PolySpatial Force Run In Background is " + Bool(so, "m_ForceRunInBackground"));
            r.Check(Bool(so, "m_EnablePolySpatialRaycaster"), "PolySpatial raycaster for canvases is " + Bool(so, "m_EnablePolySpatialRaycaster")
                + ". A pinch on a uGUI button needs it.");
            int validation = Int(so, "m_ValidationOption");
            r.Check(validation != 2, "PolySpatial project validation option is " + validation + " (2 would turn the PolySpatial rules off)");

            int ignored = Int(so, "m_DisableTrackingMask.m_Bits");
            r.Check((ignored & (1 << MZUI.UILayer)) == 0, "Ignored Objects Layer Mask is " + ignored
                + ". It must not hold layer " + MZUI.UILayer + ", where all MultiZone UI is.");
            int colliderMask = Int(so, "m_ColliderSyncLayerMask.m_Bits");
            r.Note("Collider Objects Layer Mask is " + colliderMask + ". It applies only to Collider components."
                + " A uGUI graphic gets its pinch target from the UI graphic tracker on any layer.");
            r.Note("Runtime Validation is " + Bool(so, "m_EnableRuntimeValidation"));

            var defaultConfig = so.FindProperty("m_DefaultVolumeCameraWindowConfiguration")?.objectReferenceValue as VolumeCameraWindowConfiguration;
            r.Check(defaultConfig != null && defaultConfig.Mode == VolumeCamera.PolySpatialVolumeCameraMode.Unbounded,
                "default volume camera configuration is " + (defaultConfig != null ? defaultConfig.name + ", " + defaultConfig.Mode : "missing")
                + ". The app opens with this configuration, so it must match the scene's Unbounded configuration.");

            int psLayer = LayerMask.NameToLayer("PolySpatial");
            r.Check(psLayer >= 0, "the PolySpatial layer is " + (psLayer >= 0 ? "layer " + psLayer : "missing"));
        }

        static void CheckXRLoaders(Results r)
        {
            var vision = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.VisionOS);
            var loaders = vision != null && vision.Manager != null ? vision.Manager.activeLoaders : null;
            string names = loaders != null && loaders.Count > 0 ? string.Join(", ", loaders.Where(l => l != null).Select(l => l.GetType().Name)) : "none";
            r.Check(loaders != null && loaders.Any(l => l != null && l.GetType().Name == "VisionOSLoader"),
                "XR Plug-in Management, visionOS tab: plug-in providers are " + names + ". Apple visionOS must be on.");
            r.Check(vision != null && vision.InitManagerOnStart, "XR Plug-in Management, visionOS tab: Initialize XR on Startup is "
                + (vision != null && vision.InitManagerOnStart));

            // In Play mode the Editor uses the loaders of the Standalone tab, also when the build target is visionOS.
            var standalone = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            var standaloneLoaders = standalone != null && standalone.Manager != null ? standalone.Manager.activeLoaders : null;
            string sNames = standaloneLoaders != null && standaloneLoaders.Count > 0
                ? string.Join(", ", standaloneLoaders.Where(l => l != null).Select(l => l.GetType().Name)) : "none";
            r.Check(standaloneLoaders == null || !standaloneLoaders.Any(l => l != null && l.GetType().Name == "SimulationLoader"),
                "XR Plug-in Management, Standalone tab (used by the Editor in Play mode): plug-in providers are " + sNames
                + ". XR Simulation must be off while you use Play to Device.");
            // PolySpatial adds two Play To Device rules that apply only while Connect on Play is Enabled. Say now how they will come out.
            bool psxr = XRPackageMetadataStore.IsLoaderAssigned("Unity.PolySpatial.XR.Internals.PolySpatialXRLoader", BuildTargetGroup.Standalone);
            bool sim = XRPackageMetadataStore.IsLoaderAssigned("UnityEngine.XR.Simulation.SimulationLoader", BuildTargetGroup.Standalone);
            r.Note("with Connect on Play Enabled, the rule \"Disable XR Simulation on Standalone\" will " + (sim ? "fail" : "pass")
                + " and the rule \"Enable PolySpatial XR on Standalone\" will " + (psxr ? "pass" : "show a warning")
                + ". PolySpatial XR only sends AR data (hands, planes, meshes, images) from the headset to the Editor."
                + " MultiZone uses none of it, so it stays off and that warning can be ignored.");
        }

        static void CheckInput(Results r)
        {
            int handler = ReadProjectSetting("activeInputHandler");
            r.Check(handler == 1 || handler == 2, "Active Input Handling is " + (handler == 1 ? "Input System" : handler == 2 ? "Both" : handler.ToString()));

            var s = InputSystem.settings;
            r.Note("Input System settings asset: " + (s != null ? AssetDatabase.GetAssetPath(s) : "none"));
            if (s == null) { r.Fail("there are no Input System settings"); return; }
            r.Check(s.backgroundBehavior == InputSettings.BackgroundBehavior.IgnoreFocus,
                "Input System Background Behavior is " + s.backgroundBehavior + ". The PolySpatial FAQ asks for IgnoreFocus.");
            r.Check(s.editorInputBehaviorInPlayMode == InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView,
                "Input System Play Mode Input Behavior is " + s.editorInputBehaviorInPlayMode
                + ". The PolySpatial FAQ asks for AllDeviceInputAlwaysGoesToGameView, so a pinch arrives when the Game view has no focus.");
            r.Check(s.updateMode == InputSettings.UpdateMode.ProcessEventsInDynamicUpdate, "Input System Update Mode is " + s.updateMode);
        }

        static void CheckEditor(Results r)
        {
            int value = EditorPrefs.GetInt(ScriptChangesKey, 0);
            r.Warn(value == 0, "Preferences > General > Script Changes While Playing is " + ScriptChangesName(value)
                + (value == 0
                    ? ". PolySpatial stops when scripts reload during Play. Run MultiZone > Recompile Scripts Only After Play Ends."
                    : ". A script change takes effect the next time you press Play."));
        }

        static void CheckPlayToDeviceWindow(Results r)
        {
            // Window > Play To Device keeps these in UserSettings/PolySpatialUserSettings.asset, which is per user and not in git.
            var user = PolySpatialUserSettings.Instance;
            var so = new SerializedObject(user);
            r.Note("Play To Device window: Connect on Play is " + (user.ConnectToPlayToDevice ? "Enabled" : "Disabled")
                + ", connection timeout " + Float(so, "m_ConnectionTimeout") + " s, Limit Frames Per Second "
                + (Bool(so, "m_PlayToDeviceLimitFPSEnable") ? Int(so, "m_PlayToDeviceLimitFPS").ToString() : "off"));
            var infos = so.FindProperty("m_ConnectionCandidates.m_ConnectionsInfo");
            int count = infos != null ? infos.arraySize : 0;
            if (count == 0) r.Note("Play To Device window: no saved connections yet");
            for (int i = 0; i < count; i++)
            {
                var c = infos.GetArrayElementAtIndex(i);
                r.Note("Play To Device window: connection " + c.FindPropertyRelative("Name")?.stringValue + " at "
                    + c.FindPropertyRelative("IP")?.stringValue + ":" + c.FindPropertyRelative("ServerPort")?.intValue
                    + ", host version " + c.FindPropertyRelative("HostPolySpatialVersion")?.stringValue
                    + ", Connect " + c.FindPropertyRelative("IsSelected")?.boolValue);
            }
        }

        // ------------------------------------------------------------------ scene

        static MZWorld OpenScene(Results r)
        {
            if (!File.Exists(Path.GetFullPath(MZSceneBuilder.ScenePath)))
            {
                r.Fail(MZSceneBuilder.ScenePath + " is missing. Run MultiZone > Build Scenes.");
                return null;
            }
            EditorSceneManager.OpenScene(MZSceneBuilder.ScenePath, OpenSceneMode.Single);

            var systems = Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            r.Check(systems.Length == 1, "the scene has " + systems.Length + " EventSystem objects");
            var module = systems.Length > 0 ? systems[0].GetComponent<BaseInputModule>() : null;
            r.Check(module is InputSystemUIInputModule, "the EventSystem input module is " + (module != null ? module.GetType().Name : "missing")
                + ". PolySpatialUIRaycaster needs InputSystemUIInputModule.");

            var cams = Object.FindObjectsByType<VolumeCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            r.Check(cams.Length == 1, "the scene has " + cams.Length + " Volume Camera objects");
            if (cams.Length > 0)
            {
                var cfg = cams[0].WindowConfiguration;
                r.Check(cfg != null && cfg.Mode == VolumeCamera.PolySpatialVolumeCameraMode.Unbounded,
                    "the Volume Camera configuration is " + (cfg != null ? AssetDatabase.GetAssetPath(cfg) + ", " + cfg.Mode : "missing"));
                var t = cams[0].transform;
                r.Note("the Volume Camera is at " + t.position + " with scale " + t.lossyScale
                    + ". In Unbounded mode the scene origin is the floor where the user starts.");
            }

            // Part 2 runs the spatial system with its story (MZSpaceWorld); the MZWorld object checks below do not apply to it.
            var space = Object.FindAnyObjectByType<MZSpaceWorld>();
            r.Check(space != null && space.story, "the scene has an MZSpaceWorld with the story on");
            return null;
        }

        /// <summary>
        /// Builds every story step in edit mode, as the story's own viewer, and at the last step as each viewer. After
        /// each build it lets the PolySpatial scene checks see the new objects and runs their new rules. It also counts
        /// the components the demo makes and checks the ones that matter on visionOS.
        /// </summary>
        static void CheckRuntimeObjects(Results r, MZWorld world)
        {
            world.BuildNow();
            // MZWorld marks its runtime root DontSave, and the PolySpatial scene checks skip such objects. The scene is never saved here.
            world.Root.gameObject.hideFlags = HideFlags.None;

            var types = new SortedDictionary<string, int>();
            var problems = new SortedDictionary<string, string>();
            int builds = 0, ran = 0;
            for (int step = 0; step < world.Story.Count; step++)
            {
                world.Story.GoTo(step);
                world.FlushNow();
                var viewers = new List<string>();
                string own = world.Story.CurrentStep != null ? world.Story.CurrentStep.viewAs : null;
                viewers.Add(string.IsNullOrEmpty(own) ? world.Viewer : own);
                if (step == world.Story.Count - 1)
                    foreach (var u in world.State.Users) if (!viewers.Contains(u.id)) viewers.Add(u.id);
                foreach (var v in viewers)
                {
                    world.SetViewer(v);
                    world.FlushNow();
                    world.Root.gameObject.hideFlags = HideFlags.None;
                    builds++;
                    string where = "step " + (step + 1) + " as " + v;
                    Inspect(world.Root, where, types, problems);
                    var rules = VisionOSRules();
                    int before = rules.Count;
                    RefreshSceneValidator();
                    ran += EvaluateRules(r, VisionOSRules(), before, where);
                }
            }

            r.Note("built " + world.Story.Count + " story steps in " + builds + " views and ran " + ran
                + " PolySpatial scene rules on the objects they made. Components the demo makes: "
                + string.Join(", ", types.Select(kv => kv.Key + " " + kv.Value)));
            if (problems.Count == 0) r.Ok("the demo makes no Collider, Mask, RawImage, legacy Text, Shadow, Outline, or screen space canvas,"
                + " every Image is Simple or Sliced, every TextMeshPro material uses TextMeshPro/Mobile/Distance Field,"
                + " and every object is on layer " + MZUI.UILayer);
            foreach (var kv in problems) r.Fail(kv.Key + " (first seen at " + kv.Value + ")");
        }

        static void Inspect(Transform root, string where, SortedDictionary<string, int> types, SortedDictionary<string, string> problems)
        {
            foreach (var c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                string n = c.GetType().Name;
                types[n] = types.TryGetValue(n, out int k) ? k + 1 : 1;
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

        // ------------------------------------------------------------------ project validation rules

        static List<BuildValidationRule> VisionOSRules()
        {
            var prop = typeof(BuildValidator).GetProperty("PlatformRules", BindingFlags.NonPublic | BindingFlags.Static);
            if (!(prop?.GetValue(null) is Dictionary<BuildTargetGroup, List<BuildValidationRule>> all))
                throw new Exception("BuildValidator.PlatformRules was not found. The XR Core Utilities package may have changed.");
            return all.TryGetValue(BuildTargetGroup.VisionOS, out var list) ? list : new List<BuildValidationRule>();
        }

        /// <summary>
        /// PolySpatial registers its project rules and its scene rules one Editor update after it loads. A batch run
        /// of one method may start before that update, so this registers them now when they are missing.
        /// </summary>
        static void EnsurePolySpatialValidators(Results r)
        {
            if (!VisionOSRules().Any(x => x.Category == "PolySpatial - LayerCollision"))
            {
                InvokeStatic(ProjectValidatorType, "Initialize");
                r.Note("registered the PolySpatial project rules now, because their delayed start had not run yet");
            }
            var sceneType = FindType(SceneValidatorType);
            var creators = sceneType.GetField("s_TypeRuleCreatorList", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as ICollection;
            if (creators == null || creators.Count == 0)
            {
                InvokeStatic(SceneValidatorType, "Initialize");
                r.Note("registered the PolySpatial scene rules now, because their delayed start had not run yet");
            }
        }

        static void RefreshSceneValidator() => InvokeStatic(SceneValidatorType, "Refresh");

        /// <summary>Runs the rules from the given index on and logs each failure once. Returns how many rules applied.</summary>
        static int EvaluateRules(Results r, List<BuildValidationRule> rules, int from, string where)
        {
            int checkedCount = 0;
            for (int i = from; i < rules.Count; i++)
            {
                var rule = rules[i];
                bool enabled;
                try { enabled = rule.IsRuleEnabled == null || rule.IsRuleEnabled(); }
                catch (Exception e) { r.Note("rule \"" + rule.Category + "\" could not say whether it applies: " + e.GetType().Name + " " + e.Message); continue; }
                if (!enabled) continue;
                checkedCount++;
                bool passed;
                try { passed = rule.CheckPredicate != null && rule.CheckPredicate(); }
                catch (Exception e) { r.Note("rule \"" + rule.Category + "\" could not run its check: " + e.GetType().Name + " " + e.Message); continue; }
                if (passed) continue;
                string text = "rule \"" + rule.Category + "\": " + Plain(rule.Message)
                    + (string.IsNullOrEmpty(rule.FixItMessage) ? "" : " Fix: " + Plain(rule.FixItMessage));
                // A scene rule exists once per object, so the same failure can come from many objects. Report it once.
                if (rule.Error) r.Fail(text + " (first seen in " + where + ")", text);
                else if (rule.Category != null && NotForMultiZone.TryGetValue(rule.Category, out string why))
                    r.Note("warning that does not apply to MultiZone, " + text + " Why: " + why, text);
                else r.Warn(true, text + " (first seen in " + where + ")", text);
            }
            return checkedCount;
        }

        // ------------------------------------------------------------------ helpers

        static string ScriptChangesName(int v) =>
            v == 0 ? "Recompile And Continue Playing" : v == 1 ? "Recompile After Finished Playing" : v == 2 ? "Stop Playing And Recompile" : v.ToString();

        static string Plain(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<b>", "").Replace("</b>", "").Replace("\n", " ");

        static bool Bool(SerializedObject so, string path) => so.FindProperty(path)?.boolValue ?? false;
        static int Int(SerializedObject so, string path) => so.FindProperty(path)?.intValue ?? -1;
        static float Float(SerializedObject so, string path) => so.FindProperty(path)?.floatValue ?? -1f;
        static string Str(SerializedObject so, string path) => so.FindProperty(path)?.stringValue ?? "";

        /// <summary>Reads an integer from ProjectSettings/ProjectSettings.asset, or -1 when the key is missing.</summary>
        static int ReadProjectSetting(string key)
        {
            foreach (var line in File.ReadAllLines(Path.GetFullPath("ProjectSettings/ProjectSettings.asset")))
            {
                var t = line.Trim();
                if (t.StartsWith(key + ":", StringComparison.Ordinal) && int.TryParse(t.Substring(key.Length + 1).Trim(), out int v)) return v;
            }
            return -1;
        }

        static Type FindType(string fullName)
        {
            var type = Type.GetType(fullName + ", " + ValidationAssembly);
            if (type == null) throw new Exception(fullName + " was not found. The PolySpatial package may have changed.");
            return type;
        }

        static void InvokeStatic(string typeName, string method)
        {
            var m = FindType(typeName).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            if (m == null) throw new Exception(typeName + "." + method + " was not found. The PolySpatial package may have changed.");
            m.Invoke(null, null);
        }

        sealed class Results
        {
            readonly List<string> lines = new List<string>();
            readonly HashSet<string> seen = new HashSet<string>();
            public int Failures { get; private set; }
            public int Warnings { get; private set; }

            public void Check(bool ok, string text) { if (ok) Ok(text); else Fail(text); }
            public void Ok(string text) => Add("ok: " + text, null);
            public void Note(string text, string key = null) => Add("note: " + text, key);
            /// <summary>Logs a failure. Lines with the same key are logged once.</summary>
            public void Fail(string text, string key = null) { if (Add("FAIL: " + text, key)) Failures++; }
            public void Warn(bool failed, string text, string key = null)
            {
                if (!failed) { Ok(text); return; }
                if (Add("WARN: " + text, key)) Warnings++;
            }

            bool Add(string line, string key)
            {
                if (!seen.Add(key ?? line)) return false;
                lines.Add(line);
                return true;
            }

            public void Print()
            {
                foreach (var l in lines) Debug.Log("[MZ] p2d " + l);
                Debug.Log("[MZ] p2d summary: " + Failures + " failed, " + Warnings + " warnings, " + lines.Count + " lines");
            }
        }
    }
}
