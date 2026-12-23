using System;
using System.Collections.Generic;

namespace PlanetSurvival.ImpossibleScience
{
    /// <summary>第2分野 (1) 分類、(3) 葉の蒸散、(5) 形質の伝わり方。</summary>
    static class LifeMissions
    {
        public static Mission[] Create() => new[]
        {
            new Mission("s2-1", "空中停止図鑑",
                "時間を止めた！ 体のどこを見るか変えて、5種類を分け直そう。",
                "観察する特徴", new[] { "はばたく", "脚が6本", "背骨がある", "羽毛がある" },
                "はばたく仲間のうち、脚が6本の組から外れるのは？",
                new[] { "トンボとアゲハ", "ツバメとコウモリ", "クモとツバメ" },
                1, 0, 1, Snapshots(Classify),
                "ツバメとコウモリは前あしが翼。トンボとアゲハは6本の脚とは別にはねがある。5種類の成体だけを比べても、何を基準にするかで仲間が変わる。"),
            new Mission("s2-3", "葉っぱの脱出ゲート",
                "水の粒になって葉脈へ！ 出口の気孔は表に2個、裏に8個。片面にバリアを張ろう。",
                "ふさぐ面", new[] { "なし", "表だけ", "裏だけ", "両面" },
                "空へ逃げる水の合計が少なくなるのは、どちらをふさいだとき？",
                new[] { "表だけ", "どちらも同じ", "裏だけ" },
                2, 1, 2, Snapshots(Transpire),
                "葉から水蒸気が出るのが蒸散。表をふさぐと17点、気孔の多い裏をふさぐと5点。気孔の位置は植物によって違う。開いた面から同じ時間に、気孔1個につき2点、気孔以外から1点が出る模型だ。"),
            new Mission("s2-5", "タネの並行宇宙",
                "エンドウの未来を4つに分けよう。親から1文字ずつ。Rがあれば丸、rrならしわだ。",
                "親の組み合わせ", new[] { "RR × rr", "Rr × Rr", "Rr × rr", "rr × rr" },
                "丸いタネから育った Rr どうし。しわのタネができる確率は？",
                new[] { "0%", "25%", "50%" },
                1, 0, 1, Snapshots(Inherit),
                "Rrどうしでは、両方からrを受け取る道が4通り中1つ。受精後に体細胞が分裂しても、その組は通常変わらない。1組の遺伝子だけを考えた模型だ。4粒選べば必ず1粒がしわ、という意味ではない。")
        };

        // IMGUI requests the current reading several times per frame. Build these four immutable
        // observations once per session so repainting never rebuilds lists or formatted strings.
        static Func<int, Reading> Snapshots(Func<int, Reading> evaluate)
        {
            var observations = new Reading[4];
            for (int i = 0; i < observations.Length; i++) observations[i] = evaluate(i);
            return setting => observations[setting];
        }

        [Flags] enum Trait { Flaps = 1, SixLegs = 2, Backbone = 4, Feathers = 8 }

        // The ordering doubles as a stable sprite slot. The renderer and observation use the same facts.
        static readonly string[] Species = { "トンボ", "アゲハ", "ツバメ", "コウモリ", "クモ" };
        static readonly Trait[] Features =
        {
            Trait.Flaps | Trait.SixLegs, Trait.Flaps | Trait.SixLegs,
            Trait.Flaps | Trait.Backbone | Trait.Feathers, Trait.Flaps | Trait.Backbone, 0
        };

        internal static bool Matches(int rule, int animal) => (Features[animal] & (Trait)(1 << rule)) != 0;

        internal static string AnimalName(int animal) => Species[animal];

        static Reading Classify(int rule)
        {
            var yes = new List<string>();
            var no = new List<string>();
            for (int i = 0; i < Species.Length; i++)
                (Matches(rule, i) ? yes : no).Add(Species[i]);
            return new Reading(yes.Count, no.Count, "当てはまる（種）｜それ以外（種）",
                "はい：" + string.Join("・", yes) + "　いいえ：" + string.Join("・", no), rule);
        }

        // Two model surfaces, identical pore opening and air conditions. The film seals an entire side.
        internal const int TopPores = 2, BottomPores = 8;
        internal static bool Sealed(int setting, bool top) => (setting & (top ? 1 : 2)) != 0;

        static int Loss(int setting, bool top)
        {
            int pores = top ? TopPores : BottomPores;
            return Sealed(setting, top) ? 0 : 2 * pores + 1;
        }

        static Reading Transpire(int setting)
        {
            int top = Loss(setting, true), bottom = Loss(setting, false);
            string route = top > 0 ? (bottom > 0 ? "表と裏から脱出！" : "表だけから脱出！")
                                   : (bottom > 0 ? "裏だけから脱出！" : "両面のバリアで完全に止まった！");
            return new Reading(top, bottom, "表から出る水（点）｜裏から出る水（点）",
                route + " 空へ出た水は合計" + (top + bottom) + "点。", setting);
        }

        static readonly string[] First = { "RR", "Rr", "Rr", "rr" };
        static readonly string[] Second = { "rr", "Rr", "rr", "rr" };

        internal static string ParentSymbol(int setting, bool first, int slot)
            => (first ? First : Second)[setting][slot] == 'R' ? "R" : "r";

        // Each of two parent slots has probability 1/2, even if both slots carry the same symbol.
        // Keep the four equally likely paths separate; Rr and rR have the same phenotype.
        internal static string SeedPair(int setting, int path)
        {
            char one = First[setting][path / 2], other = Second[setting][path % 2];
            if (one == other) return one == 'R' ? "RR" : "rr";
            return "Rr";
        }

        static Reading Inherit(int setting)
        {
            int wrinkled = 0;
            var pairs = new string[4];
            for (int i = 0; i < pairs.Length; i++)
            {
                pairs[i] = SeedPair(setting, i);
                if (pairs[i] == "rr") wrinkled++;
            }
            int percent = 100 * wrinkled / pairs.Length;
            return new Reading(100 - percent, percent, "丸の確率（%）｜しわの確率（%）",
                string.Join("・", pairs) + "。しわになる道は4通り中" + wrinkled + "通り。", setting);
        }
    }
}
