using UnityEngine;

namespace PlanetSurvival.Effects
{
    /// <summary>
    /// 蒸留時の湯気（水蒸気）エフェクト。フラスコ上部や冷却管入口付近から立ち昇る。
    /// </summary>
    public class SteamEffect : VfxEffectBase
    {
        [Header("Sprite & Tuning")]
        [SerializeField] private Texture2D steamPuffTexture;
        [SerializeField] private float baseEmissionRate = 10f;
        [SerializeField] private Color normalSteamColor = new Color(0.92f, 0.96f, 1.00f, 0.48f);
        [SerializeField] private Color overheatSteamColor = new Color(1.00f, 0.82f, 0.72f, 0.62f);

        private ParticleSystem m_SteamPs;

        protected override void BuildEffect()
        {
            Material mat = CreateTrackedParticleMaterial(steamPuffTexture, additive: false);
            m_SteamPs = VfxRuntimeUtility.CreateChildParticleSystem(
                transform, "PS_Steam", mat, maxParticles: 30);

            var main = m_SteamPs.main;
            main.loop = true;
            main.duration = 1.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.11f, 0.19f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.055f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.02f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = normalSteamColor;

            var emission = m_SteamPs.emission;
            emission.enabled = true;
            emission.rateOverTime = baseEmissionRate;

            var shape = m_SteamPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.022f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var sizeOverLifetime = m_SteamPs.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 1.55f));

            var colorOverLifetime = m_SteamPs.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.65f, 0.22f),
                    new GradientAlphaKey(0.35f, 0.70f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = grad;
        }

        protected override void OnPlay()
        {
            if (m_SteamPs != null && !m_SteamPs.isPlaying)
                m_SteamPs.Play();
        }

        protected override void OnStop()
        {
            if (m_SteamPs != null && m_SteamPs.isPlaying)
                m_SteamPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        protected override void OnIntensityChanged(float intensity)
        {
            if (m_SteamPs == null) return;
            float clamped = Mathf.Clamp(intensity, 0f, 2f);

            var emission = m_SteamPs.emission;
            emission.rateOverTime = baseEmissionRate * clamped;

            var main = m_SteamPs.main;
            float speedScale = Mathf.Lerp(0.7f, 1.45f, Mathf.Clamp01(clamped * 0.75f));
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.11f * speedScale, 0.19f * speedScale);

            // 強度 1.0 超（突沸ブースト等）では少し暖色寄りに変化させて警告を補完
            float overheatT = Mathf.Clamp01(clamped - 1f);
            main.startColor = Color.Lerp(normalSteamColor, overheatSteamColor, overheatT);
        }
    }
}
