using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tide.Observations
{
    /// <summary>
    /// Three independent, world-space readouts. No colliders, camera writes, scene
    /// searches, global hooks, material clones per frame or particle emitters.
    /// Rotations are world rotations: local +Z faces the observer, +Y is up.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ObservationCues : MonoBehaviour
    {
        [SerializeField] TextAsset atlas;
        [SerializeField] Shader ink;
        [Tooltip("Keeps the reading but removes travelling waves and moving arrows.")]
        [SerializeField] bool reducedMotion;

        [Serializable] sealed class Atlas { public int version; public Part[] parts; }
        [Serializable] sealed class Part
        {
            public int lane, mode, ink;
            public float key, opacity;
            public float[] xy;
            public int[] tri;
        }

        const int Water = 0, Drop = 1, Exhaust = 2;
        const float DialSeconds = 2f;
        readonly Readout[] cues = new Readout[3];
        Material material;
        bool ready;

        sealed class Readout
        {
            internal Transform anchor;
            internal Mesh mesh;
            internal MeshRenderer renderer;
            internal Vector3[] vertices;
            internal Color32[] colors;
            internal Part[] parts;
            internal bool active;
            internal float start, end, value, reference;
        }

        // Palette is specified in display sRGB, converted once for a linear project.
        readonly Color[] palette =
        {
            new Color32(63,226,211,255), new Color32(45,149,153,255),
            new Color32(196,255,245,255), new Color32(255,185,83,255)
        };

        void Awake()
        {
            if (!atlas || !ink || !ink.isSupported)
            {
                Debug.LogWarning("TIDE: use the supplied prefab in URP. Atlas or shader missing/unsupported.", this);
                enabled = false;
                return;
            }

            var data = JsonUtility.FromJson<Atlas>(atlas.text);
            if (data == null || data.version != 1 || data.parts == null)
            {
                Debug.LogWarning("TIDE: invalid observation atlas.", this);
                enabled = false;
                return;
            }

            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                for (int i = 0; i < palette.Length; i++) palette[i] = palette[i].linear;

            material = new Material(ink) { name = "TIDE / Observation ink", hideFlags = HideFlags.DontSave };
            for (int i = 0; i < cues.Length; i++) cues[i] = Build(i, data.parts);
            ready = true;
        }

        Readout Build(int lane, Part[] all)
        {
            var r = new Readout { parts = Array.FindAll(all, p => p.lane == lane) };
            int vertexCount = 0, indexCount = 0;
            foreach (Part p in r.parts) { vertexCount += p.xy.Length / 2; indexCount += p.tri.Length; }
            r.vertices = new Vector3[vertexCount];
            r.colors = new Color32[vertexCount];
            var indices = new int[indexCount];
            int v = 0, k = 0;
            foreach (Part p in r.parts)
            {
                foreach (int i in p.tri) indices[k++] = v + i;
                v += p.xy.Length / 2;
            }

            string title = lane == Water ? "Condensate" : lane == Drop ? "Drop clock" : "Extraction";
            var go = new GameObject("TIDE / " + title) { layer = gameObject.layer };
            r.anchor = go.transform;
            r.anchor.SetParent(transform, false);
            r.mesh = new Mesh { name = title, hideFlags = HideFlags.DontSave };
            r.mesh.MarkDynamic();
            r.mesh.vertices = r.vertices;
            r.mesh.colors32 = r.colors;
            r.mesh.triangles = indices;
            go.AddComponent<MeshFilter>().sharedMesh = r.mesh;
            r.renderer = go.AddComponent<MeshRenderer>();
            r.renderer.enabled = false;
            r.renderer.sharedMaterial = material;
            r.renderer.shadowCastingMode = ShadowCastingMode.Off;
            r.renderer.receiveShadows = false;
            r.renderer.lightProbeUsage = LightProbeUsage.Off;
            r.renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return r;
        }

        /// <summary>Call on each observed increase. Repeated samples extend one ripple train.</summary>
        public void ObserveWater(Vector3 padCenter, Quaternion facing, float fill01)
        {
            if (!ready || !isActiveAndEnabled || !Finite(fill01)) return;
            Readout r = cues[Water];
            float now = Time.time;
            if (!r.active || now >= r.end) r.start = now;
            r.active = true;
            r.end = now + .90f;
            r.value = Mathf.Clamp01(fill01);
            r.anchor.SetPositionAndRotation(padCenter, facing);
        }

        /// <summary>Actual and ideal seconds are separate; dial covers exactly 0–2 s.</summary>
        public void ShowDrop(Vector3 plateCenter, Quaternion facing, float measuredSeconds, float idealSeconds)
        {
            if (!ready || !isActiveAndEnabled || !Finite(measuredSeconds) || measuredSeconds < 0f) return;
            Readout r = cues[Drop];
            r.active = true;
            r.start = Time.time;
            r.end = r.start + 1.40f;
            r.value = measuredSeconds;
            r.reference = Finite(idealSeconds) ? idealSeconds : -1f;
            r.anchor.SetPositionAndRotation(plateCenter, facing);
        }

        /// <summary>Call once at the real start. StopExtraction cancels an interrupted cycle.</summary>
        public void ShowExtraction(Vector3 shutterCenter, Quaternion facing, float seconds)
        {
            if (!ready || !isActiveAndEnabled || !Finite(seconds) || seconds <= 0f) return;
            Readout r = cues[Exhaust];
            r.active = true;
            r.start = Time.time;
            r.end = r.start + seconds;
            r.anchor.SetPositionAndRotation(shutterCenter, facing);
        }

        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        public void StopExtraction() => Hide(cues[Exhaust]);
        public void StopWater() => Hide(cues[Water]);
        public void ClearAll() { foreach (Readout r in cues) Hide(r); }

        static void Hide(Readout r)
        {
            if (r == null || !r.active) return;
            r.active = false;
            if (r.renderer) r.renderer.enabled = false;
        }

        void LateUpdate()
        {
            float now = Time.time;
            for (int lane = 0; lane < cues.Length; lane++)
            {
                Readout r = cues[lane];
                if (r == null || !r.active) continue;
                if (now >= r.end) { Hide(r); continue; }
                Render(lane, r, now);
            }
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        void Render(int lane, Readout r, float now)
        {
            float age = now - r.start;
            float t = Mathf.Clamp01(age / Mathf.Max(.001f, r.end - r.start));
            float fade = Smooth(age / .10f) * Smooth((r.end - now) / .22f);
            int v = 0;
            foreach (Part p in r.parts)
            {
                float alpha = p.opacity * fade;
                float scale = 1f, shift = 0f, c = 1f, s = 0f;
                switch (p.mode)
                {
                    case 1: // Outward pulses. The two crests restart fully transparent.
                        float u = reducedMotion ? .22f + p.key : Mathf.Repeat(age / .87f - p.key, 1f);
                        scale = .67f + .33f * u;
                        alpha *= Smooth(u / .16f) * Smooth((1f - u) / .50f);
                        break;
                    case 2: // Water amount: ten whole divisions.
                    case 3: // Drop stopwatch: one division per 0.1 s.
                        if (r.value + .00001f < p.key) alpha *= .17f;
                        break;
                    case 4: // Measured diamond.
                    case 5: // Ideal reference triangle.
                        float reading = p.mode == 4 ? r.value : r.reference;
                        if (reading < 0f || reading > DialSeconds) alpha = 0f;
                        float a = (-150f + Mathf.Clamp01(reading / DialSeconds) * 300f) * Mathf.Deg2Rad;
                        c = Mathf.Cos(a);
                        s = Mathf.Sin(a);
                        break;
                    case 6: // Upward chevrons: position is a cue, not a flow-speed sensor.
                        float q = reducedMotion ? p.key + 1f / 6f : Mathf.Repeat(t * 1.25f + p.key, 1f);
                        shift = (q - .5f) * .30f;
                        alpha *= Smooth(q / .18f) * Smooth((1f - q) / .18f);
                        break;
                    case 7: // Remaining time, not concentration or a safety verdict.
                        if (1f - t <= p.key) alpha *= .16f;
                        break;
                    case 8:
                        if (r.value <= DialSeconds) alpha = 0f;
                        break;
                }

                Color color = palette[p.ink];
                color.a = alpha;
                Color32 rgba = color;
                for (int j = 0; j < p.xy.Length; j += 2)
                {
                    float x = (p.xy[j] * c + p.xy[j + 1] * s) * scale;
                    float y = (p.xy[j + 1] * c - p.xy[j] * s) * scale + shift;
                    r.vertices[v] = lane == Exhaust ? new Vector3(-x, y, 0f) : new Vector3(-x, 0f, -y);
                    r.colors[v++] = rgba;
                }
            }
            r.mesh.SetVertices(r.vertices);
            r.mesh.SetColors(r.colors);
            r.mesh.bounds = new Bounds(Vector3.zero, lane == Exhaust
                ? new Vector3(.82f, .40f, .04f) : new Vector3(.48f, .04f, .48f));
            r.renderer.enabled = true;
        }

        void OnDisable() => ClearAll();
        void OnDestroy()
        {
            foreach (Readout r in cues)
            {
                if (r == null) continue;
                if (r.mesh) Destroy(r.mesh);
                if (r.anchor) Destroy(r.anchor.gameObject);
            }
            if (material) Destroy(material);
        }
    }
}
