using UnityEngine;
using UnityEngine.Rendering;

namespace PlanetSurvival.Effects
{
    /// <summary>
    /// Unity 6 / URP 環境向けに ParticleSystem とマテリアルをコード構築するための共通ユーティリティ。
    /// Quest 3S の負荷を抑えるため、シャドウ無効・ローカルスケール・軽量マテリアル設定を統一する。
    /// </summary>
    internal static class VfxRuntimeUtility
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        private static readonly int BlendId = Shader.PropertyToID("_Blend");
        private static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");
        private static readonly int ColorModeId = Shader.PropertyToID("_ColorMode");

        private static readonly Color CleanWaterColor = new Color(0.78f, 0.94f, 1.00f, 0.78f);
        private static readonly Color FilteredWaterColor = new Color(0.80f, 0.78f, 0.65f, 0.85f);
        private static readonly Color MuddyWaterColor = new Color(0.42f, 0.29f, 0.16f, 0.95f);

        /// <summary>
        /// 濁度 (0.0=純水 〜 1.0=泥水) に応じたパーティクル色を返す。
        /// WaterContainerState の 2 段階補間仕様と一致させている。
        /// </summary>
        public static Color EvaluateWaterColor(float turbidity)
        {
            float t = Mathf.Clamp01(turbidity);
            if (t <= 0.35f)
            {
                return Color.Lerp(CleanWaterColor, FilteredWaterColor, t / 0.35f);
            }
            return Color.Lerp(FilteredWaterColor, MuddyWaterColor, (t - 0.35f) / 0.65f);
        }

        /// <summary>
        /// URP パーティクル用マテリアルを生成する。texture が null の場合はプロシージャル円テクスチャを生成する。
        /// </summary>
        public static Material CreateParticleMaterial(
            Texture2D texture,
            bool additive,
            out Texture2D ownedFallbackTexture)
        {
            ownedFallbackTexture = null;
            Texture2D targetTex = texture;
            if (targetTex == null)
            {
                targetTex = CreateFallbackSoftCircleTexture(32);
                ownedFallbackTexture = targetTex;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var mat = new Material(shader)
            {
                name = additive ? "VFX_Particle_Additive_Runtime" : "VFX_Particle_Alpha_Runtime",
                renderQueue = (int)RenderQueue.Transparent
            };

            if (mat.HasProperty(BaseMapId)) mat.SetTexture(BaseMapId, targetTex);
            if (mat.HasProperty(MainTexId)) mat.SetTexture(MainTexId, targetTex);
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, Color.white);
            if (mat.HasProperty(SurfaceId)) mat.SetFloat(SurfaceId, 1f);
            if (mat.HasProperty(BlendId)) mat.SetFloat(BlendId, additive ? 1f : 0f);
            if (mat.HasProperty(ZWriteId)) mat.SetFloat(ZWriteId, 0f);
            if (mat.HasProperty(ColorModeId)) mat.SetFloat(ColorModeId, 0f);

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive)
            {
                mat.EnableKeyword("_ALPHABLEND_ON");
            }

            return mat;
        }

        /// <summary>
        /// 子オブジェクトとして ParticleSystem を生成し、Quest 3S 向けの共通設定を適用する。
        /// </summary>
        public static ParticleSystem CreateChildParticleSystem(
            Transform parent,
            string childName,
            Material material,
            int maxParticles)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.maxParticles = Mathf.Max(1, maxParticles);
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.cullingMode = ParticleSystemCullingMode.Automatic;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.allowRoll = false;

            return ps;
        }

        private static Texture2D CreateFallbackSoftCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "VFX_FallbackSoftCircle",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float ny = y * inv * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = x * inv * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);
                    byte alphaByte = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alphaByte);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
