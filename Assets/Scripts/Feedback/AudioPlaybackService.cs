using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// シーン内 1 個の音声再生サービス。同時発音数 4〜6 の <see cref="AudioSource"/> プールと、
    /// ループ SE（警告アラーム／水流／排気ファン等）のハンドル管理を担う。
    /// 共通 AudioClip は司令塔決定（C-4）のとおり、Assets/Audio/ 直下の WAV 20 種を
    /// SceneBuilder が <see cref="AudioPlaybackService"/> のシリアライズフィールドへ割り当てる。
    /// 実行時の音波合成は行わない。
    /// </summary>
    public class AudioPlaybackService : MonoBehaviour
    {
        /// <summary>シーン唯一のインスタンス（未配置時は null）。</summary>
        public static AudioPlaybackService Instance { get; private set; }

        [Header("AudioClip（SceneBuilder が Assets/Audio/*.wav を割り当てる）")]
        [SerializeField] AudioClip uiSelect = null;
        [SerializeField] AudioClip grab = null;
        [SerializeField] AudioClip socketSnap = null;
        [SerializeField] AudioClip pourLoop = null;
        [SerializeField] AudioClip splash = null;
        [SerializeField] AudioClip filterBubbling = null;
        [SerializeField] AudioClip clogError = null;
        [SerializeField] AudioClip buttonClick = null;
        [SerializeField] AudioClip heaterHum = null;
        [SerializeField] AudioClip boiling = null;
        [SerializeField] AudioClip steamHiss = null;
        [SerializeField] AudioClip successChime = null;
        [SerializeField] AudioClip missionComplete = null;
        [SerializeField] AudioClip drink = null;
        [SerializeField] AudioClip reset = null;
        [SerializeField] AudioClip gravitySwitch = null;
        [SerializeField] AudioClip metalDrop = null;
        [SerializeField] AudioClip ballBounce = null;
        [SerializeField] AudioClip alarmLoop = null;
        [SerializeField] AudioClip exhaustFan = null;

        [Header("同時発音")]
        [SerializeField, Range(1, 8)] int oneShotPoolSize = 6;
        [SerializeField, Range(1, 6)] int loopPoolSize = 4;
        [SerializeField, Range(0f, 1f)] float masterVolume = 0.85f;
        [SerializeField] float minDistance = 0.15f;
        [SerializeField] float maxDistance = 8f;

        readonly List<AudioSource> m_OneShotSources = new List<AudioSource>();
        readonly List<AudioSource> m_LoopSources = new List<AudioSource>();
        readonly Dictionary<int, AudioSource> m_Loops = new Dictionary<int, AudioSource>();

        int m_NextOneShotIndex;
        int m_NextLoopHandle = 1;

        // ---- 割り当て済みクリップの読み取り（HapticAudioFeedbackService 等が参照する） ----

        public AudioClip UiSelect => uiSelect;
        public AudioClip Grab => grab;
        public AudioClip SocketSnap => socketSnap;
        public AudioClip PourLoop => pourLoop;
        public AudioClip Splash => splash;
        public AudioClip FilterBubbling => filterBubbling;
        public AudioClip ClogError => clogError;
        public AudioClip ButtonClick => buttonClick;
        public AudioClip HeaterHum => heaterHum;
        public AudioClip Boiling => boiling;
        public AudioClip SteamHiss => steamHiss;
        public AudioClip SuccessChime => successChime;
        public AudioClip MissionComplete => missionComplete;
        public AudioClip Drink => drink;
        public AudioClip Reset => reset;
        public AudioClip GravitySwitch => gravitySwitch;
        public AudioClip MetalDrop => metalDrop;
        public AudioClip BallBounce => ballBounce;
        public AudioClip AlarmLoop => alarmLoop;
        public AudioClip ExhaustFan => exhaustFan;

        void Awake()
        {
            Instance = this;
            BuildPool(m_OneShotSources, Mathf.Clamp(oneShotPoolSize, 1, 8), "OneShot");
            BuildPool(m_LoopSources, Mathf.Clamp(loopPoolSize, 1, 6), "Loop");
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// 単発 SE を再生する。空いている <see cref="AudioSource"/> を優先し、
        /// 全て使用中の場合はラウンドロビンで 1 本を再利用する（同時発音数の上限を守る）。
        /// </summary>
        /// <param name="clip">再生するクリップ（null なら何もしない）。</param>
        /// <param name="position">再生位置（ワールド座標）。</param>
        /// <param name="pitch">ピッチ（1.0 = 等倍。設計 3-2 の 0.9〜1.15 変動に使用）。</param>
        /// <param name="volume">音量倍率（0.0〜1.0。マスター音量と乗算される）。</param>
        public void PlayOneShot(AudioClip clip, Vector3 position, float pitch = 1f, float volume = 1f)
        {
            PlayClip(clip, position, pitch, volume, true);
        }

        /// <summary>補助音用。プールが埋まっていれば再生せず、先行する通知を途切れさせない。</summary>
        public void PlayIfFree(AudioClip clip, Vector3 position, float pitch, float volume)
        {
            PlayClip(clip, position, pitch, volume, false);
        }

        void PlayClip(AudioClip clip, Vector3 position, float pitch, float volume, bool canInterrupt)
        {
            if (clip == null) return;

            AudioSource source = null;
            for (int i = 0; i < m_OneShotSources.Count; i++)
            {
                if (!m_OneShotSources[i].isPlaying)
                {
                    source = m_OneShotSources[i];
                    break;
                }
            }

            if (source == null)
            {
                if (!canInterrupt || m_OneShotSources.Count == 0) return;
                source = m_OneShotSources[m_NextOneShotIndex % m_OneShotSources.Count];
                m_NextOneShotIndex++;
            }

            source.transform.position = position;
            source.clip = clip;
            source.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            source.volume = Mathf.Clamp01(volume) * Mathf.Clamp01(masterVolume);
            source.loop = false;
            source.Play();
        }

        /// <summary>
        /// ループ SE を開始する。
        /// </summary>
        /// <param name="clip">再生するクリップ（null なら -1 を返す）。</param>
        /// <param name="position">再生位置（ワールド座標）。</param>
        /// <param name="pitch">ピッチ。</param>
        /// <param name="volume">音量倍率。</param>
        /// <returns>停止用のループハンドル（無効時は -1）。</returns>
        public int PlayLoop(AudioClip clip, Vector3 position, float pitch = 1f, float volume = 1f)
        {
            if (clip == null || m_LoopSources.Count == 0) return -1;

            AudioSource source = null;
            for (int i = 0; i < m_LoopSources.Count; i++)
            {
                var candidate = m_LoopSources[i];
                if (candidate == null) continue;
                if (!candidate.isPlaying)
                {
                    source = candidate;
                    break;
                }
            }

            // 全て使用中の場合は最古のループを再利用する（ループは高々数本のため実用上十分）。
            if (source == null)
            {
                foreach (var pair in m_Loops)
                {
                    source = pair.Value;
                    m_Loops.Remove(pair.Key);
                    break;
                }
            }

            if (source == null) return -1;

            source.transform.position = position;
            source.clip = clip;
            source.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            source.volume = Mathf.Clamp01(volume) * Mathf.Clamp01(masterVolume);
            source.loop = true;
            source.Play();

            int handle = m_NextLoopHandle++;
            m_Loops[handle] = source;
            return handle;
        }

        /// <summary>
        /// ループ SE を停止する。
        /// </summary>
        /// <param name="handle"><see cref="PlayLoop"/> が返したハンドル。</param>
        public void StopLoop(int handle)
        {
            AudioSource source;
            if (!m_Loops.TryGetValue(handle, out source)) return;

            m_Loops.Remove(handle);
            if (source == null) return;

            source.loop = false;
            source.Stop();
            source.clip = null;
        }

        /// <summary>
        /// ループ SE のピッチを変更する（注ぎ中の 0.9〜1.15 変動用）。
        /// </summary>
        /// <param name="handle">ループハンドル。</param>
        /// <param name="pitch">新しいピッチ。</param>
        public void SetLoopPitch(int handle, float pitch)
        {
            AudioSource source;
            if (!m_Loops.TryGetValue(handle, out source) || source == null) return;

            source.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
        }

        /// <summary>
        /// ループ SE の再生位置を更新する。
        /// </summary>
        /// <param name="handle">ループハンドル。</param>
        /// <param name="position">新しいワールド座標。</param>
        public void SetLoopPosition(int handle, Vector3 position)
        {
            AudioSource source;
            if (!m_Loops.TryGetValue(handle, out source) || source == null) return;

            source.transform.position = position;
        }

        /// <summary>
        /// 全ループ SE を停止する（ミッションリセット用）。
        /// </summary>
        public void StopAllLoops()
        {
            var handles = new List<int>(m_Loops.Keys);
            for (int i = 0; i < handles.Count; i++) StopLoop(handles[i]);
        }

        void BuildPool(List<AudioSource> pool, int count, string prefix)
        {
            for (int i = 0; i < count; i++)
            {
                var sourceObject = new GameObject(prefix + "_AudioSource_" + i);
                sourceObject.transform.SetParent(transform, false);
                sourceObject.transform.localPosition = Vector3.zero;

                var source = sourceObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = minDistance;
                source.maxDistance = maxDistance;
                source.bypassReverbZones = true;

                pool.Add(source);
            }
        }
    }
}
