using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

namespace PlanetSurvival.Tests.PlayMode
{
    public class VRLocomotionPlayModeTests
    {
        readonly List<InputDevice> m_CreatedDevices = new List<InputDevice>();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.captureFramerate = 60;
            m_CreatedDevices.Clear();
            SceneManager.sceneLoaded += OnSceneLoadedDisableSimulator;
            SceneManager.LoadScene("PlanetSurvivalMain", LoadSceneMode.Single);
            yield return null;
            yield return null;
        }

        static void OnSceneLoadedDisableSimulator(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnSceneLoadedDisableSimulator;
            foreach (XRDeviceSimulator simulator in UnityEngine.Object.FindObjectsByType<XRDeviceSimulator>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (simulator != null)
                    simulator.gameObject.SetActive(false);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureFramerate = 0;
            SceneManager.sceneLoaded -= OnSceneLoadedDisableSimulator;
            for (int i = 0; i < m_CreatedDevices.Count; i++)
            {
                InputDevice device = m_CreatedDevices[i];
                if (device != null && device.added)
                    InputSystem.RemoveDevice(device);
            }
            m_CreatedDevices.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator MainScene_LocomotionProvidersConfiguredCorrectly()
        {
            XROrigin origin = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
            Assert.IsNotNull(origin, "XROrigin must exist in PlanetSurvivalMain.");
            Assert.IsNotNull(origin.GetComponent("VRLocomotionSetup"), "VRLocomotionSetup must exist on XROrigin.");

            TeleportationProvider[] teleportProviders = origin.GetComponentsInChildren<TeleportationProvider>(true);
            Assert.AreEqual(1, teleportProviders.Length, "Expected exactly 1 TeleportationProvider under XROrigin.");
            Assert.IsTrue(teleportProviders[0].enabled, "TeleportationProvider must be enabled.");
            Assert.IsNotNull(teleportProviders[0].mediator, "TeleportationProvider.mediator must not be null.");

            SnapTurnProvider[] snapTurnProviders = origin.GetComponentsInChildren<SnapTurnProvider>(true);
            Assert.AreEqual(1, snapTurnProviders.Length, "Expected exactly 1 SnapTurnProvider under XROrigin.");
            Assert.IsTrue(snapTurnProviders[0].enabled, "SnapTurnProvider must be enabled.");
            Assert.IsNotNull(snapTurnProviders[0].mediator, "SnapTurnProvider.mediator must not be null.");
            Assert.That(snapTurnProviders[0].turnAmount, Is.EqualTo(30f).Within(0.01f));
            Assert.That(snapTurnProviders[0].debounceTime, Is.EqualTo(0.35f).Within(0.01f));

            ContinuousMoveProvider moveProvider = origin.GetComponentInChildren<ContinuousMoveProvider>(true);
            Assert.IsNotNull(moveProvider, "ContinuousMoveProvider / DynamicMoveProvider must exist.");
            Assert.IsInstanceOf<DynamicMoveProvider>(moveProvider, "Expected Starter Assets DynamicMoveProvider.");
            Assert.IsTrue(moveProvider.enabled, "ContinuousMoveProvider must be enabled.");
            Assert.That(moveProvider.moveSpeed, Is.EqualTo(2.0f).Within(0.01f));
            Assert.IsTrue(moveProvider.enableStrafe, "Strafe must be enabled.");
            Assert.IsFalse(moveProvider.enableFly, "Fly must be disabled.");
            Assert.IsNotNull(moveProvider.mediator, "ContinuousMoveProvider.mediator must not be null.");
            Assert.IsNotNull(moveProvider.forwardSource, "ContinuousMoveProvider.forwardSource must not be null.");

            GravityProvider gravityProvider = origin.GetComponentInChildren<GravityProvider>(true);
            Assert.IsNotNull(gravityProvider, "GravityProvider must exist under XROrigin.");
            Assert.IsTrue(gravityProvider.useGravity, "GravityProvider.useGravity must be true.");
            Assert.IsNotNull(gravityProvider.mediator, "GravityProvider.mediator must not be null.");

            ContinuousTurnProvider[] continuousTurnProviders = origin.GetComponentsInChildren<ContinuousTurnProvider>(true);
            for (int i = 0; i < continuousTurnProviders.Length; i++)
            {
                Assert.IsFalse(continuousTurnProviders[i].enabled, "ContinuousTurnProvider must remain disabled.");
            }

            ControllerInputActionManager leftManager = FindControllerManager(origin, "Left");
            ControllerInputActionManager rightManager = FindControllerManager(origin, "Right");
            Assert.IsNotNull(leftManager, "Left ControllerInputActionManager must exist.");
            Assert.IsNotNull(rightManager, "Right ControllerInputActionManager must exist.");
            Assert.IsTrue(leftManager.smoothMotionEnabled, "Left controller smoothMotionEnabled must be true.");
            Assert.IsFalse(leftManager.smoothTurnEnabled, "Left controller smoothTurnEnabled must be false.");
            Assert.IsFalse(rightManager.smoothMotionEnabled, "Right controller smoothMotionEnabled must be false.");
            Assert.IsFalse(rightManager.smoothTurnEnabled, "Right controller smoothTurnEnabled must be false.");

            yield return null;
        }

        [UnityTest]
        public IEnumerator MainScene_LeftStickInputMovesXROriginForwardAndStrafe()
        {
            XROrigin origin = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
            Assert.IsNotNull(origin);

            ContinuousMoveProvider moveProvider = origin.GetComponentInChildren<ContinuousMoveProvider>(true);
            Assert.IsNotNull(moveProvider);
            Assert.IsNotNull(moveProvider.leftHandMoveInput.inputActionReference);
            InputAction leftMoveAction = moveProvider.leftHandMoveInput.inputActionReference.action;
            Assert.IsTrue(leftMoveAction.enabled, "Left Hand Move InputAction must be enabled.");

            XRSimulatedController leftCtrl = GetOrAddSimulatedController(CommonUsages.LeftHand, true);
            yield return null;

            Vector3 startPos = origin.transform.position;
            float phaseStart = Time.time;
            InputSystem.QueueDeltaStateEvent(leftCtrl.primary2DAxis, Vector2.up);
            for (int i = 0; i < 2000 && Time.time - phaseStart < 0.25f; i++)
            {
                yield return null;
            }

            Vector3 afterForward = origin.transform.position;
            float forwardDist = Vector2.Distance(
                new Vector2(startPos.x, startPos.z),
                new Vector2(afterForward.x, afterForward.z));
            Assert.Greater(forwardDist, 0.15f,
                $"Left stick forward input should move XROrigin horizontally. controls={leftMoveAction.controls.Count}, " +
                $"actionVal={leftMoveAction.ReadValue<Vector2>()}, readerVal={moveProvider.leftHandMoveInput.ReadValue()}, " +
                $"ctrlVal={leftCtrl.primary2DAxis.ReadValue()}, state={moveProvider.locomotionState}, " +
                $"medOrigin={(moveProvider.mediator != null ? moveProvider.mediator.xrOrigin : null)}, dt={Time.deltaTime}");
            Assert.That(afterForward.y, Is.InRange(-0.05f, 0.5f), "XROrigin should stay grounded while moving.");

            phaseStart = Time.time;
            InputSystem.QueueDeltaStateEvent(leftCtrl.primary2DAxis, Vector2.right);
            for (int i = 0; i < 2000 && Time.time - phaseStart < 0.25f; i++)
            {
                yield return null;
            }

            Vector3 afterStrafe = origin.transform.position;
            float strafeDist = Vector2.Distance(
                new Vector2(afterForward.x, afterForward.z),
                new Vector2(afterStrafe.x, afterStrafe.z));
            Assert.Greater(strafeDist, 0.15f, "Left stick right input should strafe XROrigin horizontally.");

            InputSystem.QueueDeltaStateEvent(leftCtrl.primary2DAxis, Vector2.zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MainScene_RightStickSnapTurnAndTeleportActionsEnabled()
        {
            XROrigin origin = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
            Assert.IsNotNull(origin);

            SnapTurnProvider snapTurn = origin.GetComponentInChildren<SnapTurnProvider>(true);
            ContinuousMoveProvider moveProvider = origin.GetComponentInChildren<ContinuousMoveProvider>(true);
            ControllerInputActionManager rightManager = FindControllerManager(origin, "Right");
            Assert.IsNotNull(snapTurn);
            Assert.IsNotNull(moveProvider);
            Assert.IsNotNull(rightManager);

            InputAction rightTurnAction = snapTurn.rightHandTurnInput.inputActionReference.action;
            Assert.IsNotNull(snapTurn.rightHandTurnInput.inputActionReference);
            Assert.IsTrue(rightTurnAction.enabled, "Right Hand Snap Turn InputAction must be enabled.");

            Assert.IsNotNull(moveProvider.rightHandMoveInput.inputActionReference);
            Assert.IsFalse(moveProvider.rightHandMoveInput.inputActionReference.action.enabled,
                "Right Hand Move InputAction must be disabled.");

            FieldInfo teleportField = typeof(ControllerInputActionManager).GetField(
                "m_TeleportMode", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(teleportField);
            InputActionReference teleportRef = teleportField.GetValue(rightManager) as InputActionReference;
            Assert.IsNotNull(teleportRef);
            Assert.IsTrue(teleportRef.action.enabled, "Right Hand Teleport Mode InputAction must be enabled.");

            XRSimulatedController rightCtrl = GetOrAddSimulatedController(CommonUsages.RightHand, false);
            yield return null;

            float startYaw = origin.transform.eulerAngles.y;
            InputSystem.QueueDeltaStateEvent(rightCtrl.primary2DAxis, Vector2.right);
            for (int i = 0; i < 5; i++)
            {
                yield return null;
                if (Mathf.Abs(Mathf.DeltaAngle(startYaw, origin.transform.eulerAngles.y)) >= 25f)
                    break;
            }

            InputSystem.QueueDeltaStateEvent(rightCtrl.primary2DAxis, Vector2.zero);
            for (int i = 0; i < 2; i++)
            {
                yield return null;
            }

            float deltaYaw = Mathf.Abs(Mathf.DeltaAngle(startYaw, origin.transform.eulerAngles.y));
            Assert.That(deltaYaw, Is.EqualTo(30f).Within(5f),
                $"Right stick snap turn should rotate XROrigin by ~30 degrees. controls={rightTurnAction.controls.Count}, " +
                $"actionVal={rightTurnAction.ReadValue<Vector2>()}, readerVal={snapTurn.rightHandTurnInput.ReadValue()}, " +
                $"ctrlVal={rightCtrl.primary2DAxis.ReadValue()}, state={snapTurn.locomotionState}");
        }

        XRSimulatedController GetOrAddSimulatedController(InternedString usage, bool isLeft)
        {
            foreach (InputDevice device in InputSystem.devices)
            {
                if (device is XRSimulatedController existing && existing.usages.Contains(usage))
                    return existing;
            }

            var desc = new InputDeviceDescription
            {
                product = nameof(XRSimulatedController),
                capabilities = new XRDeviceDescriptor
                {
                    deviceName = $"{nameof(XRSimulatedController)} - {usage}",
                    characteristics = isLeft
                        ? XRInputTrackingAggregator.Characteristics.leftController
                        : XRInputTrackingAggregator.Characteristics.rightController,
                }.ToJson(),
            };

            XRSimulatedController created = InputSystem.AddDevice(desc) as XRSimulatedController;
            Assert.IsNotNull(created, "Failed to create XRSimulatedController device.");
            InputSystem.SetDeviceUsage(created, usage);
            m_CreatedDevices.Add(created);
            return created;
        }

        static ControllerInputActionManager FindControllerManager(XROrigin origin, string nameContains)
        {
            ControllerInputActionManager[] managers = origin.GetComponentsInChildren<ControllerInputActionManager>(true);
            for (int i = 0; i < managers.Length; i++)
            {
                if (managers[i].gameObject.name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                    return managers[i];
            }
            return null;
        }
    }
}
