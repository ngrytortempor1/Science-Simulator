using System;
using PlanetSurvival.Core.Interaction;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Missions.WaterPurification
{
    /// <summary>
    /// 加熱プレート。発熱面の発光（Mat_Heater_Glow の _EmissionColor）、電源ボタン色（Mat_Button_Power）、
    /// 熱源ソケット（フラスコ）を管理する。
    /// </summary>
    public class HeaterPlateController : MonoBehaviour
    {
        const string k_GlowMaterialName = "Mat_Heater_Glow";
        const string k_ButtonMaterialName = "Mat_Button_Power";

        static readonly int k_EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly int k_BaseColorId = Shader.PropertyToID("_BaseColor");

        static readonly Color k_GlowColor = new Color(2.2f, 0.35f, 0.05f);
        static readonly Color k_IdleButtonColor = new Color(0.80f, 0.82f, 0.85f);
        static readonly Color k_HeatingButtonColor = new Color(1.00f, 0.35f, 0.15f);
        static readonly Color k_CompletedButtonColor = new Color(0.25f, 0.95f, 0.45f);

        [SerializeField] XRSocketInteractor flaskSocket = null;
        [SerializeField] PressableVRButton powerButton = null;
        [SerializeField] Renderer[] targetRenderers = null;

        Material m_GlowMaterial;
        Material m_ButtonMaterial;

        /// <summary>蒸留フラスコを装着する熱源ソケット（AttachTransform ローカル (0, 0.060, 0)）。</summary>
        public XRSocketInteractor FlaskSocket => flaskSocket;

        /// <summary>電源ボタンが押された時に発火する。<see cref="DistillationUnit"/> が購読する。</summary>
        public event Action OnPowerButtonPressed;

        void Awake()
        {
            CacheMaterials();
        }

        void Start()
        {
            SetHeatingVisual(0f);
            SetPowerButtonState(false, false);
        }

        void OnEnable()
        {
            if (powerButton != null)
                powerButton.OnPressed += HandlePowerPressed;
        }

        void OnDisable()
        {
            if (powerButton != null)
                powerButton.OnPressed -= HandlePowerPressed;
        }

        void OnDestroy()
        {
            DestroyInstanceMaterial(m_GlowMaterial);
            DestroyInstanceMaterial(m_ButtonMaterial);
        }

        /// <summary>
        /// 発熱面の発光強度を 0（黒）〜1（HDR 赤橙 2.2, 0.35, 0.05）で設定する。
        /// </summary>
        /// <param name="intensity">発光強度（0.0〜1.0）。</param>
        public void SetHeatingVisual(float intensity)
        {
            if (m_GlowMaterial == null)
                return;

            float t = Mathf.Clamp01(intensity);
            m_GlowMaterial.EnableKeyword("_EMISSION");
            m_GlowMaterial.SetColor(k_EmissionColorId, Color.Lerp(Color.black, k_GlowColor, t));
        }

        /// <summary>
        /// 電源ボタンの色を 待機 / 加熱中 / 完了（緑）に切り替える。
        /// </summary>
        /// <param name="on">加熱中か。</param>
        /// <param name="done">蒸留完了か（<paramref name="on"/> より優先）。</param>
        public void SetPowerButtonState(bool on, bool done)
        {
            var color = done ? k_CompletedButtonColor : on ? k_HeatingButtonColor : k_IdleButtonColor;

            if (powerButton != null)
            {
                powerButton.SetButtonColor(color);
                return;
            }

            if (m_ButtonMaterial != null)
                m_ButtonMaterial.SetColor(k_BaseColorId, color);
        }

        void HandlePowerPressed()
        {
            OnPowerButtonPressed?.Invoke();
        }

        void CacheMaterials()
        {
            var renderers = targetRenderers;
            if (renderers == null || renderers.Length == 0)
                renderers = GetComponentsInChildren<Renderer>(true);

            foreach (var targetRenderer in renderers)
            {
                if (targetRenderer == null)
                    continue;

                var materials = targetRenderer.materials;
                foreach (var material in materials)
                {
                    if (material == null)
                        continue;

                    if (m_GlowMaterial == null && material.name.Contains(k_GlowMaterialName))
                        m_GlowMaterial = material;
                    else if (m_ButtonMaterial == null && material.name.Contains(k_ButtonMaterialName))
                        m_ButtonMaterial = material;
                }
            }
        }

        static void DestroyInstanceMaterial(Material material)
        {
            if (material == null)
                return;

            if (Application.isPlaying)
                Destroy(material);
            else
                DestroyImmediate(material);
        }
    }
}
