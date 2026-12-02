using UnityEngine;

namespace PlanetSurvival.Core.Interaction
{
    /// <summary>
    /// 容器の傾きを Vector3.Dot で判定して注ぎ出し、SphereCast で受け口を検出して WaterReceiver へ転送する。
    /// </summary>
    [RequireComponent(typeof(WaterContainerState))]
    public class PourableContainer : MonoBehaviour
    {
        [SerializeField] private Transform pourOrigin;
        [SerializeField] private float pourAngleThresholdDeg = 55f;
        [SerializeField] private float maxPourRatePerSec = 0.35f;
        [SerializeField] private float pourCastRadius = 0.045f;
        [SerializeField] private float pourCastDistance = 0.60f;
        [SerializeField] private LayerMask receiverLayerMask = ~0;
        [SerializeField] private ParticleSystem pourParticles;

        private WaterContainerState containerState;

        /// <summary>現在注いでいる（傾き閾値を超え、かつ液体が残っている）か。</summary>
        public bool IsPouring { get; private set; }

        private void Awake()
        {
            containerState = GetComponent<WaterContainerState>();
            if (pourOrigin == null) pourOrigin = transform;
        }

        private void Update()
        {
            TryPourTick(Time.deltaTime);
        }

        private void OnDisable()
        {
            IsPouring = false;
            StopPourParticles();
        }

        /// <summary>
        /// 1 フレーム分の注ぎ処理を実行する。傾きが浅い、または液体が無い場合は何もしない。
        /// </summary>
        /// <param name="deltaTime">経過時間（秒）。</param>
        public void TryPourTick(float deltaTime)
        {
            if (containerState == null) containerState = GetComponent<WaterContainerState>();
            if (containerState == null) return;

            if (deltaTime <= 0f) deltaTime = Time.deltaTime;

            float upDot = Vector3.Dot(transform.up, Vector3.up);
            float thresholdCos = Mathf.Cos(pourAngleThresholdDeg * Mathf.Deg2Rad);
            IsPouring = containerState.waterAmount > 0.005f && upDot < thresholdCos;

            if (!IsPouring)
            {
                StopPourParticles();
                return;
            }

            UpdatePourParticles();

            float flow01 = Mathf.Clamp01(Mathf.InverseLerp(thresholdCos, -1f, upDot));
            float rate = maxPourRatePerSec * Mathf.Max(0.15f, flow01);
            float delta = Mathf.Min(containerState.waterAmount, rate * deltaTime);
            if (delta <= 0f) return;

            var receiver = FindReceiver();
            if (receiver == null || !receiver.CanReceive()) return;

            float turbidity = containerState.turbidity;
            containerState.RemoveWater(delta);
            receiver.ReceiveWater(delta, turbidity);
        }

        private WaterReceiver FindReceiver()
        {
            var origin = pourOrigin != null ? pourOrigin : transform;
            if (!Physics.SphereCast(origin.position, pourCastRadius, Vector3.down, out RaycastHit hit,
                    pourCastDistance, receiverLayerMask, QueryTriggerInteraction.Collide))
            {
                return null;
            }

            var receiver = hit.collider != null ? hit.collider.GetComponentInParent<WaterReceiver>() : null;
            if (receiver == null) return null;

            var receiverTransform = receiver.transform;
            if (receiverTransform.IsChildOf(transform) || transform.IsChildOf(receiverTransform)) return null;

            return receiver;
        }

        private void UpdatePourParticles()
        {
            if (pourParticles == null) return;

            var main = pourParticles.main;
            main.startColor = containerState.GetCurrentLiquidColor();

            if (!pourParticles.isPlaying) pourParticles.Play();
        }

        private void StopPourParticles()
        {
            if (pourParticles != null && pourParticles.isPlaying) pourParticles.Stop();
        }
    }
}
