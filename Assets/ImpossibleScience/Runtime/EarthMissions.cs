using System;
using System.Globalization;

namespace PlanetSurvival.ImpossibleScience
{
    /// <summary>
    /// Four replayable, single-variable experiments. Their only input is a preset
    /// index. No clock, random state, physics engine, or online data is used.
    /// </summary>
    public static class EarthMissions
    {
        private const int Count = 5;
        private const int AshDepthM = 12;
        private const int SurfaceC = 30;
        private static readonly string[] Phases =
            { "新月", "細い月", "上弦の月", "ふくらんだ月", "満月" };

        public static Mission[] Create()
        {
            return new[]
            {
                new Mission(
                    "s2-2", "地球を切って時間旅行",
                    "地面を輪切りにしよう。深さ12 mの火山灰を目印に、昔の地層を探せ！",
                    "地表からの深さ", Presets(0, 6, " m"),
                    "6 mと18 m。火山灰が降る前にできたのは？",
                    new[] { "6 mの層", "18 mの層", "どちらも同じ時期" },
                    1, 1, 3, Core,
                    "下の層から順に積もったよ。ここは1万年に1 mずつ積もり、上下が逆転しない設定。実際は深さだけで年代は決まらない。"),

                new Mission(
                    "s2-4", "雲のエレベーター",
                    "30℃の空気に乗って上昇！ 水滴が生まれる高さを変えてみよう。",
                    "地上の露点", Presets(10, 4, "℃"),
                    "地上の露点を10℃から26℃にすると、雲の底は？",
                    new[] { "低くなる", "変わらない", "高くなる" },
                    0, 0, 4, Cloud,
                    "上空は気圧が低いので、空気はふくらんで冷えるよ。気温が露点まで下がると水滴ができる。1 kmで気温は10℃、露点は2℃下がるとした目安だよ。"),

                new Mission(
                    "s2-6", "月をつまんで動かそう",
                    "宇宙から月を動かそう。地球から見て、ちょうど半月になる場所はどこ？",
                    "太陽の方向からの角度", Presets(0, 45, "°"),
                    "地球から見て、太陽と月が90°離れると、月の円の何％が光って見える？",
                    new[] { "0％", "100％", "50％" },
                    2, 0, 2, Moon,
                    "太陽はいつも月の半分を照らすよ。地球から見える光った部分が変わるのが満ち欠け。太陽は十分遠いとし、日食・月食は省いたよ。"),

                new Mission(
                    "s2-7", "雨を巻き戻せ！水の街",
                    "同じ大雨を何度も降らせよう。小さな池で街を守れるかな？",
                    "雨水をためる池の容量", Presets(0, 1, "万m³"),
                    "この雨で水があふれない、いちばん小さな池は？",
                    new[] { "2万m³", "3万m³", "4万m³" },
                    1, 2, 3, Town,
                    "雨6万m³のうち1万m³は地面へ。残りを池にため、水路には最大2万m³流せるよ。雨の強さの変化や地形は省いた模型だよ。")
            };
        }

        private static string[] Presets(int start, int step, string unit)
        {
            var labels = new string[Count];
            for (int i = 0; i < Count; ++i)
                labels[i] = (start + i * step).ToString(CultureInfo.InvariantCulture) + unit;
            return labels;
        }

        private static void CheckIndex(int i)
        {
            if (i < 0 || i >= Count) throw new ArgumentOutOfRangeException(nameof(i));
        }

        // A thin, instantaneous ash marker is embedded in a continuous, upright
        // sequence. Age is in ten-thousand years before this model's present.
        private static Reading Core(int i)
        {
            CheckIndex(i);
            int depth = 6 * i;
            const int yearsPerMetre = 10000;
            int age = depth * yearsPerMetre / 10000;
            int distance = Math.Abs(depth - AshDepthM);
            string verdict = depth == AshDepthM
                ? "火山灰を発見！ ここが12万年前の目印だ。"
                : depth < AshDepthM
                    ? $"火山灰より{distance} m上。灰が降った後に積もったよ。"
                    : $"火山灰より{distance} m下。灰が降る前の地層だ！";
            return new Reading(age, distance, "年代（万年前）｜火山灰まで（m）", verdict, i);
        }

        // Solve T(z) = Td(z) until the first saturation of an unsaturated,
        // mechanically lifted parcel. All preset intersections are above 0 C.
        private static Reading Cloud(int i)
        {
            CheckIndex(i);
            int dewPoint = 10 + i * 4;
            const float coolingPerKm = 10f;
            const float dewDropPerKm = 2f;
            float km = (SurfaceC - dewPoint) / (coolingPerKm - dewDropPerKm);
            int heightM = (int)(km * 1000f);
            int temperature = (int)(SurfaceC - km * coolingPerKm);
            return new Reading(heightM, temperature, "雲の底の高さ（m）｜そこでの気温（℃）",
                $"地上から{heightM} mで水滴が出た！ 気温も露点も{temperature}℃だ。", i);
        }

        // Sun at infinity, seen from above the orbital plane. The illuminated
        // fraction refers to the projected disk, not to surface area.
        private static Reading Moon(int i)
        {
            CheckIndex(i);
            double radians = (45 * i) * (Math.PI / 180d);
            int lit = (int)Math.Round(50d * (1d - Math.Cos(radians)),
                MidpointRounding.AwayFromZero);
            return new Reading(lit, 100 - lit, "明るい部分（％）｜暗い部分（％）",
                $"{Phases[i]}！ 地球から見ると、月の円の{lit}％に日が当たって見えるよ。", i);
        }

        // Single-event volume budget in 10,000 m³ over a fictional 1 km² town.
        // The initially empty pond takes runoff before the outlet; pond release
        // occurs only after this interval. No hydraulic design is implied.
        private static Reading Town(int i)
        {
            CheckIndex(i);
            const int rain = 6;       // 60 mm over 1 km²
            const int infiltrated = 1;
            const int outletLimit = 2;
            int runoff = rain - infiltrated;
            int stored = Math.Min(i, runoff);
            int drained = Math.Min(outletLimit, runoff - stored);
            int spill = runoff - stored - drained;
            string result = spill > 0
                ? $"池に{stored}万m³、水路に{drained}万m³。まだ{spill}万m³あふれた！"
                : $"あふれなかった！ 池に{stored}万m³、水路に{drained}万m³流れたよ。";
            return new Reading(spill, stored, "あふれた水（万m³）｜池の水（万m³）", result, i);
        }
    }
}
