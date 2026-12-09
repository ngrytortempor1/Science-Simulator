using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// 設計 3-2 の「溜め／バウンス」演出をコルーチンで実装する静的ユーティリティ（DOTween 不使用）。
    /// Grab の圧縮バウンス、Snap の溜め→オーバーシュート、失敗時の UI シェイクを提供する。
    /// カメラ（XR Origin）は絶対に動かさない。
    /// </summary>
    public static class ObjectJuiceUtility
    {
        /// <summary>Snap の「溜め」に使う固定秒数（設計 3-2: 0.04s）。</summary>
        public const float SqueezeSeconds = 0.04f;

        /// <summary>Snap の「弾み」に使う固定秒数（設計 3-2: 0.08s）。</summary>
        public const float OvershootSeconds = 0.08f;

        static readonly Dictionary<Transform, Coroutine> s_Running = new Dictionary<Transform, Coroutine>();
        static readonly Dictionary<Transform, Vector3> s_BaseScales = new Dictionary<Transform, Vector3>();
        static JuiceRunner s_Runner;

        /// <summary>
        /// 掴み瞬間の微小圧縮バウンス（設計 3-2: 1.0 → 0.94 → 1.0 / 0.10s）。
        /// </summary>
        /// <param name="target">演出対象。</param>
        /// <param name="squash">圧縮倍率（例 0.94）。0 以下なら 0.94。</param>
        /// <param name="overshoot">戻り際の弾み倍率（例 1.04）。0 以下なら 1.0（弾ませない）。</param>
        /// <param name="duration">総時間（秒）。</param>
        public static void PlayBounce(Transform target, float squash, float overshoot, float duration)
        {
            if (target == null) return;

            float squashScale = squash > 0f ? squash : 0.94f;
            float overshootScale = overshoot > 0f ? overshoot : 1f;
            float total = duration > 0f ? duration : 0.10f;

            Run(target, BounceRoutine(target, CaptureBase(target), squashScale, overshootScale, total));
        }

        /// <summary>
        /// 吸着時の「溜め → 弾み → 収束」補間（設計 3-2: 0.90 / 0.04s → 1.12 / 0.08s → 1.0 / settleTime）。
        /// </summary>
        /// <param name="target">演出対象。</param>
        /// <param name="from">溜めの倍率（例 0.90）。</param>
        /// <param name="overshoot">弾みの倍率（例 1.12）。</param>
        /// <param name="settleTime">1.0 へ戻るまでの秒数（例 0.08）。</param>
        public static void PlayOvershoot(Transform target, float from, float overshoot, float settleTime)
        {
            if (target == null) return;

            float squeeze = from > 0f ? from : 0.90f;
            float peak = overshoot > 0f ? overshoot : 1.12f;
            float settle = settleTime > 0f ? settleTime : OvershootSeconds;

            Run(target, OvershootRoutine(target, CaptureBase(target), squeeze, peak, settle));
        }

        /// <summary>
        /// 失敗・無効操作時の左右シェイク（設計 3-2: 0.02m を 2 往復）。
        /// </summary>
        /// <param name="uiTarget">対象 UI（World Space Canvas 配下の RectTransform）。</param>
        /// <param name="distanceMeters">片側の振れ幅（メートル）。</param>
        /// <param name="roundTripCount">往復回数。</param>
        public static void PlayShakeX(RectTransform uiTarget, float distanceMeters, int roundTripCount)
        {
            if (uiTarget == null || roundTripCount <= 0) return;

            float worldScale = uiTarget.lossyScale.x;
            float units = worldScale > 0.000001f ? Mathf.Abs(distanceMeters) / worldScale : Mathf.Abs(distanceMeters);

            Run(uiTarget, ShakeRoutine(uiTarget, uiTarget.anchoredPosition, units, roundTripCount));
        }

        /// <summary>
        /// 進行中の演出を中断し、スケールを元へ戻す。
        /// </summary>
        /// <param name="target">対象。</param>
        public static void Stop(Transform target)
        {
            if (target == null) return;

            Coroutine running;
            if (s_Running.TryGetValue(target, out running))
            {
                if (running != null && s_Runner != null) s_Runner.StopCoroutine(running);
                s_Running.Remove(target);
            }

            Vector3 baseScale;
            if (s_BaseScales.TryGetValue(target, out baseScale))
            {
                target.localScale = baseScale;
                s_BaseScales.Remove(target);
            }
        }

        // =====================================================================
        // 内部
        // =====================================================================

        static Vector3 CaptureBase(Transform target)
        {
            if (!s_BaseScales.ContainsKey(target)) s_BaseScales[target] = target.localScale;
            return s_BaseScales[target];
        }

        static void Run(Transform key, IEnumerator routine)
        {
            Coroutine running;
            if (s_Running.TryGetValue(key, out running) && running != null && s_Runner != null)
            {
                s_Runner.StopCoroutine(running);
            }

            s_Running[key] = GetRunner().StartCoroutine(routine);
        }

        static JuiceRunner GetRunner()
        {
            if (s_Runner != null) return s_Runner;

            var runnerObject = new GameObject("ObjectJuiceRunner");
            runnerObject.hideFlags = HideFlags.HideAndDontSave;
            if (Application.isPlaying) Object.DontDestroyOnLoad(runnerObject);

            s_Runner = runnerObject.AddComponent<JuiceRunner>();
            return s_Runner;
        }

        static IEnumerator BounceRoutine(Transform target, Vector3 baseScale, float squash, float overshoot,
            float total)
        {
            float squeezeTime = total * 0.40f;
            float reboundTime = total * 0.35f;
            float settleTime = Mathf.Max(0f, total - squeezeTime - reboundTime);

            float elapsed = 0f;
            while (elapsed < squeezeTime)
            {
                if (target == null)
                {
                    s_Running.Remove(target);
                    s_BaseScales.Remove(target);
                    yield break;
                }
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / squeezeTime);
                target.localScale = Vector3.Lerp(baseScale, baseScale * squash, EaseOutQuad(t));
                yield return null;
            }

            elapsed = 0f;
            while (elapsed < reboundTime)
            {
                if (target == null)
                {
                    s_Running.Remove(target);
                    s_BaseScales.Remove(target);
                    yield break;
                }
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / reboundTime);
                target.localScale = Vector3.Lerp(baseScale * squash, baseScale * overshoot, EaseOutQuad(t));
                yield return null;
            }

            elapsed = 0f;
            while (elapsed < settleTime)
            {
                if (target == null)
                {
                    s_Running.Remove(target);
                    s_BaseScales.Remove(target);
                    yield break;
                }
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(settleTime > 0f ? elapsed / settleTime : 1f);
                target.localScale = Vector3.Lerp(baseScale * overshoot, baseScale, EaseInOutQuad(t));
                yield return null;
            }

            if (target != null) target.localScale = baseScale;
            s_Running.Remove(target);
            s_BaseScales.Remove(target);
        }

        static IEnumerator OvershootRoutine(Transform target, Vector3 baseScale, float squeeze, float peak,
            float settleTime)
        {
            float elapsed = 0f;
            while (elapsed < SqueezeSeconds)
            {
                if (target == null)
                {
                    s_Running.Remove(target);
                    s_BaseScales.Remove(target);
                    yield break;
                }
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / SqueezeSeconds);
                target.localScale = Vector3.Lerp(baseScale, baseScale * squeeze, EaseOutQuad(t));
                yield return null;
            }

            elapsed = 0f;
            while (elapsed < OvershootSeconds)
            {
                if (target == null)
                {
                    s_Running.Remove(target);
                    s_BaseScales.Remove(target);
                    yield break;
                }
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / OvershootSeconds);
                target.localScale = Vector3.Lerp(baseScale * squeeze, baseScale * peak, EaseOutQuad(t));
                yield return null;
            }

            elapsed = 0f;
            while (elapsed < settleTime)
            {
                if (target == null)
                {
                    s_Running.Remove(target);
                    s_BaseScales.Remove(target);
                    yield break;
                }
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(settleTime > 0f ? elapsed / settleTime : 1f);
                target.localScale = Vector3.Lerp(baseScale * peak, baseScale, EaseInOutQuad(t));
                yield return null;
            }

            if (target != null) target.localScale = baseScale;
            s_Running.Remove(target);
            s_BaseScales.Remove(target);
        }

        static IEnumerator ShakeRoutine(RectTransform uiTarget, Vector2 basePosition, float units, int roundTrips)
        {
            const float k_HalfCycleSeconds = 0.05f;
            int steps = roundTrips * 2;

            for (int i = 0; i < steps; i++)
            {
                float direction = (i % 2 == 0) ? 1f : -1f;
                float elapsed = 0f;
                Vector2 from = uiTarget.anchoredPosition;
                Vector2 to = basePosition + new Vector2(units * direction, 0f);

                while (elapsed < k_HalfCycleSeconds)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / k_HalfCycleSeconds);
                    if (uiTarget == null) yield break;
                    uiTarget.anchoredPosition = Vector2.Lerp(from, to, EaseOutQuad(t));
                    yield return null;
                }
            }

            if (uiTarget != null) uiTarget.anchoredPosition = basePosition;
            s_Running.Remove(uiTarget);
        }

        static float EaseOutQuad(float t)
        {
            return 1f - (1f - t) * (1f - t);
        }

        static float EaseInOutQuad(float t)
        {
            return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) / 2f;
        }

        /// <summary>コルーチン実行用の隠しホスト。</summary>
        sealed class JuiceRunner : MonoBehaviour
        {
        }
    }
}
