using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// 字幕のライフサイクル（表示時間・フェード・進捗行）だけを担う Presenter。
    /// 実体描画は <see cref="ISubtitleView"/> 経由で、VR View 未実装の現状は
    /// <see cref="DesktopSubtitleView"/> を常に使用する。
    /// </summary>
    public class SubtitlePresenter : MonoBehaviour
    {
        [Header("表示先")]
        [SerializeField] DesktopSubtitleView desktopView;

        [Tooltip("Editor / PC で Desktop View を強制表示する（レビュー A-5 のデバッグ用）。VR View は Phase 3。")]
        [SerializeField] bool forceDesktopView = true;

        [Header("フェード")]
        [SerializeField] float fadeInSeconds = 0.15f;
        [SerializeField] float fadeOutSeconds = 0.25f;

        ISubtitleView m_View;
        float m_Remaining;
        bool m_HasLine;

        /// <summary>字幕が表示中（フェードアウト待ちを含まない）か。</summary>
        public bool IsShowing { get; private set; }

        /// <summary>現在の表示先 View。</summary>
        public ISubtitleView View => m_View;

        /// <summary>フェードイン秒数。</summary>
        public float FadeInSeconds => fadeInSeconds;

        /// <summary>フェードアウト秒数。</summary>
        public float FadeOutSeconds => fadeOutSeconds;

        void Awake()
        {
            ResolveView();
        }

        /// <summary>
        /// 台詞 1 件を表示し、表示時間が過ぎると自動で消す。
        /// </summary>
        /// <param name="speaker">話者名。</param>
        /// <param name="line">表示する台詞。</param>
        /// <param name="progress">補助表示（残数など。null 可）。</param>
        public void ShowLine(string speaker, GuideLine line, string progress = null)
        {
            ResolveView();

            m_Remaining = line.ResolveDisplaySeconds();
            m_HasLine = true;
            IsShowing = true;

            if (m_View == null) return;
            m_View.SetText(speaker, line.text, progress);
            m_View.SetVisible(true);
        }

        /// <summary>
        /// 既に表示中の字幕へ文言だけ差し替える（進捗更新の「あと◯つ」用）。
        /// </summary>
        /// <param name="speaker">話者名。</param>
        /// <param name="text">差し替える本文。</param>
        /// <param name="progress">補助表示（null 可）。</param>
        public void UpdateText(string speaker, string text, string progress = null)
        {
            ResolveView();
            if (m_View == null) return;

            m_View.SetText(speaker, text, progress);
        }

        /// <summary>字幕を即座に隠す（割り込み時）。</summary>
        public void Hide()
        {
            m_Remaining = 0f;
            m_HasLine = false;
            IsShowing = false;

            if (m_View != null) m_View.SetVisible(false);
        }

        void Update()
        {
            if (!m_HasLine) return;

            m_Remaining -= Time.deltaTime;
            if (m_Remaining > 0f) return;

            m_HasLine = false;
            IsShowing = false;
            if (m_View != null) m_View.SetVisible(false);
        }

        void ResolveView()
        {
            if (m_View != null && m_View.IsAvailable) return;

            // VR View（ISubtitleView 実装）は Phase 3 で追加される。それまでは Desktop View のみ。
            DesktopSubtitleView view = desktopView;
            if (view == null) view = GetComponentInChildren<DesktopSubtitleView>(true);
            if (view == null) view = FindFirstObjectByType<DesktopSubtitleView>();

            if (view == null)
            {
                Debug.LogWarning("[SubtitlePresenter] ISubtitleView が見つかりません。字幕は表示されません。", this);
                m_View = null;
                return;
            }

            if (!forceDesktopView)
            {
                Debug.Log("[SubtitlePresenter] forceDesktopView が false ですが、VR View は未実装のため Desktop View を使用します。", this);
            }

            m_View = view;
        }
    }
}
