using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// 誘導対象の種別（設計書 §5-2）。ハイライトの色と出し分けに使う。
    /// </summary>
    public enum TargetCategory
    {
        /// <summary>大型の固定ステーション（コンソール・蒸留装置・作業台など）。ハイライトはシアン。</summary>
        LargeStation = 0,

        /// <summary>地面の小物・掴めるオブジェクト（布・砂・小石・泥水ボトル）。ハイライトはイエロー。</summary>
        SmallItem = 1,

        /// <summary>範囲・エリア（資材エリアなど）。マーカーのみでハイライトは行わない。</summary>
        Area = 2
    }

    /// <summary>
    /// シーン内の誘導対象にアタッチする目印。targetId で
    /// <see cref="GuideStepData.markerTargetId"/> / highlightTargetIds から解決される（設計書 §6-2）。
    /// </summary>
    /// <remarks>
    /// 登録は OnEnable、解除は OnDisable で行う。重複した targetId は「先勝ち＋警告」とし、
    /// 後から来たアンカーは無視する（順序によって対象が入れ替わると実機で追跡できなくなるため）。
    /// </remarks>
    [DisallowMultipleComponent]
    public class GuideTargetAnchor : MonoBehaviour
    {
        [Header("識別")]
        [Tooltip("データ側（GuideStepData）から参照する ID。例: Console / Item_Cloth")]
        [SerializeField] string targetId = string.Empty;

        [Tooltip("対象種別。ハイライト色の出し分けに使う。")]
        [SerializeField] TargetCategory category = TargetCategory.LargeStation;

        [Header("マーカー")]
        [Tooltip("光の柱・浮動矢印・視野外矢印の基準点。未設定なら自身の Transform を使う。")]
        [SerializeField] Transform markerPoint;

        [Header("ハイライト")]
        [Tooltip("発光させる Renderer。空でもマーカーは表示される。")]
        [SerializeField] Renderer[] highlightRenderers = new Renderer[0];

        /// <summary>データ側から参照する ID。</summary>
        public string TargetId => targetId;

        /// <summary>対象種別。</summary>
        public TargetCategory Category => category;

        /// <summary>マーカーの基準点（未設定時は自身の Transform）。</summary>
        public Transform MarkerPoint => markerPoint != null ? markerPoint : transform;

        /// <summary>ハイライト対象の Renderer（null を除いた有効分のみ）。</summary>
        public Renderer[] HighlightRenderers => highlightRenderers;

        /// <summary>マーカー基準点のワールド位置。</summary>
        public Vector3 MarkerPosition => MarkerPoint.position;

        void OnEnable()
        {
            GuideTargetRegistry.Register(this);
        }

        void OnDisable()
        {
            GuideTargetRegistry.Unregister(this);
        }

        /// <summary>
        /// ハイライト対象の Renderer を設定する（Editor スクリプトの配線用）。
        /// </summary>
        /// <param name="renderers">ハイライト対象。</param>
        public void SetHighlightRenderers(Renderer[] renderers)
        {
            highlightRenderers = renderers ?? new Renderer[0];
        }

        /// <summary>
        /// 対象種別を設定する（Editor スクリプトの配線用）。
        /// </summary>
        /// <param name="targetCategory">対象種別。</param>
        public void SetCategory(TargetCategory targetCategory)
        {
            category = targetCategory;
        }
    }
}
