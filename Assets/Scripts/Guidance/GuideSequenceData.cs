using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// ガイドシーケンス（導入・ミッション 1 件ぶん）の定義。ステップ表と距離判定の共通パラメータを保持する。
    /// </summary>
    [CreateAssetMenu(fileName = "GuideSequence_New", menuName = "PlanetSurvival/Guide Sequence")]
    public class GuideSequenceData : ScriptableObject
    {
        /// <summary>シーケンス識別子（例: "intro", "water_purification"）。</summary>
        [Header("識別情報")]
        public string sequenceId;

        /// <summary>対象ミッション ID。導入シーケンスは空文字でよい。</summary>
        public string missionId;

        /// <summary>話者名（字幕の左上に表示する）。</summary>
        public string speakerName = "AI ナビ";

        /// <summary>全ミッション完了時の祝福台詞。</summary>
        [Header("全クリア")]
        public GuideLine[] allClearedLines = Array.Empty<GuideLine>();

        /// <summary>ステップ定義（表の上から順に進行する）。</summary>
        [Header("ステップ")]
        public List<GuideStepData> steps = new List<GuideStepData>();

        /// <summary>コンソール近接の判定半径（メートル）。B-1 の毎フレーム距離ポーリングに使う。</summary>
        [Header("距離判定")]
        public float consoleProximityRadius = 2.5f;

        /// <summary>導入をスキップしてコンソール誘導へ進める接近半径（メートル）。</summary>
        public float introSkipRadius = 3.0f;

        /// <summary>コンソール誘導（GuideToConsole）のヒント発火までの秒数。</summary>
        public float consoleHintSeconds = 20f;

        /// <summary>stepId でステップを検索する。無ければ null。</summary>
        /// <param name="stepId">検索するステップ ID。</param>
        public GuideStepData FindStep(string stepId)
        {
            if (steps == null || string.IsNullOrEmpty(stepId)) return null;

            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                if (step == null) continue;
                if (string.Equals(step.stepId, stepId, StringComparison.Ordinal)) return step;
            }

            return null;
        }
    }
}
