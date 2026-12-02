using PlanetSurvival.Feedback;
using UnityEngine;

namespace PlanetSurvival.Core.UI
{
    /// <summary>
    /// <see cref="MissionConsoleUI"/> への模倣防止警告帯 API の追加（計画 §4.2 の
    /// <c>ShowMissionWarningBanner(string, bool)</c>）。
    /// </summary>
    /// <remarks>
    /// 計画 §4.2 は <c>MissionConsoleUI.cs</c> へのメソッド追加を予定しているが、
    /// 本ワーカーの改変許可は PourableContainer と PlanetSurvivalSceneBuilder の 2 ファイルのみであるため、
    /// 既存ファイルを変更せずに同一シグネチャの呼び出しを成立させる拡張メソッドとして実装した。
    /// 呼び出し側（<c>ChemicalMissionController</c>）は <c>consoleUI.ShowMissionWarningBanner(msg, visible)</c> の
    /// ままコンパイルできる。実体は SceneBuilder が生成した <see cref="MissionWarningBannerView"/> へ委譲する。
    /// </remarks>
    public static class MissionConsoleWarningBannerExtensions
    {
        /// <summary>
        /// 模倣防止の警告帯を表示／非表示する（設計 2-1）。
        /// </summary>
        /// <param name="consoleUI">コンソール UI。</param>
        /// <param name="message">警告文言。</param>
        /// <param name="visible">true で表示、false で非表示。</param>
        public static void ShowMissionWarningBanner(this MissionConsoleUI consoleUI, string message, bool visible)
        {
            if (consoleUI == null) return;

            var view = consoleUI.GetComponentInChildren<MissionWarningBannerView>(true);
            if (view == null)
            {
                Debug.LogWarning(
                    "[Feedback] MissionWarningBannerView がシーンにありません。" +
                    "シーンを PlanetSurvivalSceneBuilder で再構築してください。", consoleUI);
                return;
            }

            view.SetVisible(visible, message);
        }
    }
}
