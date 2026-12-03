using System;
using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// ガイド音声の再生口。Phase 3 の <c>GuideAudioPlayer</c>（2D 専用 AudioSource）が実装する。
    /// Phase 1 では未実装（null）でも字幕フォールバックで動作する。
    /// </summary>
    public interface IGuideAudioPlayer
    {
        /// <summary>再生中か。</summary>
        bool IsPlaying { get; }

        /// <summary>台詞列を順に再生する。全台詞の再生終了時（または途中中断時）に <paramref name="onComplete"/> を 1 回呼ぶ。</summary>
        /// <param name="lines">再生する台詞列。</param>
        /// <param name="onComplete">完了コールバック（null 可）。</param>
        void PlayLines(GuideLine[] lines, Action onComplete);

        /// <summary>再生を停止する（割り込み時にフェードアウトする）。</summary>
        void Stop();

        /// <summary>現在の台詞を先頭から再生し直す。</summary>
        void Replay();
    }
}
