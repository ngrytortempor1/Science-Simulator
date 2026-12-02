using System;
using System.Collections;
using PlanetSurvival.Core.Interaction;
using UnityEngine;

namespace PlanetSurvival.Missions.Chemical
{
    /// <summary>
    /// 密閉型ドラフトチャンバーの制御。危険反応時に防護シャッターを降下（前面アクリルをローカル Y 軸スライド）し、
    /// 赤色回転灯を点滅・回転させる。強制排気＆洗浄ボタンで 2.0 秒かけて排気（VFX 減衰は購読側が実施）→
    /// ビーカー洗浄 → 安全状態復帰、の順に処理する。
    /// SE・ハプティクスは本クラスから直接呼ばず、<see cref="OnAlarmStarted"/> / <see cref="OnExhaustStarted"/> 等の
    /// イベントを Feedback 層（W6）が購読して再生する。
    /// </summary>
    public class DraftChamberController : MonoBehaviour
    {
        /// <summary>強制排気に要する秒数（設計 2-5 の 2.0 秒）。</summary>
        public const float ExhaustDurationSeconds = 2.0f;

        /// <summary>シャッターの子オブジェクト名（SceneBuilder の必須子名・§3.3）。</summary>
        public const string ShutterObjectName = "ChamberWindow_Shutter";

        const float k_LampRotationDegPerSec = 180f;
        const float k_LampBlinkHz = 2.5f;
        const float k_LampMinIntensityFactor = 0.15f;

        static readonly int k_EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly Color k_WarningColor = new Color(1f, 0.11f, 0.08f, 1f);
        static readonly Color k_SafeColor = new Color(0.22f, 0.85f, 0.36f, 1f);

        [SerializeField] ReactionBeaker reactionBeaker = null;
        [SerializeField] PressableVRButton exhaustButton = null;

        [Header("防護シャッター（可動アクリル）")]
        [SerializeField] Transform shutter = null;
        [SerializeField] float shutterClosedOffsetY = -0.35f;
        [SerializeField] float shutterSlideSeconds = 0.35f;

        [Header("警告灯・安全灯")]
        [SerializeField] Transform warningLampRotator = null;
        [SerializeField] Light warningLampLight = null;
        [SerializeField] Renderer warningLampRenderer = null;
        [SerializeField] Light safeLampLight = null;
        [SerializeField] float warningLampIntensity = 1.2f;
        [SerializeField] float safeLampIntensity = 0.9f;

        Vector3 m_ShutterOpenLocalPosition;
        bool m_ShutterPoseCaptured;
        bool m_ShutterShouldBeClosed;
        Coroutine m_ShutterRoutine;
        Coroutine m_ExhaustRoutine;
        Material m_LampMaterial;
        ChemicalReactionData m_ActiveReaction;
        float m_LampPhase;
        bool m_WarningLampOn;

        /// <summary>危険反応の表示中（排気未了）か。</summary>
        public bool IsDangerActive { get; private set; }

        /// <summary>強制排気の実行中か。</summary>
        public bool IsExhausting => m_ExhaustRoutine != null;

        /// <summary>反応は確定したが排気＆洗浄がまだか（<see cref="StartExhaust"/> を受け付けられる状態）。</summary>
        public bool HasPendingReaction => m_ActiveReaction != null;

        /// <summary>危険反応を検知した時（警告アラーム SE・両手ハプティクスの再生要求）。</summary>
        public event Action<ChemicalReactionData> OnAlarmStarted;

        /// <summary>警告状態が解除された時（排気完了またはリセット）。</summary>
        public event Action OnAlarmStopped;

        /// <summary>強制排気を開始した時 (排気秒数)。VFX 強度の 1.0 → 0.0 減衰は購読側が行う。</summary>
        public event Action<float> OnExhaustStarted;

        /// <summary>排気＆洗浄が完了した時（危険データ記録カウント +1 のトリガ）。</summary>
        public event Action<ChemicalReactionData> OnExhaustCompleted;

