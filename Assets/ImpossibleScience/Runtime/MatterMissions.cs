using System;
using System.Globalization;

namespace PlanetSurvival.ImpossibleScience
{
    /// <summary>Pure, stateless experiments. Rewinding an option replays the same state.</summary>
    public static class MatterMissions
    {
        public static Mission[] Create() => new[]
        {
            new Mission("s1-2", "空の池をわかせ！",
                "雲の上に浮かぶ40℃の池。火を使わず、気圧を変えてみよう。",
                "池をおす気圧", new[] { "100 kPa", "10 kPa", "6 kPa" },
                "100から6 kPaに下げた瞬間、40℃の水は？",
                new[] { "すぐに凍る", "沸騰し始める", "沸騰しない" },
                1, 0, 2, SkyPond,
                "気圧が下がると、水の中で水蒸気の泡が育ちやすくなり、沸点が下がる。純水が沸き始める条件だけを計算。沸いた後の冷え方は省いたよ。"),
            new Mission("s1-3", "宇宙駅の巨大回路",
                "電線の中にワープ！ 3 Vの電源と100 Ωの抵抗2個。線をつなぎ替えよう。",
                "線のつなぎ方", new[] { "直列・一本道", "並列・二手に分岐", "線をはずす" },
                "直列から並列にすると、電源から流れ出す電流は？",
                new[] { "半分になる", "2倍になる", "4倍になる" },
                2, 0, 1, SpaceCircuit,
                "直列は合わせて200 Ω。並列は通り道が増えて50 Ω。同じ電圧なら抵抗が4分の1で電流は4倍。電源や電線の抵抗は無視したよ。"),
            new Mission("s1-4", "原子の時間マシン",
                "原子サイズに縮んで、分子が組み替わる時間を進めたり戻したりしよう。",
                "時間レバー", new[] { "変化の前", "半分まで", "変化の後" },
                "組み替えが終わると、原子の合計はどうなる？",
                new[] { "同じまま", "少なくなる", "多くなる" },
                0, 0, 2, AtomTimeMachine,
                "XXが1個とYYが2個で、YXYが2個に。分子は減っても原子はXが8個、Yが16個。出入りがないので質量も同じ。XとYは架空の原子だよ。"),
            new Mission("s1-6", "電池の中の宅配便",
                "電子を届けて銅イオンを銅の原子に戻そう。使える亜鉛の原子は2個だけ！",
                "待っている銅イオン", new[] { "1個", "2個", "3個" },
                "銅イオンを1個から3個に増やすと、何個を銅の原子に戻せる？",
                new[] { "1個", "2個", "3個" },
                1, 0, 2, ElectronCourier,
                "亜鉛原子がイオンになると電子を2個送り、銅イオンは2個受け取って銅になる。電線では電子、液の中ではイオンが動く。数だけ追うダニエル電池の模型だよ。")
        };

        // NIST WebBook, water, Bridgeman & Aldrich (1964).
        // log10(P in bar) = A - B/(T in K + C). Each preset stays within its fit.
        private static Reading SkyPond(int choice)
        {
            double pressureKPa;
            switch (choice)
            {
                case 0: pressureKPa = 100; break;
                case 1: pressureKPa = 10; break;
                case 2: pressureKPa = 6; break;
                default: throw new ArgumentOutOfRangeException(nameof(choice));
            }

            bool upperRange = choice == 0;  // 344..373 K; others: 304..333 K
            double a = upperRange ? 5.08354 : 5.20389;
            double b = upperRange ? 1663.125 : 1733.926;
            double c = upperRange ? -45.622 : -39.485;
            double boilingC = b / (a - Math.Log10(pressureKPa / 100.0)) - c - 273.15;
            const float initialC = 40f;
            bool boiling = initialC >= boilingC;
            string boilingText = boilingC.ToString("0.0", CultureInfo.InvariantCulture);
            string result = boiling
                ? "ぶくぶく！ 沸点は約" + boilingText + "℃。40℃の池の中で泡が育つ！"
                : "沸点は約" + boilingText + "℃。40℃では沸騰しない。水面からの蒸発は起こるよ。";
            return new Reading((float)boilingC, initialC, "沸点 (℃) / 初めの水温 (℃)",
                result, boiling ? 4 : 0);
        }

        private static Reading SpaceCircuit(int choice)
        {
            const float volts = 3f;
            const float r1 = 100f, r2 = 100f;
            const string units = "電源の電流 (mA) / 抵抗1個の電流 (mA)";
            if (choice == 2)
                return new Reading(0f, 0f, units, "ピタッ。電源から戻り道までつながらないと、電流は流れない。", 0);
            if (choice != 0 && choice != 1) throw new ArgumentOutOfRangeException(nameof(choice));
            bool parallel = choice == 1;
            float ohms = parallel ? r1 * r2 / (r1 + r2) : r1 + r2;
            float sourceMA = volts * 1000f / ohms;
            float gateMA = parallel ? volts * 1000f / r1 : sourceMA;
            string result = parallel
                ? "道が二手に！ 30 mAずつに分かれて、合流すると60 mA。"
                : "一本道！ 1個目を通っても電流は減らず、2個目も15 mA。";
            return new Reading(sourceMA, gateMA, units, result, parallel ? 4 : 1);
        }

        // A closed box of fictional molecules. One event: XX + 2 YY -> 2 YXY.
        // Derive both inventories from the current species, not a constant atom total.
        private static Reading AtomTimeMachine(int choice)
        {
            if (choice < 0 || choice > 2) throw new ArgumentOutOfRangeException(nameof(choice));
            int events = choice * 2;
            int xx = 4 - events;
            int yy = 8 - 2 * events;
            int yxy = 2 * events;
            int xAtoms = 2 * xx + yxy;
            int yAtoms = 2 * yy + 2 * yxy;
            int molecules = xx + yy + yxy;
            string result = "XXが" + xx + "個、YYが" + yy + "個、YXYが" + yxy +
                "個。原子はXが" + xAtoms + "個、Yが" + yAtoms + "個。";
            return new Reading(molecules, xAtoms + yAtoms, "分子の数 (個) / 原子の数 (個)",
                result, events);
        }

        // Idealised closed Daniell cell: count discrete transfer events, not voltage or rate.
        // Zn -> Zn2+ + 2e-, Cu2+ + 2e- -> Cu. Counter-ions and a conducting path are assumed.
        private static Reading ElectronCourier(int choice)
        {
            if (choice < 0 || choice > 2) throw new ArgumentOutOfRangeException(nameof(choice));
            const int zincAtoms = 2;
            const int electronsPerZinc = 2;
            const int electronsPerCopper = 2;
            int copperIons = choice + 1;
            int converted = Math.Min(copperIons, zincAtoms * electronsPerZinc / electronsPerCopper);
            int transferred = converted * electronsPerCopper;
            int unserved = copperIons - converted;
            int remainingZinc = zincAtoms - transferred / electronsPerZinc;
            string result = "電子" + transferred + "個を配達！ 銅の原子が" + converted + "個できた。";
            if (unserved > 0) result += "亜鉛が尽きて、銅イオンが" + unserved + "個残った。";
            else if (remainingZinc > 0) result += "亜鉛の原子はあと" + remainingZinc + "個。";
            else result += "亜鉛も銅イオンもぴったり使い切った！";
            return new Reading(transferred, unserved, "届けた電子 (個) / 残った銅イオン (個)",
                result, transferred);
        }
    }
}
