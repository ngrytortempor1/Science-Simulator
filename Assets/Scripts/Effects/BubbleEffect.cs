using UnityEngine;

namespace PlanetSurvival.Effects
{
    /// <summary>
    /// ろ過中・沸騰中の泡エフェクト。容器内部で上昇し、液面付近ではじけて消える。
    /// </summary>
    public class BubbleEffect : VfxEffectBase
    {
        [Header("Sprite & Tuning")]
        [SerializeField] private Texture2D softCircleTexture;
        [SerializeField] private float baseEmissionRate = 18f;
        [SerializeField] private float emissionRadius = 0.035f;
        [SerializeField] private Color bubbleColor = new Color(0.84f, 0.96f, 1.00f, 0.72f);

        private ParticleSystem m_BubblePs;

        protected override void BuildEffect()
        {
            Material mat = CreateTrackedParticleMaterial(softCircleTexture, additive: false);
            m_BubblePs = VfxRuntimeUtility.CreateChildParticleSystem(
                transform, "PS_Bubbles", mat, maxParticles: 45);

            var main = m_BubblePs.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.005f, 0.012f);
            main.gravityModifier = -0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startColor = bubbleColor;

            var emission = m_BubblePs.emission;
            emission.enabled = true;
            emission.rateOverTime = baseEmissionRate;

            var shape = m_BubblePs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = emissionRadius;
            // 円盤面を水平にして +Y 方向へ泡を上昇させる
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var sizeOverLifetime = m_BubblePs.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            var sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.85f, 1.0f),
                new Keyframe(1f, 0.1f));
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLifetime = m_BubblePs.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.85f, 0.2f),
                    new GradientAlphaKey(0.85f, 0.85f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = grad;
        }

        protected override void OnPlay()
        {
            if (m_BubblePs != null && !m_BubblePs.isPlaying)
                m_BubblePs.Play();
        }

        protected override void OnStop()
        {
            if (m_BubblePs != null && m_BubblePs.isPlaying)
                m_BubblePs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        protected override void OnIntensityChanged(float intensity)
        {
            if (m_BubblePs == null) return;
            float clamped = Mathf.Clamp(intensity, 0f, 2f);

            var emission = m_BubblePs.emission;
            emission.rateOverTime = baseEmissionRate * clamped;

            var main = m_BubblePs.main;
            float speedScale = Mathf.Lerp(0.6f, 1.5f, Mathf.Clamp01(clamped * 0.75f));
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.07f * speedScale, 0.16f * speedScale);
        }
    }
}
