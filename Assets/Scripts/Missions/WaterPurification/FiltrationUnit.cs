using System;
using PlanetSurvival.Core.Interaction;
using PlanetSurvival.Core.UI;
using UnityEngine;

namespace PlanetSurvival.Missions.WaterPurification
{
    /// <summary>
    /// ろ過装置。3 層ソケットの完成監視、上部からの注水受け入れ、濁度低減（×0.25）と
    /// 下部ノズルから受けビーカーへの滴下転送を担う。
    /// </summary>
    public class FiltrationUnit : MonoBehaviour
    {
        const float k_TurbidityMultiplier = 0.25f;
        const float k_MinOutputTurbidity = 0.18f;
        const float k_MaxOutputTurbidity = 0.30f;
        const float k_TransferRatio = 0.95f;
        const float k_TargetWaterAmount = 0.50f;
        const float k_DripPlaySeconds = 0.4f;
        const float k_HintSeconds = 2.5f;
        const float k_DripProbeRadius = 0.045f;
        const float k_DripProbeDistance = 0.60f;
        const float k_AssignedBeakerFallbackDistance = 0.30f;

        [SerializeField] FilterLayerSocket clothSocket = null;
        [SerializeField] FilterLayerSocket sandSocket = null;
        [SerializeField] FilterLayerSocket gravelSocket = null;
        [SerializeField] WaterReceiver topWaterReceiver = null;
        [SerializeField] WaterContainerState receivingBeaker = null;
        [SerializeField] Transform dripNozzle = null;
        [SerializeField] ParticleSystem dripParticles = null;
        [SerializeField] ProximityPromptUI promptUI = null;
        [SerializeField] LayerMask receiverLayerMask = ~0;

        readonly RaycastHit[] m_HitBuffer = new RaycastHit[8];

        float m_DripTimer;

        /// <summary>3 層すべてが正しい順序で装着されているか。</summary>
        public bool IsFilterReady =>
            clothSocket != null && sandSocket != null && gravelSocket != null &&
            clothSocket.hasSelection && sandSocket.hasSelection && gravelSocket.hasSelection;

        /// <summary>受けビーカーの水量が目標値（0.50）に達した時に 1 回だけ発火する。</summary>
        public event Action OnFiltrationTargetReached;

        bool m_TargetReached;

        void OnEnable()
        {
            if (topWaterReceiver != null)
                topWaterReceiver.OnWaterReceived += OnTopWaterReceived;

            SubscribeSocket(clothSocket);
            SubscribeSocket(sandSocket);
            SubscribeSocket(gravelSocket);
        }

        void OnDisable()
        {
            if (topWaterReceiver != null)
                topWaterReceiver.OnWaterReceived -= OnTopWaterReceived;

            UnsubscribeSocket(clothSocket);
            UnsubscribeSocket(sandSocket);
            UnsubscribeSocket(gravelSocket);
        }

        void Update()
        {
            UpdateDripParticles();
            CheckTargetReached(receivingBeaker);
        }

        /// <summary>
        /// ろ過筒上部の <see cref="WaterReceiver"/> から受け取った水を 3 層に通し、
        /// 濁度を ×0.25（Clamp 0.18〜0.30）に低減して受けビーカーへ転送する。
        /// </summary>
        /// <param name="amount">受け取った水量（0.0〜1.0）。</param>
        /// <param name="inputTurbidity">受け取った水の濁度（泥水 = 1.0）。</param>
        public void OnTopWaterReceived(float amount, float inputTurbidity)
        {
            if (amount <= 0f)
                return;

            if (!IsFilterReady)
            {
                ShowHint("ろ過装置", "先に3層を組み立てよう！");
                return;
            }

            var beaker = ResolveReceivingBeaker();
            if (beaker == null)
            {
                ShowHint("ろ過装置", "下にビーカーを置こう！");
                return;
            }

            float outputTurbidity = Mathf.Clamp(inputTurbidity * k_TurbidityMultiplier, k_MinOutputTurbidity, k_MaxOutputTurbidity);
            beaker.AddWater(amount * k_TransferRatio, outputTurbidity);
            StartDripParticles();
            CheckTargetReached(beaker);
        }

