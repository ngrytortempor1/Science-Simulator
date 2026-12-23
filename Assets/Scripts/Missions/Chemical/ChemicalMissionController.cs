using System.Collections.Generic;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Core.UI;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Missions.Chemical
{
    /// <summary>
    /// ミッション3「混ぜるなキケン実験」の進行統括。<see cref="MissionControllerBase"/> を継承し、
    /// 7 状態の進行と「危険データベース」の記録（X/3）を管理する。
    /// 危険な反応そのものを成功として褒める演出は一切出さず、危険反応を確認して
    /// 適切に排気・洗浄できた時点で進捗を数える（設計 2-1 の教育的配慮）。
    /// </summary>
    /// <remarks>
    /// 警告帯の表示は W6 が <c>MissionConsoleUI</c> へ追加する
    /// <c>ShowMissionWarningBanner(string message, bool visible)</c>（計画 §4.2）を呼び出す。
    /// VFX・SE・ハプティクスは本クラスから直接呼ばず、<see cref="DraftChamberController"/> と
    /// <see cref="ReactionBeaker"/> のイベントを Feedback 層（W6）が購読して再生する。
    /// </remarks>
    public class ChemicalMissionController : MissionControllerBase
    {
        /// <summary>ステップ ID: 薬品ボトルの収集・トレイ配置（Gathering）。</summary>
        public const string StepGatherBottles = "gather_bottles";

        /// <summary>記録対象の反応数（全 3 組）。</summary>
        public const int TotalReactionCount = 3;

        /// <summary>模倣防止の固定警告文（設計 2-1 の必須表示）。</summary>
        public const string WarningBannerText =
            "⚠️ 警告：これは VR 内の安全シミュレーションです。現実では洗剤や薬品を絶対に混ぜないでください";

        const string k_MissionId = "do_not_mix";
        const float k_HintSeconds = 2.5f;

        static readonly ChemicalReactionId[] k_RequiredReactions =
        {
            ChemicalReactionId.ToxicGas,
            ChemicalReactionId.HeatSurge,
            ChemicalReactionId.SafeControl
        };

        [Header("参照（SceneBuilder が設定）")]
        [SerializeField] MissionConsoleUI consoleUI = null;
        [SerializeField] ProximityPromptUI promptUI = null;
        [SerializeField] DraftChamberController draftChamber = null;
        [SerializeField] XRSocketInteractor[] traySockets = null;

        [Header("模倣防止の警告帯")]
        [SerializeField] string warningBannerMessage = WarningBannerText;

        readonly HashSet<ChemicalReactionId> m_ObservedReactions = new HashSet<ChemicalReactionId>();

        bool m_GatherStepCompleted;
        bool m_WarningBannerVisible;
        bool m_MissingReferenceLogged;

        /// <summary>このコントローラが担当するミッション ID（常に "do_not_mix"）。</summary>
        public override string MissionId => k_MissionId;

        /// <summary>排気＆洗浄まで完了した反応の記録（None は含まない）。</summary>
        public IReadOnlyCollection<ChemicalReactionId> ObservedReactions => m_ObservedReactions;

        /// <summary>記録済みの反応数（進捗表示 X/3 の X）。</summary>
        public int RecordedReactionCount => m_ObservedReactions.Count;

        void Start()
        {
            // 基底（W4-01）は Unity のライフサイクルを占有しないため、登録は派生側で行う。
            if (missionManager != null) missionManager.RegisterController(this);
        }

        void OnEnable()
        {
            if (draftChamber == null) return;

            draftChamber.OnExhaustCompleted += HandleExhaustCompleted;
            draftChamber.OnAlarmStarted += HandleAlarmStarted;
            draftChamber.OnAlarmStopped += HandleAlarmStopped;
        }

        void OnDisable()
        {
            if (draftChamber != null)
            {
                draftChamber.OnExhaustCompleted -= HandleExhaustCompleted;
                draftChamber.OnAlarmStarted -= HandleAlarmStarted;
                draftChamber.OnAlarmStopped -= HandleAlarmStopped;
            }

            SetWarningBannerVisible(false);
        }

        void Update()
        {
            PumpGatheringProgress();
        }

        /// <summary>ミッション開始時に呼ばれる。進行フラグと記録を初期化する。</summary>
        /// <param name="data">選択されたミッション定義。</param>
        /// <param name="manager">進行を管理する <see cref="MissionManager"/>。</param>
        public override void OnMissionBegin(MissionData data, MissionManager manager)
        {
            base.OnMissionBegin(data, manager);

            ResetRuntimeProgress();
            m_ObservedReactions.Clear();
        }

        /// <summary>状態遷移時に呼ばれる。警告帯の表示切替と状態ごとのガイド更新を行う。</summary>
        /// <param name="newState">遷移先の状態。</param>
        public override void OnStateEntered(MissionState newState)
        {
            // 模倣防止の警告帯は Briefing と Explanation でのみ常時表示する（設計 2-1）。
            SetWarningBannerVisible(newState == MissionState.Briefing || newState == MissionState.Explanation);

            switch (newState)
            {
                case MissionState.Idle:
                case MissionState.Completed:
                    if (promptUI != null) promptUI.SetHighlight(false);
                    if (newState == MissionState.Completed && draftChamber != null) draftChamber.ResetChamber();
                    return;

                case MissionState.Gathering:
                    ResetRuntimeProgress();
                    ShowHint("薬品棚", "ボトルを5本とも作業トレイに並べよう");
                    break;

                case MissionState.Briefing:
                    ShowHint("化学ステーション", "警告文と手順を読み「開始」を押そう");
                    break;

                case MissionState.Experimenting:
                    ShowHint("反応ビーカー", "2本のボトルを注いで反応を見よう");
                    break;

                case MissionState.Result:
                    ShowHint("ドラフトチャンバー", "危険物質データベースが完成したよ！");
                    break;

                case MissionState.Explanation:
                    ShowHint("化学ステーション", "家庭での注意点と対処法を読もう");
                    break;
            }

            RefreshPromptForState();
        }

        /// <summary>ミッション固有オブジェクト（チャンバー・ビーカー・記録）を初期状態へ戻す。</summary>
        public override void ResetMissionObjects()
        {
            ResetRuntimeProgress();
            m_ObservedReactions.Clear();

            if (draftChamber != null) draftChamber.ResetChamber();

            SetWarningBannerVisible(false);
        }

        void PumpGatheringProgress()
        {
            if (m_GatherStepCompleted) return;
            if (missionManager == null || missionManager.CurrentMission?.missionId != MissionId ||
                missionManager.CurrentState != MissionState.Gathering) return;

            if (traySockets == null || traySockets.Length == 0)
            {
                LogMissingReferenceOnce("[ChemicalMissionController] traySockets が未設定のため Gathering を判定できません。");
                return;
            }

            int socketCount = 0;
            for (int i = 0; i < traySockets.Length; i++)
            {
                var socket = traySockets[i];
                if (socket == null) continue;

                socketCount++;
                if (!socket.hasSelection) return;
            }

            if (socketCount == 0)
            {
                LogMissingReferenceOnce("[ChemicalMissionController] traySockets に有効なソケットがありません。");
                return;
            }

            m_GatherStepCompleted = true;
            CompleteStep(StepGatherBottles);
        }

        void HandleExhaustCompleted(ChemicalReactionData reaction)
        {
            if (reaction == null) return;

            RefreshPromptForState();

            if (missionManager == null || missionManager.CurrentMission?.missionId != MissionId ||
                missionManager.CurrentState != MissionState.Experimenting) return;

            // 未定義ペアは「目立った危険反応なし（記録対象外）」として扱う（設計 2-2 の注記）。
            if (reaction.reactionId == ChemicalReactionId.None)
            {
                ShowHint("反応ビーカー", "目立った危険反応なし。記録対象外だよ");
                return;
            }

            if (!m_ObservedReactions.Add(reaction.reactionId)) return;

            ShowHint("危険データ記録", $"危険データ記録 {m_ObservedReactions.Count}/{TotalReactionCount} 完了");

            if (IsAllRequiredRecorded()) RequestTransition(MissionState.Result);
        }

        void HandleAlarmStarted(ChemicalReactionData reaction)
        {
            if (reaction == null || promptUI == null) return;

            // 危険の種類に応じた警告文（設計 2-1 の「⚠️ 有毒ガス検知！強制排気してください」）。
            if (reaction.reactionId == ChemicalReactionId.ToxicGas)
            {
                promptUI.SetPrompt("⚠️ 有毒ガス検知！", "強制排気＆洗浄ボタンを押してください");
                return;
            }

            promptUI.SetPrompt("⚠️ 危険な発熱を検知！", "強制排気＆洗浄ボタンを押してください");
        }

        void HandleAlarmStopped()
        {
            RefreshPromptForState();
        }

        bool IsAllRequiredRecorded()
        {
            for (int i = 0; i < k_RequiredReactions.Length; i++)
            {
                if (!m_ObservedReactions.Contains(k_RequiredReactions[i])) return false;
            }

            return true;
        }

        void ResetRuntimeProgress()
        {
            m_GatherStepCompleted = false;
        }

        void SetWarningBannerVisible(bool visible)
        {
            if (m_WarningBannerVisible == visible) return;
            m_WarningBannerVisible = visible;

            if (consoleUI == null)
            {
                LogMissingReferenceOnce("[ChemicalMissionController] consoleUI が未設定のため警告帯を表示できません。");
                return;
            }

            consoleUI.ShowMissionWarningBanner(warningBannerMessage, visible);
        }

        void RefreshPromptForState()
        {
            if (promptUI == null || missionManager == null) return;

            switch (missionManager.CurrentState)
            {
                case MissionState.Briefing:
                    promptUI.SetPrompt("化学ステーション", "警告文と手順を読み「開始」を押そう");
                    break;
                case MissionState.Gathering:
                    promptUI.SetPrompt("薬品棚", "ボトルを5本とも作業トレイに並べよう");
                    break;
                case MissionState.Experimenting:
                    promptUI.SetPrompt("反応ビーカー", "2本のボトルを注いで反応を見よう");
                    break;
                case MissionState.Result:
                    promptUI.SetPrompt("ドラフトチャンバー", "危険物質データベースが完成したよ！");
                    break;
                case MissionState.Explanation:
                    promptUI.SetPrompt("化学ステーション", "家庭での注意点と対処法を読もう");
                    break;
                default:
                    break;
            }

            RefreshPromptHighlight();
        }

        void RefreshPromptHighlight()
        {
            if (promptUI == null || missionManager == null) return;

            var step = missionManager.CurrentStep;
            bool isTarget = step != null && !string.IsNullOrEmpty(step.targetObjectId) &&
                            step.targetObjectId == promptUI.targetObjectId;
            promptUI.SetHighlight(isTarget);
        }

        void ShowHint(string title, string body)
        {
            if (promptUI != null) promptUI.ShowTemporaryHint(title, body, k_HintSeconds);
        }

        void LogMissingReferenceOnce(string message)
        {
            if (m_MissingReferenceLogged) return;
            m_MissingReferenceLogged = true;
            Debug.LogWarning(message, this);
        }
    }
}
