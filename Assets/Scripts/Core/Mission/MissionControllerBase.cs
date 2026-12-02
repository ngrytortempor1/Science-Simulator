using PlanetSurvival.Core.Data;
using UnityEngine;

namespace PlanetSurvival.Core.Mission
{
    /// <summary>
    /// M2/M3 用の共通基底。M1 既存コントローラはこれを継承しない（改変ゼロ）。
    /// ミッション開始時に <see cref="MissionManager"/> を注入し、状態遷移・ステップ進行の
    /// 通知経路をテンプレートメソッド化して派生クラスの定型コード重複を排除する。
    /// </summary>
    /// <remarks>
    /// MissionManager への通知方法（全ミッション共通の規約）:
    /// Gathering 完了は <see cref="MissionManager.AdvanceStep"/>（steps 表の消費で自動遷移）、
    /// 実験成功条件の達成は <see cref="MissionManager.TransitionTo"/> を直接呼ぶ。
    /// どちらも <see cref="RequestTransition"/> / <see cref="CompleteStep"/> 経由で行う。
    /// コントローラの登録（<see cref="MissionManager.RegisterController"/>）は Unity のライフサイクル
    /// メソッドを基底で占有しないため、派生クラスまたは SceneBuilder 側で行う。
    /// </remarks>
    public abstract class MissionControllerBase : MonoBehaviour, IMissionController
    {
        /// <summary>OnMissionBegin で注入される進行管理。シーン配線でも設定可能。</summary>
        [SerializeField] protected MissionManager missionManager;

        /// <summary>選択中ミッション定義（OnMissionBegin で設定）。</summary>
        protected MissionData currentData;

        /// <summary>このコントローラが担当するミッション識別子。</summary>
        public abstract string MissionId { get; }

        /// <summary>
        /// ミッション開始時（Briefing → Gathering 遷移直前）に呼ばれる。
        /// </summary>
        /// <param name="data">選択中ミッションの定義。</param>
        /// <param name="manager">呼び出し元の <see cref="MissionManager"/>。</param>
        public virtual void OnMissionBegin(MissionData data, MissionManager manager)
        {
            currentData = data;
            if (manager != null)
            {
                missionManager = manager;
            }
        }

        /// <summary>状態遷移直後に呼ばれる。</summary>
        /// <param name="newState">遷移後の状態。</param>
        public abstract void OnStateEntered(MissionState newState);

        /// <summary>ミッション固有オブジェクトを初期状態へ戻す。</summary>
        public abstract void ResetMissionObjects();

        /// <summary>
        /// 指定状態への遷移を <see cref="MissionManager"/> へ要求する。
        /// （同一状態への遷移は MissionManager 側で無視される）
        /// </summary>
        /// <param name="nextState">遷移先の状態。</param>
        protected void RequestTransition(MissionState nextState)
        {
            if (missionManager != null)
            {
                missionManager.TransitionTo(nextState);
            }
        }

        /// <summary>
        /// ステップ完了を <see cref="MissionManager"/> へ通知する。
        /// 全ステップ消費時は MissionManager が次状態へ自動遷移する。
        /// </summary>
        /// <param name="stepId">完了したステップの識別子。</param>
        protected void CompleteStep(string stepId)
        {
            if (missionManager != null)
            {
                missionManager.AdvanceStep(stepId);
            }
        }
    }
}
