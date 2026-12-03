using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// ハプティクス・材質別 SE・継続 SE の一括管理サービス（設計 3-2 の全行を担当）。
    /// SE の実再生は <see cref="AudioPlaybackService"/> へ委譲し、本クラスは
    /// 設計表の振幅・秒数・材質別の音色選択のみを保持する。
    /// </summary>
    /// <remarks>
    /// W4/W5 のステーションは本クラスを直接呼ばない。イベント購読側
    /// （<see cref="MissionFeedbackHooks"/> / <see cref="MissionVfxBridge"/>）が呼び出す。
    /// </remarks>
    public class HapticAudioFeedbackService : MonoBehaviour
    {
        // ---- 設計 3-2 のハプティクス値（変更禁止） ----

        /// <summary>ホバー: 振幅。</summary>
        public const float HoverAmplitude = 0.10f;

        /// <summary>ホバー: 秒数。</summary>
        public const float HoverDuration = 0.02f;

        /// <summary>掴む: 振幅。</summary>
        public const float GrabAmplitude = 0.25f;

        /// <summary>掴む: 秒数。</summary>
        public const float GrabDuration = 0.04f;

        /// <summary>離す: 振幅。</summary>
        public const float ReleaseAmplitude = 0.12f;

        /// <summary>離す: 秒数。</summary>
        public const float ReleaseDuration = 0.03f;

        /// <summary>ソケットにはめる: 振幅。</summary>
        public const float SnapAmplitude = 0.65f;

        /// <summary>ソケットにはめる: 秒数。</summary>
        public const float SnapDuration = 0.08f;

        /// <summary>ボタンを押す: 振幅。</summary>
        public const float PressAmplitude = 0.45f;

        /// <summary>ボタンを押す: 秒数。</summary>
        public const float PressDuration = 0.05f;

        /// <summary>注ぐ（継続）: 振幅係数（tiltRate に乗算）。</summary>
        public const float PourAmplitudePerTilt = 0.12f;

        /// <summary>注ぐ（継続）: ハプティクス更新間隔（秒）。</summary>
        public const float PourUpdateInterval = 0.05f;

        /// <summary>重力切替: 振幅。</summary>
        public const float GravitySwitchAmplitude = 0.50f;

        /// <summary>重力切替: 秒数。</summary>
        public const float GravitySwitchDuration = 0.12f;

        /// <summary>危険反応検知: 振幅（両手）。</summary>
        public const float DangerAmplitude = 0.75f;

        /// <summary>危険反応検知: 1 パルスの秒数。</summary>
        public const float DangerPulseDuration = 0.10f;

        /// <summary>危険反応検知: パルス回数。</summary>
        public const int DangerPulseCount = 3;

        /// <summary>危険反応検知: パルス間隔（秒）。</summary>
        public const float DangerPulseInterval = 0.15f;

        /// <summary>失敗・無効操作: 振幅。</summary>
        public const float FailureAmplitude = 0.40f;

        /// <summary>失敗・無効操作: 1 パルスの秒数。</summary>
        public const float FailurePulseDuration = 0.06f;

        /// <summary>失敗・無効操作: パルス回数。</summary>
        public const int FailurePulseCount = 2;

        /// <summary>失敗・無効操作: パルス間隔（秒）。</summary>
        public const float FailurePulseInterval = 0.08f;

        /// <summary>ヒント SE の音量（微小クリック音の「低音量」）。</summary>
        public const float HoverVolume = 0.40f;

        /// <summary>加熱の唸り（heater_hum）ループの音量。注ぎ 0.55 より控えめ。</summary>
        public const float HeaterHumVolume = 0.45f;

        /// <summary>沸騰（boiling）ループの音量。</summary>
        public const float BoilingVolume = 0.45f;

        /// <summary>蒸気の噴き出し（steam_hiss）の音量。</summary>
        public const float SteamHissVolume = 0.40f;

        /// <summary>ろ過の泡音（filter_bubbling）ループの音量。</summary>
        public const float FilterBubblingVolume = 0.40f;

        /// <summary>リセット（reset）の音量。</summary>
        public const float ResetVolume = 0.60f;

        /// <summary>ステップ完了（success_chime）の音量。</summary>
        public const float StepSuccessVolume = 0.55f;

        /// <summary>シーン唯一のインスタンス（未配置時は null）。</summary>
        public static HapticAudioFeedbackService Instance { get; private set; }

        [SerializeField] AudioPlaybackService audioService = null;

        [Tooltip("Simulator 等ハプティクス非対応環境でログ出力するか（計画 §6.4 の確認手段）")]
        [SerializeField] bool logHapticsInEditor = true;

        int m_PourLoopHandle = -1;
        int m_AlarmLoopHandle = -1;
        int m_ExhaustLoopHandle = -1;
        int m_HeaterHumLoopHandle = -1;
        int m_BoilingLoopHandle = -1;
        int m_FilterBubblingLoopHandle = -1;
        float m_LastPourUpdateTime = -1f;
        Coroutine m_PulseRoutine;

        void Awake()
        {
            Instance = this;
            ResolveReferences();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // =====================================================================
        // 公開 API（計画 §2.4 の契約）
        // =====================================================================

        /// <summary>
        /// 指定コントローラーへ 1 回のハプティクスインパルスを送る。
        /// </summary>
        /// <param name="controller">対象コントローラー（null なら何もしない）。</param>
        /// <param name="amplitude">振幅（0.0〜1.0）。</param>
        /// <param name="duration">秒数。</param>
        public void PlayHaptic(XRBaseController controller, float amplitude, float duration)
        {
            if (controller == null || duration <= 0f) return;

            float clampedAmplitude = Mathf.Clamp01(amplitude);
            bool played = controller.SendHapticImpulse(clampedAmplitude, duration);

            if (!played && logHapticsInEditor && Application.isEditor)
            {
                Debug.Log("[Feedback] Haptic: " + clampedAmplitude + " / " + duration + "s");
            }
        }

        /// <summary>
        /// 両手へ断続パルスを送る（危険反応検知・純水完成の両手ハプティクス等）。
        /// </summary>
        /// <param name="amplitude">振幅（0.0〜1.0）。</param>
        /// <param name="duration">1 パルスの秒数。</param>
        /// <param name="pulses">パルス回数。</param>
        /// <param name="interval">パルス間隔（秒）。</param>
        public void PlayBothHandsPulse(float amplitude, float duration, int pulses, float interval)
        {
            var controllers = FindObjectsByType<XRBaseController>(FindObjectsSortMode.None);
            PlayPulse(controllers, amplitude, duration, pulses, interval);
        }

        /// <summary>
        /// 材質別 SE を再生する（設計 3-2 の「材質別ピック音／ロック音」）。
        /// </summary>
        /// <param name="material">表面材質。</param>
        /// <param name="type">操作種別。</param>
        /// <param name="position">再生位置。</param>
        /// <param name="pitch">ピッチ倍率（材質別プリセットに乗算される）。</param>
        public void PlayMaterialSound(SurfaceMaterialType material, InteractionSoundType type,
            Vector3 position, float pitch = 1f)
        {
            var service = ResolveAudioService();
            if (service == null) return;

            AudioClip clip = ResolveClip(service, material, type, out float presetPitch, out float volume);
            if (clip == null) return;

            service.PlayOneShot(clip, position, presetPitch * pitch, volume);
        }

        // =====================================================================
        // 設計 3-2 の行をまとめて実行する補助 API
        // =====================================================================

        /// <summary>
        /// 設計 3-2 の操作 1 行分（ハプティクス＋材質別 SE）を実行する。
        /// </summary>
        /// <param name="type">操作種別。</param>
        /// <param name="material">表面材質。</param>
        /// <param name="position">再生位置。</param>
        /// <param name="controller">操作した手のコントローラー。</param>
        /// <param name="pressAmplitude">押下系のみ上書きする振幅（0 以下なら設計値）。</param>
        /// <param name="pressDuration">押下系のみ上書きする秒数（0 以下なら設計値）。</param>
        public void PlayInteractionCue(InteractionSoundType type, SurfaceMaterialType material, Vector3 position,
            XRBaseController controller, float pressAmplitude = 0f, float pressDuration = 0f)
        {
            switch (type)
            {
                case InteractionSoundType.Hover:
                    PlayHaptic(controller, HoverAmplitude, HoverDuration);
                    break;
                case InteractionSoundType.Grab:
                    PlayHaptic(controller, GrabAmplitude, GrabDuration);
                    break;
                case InteractionSoundType.Release:
                    PlayHaptic(controller, ReleaseAmplitude, ReleaseDuration);
                    break;
                case InteractionSoundType.Snap:
                    PlayHaptic(controller, SnapAmplitude, SnapDuration);
                    break;
                case InteractionSoundType.Press:
                    PlayHaptic(controller,
                        pressAmplitude > 0f ? pressAmplitude : PressAmplitude,
                        pressDuration > 0f ? pressDuration : PressDuration);
                    break;
                case InteractionSoundType.Failure:
                    // 失敗は 2 連パルス（設計 3-2）
                    if (controller != null)
                    {
                        var single = new XRBaseController[] { controller };
                        PlayPulse(single, FailureAmplitude, FailurePulseDuration, FailurePulseCount, FailurePulseInterval);
                    }
                    break;
                default:
                    break;
            }

            if (type != InteractionSoundType.Release)
            {
                PlayMaterialSound(material, type, position);
            }
        }

        /// <summary>
        /// 注ぎ中の継続演出を更新する（設計 3-2「傾けて注ぐ（継続中）」）。
        /// ハプティクスは 0.05 秒間隔に間引き、水流ループ SE のピッチを 0.9〜1.15 で変動させる。
        /// </summary>
        /// <param name="position">注ぎ口の位置。</param>
        /// <param name="tiltRate">傾き率（0.0〜1.0）。</param>
        /// <param name="controller">注いでいる手のコントローラー（不明なら null）。</param>
        public void UpdatePourFeedback(Vector3 position, float tiltRate, XRBaseController controller)
        {
            var service = ResolveAudioService();
            float tilt = Mathf.Clamp01(tiltRate);

            if (service != null)
            {
                if (m_PourLoopHandle < 0)
                {
                    m_PourLoopHandle = service.PlayLoop(service.PourLoop, position, 1f, 0.55f);
                }
                else
                {
                    service.SetLoopPosition(m_PourLoopHandle, position);
                    service.SetLoopPitch(m_PourLoopHandle, Mathf.Lerp(0.9f, 1.15f, tilt));
                }
            }

            if (Time.time - m_LastPourUpdateTime < PourUpdateInterval) return;
            m_LastPourUpdateTime = Time.time;

            PlayHaptic(controller, PourAmplitudePerTilt * tilt, PourUpdateInterval);
        }

        /// <summary>
        /// 注ぎ中の継続演出を停止する。
        /// </summary>
        public void StopPourFeedback()
        {
            if (m_PourLoopHandle < 0) return;

            var service = ResolveAudioService();
            if (service != null) service.StopLoop(m_PourLoopHandle);
            m_PourLoopHandle = -1;
        }

        /// <summary>
        /// 警告アラーム（ループ）を開始し、両手へ断続ハプティクスを送る
        /// （設計 3-2「危険反応検知（M3）」）。
        /// </summary>
        /// <param name="position">チャンバー位置。</param>
        public void PlayDangerAlert(Vector3 position)
        {
            var service = ResolveAudioService();
            if (service != null && m_AlarmLoopHandle < 0)
            {
                m_AlarmLoopHandle = service.PlayLoop(service.AlarmLoop, position, 1f, 0.75f);
            }

            PlayBothHandsPulse(DangerAmplitude, DangerPulseDuration, DangerPulseCount, DangerPulseInterval);
        }

        /// <summary>
        /// 警告アラーム（ループ）を停止する。
        /// </summary>
        public void StopDangerAlert()
        {
            if (m_AlarmLoopHandle < 0) return;

            var service = ResolveAudioService();
            if (service != null) service.StopLoop(m_AlarmLoopHandle);
            m_AlarmLoopHandle = -1;
        }

        /// <summary>
        /// 強制排気ファン音（ループ）を開始する。
        /// </summary>
        /// <param name="position">チャンバー位置。</param>
        public void StartExhaustLoop(Vector3 position)
        {
            var service = ResolveAudioService();
            if (service == null || m_ExhaustLoopHandle >= 0) return;

            m_ExhaustLoopHandle = service.PlayLoop(service.ExhaustFan, position, 1f, 0.8f);
        }

        /// <summary>
        /// 強制排気ファン音（ループ）を停止する。
        /// </summary>
        public void StopExhaustLoop()
        {
            if (m_ExhaustLoopHandle < 0) return;

            var service = ResolveAudioService();
            if (service != null) service.StopLoop(m_ExhaustLoopHandle);
            m_ExhaustLoopHandle = -1;
        }

        /// <summary>
        /// 加熱の唸り（heater_hum・ループ）を開始する。開始済みなら何もしない。
        /// </summary>
        /// <param name="position">加熱台の位置。</param>
        public void StartHeaterHumLoop(Vector3 position)
        {
            if (m_HeaterHumLoopHandle >= 0) return;

            var service = ResolveAudioService();
            if (service == null) return;

            m_HeaterHumLoopHandle = service.PlayLoop(service.HeaterHum, position, 1f, HeaterHumVolume);
        }

        /// <summary>
        /// 加熱の唸り（ループ）を停止する。
        /// </summary>
        public void StopHeaterHumLoop()
        {
            StopLoopHandle(ref m_HeaterHumLoopHandle);
        }

        /// <summary>
        /// 沸騰（boiling・ループ）を開始する。開始済みなら何もしない。
        /// </summary>
        /// <param name="position">フラスコ位置。</param>
        public void StartBoilingLoop(Vector3 position)
        {
            if (m_BoilingLoopHandle >= 0) return;

            var service = ResolveAudioService();
            if (service == null) return;

            m_BoilingLoopHandle = service.PlayLoop(service.Boiling, position, 1f, BoilingVolume);
        }

        /// <summary>
        /// 沸騰（ループ）を停止する。
        /// </summary>
        public void StopBoilingLoop()
        {
            StopLoopHandle(ref m_BoilingLoopHandle);
        }

        /// <summary>
        /// 蒸気の噴き出し（steam_hiss）を 1 回再生する。
        /// </summary>
        /// <param name="position">フラスコ位置。</param>
        public void PlaySteamHiss(Vector3 position)
        {
            var service = ResolveAudioService();
            if (service == null) return;

            service.PlayOneShot(service.SteamHiss, position, 1f, SteamHissVolume);
        }

        /// <summary>
        /// ろ過の泡音（filter_bubbling・ループ）を開始する。既に鳴っていれば位置だけ更新する。
        /// </summary>
        /// <param name="position">ろ過筒の位置。</param>
        public void StartFilterBubblingLoop(Vector3 position)
        {
            var service = ResolveAudioService();
            if (service == null) return;

            if (m_FilterBubblingLoopHandle >= 0)
            {
                service.SetLoopPosition(m_FilterBubblingLoopHandle, position);
                return;
            }

            m_FilterBubblingLoopHandle = service.PlayLoop(service.FilterBubbling, position, 1f, FilterBubblingVolume);
        }

        /// <summary>
        /// ろ過の泡音（ループ）を停止する。
        /// </summary>
        public void StopFilterBubblingLoop()
        {
            StopLoopHandle(ref m_FilterBubblingLoopHandle);
        }

        /// <summary>
        /// ステップ完了のチャイム（success_chime）を 1 回再生する。
        /// </summary>
        /// <param name="position">再生位置。</param>
        /// <param name="volume">音量倍率（0 以下なら <see cref="StepSuccessVolume"/>）。</param>
        public void PlayStepSuccess(Vector3 position, float volume = 0f)
        {
            var service = ResolveAudioService();
            if (service == null) return;

            service.PlayOneShot(service.SuccessChime, position, 1f, volume > 0f ? volume : StepSuccessVolume);
        }

        /// <summary>
        /// リセット（reset）を 1 回再生し、鳴っている継続 SE を全て止める。
        /// ミッションリセット時のみ <see cref="MissionVfxBridge.ResetVfxState"/> から 1 箇所で呼ぶ。
        /// </summary>
        /// <param name="position">再生位置。</param>
        public void PlayResetAndStopContinuous(Vector3 position)
        {
            StopAllContinuous();

            var service = ResolveAudioService();
            if (service == null) return;

            service.PlayOneShot(service.Reset, position, 1f, ResetVolume);
        }

        /// <summary>
        /// 重力切替のハプティクス＋スウィープ SE を再生する（設計 3-2「重力切替（M2）」）。
        /// </summary>
        /// <param name="controller">押下した手のコントローラー。</param>
        /// <param name="position">コンソール位置。</param>
        /// <param name="pitch">重力値に応じたピッチ（低重力ほど高くする）。</param>
        public void PlayGravitySwitchCue(XRBaseController controller, Vector3 position, float pitch = 1f)
        {
            PlayHaptic(controller, GravitySwitchAmplitude, GravitySwitchDuration);

            var service = ResolveAudioService();
            if (service != null) service.PlayOneShot(service.GravitySwitch, position, pitch, 0.9f);
        }

        /// <summary>
        /// ファンファーレ SE を再生する（設計 3-3 の純水完成演出）。
        /// </summary>
        /// <param name="position">再生位置。</param>
        public void PlayFanfare(Vector3 position)
        {
            var service = ResolveAudioService();
            if (service != null) service.PlayOneShot(service.MissionComplete, position, 1f, 0.9f);
        }

        /// <summary>
        /// 全ての継続 SE を停止する（ミッションリセット用）。
        /// </summary>
        public void StopAllContinuous()
        {
            StopPourFeedback();
            StopDangerAlert();
            StopExhaustLoop();
            StopHeaterHumLoop();
            StopBoilingLoop();
            StopFilterBubblingLoop();

            var service = ResolveAudioService();
            if (service != null) service.StopAllLoops();
        }

        /// <summary>
        /// イベント引数から操作した手のコントローラーを取り出す。
        /// </summary>
        /// <param name="interactor">イベントの interactorObject（ホバー／選択に共通の基底 <see cref="IXRInteractor"/>）。</param>
        /// <returns>XRBaseController。取得できない場合は null。</returns>
        public static XRBaseController ResolveControllerFromInteractor(IXRInteractor interactor)
        {
            if (interactor == null) return null;

            var controllerInteractor = interactor as XRBaseControllerInteractor;
            return controllerInteractor != null ? controllerInteractor.xrController : null;
        }

        /// <summary>
        /// 選択中のインタラクターから操作した手のコントローラーを解決する。
        /// </summary>
        /// <param name="interactable">対象の interactable。</param>
        /// <returns>XRBaseController。未選択・非コントローラー操作なら null。</returns>
        public static XRBaseController ResolveControllerFromInteractable(XRBaseInteractable interactable)
        {
            if (interactable == null) return null;

            var selecting = interactable.interactorsSelecting;
            if (selecting == null) return null;

            for (int i = 0; i < selecting.Count; i++)
            {
                var controller = ResolveControllerFromInteractor(selecting[i]);
                if (controller != null) return controller;
            }

            return null;
        }

        // =====================================================================
        // 内部
        // =====================================================================

        void PlayPulse(XRBaseController[] controllers, float amplitude, float duration, int pulses, float interval)
        {
            if (controllers == null || controllers.Length == 0 || pulses <= 0) return;

            if (m_PulseRoutine != null) StopCoroutine(m_PulseRoutine);

            if (!isActiveAndEnabled)
            {
                for (int i = 0; i < controllers.Length; i++) PlayHaptic(controllers[i], amplitude, duration);
                return;
            }

            m_PulseRoutine = StartCoroutine(PulseRoutine(controllers, amplitude, duration, pulses, interval));
        }

        IEnumerator PulseRoutine(XRBaseController[] controllers, float amplitude, float duration, int pulses,
            float interval)
        {
            for (int pulse = 0; pulse < pulses; pulse++)
            {
                for (int i = 0; i < controllers.Length; i++) PlayHaptic(controllers[i], amplitude, duration);

                if (pulse < pulses - 1) yield return new WaitForSeconds(interval);
            }

            m_PulseRoutine = null;
        }

        /// <summary>
        /// [SerializeField] 参照の null フォールバック解決（Awake で呼ぶ）。
        /// 未割り当ての場合はシーン内の唯一インスタンスから取得する。
        /// </summary>
        private void ResolveReferences()
        {
            if (audioService == null) audioService = AudioPlaybackService.Instance;
            if (audioService == null) audioService = FindFirstObjectByType<AudioPlaybackService>();
        }

        AudioPlaybackService ResolveAudioService()
        {
            ResolveReferences();
            return audioService;
        }

        /// <summary>
        /// 保持しているループハンドルを停止し、ハンドルを -1 に戻す。
        /// </summary>
        void StopLoopHandle(ref int handle)
        {
            if (handle < 0) return;

            var service = ResolveAudioService();
            if (service != null) service.StopLoop(handle);
            handle = -1;
        }

        static AudioClip ResolveClip(AudioPlaybackService service, SurfaceMaterialType material,
            InteractionSoundType type, out float pitch, out float volume)
        {
            pitch = 1f;
            volume = 1f;

            switch (type)
            {
                case InteractionSoundType.Hover:
                    volume = HoverVolume;
                    return service.UiSelect;

                case InteractionSoundType.Grab:
                    return ResolvePickClip(service, material, out pitch, out volume);

                case InteractionSoundType.Release:
                    // 設計 3-2「離す：無音（衝突時のみ再生）」
                    return null;

                case InteractionSoundType.Snap:
                    pitch = GetMaterialPitch(material, snap: true);
                    volume = 0.9f;
                    return service.SocketSnap;

                case InteractionSoundType.Press:
                    pitch = GetMaterialPitch(material, snap: false);
                    return service.ButtonClick;

                case InteractionSoundType.Failure:
                    pitch = 0.9f;
                    volume = 0.8f;
                    return service.ClogError;

                case InteractionSoundType.Alarm:
                    return service.AlarmLoop;

                case InteractionSoundType.Exhaust:
                    return service.ExhaustFan;

                case InteractionSoundType.Fanfare:
                    return service.MissionComplete;

                case InteractionSoundType.Drink:
                    return service.Drink;

                default:
                    return null;
            }
        }

        static AudioClip ResolvePickClip(AudioPlaybackService service, SurfaceMaterialType material,
            out float pitch, out float volume)
        {
            pitch = GetMaterialPitch(material, snap: false);
            volume = 0.85f;

            switch (material)
            {
                case SurfaceMaterialType.Glass:
                    // 高音コツン
                    return service.Grab;

                case SurfaceMaterialType.Metal:
                    // 重めのコン（金属落下音を低めに）
                    pitch = 1.05f;
                    return service.MetalDrop != null ? service.MetalDrop : service.Grab;

                case SurfaceMaterialType.Rock:
                    pitch = 0.95f;
                    return service.MetalDrop != null ? service.MetalDrop : service.Grab;

                case SurfaceMaterialType.Rubber:
                    volume = 0.7f;
                    return service.BallBounce != null ? service.BallBounce : service.Grab;

                case SurfaceMaterialType.Water:
                    return service.Splash;

                case SurfaceMaterialType.Fabric:
                case SurfaceMaterialType.Plastic:
                    volume = 0.6f;
                    return service.Grab;

                default:
                    return service.Grab;
            }
        }

        static float GetMaterialPitch(SurfaceMaterialType material, bool snap)
        {
            switch (material)
            {
                case SurfaceMaterialType.Glass:
                    return snap ? 1.10f : 1.18f;
                case SurfaceMaterialType.Metal:
                    return snap ? 0.92f : 0.90f;
                case SurfaceMaterialType.Rock:
                    return snap ? 0.88f : 0.82f;
                case SurfaceMaterialType.Fabric:
                    return snap ? 1.00f : 1.06f;
                case SurfaceMaterialType.Plastic:
                    return snap ? 1.05f : 1.10f;
                case SurfaceMaterialType.Rubber:
                    return snap ? 0.97f : 0.95f;
                case SurfaceMaterialType.Water:
                    return 1.00f;
                default:
                    return 1.00f;
            }
        }
    }
}
