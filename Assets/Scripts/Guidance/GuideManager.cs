using System;
using System.Collections.Generic;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Missions.WaterPurification;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace PlanetSurvival.Guidance
{
    /// <summary>ガイド全体の状態（設計書 1 章）。</summary>
    public enum GuideState
    {
        /// <summary>起動直後の導入。</summary>
        Intro,

        /// <summary>コンソールへの移動誘導。</summary>
        GuideToConsole,

        /// <summary>コンソールでのミッション選択案内。</summary>
        GuideConsoleSelect,

        /// <summary>受注ミッションのステップ案内。</summary>
        MissionGuiding,

        /// <summary>ミッション完了案内。</summary>
        MissionCompleted,

        /// <summary>全ミッション完了の祝福。</summary>
        AllCleared,

        /// <summary>自由探索（ガイド待機）。</summary>
        FreeRoam
    }

    /// <summary>
    /// ガイドの司令塔。状態遷移・ステップ進行・無操作ヒント・デバッグ入力を担う。
    /// 既存ミッション基盤には <see cref="MissionEventBridge"/> 経由でしか触れない。
    /// </summary>
    /// <remarks>
    /// Phase 1 は音声なし（字幕フォールバックのみ）。音声は <see cref="IGuideAudioPlayer"/> が
    /// 割り当てられた場合だけ使用し、null でも動作する（レビュー A-4）。
    /// </remarks>
    public class GuideManager : MonoBehaviour
    {
        [Header("データ")]
        [SerializeField] GuideSequenceData introSequence;
        [SerializeField] GuideSequenceData waterSequence;

        [Header("接続")]
        [SerializeField] MissionEventBridge bridge;
        [SerializeField] MissionManager missionManager;
        [SerializeField] SubtitlePresenter subtitlePresenter;
        [SerializeField] Transform guideTargetConsole;
        [SerializeField] Transform guideAudioPlayerHost;

        [Header("視覚誘導（Phase 2・すべて null 許容）")]
        [Tooltip("光の柱／浮動矢印。未配線ならマーカーは出ない（Phase 1 の字幕動作は維持される）。")]
        [SerializeField] WaypointMarkerController markerController;

        [Tooltip("対象物の発光ハイライト。未配線ならハイライトは出ない。")]
        [SerializeField] HighlightController highlightController;

        [Tooltip("視野外の左右矢印。未配線なら矢印は出ない。")]
        [SerializeField] OffscreenIndicator offscreenIndicator;

        [Header("距離ポーリング（コンソール誘導）")]
        [Tooltip("コンソール Transform が未配線のときに使うワールド位置（SceneBuilder の ConsolePosition と一致）。")]
        [SerializeField] Vector3 consoleFallbackPosition = new Vector3(0f, 0.01f, 1.4f);

        [Header("デバッグ")]
        [SerializeField] bool enableDebugKeys = true;
        [SerializeField] bool logEvents = true;

        const float k_XrProbeDelaySeconds = 0.5f;

        readonly HashSet<string> m_ClearedMissions = new HashSet<string>(StringComparer.Ordinal);

        GuideState m_State = GuideState.Intro;
        GuideSequenceData m_ActiveSequence;
        int m_StepIndex = -1;
        bool m_GuideEnabled = true;
        bool m_StepConsumed;

        int m_LineIndex;
        float m_LineTimer;
        bool m_LineActive;
        string m_ProgressText;

        float m_NoProgressTimer;
        int m_HintStage;

        GuideLine[] m_CompleteLines;
        GuideLine[] m_HintLines;
        GuideLine[] m_ActiveLines;

        Camera m_Camera;
        bool m_XrProbeDone;
        bool m_XrActive;
        float m_XrProbeTimer;

        IGuideAudioPlayer m_AudioPlayer;

        // 未解決 targetId の警告を 1 回だけ出すための記録（毎フレームのログ溢れ防止）
        readonly HashSet<string> m_WarnedTargetIds = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>現在のガイド状態。</summary>
        public GuideState CurrentState => m_State;

        /// <summary>ガイドが有効か（F9 で切替）。</summary>
        public bool GuideEnabled => m_GuideEnabled;

        /// <summary>現在のシーケンス。</summary>
        public GuideSequenceData ActiveSequence => m_ActiveSequence;

        /// <summary>現在ステップ（無ければ null）。</summary>
        public GuideStepData CurrentStep
        {
            get
            {
                if (m_ActiveSequence == null || m_ActiveSequence.steps == null) return null;
                if (m_StepIndex < 0 || m_StepIndex >= m_ActiveSequence.steps.Count) return null;
                return m_ActiveSequence.steps[m_StepIndex];
            }
        }

        /// <summary>クリア済みミッション ID 群。</summary>
        public IReadOnlyCollection<string> ClearedMissions => m_ClearedMissions;

        /// <summary>状態遷移時に発火する (previous, next)。</summary>
        public event Action<GuideState, GuideState> OnGuideStateChanged;

        void Awake()
        {
            if (bridge == null) bridge = GetComponent<MissionEventBridge>();
            if (subtitlePresenter == null) subtitlePresenter = GetComponent<SubtitlePresenter>();
            if (missionManager == null) missionManager = FindFirstObjectByType<MissionManager>();

            m_AudioPlayer = guideAudioPlayerHost != null
                ? guideAudioPlayerHost.GetComponent<IGuideAudioPlayer>()
                : GetComponent<IGuideAudioPlayer>();

            // 視覚誘導は null 許容。未配線でも例外を出さず、同階層にあれば拾う。
            if (markerController == null) markerController = GetComponent<WaypointMarkerController>();
            if (highlightController == null) highlightController = GetComponent<HighlightController>();
            if (offscreenIndicator == null) offscreenIndicator = GetComponent<OffscreenIndicator>();
        }

        void OnEnable()
        {
            if (bridge != null)
            {
                bridge.OnMissionStarted += HandleMissionStarted;
                bridge.OnMissionCompleted += HandleMissionCompleted;
                bridge.OnMissionInterrupted += HandleMissionInterrupted;
                bridge.OnMissionStepCompleted += HandleStepCompleted;
                bridge.OnMissionStateChanged += HandleMissionStateChanged;
                bridge.OnLayerInserted += HandleLayerInserted;
                bridge.OnSubProgressChanged += HandleSubProgressChanged;
                bridge.OnLayerInserted += HandleLayerInsertedForHighlight;
                bridge.OnDistillationFinished += HandleDistillationFinished;
            }

            if (missionManager != null)
            {
                missionManager.OnStateChanged += HandleRawStateChanged;
            }
        }

        void OnDisable()
        {
            if (bridge != null)
            {
                bridge.OnMissionStarted -= HandleMissionStarted;
                bridge.OnMissionCompleted -= HandleMissionCompleted;
                bridge.OnMissionInterrupted -= HandleMissionInterrupted;
                bridge.OnMissionStepCompleted -= HandleStepCompleted;
                bridge.OnMissionStateChanged -= HandleMissionStateChanged;
                bridge.OnLayerInserted -= HandleLayerInserted;
                bridge.OnSubProgressChanged -= HandleSubProgressChanged;
                bridge.OnLayerInserted -= HandleLayerInsertedForHighlight;
                bridge.OnDistillationFinished -= HandleDistillationFinished;
            }

            if (missionManager != null)
            {
                missionManager.OnStateChanged -= HandleRawStateChanged;
            }
        }

        void Start()
        {
            SetState(GuideState.Intro, true);
            BeginIntro();
        }

        void Update()
        {
            ProbeXr();

            TickLine(Time.deltaTime);
            TickDistance();
            TickHints(Time.deltaTime);
            TickDebugKeys();
        }

        // ==================================================================
        // 状態遷移
        // ==================================================================

        void SetState(GuideState next, bool resetStep)
        {
            if (m_State == next && !resetStep) return;

            var previous = m_State;
            m_State = next;

            m_NoProgressTimer = 0f;
            m_HintStage = 0;
            m_HintLines = null;
            m_CompleteLines = null;
            m_ActiveLines = null;

            if (resetStep) ClearStepRuntime();

            // 古い表示が残らないよう、状態遷移時はマーカー・ハイライト・視野外矢印を必ず消す（レビュー R-3 と同思想）
            ClearVisualGuidance();

            if (logEvents) Debug.Log($"[Guide] {previous} -> {next}");

            OnGuideStateChanged?.Invoke(previous, next);
        }

        void ClearStepRuntime()
        {
            m_StepIndex = -1;
            m_StepConsumed = false;
            m_LineActive = false;
            m_LineIndex = 0;
            m_LineTimer = 0f;
            m_ProgressText = null;
        }

        void BeginIntro()
        {
            if (introSequence == null || introSequence.steps == null || introSequence.steps.Count == 0)
            {
                BeginGuideToConsole();
                return;
            }

            m_ActiveSequence = introSequence;
            StartStep(GuideStepData_At(introSequence, 0), 0);
        }

        // ==================================================================
        // ステップ進行
        // ==================================================================

        GuideStepData GuideStepData_At(GuideSequenceData sequence, int index)
        {
            if (sequence == null || sequence.steps == null) return null;
            if (index < 0 || index >= sequence.steps.Count) return null;
            return sequence.steps[index];
        }

        void StartStep(GuideStepData step, int index)
        {
            m_StepIndex = index;
            m_StepConsumed = false;
            m_ProgressText = null;
            m_LineIndex = 0;
            m_LineTimer = 0f;
            m_LineActive = false;
            m_NoProgressTimer = 0f;
            m_HintStage = 0;

            m_ActiveLines = step != null ? step.mainLines : null;

            // ステップ開始時に誘導対象を解決して表示する（未解決 ID は警告 1 回で継続）
            ApplyVisualGuidance(step);

            if (step == null || step.mainLines == null || step.mainLines.Length == 0)
            {
                m_LineActive = false;
                return;
            }

            PlayLinesFrom(step.mainLines, index == 0);
        }

        void PlayLinesFrom(GuideLine[] lines, bool fromStart)
        {
            if (lines == null || lines.Length == 0)
            {
                m_LineActive = false;
                return;
            }

            if (fromStart) m_LineIndex = 0;
            if (m_LineIndex < 0 || m_LineIndex >= lines.Length) m_LineIndex = 0;

            m_LineActive = true;

            // 音声はライン列の再生開始時にまとめて渡す（字幕のタイマー進行は従来どおり TickLine が担う）。
            // m_AudioPlayer が未配線（null）なら字幕のみで動作する（レビュー A-4）。
            if (m_AudioPlayer != null) m_AudioPlayer.PlayLines(lines, null);

            ShowCurrentLine(lines);
        }

        void ShowCurrentLine(GuideLine[] lines)
        {
            if (lines == null || m_LineIndex < 0 || m_LineIndex >= lines.Length) return;

            var step = CurrentStep;
            string speaker = m_ActiveSequence != null ? m_ActiveSequence.speakerName : "AI ナビ";
            string progress = step != null && step.progressTotal > 0 && !string.IsNullOrEmpty(m_ProgressText)
                ? m_ProgressText
                : null;

            m_LineTimer = lines[m_LineIndex].ResolveDisplaySeconds();

            if (subtitlePresenter != null && m_GuideEnabled)
            {
                subtitlePresenter.ShowLine(speaker, lines[m_LineIndex], progress);
            }
        }

        void TickLine(float deltaTime)
        {
            if (!m_LineActive) return;

            m_LineTimer -= deltaTime;
            if (m_LineTimer > 0f) return;

            AdvanceLine();
        }

        void AdvanceLine()
        {
            var lines = ResolveActiveLines();
            if (lines == null || lines.Length == 0)
            {
                m_LineActive = false;
                return;
            }

            m_LineIndex++;
            if (m_LineIndex < lines.Length)
            {
                ShowCurrentLine(lines);
                return;
            }

            m_LineActive = false;
            m_LineIndex = 0;

            // 完了案内（M1_07 / ALL_CLEAR）：最後の台詞の表示終了で次状態へ
            if (m_CompleteLines != null)
            {
                m_CompleteLines = null;
                OnSequenceFinished();
                return;
            }

            // ヒント演出の終了
            if (m_HintStage > 0)
            {
                m_HintStage = 0;
                m_NoProgressTimer = 0f;
                SetVisualEmphasis(false);
                return;
            }

            var step = CurrentStep;
            if (step != null && step.completionSource == GuideCompletionSource.AutoAdvance)
            {
                CompleteCurrentStep();
            }
        }

        /// <summary>現在再生中の台詞列（明示設定されたものを最優先する）。</summary>
        GuideLine[] ResolveActiveLines()
        {
            if (m_CompleteLines != null) return m_CompleteLines;
            if (m_HintStage > 0 && m_HintLines != null) return m_HintLines;
            if (m_ActiveLines != null) return m_ActiveLines;

            var step = CurrentStep;
            return step != null ? step.mainLines : null;
        }

        void CompleteCurrentStep()
        {
            if (m_StepConsumed) return;
            m_StepConsumed = true;

            AdvanceToNextStep();
        }

        void AdvanceToNextStep()
        {
            if (m_ActiveSequence == null)
            {
                return;
            }

            int next = m_StepIndex + 1;
            // 先に運んで装着した層を、資材がすべて集まった後でもう一度要求しない。
            while (bridge != null && next < m_ActiveSequence.steps.Count)
            {
                var candidate = m_ActiveSequence.steps[next];
                if (candidate == null || candidate.completionSource != GuideCompletionSource.LayerSocketInserted ||
                    !bridge.IsLayerInstalled(candidate.completionLayer)) break;
                next++;
            }
            if (next < m_ActiveSequence.steps.Count)
            {
                var nextStep = GuideStepData_At(m_ActiveSequence, next);
                // INTRO_02 は移動待ち。Intro のままだと、最初に動けない人にヒントが届かない。
                if (m_State == GuideState.Intro && nextStep != null &&
                    nextStep.completionSource == GuideCompletionSource.ConsoleProximity)
                {
                    BeginGuideToConsole();
                    return;
                }
                StartStep(nextStep, next);
                return;
            }

            m_StepIndex = m_ActiveSequence.steps.Count;
            m_LineActive = false;
            m_StepConsumed = false;
            OnSequenceFinished();
        }

        void OnSequenceFinished()
        {
            switch (m_State)
            {
                case GuideState.Intro:
                    BeginGuideToConsole();
                    break;
                case GuideState.MissionGuiding:
                    // ステップを消費しきったがミッション完了イベント待ち
                    break;
                case GuideState.MissionCompleted:
                    BeginGuideToConsole();
                    break;
                case GuideState.AllCleared:
                    SetState(GuideState.FreeRoam, true);
                    break;
            }
        }

        // ==================================================================
        // 各状態の初期化
        // ==================================================================

        void BeginGuideToConsole()
        {
            if (DistanceToConsole() <= ResolveConsoleRadius())
            {
                BeginGuideConsoleSelect();
                return;
            }

            SetState(GuideState.GuideToConsole, true);
            ShowConsoleStep("INTRO_02");
            PointAtConsole();
        }

        // コンソールへの導入は画面上の字幕に依存せず、既存の空間マーカーでも示す。
        void PointAtConsole()
        {
            if (!m_GuideEnabled) return;
            var anchor = GuideTargetRegistry.GetTarget("Console");
            if (anchor == null) return;
            if (markerController != null) markerController.SetTarget(anchor);
            if (offscreenIndicator != null) offscreenIndicator.SetTarget(anchor);
        }

        void ShowConsoleStep(string stepId)
        {
            m_ActiveSequence = introSequence;
            var step = FindStep(introSequence, stepId);
            if (step != null && m_GuideEnabled)
                StartStep(step, introSequence.steps.IndexOf(step));
        }

        static GuideStepData FindStep(GuideSequenceData sequence, string stepId)
        {
            return sequence != null ? sequence.FindStep(stepId) : null;
        }

        void BeginGuideConsoleSelect()
        {
            SetState(GuideState.GuideConsoleSelect, true);
            // 最初の選択のみ、水ミッションを提案する。完了後の次の選択はプレイヤーに任せる。
            if (m_ClearedMissions.Count == 0)
                ShowConsoleStep("INTRO_03");
            else
            {
                m_ActiveSequence = null;
                HideSubtitle();
            }
        }

        void BeginMissionGuiding(GuideSequenceData sequence)
        {
            if (sequence == null || sequence.steps == null || sequence.steps.Count == 0) return;

            m_ActiveSequence = sequence;
            SetState(GuideState.MissionGuiding, true);
            StartStep(sequence.steps[0], 0);
        }

        void BeginMissionCompleted(string missionId)
        {
            SetState(GuideState.MissionCompleted, true);

            // M1_07 は飲み水完成の台詞。別の実験ではコンソールへの誘導に戻す。
            var step = FindStep(ResolveSequenceFor(missionId), "M1_07");
            if (step == null || step.mainLines == null || step.mainLines.Length == 0)
            {
                OnSequenceFinished();
                return;
            }

            PlayCompleteLines(step.mainLines, waterSequence != null ? waterSequence.speakerName : "AI ナビ");
        }

        void BeginAllCleared(int required)
        {
            SetState(GuideState.AllCleared, true);

            // 既存の録音では「3つ」と読む。実装数が異なる場合は字幕だけで案内する。
            if (required != 3)
            {
                PlayCompleteLines(new[] { new GuideLine { text = "すべてのミッションをクリアしたね！" } }, "AI ナビ");
                return;
            }

            var lines = waterSequence != null ? waterSequence.allClearedLines : null;
            if (lines == null || lines.Length == 0)
            {
                OnSequenceFinished();
                return;
            }

            PlayCompleteLines(lines, waterSequence.speakerName);
        }

        /// <summary>完了案内の台詞列を順に流し、終了時に <see cref="OnSequenceFinished"/> へ送る。</summary>
        void PlayCompleteLines(GuideLine[] lines, string speaker)
        {
            if (lines == null || lines.Length == 0) return;

            m_HintLines = null;
            m_ActiveLines = null;
            m_HintStage = 0;
            m_CompleteLines = lines;
            m_LineIndex = 0;
            m_LineActive = true;
            m_LineTimer = lines[0].ResolveDisplaySeconds();

            if (subtitlePresenter != null && m_GuideEnabled)
            {
                subtitlePresenter.ShowLine(speaker, lines[0], null);
            }
        }

        // ==================================================================
        // 距離ポーリング（レビュー B-1: Collider トリガーは作らない）
        // ==================================================================

        void TickDistance()
        {
            if (m_State != GuideState.Intro && m_State != GuideState.GuideToConsole &&
                m_State != GuideState.GuideConsoleSelect)
            {
                return;
            }

            float distance = DistanceToConsole();
            float radius = ResolveConsoleRadius();

            if (m_State == GuideState.GuideConsoleSelect)
            {
                if (distance > radius * 2f) BeginGuideToConsole();
                return;
            }

            if (distance <= radius)
            {
                BeginGuideConsoleSelect();
                return;
            }

            // 初期位置はちょうど 3 m。境界に立ったままなら最初の案内を最後まで再生する。
            if (m_State == GuideState.Intro && introSequence != null &&
                distance < introSequence.introSkipRadius && !Mathf.Approximately(distance, introSequence.introSkipRadius))
                BeginGuideToConsole();
        }

        float ResolveConsoleRadius()
        {
            if (waterSequence != null) return waterSequence.consoleProximityRadius;
            if (introSequence != null) return introSequence.consoleProximityRadius;
            return 2.5f;
        }

        Vector3 ConsolePosition => guideTargetConsole != null ? guideTargetConsole.position : consoleFallbackPosition;

        float DistanceToConsole()
        {
            Camera camera = ResolveCamera();
            if (camera == null) return float.PositiveInfinity;
            // 床のアンカーと HMD の高さの差を移動距離に含めない（着席・立位で共通）。
            Vector3 offset = camera.transform.position - ConsolePosition;
            offset.y = 0f;
            return offset.magnitude;
        }

        Camera ResolveCamera()
        {
            if (m_Camera != null) return m_Camera;

            m_Camera = Camera.main;
            if (m_Camera == null)
            {
                var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
                if (origin != null) m_Camera = origin.Camera;
            }

            return m_Camera;
        }

        void ProbeXr()
        {
            if (m_XrProbeDone) return;

            m_XrProbeTimer += Time.deltaTime;
            if (m_XrProbeTimer < k_XrProbeDelaySeconds) return;

            m_XrProbeDone = true;

            bool xrReady = XRSettings.enabled;
            if (!xrReady)
            {
                XRGeneralSettings settings = XRGeneralSettings.Instance;
                if (settings != null && settings.Manager != null && settings.Manager.activeLoader != null)
                    xrReady = true;
            }

            m_XrActive = xrReady;
            if (logEvents) Debug.Log("[Guide] XR 判定: active=" + m_XrActive);
        }

        // ==================================================================
        // ヒント（無操作タイマー）
        // ==================================================================

        void TickHints(float deltaTime)
        {
            if (!m_GuideEnabled) return;
            if (m_State != GuideState.GuideToConsole && m_State != GuideState.GuideConsoleSelect &&
                m_State != GuideState.MissionGuiding)
            {
                return;
            }

            var step = CurrentStep;
            bool inMission = m_State == GuideState.MissionGuiding;
            if (step == null && m_State != GuideState.GuideToConsole) return;
            if (inMission && missionManager != null &&
                (missionManager.CurrentState == MissionState.Result ||
                 missionManager.CurrentState == MissionState.Explanation)) return;
            float stage1 = inMission ? step.hintDelaySeconds
                : introSequence != null ? introSequence.consoleHintSeconds : 20f;
            float stage2Extra = inMission ? step.hint2AdditionalSeconds : 30f;

            m_NoProgressTimer += deltaTime;

            if (m_HintStage == 0 && m_NoProgressTimer >= stage1)
            {
                m_NoProgressTimer = 0f;
                m_HintStage = 1;
                PlayHintStage(1);
            }
            else if (m_HintStage == 1 && m_NoProgressTimer >= stage1 + stage2Extra)
            {
                m_NoProgressTimer = 0f;
                m_HintStage = 2;
                PlayHintStage(2);
            }
        }

        void PlayHintStage(int stage)
        {
            var step = CurrentStep;
            GuideLine[] lines = null;

            if (m_State == GuideState.GuideConsoleSelect)
            {
                // 既にコンソール前にいる人には、移動ではなく選択の案内を再表示する。
                if (step == null) return;
                lines = step.mainLines;
            }
            else if (m_State == GuideState.MissionGuiding && step != null)
            {
                lines = stage == 1 ? step.hintLines1 : step.hintLines2;
            }

            if (lines == null || lines.Length == 0)
            {
                // ステップ固有ヒントが無い場合は汎用の移動ヒント（VR/PC で文言を切り替える）
                string missionHintId = m_XrActive ? "HINT_MOVE_VR" : "HINT_MOVE_PC";
                var generic = FindStep(introSequence, missionHintId);
                lines = generic != null ? generic.mainLines : null;
            }

            if (lines == null || lines.Length == 0) return;

            // 割り込み：再生中の字幕を即座に切り替える
            m_StepConsumed = false;
            m_LineActive = true;
            m_LineIndex = 0;
            m_LineTimer = lines[0].ResolveDisplaySeconds();

            string speaker = m_ActiveSequence != null ? m_ActiveSequence.speakerName : "AI ナビ";
            if (subtitlePresenter != null) subtitlePresenter.ShowLine(speaker, lines[0], null);

            if (m_AudioPlayer != null) m_AudioPlayer.Stop();

            m_HintLines = lines;

            // ヒント中はマーカーとハイライトを 2 倍速で点滅させて注意を引く（設計書 1 章の 2 段階ヒント）
            SetVisualEmphasis(true);

            if (logEvents) Debug.Log("[Guide] ヒント " + stage + " を表示: " + lines[0].text);
        }

        // ==================================================================
        // ブリッジ イベント
        // ==================================================================

        void HandleMissionStarted(string missionId)
        {
            if (logEvents) Debug.Log("[Guide] ミッション受注: " + missionId);

            m_CompleteLines = null;
            m_HintLines = null;

            var sequence = ResolveSequenceFor(missionId);
            if (sequence == null)
            {
                // 専用シーケンスのないミッションも進行中。コンソールへの引き戻しを止める。
                HideSubtitle();
                m_ActiveSequence = null;
                SetState(GuideState.MissionGuiding, true);
                return;
            }

            BeginMissionGuiding(sequence);
        }

        void HandleMissionCompleted(string missionId)
        {
            if (logEvents) Debug.Log("[Guide] ミッション完了: " + missionId);

            if (!string.IsNullOrEmpty(missionId)) m_ClearedMissions.Add(missionId);
            m_CompleteLines = null;
            m_HintLines = null;

            // 実装済みミッションをすべてクリアしたときだけ祝福する。
            int required = CountImplementedMissions();
            if (required > 0 && m_ClearedMissions.Count >= required)
                BeginAllCleared(required);
            else
                BeginMissionCompleted(missionId);
        }

        /// <summary>
        /// 実装済み（isImplemented）ミッションの数。Registry が未初期化など判定不能なら 0 を返す
        /// （呼び出し側は 0 を「祝福しない」として扱う）。
        /// </summary>
        int CountImplementedMissions()
        {
            var registry = missionManager != null ? missionManager.Registry : null;
            if (registry == null) return 0;

            var all = registry.GetAllMissions();
            if (all == null) return 0;

            int count = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].isImplemented) count++;
            }

            return count;
        }

        void HandleMissionInterrupted(string missionId)
        {
            if (logEvents) Debug.Log("[Guide] ミッション中断: " + missionId);

            m_CompleteLines = null;
            m_HintLines = null;

            if (m_State == GuideState.MissionGuiding || m_State == GuideState.MissionCompleted)
            {
                BeginGuideToConsole();
            }
        }

        void HandleMissionStateChanged(MissionState previous, MissionState next)
        {
            // Explanation（解説パネル閲覧）中はガイドを沈黙させる（レビュー A-3）
            if (next == MissionState.Explanation)
            {
                HideSubtitle();
                return;
            }

            if (next == MissionState.Result)
            {
                // Result もお祝い演出を優先し、字幕は出さない
                HideSubtitle();
                return;
            }

            if (next == MissionState.Gathering && m_State == GuideState.MissionGuiding)
            {
                // 再度の Gathering 開始（リトライ）時は進行タイマーを戻す
                m_NoProgressTimer = 0f;
                m_HintStage = 0;
            }
        }

        void HandleRawStateChanged(MissionState previous, MissionState next)
        {
            if (next == MissionState.Briefing) m_NoProgressTimer = 0f;
        }

        void HandleStepCompleted(string missionId, string stepId)
        {
            if (logEvents) Debug.Log("[Guide] ステップ完了: " + missionId + " / " + stepId);

            var step = CurrentStep;
            if (step == null) return;

            bool match = step.completionSource == GuideCompletionSource.MissionStepEvent &&
                         string.Equals(step.completionId, stepId, StringComparison.Ordinal);
            if (!match) return;

            if (m_State != GuideState.MissionGuiding) return;
            CompleteCurrentStep();
        }

        void HandleLayerInserted(FilterLayerType layer, int insertedCount)
        {
            if (logEvents) Debug.Log("[Guide] 層装着: " + layer + " (" + insertedCount + "/3)");

            if (m_State != GuideState.MissionGuiding) return;

            var step = CurrentStep;
            if (step == null) return;
            if (step.completionSource != GuideCompletionSource.LayerSocketInserted) return;
            if (step.completionLayer != layer) return;

            CompleteCurrentStep();
        }

        void HandleSubProgressChanged(string key, int remaining, int total)
        {
            if (!string.Equals(key, "gather", StringComparison.Ordinal)) return;

            // 同じ把持で先に組立へ進んでいれば、遅れて届く収集数で字幕を上書きしない。
            var step = CurrentStep;
            if (step == null || step.progressTotal <= 0 || total <= 0 || remaining < 0)
            {
                m_ProgressText = null;
                return;
            }

            string format = !string.IsNullOrEmpty(step.progressFormat) ? step.progressFormat : "あと{0}つ";
            m_ProgressText = remaining > 0 ? string.Format(format, remaining) : "ぜんぶ集まった！";

            // 表示中の字幕があれば進捗だけ差し替える
            if (m_LineActive && subtitlePresenter != null && m_GuideEnabled)
            {
                var lines = m_HintStage == 0 ? step.mainLines : m_HintLines;
                if (lines != null && m_LineIndex >= 0 && m_LineIndex < lines.Length)
                {
                    string speaker = m_ActiveSequence != null ? m_ActiveSequence.speakerName : "AI ナビ";
                    subtitlePresenter.UpdateText(speaker, lines[m_LineIndex].text, m_ProgressText);
                }
            }
        }

        void HandleDistillationFinished(bool safe)
        {
            if (logEvents) Debug.Log("[Guide] 蒸留完了: safe=" + safe);

            if (safe || m_State != GuideState.MissionGuiding) return;

            // 蒸留失敗（レビュー B-2）：2 段目ヒントの文言で「蒸留し直そう」を出す
            var step = CurrentStep;
            if (step == null || step.hintLines2 == null || step.hintLines2.Length == 0) return;

            m_HintStage = 2;
            m_NoProgressTimer = 0f;
            m_LineActive = true;
            m_LineIndex = 0;
            m_LineTimer = step.hintLines2[0].ResolveDisplaySeconds();

            string speaker = m_ActiveSequence != null ? m_ActiveSequence.speakerName : "AI ナビ";
            if (subtitlePresenter != null) subtitlePresenter.ShowLine(speaker, step.hintLines2[0], null);
            m_HintLines = step.hintLines2;
            m_CompleteLines = null;
        }

        GuideSequenceData ResolveSequenceFor(string missionId)
        {
            if (waterSequence == null) return null;
            // 古いアセットの空 ID は水だけに補完し、全ミッションには一致させない。
            string waterId = string.IsNullOrEmpty(waterSequence.missionId)
                ? "water_purification" : waterSequence.missionId;
            return string.Equals(waterId, missionId, StringComparison.Ordinal) ? waterSequence : null;
        }

        /// <summary>
        /// 層を装着したら、その小物のハイライトを外す（設計書 §5-2「掴んだ瞬間に小物側を OFF」）。
        /// 新規購読はせず、bridge の既存 public イベント <see cref="MissionEventBridge.OnLayerInserted"/> を再利用する。
        /// </summary>
        void HandleLayerInsertedForHighlight(FilterLayerType layer, int _)
        {
            if (highlightController == null) return;

            string targetId;
            switch (layer)
            {
                case FilterLayerType.Cloth:
                    targetId = "Item_Cloth";
                    break;
                case FilterLayerType.Sand:
                    targetId = "Item_Sand";
                    break;
                case FilterLayerType.Gravel:
                    targetId = "Item_Pebble";
                    break;
                default:
                    return;
            }

            GuideTargetAnchor anchor = GuideTargetRegistry.GetTarget(targetId);
            if (anchor != null) highlightController.Unhighlight(anchor);
        }

        // ==================================================================
        // 視覚誘導（Phase 2：マーカー・ハイライト・視野外矢印）
        // ==================================================================

        /// <summary>
        /// ステップの markerTargetId / highlightTargetIds / holdNextTargetId を Registry で解決し、
        /// マーカー・ハイライト・視野外矢印へ反映する。未配線（null）でも何もしないだけ。
        /// 未解決 ID の警告は ID ごとに 1 回だけ出す（毎フレームのログ溢れ防止）。
        /// </summary>
        void ApplyVisualGuidance(GuideStepData step)
        {
            if (markerController != null) markerController.Clear();
            if (highlightController != null) highlightController.ClearAll();
            if (offscreenIndicator != null) offscreenIndicator.Clear();

            if (!m_GuideEnabled || step == null) return;

            // ---- マーカー＋視野外矢印 ----
            if (!string.IsNullOrEmpty(step.markerTargetId))
            {
                GuideTargetAnchor marker = ResolveAnchor(step.markerTargetId);
                if (marker != null)
                {
                    if (markerController != null) markerController.SetTarget(marker);
                    if (offscreenIndicator != null) offscreenIndicator.SetTarget(marker);
                }
            }

            // ---- ハイライト（holdNextTargetId は「保持したまま誘導する」対象として併記する）----
            var anchors = new List<GuideTargetAnchor>();
            if (step.highlightTargetIds != null)
            {
                for (int i = 0; i < step.highlightTargetIds.Length; i++)
                {
                    GuideTargetAnchor anchor = ResolveAnchor(step.highlightTargetIds[i]);
                    if (anchor != null) anchors.Add(anchor);
                }
            }

            if (!string.IsNullOrEmpty(step.holdNextTargetId))
            {
                GuideTargetAnchor hold = ResolveAnchor(step.holdNextTargetId);
                if (hold != null && !anchors.Contains(hold)) anchors.Add(hold);
            }

            if (highlightController != null && anchors.Count > 0)
            {
                highlightController.Highlight(anchors.ToArray());
            }

            if (logEvents && (anchors.Count > 0 || !string.IsNullOrEmpty(step.markerTargetId)))
            {
                Debug.Log("[Guide] 視覚誘導: step=" + step.stepId +
                          " marker=" + (string.IsNullOrEmpty(step.markerTargetId) ? "(なし)" : step.markerTargetId) +
                          " highlight=" + anchors.Count + " 件");
            }
        }

        /// <summary>
        /// targetId を解決する。未登録なら ID ごとに 1 回だけ警告を出して null を返す
        /// （Registry 側は例外もログも出さない設計）。
        /// </summary>
        GuideTargetAnchor ResolveAnchor(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return null;

            GuideTargetAnchor anchor = GuideTargetRegistry.GetTarget(targetId);
            if (anchor != null) return anchor;

            if (m_WarnedTargetIds.Add(targetId))
            {
                Debug.LogWarning("[Guide] targetId '" + targetId + "' がシーンに見つかりません。" +
                                 "（GuideTargetAnchor 未配置。以降この ID の警告は抑制します）");
            }

            return null;
        }

        /// <summary>マーカー・ハイライト・視野外矢印をすべて消す（状態遷移時）。</summary>
        void ClearVisualGuidance()
        {
            if (markerController != null) markerController.Clear();
            if (highlightController != null) highlightController.ClearAll();
            if (offscreenIndicator != null) offscreenIndicator.Clear();
        }

        /// <summary>ヒント再生中の点滅強調を切り替える。</summary>
        /// <param name="emphasized">true で 2 倍速。</param>
        void SetVisualEmphasis(bool emphasized)
        {
            if (markerController != null)
            {
                if (emphasized) markerController.Emphasize();
                else markerController.SetEmphasized(false);
            }

            if (highlightController != null) highlightController.SetEmphasized(emphasized);
        }

        /// <summary>
        /// 小物ハイライトを対象から外す（掴んだ瞬間の消灯）。肩代わりできるよう public にしてある。
        /// </summary>
        /// <param name="targetId">解除する対象 ID。</param>
        public void ClearHighlightTarget(string targetId)
        {
            if (highlightController == null || string.IsNullOrEmpty(targetId)) return;

            GuideTargetAnchor anchor = GuideTargetRegistry.GetTarget(targetId);
            if (anchor != null) highlightController.Unhighlight(anchor);
        }

        // ==================================================================
        // 公開操作
        // ==================================================================

        /// <summary>ガイド全体の ON/OFF（F9）。OFF 中は字幕を隠す。</summary>
        /// <param name="enabled">true で有効化。</param>
        public void SetGuideEnabled(bool enabled)
        {
            if (m_GuideEnabled == enabled) return;
            m_GuideEnabled = enabled;
            if (!enabled)
            {
                HideSubtitle();
                ClearVisualGuidance();
            }
            else if (m_State == GuideState.Intro)
            {
                ReplayCurrentGuide();
            }
            else if (m_State == GuideState.GuideToConsole)
            {
                ShowConsoleStep("INTRO_02");
                PointAtConsole();
            }
            else if (m_State == GuideState.GuideConsoleSelect && m_ClearedMissions.Count == 0)
            {
                ShowConsoleStep("INTRO_03");
            }
            if (logEvents) Debug.Log("[Guide] ガイド " + (enabled ? "ON" : "OFF"));
        }

        /// <summary>現在ステップを強制進行する（F10）。</summary>
        public void ForceAdvanceStep()
        {
            if (m_State == GuideState.MissionGuiding)
            {
                CompleteCurrentStep();
                return;
            }

            if (m_State == GuideState.Intro)
            {
                BeginGuideToConsole();
            }
            else if (m_State == GuideState.GuideToConsole)
            {
                BeginGuideConsoleSelect();
            }
        }

        /// <summary>現在の台詞を先頭から再生し直す（F8 キー / Phase 3 の VR ボタン）。</summary>
        public void ReplayCurrentGuide()
        {
            var step = CurrentStep;
            if (step == null || step.mainLines == null || step.mainLines.Length == 0) return;

            m_HintStage = 0;
            m_NoProgressTimer = 0f;
            PlayLinesFrom(step.mainLines, true);
        }

        void HideSubtitle()
        {
            m_LineActive = false;
            if (subtitlePresenter != null) subtitlePresenter.Hide();
            if (m_AudioPlayer != null) m_AudioPlayer.Stop();
        }

        // ==================================================================
        // デバッグ入力（Input System。F8/F9/F10 は既存キーと衝突しない）
        // ==================================================================

        void TickDebugKeys()
        {
            if (!enableDebugKeys) return;

            // Editor Play Mode では DesktopTestController が自分を無効化するため、
            // デスクトップ判定が未確定・非アクティブでもキーを受け付ける（レビュー A-5）。
            if (m_XrProbeDone && m_XrActive) return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.f9Key.wasPressedThisFrame) SetGuideEnabled(!m_GuideEnabled);
            if (keyboard.f10Key.wasPressedThisFrame) ForceAdvanceStep();
            if (keyboard.f8Key.wasPressedThisFrame) ReplayCurrentGuide();
        }

        // 進捗に変化があったことを外部（Phase 2 のマーカー等）から通知するための公開口
        /// <summary>無操作タイマーをリセットする（プレイヤー操作を検知した時に呼ぶ）。</summary>
        public void NotifyPlayerActivity()
        {
            m_NoProgressTimer = 0f;
        }

        /// <summary>ミッションを手動で開始扱いにする（デバッグ・将来用）。</summary>
        /// <param name="missionId">対象ミッション ID。</param>
        public void StartSequence(string missionId)
        {
            HandleMissionStarted(missionId);
        }
    }
}
