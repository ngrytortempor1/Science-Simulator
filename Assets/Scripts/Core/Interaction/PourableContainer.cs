using System;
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

        // 全ヒット走査用の作業バッファ（毎フレームのアロケーションを避けるため使い回す）
        private static readonly RaycastHit[] s_CastHits = new RaycastHit[16];
        private static readonly Collider[] s_OverlapHits = new Collider[16];

        // 注ぎ状態イベントの発火間引き（計画 §4.2 / C-2 の最小改変。既存ロジックには影響しない）
        private const float PourStateTiltStep = 0.05f;
        private bool hasReportedPourState;
        private bool lastReportedPouring;
        private float lastReportedTiltRate = -1f;

        /// <summary>現在注いでいる（傾き閾値を超え、かつ液体が残っている）か。</summary>
        public bool IsPouring { get; private set; }

        /// <summary>
        /// 注ぎ状態の変化時 (isPouring, tiltRate)。
        /// tiltRate は <c>Clamp01(InverseLerp(thresholdCos, -1f, upDot))</c>（注ぎ流量係数と同じ式）で、
        /// 毎フレームではなく bool の変化時と傾き 0.05 刻みの変化時にのみ発火する。
        /// </summary>
        public event Action<bool, float> OnPourStateChanged;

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
            NotifyPourStateChanged(0f);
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

            float flow01 = IsPouring ? Mathf.Clamp01(Mathf.InverseLerp(thresholdCos, -1f, upDot)) : 0f;
            NotifyPourStateChanged(flow01);

            if (!IsPouring)
            {
                StopPourParticles();
                return;
            }

            UpdatePourParticles();

            float rate = maxPourRatePerSec * Mathf.Max(0.15f, flow01);
            float delta = Mathf.Min(containerState.waterAmount, rate * deltaTime);
            if (delta <= 0f) return;

            var receiver = FindReceiver();
            if (receiver == null || !receiver.CanReceive()) return;

            float turbidity = containerState.turbidity;
            containerState.RemoveWater(delta);
            receiver.ReceiveWater(delta, turbidity);
        }

        /// <summary>
        /// 注ぎ状態の変化を購読者へ通知する（bool 変化時と傾き 0.05 刻みの変化時のみ）。
        /// </summary>
        /// <param name="tiltRate">傾き率（0.0〜1.0）。</param>
        private void NotifyPourStateChanged(float tiltRate)
        {
            if (OnPourStateChanged == null) return;

            float clamped = Mathf.Clamp01(tiltRate);

            if (hasReportedPourState && lastReportedPouring == IsPouring)
            {
                if (!IsPouring) return;
                if (Mathf.Abs(clamped - lastReportedTiltRate) < PourStateTiltStep) return;
            }

            hasReportedPourState = true;
            lastReportedPouring = IsPouring;
            lastReportedTiltRate = clamped;

            OnPourStateChanged(IsPouring, clamped);
        }

        /// <summary>
        /// 注ぎ口の真下から受け口を探す。ヒットは距離順に全件走査し、
        /// 最初に <see cref="WaterReceiver"/> へ解決できたものを採用する（1 件目が資材やソケットでも不発にしない）。
        /// 続けて、注ぎ口が受け口球に触れている（SphereCast の開始重なりで検出されない）ケースを
        /// 同じ半径の重なり判定で拾う。半径・距離・流量などの数値は変更しない。
        /// </summary>
        private WaterReceiver FindReceiver()
        {
            var origin = pourOrigin != null ? pourOrigin : transform;

            int count = Physics.SphereCastNonAlloc(origin.position, pourCastRadius, Vector3.down, s_CastHits,
                pourCastDistance, receiverLayerMask, QueryTriggerInteraction.Collide);

            SortHitsByDistance(count);

            for (int i = 0; i < count; i++)
            {
                var hit = s_CastHits[i];
                if (hit.collider == null) continue;

                var receiver = ResolveReceiver(hit.collider);
                if (receiver != null) return receiver;
            }

            // SphereCast は「開始位置で球が重なっているコライダ」を返さないため、
            // 注ぎ口が受け口に触れているフレームはここで拾う。
            int overlapCount = Physics.OverlapSphereNonAlloc(origin.position, pourCastRadius, s_OverlapHits,
                receiverLayerMask, QueryTriggerInteraction.Collide);

            for (int i = 0; i < overlapCount; i++)
            {
                var collider = s_OverlapHits[i];
                if (collider == null) continue;

                var receiver = ResolveReceiver(collider);
                if (receiver != null) return receiver;
            }

            return null;
        }

        /// <summary>コライダから受け口を解決する。自分自身・親子関係にある相手は除外する。</summary>
        private WaterReceiver ResolveReceiver(Collider collider)
        {
            if (collider == null) return null;

            var receiver = collider.GetComponentInParent<WaterReceiver>();
            if (receiver == null) return null;

            var receiverTransform = receiver.transform;
            if (receiverTransform.IsChildOf(transform) || transform.IsChildOf(receiverTransform)) return null;

            return receiver;
        }

        /// <summary>SphereCastNonAlloc の結果を距離の昇順に並べ替える（件数は最大 16 件）。</summary>
        private static void SortHitsByDistance(int count)
        {
            for (int i = 1; i < count; i++)
            {
                RaycastHit current = s_CastHits[i];
                float currentDistance = current.distance;
                int j = i - 1;

                while (j >= 0 && s_CastHits[j].distance > currentDistance)
                {
                    s_CastHits[j + 1] = s_CastHits[j];
                    j--;
                }

                s_CastHits[j + 1] = current;
            }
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
