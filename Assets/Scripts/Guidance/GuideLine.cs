using System;
using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// ガイド 1 台詞ぶんのデータ。字幕テキストと（Phase 3 で割り当てる）音声クリップを保持する。
    /// </summary>
    [Serializable]
    public struct GuideLine
    {
        /// <summary>字幕フォールバック表示の最低秒数。</summary>
        public const float MinFallbackSeconds = 2.5f;

        /// <summary>字幕フォールバック表示の 1 文字あたり秒数。</summary>
        public const float SecondsPerCharacter = 0.14f;

        /// <summary>字幕テキスト（1 行 24 文字 × 最大 2 行）。</summary>
        [TextArea(1, 2)]
        public string text;

        /// <summary>音声クリップ。null の場合は字幕フォールバック時間で自動送りする（Phase 1 の既定状態）。</summary>
        public AudioClip audioClip;

        /// <summary>表示終了後の余韻秒数（音声がある場合のみ意味を持つ）。</summary>
        public float postDelay;

        /// <summary>
        /// この台詞の表示時間（秒）。音声がある場合は音声長＋<see cref="postDelay"/>、
        /// 無い場合は <c>Mathf.Max(2.5f, text.Length * 0.14f)</c> を返す。
        /// </summary>
        public float ResolveDisplaySeconds()
        {
            if (audioClip != null)
            {
                return audioClip.length + Mathf.Max(0f, postDelay);
            }

            return Mathf.Max(MinFallbackSeconds, (text != null ? text.Length : 0) * SecondsPerCharacter);
        }
    }
}
