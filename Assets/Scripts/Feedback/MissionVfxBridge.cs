using System;
using System.Collections;
using System.Collections.Generic;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Interaction;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Effects;
using PlanetSurvival.Missions.Chemical;
using PlanetSurvival.Missions.Gravity;
using PlanetSurvival.Missions.WaterPurification;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// 設計 3-1 の「VFX 6 種 → ゲームイベント接続対応表」を実装するイベント→VFX 仲介ブリッジ。
    /// 既存 <c>PlanetSurvival.Effects</c> の 6 クラスは一切変更せず、
    /// <c>Play()</c> / <c>Stop()</c> / <c>SetIntensity(float)</c> のみを呼ぶ。
    /// </summary>
    /// <remarks>
    /// 蒸留温度（設計 3-1 の <c>temp</c>）は <see cref="DistillationUnit"/> が公開していないため、
    /// 司令塔決定（§3.5 橋寄せ）に従い <see cref="DistillationUnit.IsDistilling"/> の経過から
    /// <c>temp = Lerp(20, 100, elapsed / 8.0)</c> を合成して使う（DistillationUnit は改変しない）。
    /// </remarks>
    public class MissionVfxBridge : MonoBehaviour
    {
        /// <summary>蒸留 1 回の加熱時間（秒）。DistillationUnit の内部定数 8.0f と同値（橋寄せ用）。</summary>
        public const float DistillationDurationSeconds = 8f;

        /// <summary>蒸留温度の下限（合成値の起点, ℃）。</summary>
        public const float DistillationMinTemp = 20f;

        /// <summary>蒸留温度の上限（合成値の終点, ℃）。</summary>
        public const float DistillationMaxTemp = 100f;

        /// <summary>設計 3-1: SteamEffect を出し始める温度 (℃)。</summary>
        public const float SteamTempThreshold = 65f;

        /// <summary>設計 3-1: BubbleEffect を出し始める温度 (℃)。</summary>
        public const float BubbleTempThreshold = 80f;

        /// <summary>設計 3-1: 蒸留滴下の SplashEffect 強度。</summary>
        public const float DripSplashIntensity = 0.3f;

        /// <summary>設計 3-1: M3 突沸（組 2）の SplashEffect 強度。</summary>
        public const float SurgeSplashIntensity = 0.85f;

        /// <summary>設計 3-1: 着水 Splash の係数（tiltRate × 0.8）。</summary>
        public const float SplashTiltFactor = 0.8f;

        /// <summary>設計 3-1: M2 命中の SuccessSparkleEffect 強度。</summary>
        public const float TargetHitSparkleIntensity = 0.7f;

        /// <summary>設計 3-1: ミッション完了の SuccessSparkleEffect 強度。</summary>
        public const float CompletedSparkleIntensity = 0.85f;

        /// <summary>設計 3-1: 純水完成の SuccessSparkleEffect 強度。</summary>
        public const float PureWaterSparkleIntensity = 1.0f;

        /// <summary>蒸留の滴下が始まるタイマー比率（DistillationUnit の 0.35 と同値）。</summary>
        const float k_DripStartRatio = 0.35f;

        /// <summary>滴下 Splash を再生し直す間隔（秒）。</summary>
        const float k_DripSplashInterval = 1.0f;

        /// <summary>ヒーター発光のランプアップ秒数（設計 3-1「起動 1.5s でランプアップ」）。</summary>
        const float k_HeaterRampSeconds = 1.5f;

        /// <summary>ろ過の泡音（filter_bubbling）を鳴らし続ける秒数。滴下 VFX の継続時間に合わせる。</summary>
        const float k_FilterBubblingSeconds = 0.6f;

        [Header("M1 参照")]
        [SerializeField] FiltrationUnit filtrationUnit = null;
        [SerializeField] DistillationUnit distillationUnit = null;
        [SerializeField] HeaterPlateController heaterPlate = null;
        [SerializeField] PourableContainer[] pourSources = null;

        [Header("M2 参照")]
        [SerializeField] TargetThrowStation throwStation = null;
        [SerializeField] GravityFieldManager gravityFieldManager = null;
        [SerializeField] Renderer gravityConsoleFrame = null;

        [Header("M3 参照")]
        [SerializeField] ReactionBeaker reactionBeaker = null;
        [SerializeField] DraftChamberController draftChamber = null;
        [SerializeField] Transform beakerShakeTarget = null;

        [Header("共通")]
        [SerializeField] MissionManager missionManager = null;
        [SerializeField] SuccessSparkleEffect pureWaterSparkle = null;
        [SerializeField] SuccessSparkleEffect targetRingSparkle = null;
        [SerializeField] SuccessSparkleEffect completedSparkle = null;

        [Header("VFX（SceneBuilder が配置）")]
        [SerializeField] PourStreamEffect pourStreamFiltration = null;
        [SerializeField] PourStreamEffect pourStreamBeaker = null;
        [SerializeField] SplashEffect splashFiltration = null;
        [SerializeField] SplashEffect splashDistillation = null;
        [SerializeField] SplashEffect splashBeaker = null;
        [SerializeField] BubbleEffect bubbleFlask = null;
        [SerializeField] BubbleEffect bubbleBeaker = null;
        [SerializeField] SteamEffect steamFlask = null;
        [SerializeField] SteamEffect steamBeaker = null;
        [SerializeField] SteamEffect steamBeakerChlorine = null;
        [SerializeField] HeaterGlowEffect heaterGlowPlate = null;
        [SerializeField] HeaterGlowEffect heaterGlowBeaker = null;

        readonly Dictionary<PourableContainer, Action<bool, float>> m_PourHandlers =
            new Dictionary<PourableContainer, Action<bool, float>>();

        static readonly int k_BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int k_EmissionColorId = Shader.PropertyToID("_EmissionColor");

        MaterialPropertyBlock m_FramePropertyBlock;
        Coroutine m_ExhaustFadeRoutine;
        Coroutine m_BeakerShakeRoutine;
        Coroutine m_FilterBubblingRoutine;
        float m_DistillElapsed;
        float m_LastDripSplashTime = -100f;
        bool m_WasDistilling;
        bool m_SteamActive;
        bool m_BubbleActive;
        float m_DistillStartTime = -1f;
        bool m_DistillStartedMeasured;

        void Awake()
        {
            if (missionManager == null) missionManager = FindFirstObjectByType<MissionManager>();
            if (gravityConsoleFrame != null) ApplyGravityFrameColor(
                gravityFieldManager != null ? gravityFieldManager.CurrentGravityType : GravityType.Earth);
        }

        void OnEnable()
        {
            SubscribePourSources();

            if (filtrationUnit != null) filtrationUnit.OnFiltrationTargetReached += HandleFiltrationTargetReached;
            if (filtrationUnit != null) filtrationUnit.OnWaterFiltered += PlayFilterBubbling;
            if (heaterPlate != null) heaterPlate.OnPowerButtonPressed += HandleHeaterPowerPressed;
            if (throwStation != null) throwStation.OnTargetHit += HandleTargetHit;
            if (gravityFieldManager != null) gravityFieldManager.OnGravityChanged += HandleGravityChanged;

            if (reactionBeaker != null)
            {
                reactionBeaker.OnReactionTriggered += HandleReactionTriggered;
                reactionBeaker.OnBeakerCleared += HandleBeakerCleared;
            }

            if (draftChamber != null)
            {
                draftChamber.OnAlarmStarted += HandleAlarmStarted;
                draftChamber.OnAlarmStopped += HandleAlarmStopped;
                draftChamber.OnExhaustStarted += HandleExhaustStarted;
                draftChamber.OnExhaustCompleted += HandleExhaustCompleted;
            }

            if (missionManager != null) missionManager.OnStateChanged += HandleStateChanged;
        }

        void OnDisable()
        {
            UnsubscribePourSources();

            if (filtrationUnit != null) filtrationUnit.OnFiltrationTargetReached -= HandleFiltrationTargetReached;
            if (filtrationUnit != null) filtrationUnit.OnWaterFiltered -= PlayFilterBubbling;
            if (heaterPlate != null) heaterPlate.OnPowerButtonPressed -= HandleHeaterPowerPressed;
            if (throwStation != null) throwStation.OnTargetHit -= HandleTargetHit;
            if (gravityFieldManager != null) gravityFieldManager.OnGravityChanged -= HandleGravityChanged;

            if (reactionBeaker != null)
            {
                reactionBeaker.OnReactionTriggered -= HandleReactionTriggered;
                reactionBeaker.OnBeakerCleared -= HandleBeakerCleared;
            }

            if (draftChamber != null)
            {
                draftChamber.OnAlarmStarted -= HandleAlarmStarted;
                draftChamber.OnAlarmStopped -= HandleAlarmStopped;
                draftChamber.OnExhaustStarted -= HandleExhaustStarted;
                draftChamber.OnExhaustCompleted -= HandleExhaustCompleted;
            }

            if (missionManager != null) missionManager.OnStateChanged -= HandleStateChanged;

            if (m_ExhaustFadeRoutine != null)
            {
                StopCoroutine(m_ExhaustFadeRoutine);
                m_ExhaustFadeRoutine = null;
            }

            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback != null) feedback.StopAllContinuous();
        }

        void Update()
        {
            UpdateDistillationBridge();
        }

        // =====================================================================
        // M1: 注ぎ・蒸留・純水完成
        // =====================================================================

        void SubscribePourSources()
        {
            m_PourHandlers.Clear();
            if (pourSources == null) return;

            for (int i = 0; i < pourSources.Length; i++)
            {
                var source = pourSources[i];
                if (source == null) continue;

                var captured = source;
                Action<bool, float> handler = (isPouring, tiltRate) =>
                    HandlePourStateChanged(captured, isPouring, tiltRate);

                m_PourHandlers[source] = handler;
                source.OnPourStateChanged += handler;
            }
        }

        void UnsubscribePourSources()
        {
            foreach (var pair in m_PourHandlers)
            {
                if (pair.Key != null) pair.Key.OnPourStateChanged -= pair.Value;
            }

            m_PourHandlers.Clear();
        }

        void HandlePourStateChanged(PourableContainer source, bool isPouring, float tiltRate)
        {
            if (source == null) return;

            var stream = ResolvePourStream(source.transform.position);
            var splash = ResolvePourSplash(source.transform.position);
            var feedback = HapticAudioFeedbackService.Instance;

            if (isPouring)
            {
                // 設計 3-1: 傾き率 tiltRate（0.2〜1.0）をそのまま SetIntensity に渡す
                if (stream != null)
                {
                    stream.Play();
                    stream.SetIntensity(Mathf.Clamp01(tiltRate));
                }

                if (splash != null)
                {
                    splash.Play();
                    splash.SetIntensity(Mathf.Clamp01(tiltRate) * SplashTiltFactor);
                }

                if (feedback != null)
                {
                    var grab = source.GetComponent<XRGrabInteractable>();
                    var controller = HapticAudioFeedbackService.ResolveControllerFromInteractable(grab);
                    feedback.UpdatePourFeedback(source.transform.position, tiltRate, controller);
                }

                return;
            }

            if (stream != null) stream.Stop();
            if (splash != null) splash.Stop();
            if (feedback != null) feedback.StopPourFeedback();
        }

        PourStreamEffect ResolvePourStream(Vector3 sourcePosition)
        {
            if (pourStreamFiltration == null) return pourStreamBeaker;
            if (pourStreamBeaker == null) return pourStreamFiltration;

            float toFiltration = Vector3.SqrMagnitude(pourStreamFiltration.transform.position - sourcePosition);
            float toBeaker = Vector3.SqrMagnitude(pourStreamBeaker.transform.position - sourcePosition);
            return toFiltration <= toBeaker ? pourStreamFiltration : pourStreamBeaker;
        }

        SplashEffect ResolvePourSplash(Vector3 sourcePosition)
        {
            if (splashFiltration == null) return splashBeaker;
            if (splashBeaker == null) return splashFiltration;

            float toFiltration = Vector3.SqrMagnitude(splashFiltration.transform.position - sourcePosition);
            float toBeaker = Vector3.SqrMagnitude(splashBeaker.transform.position - sourcePosition);
            return toFiltration <= toBeaker ? splashFiltration : splashBeaker;
        }

        void HandleFiltrationTargetReached()
        {
            // 受けビーカーが目標量へ達したら、着水演出を止める（設計 3-1 の Play/Stop 対）。
            if (splashFiltration != null) splashFiltration.Stop();
        }

        /// <summary>
        /// ろ過筒へ水が通った時に、滴下 VFX と同じ継続時間だけ泡音ループを鳴らす
        /// （<see cref="k_FilterBubblingSeconds"/> 経過で必ず停止する）。
        /// </summary>
        void PlayFilterBubbling()
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            Vector3 position = filtrationUnit != null ? filtrationUnit.transform.position : transform.position;
            feedback.StartFilterBubblingLoop(position);

            if (!isActiveAndEnabled) return;

            if (m_FilterBubblingRoutine != null) StopCoroutine(m_FilterBubblingRoutine);
            m_FilterBubblingRoutine = StartCoroutine(StopFilterBubblingAfterDelay());
        }

        IEnumerator StopFilterBubblingAfterDelay()
        {
            yield return new WaitForSeconds(k_FilterBubblingSeconds);

            m_FilterBubblingRoutine = null;

            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback != null) feedback.StopFilterBubblingLoop();
        }

        /// <summary>
        /// 加熱系の継続 SE を停止する（heater_hum / boiling）。
        /// </summary>
        static void StopHeatingSounds()
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            feedback.StopHeaterHumLoop();
            feedback.StopBoilingLoop();
        }

        /// <summary>
        /// 加熱の唸り（heater_hum）を、加熱開始から <see cref="k_HeaterRampSeconds"/> の間だけループ再生する。
        /// </summary>
        void UpdateHeaterHumLoop()
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            if (m_DistillElapsed >= k_HeaterRampSeconds)
            {
                feedback.StopHeaterHumLoop();
                return;
            }

            Vector3 position = heaterPlate != null ? heaterPlate.transform.position : transform.position;
            feedback.StartHeaterHumLoop(position);
        }

        void HandleHeaterPowerPressed()
        {
            // 設計 3-1: ヒーター ON で HeaterGlowEffect.Play()（強度は 1.5s でランプアップ）
            if (heaterGlowPlate == null) return;

            heaterGlowPlate.Play();
            heaterGlowPlate.SetIntensity(0f);
        }

        void UpdateDistillationBridge()
        {
            if (distillationUnit == null) return;

            if (!distillationUnit.IsDistilling)
            {
                if (m_WasDistilling)
                {
                    m_WasDistilling = false;
                    m_DistillElapsed = 0f;
                    m_LastDripSplashTime = -100f;
                    StopHeatingVfx();
                }

                return;
            }

            m_WasDistilling = true;
            m_DistillElapsed += Time.deltaTime;

            float ratio = Mathf.Clamp01(m_DistillElapsed / DistillationDurationSeconds);
            float temp = Mathf.Lerp(DistillationMinTemp, DistillationMaxTemp, ratio);

            // heater_hum: 加熱開始から 1.5s（HeaterGlowEffect のランプアップと同区間）だけループ再生
            UpdateHeaterHumLoop();

            // HeaterGlowEffect: 起動 1.5s で 0 → 1 へランプアップ
            if (heaterGlowPlate != null)
            {
                if (!heaterGlowPlate.IsPlaying) heaterGlowPlate.Play();
                heaterGlowPlate.SetIntensity(Mathf.Clamp01(m_DistillElapsed / k_HeaterRampSeconds));
            }

            // SteamEffect: 65℃ 到達で Play、強度は InverseLerp(65,100,temp)
            if (steamFlask != null)
            {
                if (temp >= SteamTempThreshold)
                {
                    if (!m_SteamActive)
                    {
                        m_SteamActive = true;
                        steamFlask.Play();

                        // steam_hiss: 蒸気が出始めた瞬間に 1 回だけ鳴らす
                        var feedback = HapticAudioFeedbackService.Instance;
                        if (feedback != null) feedback.PlaySteamHiss(steamFlask.transform.position);
                    }

                    steamFlask.SetIntensity(Mathf.InverseLerp(SteamTempThreshold, DistillationMaxTemp, temp));
                }
                else if (m_SteamActive)
                {
                    m_SteamActive = false;
                    steamFlask.Stop();
                }
            }

            // BubbleEffect: 80℃ 到達で Play、強度は InverseLerp(80,100,temp)
            if (bubbleFlask != null)
            {
                if (temp >= BubbleTempThreshold)
                {
                    if (!m_BubbleActive)
                    {
                        m_BubbleActive = true;
                        bubbleFlask.Play();

                        // boiling: 泡立ち始めたら沸騰音ループを開始（加熱終了・リセットで停止）
                        var feedback = HapticAudioFeedbackService.Instance;
                        if (feedback != null) feedback.StartBoilingLoop(bubbleFlask.transform.position);
                    }

                    bubbleFlask.SetIntensity(Mathf.InverseLerp(BubbleTempThreshold, DistillationMaxTemp, temp));
                }
                else if (m_BubbleActive)
                {
                    m_BubbleActive = false;
                    bubbleFlask.Stop();
                }
            }

            // 蒸留滴下: 滴下開始（0.35）以降、1 秒ごとに SplashEffect(0.3) を再生
            if (ratio >= k_DripStartRatio && Time.time - m_LastDripSplashTime >= k_DripSplashInterval)
            {
                m_LastDripSplashTime = Time.time;
                if (splashDistillation != null)
                {
                    splashDistillation.SetIntensity(DripSplashIntensity);
                    splashDistillation.Play();
                }
            }
        }

        void StopHeatingVfx()
        {
            m_SteamActive = false;
            m_BubbleActive = false;

            StopHeatingSounds();

            if (heaterGlowPlate != null) heaterGlowPlate.Stop();
            if (steamFlask != null) steamFlask.Stop();
            if (bubbleFlask != null) bubbleFlask.Stop();
            if (splashDistillation != null) splashDistillation.Stop();
        }

        /// <summary>
        /// 純水完成時（<see cref="DistillationUnit.OnDistillationCompleted"/> から
        /// <see cref="PureWaterCelebrationSequence"/> が呼ぶ）のスパークル再生。
        /// </summary>
        public void PlayPureWaterSparkle()
        {
            if (pureWaterSparkle == null) return;

            pureWaterSparkle.SetIntensity(PureWaterSparkleIntensity);
            pureWaterSparkle.Play();
        }

        // =====================================================================
        // M2: ターゲット命中・重力切替
        // =====================================================================

        void HandleTargetHit(GravityType gravity)
        {
            // 設計 3-1: M2 命中は SuccessSparkleEffect(0.7f)
            if (targetRingSparkle != null)
            {
                targetRingSparkle.SetIntensity(TargetHitSparkleIntensity);
                targetRingSparkle.Play();
            }

            var feedback = HapticAudioFeedbackService.Instance;
            var audio = AudioPlaybackService.Instance;
            if (audio != null && targetRingSparkle != null)
            {
                audio.PlayOneShot(audio.SuccessChime, targetRingSparkle.transform.position, 1f, 0.8f);
            }

            if (feedback != null) feedback.PlayBothHandsPulse(0.35f, 0.06f, 2, 0.10f);
        }

        void HandleGravityChanged(GravityType type, float acceleration)
        {
            ApplyGravityFrameColor(type);

            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            // 設計 1-1 / 1-4: 重力値に応じてピッチ変調（低重力ほど高音）
            float pitch = Mathf.Lerp(1.15f, 0.95f,
                Mathf.InverseLerp(GravityPresets.MoonAcceleration, GravityPresets.EarthAcceleration, acceleration));

            // 押下した手のコントローラーは OnGravityChanged(type, acceleration) の引数に無いため特定できない。
            // ハプティクスは重力ボタンの MissionFeedbackHooks（playPressSound = false でも PlayHaptic は実行）が
            // 押下した手へ既に与えているので、ここでは controller = null で SE のみを鳴らす。
            Vector3 position = gravityConsoleFrame != null ? gravityConsoleFrame.transform.position : transform.position;
            feedback.PlayGravitySwitchCue(null, position, pitch);
        }

        void ApplyGravityFrameColor(GravityType type)
        {
            if (gravityConsoleFrame == null) return;

            if (m_FramePropertyBlock == null) m_FramePropertyBlock = new MaterialPropertyBlock();

            gravityConsoleFrame.GetPropertyBlock(m_FramePropertyBlock);

            Color color = GravityPresets.GetConsoleColor(type);
            m_FramePropertyBlock.SetColor(k_BaseColorId, color);
            m_FramePropertyBlock.SetColor(k_EmissionColorId, color * 0.8f);

            gravityConsoleFrame.SetPropertyBlock(m_FramePropertyBlock);
        }

        // =====================================================================
        // M3: 反応 VFX・警告・排気
        // =====================================================================

        void HandleReactionTriggered(ChemicalReactionData reaction)
        {
            if (reaction == null) return;

            StopBeakerVfx();

            if (reaction.bubbleIntensity > 0f && bubbleBeaker != null)
            {
                bubbleBeaker.SetIntensity(reaction.bubbleIntensity);
                bubbleBeaker.Play();
            }

            if (reaction.useSteam)
            {
                var steam = reaction.reactionId == ChemicalReactionId.ToxicGas && steamBeakerChlorine != null
                    ? steamBeakerChlorine
                    : steamBeaker;

                if (steam != null)
                {
                    steam.SetIntensity(1f);
                    steam.Play();
                }
            }

            if (reaction.useHeaterGlow && heaterGlowBeaker != null)
            {
                heaterGlowBeaker.SetIntensity(1f);
                heaterGlowBeaker.Play();
            }

            if (reaction.useSplash && splashBeaker != null)
            {
                splashBeaker.SetIntensity(SurgeSplashIntensity);
                splashBeaker.Play();
            }
        }

        void HandleBeakerCleared()
        {
            StopBeakerVfx();
        }

        void StopBeakerVfx()
        {
            if (bubbleBeaker != null) bubbleBeaker.Stop();
            if (steamBeaker != null) steamBeaker.Stop();
            if (steamBeakerChlorine != null) steamBeakerChlorine.Stop();
            if (heaterGlowBeaker != null) heaterGlowBeaker.Stop();
            if (splashBeaker != null) splashBeaker.Stop();
        }

        void HandleAlarmStarted(ChemicalReactionData reaction)
        {
            Vector3 position = beakerShakeTarget != null ? beakerShakeTarget.position : transform.position;

            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback != null) feedback.PlayDangerAlert(position);

            if (beakerShakeTarget != null && isActiveAndEnabled)
            {
                if (m_BeakerShakeRoutine != null) StopCoroutine(m_BeakerShakeRoutine);
                m_BeakerShakeRoutine = StartCoroutine(ShakeBeakerRoutine());
            }
        }

        void HandleAlarmStopped()
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback != null) feedback.StopDangerAlert();
        }

        void HandleExhaustStarted(float durationSeconds)
        {
            var position = draftChamber != null ? draftChamber.transform.position : transform.position;
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback != null) feedback.StartExhaustLoop(position);

            // 設計 3-1: 排気中 2 秒かけて VFX 強度を 1.0 → 0.0 へ線形補間
            if (m_ExhaustFadeRoutine != null) StopCoroutine(m_ExhaustFadeRoutine);
            if (isActiveAndEnabled) m_ExhaustFadeRoutine = StartCoroutine(FadeBeakerVfx(durationSeconds));
        }

        void HandleExhaustCompleted(ChemicalReactionData reaction)
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback != null) feedback.StopExhaustLoop();

            StopBeakerVfx();
        }

        IEnumerator FadeBeakerVfx(float durationSeconds)
        {
            float duration = durationSeconds > 0f ? durationSeconds : DraftChamberController.ExhaustDurationSeconds;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float intensity = Mathf.Lerp(1f, 0f, Mathf.Clamp01(elapsed / duration));

                if (bubbleBeaker != null) bubbleBeaker.SetIntensity(intensity);
                if (steamBeaker != null) steamBeaker.SetIntensity(intensity);
                if (steamBeakerChlorine != null) steamBeakerChlorine.SetIntensity(intensity);
                if (heaterGlowBeaker != null) heaterGlowBeaker.SetIntensity(intensity);
                if (splashBeaker != null) splashBeaker.SetIntensity(intensity * SurgeSplashIntensity);

                yield return null;
            }

            StopBeakerVfx();
            m_ExhaustFadeRoutine = null;
        }

        IEnumerator ShakeBeakerRoutine()
        {
            // 設計 3-2: ビーカーの小刻みシェイク（カメラは絶対に揺らさない）
            const int k_Shakes = 3;
            for (int i = 0; i < k_Shakes; i++)
            {
                ObjectJuiceUtility.PlayBounce(beakerShakeTarget, 0.97f, 1.02f, 0.14f);
                yield return new WaitForSeconds(0.16f);
            }

            m_BeakerShakeRoutine = null;
        }

        // =====================================================================
        // 共通: Completed 演出とリセット
        // =====================================================================

        void HandleStateChanged(MissionState previousState, MissionState newState)
        {
            if (newState == MissionState.Completed)
            {
                if (completedSparkle != null)
                {
                    completedSparkle.SetIntensity(CompletedSparkleIntensity);
                    completedSparkle.Play();
                }

                // 全ミッション共通の完了ファンファーレ（mission_complete.wav）。
                // M1 は PureWaterCelebrationSequence が純水完成（蒸留完了＝Result 遷移）で同じ SE を
                // 鳴らしているため、Result → Completed では二重再生を避けて鳴らさない。
                if (previousState != MissionState.Result) PlayCompletionFanfare();

                return;
            }

            if (newState == MissionState.Idle) ResetVfxState();
        }

        void PlayCompletionFanfare()
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            Vector3 position = completedSparkle != null ? completedSparkle.transform.position : transform.position;
            feedback.PlayFanfare(position);
        }

        void ResetVfxState()
        {
            if (m_ExhaustFadeRoutine != null)
            {
                StopCoroutine(m_ExhaustFadeRoutine);
                m_ExhaustFadeRoutine = null;
            }

            if (m_FilterBubblingRoutine != null)
            {
                StopCoroutine(m_FilterBubblingRoutine);
                m_FilterBubblingRoutine = null;
            }

            m_DistillElapsed = 0f;
            m_WasDistilling = false;
            m_LastDripSplashTime = -100f;
            StopHeatingVfx();
            StopBeakerVfx();

            if (pourStreamFiltration != null) pourStreamFiltration.Stop();
            if (pourStreamBeaker != null) pourStreamBeaker.Stop();
            if (splashFiltration != null) splashFiltration.Stop();

            // 継続 SE の停止＋reset.wav の再生はこの 1 箇所に集約する
            // （MissionManager.ResetAll は UpdateStepForState 経由で Idle 遷移を起こす）。
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback != null) feedback.PlayResetAndStopContinuous(transform.position);
        }
    }
}
