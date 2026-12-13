using System;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>実験台の幾何と独立した理論値。単位は m、s、角度は明記しない限り度。</summary>
    public static class GravityInstruments
    {
        public const float LengthMeters = 1f;
        public const float ReleaseDegrees = 30f;

        public static double FallSeconds(double height, double acceleration)
        {
            return Math.Sqrt(2 * height / acceleration);
        }

        // 空気抵抗のない単振り子。有限振幅の完全楕円積分 K を算術幾何平均で評価する。
        // θ = 0 なら通常の小角近似。実際の計測ロジックはこの値を参照しない。
        public static double PeriodSeconds(double length, double acceleration, double degrees)
        {
            double a = 1;
            double b = Math.Cos(degrees * Math.PI / 360);
            for (int i = 0; i < 8 && a - b > 1e-14; i++)
            {
                double next = (a + b) / 2;
                b = Math.Sqrt(a * b);
                a = next;
            }
            return 2 * Math.PI * Math.Sqrt(length / acceleration) / a;
        }

        // 支点回りの運動方程式。角加速度の単位は rad/s²。
        public static double AngularAcceleration(double degrees, double length, double acceleration)
        {
            return -acceleration * Math.Sin(degrees * Math.PI / 180) / length;
        }

        public static double CrossTime(double t0, double x0, double t1, double x1)
        {
            // 呼び出し側で符号の変化を確認。隣り合う物理サンプル間の線形補間。
            return t0 + (t1 - t0) * (x0 / (x0 - x1));
        }
    }

    /// <summary>最初の通過はスタート。逆向きの通過では、まだ 1 往復の半分。</summary>
    public enum PendulumPass { Waiting, Start, Half, Full }

    /// <summary>最下点を同方向に 2 回通過するまでの時間を測る。半周期・0 度の連続検出を除外。</summary>
    public sealed class PendulumClock
    {
        double m_PreviousTime;
        double m_PreviousAngle;
        double m_First;
        int m_Direction;
        public PendulumPass Pass { get; private set; }
        public double ElapsedAtPass { get; private set; }

        public void Reset(double time, double degrees)
        {
            m_PreviousTime = time;
            m_PreviousAngle = degrees;
            m_Direction = 0;
            Pass = PendulumPass.Waiting;
            ElapsedAtPass = 0;
        }

        public bool Sample(double time, double degrees, out double period)
        {
            period = 0;
            if (time <= m_PreviousTime) return false;

            int direction = m_PreviousAngle > 0 && degrees <= 0 ? -1
                : m_PreviousAngle < 0 && degrees >= 0 ? 1 : 0;
            if (direction != 0)
            {
                double crossing = GravityInstruments.CrossTime(m_PreviousTime, m_PreviousAngle, time, degrees);
                if (m_Direction == 0)
                {
                    m_Direction = direction;
                    m_First = crossing;
                    Pass = PendulumPass.Start;
                }
                else if (direction != m_Direction)
                {
                    ElapsedAtPass = crossing - m_First;
                    Pass = PendulumPass.Half;
                }
                else if (Pass == PendulumPass.Half)
                {
                    period = ElapsedAtPass = crossing - m_First;
                    m_First = crossing;
                    Pass = PendulumPass.Full;
                }
            }

            m_PreviousAngle = degrees;
            m_PreviousTime = time;
            return period > 0;
        }
    }
}
