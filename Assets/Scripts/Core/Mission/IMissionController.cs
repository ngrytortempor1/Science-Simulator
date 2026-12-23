using PlanetSurvival.Core.Data;

namespace PlanetSurvival.Core.Mission
{
    /// <summary>選択中の実験だけがコンソールに返す、その回の観測結果。</summary>
    public interface IMissionObservations
    {
        string GetResultText();
        string GetExplanationText();
    }

    /// <summary>
    /// ミッション固有ロジックの契約。MissionManager は missionId で照合して呼び出す。
    /// </summary>
    public interface IMissionController
    {
        /// <summary>このコントローラが担当するミッション識別子。</summary>
        string MissionId { get; }

        /// <summary>ミッション開始時（Briefing → Gathering 遷移直前）に呼ばれる。</summary>
        /// <param name="data">選択中ミッションの定義。</param>
        /// <param name="manager">呼び出し元の MissionManager。</param>
        void OnMissionBegin(MissionData data, MissionManager manager);

        /// <summary>状態遷移直後に呼ばれる。</summary>
        /// <param name="newState">遷移後の状態。</param>
        void OnStateEntered(MissionState newState);

        /// <summary>ミッション固有オブジェクトを初期状態へ戻す。</summary>
        void ResetMissionObjects();
    }
}
