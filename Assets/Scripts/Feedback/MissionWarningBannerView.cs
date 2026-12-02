using TMPro;
using UnityEngine;

namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// ミッション 3 の模倣防止・黄黒警告帯（設計 2-1）の表示ビュー。
    /// コンソールの World Space Canvas とは別レイヤーの Canvas として SceneBuilder が生成し、
    /// <c>MissionConsoleUI.ShowMissionWarningBanner</c>（拡張メソッド）から表示を切り替える。
    /// 既存 <c>MissionConsoleUI.RefreshView()</c> のレイアウト計算には一切干渉しない。
    /// </summary>
    public class MissionWarningBannerView : MonoBehaviour
    {
        [SerializeField] CanvasGroup canvasGroup = null;
        [SerializeField] TMP_Text messageText = null;

        /// <summary>現在表示中か。</summary>
        public bool IsVisible { get; private set; }

        /// <summary>
        /// 警告帯の表示を切り替える。
        /// </summary>
        /// <param name="visible">true で表示、false で非表示。</param>
        /// <param name="message">表示文言（空なら既存文言を維持）。</param>
        public void SetVisible(bool visible, string message)
        {
            if (!string.IsNullOrEmpty(message) && messageText != null) messageText.text = message;

            IsVisible = visible;

            if (canvasGroup != null)
            {
                canvasGroup.alpha = visible ? 1f : 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
        }
    }
}
