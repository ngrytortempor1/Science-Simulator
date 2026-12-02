using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Core.Interaction
{
    /// <summary>
    /// 初期姿勢・物理状態・保持液体量をキャプチャし、リセット時に復帰させる。
    /// </summary>
    public class ResettableObject : MonoBehaviour
    {
        [SerializeField] private bool captureOnAwake = true;
        [SerializeField] private bool resetWaterState = true;
        [SerializeField] private XRGrabInteractable grabInteractable;
        [SerializeField] private WaterContainerState waterContainerState;

        private Rigidbody body;
        private bool hasInitialPose;
        private Vector3 initialLocalPosition;
        private Quaternion initialLocalRotation;
        private bool hasInitialWater;
        private float initialWaterAmount;
        private float initialTurbidity;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (grabInteractable == null) grabInteractable = GetComponent<XRGrabInteractable>();
            if (waterContainerState == null) waterContainerState = GetComponent<WaterContainerState>();
            if (waterContainerState == null) waterContainerState = GetComponentInChildren<WaterContainerState>(true);

            if (captureOnAwake) CaptureInitialPose();
        }

        /// <summary>
        /// 現在の姿勢と液体状態を初期値として記録する。
        /// </summary>
        public void CaptureInitialPose()
        {
            initialLocalPosition = transform.localPosition;
            initialLocalRotation = transform.localRotation;
            hasInitialPose = true;

            if (waterContainerState != null)
            {
                initialWaterAmount = waterContainerState.waterAmount;
                initialTurbidity = waterContainerState.turbidity;
                hasInitialWater = true;
            }
        }

        /// <summary>
        /// 初期姿勢へ戻し、速度をゼロ化し、保持中の選択を解除する。液体は初期値へ戻す。
        /// </summary>
        public void ResetToInitialPose()
        {
            if (!hasInitialPose) CaptureInitialPose();

            CancelSelection();

            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            transform.localPosition = initialLocalPosition;
            transform.localRotation = initialLocalRotation;

            if (body != null)
            {
                body.position = transform.position;
                body.rotation = transform.rotation;
            }

            if (resetWaterState && hasInitialWater && waterContainerState != null)
            {
                waterContainerState.SetState(initialWaterAmount, initialTurbidity);
            }
        }

        private void CancelSelection()
        {
            if (grabInteractable == null || !grabInteractable.isSelected) return;

            var manager = grabInteractable.interactionManager;
            if (manager == null) manager = FindFirstObjectByType<XRInteractionManager>();
            if (manager == null) return;

            // XRI 3.x に XRInteractionManager.CancelSelection は存在しないため、
            // このインタラクタブルを選択中の各インタラクターに対して SelectExit を発行して強制解除する。
            var selectInteractable = grabInteractable as IXRSelectInteractable;
            if (selectInteractable == null) return;

            var selectingInteractors = selectInteractable.interactorsSelecting;
            if (selectingInteractors == null || selectingInteractors.Count == 0) return;

            // SelectExit の通知中に interactorsSelecting が書き換わるため、事前にコピーしてから回す。
            var interactors = new List<IXRSelectInteractor>(selectingInteractors);
            for (int i = 0; i < interactors.Count; i++)
            {
                var interactor = interactors[i];
                if (interactor == null) continue;
                if (interactor is UnityEngine.Object unityObject && unityObject == null) continue;
                if (!interactor.interactablesSelected.Contains(selectInteractable)) continue;

                manager.SelectExit(interactor, selectInteractable);
            }
        }
    }
}
