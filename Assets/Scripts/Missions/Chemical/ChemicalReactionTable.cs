using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Missions.Chemical
{
    /// <summary>
    /// 薬品 2 種の組み合わせ → 反応定義の照合表。全 3 組を保持し、未定義ペアは
    /// <see cref="ChemicalReactionId.None"/> のデータを返す（設計 2-2）。
    /// 生成は SceneBuilder（W6-10 / §3.6）が行う。
    /// </summary>
    [CreateAssetMenu(fileName = "ChemicalReactionTable", menuName = "PlanetSurvival/Chemical Reaction Table")]
    public class ChemicalReactionTable : ScriptableObject
    {
        /// <summary>未定義ペアの表示名（設計 2-2 の注記文言）。</summary>
        public const string UndefinedReactionName = "目立った危険反応なし";

        /// <summary>反応定義のリスト（順序不同で照合する）。SceneBuilder が直接設定する。</summary>
        public List<ChemicalReactionData> reactions = new List<ChemicalReactionData>();

        ChemicalReactionData m_UndefinedReaction;

        /// <summary>
        /// 薬品 2 種の組み合わせを照合する。
        /// </summary>
        /// <param name="a">薬品 1。</param>
        /// <param name="b">薬品 2（順序不同）。</param>
        /// <returns>一致した反応定義。未定義ペアの場合は <see cref="ChemicalReactionId.None"/> の共有インスタンス。</returns>
        public ChemicalReactionData Lookup(ChemicalType a, ChemicalType b)
        {
            if (reactions != null)
            {
                for (int i = 0; i < reactions.Count; i++)
                {
                    var reaction = reactions[i];
                    if (reaction == null) continue;
                    if (!reaction.Matches(a, b)) continue;
                    return reaction;
                }
            }

            var undefined = GetUndefinedReaction();
            undefined.typeA = a;
            undefined.typeB = b;
            return undefined;
        }

        /// <summary>
        /// 未定義ペア用の <see cref="ChemicalReactionId.None"/> データ（共有インスタンス）を取得する。
        /// 呼び出し側は読み取り専用として扱うこと。
        /// </summary>
        /// <returns>reactionId = None、isDangerous = false、VFX フラグ全 false のデータ。</returns>
        public ChemicalReactionData GetUndefinedReaction()
        {
            if (m_UndefinedReaction == null)
            {
                m_UndefinedReaction = new ChemicalReactionData
                {
                    reactionId = ChemicalReactionId.None,
                    typeA = ChemicalType.ChlorineBleach,
                    typeB = ChemicalType.AcidCleaner,
                    reactionName = UndefinedReactionName,
                    bubbleIntensity = 0f,
                    useSteam = false,
                    useHeaterGlow = false,
                    useSplash = false,
                    isDangerous = false,
                    description = "記録対象外。排気＆洗浄ボタンでビーカーを洗ってやり直せる。"
                };
            }

            return m_UndefinedReaction;
        }

        /// <summary>
        /// 設計 2-2 の全 3 組を生成する設定用ファクトリ（SceneBuilder のアセット生成で使用）。
        /// 数値は設計 2-2 / 3-1 の VFX 強度・フラグをそのまま写した参照値であり、
        /// 実行時にこのメソッドを呼ばなくても照合・進行には影響しない。
        /// </summary>
        /// <returns>組 1（有毒ガス）/ 組 2（発熱・突沸）/ 組 3（対照実験）の 3 件。</returns>
        public static ChemicalReactionData[] CreateDesignDefaults()
        {
            return new[]
            {
                new ChemicalReactionData
                {
                    reactionId = ChemicalReactionId.ToxicGas,
                    typeA = ChemicalType.ChlorineBleach,
                    typeB = ChemicalType.AcidCleaner,
                    reactionName = "有毒ガス発生",
                    bubbleIntensity = 0.9f,
                    useSteam = true,
                    useHeaterGlow = false,
                    useSplash = false,
                    isDangerous = true,
                    description = "塩素ガスが発生。吸い込むと呼吸困難や命の危険。家庭で最も多い「混ぜるな危険」事故。"
                },
                new ChemicalReactionData
                {
                    reactionId = ChemicalReactionId.HeatSurge,
                    typeA = ChemicalType.StrongAcid,
                    typeB = ChemicalType.StrongAlkali,
                    reactionName = "急激な発熱・突沸",
                    bubbleIntensity = 1.0f,
                    useSteam = true,
                    useHeaterGlow = true,
                    useSplash = true,
                    isDangerous = true,
                    description = "激しい中和熱で液体が突然吹き出し、重度のヤケドや失明の危険がある。"
                },
                new ChemicalReactionData
                {
                    reactionId = ChemicalReactionId.SafeControl,
                    typeA = ChemicalType.BakingSoda,
                    typeB = ChemicalType.AcidCleaner,
                    reactionName = "対照実験（安全な反応）",
                    bubbleIntensity = 0.5f,
                    useSteam = false,
                    useHeaterGlow = false,
                    useSplash = false,
                    isDangerous = false,
                    description = "泡は出るが無毒の二酸化炭素。見た目だけでは危険を判断できないため、必ずラベル確認が必要。"
                }
            };
        }
    }
}
