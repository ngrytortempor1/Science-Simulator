namespace PlanetSurvival.Core.Data
{
    /// <summary>
    /// ミッションの進行状態。状態機械 (MissionManager) が遷移を管理する。
    /// </summary>
    public enum MissionState
    {
        /// <summary>待機：コンソールでミッション未選択。</summary>
        Idle,

        /// <summary>受注・説明：目的と「予想」を確認し開始ボタンを押す。</summary>
        Briefing,

        /// <summary>探索・収集：惑星エリアで泥水ボトル・ろ過資材を集める。</summary>
        Gathering,

        /// <summary>実験フェーズ：ろ過装置組立→注水→蒸留加熱・冷却。</summary>
        Experimenting,

        /// <summary>結果確認：飲み水完成の判定・視覚フィードバック。</summary>
        Result,

        /// <summary>原理解説：「予想 → 結果 → 原理」の 3 段階解説を閲覧。</summary>
        Explanation,

        /// <summary>完了：ミッションクリア記録・次ミッションまたはリセット待ち。</summary>
        Completed
    }
}
