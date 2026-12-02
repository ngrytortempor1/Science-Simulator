using System.Collections.Generic;
using PlanetSurvival.Core.Interaction;
using UnityEngine;

namespace PlanetSurvival.Missions.Chemical
{
    /// <summary>
    /// 薬品ボトル。既存の <see cref="PourableContainer"/> + <see cref="WaterContainerState"/> と同一
    /// GameObject に付与し、<see cref="ChemicalType"/> とラベル色・液色を保持する。
    /// 「今どのボトルが注いでいるか」を <see cref="FindPouringSource"/> で公開し、
    /// <see cref="ReactionBeaker"/> が <see cref="WaterReceiver.OnWaterReceived"/> の受信時に
    /// 注入薬品を特定するためのデータ源となる（既存 Core の API は変更しない）。
    /// </summary>
    [RequireComponent(typeof(WaterContainerState))]
    public class ChemicalBottle : MonoBehaviour
    {
        /// <summary>派生の注ぎ元探索で使う既定の最大距離（メートル）。</summary>
        public const float DefaultSourceProbeDistance = 2.0f;

        static readonly int k_BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly List<ChemicalBottle> k_ActiveBottles = new List<ChemicalBottle>();

        /// <summary>このボトルの薬品種別。</summary>
        public ChemicalType chemicalType = ChemicalType.ChlorineBleach;

        /// <summary>ラベル色（設計 2-2 のボトル色）。既定値は未設定のため、Awake で種別のプリセットを適用する。</summary>
        public Color labelColor;

        /// <summary>液色（ラベル色と同系の色を既定とする）。</summary>
        public Color liquidColor;

        [SerializeField] PourableContainer pourableContainer = null;
        [Tooltip("ラベル面の Renderer（_BaseColor に labelColor を適用）")]
        [SerializeField] Renderer labelRenderer = null;

        [Tooltip("液色を付けたい Renderer。WaterContainerState が管理する LiquidMesh と同じ Renderer は指定しないこと（色の取り合いになる）")]
        [SerializeField] Renderer liquidRenderer = null;

        Material m_LabelMaterial;
        Material m_LiquidMaterial;
        WaterContainerState m_ContainerState;

        /// <summary>液体を保持する容器の状態（未解決時は null）。</summary>
        public WaterContainerState ContainerState => m_ContainerState;

        /// <summary>現在このボトルから注いでいるか（<see cref="PourableContainer.IsPouring"/> をそのまま返す）。</summary>
        public bool IsPouring => pourableContainer != null && pourableContainer.IsPouring;

        /// <summary>このボトルが注いでいる位置（注ぎ口の判定に使う）。</summary>
        public Vector3 PourOriginPosition => transform.position;

        void Awake()
        {
            ResolveReferences();

            if (labelColor.a <= 0f) labelColor = ChemicalPresets.GetLabelColor(chemicalType);
            if (liquidColor.a <= 0f) liquidColor = labelColor;

            ApplyColors();
        }

        void OnEnable()
        {
            if (!k_ActiveBottles.Contains(this)) k_ActiveBottles.Add(this);
        }

        void OnDisable()
        {
            k_ActiveBottles.Remove(this);
        }

        void OnDestroy()
        {
            k_ActiveBottles.Remove(this);

            DestroyOwnedMaterial(ref m_LabelMaterial);
            DestroyOwnedMaterial(ref m_LiquidMaterial);
        }

        /// <summary>
        /// <see cref="chemicalType"/> に対応するラベル色・液色をプリセットから適用する。
        /// ラベル／液色を個別に差し替えたい場合は呼び出し後に <see cref="labelColor"/> を上書きして
        /// <see cref="ApplyColors"/> を呼ぶ。
        /// </summary>
        public void ApplyPresetColors()
        {
            labelColor = ChemicalPresets.GetLabelColor(chemicalType);
            liquidColor = labelColor;
            ApplyColors();
        }

        /// <summary>
        /// <see cref="labelColor"/> / <see cref="liquidColor"/> をマテリアルの _BaseColor へ反映する。
        /// </summary>
        public void ApplyColors()
        {
            ResolveReferences();

            if (labelRenderer != null)
            {
                if (m_LabelMaterial == null) m_LabelMaterial = CreateInstanceMaterial(labelRenderer);
                if (m_LabelMaterial != null && m_LabelMaterial.HasProperty(k_BaseColorId))
                {
                    m_LabelMaterial.SetColor(k_BaseColorId, labelColor);
                }
            }

            if (liquidRenderer != null)
            {
                if (m_LiquidMaterial == null) m_LiquidMaterial = CreateInstanceMaterial(liquidRenderer);
                if (m_LiquidMaterial != null && m_LiquidMaterial.HasProperty(k_BaseColorId))
                {
                    m_LiquidMaterial.SetColor(k_BaseColorId, liquidColor);
                }
            }
        }

        /// <summary>
        /// 現在注いでいる薬品ボトルを、受け口の位置から最も近いもの 1 本返す。
        /// </summary>
        /// <param name="receiverPosition">受け口（反応ビーカー等）のワールド座標。</param>
        /// <param name="maxDistance">探索する最大距離（メートル）。</param>
        /// <returns>注ぎ中のボトル。該当なしは null。</returns>
        public static ChemicalBottle FindPouringSource(Vector3 receiverPosition, float maxDistance = DefaultSourceProbeDistance)
        {
            ChemicalBottle nearest = null;
            float nearestDistance = Mathf.Max(0f, maxDistance);

            for (int i = k_ActiveBottles.Count - 1; i >= 0; i--)
            {
                var bottle = k_ActiveBottles[i];
                if (bottle == null)
                {
                    k_ActiveBottles.RemoveAt(i);
                    continue;
                }

                if (!bottle.IsPouring) continue;

                float distance = Vector3.Distance(bottle.PourOriginPosition, receiverPosition);
                if (distance > nearestDistance) continue;

                nearestDistance = distance;
                nearest = bottle;
            }

            return nearest;
        }

        void ResolveReferences()
        {
            if (m_ContainerState == null) m_ContainerState = GetComponent<WaterContainerState>();
            if (pourableContainer == null) pourableContainer = GetComponent<PourableContainer>();
        }

        static Material CreateInstanceMaterial(Renderer target)
        {
            if (target == null) return null;

            // プロジェクト規約（ARCHITECTURE 6.1）に倣い、インスタンスは Awake 以降で 1 回だけ生成し、
            // OnDestroy で破棄する。ここでは materials[0] をボトルの表示用スロットとして扱う。
            var materials = target.materials;
            if (materials == null || materials.Length == 0) return null;
            return materials[0] != null ? materials[0] : null;
        }

        static void DestroyOwnedMaterial(ref Material material)
        {
            if (material != null) Destroy(material);
            material = null;
        }
    }
}
