using System;
using System.Globalization;
using System.Text;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>同じ条件だけを集計する。フレーム履歴や全試行を保存しない。</summary>
    public sealed class GravityReading
    {
        public int Count { get; private set; }
        public double MeanSeconds { get; private set; }
        public double ReferenceSeconds { get; }
        public double DifferencePercent => (MeanSeconds / ReferenceSeconds - 1) * 100;

        internal GravityReading(double reference)
        {
            ReferenceSeconds = reference;
        }

        internal bool Add(double seconds)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds)) return false;
            Count++;
            MeanSeconds += (seconds - MeanSeconds) / Count;
            return true;
        }

        public string Summary()
        {
            if (Count == 0) return "未測定";
            return FormattableString.Invariant($"{MeanSeconds:F2} / {ReferenceSeconds:F2}");
        }

        public string Detail()
        {
            if (Count == 0) return "";
            return FormattableString.Invariant($"{Count}回   差 {DifferencePercent:+0.0;-0.0;0.0}%");
        }
    }

    /// <summary>ミッションごとの観察ノート。計測途中・未計測の理論値は結果にしない。</summary>
    public sealed class GravityNotebook
    {
        public const int PlanetCount = 3;
        public const int RequiredPlanets = 2;
        readonly GravityReading[] m_Drops = new GravityReading[PlanetCount];
        readonly GravityReading[] m_Swings = new GravityReading[PlanetCount];

        public double Height { get; }
        public int DropPlanets { get; private set; }
        public int SwingPlanets { get; private set; }
        public bool TargetHit { get; private set; }
        public bool DropsComplete => DropPlanets >= RequiredPlanets;
        public bool SwingsComplete => SwingPlanets >= RequiredPlanets;
        public bool Complete => DropsComplete && SwingsComplete && TargetHit;

        public GravityNotebook(double height)
        {
            Height = height;
            for (int i = 0; i < PlanetCount; i++)
            {
                double g = GravityPresets.GetAcceleration((GravityType)i);
                m_Drops[i] = new GravityReading(GravityInstruments.FallSeconds(height, g));
                m_Swings[i] = new GravityReading(GravityInstruments.PeriodSeconds(
                    GravityInstruments.LengthMeters, g, GravityInstruments.ReleaseDegrees));
            }
        }

        public static string Name(GravityType planet)
        {
            switch (planet)
            {
                case GravityType.Earth: return "地球";
                case GravityType.Mars: return "火星";
                case GravityType.Moon: return "月";
                default: throw new ArgumentOutOfRangeException(nameof(planet));
            }
        }

        public GravityReading Drop(GravityType planet) => m_Drops[(int)planet];
        public GravityReading Swing(GravityType planet) => m_Swings[(int)planet];

        public bool RecordDrop(GravityType planet, double height, double seconds)
        {
            if (!(Height > 0) || !(Math.Abs(height - Height) < 0.001)) return false;
            var reading = Drop(planet);
            if (!reading.Add(seconds)) return false;
            if (reading.Count == 1) DropPlanets++;
            return true;
        }

        public bool RecordSwing(GravityType planet, double seconds)
        {
            var reading = Swing(planet);
            if (!reading.Add(seconds)) return false;
            if (reading.Count == 1) SwingPlanets++;
            return true;
        }

        public void RecordTarget(GravityType planet)
        {
            if (planet == GravityType.Mars || planet == GravityType.Moon) TargetHit = true;
        }

        public string ResultText()
        {
            var text = new StringBuilder("各欄は平均 / 理論（秒）\n");
            for (int i = 0; i < PlanetCount; i++)
            {
                var planet = (GravityType)i;
                text.Append(Name(planet)).Append("   落下 ").Append(Drop(planet).Summary())
                    .Append("   振り子 ").Append(Swing(planet).Summary()).Append('\n');
            }
            text.AppendFormat(CultureInfo.InvariantCulture,
                "落下 {0:F2} m・振り子 {1:F2} m / {2}°\n", Height,
                GravityInstruments.LengthMeters, GravityInstruments.ReleaseDegrees);
            text.Append(TargetHit ? "低重力でリングに命中！" : "低重力のリングは未達成");
            return text.ToString();
        }

        // どの組合せでも、同じ測定法で 2 天体の値を比べる。未測定の値で補完しない。
        public string Comparison() => Compare(m_Drops, "落下");
        public string SwingComparison() => Compare(m_Swings, "振り子");

        static string Compare(GravityReading[] readings, string label)
        {
            int first = -1;
            int last = -1;
            for (int i = 0; i < PlanetCount; i++)
            {
                if (readings[i].Count == 0) continue;
                if (first < 0) first = i;
                last = i;
            }
            if (first == last) return $"別の天体でも{label}の時間を測ってみよう。";
            double ratio = readings[last].MeanSeconds / readings[first].MeanSeconds;
            double theory = readings[last].ReferenceSeconds / readings[first].ReferenceSeconds;
            return FormattableString.Invariant(
                $"{label}：{Name((GravityType)last)}は{Name((GravityType)first)}の {ratio:F2} 倍（理論 {theory:F2} 倍）");
        }
    }
}
