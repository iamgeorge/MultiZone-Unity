using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MultiZone.View
{
    /// <summary>
    /// The space around the viewer. By default the viewer sees the real room (passthrough). The menu's Space page puts
    /// the viewer inside a 360 degree photo of a place instead, and back.
    ///
    /// How it works: each place is a large sphere around the eye with the photo on its inside, drawn opaque, so it
    /// covers the passthrough video. The lower half of the sphere is flattened into a floor at the real floor's height
    /// (world height 0, where visionOS puts the origin of the app's space), so the ground in the photo lies on the
    /// floor instead of 40 m below. Zones, windows, and menus are see-through canvases, which RealityKit draws after
    /// opaque objects, so they stay in front.
    ///
    /// Why not the Digital Crown: visionOS turns off its own environments while an app has its own space open, and an
    /// app cannot read the crown. Only a built app with the Progressive immersion style lets the crown dial the app's
    /// content in and out, and the Play to Device host app always uses the Mixed style.
    ///
    /// Both photos are sent to the headset when the scene starts, as tiny copies under the floor, so a switch shows the
    /// place at once instead of waiting for about 5 MB to arrive.
    /// </summary>
    public sealed class MZSpaceEnvironment : MonoBehaviour
    {
        public readonly struct Place
        {
            public readonly string id, name;
            public Place(string id, string name) { this.id = id; this.name = name; }
        }

        /// <summary>
        /// The places. The photos are Poly Haven's "alps_field" and "lakeside" (CC0), kept at 4096 x 2048 in
        /// EnvironmentSource~ and baked to ASTC in Resources/EnvironmentsASTC by MZShotBake.
        /// </summary>
        public static readonly Place[] Places =
        {
            new Place("alps_field", "Mountains"),
            new Place("lakeside", "Lake"),
        };

        /// <summary>The sphere's radius in meters. Far enough that the photo looks infinitely far away.</summary>
        public const float Radius = 40f;
        public const int Columns = 128, Rows = 64;
        /// <summary>A place fades in from black, and fades to black before the room comes back, in seconds.</summary>
        public const float FadeIn = 0.45f, FadeOut = 0.25f;
        /// <summary>The eye height used when the head is not tracked or reports something odd, in meters above the floor.</summary>
        public const float DefaultEyeHeight = 1.35f, MinEyeHeight = 0.6f, MaxEyeHeight = 2.2f;
        /// <summary>The floor is rebuilt when the eye moved up or down more than this since the last build, in meters.</summary>
        public const float RebuildHeight = 0.15f;

        sealed class Sphere
        {
            public Place place;
            public Transform t;
            public Material m;
            public Texture2D tex;
            public float brightness;
        }

        MZSpaceWorld world;
        Mesh mesh;
        float meshHeight;
        readonly Dictionary<string, Sphere> spheres = new Dictionary<string, Sphere>();
        Sphere visible;

        /// <summary>The place showing, or null for the real room.</summary>
        public string Current { get; private set; }

        /// <summary>Raised when the place changes (null: the real room).</summary>
        public event System.Action<string> Changed;

        public bool Has(string id) => id == null || spheres.ContainsKey(id);

        public static MZSpaceEnvironment Create(MZSpaceWorld world)
        {
            var go = new GameObject("MZ Environment") { layer = MZUI.UILayer };
            go.transform.SetParent(world.Root, false);
            var e = go.AddComponent<MZSpaceEnvironment>();
            e.world = world;
            e.Build();
            return e;
        }

        void Build()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Texture");
            meshHeight = EyeHeight();
            mesh = BuildMesh(meshHeight);
            foreach (var p in Places)
            {
                var tex = Texture(p.id);
                if (tex == null)
                {
                    Debug.LogWarning("[MZ] No baked photo for the " + p.name + " space at Resources/EnvironmentsASTC/" + p.id
                        + ". Stop Play once so MultiZone > Bake Compressed Screenshots runs.");
                    continue;
                }
                // On the UI layer like everything else MultiZone shows, which PolySpatial tracks and the cameras draw.
                var go = new GameObject("Place " + p.name) { layer = MZUI.UILayer };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                var m = new Material(shader) { name = "MZ space " + p.id };
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                m.mainTexture = tex;
                // Both sides, in case a renderer reads the triangles the other way round.
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
                r.sharedMaterial = m;
                var s = new Sphere { place = p, t = go.transform, m = m, tex = tex };
                SetBrightness(s, 1f);
                Park(s);
                spheres[p.id] = s;
            }
        }

        public static Texture2D Texture(string id) => Resources.Load<Texture2D>("EnvironmentsASTC/" + id);

        /// <summary>The viewer's eye height above the floor (world height 0).</summary>
        float EyeHeight()
        {
            float h = world != null ? world.Eye.y : DefaultEyeHeight;
            return h < MinEyeHeight || h > MaxEyeHeight ? DefaultEyeHeight : h;
        }

        /// <summary>
        /// Shows a place around the viewer, or the real room for null. The old place fades to black first, and the new
        /// one fades in from black.
        /// </summary>
        public void Show(string id)
        {
            if (id != null && !spheres.ContainsKey(id)) { Debug.LogWarning("[MZ] No space called " + id); return; }
            if (id == Current) return;
            Current = id;
            Debug.Log("[MZ space] " + (id == null ? "back to the real room" : "now in " + spheres[id].place.name));
            StopAllCoroutines();
            if (!Application.isPlaying)
            {
                foreach (var s in spheres.Values) Park(s);
                visible = null;
                if (id != null) { visible = spheres[id]; PlaceAround(visible); SetBrightness(visible, 1f); }
            }
            else StartCoroutine(Switch(id));
            Changed?.Invoke(id);
        }

        IEnumerator Switch(string id)
        {
            // Anything else that is out (also a place caught halfway through a fade) goes back under the floor.
            foreach (var s in spheres.Values) if (s != visible) Park(s);
            if (visible != null)
            {
                yield return Fade(visible, visible.brightness, 0f, FadeOut);
                Park(visible);
                visible = null;
            }
            if (id == null) yield break;
            var next = spheres[id];
            SetBrightness(next, 0f);
            PlaceAround(next);
            visible = next;
            yield return Fade(next, 0f, 1f, FadeIn);
        }

        IEnumerator Fade(Sphere s, float from, float to, float time)
        {
            float start = Time.unscaledTime;
            while (true)
            {
                float k = time <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - start) / time);
                SetBrightness(s, Mathf.Lerp(from, to, k * k * (3f - 2f * k)));
                if (k >= 1f) yield break;
                yield return null;
            }
        }

        static void SetBrightness(Sphere s, float b)
        {
            s.brightness = b;
            var c = new Color(b, b, b, 1f);
            if (s.m.HasProperty("_BaseColor")) s.m.SetColor("_BaseColor", c);
            if (s.m.HasProperty("_Color")) s.m.SetColor("_Color", c);
        }

        /// <summary>Puts a place around the eye, its photo's middle straight ahead, its floor on the real floor.</summary>
        void PlaceAround(Sphere s)
        {
            float h = EyeHeight();
            if (Mathf.Abs(h - meshHeight) > RebuildHeight)
            {
                meshHeight = h;
                var fresh = BuildMesh(h);
                mesh.vertices = fresh.vertices;
                mesh.RecalculateBounds();
                Destroy(fresh);
            }
            Vector3 eye = world.Eye;
            var cam = world.Camera;
            Vector3 f = cam != null ? cam.transform.forward : Vector3.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
            s.t.SetPositionAndRotation(new Vector3(eye.x, h, eye.z), Quaternion.LookRotation(f.normalized, Vector3.up));
            s.t.localScale = Vector3.one;
        }

        /// <summary>
        /// Keeps a place out of sight but still in the scene: a copy a few millimeters across, under the floor. A
        /// renderer that is turned off would make the headset drop the photo and wait for it again.
        /// </summary>
        void Park(Sphere s)
        {
            Vector3 eye = world != null ? world.Eye : Vector3.zero;
            s.t.SetPositionAndRotation(new Vector3(eye.x, -5f, eye.z), Quaternion.identity);
            s.t.localScale = Vector3.one * 1e-4f;
        }

        /// <summary>
        /// A sphere seen from inside, with an equirectangular photo on it: the photo's middle (u = 0.5) is straight
        /// ahead (+z), u grows to the right, and v grows upward. The lower half is flattened onto a floor eyeHeight
        /// below the center, up to the sphere. The triangles are clockwise as seen from the center, so their front faces
        /// point inward.
        /// </summary>
        public static Mesh BuildMesh(float eyeHeight, float radius = Radius, int columns = Columns, int rows = Rows)
        {
            int count = (columns + 1) * (rows + 1);
            var verts = new Vector3[count];
            var uvs = new Vector2[count];
            for (int j = 0; j <= rows; j++)
            {
                float v = j / (float)rows;
                float fromTop = (1f - v) * Mathf.PI;
                float y = Mathf.Cos(fromTop), ring = Mathf.Sin(fromTop);
                for (int i = 0; i <= columns; i++)
                {
                    float u = i / (float)columns;
                    float turn = (u - 0.5f) * 2f * Mathf.PI;
                    var d = new Vector3(Mathf.Sin(turn) * ring, y, Mathf.Cos(turn) * ring);
                    float t = radius;
                    if (d.y < -1e-4f) t = Mathf.Min(radius, eyeHeight / -d.y);
                    int k = j * (columns + 1) + i;
                    verts[k] = d * t;
                    uvs[k] = new Vector2(u, v);
                }
            }
            var tris = new int[columns * rows * 6];
            int n = 0;
            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < columns; i++)
                {
                    int ll = j * (columns + 1) + i, lr = ll + 1, ul = ll + columns + 1, ur = ul + 1;
                    tris[n++] = ll; tris[n++] = ul; tris[n++] = ur;
                    tris[n++] = ll; tris[n++] = ur; tris[n++] = lr;
                }
            }
            var mesh = new Mesh { name = "MZ space sphere" };
            mesh.indexFormat = count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A picture of a place for the menu: the middle of its photo, which is what the viewer faces after the switch.
        /// It uses the same texture as the sphere, so the headset receives nothing more.
        /// </summary>
        public static Sprite Thumb(string id, float aspect)
        {
            var tex = Texture(id);
            if (tex == null) return null;
            float w = tex.width * 0.18f, h = w / Mathf.Max(0.1f, aspect);
            var rect = new Rect(tex.width * 0.5f - w * 0.5f, tex.height * 0.5f - h * 0.62f, w, h);
            var sprite = Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.name = "Space " + id;
            return sprite;
        }
    }
}
