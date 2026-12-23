using UnityEngine;

namespace PlanetSurvival.Missions.Gravity
{
    public static partial class GravityPresets
    {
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
