using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Core.UI;
using PlanetSurvival.Feedback;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PlanetSurvival.Missions.WaterPurification
{
    /// <summary>
    /// ミッション1「水のろ過・蒸留」の進行統括。<see cref="IMissionController"/> として
    /// 収集・ろ過組立・注水・蒸留の各完了を <see cref="MissionManager"/> へ通知する。
    /// </summary>
    public class WaterPurificationMissionController : MonoBehaviour, IMissionController
    {
        /// <summary>ステップ ID: 資材収集（Gathering）。</summary>
        public const string StepGatherMaterials = "gather_materials";

        /// <summary>ステップ ID: 3 層組立（Experimenting）。</summary>
        public const string StepAssembleFilter = "assemble_filter";

        /// <summary>ステップ ID: 注水・ろ過（Experimenting）。</summary>
        public const string StepPourFilter = "pour_filter";

        /// <summary>ステップ ID: 蒸留加熱・冷却（Experimenting）。</summary>
        public const string StepDistillWater = "distill_water";

        const string k_MissionId = "water_purification";
        const float k_HintSeconds = 2.5f;

        [SerializeField] MissionManager missionManager = null;
        [SerializeField] FiltrationUnit filtrationUnit = null;
        [SerializeField] DistillationUnit distillationUnit = null;
        [SerializeField] FilterLayerItem[] filterLayerItems = null;
        [SerializeField] XRGrabInteractable muddyWaterBottle = null;
        [SerializeField] ProximityPromptUI promptUI = null;

        bool m_BottleCollected;
        bool m_GatherStepCompleted;
        bool m_AssembleStepCompleted;
        bool m_PourConditionMet;
        bool m_PourStepCompleted;
        bool m_DistillConditionMet;
        bool m_DistillStepCompleted;

        /// <summary>このコントローラが担当するミッション ID（常に "water_purification"）。</summary>
        public string MissionId => k_MissionId;

        void Start()
        {
            if (missionManager != null)
                missionManager.RegisterController(this);
        }

        void OnEnable()
        {
            if (filterLayerItems != null)
            {
                foreach (var item in filterLayerItems)
                {
                    if (item != null)
                        item.OnCollected += HandleLayerItemCollected;
                }
            }

            if (muddyWaterBottle != null)
                muddyWaterBottle.selectEntered.AddListener(HandleMuddyBottleSelected);

            if (filtrationUnit != null)
                filtrationUnit.OnFiltrationTargetReached += HandleFiltrationTargetReached;

            if (distillationUnit != null)
                distillationUnit.OnDistillationCompleted += HandleDistillationCompleted;
        }

        void OnDisable()
        {
            if (filterLayerItems != null)
            {
                foreach (var item in filterLayerItems)
                {
                    if (item != null)
                        item.OnCollected -= HandleLayerItemCollected;
                }
            }

            if (muddyWaterBottle != null)
                muddyWaterBottle.selectEntered.RemoveListener(HandleMuddyBottleSelected);

            if (filtrationUnit != null)
                filtrationUnit.OnFiltrationTargetReached -= HandleFiltrationTargetReached;

            if (distillationUnit != null)
                distillationUnit.OnDistillationCompleted -= HandleDistillationCompleted;
        }

        void Update()
        {
            TryCompleteGathering();
            PumpStepProgress();
        }

        /// <summary>
        /// ミッション開始時に呼ばれる。進行フラグを初期化し、収集ガイドを表示する。
        /// 開始前（Briefing 中）に集めた資材・泥水ボトルの収集状況は温存する。
        /// </summary>
        /// <param name="data">選択されたミッション定義。</param>
        /// <param name="manager">進行を管理する <see cref="MissionManager"/>。</param>
        public void OnMissionBegin(MissionData data, MissionManager manager)
        {
            if (manager != null)
                missionManager = manager;

            ResetRuntimeProgress(true);
            ShowHint("水源タンク", "泥水ボトルとろ過資材を集めよう");
            RefreshPromptHighlight();
        }

        /// <summary>状態遷移時に呼ばれる。状態ごとのガイド表示と、満た済み条件の取りこぼし防止を行う。</summary>
        /// <param name="newState">遷移先の状態。</param>
        public void OnStateEntered(MissionState newState)
        {
            switch (newState)
            {
                case MissionState.Gathering:
                    ResetRuntimeProgress(true);
                    ShowHint("水源タンク", "泥水ボトルとろ過資材を集めよう");
                    TryCompleteGathering();
                    break;
                case MissionState.Experimenting:
                    TryCompleteGathering();
                    PumpStepProgress();
                    if (!m_AssembleStepCompleted)
                        ShowHint("ろ過装置", FiltrationUnit.AssemblyHint);
                    else if (!m_PourStepCompleted)
                        ShowHint("泥水ボトル", "ろ過筒の上から泥水を注ごう");
                    else
                        ShowHint("蒸留装置", "ろ過した水をフラスコで蒸留しよう");
                    break;
                case MissionState.Result:
                    ShowHint("蒸留装置", "蒸留できたよ！実際の実験では飲まないでね");
                    break;
                case MissionState.Idle:
                case MissionState.Completed:
                    if (promptUI != null)
                        promptUI.SetHighlight(false);
                    return;
                default:
                    break;
            }

            RefreshPromptHighlight();
        }

        /// <summary>ミッション固有オブジェクト（ろ過装置・蒸留装置・各資材の収集フラグ）を初期状態へ戻す。</summary>
        public void ResetMissionObjects()
        {
            ResetRuntimeProgress();

            if (filtrationUnit != null)
                filtrationUnit.ResetUnit();

            if (distillationUnit != null)
                distillationUnit.ResetUnit();

            if (filterLayerItems != null)
            {
                foreach (var item in filterLayerItems)
                {
                    if (item != null)
                        item.ResetCollected();
                }
            }

            ResetFeedbackObjects();
        }

        /// <summary>
        /// リセット時に、リセット経路から漏れていた演出・ボーナス状態を初期化する
        /// （純水完成ラベル／発光と、飲水済みフラグ・バッジ）。
        /// </summary>
        void ResetFeedbackObjects()
        {
            var celebrations = FindObjectsByType<PureWaterCelebrationSequence>(FindObjectsSortMode.None);
            for (int i = 0; i < celebrations.Length; i++)
            {
                if (celebrations[i] != null)
                    celebrations[i].ResetSequence();
            }

            var drinkables = FindObjectsByType<DrinkableWaterInteractable>(FindObjectsSortMode.None);
            for (int i = 0; i < drinkables.Length; i++)
            {
                if (drinkables[i] != null)
                    drinkables[i].ResetDrink();
            }
        }

        void HandleLayerItemCollected(FilterLayerItem item)
        {
            TryCompleteGathering();
        }

        void HandleMuddyBottleSelected(SelectEnterEventArgs args)
        {
            m_BottleCollected = true;
            TryCompleteGathering();
        }

        void TryCompleteGathering()
        {
            if (m_GatherStepCompleted || !m_BottleCollected)
                return;

            if (missionManager == null || missionManager.CurrentMission?.missionId != MissionId ||
                missionManager.CurrentState != MissionState.Gathering)
                return;

            if (filterLayerItems == null || filterLayerItems.Length == 0)
                return;

            foreach (var item in filterLayerItems)
            {
                if (item == null || !item.IsCollected)
                    return;
            }

            m_GatherStepCompleted = true;
            AdvanceStep(StepGatherMaterials);
            ShowHint("ろ過装置", FiltrationUnit.AssemblyHint);
        }

        void HandleFiltrationTargetReached()
        {
            m_PourConditionMet = true;
            PumpStepProgress();
        }

        void HandleDistillationCompleted()
        {
            if (distillationUnit == null)
                return;

            if (!distillationUnit.IsDistillateSafeForDrinking())
            {
                ShowHint("蒸留装置", "フラスコに水を入れ直して蒸留しよう");
                return;
            }

            m_DistillConditionMet = true;
            PumpStepProgress();
        }

        void PumpStepProgress()
        {
            if (missionManager == null || missionManager.CurrentMission?.missionId != MissionId ||
                missionManager.CurrentState != MissionState.Experimenting)
                return;

            if (!m_AssembleStepCompleted && filtrationUnit != null && filtrationUnit.IsFilterReady)
            {
                m_AssembleStepCompleted = true;
                AdvanceStep(StepAssembleFilter);
                ShowHint("泥水ボトル", "ろ過筒の上から泥水を注ごう");
            }

            if (m_AssembleStepCompleted && m_PourConditionMet && !m_PourStepCompleted)
            {
                m_PourStepCompleted = true;
                AdvanceStep(StepPourFilter);
                ShowHint("蒸留装置", "ろ過水をフラスコに移して、蒸留しよう！");
            }

            if (m_PourStepCompleted && m_DistillConditionMet && !m_DistillStepCompleted)
            {
                m_DistillStepCompleted = true;
                AdvanceStep(StepDistillWater);

                if (missionManager.CurrentState != MissionState.Result)
                    missionManager.TransitionTo(MissionState.Result);
            }
        }

        void AdvanceStep(string stepId)
        {
            if (missionManager != null)
                missionManager.AdvanceStep(stepId);
        }

        /// <summary>
        /// 進行フラグを初期化する。資材・ボトルの実収集状況（<see cref="FilterLayerItem.IsCollected"/> と
        /// 泥水ボトルの把持履歴）は <see cref="ResetMissionObjects"/> でのみ破棄され、ここでは破棄しない。
        /// </summary>
        /// <param name="preservePreStartCollection">
        /// true のとき、開始前に集められた泥水ボトルの収集状況（と完了済みの収集ステップ）を温存する。
        /// ミッション開始・Gathering 入りで使う。false（既定）は全リセットで、やり直し経路が使う。
        /// </param>
        void ResetRuntimeProgress(bool preservePreStartCollection = false)
        {
            if (!preservePreStartCollection)
            {
                m_BottleCollected = false;
                m_GatherStepCompleted = false;
            }

            m_AssembleStepCompleted = false;
            m_PourConditionMet = false;
            m_PourStepCompleted = false;
            m_DistillConditionMet = false;
            m_DistillStepCompleted = false;
        }

        void RefreshPromptHighlight()
        {
            if (promptUI == null || missionManager == null)
                return;

            var step = missionManager.CurrentStep;
            bool isTarget = step != null && !string.IsNullOrEmpty(step.targetObjectId) &&
                            step.targetObjectId == promptUI.targetObjectId;
            promptUI.SetHighlight(isTarget);
        }

        void ShowHint(string title, string body)
        {
            if (promptUI != null)
                promptUI.ShowTemporaryHint(title, body, k_HintSeconds);
        }
    }
}
