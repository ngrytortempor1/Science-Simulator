using System;
using UnityEngine;

namespace PlanetSurvival.Missions.Chemical
{
    /// <summary>
    /// 反応の識別子。未定義ペア（照合結果なし）は <see cref="None"/>。
    /// </summary>
    public enum ChemicalReactionId
    {
        /// <summary>未定義ペア。演出も進行カウントも行わない（設計 2-2 の注記）。</summary>
        None = 0,

        /// <summary>組 1: 有毒ガス（塩素ガス）発生。</summary>
        ToxicGas = 1,

        /// <summary>組 2: 急激な発熱・突沸。</summary>
        HeatSurge = 2,

        /// <summary>組 3: 対照実験（安全な二酸化炭素の泡）。</summary>
        SafeControl = 3
    }

    /// <summary>
    /// 反応 1 組の定義。ScriptableObject 化はせず <see cref="ChemicalReactionTable"/> のリストで保持する。
    /// 数値（<see cref="bubbleIntensity"/> 等）とフラグは設計 2-2 / 3-1 の VFX 割り当てをそのまま写す。
    /// </summary>
    [Serializable]
    public class ChemicalReactionData
    {
        /// <summary>反応識別子。</summary>
        public ChemicalReactionId reactionId = ChemicalReactionId.None;

        /// <summary>組成 1 種目。</summary>
        public ChemicalType typeA = ChemicalType.ChlorineBleach;

        /// <summary>組成 2 種目（<see cref="typeA"/> と順序不同で照合する）。</summary>
        public ChemicalType typeB = ChemicalType.AcidCleaner;

        /// <summary>表示名（例: 有毒ガス発生）。</summary>
        [TextArea(1, 2)]
        public string reactionName = string.Empty;

        /// <summary>BubbleEffect の強度（組 1=0.9 / 組 2=1.0 / 組 3=0.5）。</summary>
        [Range(0f, 2f)]
        public float bubbleIntensity;

        /// <summary>SteamEffect（ガス・白煙）を使うか。組 1（黄緑バリアント）/ 組 2（白）= true。</summary>
        public bool useSteam;

        /// <summary>HeaterGlowEffect（発熱）を使うか。組 2 のみ true。</summary>
        public bool useHeaterGlow;

        /// <summary>SplashEffect（突沸の飛沫）を使うか。組 2 のみ true。</summary>
        public bool useSplash;

        /// <summary>危険反応か（組 1・組 2 = true、組 3 = false）。</summary>
        public bool isDangerous;

        /// <summary>解説文（設計 2-2 の「判定種別・解説ポイント」を表示・記録用に保持する任意項目）。</summary>
        [TextArea(2, 3)]
        public string description = string.Empty;

        /// <summary>定義済みの反応か（<see cref="ChemicalReactionId.None"/> 以外）。</summary>
        public bool IsDefined => reactionId != ChemicalReactionId.None;

        /// <summary>
        /// 2 種の薬品がこの組成と一致するか（順序不同）。
        /// </summary>
        /// <param name="a">薬品 1。</param>
        /// <param name="b">薬品 2。</param>
        /// <returns>順序を問わず (a, b) が (typeA, typeB) と一致すれば true。</returns>
        public bool Matches(ChemicalType a, ChemicalType b)
        {
            return (typeA == a && typeB == b) || (typeA == b && typeB == a);
        }
    }
}
