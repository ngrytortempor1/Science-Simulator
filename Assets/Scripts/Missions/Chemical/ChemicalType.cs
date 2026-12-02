using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Missions.Chemical
{
    /// <summary>
    /// ミッション 3「混ぜるなキケン実験」で扱う薬品の種類（設計 2-2 の 5 種）。
    /// </summary>
    public enum ChemicalType
    {
        /// <summary>塩素系漂白剤（青ラベル）。</summary>
        ChlorineBleach = 0,

        /// <summary>酸性洗剤（赤ラベル）。</summary>
        AcidCleaner = 1,

        /// <summary>強酸性薬品（黄ラベル）。</summary>
        StrongAcid = 2,

        /// <summary>強アルカリ薬品（紫ラベル）。</summary>
        StrongAlkali = 3,

        /// <summary>重曹水（緑ラベル）。</summary>
        BakingSoda = 4
    }

    /// <summary>
    /// 薬品ごとのラベル色・ラベル名の静的定義。設計 2-2 の「ボトル色／ラベル」列を 1 箇所に固定する。
    /// 数値（色）はラベル識別のための値であり、設計の色名（青／赤／黄／紫／緑）に対応させる。
    /// </summary>
    public static class ChemicalPresets
    {
        /// <summary>塩素系漂白剤のラベル名。</summary>
        public const string ChlorineBleachLabel = "塩素系漂白剤";

        /// <summary>酸性洗剤のラベル名。</summary>
        public const string AcidCleanerLabel = "酸性洗剤";

        /// <summary>強酸性薬品のラベル名。</summary>
        public const string StrongAcidLabel = "強酸性薬品";

        /// <summary>強アルカリ薬品のラベル名。</summary>
        public const string StrongAlkaliLabel = "強アルカリ薬品";

        /// <summary>重曹水のラベル名。</summary>
        public const string BakingSodaLabel = "重曹水";

        static readonly Color BlueLabelColor = new Color(0.16f, 0.42f, 0.92f, 1f);
        static readonly Color RedLabelColor = new Color(0.86f, 0.18f, 0.18f, 1f);
        static readonly Color YellowLabelColor = new Color(0.95f, 0.78f, 0.12f, 1f);
        static readonly Color PurpleLabelColor = new Color(0.55f, 0.28f, 0.85f, 1f);
        static readonly Color GreenLabelColor = new Color(0.24f, 0.72f, 0.35f, 1f);

        static readonly IReadOnlyList<ChemicalType> k_AllTypes = new ChemicalType[]
        {
            ChemicalType.ChlorineBleach,
            ChemicalType.AcidCleaner,
            ChemicalType.StrongAcid,
            ChemicalType.StrongAlkali,
            ChemicalType.BakingSoda
        };

        /// <summary>全 5 種の薬品（定義順）。</summary>
        public static IReadOnlyList<ChemicalType> AllTypes => k_AllTypes;

        /// <summary>
        /// 薬品のラベル色を返す（青＝塩素系漂白剤 / 赤＝酸性洗剤 / 黄＝強酸性薬品 / 紫＝強アルカリ薬品 / 緑＝重曹水）。
        /// </summary>
        /// <param name="type">対象の薬品。</param>
        /// <returns>ラベル色。未定義値は白。</returns>
        public static Color GetLabelColor(ChemicalType type)
        {
            switch (type)
            {
                case ChemicalType.ChlorineBleach: return BlueLabelColor;
                case ChemicalType.AcidCleaner: return RedLabelColor;
                case ChemicalType.StrongAcid: return YellowLabelColor;
                case ChemicalType.StrongAlkali: return PurpleLabelColor;
                case ChemicalType.BakingSoda: return GreenLabelColor;
                default: return Color.white;
            }
        }

        /// <summary>
        /// 薬品のラベル表示名を返す。
        /// </summary>
        /// <param name="type">対象の薬品。</param>
        /// <returns>日本語ラベル名。未定義値は空文字。</returns>
        public static string GetLabelName(ChemicalType type)
        {
            switch (type)
            {
                case ChemicalType.ChlorineBleach: return ChlorineBleachLabel;
                case ChemicalType.AcidCleaner: return AcidCleanerLabel;
                case ChemicalType.StrongAcid: return StrongAcidLabel;
                case ChemicalType.StrongAlkali: return StrongAlkaliLabel;
                case ChemicalType.BakingSoda: return BakingSodaLabel;
                default: return string.Empty;
            }
        }
    }
}
