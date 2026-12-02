using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PlanetSurvival.Core.UI
{
    /// <summary>
    /// カメラ距離でフェードする World Space 短文ガイド UI。Y 軸優先ビルボードで顔を向く。
    /// </summary>
    public class ProximityPromptUI : MonoBehaviour
    {
        /// <summary>MissionStepData.targetObjectId と照合する対象 ID。</summary>
        public string targetObjectId;

        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Canvas canvas;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text bodyText;
        [SerializeField] private Image highlightFrame;
        [SerializeField] private Camera targetCamera;

        [SerializeField] private Color accentColor = new Color(0.15f, 0.72f, 0.95f);
        [SerializeField] private Color bodyColor = Color.white;
        [SerializeField] private Color titleIdleColor = new Color(0.82f, 0.88f, 0.94f, 1f);

        [SerializeField] private float showDistance = 2.8f;
        [SerializeField] private float hideDistance = 3.5f;
        [SerializeField] private float minDistance = 0.45f;
        [SerializeField] private float fadeDuration = 0.25f;
        [SerializeField] private float minDistanceScale = 0.7f;
        [SerializeField] private float billboardVerticalDamping = 0.25f;

        private string promptTitle = string.Empty;
        private string promptBody = string.Empty;
        private Vector3 initialScale = Vector3.one;
        private float currentAlpha;
        private float hintTimer;
        private bool wantVisible;
        private bool isHighlighted;
        private bool highlightApplied;
        private bool forcedHidden;
        private bool referencesResolved;

        private void Awake()
        {
            ResolveReferences();
            initialScale = transform.localScale;
            currentAlpha = 0f;
            ApplyAlpha(currentAlpha);
        }

        private void Update()
        {
            ResolveReferences();

            var cameraTransform = ResolveCameraTransform();
            float distance = cameraTransform != null
                ? Vector3.Distance(cameraTransform.position, transform.position)
                : float.MaxValue;

            UpdateVisibility(distance);
            UpdateBillboard(cameraTransform);
            UpdateDistanceScale(distance);
            UpdateHintTimer();
            UpdateHighlightVisual();
        }

        /// <summary>
        /// ガイドの見出しと本文を差し替える。
        /// </summary>
        /// <param name="title">見出し（全角 12 文字以内推奨）。</param>
        /// <param name="body">本文（全角 24 文字 × 2 行以内推奨）。</param>
        public void SetPrompt(string title, string body)
        {
            promptTitle = title;
            promptBody = body;

            if (hintTimer > 0f) return;
            ApplyText(promptTitle, promptBody);
        }

        /// <summary>
        /// 現在の目標オブジェクトとして枠線と見出し色を強調する。
        /// </summary>
        /// <param name="isCurrentTarget">true で強調表示。</param>
        public void SetHighlight(bool isCurrentTarget)
        {
            isHighlighted = isCurrentTarget;
            UpdateHighlightVisual();
        }

        /// <summary>
        /// ミッション非対象時や完了時に強制非表示にする。
        /// </summary>
        /// <param name="hidden">true で強制非表示。</param>
        public void SetForcedHidden(bool hidden)
        {
            forcedHidden = hidden;
        }

        /// <summary>
        /// 一定時間だけ差し替えヒントを表示する（順序間違いの警告など）。
        /// </summary>
        /// <param name="title">ヒント見出し。</param>
        /// <param name="body">ヒント本文。</param>
        /// <param name="durationSeconds">表示秒数（例: 2.5 秒）。</param>
        public void ShowTemporaryHint(string title, string body, float durationSeconds)
        {
            ApplyText(title, body);

            if (durationSeconds <= 0f)
            {
                hintTimer = 0f;
                ApplyText(promptTitle, promptBody);
                return;
            }

            hintTimer = durationSeconds;
            wantVisible = true;
        }

        private void UpdateVisibility(float distance)
        {
            if (distance <= showDistance) wantVisible = true;
            else if (distance >= hideDistance) wantVisible = false;

            float targetAlpha = 1f;
            if (forcedHidden) targetAlpha = 0f;
            else if (hintTimer > 0f) targetAlpha = 1f;
            else if (!wantVisible) targetAlpha = 0f;

            float speed = fadeDuration > 0.0001f ? 1f / fadeDuration : 1000f;
            currentAlpha = Mathf.MoveTowards(currentAlpha, targetAlpha, speed * Time.unscaledDeltaTime);
            ApplyAlpha(currentAlpha);
        }

        private void ApplyAlpha(float alpha)
        {
            if (canvasGroup == null) return;

            canvasGroup.alpha = alpha;
            if (canvas != null) canvas.enabled = alpha > 0.01f;
        }

        private void UpdateBillboard(Transform cameraTransform)
        {
            if (cameraTransform == null) return;

            Vector3 direction = cameraTransform.position - transform.position;
            direction.y *= Mathf.Clamp01(billboardVerticalDamping);
            if (direction.sqrMagnitude <= 0.0001f) return;

            transform.rotation = Quaternion.LookRotation(-direction, Vector3.up);
        }

        private void UpdateDistanceScale(float distance)
        {
            if (distance >= minDistance)
            {
                if (transform.localScale != initialScale) transform.localScale = initialScale;
                return;
            }

            float ratio = Mathf.Clamp01(distance / Mathf.Max(0.01f, minDistance));
            float scale = Mathf.Lerp(minDistanceScale, 1f, ratio);
            transform.localScale = initialScale * scale;
        }

        private void UpdateHintTimer()
        {
            if (hintTimer <= 0f) return;

            hintTimer -= Time.unscaledDeltaTime;
            if (hintTimer <= 0f)
            {
                hintTimer = 0f;
                ApplyText(promptTitle, promptBody);
            }
        }

        private void UpdateHighlightVisual()
        {
            if (highlightApplied == isHighlighted) return;
            highlightApplied = isHighlighted;

            if (highlightFrame != null) highlightFrame.enabled = isHighlighted;
            if (titleText != null) titleText.color = isHighlighted ? accentColor : titleIdleColor;
        }

        private void ApplyText(string title, string body)
        {
            if (titleText != null) titleText.text = title ?? string.Empty;
            if (bodyText != null) bodyText.text = body ?? string.Empty;
            if (bodyText != null) bodyText.color = bodyColor;
            if (titleText != null) titleText.color = isHighlighted ? accentColor : titleIdleColor;
        }

        private Transform ResolveCameraTransform()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            return targetCamera != null ? targetCamera.transform : null;
        }

        private void ResolveReferences()
        {
            if (referencesResolved) return;
            referencesResolved = true;

            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();

            if (canvas == null) canvas = GetComponent<Canvas>();
            if (canvas == null) canvas = GetComponentInParent<Canvas>();

            if (titleText == null || bodyText == null)
            {
                var texts = GetComponentsInChildren<TMP_Text>(true);
                if (texts.Length > 0)
                {
                    if (titleText == null) titleText = texts[0];
                    if (bodyText == null) bodyText = texts.Length > 1 ? texts[1] : texts[0];
                }
            }
        }
    }
}
