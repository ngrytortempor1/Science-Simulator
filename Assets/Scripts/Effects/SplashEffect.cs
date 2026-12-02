using UnityEngine;

namespace PlanetSurvival.Effects
{
    /// <summary>
    /// 注水時のはね・水面波紋エフェクト。水滴と水平リングを組み合わせて着水の手応えを表現する。
    /// </summary>
    public class SplashEffect : VfxEffectBase
    {
        [Header("Sprites & Tuning")]
        [SerializeField] private Texture2D dropletTexture;
        [SerializeField] private Texture2D ringTexture;
        [SerializeField] private float baseDropletRate = 22f;
        [SerializeField] private float baseRingRate = 4f;

        private ParticleSystem m_DropletPs;
        private ParticleSystem m_RingPs;
        private float m_Turbidity = 0.5f;

        /// <summary>水の濁度（0.0〜1.0）に応じて飛沫と波紋の色を更新する。</summary>
        public void SetTurbidity(float turbidity)
        {
            EnsureInitialized();
            m_Turbidity = Mathf.Clamp01(turbidity);
            ApplyColor();
        }

        protected override void BuildEffect()
        {
            Material dropletMat = CreateTrackedParticleMaterial(dropletTexture, additive: false);
            m_DropletPs = VfxRuntimeUtility.CreateChildParticleSystem(
                transform, "PS_SplashDroplets", dropletMat, maxParticles: 40);

            var dMain = m_DropletPs.main;
            dMain.loop = true;
            dMain.duration = 0.8f;
            dMain.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.38f);
            dMain.startSpeed = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            dMain.startSize = new ParticleSystem.MinMaxCurve(0.009f, 0.016f);
            dMain.gravityModifier = 0.95f;
            dMain.simulationSpace = ParticleSystemSimulationSpace.World;
            dMain.startColor = VfxRuntimeUtility.EvaluateWaterColor(m_Turbidity);

            var dEmission = m_DropletPs.emission;
            dEmission.enabled = true;
            dEmission.rateOverTime = baseDropletRate;

            var dShape = m_DropletPs.shape;
            dShape.enabled = true;
            dShape.shapeType = ParticleSystemShapeType.Cone;
            dShape.angle = 52f;
            dShape.radius = 0.015f;
            // 上向き (+Y) に放射してはねる
            dShape.rotation = new Vector3(-90f, 0f, 0f);

            Material ringMat = CreateTrackedParticleMaterial(ringTexture, additive: false);
            m_RingPs = VfxRuntimeUtility.CreateChildParticleSystem(
                transform, "PS_SplashRing", ringMat, maxParticles: 12);

            var rMain = m_RingPs.main;
            rMain.loop = true;
            rMain.duration = 0.8f;
            rMain.startLifetime = 0.45f;
            rMain.startSpeed = 0f;
            rMain.startSize = 0.075f;
            rMain.simulationSpace = ParticleSystemSimulationSpace.World;
            rMain.startColor = VfxRuntimeUtility.EvaluateWaterColor(m_Turbidity);

            var rEmission = m_RingPs.emission;
            rEmission.enabled = true;
            rEmission.rateOverTime = baseRingRate;

            var rSize = m_RingPs.sizeOverLifetime;
            rSize.enabled = true;
            rSize.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, 0.25f, 1f, 1.15f));

            var rColor = m_RingPs.colorOverLifetime;
            rColor.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            rColor.color = grad;

            var rRenderer = m_RingPs.GetComponent<ParticleSystemRenderer>();
            rRenderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        }

        protected override void OnPlay()
        {
            if (m_DropletPs != null && !m_DropletPs.isPlaying) m_DropletPs.Play();
            if (m_RingPs != null && !m_RingPs.isPlaying) m_RingPs.Play();
        }

        protected override void OnStop()
        {
            if (m_DropletPs != null && m_DropletPs.isPlaying)
                m_DropletPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (m_RingPs != null && m_RingPs.isPlaying)
                m_RingPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        protected override void OnIntensityChanged(float intensity)
        {
            float clamped = Mathf.Clamp(intensity, 0f, 2f);
            if (m_DropletPs != null)
            {
                var emission = m_DropletPs.emission;
                emission.rateOverTime = baseDropletRate * clamped;
            }
            if (m_RingPs != null)
            {
                var emission = m_RingPs.emission;
                emission.rateOverTime = baseRingRate * clamped;
            }
        }

        private void ApplyColor()
        {
            Color c = VfxRuntimeUtility.EvaluateWaterColor(m_Turbidity);
            if (m_DropletPs != null)
            {
                var main = m_DropletPs.main;
                main.startColor = c;
            }
            if (m_RingPs != null)
            {
                var main = m_RingPs.main;
                main.startColor = c;
            }
        }
    }
}
