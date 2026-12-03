using System;
using PlanetSurvival.Missions.WaterPurification;
using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// ガイドステップの完了条件の種類。どのイベントでこのステップが完了するかを表す。
    /// </summary>
    public enum GuideCompletionSource
    {
        /// <summary>台詞（<c>mainLines</c>）の再生終了で自動進行。</summary>
        AutoAdvance = 0,

        /// <summary>MissionManager のステップ完了（stepId 一致）で完了。</summary>
        MissionStepEvent = 1,

        /// <summary>ろ過ソケットへの装着（layerType 一致）で完了。</summary>
        LayerSocketInserted = 2,

        /// <summary>コンソールへの近接（半径以内）で完了。</summary>
        ConsoleProximity = 3,

        /// <summary>ミッション完了（Completed 遷移）で完了。</summary>
        MissionCompleted = 4,

        /// <summary>指定 distanceTargetId から distanceMeters 以内への接近で完了。distanceTargetId 未設定時はコンソール。</summary>
        Distance = 5,

        /// <summary>ミッション受注（Briefing 遷移）で完了。</summary>
        MissionStarted = 6
    }

    /// <summary>
    /// ガイド 1 ステップぶんの定義。字幕・ヒント・誘導対象 ID を保持する。
    /// </summary>
    /// <remarks>
    /// Phase 1 では <see cref="markerTargetId"/> / <see cref="highlightTargetIds"/> / holdNextTargetId は
    /// データとして保持するのみで、解決・表示は行わない（Phase 2 の GuideTargetRegistry が消費する）。
    /// </remarks>
    [Serializable]
    public class GuideStepData
    {
        /// <summary>ステップ識別子（例: "M1_01"）。</summary>
        public string stepId;

        /// <summary>このステップを完了とみなすイベント種別。</summary>
        public GuideCompletionSource completionSource = GuideCompletionSource.MissionStepEvent;

        /// <summary>
        /// 完了判定に使う識別子。
        /// <see cref="GuideCompletionSource.MissionStepEvent"/> では MissionManager の stepId（例: "gather_materials"）、
        /// <see cref="GuideCompletionSource.LayerSocketInserted"/> では未使用（<see cref="completionLayer"/> を使う）。
        /// </summary>
        public string completionId;

        /// <summary><see cref="GuideCompletionSource.LayerSocketInserted"/> 用の層種別。</summary>
        public FilterLayerType completionLayer = FilterLayerType.Cloth;

        /// <summary>メイン字幕台詞。</summary>
        public GuideLine[] mainLines = Array.Empty<GuideLine>();

        /// <summary>1 段目のヒント台詞（<see cref="hintDelaySeconds"/> 進展なしで表示）。</summary>
        public GuideLine[] hintLines1 = Array.Empty<GuideLine>();

        /// <summary>2 段目のヒント台詞（さらに既定秒数進展なしで表示）。</summary>
        public GuideLine[] hintLines2 = Array.Empty<GuideLine>();

        /// <summary>1 段目ヒントまでの無進展秒数。</summary>
        public float hintDelaySeconds = 25f;

        /// <summary>1 段目から 2 段目ヒントまでの追加無進展秒数。</summary>
        public float hint2AdditionalSeconds = 30f;

        /// <summary>収集対象の総数（0 なら「あと◯つ」表示をしない）。</summary>
        public int progressTotal;

        /// <summary>進捗表示の書式。{0} に残数が入る。</summary>
        public string progressFormat = "あと{0}つ";

        /// <summary>誘導マーカー対象 ID（Phase 2 で解決）。</summary>
        public string markerTargetId;

        /// <summary>ハイライト対象 ID 群（Phase 2 で解決）。</summary>
        public string[] highlightTargetIds = Array.Empty<string>();

        /// <summary>
        /// 次の装着先など「保持したまま誘導する」対象 ID（Phase 2 で解決）。
        /// </summary>
        public string holdNextTargetId;

        /// <summary><see cref="GuideCompletionSource.Distance"/> 用の距離目標 ID（未設定時はコンソール）。</summary>
        public string distanceTargetId;

        /// <summary><see cref="GuideCompletionSource.Distance"/> 用の到達半径（メートル）。</summary>
        public float distanceMeters;

        /// <summary>
        /// 進捗の残数から字幕を組み立てる。進捗対象でない場合は null。
        /// </summary>
        /// <param name="remaining">残りの収集数。</param>
        public string FormatProgress(int remaining)
        {
            if (progressTotal <= 0 || string.IsNullOrEmpty(progressFormat)) return null;
            return string.Format(progressFormat, Mathf.Max(0, remaining));
        }
    }
}
