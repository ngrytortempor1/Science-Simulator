using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// 視野外方向インジケータ（設計書 §5-1）。対象が水平 ±40° の視野外にあるとき、
    /// 画面左右端に「◀」「▶」の矢印を点滅表示して振り向く方向を伝える。
    /// </summary>
    /// <remarks>
    /// Phase 2 は独立した Screen Space Overlay Canvas をコード生成する軽量実装とする
    /// （VRSubtitleView と同じ Canvas 系へ載せる本格対応は Phase 3）。
    /// Camera.main / 対象が無い場合は非表示にし、例外を出さない。
    /// </remarks>
    public class OffscreenIndicator : MonoBehaviour
    {
        [Header("判定（設計書 §5-1）")]
        [Tooltip("水平画角のしきい値（度）。これを超えたら視野外とみなす。")]
        [SerializeField] float horizontalHalfAngle = 40f;

        [Tooltip("この距離より近い対象は矢印を出さない（目の前の対象で矢印が出続けるのを防ぐ）。")]
        [SerializeField] float minDistance = 1.5f;

        [Header("表示")]
        [SerializeField] Color indicatorColor = new Color(0.302f, 0.816f, 0.882f, 1f);   // #4DD0E1
        [SerializeField] float fontSize = 42f;

        [Tooltip("画面端からの余白（ピクセル）。")]
        [SerializeField] float edgeMargin = 48f;

        [Tooltip("点滅周期（秒）。")]
        [SerializeField] float blinkPeriod = 1.2f;

        GuideTargetAnchor m_Target;
        TextMeshProUGUI m_ArrowText;
        float m_Phase;
        bool m_Built;

        /// <summary>現在の対象（未設定なら null）。</summary>
        public GuideTargetAnchor Target => m_Target;

        /// <summary>直近フレームで矢印を表示したか（診断用）。</summary>
        public bool IsShowing { get; private set; }

        void Awake()
        {
            EnsureBuilt();
        }

        void Update()
        {
            if (m_Target == null)
            {
                SetVisible(false);
                return;
            }

            Camera camera = Camera.main;
            if (camera == null)
            {
                SetVisible(false);
                return;
            }

            if (!m_Built) EnsureBuilt();
            if (m_ArrowText == null)
            {
                SetVisible(false);
                return;
            }

            Vector3 toTarget = m_Target.MarkerPosition - camera.transform.position;
            toTarget.y = 0f;

            float distance = toTarget.magnitude;
            if (distance < minDistance)
            {
                SetVisible(false);
                return;
            }

            Vector3 forward = camera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                SetVisible(false);
                return;
            }

            float signedAngle = Vector3.SignedAngle(forward.normalized, toTarget.normalized, Vector3.up);
            if (Mathf.Abs(signedAngle) <= horizontalHalfAngle)
            {
                SetVisible(false);
                return;
            }

            m_Phase += Time.deltaTime;

            bool showRight = signedAngle > 0f;
            float alpha = Mathf.Lerp(0.25f, 1f,
                0.5f + 0.5f * Mathf.Sin(m_Phase / Mathf.Max(0.1f, blinkPeriod) * Mathf.PI * 2f));

            m_ArrowText.text = showRight ? "▶" : "◀";
            var color = indicatorColor;
            color.a = alpha;
            m_ArrowText.color = color;

            SetVisible(true);
        }

        // ==================================================================
        // 公開 API
        // ==================================================================

        /// <summary>
        /// 監視対象を設定する。null で非表示。
        /// </summary>
        /// <param name="target">対象アンカー。</param>
        public void SetTarget(GuideTargetAnchor target)
        {
            m_Target = target;
            m_Phase = 0f;
            if (target == null) SetVisible(false);
        }

        /// <summary>
        /// 対象を解除して非表示にする。
        /// </summary>
        public void Clear()
        {
            m_Target = null;
            m_Phase = 0f;
            SetVisible(false);
        }

        void SetVisible(bool visible)
        {
            IsShowing = visible;

            if (m_ArrowText == null) return;
            if (m_ArrowText.gameObject.activeSelf != visible) m_ArrowText.gameObject.SetActive(visible);
        }

        // ==================================================================
        // Canvas のコード生成
        // ==================================================================

        void EnsureBuilt()
        {
            if (m_Built) return;
            m_Built = true;

            var canvasObject = new GameObject("GuideOffscreenIndicatorCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;   // 字幕 Canvas より手前に出す（矢印は端なので干渉しない）

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var textObject = new GameObject("Arrow", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(canvasObject.transform, false);

            var rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(edgeMargin, -40f);
            rect.offsetMax = new Vector2(-edgeMargin, 40f);

            m_ArrowText = textObject.GetComponent<TextMeshProUGUI>();
            m_ArrowText.text = "▶";
            m_ArrowText.fontSize = fontSize;
            m_ArrowText.color = indicatorColor;
            m_ArrowText.alignment = TextAlignmentOptions.Center;
            m_ArrowText.verticalAlignment = VerticalAlignmentOptions.Middle;
            m_ArrowText.raycastTarget = false;

            if (TMP_Settings.defaultFontAsset != null)
            {
                m_ArrowText.font = TMP_Settings.defaultFontAsset;
            }
            else
            {
                Debug.LogWarning("[Guide] TMP の既定フォントが見つからないため、視野外矢印の文字が表示されない可能性があります。");
            }

            m_ArrowText.gameObject.SetActive(false);
        }
    }
}
