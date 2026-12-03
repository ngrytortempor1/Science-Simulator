using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// PC デスクトップ確認版の字幕ビュー。画面下部中央に Screen Space Overlay で
    /// 話者名・背景帯・本文・補助表示（残数）を描画し、フェードイン／アウトを行う。
    /// </summary>
    /// <remarks>
    /// Canvas と各要素は実行時に自分で生成するため、シーン側はこのコンポーネントを置くだけでよい
    /// （.unity / .prefab の YAML を直接編集しない規約に合わせるため）。
    /// </remarks>
    public class DesktopSubtitleView : MonoBehaviour, ISubtitleView
    {
        [Header("レイアウト")]
        [Tooltip("画面下端からのオフセット（px）。設計書 3-2 の 60px。")]
        [SerializeField] float bottomOffset = 60f;

        [SerializeField] float panelWidth = 1100f;
        [SerializeField] float panelHeight = 150f;
        [SerializeField] float fontSize = 27f;
        [SerializeField] float speakerFontSize = 20f;

        [Header("配色")]
        [SerializeField] Color backgroundColor = new Color(0.043f, 0.086f, 0.133f, 0.80f);
        [SerializeField] Color speakerColor = new Color(0.302f, 0.816f, 0.882f, 1f);
        [SerializeField] Color textColor = Color.white;
        [SerializeField] Color accentColor = new Color(0.302f, 0.816f, 0.882f, 1f);

        [Header("フェード")]
        [SerializeField] float fadeInSeconds = 0.15f;
        [SerializeField] float fadeOutSeconds = 0.25f;

        const int k_SortingOrder = 900;

        CanvasGroup m_Group;
        TMP_Text m_SpeakerText;
        TMP_Text m_BodyText;
        TMP_Text m_ProgressText;
        Canvas m_Canvas;
        Coroutine m_Fade;
        bool m_Built;

        /// <summary>View が構築済みか。</summary>
        public bool IsAvailable => isActiveAndEnabled;

        void Awake()
        {
            EnsureBuilt();
            ApplyImmediate(0f);
        }

        void OnValidate()
        {
            if (m_Built && m_Canvas != null)
            {
                m_Canvas.sortingOrder = k_SortingOrder;
            }
        }

        /// <summary>字幕文言を設定する。</summary>
        /// <param name="speaker">話者名（左上にシアンで表示）。</param>
        /// <param name="text">本文。</param>
        /// <param name="progress">残数などの補助表示（null 可）。</param>
        public void SetText(string speaker, string text, string progress)
        {
            EnsureBuilt();
            if (!m_Built) return;

            if (m_SpeakerText != null) m_SpeakerText.text = string.IsNullOrEmpty(speaker) ? string.Empty : speaker;
            if (m_BodyText != null) m_BodyText.text = text ?? string.Empty;

            if (m_ProgressText != null)
            {
                bool hasProgress = !string.IsNullOrEmpty(progress);
                m_ProgressText.text = hasProgress ? progress : string.Empty;
                m_ProgressText.gameObject.SetActive(hasProgress);
            }
        }

        /// <summary>表示／非表示をフェード付きで切り替える。</summary>
        /// <param name="visible">true で表示。</param>
        public void SetVisible(bool visible)
        {
            EnsureBuilt();
            if (!m_Built) return;

            if (m_Fade != null)
            {
                StopCoroutine(m_Fade);
                m_Fade = null;
            }

            if (!isActiveAndEnabled)
            {
                ApplyImmediate(visible ? 1f : 0f);
                return;
            }

            m_Fade = StartCoroutine(FadeTo(visible ? 1f : 0f, visible ? fadeInSeconds : fadeOutSeconds));
        }

        void EnsureBuilt()
        {
            if (m_Built) return;

            var rootObject = new GameObject("GuideSubtitleCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            rootObject.transform.SetParent(transform, false);
            rootObject.layer = gameObject.layer;

            m_Canvas = rootObject.GetComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            m_Canvas.sortingOrder = k_SortingOrder;

            var scaler = rootObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            m_Group = rootObject.AddComponent<CanvasGroup>();
            m_Group.alpha = 0f;
            m_Group.interactable = false;
            m_Group.blocksRaycasts = false;

            // 背景帯（下端中央）
            var panelObject = new GameObject("SubtitlePanel", typeof(RectTransform), typeof(Image));
            panelObject.transform.SetParent(rootObject.transform, false);
            var panelRect = panelObject.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0f);
            panelRect.anchorMax = new Vector2(0.5f, 0f);
            panelRect.pivot = new Vector2(0.5f, 0f);
            panelRect.anchoredPosition = new Vector2(0f, bottomOffset);
            panelRect.sizeDelta = new Vector2(panelWidth, panelHeight);
            var panelImage = panelObject.GetComponent<Image>();
            panelImage.color = backgroundColor;
            panelImage.raycastTarget = false;

            // アクセントライン（背景帯の下辺）
            var accentObject = new GameObject("AccentLine", typeof(RectTransform), typeof(Image));
            accentObject.transform.SetParent(panelObject.transform, false);
            var accentRect = accentObject.GetComponent<RectTransform>();
            accentRect.anchorMin = new Vector2(0f, 0f);
            accentRect.anchorMax = new Vector2(1f, 0f);
            accentRect.pivot = new Vector2(0.5f, 0f);
            accentRect.anchoredPosition = Vector2.zero;
            accentRect.sizeDelta = new Vector2(0f, 4f);
            var accentImage = accentObject.GetComponent<Image>();
            accentImage.color = accentColor;
            accentImage.raycastTarget = false;

            m_SpeakerText = CreateText(panelObject.transform, "Speaker", speakerFontSize, speakerColor,
                TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -14f), new Vector2(300f, 28f));
            m_SpeakerText.fontStyle = FontStyles.Bold;

            m_BodyText = CreateText(panelObject.transform, "Body", fontSize, textColor,
                TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -46f), new Vector2(panelWidth - 200f, 80f));

            m_ProgressText = CreateText(panelObject.transform, "Progress", speakerFontSize, speakerColor,
                TextAlignmentOptions.BottomRight, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 18f), new Vector2(240f, 32f));
            m_ProgressText.gameObject.SetActive(false);

            m_Built = true;
        }

        static TMP_Text CreateText(Transform parent, string name, float size, Color color,
            TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 sizeDelta)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(parent, false);

            var rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = anchorMax;
            rect.anchoredPosition = position;
            rect.sizeDelta = sizeDelta;

            var text = textObject.GetComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null) text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.text = string.Empty;
            return text;
        }

        IEnumerator FadeTo(float target, float duration)
        {
            float start = m_Group != null ? m_Group.alpha : 0f;
            if (duration <= 0f)
            {
                ApplyImmediate(target);
                m_Fade = null;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (m_Group != null) m_Group.alpha = Mathf.Lerp(start, target, t);
                yield return null;
            }

            ApplyImmediate(target);
            m_Fade = null;
        }

        void ApplyImmediate(float alpha)
        {
            if (m_Group == null) return;

            m_Group.alpha = alpha;
        }
    }
}