        /// <summary>
        /// タイマー・パーティクル・目標到達フラグを初期化する（ミッションリセット時）。
        /// </summary>
        public void ResetUnit()
        {
            m_TargetReached = false;
            m_DripTimer = 0f;

            if (dripParticles != null)
                dripParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void SubscribeSocket(FilterLayerSocket socket)
        {
            if (socket != null)
                socket.OnInvalidLayerAttempted += HandleInvalidLayerAttempted;
        }

        void UnsubscribeSocket(FilterLayerSocket socket)
        {
            if (socket != null)
                socket.OnInvalidLayerAttempted -= HandleInvalidLayerAttempted;
        }

        void HandleInvalidLayerAttempted(FilterLayerItem item)
        {
            var socket = FindSocketForHint(item);
            if (socket == null)
            {
                ShowHint("ろ過装置", "下から 布 → 砂 → 小石 の順にはめよう！");
                return;
            }

            if (socket.prerequisiteSocket != null && !socket.prerequisiteSocket.hasSelection)
            {
                ShowHint("ろ過装置", $"まずは『{LayerDisplayName(socket.prerequisiteSocket.requiredLayer)}』からはめよう！");
                return;
            }

            ShowHint("ろ過装置", $"ここには『{LayerDisplayName(socket.requiredLayer)}』をはめよう！");
        }

        FilterLayerSocket FindSocketForHint(FilterLayerItem item)
        {
            if (item != null)
            {
                if (item.layerType == FilterLayerType.Cloth)
                    return clothSocket;
                if (item.layerType == FilterLayerType.Sand)
                    return sandSocket;
                return gravelSocket;
            }

            if (clothSocket != null && !clothSocket.hasSelection)
                return clothSocket;
            if (sandSocket != null && !sandSocket.hasSelection)
                return sandSocket;
            return gravelSocket;
        }

        static string LayerDisplayName(FilterLayerType layerType)
        {
            switch (layerType)
            {
                case FilterLayerType.Cloth:
                    return "布";
                case FilterLayerType.Sand:
                    return "砂";
                default:
                    return "小石";
            }
        }

        WaterContainerState ResolveReceivingBeaker()
        {
            if (dripNozzle != null)
            {
                int count = Physics.SphereCastNonAlloc(
                    dripNozzle.position,
                    k_DripProbeRadius,
                    Vector3.down,
                    m_HitBuffer,
                    k_DripProbeDistance,
                    receiverLayerMask,
                    QueryTriggerInteraction.Collide);

                for (int i = 0; i < count; i++)
                {
                    var hit = m_HitBuffer[i];
                    if (hit.collider == null)
                        continue;

                    var container = hit.collider.GetComponentInParent<WaterContainerState>();
                    if (container != null)
                        return container;
                }
            }

            if (receivingBeaker == null)
                return null;

            if (dripNozzle != null &&
                Vector3.Distance(receivingBeaker.transform.position, dripNozzle.position) > k_AssignedBeakerFallbackDistance)
                return null;

            return receivingBeaker;
        }

        void StartDripParticles()
        {
            m_DripTimer = k_DripPlaySeconds;

            if (dripParticles != null && !dripParticles.isPlaying)
                dripParticles.Play();
        }

        void UpdateDripParticles()
        {
            if (m_DripTimer <= 0f)
                return;

            m_DripTimer -= Time.deltaTime;
            if (m_DripTimer > 0f)
                return;

            m_DripTimer = 0f;
            if (dripParticles != null)
                dripParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void CheckTargetReached(WaterContainerState beaker)
        {
            if (m_TargetReached || beaker == null)
                return;

            if (beaker.waterAmount < k_TargetWaterAmount)
                return;

            m_TargetReached = true;
            OnFiltrationTargetReached?.Invoke();
        }

        void ShowHint(string title, string body)
        {
            if (promptUI != null)
                promptUI.ShowTemporaryHint(title, body, k_HintSeconds);
        }
    }
}
