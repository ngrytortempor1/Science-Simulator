using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// 字幕表示先の抽象。VR（World Space）とデスクトップ（Screen Space Overlay）を差し替える。
    /// </summary>
    public interface ISubtitleView
    {
        /// <summary>表示先が利用可能か。</summary>
        bool IsAvailable { get; }

        /// <summary>字幕文言を設定する（表示可否は <see cref="SetVisible"/> で制御する）。</summary>
        /// <param name="speaker">話者名。</param>
        /// <param name="text">本文。</param>
        /// <param name="progress">収集進捗などの補助表示（null 可）。</param>
        void SetText(string speaker, string text, string progress);

        /// <summary>パネルの表示／非表示を要求する（フェードは View 側の責務）。</summary>
        /// <param name="visible">true で表示。</param>
        void SetVisible(bool visible);
    }
}
