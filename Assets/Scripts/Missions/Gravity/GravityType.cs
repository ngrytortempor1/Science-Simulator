using UnityEngine;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// 重力プリセットの識別子。設計 1-1 のコンソール 3 ボタン（地球／火星／月）に対応する。
    /// </summary>
    public enum GravityType
    {
        /// <summary>地球重力（9.81 m/s²）。コンソール表示色は緑。</summary>
        Earth,

        /// <summary>火星重力（3.72 m/s²）。コンソール表示色は赤橙。</summary>
        Mars,

        /// <summary>月重力（1.62 m/s²）。コンソール表示色は青白。</summary>
        Moon
    }

    /// <summary>
    /// 重力加速度とコンソール表示色の静的定義。設計 1-3 の数値をそのまま定数として保持する。
    /// </summary>
    public static class GravityPresets
    {
        /// <summary>地球重力加速度 (m/s²)。</summary>
        public const float EarthAcceleration = 9.81f;

        /// <summary>火星重力加速度 (m/s²)。</summary>
        public const float MarsAcceleration = 3.72f;

        /// <summary>月重力加速度 (m/s²)。</summary>
        public const float MoonAcceleration = 1.62f;

        /// <summary>
        /// 重力種別に対応する加速度 (m/s²) を返す。
        /// </summary>
        /// <param name="type">重力種別。</param>
        /// <returns>加速度 (m/s²)。</returns>
        public static float GetAcceleration(GravityType type)
        {
            switch (type)
            {
                case GravityType.Mars:
                    return MarsAcceleration;
                case GravityType.Moon:
                    return MoonAcceleration;
                case GravityType.Earth:
                default:
                    return EarthAcceleration;
            }
        }

        /// <summary>
        /// 重力種別に対応するコンソール表示色を返す（緑＝地球／赤橙＝火星／青白＝月）。
        /// </summary>
        /// <param name="type">重力種別。</param>
        /// <returns>コンソール枠・軌跡に使う色。</returns>
        public static Color GetConsoleColor(GravityType type)
        {
            switch (type)
            {
                case GravityType.Mars:
                    // 赤橙
                    return new Color(1f, 0.42f, 0.13f);
                case GravityType.Moon:
                    // 青白
                    return new Color(0.72f, 0.87f, 1f);
                case GravityType.Earth:
                default:
                    // 緑
                    return new Color(0.28f, 0.90f, 0.38f);
            }
        }
    }
}
