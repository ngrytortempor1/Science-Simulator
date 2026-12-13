using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Core.UI;
using PlanetSurvival.Feedback;
using UnityEngine;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// ミッション2「重力体感実験」の進行統括。<see cref="MissionControllerBase"/> を継承し、
    /// 3 課題（落下・振り子・投てき）の達成状況を保持して <see cref="MissionManager"/> へ遷移を通知する。
    /// 設計 1-2 の 7 状態フローと 1-3 の完了条件に従う。
    /// </summary>
    public class GravityMissionController : MissionControllerBase, IMissionObservations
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

        [SerializeField] GravityFieldManager gravityFieldManager = null;
        [SerializeField] DropExperimentStation dropStation = null;
        [SerializeField] PendulumExperimentStation pendulumStation = null;
        [SerializeField] TargetThrowStation throwStation = null;
        [SerializeField] ProximityPromptUI promptUI = null;
        [SerializeField] AudioClip pendulumTick = null;

        /// <summary>任意（設計 1-1 / §3.2 のジャンプ人形）。</summary>
        [SerializeField] Rigidbody springDoll = null;
        [SerializeField] float springDollJumpSpeed = 2.2f;

        GravityNotebook m_Book;
        GravityWorkbenchView m_View;
        int m_LastState = -1;
        string m_Feedback;
        float m_FeedbackUntil;

        public override string MissionId => k_MissionId;
        public bool IsDropTestCleared => m_Book != null && m_Book.DropsComplete;
        public bool IsPendulumTestCleared => m_Book != null && m_Book.SwingsComplete;
        public bool IsThrowTestCleared => m_Book != null && m_Book.TargetHit;
        public bool CanMeasure => isActiveAndEnabled && InState(MissionState.Experimenting) && m_Book != null;

        bool InState(MissionState state)
        {
            return missionManager != null && missionManager.CurrentMission?.missionId == MissionId &&
                   missionManager.CurrentState == state;
        }

        void Start()
        {
            if (missionManager != null) missionManager.RegisterController(this);
        }

        void OnEnable()
        {
            if (dropStation != null)
            {
                dropStation.OnDropMeasured += HandleDropMeasured;
                dropStation.OnInterrupted += ReportInterruption;
            }
            if (pendulumStation != null)
            {
                pendulumStation.OnGateCrossed += HandleGateCrossed;
                pendulumStation.OnPendulumMeasured += HandlePendulumMeasured;
                pendulumStation.OnInterrupted += ReportInterruption;
            }
            if (throwStation != null) throwStation.OnTargetHit += HandleTargetHit;
            m_LastState = -1;
        }

        void OnDisable()
        {
            if (dropStation != null)
            {
                dropStation.OnDropMeasured -= HandleDropMeasured;
                dropStation.OnInterrupted -= ReportInterruption;
            }
            if (pendulumStation != null)
            {
                pendulumStation.OnGateCrossed -= HandleGateCrossed;
                pendulumStation.OnPendulumMeasured -= HandlePendulumMeasured;
                pendulumStation.OnInterrupted -= ReportInterruption;
            }
            if (throwStation != null) throwStation.OnTargetHit -= HandleTargetHit;
            m_View?.Show(false);
        }

        public override void OnMissionBegin(MissionData data, MissionManager manager)
        {
            base.OnMissionBegin(data, manager);
            if (gravityFieldManager == null) gravityFieldManager = FindFirstObjectByType<GravityFieldManager>();
            m_Book = new GravityNotebook(dropStation != null ? dropStation.MeasurementDistance : 0);
            m_Feedback = null;
            if (dropStation != null) dropStation.PrepareBall();
            if (throwStation != null) throwStation.RecallBall();
            if (m_View == null) m_View = new GravityWorkbenchView(transform, dropStation);
        }

        public override void OnStateEntered(MissionState newState)
        {
            m_LastState = -1;
            switch (newState)
            {
                case MissionState.Gathering:
                    gravityFieldManager?.SetGravity(GravityType.Earth);
                    if (promptUI != null)
                    {
                        promptUI.SetForcedHidden(false);
                        promptUI.SetHighlight(true);
                    }
                    break;
                case MissionState.Experimenting:
                case MissionState.Result:
                    // 開始前や終了時に進行中の試行を次の区間に持ち込まない。
                    if (dropStation != null && dropStation.IsMeasuring) dropStation.ResetStation();
                    if (pendulumStation != null && pendulumStation.IsMeasuring) pendulumStation.StopSwing();
                    break;
                case MissionState.Idle:
                case MissionState.Completed:
                    gravityFieldManager?.SetGravity(GravityType.Earth);
                    m_View?.Show(false);
                    if (promptUI != null)
                    {
                        promptUI.SetForcedHidden(true);
                        promptUI.SetHighlight(false);
                        promptUI.SetPrompt("", "");
                    }
                    break;
            }
        }

        public override void ResetMissionObjects()
        {
            m_Book = null;
            m_Feedback = null;
            m_View?.Show(false);
            if (dropStation != null) dropStation.ResetStation();
            if (pendulumStation != null) pendulumStation.ResetStation();
            if (throwStation != null) throwStation.ResetStation();
            if (gravityFieldManager != null) gravityFieldManager.SetGravity(GravityType.Earth);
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
            if (!CanMeasure) return;
            if (!m_Book.RecordDrop(gravity, dropStation.LastDistance, duration))
            {
                ReportInterruption("距離が変わりました。リセットして計り直そう");
                return;
            }
            Record(gravity, "落下", duration);
        }

        void HandleGateCrossed(PendulumPass pass, Vector3 position)
        {
            var audio = AudioPlaybackService.Instance;
            if (!CanMeasure || audio == null || !audio.isActiveAndEnabled || pendulumTick == null) return;
            // 同じ向きなら同じ高さ。途中だけ低い音。通過の文字表示と計測は音の有無に依存しない。
            audio.PlayIfFree(pendulumTick, position, pass == PendulumPass.Half ? .75f : 1f, .28f);
        }

        void HandlePendulumMeasured(GravityType gravity, float period)
        {
            if (!CanMeasure || !m_Book.RecordSwing(gravity, period)) return;
            Record(gravity, "振り子 1 往復", period);
        }

        void Record(GravityType planet, string action, float seconds)
        {
            Feedback(System.FormattableString.Invariant($"記録   {GravityNotebook.Name(planet)}・{action}   {seconds:F2} 秒"));
            AdvanceReadySteps();
        }

        void HandleTargetHit(GravityType gravity)
        {
            if (!CanMeasure) return;
            m_Book.RecordTarget(gravity);
            Feedback(gravity == GravityType.Earth ? "地球で命中！ 次は火星か月で" : "低重力で命中！ 記録したよ");
            AdvanceReadySteps();
        }

        void AdvanceReadySteps()
        {
            // 自由に試せるが、MissionManager への完了通知は必ず課題順。先に命中しても飛び級しない。
            if (m_Book.DropsComplete && missionManager.CurrentStep?.stepId == StepDropTest)
                CompleteStep(StepDropTest);
            if (m_Book.SwingsComplete && missionManager.CurrentStep?.stepId == StepPendulumTest)
                CompleteStep(StepPendulumTest);
            if (m_Book.Complete && missionManager.CurrentStep?.stepId == StepThrowTest)
                CompleteStep(StepThrowTest);
        }

        void ReportInterruption(string reason)
        {
            if (CanMeasure) Feedback("未記録   " + reason);
        }

        void Feedback(string text)
        {
            m_Feedback = text;
            m_FeedbackUntil = Time.unscaledTime + k_HintSeconds;
            m_LastState = -1;
        }

        void LateUpdate()
        {
            if (m_Book == null || m_View == null || gravityFieldManager == null ||
                dropStation == null || pendulumStation == null || throwStation == null) return;
            bool gathering = InState(MissionState.Gathering);
            if (!gathering && !CanMeasure && !InState(MissionState.Result) && !InState(MissionState.Explanation)) return;

            bool iron = dropStation.HasBallSocketed;
            bool weight = pendulumStation.HasWeightSocketed;
            bool ball = throwStation.HasBallSocketed;
            if (gathering && iron && weight && ball)
            {
                CompleteStep(StepGatherTools);
                gathering = InState(MissionState.Gathering);
            }

            var planet = gravityFieldManager.CurrentGravityType;
            int state = ((int)planet << 6) | (iron ? 1 : 0) | (weight ? 2 : 0) | (ball ? 4 : 0) |
                        (dropStation.IsMeasuring ? 8 : 0) | (pendulumStation.IsMeasuring ? 16 : 0) |
                        (dropStation.IsReturning ? 32 : 0) | ((int)pendulumStation.CurrentPass << 8);
            if (m_Feedback != null && Time.unscaledTime >= m_FeedbackUntil)
            {
                m_Feedback = null;
                m_LastState = -1;
            }
            if (m_LastState == state) return;
            m_LastState = state;

            string stage;
            string next;
            string status;
            if (gathering)
            {
                stage = "準備";
                next = !iron ? "鉄球を離して「球を戻す」を押そう" : !weight ? "台の重りを右の振り子の先へ" : "「球を戻す」でトレイにボールを戻そう";
                status = "予想   地球から月へ。落下の時間はどう変わる？";
            }
            else if (!CanMeasure)
            {
                stage = "観測完了";
                next = "拠点のコンソールで原理を確かめよう";
                status = m_Book.Comparison();
            }
            else
            {
                stage = $"落下 {m_Book.DropPlanets} 天体   振り子 {m_Book.SwingPlanets} 天体   リング {(m_Book.TargetHit ? "達成" : "未達成")}";
                next = NextAction(planet, iron, weight);
                status = m_Book.SwingsComplete ? m_Book.SwingComparison() :
                         m_Book.DropsComplete ? m_Book.Comparison() : "同じ天体でくり返すと平均が出るよ。2 天体で比べよう";
            }

            m_View.Show(true);
            m_View.Render(m_Book, planet, stage, next, m_Feedback ?? status,
                !weight && (gathering || CanMeasure), pendulumStation);
            if (promptUI != null)
                promptUI.SetPrompt(GravityNotebook.Name(planet) + " の重力", next);
        }

        string NextAction(GravityType planet, bool iron, bool weight)
        {
            if (dropStation.IsMeasuring && pendulumStation.IsMeasuring) return "落下と振り子を計測中。重力を変えずに見よう";
            if (dropStation.IsMeasuring) return "落下を計測中。鉄球がゲートを通るまで待とう";
            if (pendulumStation.IsMeasuring)
            {
                if (pendulumStation.CurrentPass == PendulumPass.Start) return "1 回目。ここから 1 往復の時間を計るよ";
                if (pendulumStation.CurrentPass == PendulumPass.Half) return "2 回目は逆向き。まだ半分、もう一度待とう";
                return "振り子の一番下に注目。同じ向きで 1 往復だよ";
            }
            if (!m_Book.DropsComplete)
            {
                if (dropStation.IsReturning) return "鉄球は自動で戻るよ。次はどの天体にする？";
                if (!iron) return "鉄球を離して「球を戻す」を押そう";
                if (m_Book.Drop(planet).Count > 0) return "別の天体に切り替えて「落下」を押そう";
                return "「落下」を押して、鉄球が落ちる時間を計ろう";
            }
            if (!m_Book.SwingsComplete)
            {
                if (!weight) return "振り子の先に重りを戻そう";
                if (m_Book.Swing(planet).Count > 0) return "別の天体に切り替えて「振り子」を押そう";
                return "「振り子」を押して 1 往復の時間を計ろう";
            }
            return planet == GravityType.Earth ? "火星か月に切り替えてリングに挑戦しよう"
                : "左のリングにボールを投げよう。外れたら「球を戻す」";
        }

        public string GetResultText() => m_Book?.ResultText() ?? "まだ観測していません";

        public string GetExplanationText()
        {
            if (m_Book == null) return "まだ観測していません";
            return m_Book.Comparison() + "\n" + m_Book.SwingComparison() + "\n\n" +
                   "重力が弱いと加速しにくく、落下も振り子も\n" +
                   "ゆっくりになる。同じ装置なら、重力が\n" +
                   "4 分の 1 になると、時間はどちらも 2 倍。\n" +
                   "計測と理論に差があるのはなぜだろう？";
        }
    }
}
