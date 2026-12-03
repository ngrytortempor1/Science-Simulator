using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// 誘導対象の発光ハイライト（設計書 §5-2）。
    /// <see cref="MaterialPropertyBlock"/> で <c>_EmissionColor</c> を書き換え、マテリアルインスタンスを
    /// 増やさずに脈動させる（周期 1.2 秒、強調時は 2 倍速）。
    /// </summary>
    /// <remarks>
    /// レビュー C-2：emission 非対応マテリアル（<c>_EmissionColor</c> を持たない）は
    /// マテリアルを壊さないよう対象からスキップし、警告ログを対象ごとに 1 回だけ出す。
    /// <c>Renderer.material</c> は一切使わない（共有マテリアルの破壊を避ける）。
    /// </remarks>
    public class HighlightController : MonoBehaviour
    {
        [Header("点滅")]
        [Tooltip("脈動周期（秒）。設計書 §5-2 の既定 1.2 秒。")]
        [SerializeField] float pulsePeriod = 1.2f;

        [Tooltip("脈動の最小発光強度。")]
        [SerializeField] float minEmission = 0.35f;

        [Tooltip("脈動の最大発光強度。")]
        [SerializeField] float maxEmission = 1.6f;

        [Header("色（設計書 §5-2）")]
        [SerializeField] Color largeStationColor = new Color(0.302f, 0.816f, 0.882f, 1f);   // #4DD0E1
        [SerializeField] Color smallItemColor = new Color(1f, 0.835f, 0.310f, 1f);           // #FFD54F

        [Header("ミニビーコン（小物用）")]
        [Tooltip("細いビーコンの高さ（メートル）。設計書は 0.8m。")]
        [SerializeField] float miniBeaconHeight = 0.8f;

        [Tooltip("細いビーコンの直径（メートル）。")]
        [SerializeField] float miniBeaconDiameter = 0.035f;

        const float k_EmphasisSpeedMultiplier = 2f;

        readonly List<Renderer> m_Targets = new List<Renderer>();
        readonly List<Color> m_BaseEmission = new List<Color>();
        readonly Dictionary<int, GameObject> m_MiniBeacons = new Dictionary<int, GameObject>();
        readonly Dictionary<int, Material> m_MiniMaterials = new Dictionary<int, Material>();

        float m_Phase;
        bool m_Emphasized;

        static readonly int s_EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int s_BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int s_ColorId = Shader.PropertyToID("_Color");

        MaterialPropertyBlock m_Block;
        bool m_LoggedNoEmission;

        /// <summary>現在ハイライトしている Renderer の数（診断用）。</summary>
        public int TargetCount => m_Targets.Count;

        /// <summary>強調（脈動 2 倍速）中か。</summary>
        public bool IsEmphasized => m_Emphasized;

        MaterialPropertyBlock Block
        {
            get
            {
                if (m_Block == null) m_Block = new MaterialPropertyBlock();
                return m_Block;
            }
        }

        void Update()
        {
            if (m_Targets.Count == 0) return;

            float speed = m_Emphasized ? k_EmphasisSpeedMultiplier : 1f;
            m_Phase += Time.deltaTime * speed;

            float t = 0.5f + 0.5f * Mathf.Sin(m_Phase / Mathf.Max(0.05f, pulsePeriod) * Mathf.PI * 2f);
            float intensity = Mathf.Lerp(minEmission, maxEmission, t);

            for (int i = 0; i < m_Targets.Count; i++)
            {
                Renderer renderer = m_Targets[i];
                if (renderer == null || !renderer.enabled) continue;

                Color baseColor = m_BaseEmission[i];
                var emission = new Color(baseColor.r, baseColor.g, baseColor.b) * intensity;

                var block = Block;
                renderer.GetPropertyBlock(block);
                block.SetColor(s_EmissionId, emission);
                renderer.SetPropertyBlock(block);
            }

            UpdateMiniBeaconIntensity(t);
        }

        // ==================================================================
        // 公開 API
        // ==================================================================

        /// <summary>
        /// 指定アンカーの集合をハイライトする（前回の対象は解除してから切り替える）。
        /// </summary>
        /// <param name="targets">ハイライト対象。null / 空なら全解除。</param>
        public void Highlight(GuideTargetAnchor[] targets)
        {
            ClearAll();
            if (targets == null || targets.Length == 0) return;

            // 同じ Renderer を二重に登録しない（_EmissionColor の元色キャッシュを壊さないため）
            var seen = new HashSet<int>();

            for (int i = 0; i < targets.Length; i++)
            {
                GuideTargetAnchor anchor = targets[i];
                if (anchor == null) continue;

                AddAnchor(anchor, seen, i == 0);
            }
        }

        /// <summary>
        /// 単一アンカーをハイライトへ追加する（掴んだ瞬間の切り替え用）。
        /// </summary>
        /// <param name="anchor">追加するアンカー。</param>
        public void Highlight(GuideTargetAnchor anchor)
        {
            if (anchor == null) return;
            AddAnchor(anchor, new HashSet<int>(), false);
        }

        /// <summary>
        /// 対象をハイライトから外す（小物を掴んだ瞬間の消灯用）。
        /// </summary>
        /// <param name="anchor">解除するアンカー。</param>
        public void Unhighlight(GuideTargetAnchor anchor)
        {
            if (anchor == null) return;

            Renderer[] renderers = anchor.HighlightRenderers;
            if (renderers == null) return;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                RemoveRenderer(renderer);
            }

            RemoveMiniBeacon(anchor);
        }

        /// <summary>
        /// 強調の ON/OFF（ヒント再生時は true）。
        /// </summary>
        /// <param name="emphasized">true で脈動 2 倍速。</param>
        public void SetEmphasized(bool emphasized)
        {
            m_Emphasized = emphasized;
        }

        /// <summary>
        /// 全ハイライトを解除し、元の Emission 色とミニビーコンの破棄を行う。
        /// </summary>
        public void ClearAll()
        {
            for (int i = 0; i < m_Targets.Count; i++)
            {
                RestoreBaseEmission(m_Targets[i], i);
            }

            m_Targets.Clear();
            m_BaseEmission.Clear();

            var beaconKeys = new List<int>(m_MiniBeacons.Keys);
            for (int i = 0; i < beaconKeys.Count; i++) DestroyMiniBeacon(beaconKeys[i]);

            m_MiniBeacons.Clear();
            m_MiniMaterials.Clear();
            m_Emphasized = false;
            m_Phase = 0f;
        }

        void OnDestroy()
        {
            ClearAll();
        }

        // ==================================================================
        // 内部処理
        // ==================================================================

        void AddAnchor(GuideTargetAnchor anchor, HashSet<int> seen, bool firstAnchor)
        {
            Renderer[] renderers = anchor.HighlightRenderers;

            if (renderers != null)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer renderer = renderers[i];
                    if (renderer == null) continue;
                    if (!renderer.enabled) continue;
                    if (!seen.Add(renderer.GetInstanceID())) continue;

                    // レビュー C-2：emission 非対応マテリアルは色替えもしない（共有破壊の回避）。
                    Material shared = renderer.sharedMaterial;
                    if (shared == null || !shared.HasProperty(s_EmissionId))
                    {
                        LogNoEmissionOnce(renderer);
                        continue;
                    }

                    // 元の Emission 色をキャッシュ（素材の既定色を尊重する）
                    Color baseEmission = shared.GetColor(s_EmissionId);
                    m_Targets.Add(renderer);
                    m_BaseEmission.Add(ToHighlightColor(anchor.Category, baseEmission));
                }
            }

            if (anchor.Category == TargetCategory.SmallItem) EnsureMiniBeacon(anchor);

            if (firstAnchor && m_Targets.Count > 0)
            {
                float t = 0.5f;
                var block = Block;
                for (int i = 0; i < m_Targets.Count; i++)
                {
                    Color c = m_BaseEmission[i];
                    block.SetColor(s_EmissionId, new Color(c.r, c.g, c.b) *
                                               Mathf.Lerp(minEmission, maxEmission, t));
                    m_Targets[i].SetPropertyBlock(block);
                }
            }
        }

        /// <summary>
        /// 対象種別に応じたハイライト色を決める。元の発光色が既にある場合はその色相を残しつつ、
        /// 黒（未発光）の場合は種別の色をそのまま使う。
        /// </summary>
        Color ToHighlightColor(TargetCategory category, Color original)
        {
            Color tint = category == TargetCategory.SmallItem ? smallItemColor : largeStationColor;

            if (original.maxColorComponent <= 0.001f) return tint;

            // 元から光っている対象は、元色と種別色を半分ずつ混ぜて既存演出を尊重する
            return new Color(
                Mathf.Lerp(original.r, tint.r, 0.5f),
                Mathf.Lerp(original.g, tint.g, 0.5f),
                Mathf.Lerp(original.b, tint.b, 0.5f));
        }

        void RemoveRenderer(Renderer renderer)
        {
            int index = m_Targets.IndexOf(renderer);
            if (index < 0) return;

            RestoreBaseEmission(renderer, index);
            m_Targets.RemoveAt(index);
            m_BaseEmission.RemoveAt(index);
        }

        void RestoreBaseEmission(Renderer renderer, int index)
        {
            if (renderer == null) return;

            Material shared = renderer.sharedMaterial;
            if (shared == null || !shared.HasProperty(s_EmissionId)) return;

            var block = Block;
            renderer.GetPropertyBlock(block);
            block.SetColor(s_EmissionId, shared.GetColor(s_EmissionId));
            renderer.SetPropertyBlock(block);

            if (index >= 0 && index < m_BaseEmission.Count) m_BaseEmission[index] = Color.black;
        }

        void LogNoEmissionOnce(Renderer renderer)
        {
            if (m_LoggedNoEmission) return;
            m_LoggedNoEmission = true;

            Debug.LogWarning("[Guide] emission 非対応マテリアルのためハイライト対象からスキップしました: " +
                             renderer.name + " / マテリアル=" +
                             (renderer.sharedMaterial != null ? renderer.sharedMaterial.name : "(null)") +
                             "（以降の同一警告は抑制します）", renderer);
        }

        // ---- 小物用ミニビーコン（設計書 §5-2 の 0.8m 光線） ----

        void EnsureMiniBeacon(GuideTargetAnchor anchor)
        {
            int key = anchor.GetInstanceID();
            if (m_MiniBeacons.ContainsKey(key)) return;

            Transform point = anchor.MarkerPoint;

            var beaconObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beaconObject.name = "GuideMiniBeacon";
            beaconObject.transform.SetParent(point, false);
            beaconObject.transform.localRotation = Quaternion.identity;

            var collider = beaconObject.GetComponent<Collider>();
            if (collider != null) Destroy(collider);

            float height = Mathf.Max(0.1f, miniBeaconHeight);
            float radius = Mathf.Max(0.005f, miniBeaconDiameter) * 0.5f;
            beaconObject.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            beaconObject.transform.localScale = new Vector3(radius, height * 0.5f, radius);

            var material = GuideMaterialFactory.CreateEmissiveTransparent(smallItemColor, 0.5f);
            var renderer = beaconObject.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            m_MiniBeacons[key] = beaconObject;
            m_MiniMaterials[key] = material;
        }

        void UpdateMiniBeaconIntensity(float t)
        {
            if (m_MiniBeacons.Count == 0) return;

            float intensity = Mathf.Lerp(0.5f, 1f, t);
            foreach (var pair in m_MiniMaterials)
            {
                Material material = pair.Value;
                if (material == null) continue;
                if (material.HasProperty(s_EmissionId))
                {
                    material.SetColor(s_EmissionId,
                        new Color(smallItemColor.r, smallItemColor.g, smallItemColor.b) * intensity * 2f);
                }
            }
        }

        void RemoveMiniBeacon(GuideTargetAnchor anchor)
        {
            int key = anchor.GetInstanceID();
            if (m_MiniBeacons.ContainsKey(key)) DestroyMiniBeacon(key);
        }

        void DestroyMiniBeacon(int key)
        {
            GameObject beacon;
            if (m_MiniBeacons.TryGetValue(key, out beacon))
            {
                m_MiniBeacons.Remove(key);
                if (beacon != null) Destroy(beacon);
            }

            Material material;
            if (m_MiniMaterials.TryGetValue(key, out material))
            {
                m_MiniMaterials.Remove(key);
                if (material != null) Destroy(material);
            }
        }

        void OnValidate()
        {
            pulsePeriod = Mathf.Max(0.1f, pulsePeriod);
            minEmission = Mathf.Max(0f, minEmission);
            maxEmission = Mathf.Max(minEmission, maxEmission);
            miniBeaconHeight = Mathf.Max(0.1f, miniBeaconHeight);
            miniBeaconDiameter = Mathf.Max(0.005f, miniBeaconDiameter);
        }
    }
}
