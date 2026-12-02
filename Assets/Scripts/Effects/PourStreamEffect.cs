using UnityEngine;

namespace PlanetSurvival.Effects
{
    /// <summary>
    /// 注ぎの水流エフェクト。濁度（0.0=純水 〜 1.0=泥水）に応じて水流色を変化させる。
    /// PourableContainer の注ぎ口や、ろ過筒・冷却管の滴下ノズルに配置して使用する。
    /// </summary>
    public class PourStreamEffect : VfxEffectBase
    {
        [Header("Sprite & Tuning")]
        [SerializeField] private Texture2D dropletTexture;
        [SerializeField] private float baseEmissionRate = 32f;
        [SerializeField] private float particleSize = 0.018f;
        [SerializeField] private float streamSpeed = 0.25f;

        private ParticleSystem m_StreamPs;
        private float m_Turbidity = 1f;

        /// <summary>現在の濁度（0.0〜1.0）。</summary>
        public float CurrentTurbidity => m_Turbidity;

        /// <summary>
        /// 水の濁度（0.0=透明な純水 〜 1.0=濃い泥水）を設定し、水流色を更新する。
        /// </summary>
        public void SetTurbidity(float turbidity)
        {
            EnsureInitialized();
            m_Turbidity = Mathf.Clamp01(turbidity);
            ApplyColor();
        }

        protected override void BuildEffect()
        {
            Material mat = CreateTrackedParticleMaterial(dropletTexture, additive: false);
            m_StreamPs = VfxRuntimeUtility.CreateChildParticleSystem(
                transform, "PS_PourStream", mat, maxParticles: 60);

            var main = m_StreamPs.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(streamSpeed * 0.8f, streamSpeed * 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(particleSize * 0.8f, particleSize * 1.25f);
            main.gravityModifier = 0.90f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = VfxRuntimeUtility.EvaluateWaterColor(m_Turbidity);

            var emission = m_StreamPs.emission;
            emission.enabled = true;
            emission.rateOverTime = baseEmissionRate;

            var shape = m_StreamPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 6f;
            shape.radius = 0.008f;
            // 下向き (-Y) へ流下させる
            shape.rotation = new Vector3(90f, 0f, 0f);

            var sizeOverLifetime = m_StreamPs.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.Linear(0f, 1f, 1f, 0.45f));

            var psRenderer = m_StreamPs.GetComponent<ParticleSystemRenderer>();
            psRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            psRenderer.velocityScale = 0.05f;
            psRenderer.lengthScale = 2.2f;
        }

        protected override void OnPlay()
        {
            if (m_StreamPs != null && !m_StreamPs.isPlaying)
                m_StreamPs.Play();
        }

        protected override void OnStop()
        {
            if (m_StreamPs != null && m_StreamPs.isPlaying)
                m_StreamPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        protected override void OnIntensityChanged(float intensity)
        {
            if (m_StreamPs == null) return;
            float clamped = Mathf.Clamp(intensity, 0f, 2f);

            var emission = m_StreamPs.emission;
            emission.rateOverTime = baseEmissionRate * clamped;

            var main = m_StreamPs.main;
            float sizeScale = Mathf.Lerp(0.65f, 1.15f, Mathf.Clamp01(clamped));
            main.startSize = new ParticleSystem.MinMaxCurve(
                particleSize * 0.8f * sizeScale,
                particleSize * 1.25f * sizeScale);
        }

        private void ApplyColor()
        {
            if (m_StreamPs == null) return;
            var main = m_StreamPs.main;
            main.startColor = VfxRuntimeUtility.EvaluateWaterColor(m_Turbidity);
        }
    }
}