        void Awake()
        {
            ResolveReferences();
            CaptureShutterPose();
        }

        void OnEnable()
        {
            ResolveReferences();

            if (reactionBeaker != null) reactionBeaker.OnReactionTriggered += HandleReactionTriggered;
            if (exhaustButton != null) exhaustButton.OnPressed += StartExhaust;

            // 無効化中に状態が変わっていた場合に備え、シャッターを現在の目標位置へ合わせる。
            SetShutterClosed(m_ShutterShouldBeClosed, true);
        }

        void OnDisable()
        {
            if (reactionBeaker != null) reactionBeaker.OnReactionTriggered -= HandleReactionTriggered;
            if (exhaustButton != null) exhaustButton.OnPressed -= StartExhaust;

            StopAllCoroutines();
            m_ShutterRoutine = null;
            m_ExhaustRoutine = null;
        }

        void OnDestroy()
        {
            if (m_LampMaterial != null) Destroy(m_LampMaterial);
            m_LampMaterial = null;
        }

        void Update()
        {
            UpdateWarningLamp(Time.deltaTime);
        }

        /// <summary>
        /// 強制排気＆洗浄を開始する（排気ボタン OnPressed から接続）。
        /// 反応確定前・排気実行中は何もしない。
        /// </summary>
        public void StartExhaust()
        {
            if (m_ActiveReaction == null || IsExhausting) return;

            m_ExhaustRoutine = StartCoroutine(RunExhaust(m_ActiveReaction));
        }

        /// <summary>
        /// チャンバーを初期状態（シャッター開放・ランプ消灯・ビーカー洗浄）へ戻す（ミッションリセット用）。
        /// </summary>
        public void ResetChamber()
        {
            StopAllCoroutines();
            m_ShutterRoutine = null;
            m_ExhaustRoutine = null;
            IsDangerActive = false;
            m_ActiveReaction = null;
            m_LampPhase = 0f;

            SetWarningLamp(false);
            SetSafeLamp(false);
            SetShutterClosed(false, true);

            if (reactionBeaker != null) reactionBeaker.ClearAndWash();
        }

        void HandleReactionTriggered(ChemicalReactionData reaction)
        {
            if (reaction == null) return;

            m_ActiveReaction = reaction;

            if (reaction.isDangerous)
            {
                IsDangerActive = true;
                SetSafeLamp(false);
                SetWarningLamp(true);
                SetShutterClosed(true, false);

                if (OnAlarmStarted != null) OnAlarmStarted(reaction);
                Debug.Log($"[DraftChamberController] 危険反応を検知: {reaction.reactionName}（強制排気が必要）", this);
                return;
            }

            // 安全反応（組 3）: 赤ランプは点灯させず、緑ランプのみ点ける。
            IsDangerActive = false;
            SetWarningLamp(false);
            SetSafeLamp(true);
            Debug.Log($"[DraftChamberController] 安全反応: {reaction.reactionName}（排気＆洗浄で記録）", this);
        }

        IEnumerator RunExhaust(ChemicalReactionData reaction)
        {
            if (OnExhaustStarted != null) OnExhaustStarted(ExhaustDurationSeconds);

            float elapsed = 0f;
            while (elapsed < ExhaustDurationSeconds)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            bool wasDanger = IsDangerActive;

            if (reactionBeaker != null) reactionBeaker.ClearAndWash();

            IsDangerActive = false;
            SetWarningLamp(false);
            SetSafeLamp(false);
            SetShutterClosed(false, false);

            m_ActiveReaction = null;
            m_ExhaustRoutine = null;

            if (wasDanger && OnAlarmStopped != null) OnAlarmStopped();
            if (OnExhaustCompleted != null) OnExhaustCompleted(reaction);
        }

