using System.Collections.Generic;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Core.UI;
using UnityEngine;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// ミッション2「重力体感実験」の進行統括。<see cref="MissionControllerBase"/> を継承し、
    /// 3 課題（落下・振り子・投てき）の達成状況を保持して <see cref="MissionManager"/> へ遷移を通知する。
    /// 設計 1-2 の 7 状態フローと 1-3 の完了条件に従う。
    /// </summary>
    public class GravityMissionController : MissionControllerBase
    {
        /// <summary>ステップ ID: 実験器具の収集（Gathering）。</summary>
        public const string StepGatherTools = "gather_gravity_tools";

        /// <summary>ステップ ID: 落下テスト（Experimenting）。</summary>
        public const string StepDropTest = "drop_test";

        /// <summary>ステップ ID: 振り子テスト（Experimenting）。</summary>
        public const string StepPendulumTest = "pendulum_test";

        /// <summary>ステップ ID: 投てきテスト（Experimenting）。</summary>
        public const string StepThrowTest = "throw_test";

        const string k_MissionId = "gravity_experience";
        const float k_HintSeconds = 2.5f;
        const int k_RequiredDistinctGravities = 2;

        [SerializeField] GravityFieldManager gravityFieldManager = null;
        [SerializeField] DropExperimentStation dropStation = null;
        [SerializeField] PendulumExperimentStation pendulumStation = null;
        [SerializeField] TargetThrowStation throwStation = null;
        [SerializeField] ProximityPromptUI promptUI = null;

        /// <summary>任意（設計 1-1 / §3.2 のジャンプ人形）。</summary>
        [SerializeField] Rigidbody springDoll = null;
        [SerializeField] float springDollJumpSpeed = 2.2f;

        readonly HashSet<GravityType> recordedDropGravities = new HashSet<GravityType>();
        readonly HashSet<GravityType> recordedPendulumGravities = new HashSet<GravityType>();
        bool targetHitUnderLowGravity;

        bool m_GatherStepCompleted;
        bool m_DropStepCompleted;
        bool m_PendulumStepCompleted;
        bool m_ThrowStepCompleted;

        /// <summary>このコントローラが担当するミッション ID（常に "gravity_experience"）。</summary>
        public override string MissionId
        {
            get { return k_MissionId; }
        }

        /// <summary>2 種以上の重力で落下時間を計測済みか（課題 1）。</summary>
        public bool IsDropTestCleared
        {
            get { return recordedDropGravities.Count >= k_RequiredDistinctGravities; }
        }

        /// <summary>2 種以上の重力で振り子周期を計測済みか（課題 2）。</summary>
        public bool IsPendulumTestCleared
        {
            get { return recordedPendulumGravities.Count >= k_RequiredDistinctGravities; }
        }

        /// <summary>低重力（地球以外）でターゲットに命中済みか（課題 3）。</summary>
        public bool IsThrowTestCleared
        {
            get { return targetHitUnderLowGravity; }
        }

        void Start()
        {
            // M1／M2 と同じく、シーン配線済みの MissionManager へ自己登録する。
            if (missionManager != null)
            {
                missionManager.RegisterController(this);
            }
        }

        void OnEnable()
        {
            if (dropStation != null)
            {
                dropStation.OnDropMeasured += HandleDropMeasured;
            }

            if (pendulumStation != null)
            {
                pendulumStation.OnPendulumMeasured += HandlePendulumMeasured;
            }

            if (throwStation != null)
            {
                throwStation.OnTargetHit += HandleTargetHit;
            }
        }

        void OnDisable()
        {
            if (dropStation != null)
            {
                dropStation.OnDropMeasured -= HandleDropMeasured;
            }

            if (pendulumStation != null)
            {
                pendulumStation.OnPendulumMeasured -= HandlePendulumMeasured;
            }

            if (throwStation != null)
            {
                throwStation.OnTargetHit -= HandleTargetHit;
            }
        }

        void Update()
        {
            TryCompleteGathering();
            PumpStepProgress();
        }

        /// <summary>ミッション開始時に呼ばれる。進行フラグを初期化し、器具収集ガイドを表示する。</summary>
        /// <param name="data">選択されたミッション定義。</param>
        /// <param name="manager">進行を管理する <see cref="MissionManager"/>。</param>
        public override void OnMissionBegin(MissionData data, MissionManager manager)
        {
            base.OnMissionBegin(data, manager);

            ResetRuntimeProgress();
            ShowHint("重力実験台", "鉄球・重り・ボールを所定の位置へ");
            RefreshPromptHighlight();
        }

        /// <summary>状態遷移時に呼ばれる。状態ごとのガイド表示と重力のリセットを行う。</summary>
        /// <param name="newState">遷移先の状態。</param>
        public override void OnStateEntered(MissionState newState)
        {
            switch (newState)
            {
                case MissionState.Gathering:
                    ResetRuntimeProgress();
                    ShowHint("重力実験台", "鉄球・重り・ボールを所定の位置へ");
                    TryCompleteGathering();
                    break;
                case MissionState.Experimenting:
                    PumpStepProgress();
                    if (!IsDropTestCleared)
                    {
                        ShowHint("落下装置", "重力を変えて鉄球を落とそう");
                    }
                    else if (!IsPendulumTestCleared)
                    {
                        ShowHint("振り子", "スイングボタンで振り子を揺らそう");
                    }
                    else
                    {
                        ShowHint("ターゲット", "低い重力でリングを狙おう");
                    }

                    break;
                case MissionState.Result:
                    ShowHint("結果", "3 つの実験の結果を比べよう");
                    break;
                case MissionState.Completed:
                case MissionState.Idle:
                    // 設計 1-2: 実験エリアを地球重力（9.8）へリセットする。
                    SetGravity(GravityType.Earth);
                    if (promptUI != null)
                    {
                        promptUI.SetHighlight(false);
                    }

                    return;
                default:
                    break;
            }

            RefreshPromptHighlight();
        }

        /// <summary>
        /// ミッション固有オブジェクト（3 ステーション・重力・達成記録）を初期状態へ戻す。
        /// </summary>
        public override void ResetMissionObjects()
        {
            ResetRuntimeProgress();
            SetGravity(GravityType.Earth);

            if (dropStation != null)
            {
                dropStation.ResetStation();
            }

            if (pendulumStation != null)
            {
                pendulumStation.ResetStation();
            }

            if (throwStation != null)
            {
                throwStation.ResetStation();
            }

            if (promptUI != null)
            {
                promptUI.SetHighlight(false);
            }
        }

        /// <summary>
        /// 任意課題：ジャンプ人形ボタン（<c>PressableVRButton.OnPressed</c>）から接続する。
        /// 現在の重力下で一定初速の垂直ジャンプを与え、跳ね上がり方の違いを比較できるようにする。
        /// </summary>
        public void TriggerSpringDollJump()
        {
            if (springDoll == null)
            {
                Debug.LogWarning("[GravityMissionController] ジャンプ人形が未設定です。", this);
                return;
            }

            var velocity = springDoll.linearVelocity;
            velocity.y = springDollJumpSpeed;
            springDoll.linearVelocity = velocity;
            springDoll.WakeUp();
        }

        void HandleDropMeasured(GravityType gravity, float duration)
        {
            recordedDropGravities.Add(gravity);
            PumpStepProgress();
        }

        void HandlePendulumMeasured(GravityType gravity, float period)
        {
            recordedPendulumGravities.Add(gravity);
            PumpStepProgress();
        }

        void HandleTargetHit(GravityType gravity)
        {
            if (gravity != GravityType.Earth)
            {
                targetHitUnderLowGravity = true;
            }

            PumpStepProgress();
        }

        void TryCompleteGathering()
        {
            if (m_GatherStepCompleted || missionManager == null)
            {
                return;
            }

            if (missionManager.CurrentState != MissionState.Gathering)
            {
                return;
            }

            if (dropStation == null || pendulumStation == null || throwStation == null)
            {
                return;
            }

            if (!dropStation.HasBallSocketed || !pendulumStation.HasWeightSocketed || !throwStation.HasBallSocketed)
            {
                return;
            }

            m_GatherStepCompleted = true;
            CompleteStep(StepGatherTools);
            ShowHint("落下装置", "重力を変えて鉄球を落とそう");
        }

        void PumpStepProgress()
        {
            if (missionManager == null)
            {
                return;
            }

            if (missionManager.CurrentState != MissionState.Experimenting)
            {
                return;
            }

            if (!m_DropStepCompleted && IsDropTestCleared)
            {
                m_DropStepCompleted = true;
                CompleteStep(StepDropTest);
                ShowHint("振り子", "スイングボタンで振り子を揺らそう");
            }

            if (!m_PendulumStepCompleted && IsPendulumTestCleared)
            {
                m_PendulumStepCompleted = true;
                CompleteStep(StepPendulumTest);
                ShowHint("ターゲット", "低い重力でリングを狙おう");
            }

            if (!m_ThrowStepCompleted && IsThrowTestCleared)
            {
                m_ThrowStepCompleted = true;
                CompleteStep(StepThrowTest);
                ShowHint("結果", "3 つの実験がそろったよ！");
            }

            if (m_DropStepCompleted && m_PendulumStepCompleted && m_ThrowStepCompleted &&
                missionManager.CurrentState != MissionState.Result)
            {
                // 3 課題すべて達成（設計 1-3 の完了条件）→ Result へ。
                RequestTransition(MissionState.Result);
            }
        }

        void SetGravity(GravityType type)
        {
            if (gravityFieldManager == null)
            {
                gravityFieldManager = FindFirstObjectByType<GravityFieldManager>();
            }

            if (gravityFieldManager != null)
            {
                gravityFieldManager.SetGravity(type);
            }
        }

        void ResetRuntimeProgress()
        {
            recordedDropGravities.Clear();
            recordedPendulumGravities.Clear();
            targetHitUnderLowGravity = false;

            m_GatherStepCompleted = false;
            m_DropStepCompleted = false;
            m_PendulumStepCompleted = false;
            m_ThrowStepCompleted = false;
        }

        void RefreshPromptHighlight()
        {
            if (promptUI == null || missionManager == null)
            {
                return;
            }

            var step = missionManager.CurrentStep;
            bool isTarget = step != null && !string.IsNullOrEmpty(step.targetObjectId) &&
                            step.targetObjectId == promptUI.targetObjectId;
            promptUI.SetHighlight(isTarget);
        }

        void ShowHint(string title, string body)
        {
            if (promptUI != null)
            {
                promptUI.ShowTemporaryHint(title, body, k_HintSeconds);
            }
        }
    }
}
