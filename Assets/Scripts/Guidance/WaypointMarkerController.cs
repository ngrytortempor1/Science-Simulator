using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// 誘導マーカー（設計書 §5-1）。遠距離は光の柱、近距離は浮動矢印（上下に揺れる下向きコーン）へ
    /// 距離に応じて切り替える。プリミティブとマテリアルはこのクラスがコード生成する。
    /// </summary>
    /// <remarks>
    /// 距離は毎フレーム Camera.main から測る。対象が null / 未解決、Camera.main が無い場合は
    /// 何も表示せず、例外も出さない。SceneBuilder 側では何も生成しない（.mat アセットを作らない）。
    /// </remarks>
    public class WaypointMarkerController : MonoBehaviour
    {
        [Header("切替距離（設計書 §5-1）")]
        [Tooltip("この距離以上で光の柱、未満で浮動矢印に切り替える。")]
        [SerializeField] float beamDistance = 5f;

        [Tooltip("柱と矢印を交差フェードさせる幅（メートル）。")]
        [SerializeField] float fadeBandMeters = 1f;

        [Header("光の柱")]
        [Tooltip("柱の高さ（メートル）。")]
        [SerializeField] float beamHeight = 2.6f;

        [Tooltip("柱の直径（メートル）。")]
        [SerializeField] float beamDiameter = 0.22f;

        [Tooltip("柱を対象の足元に置くための下方向オフセット（メートル）。")]
        [SerializeField] float beamBottomOffset = 0.9f;

        [Header("浮動矢印")]
        [Tooltip("矢印の大きさ（メートル）。")]
        [SerializeField] float arrowSize = 0.13f;

        [Tooltip("矢印を対象の直上に置く高さ（メートル）。")]
        [SerializeField] float arrowHeight = 0.5f;

        [Tooltip("上下の揺れ幅（メートル）。")]
        [SerializeField] float arrowBobAmplitude = 0.06f;

        [Tooltip("上下の揺れ周期（秒）。")]
        [SerializeField] float arrowBobPeriod = 1.4f;

        [Header("点滅")]
        [Tooltip("通常時の点滅周期（秒）。Emphasize 中は 2 倍速になる。")]
        [SerializeField] float blinkPeriod = 1.2f;

        [Tooltip("点滅時の最小の明るさ（0〜1）。")]
        [Range(0f, 1f)]
        [SerializeField] float blinkFloor = 0.35f;

        [Header("見た目")]
        [SerializeField] Color markerColor = new Color(0.302f, 0.816f, 0.882f, 1f);   // #4DD0E1

        [Tooltip("生成した表示物のワールドスケール倍率（VR で見やすくする場合の調整用）。")]
        [SerializeField] float markerScale = 1f;

        const float k_EmphasisSpeedMultiplier = 2f;
        const float k_BeamMaxAlpha = 0.55f;

        GuideTargetAnchor m_Target;
        bool m_Emphasized;

        GameObject m_Root;
        Transform m_Beam;
        Material m_BeamMaterial;
        Transform m_Arrow;
        Material m_ArrowMaterial;

        float m_Phase;
        float m_BobTime;
        bool m_Generated;
        bool m_LastLongRange;

        /// <summary>現在の対象（未設定なら null）。</summary>
        public GuideTargetAnchor Target => m_Target;

        /// <summary>強調（点滅 2 倍速）中か。</summary>
        public bool IsEmphasized => m_Emphasized;

        /// <summary>直近のフレームで遠距離表現（光の柱）を使ったか。診断用。</summary>
        public bool IsLongRange => m_LastLongRange;

        void Awake()
        {
            EnsureGenerated();
        }

        void Update()
        {
            if (m_Target == null)
            {
                if (m_Root != null && m_Root.activeSelf) m_Root.SetActive(false);
                return;
            }

            Camera camera = Camera.main;
            if (camera == null)
            {
                // カメラが取れないフレームは表示を維持せず隠す（例外は出さない）
                if (m_Root != null && m_Root.activeSelf) m_Root.SetActive(false);
                return;
            }

            EnsureGenerated();
            if (m_Root == null) return;
            if (!m_Root.activeSelf) m_Root.SetActive(true);

            Transform targetPoint = m_Target.MarkerPoint;
            float distance = Vector3.Distance(camera.transform.position, targetPoint.position);
            m_LastLongRange = distance >= beamDistance;

            // 遠距離 → 柱 / 近距離 → 矢印。境界付近は交差フェード。
            float beamWeight = Mathf.Clamp01((distance - (beamDistance - fadeBandMeters)) /
                                             Mathf.Max(0.01f, fadeBandMeters * 2f));
            float arrowWeight = 1f - beamWeight;

            float speed = m_Emphasized ? k_EmphasisSpeedMultiplier : 1f;
            m_Phase += Time.deltaTime * speed;
            m_BobTime += Time.deltaTime * speed;

            float pulse = Mathf.Lerp(blinkFloor, 1f,
                0.5f + 0.5f * Mathf.Sin(m_Phase / Mathf.Max(0.05f, blinkPeriod) * Mathf.PI * 2f));

            ApplyBeam(targetPoint, beamWeight, pulse);
            ApplyArrow(targetPoint, arrowWeight, pulse);
        }

        void OnDestroy()
        {
            DestroyGenerated();
        }

        // ==================================================================
        // 公開 API
        // ==================================================================

        /// <summary>
        /// 誘導対象を設定する。null を渡すと表示を止める。
        /// </summary>
        /// <param name="target">対象アンカー。</param>
        public void SetTarget(GuideTargetAnchor target)
        {
            m_Target = target;
            m_Phase = 0f;
            m_BobTime = 0f;

            if (m_Root == null) return;
            m_Root.SetActive(target != null);
        }

        /// <summary>
        /// 点滅を 2 倍速にする（ヒント再生時の強調）。<see cref="SetTarget"/> で解除されないので、
        /// ヒント終了時に <see cref="SetEmphasized(false)"/> を呼ぶこと。
        /// </summary>
        public void Emphasize()
        {
            SetEmphasized(true);
        }

        /// <summary>
        /// 強調の ON/OFF。
        /// </summary>
        /// <param name="emphasized">true で点滅 2 倍速。</param>
        public void SetEmphasized(bool emphasized)
        {
            m_Emphasized = emphasized;
        }

        /// <summary>
        /// 対象を解除して表示を消す（表示物は破棄せず非表示にするだけ）。
        /// </summary>
        public void Clear()
        {
            m_Target = null;
            m_Emphasized = false;
            m_LastLongRange = false;

            if (m_Root != null) m_Root.SetActive(false);
        }

        // ==================================================================
        // 表示物の生成・更新
        // ==================================================================

        void ApplyBeam(Transform targetPoint, float weight, float pulse)
        {
            if (m_Beam == null) return;

            bool visible = weight > 0.01f;
            if (m_Beam.gameObject.activeSelf != visible) m_Beam.gameObject.SetActive(visible);
            if (!visible) return;

            Vector3 basePosition = targetPoint.position - Vector3.up * beamBottomOffset;
            float height = Mathf.Max(0.2f, beamHeight);
            m_Beam.position = basePosition + Vector3.up * (height * 0.5f);
            m_Beam.rotation = Quaternion.identity;
            float radius = Mathf.Max(0.01f, beamDiameter) * 0.5f * markerScale;
            m_Beam.localScale = new Vector3(radius, height * 0.5f, radius);

            SetEmission(m_BeamMaterial, markerColor, k_BeamMaxAlpha * weight * pulse);
        }

        void ApplyArrow(Transform targetPoint, float weight, float pulse)
        {
            if (m_Arrow == null) return;

            bool visible = weight > 0.01f;
            if (m_Arrow.gameObject.activeSelf != visible) m_Arrow.gameObject.SetActive(visible);
            if (!visible) return;

            float bob = Mathf.Sin(m_BobTime / Mathf.Max(0.1f, arrowBobPeriod) * Mathf.PI * 2f) *
                        arrowBobAmplitude;
            m_Arrow.position = targetPoint.position + Vector3.up * (arrowHeight + bob);
            m_Arrow.rotation = Quaternion.Euler(180f, 0f, 0f);   // コーンを反転して下向き矢印にする
            m_Arrow.localScale = Vector3.one * Mathf.Max(0.01f, arrowSize) * markerScale;

            SetEmission(m_ArrowMaterial, markerColor, Mathf.Lerp(0.4f, 1f, pulse) * weight);
        }

        static void SetEmission(Material material, Color color, float intensity)
        {
            if (material == null) return;

            var scaled = new Color(color.r, color.g, color.b) * Mathf.Max(0.02f, intensity) * 2f;
            if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", scaled);

            var baseColor = new Color(color.r, color.g, color.b,
                Mathf.Clamp01(intensity * k_BeamMaxAlpha * 2f));
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);
        }

        void EnsureGenerated()
        {
            if (m_Generated) return;
            m_Generated = true;

            m_Root = new GameObject("GuideWaypointMarker");
            m_Root.transform.SetParent(transform, false);
            m_Root.SetActive(false);

            // ---- 光の柱（Cylinder の既定高さ 2 を localScale.y で割る） ----
            var beamObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beamObject.name = "LightBeam";
            DestroyCollider(beamObject);
            beamObject.transform.SetParent(m_Root.transform, false);
            m_Beam = beamObject.transform;
            m_BeamMaterial = GuideMaterialFactory.CreateEmissiveTransparent(markerColor, k_BeamMaxAlpha);
            var beamRenderer = beamObject.GetComponent<Renderer>();
            if (beamRenderer != null)
            {
                beamRenderer.sharedMaterial = m_BeamMaterial;
                beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                beamRenderer.receiveShadows = false;
            }

            // ---- 浮動矢印（プロシージャルなコーンを反転して下向きに） ----
            // Unity の PrimitiveType に Cone は無いため、Cone 相当のメッシュを自前で生成する。
            var arrowObject = new GameObject("FloatingArrow", typeof(MeshFilter), typeof(MeshRenderer));
            arrowObject.GetComponent<MeshFilter>().sharedMesh = CreateArrowConeMesh();
            DestroyCollider(arrowObject);
            arrowObject.transform.SetParent(m_Root.transform, false);
            m_Arrow = arrowObject.transform;
            m_ArrowMaterial = GuideMaterialFactory.CreateEmissiveTransparent(markerColor, 0.9f);
            var arrowRenderer = arrowObject.GetComponent<Renderer>();
            if (arrowRenderer != null)
            {
                arrowRenderer.sharedMaterial = m_ArrowMaterial;
                arrowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                arrowRenderer.receiveShadows = false;
            }

            m_Root.SetActive(m_Target != null);
        }

        void DestroyGenerated()
        {
            if (m_Root != null)
            {
                Destroy(m_Root);
                m_Root = null;
            }

            if (m_BeamMaterial != null)
            {
                Destroy(m_BeamMaterial);
                m_BeamMaterial = null;
            }

            if (m_ArrowMaterial != null)
            {
                Destroy(m_ArrowMaterial);
                m_ArrowMaterial = null;
            }

            m_Generated = false;
        }

        /// <summary>
        /// 矢印用のコーンメッシュを生成する（軸は Y、頂点は +Y 方向）。
        /// </summary>
        /// <remarks>
        /// 高さ 2・底面半径 0.5 で作り、呼び出し側の <c>Quaternion.Euler(180, 0, 0)</c> で
        /// 下向き矢印になる。底面は内向き（-Y）の法線で閉じる。
        /// </remarks>
        static Mesh CreateArrowConeMesh()
        {
            const int segments = 24;
            const float height = 2f;
            const float radius = 0.5f;

            float halfHeight = height * 0.5f;
            var vertices = new Vector3[(segments + 1) * 2 + (segments + 2)];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[segments * 9];

            int index = 0;

            // ---- 側面（セグメントごとに apex を複製し、UV を周方向へ連続させる） ----
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float angle = t * Mathf.PI * 2f;
                var radial = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));

                vertices[index] = new Vector3(0f, halfHeight, 0f);   // apex
                normals[index] = new Vector3(radial.x, radius / height, radial.z).normalized;
                uvs[index] = new Vector2(t, 1f);
                index++;

                vertices[index] = radial * radius + Vector3.down * halfHeight;   // 底面リング
                normals[index] = new Vector3(radial.x, radius / height, radial.z).normalized;
                uvs[index] = new Vector2(t, 0f);
                index++;
            }

            int triangleIndex = 0;
            for (int i = 0; i < segments; i++)
            {
                int apex = i * 2;
                int ring = apex + 1;
                int nextApex = (i + 1) * 2;
                int nextRing = nextApex + 1;

                // 外側を表にする巻き順
                triangles[triangleIndex++] = apex;
                triangles[triangleIndex++] = ring;
                triangles[triangleIndex++] = nextRing;

                triangles[triangleIndex++] = apex;
                triangles[triangleIndex++] = nextRing;
                triangles[triangleIndex++] = nextApex;
            }

            // ---- 底面（中心 + リング、法線は -Y 方向） ----
            int centerStart = index;
            vertices[index] = Vector3.down * halfHeight;
            normals[index] = Vector3.down;
            uvs[index] = new Vector2(0.5f, 0.5f);
            index++;

            int ringStart = index;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float angle = t * Mathf.PI * 2f;
                var radial = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));

                vertices[index] = radial * radius + Vector3.down * halfHeight;
                normals[index] = Vector3.down;
                uvs[index] = new Vector2(0.5f + radial.x * 0.5f, 0.5f + radial.z * 0.5f);
                index++;
            }

            for (int i = 0; i < segments; i++)
            {
                triangles[triangleIndex++] = centerStart;
                triangles[triangleIndex++] = ringStart + i + 1;
                triangles[triangleIndex++] = ringStart + i;
            }

            var mesh = new Mesh { name = "GuideArrowCone" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static void DestroyCollider(GameObject target)
        {
            var collider = target.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
        }

        void OnValidate()
        {
            beamDistance = Mathf.Max(0.5f, beamDistance);
            fadeBandMeters = Mathf.Max(0.01f, fadeBandMeters);
            beamHeight = Mathf.Max(0.2f, beamHeight);
            beamDiameter = Mathf.Max(0.02f, beamDiameter);
            arrowSize = Mathf.Max(0.02f, arrowSize);
            blinkPeriod = Mathf.Max(0.1f, blinkPeriod);
            markerScale = Mathf.Max(0.01f, markerScale);
        }
    }
}
