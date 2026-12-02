using UnityEngine;

namespace PlanetSurvival.Effects
{
    /// <summary>
    /// 成功時のきらめきエフェクト（ろ過成功・ステップ達成・純水完成用）。
    /// 桜井レビューの「ほめてやれ!」「VR酔いのない対象物側の光・粒演出」に準拠。
    /// </summary>
    public class SuccessSparkleEffect : VfxEffectBase
    {
        [Header("Sprites & Tuning")]
        [SerializeField] private Texture2D sparkTexture;
        [SerializeField] private Texture2D ringTexture;
        [SerializeField] private int baseSparkBurstCount = 32;
        [SerializeField] private Color sparkleColor = new Color(0.25f, 0.92f, 1.00f, 1.0f);
        [SerializeField] private Color accentGoldColor = new Color(1.00f, 0.92f, 0.42f, 1.0f);

        private ParticleSystem m_SparkPs;
        private ParticleSystem m_RingPs;

        protected override void BuildEffect()
        {
            Material sparkMat = CreateTrackedParticleMaterial(sparkTexture, additive: false);
            m_SparkPs = VfxRuntimeUtility.CreateChildParticleSystem(
                transform, "PS_SuccessSparks", sparkMat, maxParticles: 64);

            var sMain = m_SparkPs.main;
            sMain.loop = false;
            sMain.duration = 1.1f;
            sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
            sMain.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.036f);
            sMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 0.5f);
            sMain.gravityModifier = -0.06f;
            sMain.simulationSpace = ParticleSystemSimulationSpace.Local;
            sMain.startColor = new ParticleSystem.MinMaxGradient(sparkleColor, accentGoldColor);

            var sEmission = m_SparkPs.emission;
            sEmission.enabled = true;
            sEmission.rateOverTime = 0f;
            sEmission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0f, (short)baseSparkBurstCount)
            });

            var sShape = m_SparkPs.shape;
            sShape.enabled = true;
            sShape.shapeType = ParticleSystemShapeType.Sphere;
            sShape.radius = 0.055f;

            var sSize = m_SparkPs.sizeOverLifetime;
            sSize.enabled = true;
            var curve = new AnimationCurve(
                new Keyframe(0f, 0.2f),
                new Keyframe(0.2f, 1.15f),
                new Keyframe(1f, 0f));
            sSize.size = new ParticleSystem.MinMaxCurve(1f, curve);

            var sColor = m_SparkPs.colorOverLifetime;
            sColor.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.12f),
                    new GradientAlphaKey(0.9f, 0.65f),
                    new GradientAlphaKey(0f, 1f)
                });
            sColor.color = grad;

            // 対象物周囲にくっきり出るシアン輪紋（明るい環境でも視認できる縁取り付き ring.png）
            Material ringMat = CreateTrackedParticleMaterial(ringTexture, additive: false);
            m_RingPs = VfxRuntimeUtility.CreateChildParticleSystem(
                transform, "PS_SuccessRing", ringMat, maxParticles: 4);

            var rMain = m_RingPs.main;
            rMain.loop = false;
            rMain.duration = 0.7f;
            rMain.startLifetime = 0.55f;
            rMain.startSpeed = 0f;
            rMain.startSize = 0.26f;
            rMain.simulationSpace = ParticleSystemSimulationSpace.Local;
            rMain.startColor = sparkleColor;

            var rEmission = m_RingPs.emission;
            rEmission.enabled = true;
            rEmission.rateOverTime = 0f;
            rEmission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0f, 1),
                new ParticleSystem.Burst(0.12f, 1)
            });

            var rSize = m_RingPs.sizeOverLifetime;
            rSize.enabled = true;
            rSize.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, 0.25f, 1f, 1.25f));

            var rColor = m_RingPs.colorOverLifetime;
            rColor.enabled = true;
            var rGrad = new Gradient();
            rGrad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            rColor.color = rGrad;

            var rRenderer = m_RingPs.GetComponent<ParticleSystemRenderer>();
            rRenderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        }

        protected override void OnPlay()
        {
            if (m_SparkPs != null)
            {
                m_SparkPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                m_SparkPs.Play();
            }
            if (m_RingPs != null)
            {
                m_RingPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                m_RingPs.Play();
            }
        }

        protected override void OnStop()
        {
            if (m_SparkPs != null)
                m_SparkPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (m_RingPs != null)
                m_RingPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        protected override void OnIntensityChanged(float intensity)
        {
            float clamped = Mathf.Clamp(intensity, 0.2f, 2f);
            if (m_SparkPs != null)
            {
                short count = (short)Mathf.Clamp(Mathf.RoundToInt(baseSparkBurstCount * clamped), 8, 64);
                var emission = m_SparkPs.emission;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
            }
            if (m_RingPs != null)
            {
                var rMain = m_RingPs.main;
                rMain.startSize = 0.26f * Mathf.Lerp(0.75f, 1.35f, Mathf.Clamp01(clamped * 0.6f));
            }
        }
    }
}
