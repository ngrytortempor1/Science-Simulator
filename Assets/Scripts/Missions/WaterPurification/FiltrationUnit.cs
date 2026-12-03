using System;
using PlanetSurvival.Core.Interaction;
using PlanetSurvival.Core.UI;
using PlanetSurvival.Feedback;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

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
        float m_NextRejectLogTime;
        bool m_LoggedFirstReceive;

        /// <summary>受けビーカーの自動解決に使うオブジェクト名（SceneBuilder の生成名と一致）。</summary>
        const string k_ReceivingBeakerName = "Beaker_Filtration";

        /// <summary>下部滴下ノズルの子オブジェクト名（SceneBuilder の生成名と一致）。</summary>
        const string k_DripNozzleName = "DripNozzle";

        /// <summary>3 層すべてが正しい順序で装着されているか。</summary>
        public bool IsFilterReady =>
            clothSocket != null && sandSocket != null && gravelSocket != null &&
            clothSocket.hasSelection && sandSocket.hasSelection && gravelSocket.hasSelection;

        /// <summary>受けビーカーの水量が目標値（0.50）に達した時に 1 回だけ発火する。</summary>
        public event Action OnFiltrationTargetReached;

        /// <summary>ろ過筒へ水が通った（滴下が始まった）時に発火する。</summary>
        public event Action OnWaterFiltered;

        bool m_TargetReached;

        void Awake()
        {
            ResolveRuntimeReferences();
        }

        /// <summary>
        /// シーン側の参照が null のときの実行時フォールバック配線
        /// （MissionManager / MissionConsoleUI の既存フォールバックと同じ方針）。
        /// 発動時は Player.log で判別できるよう Debug.LogWarning を出す。
        /// </summary>
        void ResolveRuntimeReferences()
        {
            if (topWaterReceiver == null)
            {
                var receivers = GetComponentsInChildren<WaterReceiver>(true);
                for (int i = 0; i < receivers.Length; i++)
                {
                    if (receivers[i] == null) continue;

                    topWaterReceiver = receivers[i];
                    Debug.LogWarning("[FiltrationUnit] topWaterReceiver が未配線のため、子の WaterReceiver '" +
                                     receivers[i].name + "' を実行時に採用しました。", this);
                    break;
                }

                if (topWaterReceiver == null)
                {
                    Debug.LogWarning("[FiltrationUnit] topWaterReceiver が見つかりません（子に WaterReceiver がありません）。" +
                                     "上部からの注水は受け取れません。", this);
                }
            }

            if (receivingBeaker == null)
            {
                var containers = FindObjectsByType<WaterContainerState>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < containers.Length; i++)
                {
                    if (containers[i] == null) continue;
                    if (!string.Equals(containers[i].gameObject.name, k_ReceivingBeakerName)) continue;

                    receivingBeaker = containers[i];
                    Debug.LogWarning("[FiltrationUnit] receivingBeaker が未配線のため、シーン内の '" +
                                     k_ReceivingBeakerName + "' を実行時に採用しました。", this);
                    break;
                }

                if (receivingBeaker == null)
                {
                    Debug.LogWarning("[FiltrationUnit] receivingBeaker が見つかりません（'" + k_ReceivingBeakerName +
                                     "' がシーンにありません）。ろ過水はビーカーへ渡りません。", this);
                }
            }

            if (dripNozzle == null)
            {
                dripNozzle = FindDescendant(transform, k_DripNozzleName);

                if (dripNozzle != null)
                {
                    Debug.LogWarning("[FiltrationUnit] dripNozzle が未配線のため、子の '" + k_DripNozzleName +
                                     "' を実行時に採用しました。", this);
                }
                else
                {
                    Debug.LogWarning("[FiltrationUnit] dripNozzle が見つかりません（子に '" + k_DripNozzleName +
                                     "' がありません）。受けビーカーは配線済みフィールドと距離判定のみで解決します。", this);
                }
            }
        }

        static Transform FindDescendant(Transform root, string name)
        {
            if (root == null) return null;
            if (string.Equals(root.name, name, StringComparison.Ordinal)) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDescendant(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
        }

        void OnEnable()
        {
            if (topWaterReceiver != null)
                topWaterReceiver.OnWaterReceived += OnTopWaterReceived;
            else
                Debug.LogWarning("[FiltrationUnit] topWaterReceiver が null のため OnWaterReceived を購読できません。" +
                                 "受け口に届いた水はそのまま失われます。", this);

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
                LogRejection("IsFilterReady=false（3層ソケットの hasSelection が揃っていない）");
                ShowHint("ろ過装置", "先に3層を組み立てよう！");
                return;
            }

            var beaker = ResolveReceivingBeaker();
            if (beaker == null)
            {
                LogRejection("ResolveReceivingBeaker=null（ノズル下にビーカーが無く、" +
                             "receivingBeaker もノズルから " + k_AssignedBeakerFallbackDistance + "m 以内にない）");
                ShowHint("ろ過装置", "下にビーカーを置こう！");
                return;
            }

            float outputTurbidity = Mathf.Clamp(inputTurbidity * k_TurbidityMultiplier, k_MinOutputTurbidity, k_MaxOutputTurbidity);
            beaker.AddWater(amount * k_TransferRatio, outputTurbidity);

            if (!m_LoggedFirstReceive)
            {
                m_LoggedFirstReceive = true;
                Debug.Log("[FiltrationUnit] 注水受け入れ: amount=" + amount.ToString("F3") +
                          " beaker=" + beaker.waterAmount.ToString("F3"), this);
            }

            StartDripParticles();
            if (OnWaterFiltered != null)
                OnWaterFiltered();
            CheckTargetReached(beaker);
        }

        /// <summary>
        /// 注水の棄却理由を 1 秒間引きで警告ログに出す（受け側で無言で水が消える問題の切り分け用）。
        /// </summary>
        void LogRejection(string reason)
        {
            if (Time.unscaledTime < m_NextRejectLogTime)
                return;

            m_NextRejectLogTime = Time.unscaledTime + 1f;
            Debug.LogWarning("[FiltrationUnit] 注水を棄却: " + reason, this);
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
            // 順序・層種別違いは失敗操作として clog_error（InteractionSoundType.Failure）を鳴らす。
            // 鳴らすのは見た目で「入れようとした」と分かるアイテム付きの試行に限る
            // （item が null の空振りまで鳴らすとホバー中の毎フレーム再生になりうるため）。
            if (item != null)
                PlayFailureCue(item.transform.position);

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

        /// <summary>
        /// 無効な層の装着を試した時に、失敗 SE（clog_error）と失敗ハプティクスを再生する。
        /// </summary>
        void PlayFailureCue(Vector3 position)
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            var grab = FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None);
            var controller = HapticAudioFeedbackService.ResolveControllerFromInteractable(grab.Length > 0 ? grab[0] : null);
            feedback.PlayInteractionCue(InteractionSoundType.Failure, SurfaceMaterialType.Plastic, position, controller);
        }
    }
}
