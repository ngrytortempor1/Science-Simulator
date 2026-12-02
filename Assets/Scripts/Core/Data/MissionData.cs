using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Core.Data
{
    /// <summary>
    /// ミッション 1 件の静的定義を保持する ScriptableObject。
    /// </summary>
    [CreateAssetMenu(fileName = "Mission_New", menuName = "PlanetSurvival/Mission Data")]
    public class MissionData : ScriptableObject
    {
        /// <summary>ミッション識別子 (例: "water_purification")。</summary>
        [Header("識別情報")]
        public string missionId;

        /// <summary>コンソール表示順 (1, 2, 3...)。</summary>
        public int displayOrder;

        /// <summary>true: 開始可能 / false: 「準備中」表示のみ。</summary>
        public bool isImplemented = false;

        /// <summary>コンソール表示名。</summary>
        [Header("コンソール表示情報")]
        public string title;

        /// <summary>概要（中学生向け 2〜3 行）。</summary>
        [TextArea(2, 4)]
        public string summary;

        /// <summary>目的（例: 惑星の泥水から飲める水を作ろう！）。</summary>
        [TextArea(2, 3)]
        public string objective;

        /// <summary>コンソール UI のアクセント色。</summary>
        public Color accentColor = new Color(0.15f, 0.72f, 0.95f);

        /// <summary>シーン上のハイライト / 誘導対象 ID。</summary>
        [Header("シーン内ターゲット参照")]
        public string[] targetObjectIds = Array.Empty<string>();

        /// <summary>ミッション内ステップ定義。</summary>
        [Header("ステップ定義")]
        public List<MissionStepData> steps = new List<MissionStepData>();

        /// <summary>予想：実験前に考える問いかけ。</summary>
        [Header("原理解説（予想 → 結果 → 原理）")]
        [TextArea(2, 4)]
        public string predictionText;

        /// <summary>結果：今回の実験で起きた事実。</summary>
        [TextArea(2, 4)]
        public string resultText;

        /// <summary>原理：理科の仕組み（ろ過と蒸留の違い等）。</summary>
        [TextArea(3, 6)]
        public string principleText;
    }
}
