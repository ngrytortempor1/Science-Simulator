using PlanetSurvival.Core.Interaction;
using PlanetSurvival.Missions.Gravity;
using UnityEngine;

namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// ステーションの物理ボタン（<see cref="PressableVRButton"/>）と操作対象を結線する小さな結線役。
    /// </summary>
    /// <remarks>
    /// <see cref="PressableVRButton.OnPressed"/> は UnityEvent ではなく C# の <c>event Action</c> のため、
    /// Editor のシーン生成時に永続リスナーを登録できない。SceneBuilder が本コンポーネントを
    /// ボタン GameObject へ AddComponent し、実行時に OnPressed を購読して対象 API を呼ぶ。
    /// </remarks>
    public class StationButtonBinder : MonoBehaviour
    {
        /// <summary>ボタンに割り当てる操作。</summary>
        public enum StationCommand
        {
            /// <summary>何もしない。</summary>
            None = 0,

            /// <summary>重力を地球へ切り替える。</summary>
            GravityEarth = 1,

            /// <summary>重力を火星へ切り替える。</summary>
            GravityMars = 2,

            /// <summary>重力を月へ切り替える。</summary>
            GravityMoon = 3,

            /// <summary>鉄球を落下させる。</summary>
            DropBall = 4,

            /// <summary>振り子のスイングを開始する。</summary>
            StartSwing = 5,

            /// <summary>投てきボールをトレイへ戻す。</summary>
            RecallBall = 6,

            /// <summary>ジャンプ人形を跳ねさせる。</summary>
            SpringDollJump = 7
        }

        [SerializeField] StationCommand command = StationCommand.None;

        [Header("対象（コマンドに応じて必要なものだけ設定）")]
        [SerializeField] PressableVRButton button = null;
        [SerializeField] GravityFieldManager gravityFieldManager = null;
        [SerializeField] DropExperimentStation dropStation = null;
        [SerializeField] PendulumExperimentStation pendulumStation = null;
        [SerializeField] TargetThrowStation throwStation = null;
        [SerializeField] GravityMissionController gravityController = null;

        public StationCommand Command => command;

        void Awake()
        {
            if (button == null) button = GetComponent<PressableVRButton>();
        }

        void OnEnable()
        {
            if (button != null) button.OnPressed += Execute;
        }

        void OnDisable()
        {
            if (button != null) button.OnPressed -= Execute;
        }

        /// <summary>
        /// コマンドを実行する（ボタン押下時に呼ばれる）。
        /// </summary>
        public void Execute()
        {
            switch (command)
            {
                case StationCommand.GravityEarth:
                    SetGravity(GravityType.Earth);
                    break;
                case StationCommand.GravityMars:
                    SetGravity(GravityType.Mars);
                    break;
                case StationCommand.GravityMoon:
                    SetGravity(GravityType.Moon);
                    break;
                case StationCommand.DropBall:
                    if (dropStation != null && (gravityController == null || gravityController.CanMeasure))
                        dropStation.TriggerDrop();
                    break;
                case StationCommand.StartSwing:
                    if (pendulumStation != null && (gravityController == null || gravityController.CanMeasure))
                        pendulumStation.StartSwing();
                    break;
                case StationCommand.RecallBall:
                    if (throwStation != null) throwStation.RecallBall();
                    // 手で外した鉄球も高い受け口へ戻せる。落下中や手で持っている球は奪わない。
                    if (dropStation != null && !dropStation.IsMeasuring) dropStation.PrepareBall();
                    break;
                case StationCommand.SpringDollJump:
                    if (gravityController != null) gravityController.TriggerSpringDollJump();
                    break;
                default:
                    break;
            }
        }

        void SetGravity(GravityType type)
        {
            if (gravityFieldManager != null) gravityFieldManager.SetGravity(type);
        }
    }
}