        void SetShutterClosed(bool closed, bool instant)
        {
            m_ShutterShouldBeClosed = closed;
            if (shutter == null) return;

            if (m_ShutterRoutine != null)
            {
                StopCoroutine(m_ShutterRoutine);
                m_ShutterRoutine = null;
            }

            var targetPosition = m_ShutterOpenLocalPosition + new Vector3(0f, closed ? shutterClosedOffsetY : 0f, 0f);

            if (instant || shutterSlideSeconds <= 0f)
            {
                shutter.localPosition = targetPosition;
                return;
            }

            m_ShutterRoutine = StartCoroutine(SlideShutter(shutter.localPosition, targetPosition));
        }

        IEnumerator SlideShutter(Vector3 from, Vector3 to)
        {
            float elapsed = 0f;
            while (elapsed < shutterSlideSeconds)
            {
                elapsed += Time.deltaTime;
                shutter.localPosition = Vector3.Lerp(from, to, Mathf.Clamp01(elapsed / shutterSlideSeconds));
                yield return null;
            }

            shutter.localPosition = to;
            m_ShutterRoutine = null;
        }

        void SetWarningLamp(bool on)
        {
            m_WarningLampOn = on;
            m_LampPhase = 0f;

            if (warningLampLight != null)
            {
                warningLampLight.color = k_WarningColor;
                warningLampLight.enabled = on;
                warningLampLight.intensity = on ? warningLampIntensity : 0f;
            }

            if (!on) SetLampEmission(Color.black);
        }

        void SetSafeLamp(bool on)
        {
            if (safeLampLight == null) return;

            safeLampLight.color = k_SafeColor;
            safeLampLight.enabled = on;
            safeLampLight.intensity = on ? safeLampIntensity : 0f;
        }

        void UpdateWarningLamp(float deltaTime)
        {
            if (!m_WarningLampOn) return;

            if (warningLampRotator != null)
            {
                warningLampRotator.Rotate(0f, k_LampRotationDegPerSec * deltaTime, 0f, Space.Self);
            }

            m_LampPhase += deltaTime * k_LampBlinkHz;
            if (m_LampPhase > 1f) m_LampPhase -= Mathf.Floor(m_LampPhase);

            float blink = Mathf.Lerp(k_LampMinIntensityFactor, 1f, Mathf.Abs(Mathf.Sin(m_LampPhase * Mathf.PI)));

            if (warningLampLight != null) warningLampLight.intensity = warningLampIntensity * blink;
            SetLampEmission(k_WarningColor * blink);
        }

        void SetLampEmission(Color color)
        {
            if (warningLampRenderer == null) return;

            if (m_LampMaterial == null)
            {
                var materials = warningLampRenderer.materials;
                if (materials == null || materials.Length == 0) return;

                m_LampMaterial = materials[0];
                if (m_LampMaterial == null) return;

                m_LampMaterial.EnableKeyword("_EMISSION");
            }

            if (m_LampMaterial.HasProperty(k_EmissionColorId))
            {
                m_LampMaterial.SetColor(k_EmissionColorId, color);
            }
        }

        void CaptureShutterPose()
        {
            if (m_ShutterPoseCaptured) return;

            m_ShutterOpenLocalPosition = shutter != null ? shutter.localPosition : Vector3.zero;
            m_ShutterPoseCaptured = true;
        }

        void ResolveReferences()
        {
            if (reactionBeaker == null) reactionBeaker = GetComponentInChildren<ReactionBeaker>(true);
            if (shutter == null) shutter = FindChildByName(transform, ShutterObjectName);
            if (warningLampRotator == null && warningLampLight != null) warningLampRotator = warningLampLight.transform;

            CaptureShutterPose();
        }

        static Transform FindChildByName(Transform root, string objectName)
        {
            if (root == null) return null;
            if (string.Equals(root.name, objectName, StringComparison.Ordinal)) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildByName(root.GetChild(i), objectName);
                if (found != null) return found;
            }

            return null;
        }
    }
}
