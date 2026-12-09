using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using MultiZone.View;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using UnityEditor.SceneManagement;

namespace MultiZone.Tests
{
    /// <summary>
    /// PlayMode tests of MultiZone Part 1, the spatial system (MZSpaceWorld). They open the gesture menu, make a zone,
    /// open apps, snap windows into cells, move and resize the zone, share it, and take a window out again, and they
    /// render a screenshot after each step (space_*.png).
    /// </summary>
    public class MZSpaceTests
    {
        const string ScenePath = "Assets/MultiZone/Scenes/MultiZone Part 1.unity";
        const int ShotW = 1920, ShotH = 1080;
        MZSpaceWorld world;
        string shotsDir;
        readonly List<string> logged = new List<string>();

        void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) logged.Add(type + ": " + condition);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            logged.Clear();
            Application.logMessageReceived += OnLog;
            shotsDir = Environment.GetEnvironmentVariable("MZ_SHOTS_DIR");
            if (string.IsNullOrEmpty(shotsDir)) shotsDir = Path.GetFullPath("Temp/MZShots");
            Directory.CreateDirectory(shotsDir);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            float until = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < until)
            {
                world = Object.FindAnyObjectByType<MZSpaceWorld>();
                if (world != null && world.IsBuilt) break;
                yield return null;
            }
            Assert.IsNotNull(world, "Part 1 has no MZSpaceWorld");
            Assert.IsTrue(world.IsBuilt, "the spatial system did not build");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= OnLog;
            yield return null;
        }

        IEnumerator Settle(float seconds = 0.35f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        /// <summary>
        /// In the Editor without a headset, PolySpatial's hand subsystem runs in Play mode but never sees a hand. The
        /// mouse must still reach the gesture layer: a raycast from the middle of the empty room hits it, and a held
        /// left press on it opens the menu.
        /// </summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator Space_MouseOpensMenuWithoutHeadset()
        {
            yield return Settle(0.5f);
            Assert.IsFalse(world.Hands.HandsSeen, "no hand should be seen in this run");
            var ped = new PointerEventData(EventSystem.current)
            {
                position = new Vector2(Screen.width / 2f, Screen.height / 2f),
                button = PointerEventData.InputButton.Left,
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(ped, hits);
            var names = new List<string>();
            int layer = -1;
            for (int i = 0; i < hits.Count; i++)
            {
                names.Add(hits[i].gameObject.name);
                if (layer < 0 && hits[i].gameObject == world.Air.gameObject) layer = i;
            }
            Assert.GreaterOrEqual(layer, 0, "the mouse should hit the gesture layer in the middle of the empty room; hits: " + string.Join(", ", names));
            ped.pointerPressRaycast = hits[layer];
            ped.pointerCurrentRaycast = hits[layer];
            world.Air.OnPointerDown(ped);
            Assert.IsTrue(world.Air.Holding, "a left press on empty space should start the hold ring");
            yield return Settle(MZSpaceAir.HoldTime + 0.25f);
            Assert.IsTrue(world.Menu.IsOpen, "holding the mouse on empty space should open the menu");
            Assert.IsEmpty(logged, "errors were logged:\n" + string.Join("\n", logged));
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Space_GestureMenuZonesWindowsAndSharing()
        {
            var s = world.State;
            Assert.AreEqual(0, s.Zones.Count, "the room starts with no zones");
            Assert.IsFalse(world.Menu.IsOpen, "the menu is hidden until the gesture");
            Render("space_01_empty.png");

            // The held pinch on empty space opens the menu at the hand.
            var ray = new Ray(world.Eye, (world.Ahead(1f) - world.Eye).normalized);
            world.Air.HoldAt(ray);
            yield return Settle();
            Assert.IsTrue(world.Menu.IsOpen);
            Assert.AreEqual(MZSpaceMenu.Page.Root, world.Menu.Current);
            Assert.IsTrue(world.Menu.Buttons.ContainsKey("New zone") && world.Menu.Buttons.ContainsKey("Open app"));
            Render("space_02_menu.png");

            world.Menu.Buttons["New zone"].onClick.Invoke();
            yield return Settle();
            Assert.AreEqual(MZSpaceMenu.Page.Templates, world.Menu.Current);
            Assert.AreEqual(6, CountLayouts(), "DuoZone's six templates fan out");
            Render("space_03_templates.png");

            world.Menu.Buttons["Layout " + MZTemplate.TLeft1Right2].onClick.Invoke();
            yield return Settle();
            Assert.IsFalse(world.Menu.IsOpen, "a choice closes the menu");
            Assert.AreEqual(1, s.Zones.Count);
            var zone = s.Zones[0];
            var zv = world.ZoneFor(zone.id);
            Assert.IsNotNull(zv);
            Assert.AreEqual(MZTemplate.TLeft1Right2, zone.template);
            Assert.AreEqual(MZIds.Alice, s.ControllerOf(zone));
            Assert.AreEqual(3, zv.CellCount);

            // Open two apps from the menu.
            world.Air.HoldAt(ray);
            world.Menu.Buttons["Open app"].onClick.Invoke();
            yield return Settle();
            Assert.AreEqual(MZSpaceMenu.Page.Apps, world.Menu.Current);
            Render("space_04_apps.png");
            world.Menu.Buttons["App " + "app_mail"].onClick.Invoke();
            var leftRay = new Ray(world.Eye, (world.Ahead(1f) + Vector3.left * 0.45f - world.Eye).normalized);
            world.Air.HoldAt(leftRay);
            world.Menu.Show(MZSpaceMenu.Page.Apps);
            world.Menu.Buttons["App " + "app_code"].onClick.Invoke();
            yield return Settle();
            var email = world.WindowFor("app_mail");
            var code = world.WindowFor("app_code");
            Assert.IsNotNull(email);
            Assert.IsNotNull(code);
            Assert.IsNull(s.ZoneOf("app_mail"), "a new window floats");
            Assert.AreEqual("Private", email.Audience);
            Render("space_05_windows_floating.png");

            // Drag the email into the large cell: it snaps and takes the cell's size.
            email.DragTo(zv.CellCenterWorld(0));
            yield return Settle();
            Assert.AreEqual(zone.id, s.ZoneOf("app_mail")?.id, "the email snapped into the zone");
            Assert.AreEqual(0, zone.IndexOf("app_mail"));
            Assert.AreEqual(zv.CellRect(0).width - 8f, email.Size.x, 0.5f, "the window took the cell's width");
            code.DragTo(zv.CellCenterWorld(2));
            yield return Settle();
            Assert.AreEqual(2, zone.IndexOf("app_code"));
            Render("space_06_snapped.png");

            // Move the zone: the windows come along.
            var before = email.transform.position - zv.transform.position;
            zv.MoveTo(zv.transform.position + Vector3.right * 0.25f + Vector3.up * 0.05f);
            yield return Settle();
            Assert.Less(Vector3.Distance(email.transform.position, zv.CellCenterWorld(0)), 0.002f, "the email followed the zone");
            // Resize it: the cells and the windows follow.
            float oldW = email.Size.x;
            zv.Resize(zv.Size + new Vector2(240f, 120f));
            yield return Settle();
            Assert.Greater(email.Size.x, oldW, "the window grew with its cell");
            Render("space_07_moved_resized.png");

            // Drag the divider between the large cell and the two small ones: the cells and their windows follow.
            Assert.AreEqual(2, zv.DividerHandles.Count, "a 1 left, 2 right zone has two dividers");
            float wideBefore = email.Size.x;
            zv.MoveDivider(0, zv.DividerHandleWorld(0) + zv.transform.right * 0.08f);
            yield return Settle();
            Assert.Greater(zv.Split.x, MZTemplates.DefaultSplit.x + 0.01f, "the vertical divider moved right");
            Assert.Greater(email.Size.x, wideBefore, "the window in the large cell grew with it");
            Assert.AreEqual(zv.CellRect(0).width - 8f, email.Size.x, 0.5f, "the window still fills its cell");
            Assert.Less(Vector3.Distance(email.transform.position, zv.CellCenterWorld(0)), 0.002f, "the window stayed centered in its cell");
            Render("space_07b_divider.png");

            // Share the zone with Bob from its settings, then hand it to Bob.
            Assert.IsNotNull(zv.SettingsButton, "the manager sees the settings button");
            Assert.IsTrue(zv.OpenSettings());
            Render("space_08_settings.png");
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneMembers(MZIds.Alice, zone.id, new[] { MZIds.Alice, MZIds.Bob }));
            yield return Settle();
            Assert.AreEqual("Shared with Bob", email.Audience, "the window says who can see it now");
            zv.CloseSettings();
            Render("space_09_shared.png");
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneController(MZIds.Alice, zone.id, MZIds.Bob));
            yield return Settle();
            Assert.IsNull(zv.SettingsButton, "Alice no longer manages the zone");

            // Drag the email out to empty space: it leaves the zone and floats again.
            email.DragTo(world.Ahead(1.0f) + Vector3.left * 0.55f);
            yield return Settle();
            Assert.IsNull(s.ZoneOf("app_mail"));
            Assert.AreEqual("Private", email.Audience);
            Assert.AreEqual(MZSpaceWindow.FloatSize, email.Size);
            Render("space_10_taken_out.png");

            // Close a window from its button.
            code.CloseButton.onClick.Invoke();
            yield return Settle();
            Assert.IsNull(world.WindowFor("app_code"));
            Assert.IsNull(s.ZoneOf("app_code"));
            Assert.IsEmpty(logged, "Errors were logged:\n" + string.Join("\n", logged));
        }

        int CountLayouts()
        {
            int n = 0;
            foreach (var k in world.Menu.Buttons.Keys) if (k.StartsWith("Layout ")) n++;
            return n;
        }

        void Render(string file)
        {
            var cam = world.Camera;
            Canvas.ForceUpdateCanvases();
            foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) t.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            var big = new RenderTexture(ShotW * 2, ShotH * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var small = new RenderTexture(ShotW, ShotH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            big.Create();
            small.Create();
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = big;
                cam.aspect = (float)ShotW / ShotH;
                cam.Render();
                Graphics.Blit(big, small);
                RenderTexture.active = small;
                var tex = new Texture2D(ShotW, ShotH, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, ShotW, ShotH), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(shotsDir, file), tex.EncodeToPNG());
                Object.Destroy(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                cam.ResetAspect();
                RenderTexture.active = prevActive;
                big.Release();
                small.Release();
                Object.Destroy(big);
                Object.Destroy(small);
            }
        }
    }
}
