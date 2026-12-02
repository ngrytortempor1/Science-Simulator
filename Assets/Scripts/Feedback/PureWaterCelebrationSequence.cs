using System.Collections;
using PlanetSurvival.Effects;
using PlanetSurvival.Missions.WaterPurification;
using TMPro;
using UnityEngine;

namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// 設計 3-3「純水完成時の褒め演出シーケンス」をコルーチンで実装する。
    /// 0.00s / 0.20s / 0.32s / 1.20s のタイムラインをそのまま写し、
    /// <see cref="MissionManager"/> への <c>Result</c> 遷移は行わない（M1 コントローラの責務）。
    /// </summary>
    public class PureWaterCelebrationSequence : MonoBehaviour
    {
        /// <summary>最後の 1 滴の SplashEffect 強度（設計 3-3 の 0.00s）。</summary>
        public const float FinalDropSplashIntensity = 0.4f;

        /// <summary>溜め演出のスケール（設計 3-3 の 0.20s）。</summary>
        public const float SqueezeScale = 0.92f;

        /// <summary>溜め演出の秒数（設計 3-3 の 0.20s）。</summary>
        public const float SqueezeSeconds = 0.12f;

        /// <summary>解放時のオーバーシュート倍率（設計 3-3 の 0.32s）。</summary>
        public const float ReleaseOvershootScale = 1.14f;

        /// <summary>解放バウンスの秒数（設計 3-3 の 0.32s）。</summary>
        public const float ReleaseSeconds = 0.25f;

        /// <summary>1 段目の両手ハプティクス振幅（設計 3-3）。</summary>
        public const float FirstPulseAmplitude = 0.50f;

        /// <summary>1 段目の両手ハプティクス秒数。</summary>
        public const float FirstPulseDuration = 0.06f;

        /// <summary>2 段目の両手ハプティクス振幅（設計 3-3）。</summary>
        public const float SecondPulseAmplitude = 0.85f;

        /// <summary>2 段目の両手ハプティクス秒数。</summary>
        public const float SecondPulseDuration = 0.14f;

        /// <summary>2 段パルスの休止（設計 3-3）。</summary>
        public const float PulsePause = 0.08f;

        /// <summary>ラベルポップアップの倍率（設計 3-3 の 1.20s）。</summary>
        public const float LabelOvershootScale = 1.05f;

        /// <summary>ホログラムラベルの既定文言。</summary>
        public const string DefaultLabelText = "純水完成！ 濁度 0%";

        [Header("トリガ参照")]
        [SerializeField] DistillationUnit distillationUnit = null;
        [SerializeField] MissionVfxBridge vfxBridge = null;

        [Header("演出対象")]
        [SerializeField] Transform beakerTarget = null;
        [SerializeField] Renderer liquidRenderer = null;
        [SerializeField] Light celebrationLight = null;
        [SerializeField] SplashEffect finalDropSplash = null;
        [SerializeField] SuccessSparkleEffect sparkle = null;
        [SerializeField] Transform hologramLabelRoot = null;
        [SerializeField] TMP_Text hologramLabelText = null;

        [Header("停止する加熱系 VFX（設計 3-3 の 0.00s）")]
        [SerializeField] VfxEffectBase heaterGlowEffect = null;
        [SerializeField] VfxEffectBase bubbleEffect = null;
        [SerializeField] VfxEffectBase steamEffect = null;

        static readonly int k_BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int k_EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly Color k_PureWaterGlow = new Color(0.35f, 0.88f, 1.00f, 1.00f);

        MaterialPropertyBlock m_LiquidBlock;
        Vector3 m_BaseScale = Vector3.one;
        bool m_BaseScaleCaptured;
        Coroutine m_Routine;

        void OnEnable()
        {
            if (distillationUnit != null) distillationUnit.OnDistillationCompleted += HandleDistillationCompleted;
        }

        void OnDisable()
        {
            if (distillationUnit != null) distillationUnit.OnDistillationCompleted -= HandleDistillationCompleted;
            ResetSequence();
        }

        /// <summary>
        /// 純水完成演出を再生する（<see cref="DistillationUnit.OnDistillationCompleted"/> から呼ばれる）。
        /// </summary>
        public void Run()
        {
            if (!isActiveAndEnabled) return;
            if (m_Routine != null) StopCoroutine(m_Routine);

            CaptureBaseScale();
            m_Routine = StartCoroutine(RunSequence());
        }

        /// <summary>
        /// 演出を中断し、スケール・発光・ラベル・ライトを初期状態へ戻す（ミッションリセット用）。
        /// </summary>
        public void ResetSequence()
        {
            if (m_Routine != null)
            {
                StopCoroutine(m_Routine);
                m_Routine = null;
            }

            if (beakerTarget != null && m_BaseScaleCaptured) beakerTarget.localScale = m_BaseScale;
            if (celebrationLight != null) celebrationLight.enabled = false;

            if (hologramLabelRoot != null && m_BaseScaleCaptured) hologramLabelRoot.localScale = Vector3.zero;

            if (liquidRenderer != null && m_LiquidBlock != null)
            {
                m_LiquidBlock.SetColor(k_EmissionColorId, Color.black);
                liquidRenderer.SetPropertyBlock(m_LiquidBlock);
            }
        }

        void HandleDistillationCompleted()
        {
            if (distillationUnit == null) return;

            // 設計 3-3 の前提条件（濁度 0.05 以下かつ規定量）は既存メソッドで判定する。
            if (!distillationUnit.IsDistillateSafeForDrinking()) return;

            Run();
        }

        void CaptureBaseScale()
        {
            if (beakerTarget != null && !m_BaseScaleCaptured)
            {
                m_BaseScale = beakerTarget.localScale;
                m_BaseScaleCaptured = true;
            }
        }

        IEnumerator RunSequence()
        {
            // ---- 0.00s: 最後の 1 滴 + 加熱系 VFX の停止 ----
            if (finalDropSplash != null)
            {
                finalDropSplash.SetIntensity(FinalDropSplashIntensity);
                finalDropSplash.Play();
            }

            var audio = AudioPlaybackService.Instance;
            if (audio != null)
            {
                Vector3 position = beakerTarget != null ? beakerTarget.position : transform.position;
                audio.PlayOneShot(audio.Splash, position, 1f, 0.7f);
            }

            if (heaterGlowEffect != null) heaterGlowEffect.Stop();
            if (bubbleEffect != null) bubbleEffect.Stop();
            if (steamEffect != null) steamEffect.Stop();

            yield return new WaitForSeconds(0.20f);

            // ---- 0.20s: 溜め（0.12s で 1.0 → 0.92）----
            if (beakerTarget != null)
            {
                float elapsed = 0f;
                while (elapsed < SqueezeSeconds)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / SqueezeSeconds);
                    beakerTarget.localScale = m_BaseScale * Mathf.Lerp(1f, SqueezeScale, EaseOutQuad(t));
                    yield return null;
                }
            }
            else
            {
                yield return new WaitForSeconds(SqueezeSeconds);
            }

            // ---- 0.32s: 解放（バウンス + 発光 + ファンファーレ + 両手ハプティクス）----
            ApplyPureWaterGlow();

            if (celebrationLight != null)
            {
                celebrationLight.color = k_PureWaterGlow;
                celebrationLight.enabled = true;
            }

            if (vfxBridge != null) vfxBridge.PlayPureWaterSparkle();
            else if (sparkle != null)
            {
                sparkle.SetIntensity(1f);
                sparkle.Play();
            }

            var feedback = HapticAudioFeedbackService.Instance;
            Vector3 sparklePosition = beakerTarget != null ? beakerTarget.position : transform.position;
            if (feedback != null)
            {
                feedback.PlayFanfare(sparklePosition);
                PlayTwoStagePulse(feedback);
            }

            if (beakerTarget != null && isActiveAndEnabled)
            {
                float elapsed = 0f;
                float upTime = ReleaseSeconds * 0.5f;
                float downTime = ReleaseSeconds - upTime;

                while (elapsed < upTime)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / upTime);
                    beakerTarget.localScale = m_BaseScale * Mathf.Lerp(SqueezeScale, ReleaseOvershootScale, EaseOutQuad(t));
                    yield return null;
                }

                elapsed = 0f;
                while (elapsed < downTime)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / downTime);
                    beakerTarget.localScale = m_BaseScale * Mathf.Lerp(ReleaseOvershootScale, 1f, EaseInOutQuad(t));
                    yield return null;
                }

                beakerTarget.localScale = m_BaseScale;
            }

            // ---- 1.20s: ホログラムラベルのポップアップ ----
            float remain = 1.20f - 0.32f - ReleaseSeconds;
            if (remain > 0f) yield return new WaitForSeconds(remain);

            if (hologramLabelRoot != null)
            {
                if (hologramLabelText != null) hologramLabelText.text = DefaultLabelText;

                float elapsed = 0f;
                const float k_PopInSeconds = 0.12f;
                while (elapsed < k_PopInSeconds)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / k_PopInSeconds);
                    hologramLabelRoot.localScale =
                        Vector3.one * Mathf.Lerp(0f, LabelOvershootScale, EaseOutQuad(t));
                    yield return null;
                }

                elapsed = 0f;
                const float k_SettleSeconds = 0.10f;
                while (elapsed < k_SettleSeconds)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / k_SettleSeconds);
                    hologramLabelRoot.localScale =
                        Vector3.one * Mathf.Lerp(LabelOvershootScale, 1f, EaseInOutQuad(t));
                    yield return null;
                }

                hologramLabelRoot.localScale = Vector3.one;
            }

            m_Routine = null;
        }

        void PlayTwoStagePulse(HapticAudioFeedbackService feedback)
        {
            // 設計 3-3: 0.50 / 0.06s → (0.08s 休止) → 0.85 / 0.14s
            feedback.PlayBothHandsPulse(FirstPulseAmplitude, FirstPulseDuration, 1, 0f);

            if (isActiveAndEnabled) StartCoroutine(SecondPulseDelayed(feedback));
        }

        IEnumerator SecondPulseDelayed(HapticAudioFeedbackService feedback)
        {
            yield return new WaitForSeconds(FirstPulseDuration + PulsePause);
            feedback.PlayBothHandsPulse(SecondPulseAmplitude, SecondPulseDuration, 1, 0f);
        }

        void ApplyPureWaterGlow()
        {
            if (liquidRenderer == null) return;

            if (m_LiquidBlock == null) m_LiquidBlock = new MaterialPropertyBlock();
            liquidRenderer.GetPropertyBlock(m_LiquidBlock);
            m_LiquidBlock.SetColor(k_BaseColorId, new Color(k_PureWaterGlow.r, k_PureWaterGlow.g, k_PureWaterGlow.b, 0.55f));
            m_LiquidBlock.SetColor(k_EmissionColorId, k_PureWaterGlow * 1.2f);
            liquidRenderer.SetPropertyBlock(m_LiquidBlock);
        }

        static float EaseOutQuad(float t)
        {
            return 1f - (1f - t) * (1f - t);
        }

        static float EaseInOutQuad(float t)
        {
            return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) / 2f;
        }
    }
}
