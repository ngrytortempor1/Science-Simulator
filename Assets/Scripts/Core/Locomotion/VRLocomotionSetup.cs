using System;
using System.Reflection;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace PlanetSurvival.Core.Locomotion
{
    /// <summary>
    /// テレポート＋スナップターンと、サムスティックによる連続移動（スティック移動）を初期化する補助コンポーネント。
    /// 連続回転（スムーズターン）は無効のままにする（酔い対策）。
    /// </summary>
    public class VRLocomotionSetup : MonoBehaviour
    {
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private bool configureOnAwake = true;
        [SerializeField] private float snapTurnAmount = 30f;
        [SerializeField] private float snapTurnDebounceTime = 0.35f;

        [SerializeField] private bool enableContinuousMove = true;
        [SerializeField] private float moveSpeed = 2.0f;
        [SerializeField] private bool enableStrafe = true;
        [SerializeField] private bool enableFly = false;
        [SerializeField] private bool useGravity = true;

        private void Awake()
        {
            if (!configureOnAwake) return;

            if (xrOrigin == null) xrOrigin = GetComponent<XROrigin>();
            if (xrOrigin == null) return;

            ConfigureRig(xrOrigin);
        }

        /// <summary>
        /// XR Rig に TeleportationProvider / SnapTurnProvider / ContinuousMoveProvider を構成する。
        /// テレポートとスナップターンに加えてスティックの連続移動を有効にし、連続回転は無効化する。
        /// </summary>
        /// <param name="origin">設定対象の XROrigin。</param>
        public void ConfigureRig(XROrigin origin)
        {
            if (origin == null) origin = xrOrigin;
            if (origin == null) origin = GetComponent<XROrigin>();
            if (origin == null)
            {
                Debug.LogWarning("[VRLocomotionSetup] XROrigin が見つかりません。", this);
                return;
            }

            xrOrigin = origin;
            var rig = origin.gameObject;

            // XRI 3.x の移動プロバイダは LocomotionMediator（＋XRBodyTransformer）が無いと
            // Awake で自身を無効化してしまうため、無ければ付与する
            var mediator = origin.GetComponentInChildren<LocomotionMediator>(true);
            if (mediator == null) mediator = rig.AddComponent<LocomotionMediator>();

            // テレポート: 既製リグ（Samples 由来）のプロバイダは子階層にあるため、配下を含めて探す
            var teleportationProviders = origin.GetComponentsInChildren<TeleportationProvider>(true);
            if (teleportationProviders.Length == 0)
                teleportationProviders = new[] { rig.AddComponent<TeleportationProvider>() };
            for (int i = 0; i < teleportationProviders.Length; i++)
            {
                var provider = teleportationProviders[i];
                if (provider == null) continue;
                if (provider.mediator == null) provider.mediator = mediator;
                provider.enabled = true;
            }

            // スナップターン（30°, debounce 0.35 秒）
            var snapTurnProviders = origin.GetComponentsInChildren<SnapTurnProvider>(true);
            if (snapTurnProviders.Length == 0)
                snapTurnProviders = new[] { rig.AddComponent<SnapTurnProvider>() };
            for (int i = 0; i < snapTurnProviders.Length; i++)
            {
                var provider = snapTurnProviders[i];
                if (provider == null) continue;
                if (provider.mediator == null) provider.mediator = mediator;
                provider.turnAmount = snapTurnAmount;
                provider.debounceTime = snapTurnDebounceTime;
                provider.enabled = true;
            }

            // スティック連続移動（DynamicMoveProvider は ContinuousMoveProvider を継承している）
            var moveProviders = origin.GetComponentsInChildren<ContinuousMoveProvider>(true);
            if (moveProviders.Length == 0 && enableContinuousMove)
                moveProviders = new[] { rig.AddComponent<ContinuousMoveProvider>() };
            for (int i = 0; i < moveProviders.Length; i++)
            {
                var provider = moveProviders[i];
                if (provider == null) continue;
                if (provider.mediator == null) provider.mediator = mediator;
                provider.moveSpeed = moveSpeed;
                provider.enableStrafe = enableStrafe;
                provider.enableFly = enableFly;
                provider.enabled = enableContinuousMove;
                // DynamicMoveProvider は Awake で自身の合成 Transform を forwardSource に入れるため、
                // 既に設定済みの forwardSource は上書きしない（null のときだけカメラを基準にする）。
                if (provider.forwardSource == null && origin.Camera != null)
                    provider.forwardSource = origin.Camera.transform;
            }

            var gravityProviders = origin.GetComponentsInChildren<GravityProvider>(true);
            for (int i = 0; i < gravityProviders.Length; i++)
            {
                var gravityProvider = gravityProviders[i];
                if (gravityProvider == null) continue;
                if (gravityProvider.mediator == null) gravityProvider.mediator = mediator;
                gravityProvider.useGravity = useGravity;
            }

            DisableProviders<ContinuousTurnProvider>(origin);
            ConfigureControllerInputActionManagers(origin);
        }

        /// <summary>
        /// Starter Assets の ControllerInputActionManager（asmdef が分かれているため型参照を持たない）を
        /// 反射で同期し、左手 = スティック連続移動／右手 = テレポート + スナップターンにする。
        /// 入力アクションの有効状態を書き換えるため、実行時のみ作用させる。
        /// </summary>
        /// <param name="origin">設定対象の XROrigin。</param>
        void ConfigureControllerInputActionManagers(XROrigin origin)
        {
            if (!Application.isPlaying) return;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
            var behaviours = origin.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                var behaviour = behaviours[i];
                if (behaviour == null) continue;
                if (behaviour.GetType().Name != "ControllerInputActionManager") continue;

                PropertyInfo smoothMotion = behaviour.GetType().GetProperty("smoothMotionEnabled", flags);
                PropertyInfo smoothTurn = behaviour.GetType().GetProperty("smoothTurnEnabled", flags);
                if (smoothMotion == null || smoothTurn == null) continue;

                string objectName = behaviour.gameObject.name;
                if (objectName.IndexOf("Left", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    smoothMotion.SetValue(behaviour, enableContinuousMove);
                    smoothTurn.SetValue(behaviour, false);
                }
                else if (objectName.IndexOf("Right", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // 右手はスティック移動・スムーズターンを切ることで、
                    // 前方 = テレポート／左右 = スナップターンの割り当てを保つ
                    smoothMotion.SetValue(behaviour, false);
                    smoothTurn.SetValue(behaviour, false);
                }
            }
        }

        private static void DisableProviders<T>(XROrigin origin) where T : Behaviour
        {
            var providers = origin.GetComponentsInChildren<T>(true);
            for (int i = 0; i < providers.Length; i++)
            {
                if (providers[i] != null) providers[i].enabled = false;
            }
        }
    }
}
