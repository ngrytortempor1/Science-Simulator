using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Core.Interaction
{
    /// <summary>
    /// XRSimpleInteractable の Select / Ray クリックと、コントローラ／手のトリガー物理接触の両方で押せるボタン。
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class PressableVRButton : MonoBehaviour
    {
        /// <summary>ボタン色を制御するマテリアルスロット名。</summary>
        public const string ButtonMaterialName = "Mat_Button_Power";

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private const float PressDebounceSeconds = 0.15f;
        private const float PressVisualSeconds = 0.12f;

        [SerializeField] private XRSimpleInteractable simpleInteractable;
        [SerializeField] private Renderer buttonRenderer;
        [SerializeField] private Transform buttonVisual;
        [SerializeField] private float pressDepth = 0.004f;

        private Material buttonMaterial;
        private Vector3 visualInitialLocalPosition;
        private float lastPressTime = -1000f;
        private float pressVisualTimer;
        private bool interactableEnabled = true;

        /// <summary>押下された時。</summary>
        public event Action OnPressed;

        private void Awake()
        {
            if (simpleInteractable == null) simpleInteractable = GetComponent<XRSimpleInteractable>();
            if (buttonRenderer == null) buttonRenderer = GetComponentInChildren<Renderer>(true);
            if (buttonVisual == null && buttonRenderer != null) buttonVisual = buttonRenderer.transform;
            if (buttonVisual != null) visualInitialLocalPosition = buttonVisual.localPosition;

            ResolveButtonMaterial();
        }

        private void OnEnable()
        {
            if (simpleInteractable == null) simpleInteractable = GetComponent<XRSimpleInteractable>();
            if (simpleInteractable == null) return;

            simpleInteractable.selectEntered.AddListener(HandleSelectEntered);
            simpleInteractable.activated.AddListener(HandleActivated);
        }

        private void OnDisable()
        {
            if (simpleInteractable == null) return;

            simpleInteractable.selectEntered.RemoveListener(HandleSelectEntered);
            simpleInteractable.activated.RemoveListener(HandleActivated);
        }

        private void OnDestroy()
        {
            if (buttonMaterial != null) Destroy(buttonMaterial);
            buttonMaterial = null;
        }

        private void Update()
        {
            if (buttonVisual == null) return;

            if (pressVisualTimer > 0f)
            {
                pressVisualTimer = Mathf.Max(0f, pressVisualTimer - Time.deltaTime);
                float depth = pressDepth * Mathf.Clamp01(pressVisualTimer / PressVisualSeconds);
                buttonVisual.localPosition = visualInitialLocalPosition + new Vector3(0f, -depth, 0f);
            }
            else if (buttonVisual.localPosition != visualInitialLocalPosition)
            {
                buttonVisual.localPosition = visualInitialLocalPosition;
            }
        }

        /// <summary>
        /// ボタンの操作可否を切り替える。
        /// </summary>
        /// <param name="isInteractable">true で押下可能、false で無効。</param>
        public void SetInteractable(bool isInteractable)
        {
            interactableEnabled = isInteractable;

            if (simpleInteractable == null) simpleInteractable = GetComponent<XRSimpleInteractable>();
            if (simpleInteractable != null) simpleInteractable.enabled = isInteractable;
        }

        /// <summary>
        /// ボタンのマテリアル色（_BaseColor）を変更する。
        /// </summary>
        /// <param name="color">設定する色。</param>
        public void SetButtonColor(Color color)
        {
            ResolveButtonMaterial();
            if (buttonMaterial != null) buttonMaterial.SetColor(BaseColorId, color);
        }

        private void HandleSelectEntered(SelectEnterEventArgs args)
        {
            Press();
        }

        private void HandleActivated(ActivateEventArgs args)
        {
            Press();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null) return;

            // XRI 3.x には IXRInteractor が存在しないため、物理接触元の特定には現行の IXRSelectInteractor を使う。
            // （コントローラー／手の選択インタラクターはこの型で取得できる）
            var interactor = other.GetComponentInParent<IXRSelectInteractor>();
            if (interactor == null) return;
            if (interactor.transform.IsChildOf(transform)) return;

            Press();
        }

        private void Press()
        {
            if (!interactableEnabled || !isActiveAndEnabled) return;
            if (Time.unscaledTime - lastPressTime < PressDebounceSeconds) return;

            lastPressTime = Time.unscaledTime;
            pressVisualTimer = PressVisualSeconds;
            if (OnPressed != null) OnPressed();
        }

        private void ResolveButtonMaterial()
        {
            if (buttonMaterial != null || buttonRenderer == null) return;

            var materials = buttonRenderer.materials;
            if (materials == null || materials.Length == 0) return;

            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (material == null) continue;
                if (material.name.Contains(ButtonMaterialName))
                {
                    buttonMaterial = material;
                    return;
                }
            }

            buttonMaterial = materials[0];
        }
    }
}
