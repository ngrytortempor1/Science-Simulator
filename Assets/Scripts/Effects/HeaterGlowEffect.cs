using UnityEngine;

namespace PlanetSurvival.Effects
{
    /// <summary>
    /// 加熱プレートの発光パルスエフェクト（Mat_Heater_Glow の _EmissionColor 脈動＋弱い熱粒パーティクル）。
    /// </summary>
    public class HeaterGlowEffect : VfxEffectBase
    {
        private const string GlowMaterialName = "Mat_Heater_Glow";
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color BaseGlowColor = new Color(2.2f, 0.35f, 0.05f);

        [Header("Sprite & Material Target")]
        [SerializeField] private Texture2D emberTexture;
        [SerializeField] private Renderer[] targetRenderers;
        [SerializeField] private float pulseSpeed = 4.2f;
        [SerializeField] private float pulseAmplitude = 0.22f;
        [SerializeField] private float baseEmberRate = 10f;

        private ParticleSystem m_EmberPs;
        private Material m_GlowMaterial;
        private float m_PulsePhase;

        protected override void BuildEffect()
        {
            CacheGlowMaterial();

            Material mat = CreateTrackedParticleMaterial(emberTexture, additive: false);
            m_EmberPs = VfxRuntimeUtility.CreateChildParticleSystem(
                transform, "PS_HeaterEmbers", mat, maxParticles: 24);

            var main = m_EmberPs.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.012f);
            main.gravityModifier = -0.04f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startColor = new Color(1.00f, 0.52f, 0.14f, 0.88f);

            var emission = m_EmberPs.emission;
            emission.enabled = true;
            emission.rateOverTime = baseEmberRate;

            var shape = m_EmberPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.068f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var colorOverLifetime = m_EmberPs.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.3f, 0.1f), 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.9f, 0.2f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = grad;

            ApplyGlowEmission(0f);
        }

        private void Update()
        {
            if (!IsPlaying || m_GlowMaterial == null) return;

            m_PulsePhase += Time.deltaTime * pulseSpeed;
            float pulse = 1f + Mathf.Sin(m_PulsePhase) * pulseAmplitude;
            float level = Mathf.Clamp(CurrentIntensity * pulse, 0f, 1.6f);
            ApplyGlowEmission(level);
        }

        protected override void OnDestroy()
        {
            if (m_GlowMaterial != null)
            {
                Destroy(m_GlowMaterial);
                m_GlowMaterial = null;
            }
            base.OnDestroy();
        }

        protected override void OnPlay()
        {
            m_PulsePhase = 0f;
            if (m_EmberPs != null && !m_EmberPs.isPlaying)
                m_EmberPs.Play();
            ApplyGlowEmission(CurrentIntensity);
        }

        protected override void OnStop()
        {
            if (m_EmberPs != null && m_EmberPs.isPlaying)
                m_EmberPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            ApplyGlowEmission(0f);
        }

        protected override void OnIntensityChanged(float intensity)
        {
            if (m_EmberPs != null)
            {
                var emission = m_EmberPs.emission;
                emission.rateOverTime = baseEmberRate * Mathf.Clamp(intensity, 0f, 2f);
            }

            if (IsPlaying)
            {
                ApplyGlowEmission(intensity);
            }
        }

        private void CacheGlowMaterial()
        {
            Renderer[] renderers = targetRenderers;
            if (renderers == null || renderers.Length == 0)
            {
                renderers = GetComponentsInChildren<Renderer>(true);
            }

            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                Material[] mats = r.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mat = mats[i];
                    if (mat != null && mat.name.Contains(GlowMaterialName))
                    {
                        m_GlowMaterial = mat;
                        return;
                    }
                }
            }
        }

        private void ApplyGlowEmission(float level)
        {
            if (m_GlowMaterial == null) return;
            m_GlowMaterial.EnableKeyword("_EMISSION");
            m_GlowMaterial.SetColor(EmissionColorId, BaseGlowColor * Mathf.Max(0f, level));
        }
    }
}
