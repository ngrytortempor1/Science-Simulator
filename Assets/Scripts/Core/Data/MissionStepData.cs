using System;
using UnityEngine;

namespace PlanetSurvival.Core.Data
{
    /// <summary>
    /// ミッション内の 1 ステップの定義。ガイド文と誘導対象を持つ。
    /// </summary>
    [Serializable]
    public class MissionStepData
    {
        /// <summary>ステップ識別子 (例: "gather_materials")。</summary>
        public string stepId;

        /// <summary>紐づく大状態 (Gathering / Experimenting 等)。</summary>
        public MissionState associatedState;

        /// <summary>ProximityPromptUI 見出し（全角 12 文字以内推奨）。</summary>
        public string shortGuideTitle;

        /// <summary>ProximityPromptUI 本文（全角 24 文字 × 2 行以内）。</summary>
        [TextArea(1, 2)]
        public string shortGuideBody;

        /// <summary>このステップで強調・誘導する対象オブジェクト ID。</summary>
        public string targetObjectId;
    }
}
