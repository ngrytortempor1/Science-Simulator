using UnityEngine;

namespace PlanetSurvival.Core.Interaction
{
    /// <summary>
    /// 液体を保持できる容器の水量・濁度を数値管理し、液面メッシュと URP/Lit マテリアルへ反映する。
    /// </summary>
    public class WaterContainerState : MonoBehaviour
    {
        /// <summary>液体メッシュに割り当てるマテリアルスロット名。</summary>
        public const string LiquidMaterialName = "Mat_Liquid_Water";

        /// <summary>ろ過水と泥水の色補間境界となる濁度。</summary>
        public const float FilteredColorThreshold = 0.35f;

        private const float EmptyThreshold = 0.005f;
        private const string LiquidMeshObjectName = "LiquidMesh";

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private static readonly Color CleanColor = new Color(0.78f, 0.94f, 1.00f, 0.38f);
        private static readonly Color FilteredColor = new Color(0.80f, 0.78f, 0.65f, 0.65f);
        private static readonly Color MuddyColor = new Color(0.42f, 0.29f, 0.16f, 0.96f);

        /// <summary>正規化水量 (0.0 = 空, 1.0 = 満水)。</summary>
        [Range(0f, 1f)]
        public float waterAmount;

        /// <summary>濁度 (1.0 = 濃い泥水, 0.25 = ろ過水, 0.0 = 純水)。</summary>
        [Range(0f, 1f)]
        public float turbidity;

        // 容器内に残る、ろ過筒を通った水だけを計量する。直接注いだ水は含めない。
        internal float FilteredWaterAmount { get; private set; }

        internal bool AddFilteredWater(float amount, float outputTurbidity)
        {
            float before = waterAmount;
            AddWater(amount, outputTurbidity);
            if (waterAmount <= before) return false;
            FilteredWaterAmount += waterAmount - before;
            return true;
        }

        [SerializeField] private Transform liquidMeshTransform;
        [SerializeField] private Renderer liquidRenderer;

        private Material liquidMaterial;
        private bool referencesResolved;

        private void Awake()
        {
            ResolveReferences();
            UpdateVisuals();
        }

        private void OnDestroy()
        {
            if (liquidMaterial != null) Destroy(liquidMaterial);
            liquidMaterial = null;
        }

        private void OnValidate()
        {
            waterAmount = Mathf.Clamp01(waterAmount);
            turbidity = Mathf.Clamp01(turbidity);
        }

        /// <summary>
        /// 現在の濁度に対応する液体色を返す（注ぎパーティクル色の同期用）。
        /// </summary>
        /// <returns>濁度 0.0〜0.35 は純水色→ろ過水色、0.35〜1.0 はろ過水色→泥水色へ補間した色。</returns>
        public Color GetCurrentLiquidColor()
        {
            float t = Mathf.Clamp01(turbidity);
            if (t <= FilteredColorThreshold)
            {
                return Color.Lerp(CleanColor, FilteredColor, t / FilteredColorThreshold);
            }

            return Color.Lerp(FilteredColor, MuddyColor, (t - FilteredColorThreshold) / (1f - FilteredColorThreshold));
        }

        /// <summary>
        /// 水量と濁度を加重平均で加算する。
        /// </summary>
        /// <param name="addedAmount">加える正規化水量。</param>
        /// <param name="addedTurbidity">加える液体の濁度。</param>
        public void AddWater(float addedAmount, float addedTurbidity)
        {
            if (addedAmount <= 0f) return;

            float total = Mathf.Min(1f, waterAmount + addedAmount);
            float actualAdded = total - waterAmount;
            if (total > 0.0001f && actualAdded > 0f)
            {
                turbidity = (waterAmount * turbidity + actualAdded * Mathf.Clamp01(addedTurbidity)) / total;
            }

            waterAmount = total;
            UpdateVisuals();
        }

        /// <summary>
        /// 水量を減算する（残量を上限とする）。
        /// </summary>
        /// <param name="amount">減算する正規化水量。</param>
        public void RemoveWater(float amount)
        {
            if (amount <= 0f) return;

            float before = waterAmount;
            waterAmount = Mathf.Clamp01(waterAmount - amount);
            // 濁度と同様に均一な混合を仮定し、取り出した分を差し引く。
            FilteredWaterAmount *= before > 0f ? waterAmount / before : 0f;
            UpdateVisuals();
        }

        /// <summary>
        /// 水量・濁度を直接設定する（リセット用）。
        /// </summary>
        /// <param name="amount">設定する正規化水量 (0.0〜1.0)。</param>
        /// <param name="turb">設定する濁度 (0.0〜1.0)。</param>
        public void SetState(float amount, float turb)
        {
            FilteredWaterAmount = 0f;
            waterAmount = Mathf.Clamp01(amount);
            turbidity = Mathf.Clamp01(turb);
            UpdateVisuals();
        }

        /// <summary>
        /// 液面メッシュのスケールと液体マテリアル色を現在値へ反映する。
        /// </summary>
        public void UpdateVisuals()
        {
            waterAmount = Mathf.Clamp01(waterAmount);
            turbidity = Mathf.Clamp01(turbidity);

            ResolveReferences();
            ResolveLiquidMaterial();

            if (liquidMeshTransform != null)
            {
                var meshObject = liquidMeshTransform.gameObject;
                if (waterAmount <= EmptyThreshold)
                {
                    if (meshObject.activeSelf) meshObject.SetActive(false);
                }
                else
                {
                    if (!meshObject.activeSelf) meshObject.SetActive(true);
                    liquidMeshTransform.localScale = new Vector3(1f, waterAmount, 1f);
                }
            }

            if (liquidMaterial != null)
            {
                liquidMaterial.SetColor(BaseColorId, GetCurrentLiquidColor());
            }
        }

        private void ResolveReferences()
        {
            if (referencesResolved) return;
            referencesResolved = true;

            if (liquidMeshTransform == null || liquidRenderer == null)
            {
                var transforms = GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    if (!string.Equals(transforms[i].name, LiquidMeshObjectName)) continue;

                    if (liquidMeshTransform == null) liquidMeshTransform = transforms[i];
                    if (liquidRenderer == null) liquidRenderer = transforms[i].GetComponent<Renderer>();
                }
            }

            if (liquidRenderer == null && liquidMeshTransform != null)
            {
                liquidRenderer = liquidMeshTransform.GetComponent<Renderer>();
            }

            if (liquidRenderer == null)
            {
                liquidRenderer = GetComponentInChildren<Renderer>(true);
            }
        }

        private void ResolveLiquidMaterial()
        {
            if (liquidMaterial != null || liquidRenderer == null) return;

            var materials = liquidRenderer.materials;
            if (materials == null || materials.Length == 0) return;

            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (material == null) continue;
                if (material.name.Contains(LiquidMaterialName))
                {
                    liquidMaterial = material;
                    break;
                }
            }

            if (liquidMaterial == null) liquidMaterial = materials[0];
        }
    }
}
