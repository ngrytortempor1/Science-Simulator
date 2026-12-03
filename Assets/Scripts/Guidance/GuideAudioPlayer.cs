using System;
using System.Collections;
using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// ガイド音声の再生実装。専用の 2D <see cref="AudioSource"/>（spatialBlend=0 / playOnAwake=false）を
    /// 自前で持ち、<see cref="GuideLine"/> を順に再生する。<see cref="AudioPlaybackService"/> は使わない。
    /// </summary>
    /// <remarks>
    /// 字幕タイミングの正本は <see cref="GuideManager"/> 側（TickLine / GuideLine.ResolveDisplaySeconds）。
    /// 本クラスは各台詞を <see cref="GuideLine.ResolveDisplaySeconds"/> の時間だけ保持して送るだけで、
    /// 字幕の進行には干渉しない。<c>audioClip</c> が null の台詞は音声なしで同じ時間だけ待つ。
    /// </remarks>
    public class GuideAudioPlayer : MonoBehaviour, IGuideAudioPlayer
    {
        [Tooltip("専用の再生先。未設定なら Awake で子 GameObject を作って自動生成する。")]
        [SerializeField] AudioSource audioSource;

        GuideLine[] m_Lines;
        Action m_OnComplete;
        Coroutine m_Routine;
        bool m_Playing;

        /// <summary>再生中か。</summary>
        public bool IsPlaying => m_Playing;

        void Awake()
        {
            EnsureAudioSource();
        }

        /// <summary>専用 AudioSource を取得（無ければ生成）して 2D・手動再生に固定する。</summary>
        AudioSource EnsureAudioSource()
        {
            if (audioSource == null)
            {
                var sourceObject = new GameObject("GuideAudioSource");
                sourceObject.transform.SetParent(transform, false);
                audioSource = sourceObject.AddComponent<AudioSource>();
            }

            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            audioSource.loop = false;
            return audioSource;
        }

        /// <summary>台詞列を順に再生する。全台詞の再生終了時（または途中中断時）に onComplete を 1 回呼ぶ。</summary>
        public void PlayLines(GuideLine[] lines, Action onComplete)
        {
            EnsureAudioSource();

            // 割り込み時は前の再生を止めてから始める（前回の onComplete は 1 回だけ発火させる）
            StopPlayback(true);

            m_Lines = lines ?? Array.Empty<GuideLine>();
            m_OnComplete = onComplete;

            if (m_Lines.Length == 0)
            {
                m_Playing = false;
                InvokeComplete();
                return;
            }

            m_Playing = true;
            m_Routine = StartCoroutine(PlayRoutine(m_Lines));
        }

        /// <summary>再生を停止する（コルーチン停止＋AudioSource.Stop）。</summary>
        public void Stop()
        {
            StopPlayback(true);
        }

        /// <summary>現在の台詞列を先頭から再生し直す。</summary>
        public void Replay()
        {
            if (m_Lines == null || m_Lines.Length == 0) return;

            StopPlayback(false);
            m_Playing = true;
            m_Routine = StartCoroutine(PlayRoutine(m_Lines));
        }

        IEnumerator PlayRoutine(GuideLine[] lines)
        {
            AudioSource source = EnsureAudioSource();

            for (int i = 0; i < lines.Length; i++)
            {
                GuideLine line = lines[i];
                float seconds = Mathf.Max(0f, line.ResolveDisplaySeconds());

                if (line.audioClip != null)
                {
                    source.clip = line.audioClip;
                    source.Play();
                    // 再生の証明用（必須要件）：クリップ再生開始ごとに 1 行出す
                    Debug.Log("[GuideAudio] Play: " + line.audioClip.name);
                }

                // 音声の有無にかかわらず、字幕と同じ時間だけ待って次へ進む
                float elapsed = 0f;
                while (elapsed < seconds)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                if (source.isPlaying) source.Stop();
            }

            m_Routine = null;
            m_Playing = false;
            InvokeComplete();
        }

        void StopPlayback(bool notifyComplete)
        {
            if (m_Routine != null)
            {
                StopCoroutine(m_Routine);
                m_Routine = null;
            }

            if (audioSource != null) audioSource.Stop();

            bool wasPlaying = m_Playing;
            m_Playing = false;

            if (notifyComplete && wasPlaying) InvokeComplete();
        }

        void InvokeComplete()
        {
            Action callback = m_OnComplete;
            m_OnComplete = null;
            if (callback != null) callback();
        }
    }
}
