using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace PlanetSurvival.Core.Locomotion
{
    /// <summary>
    /// テレポート＋スナップターンを初期化し、連続移動・連続回転を無効化する補助コンポーネント。
    /// </summary>
    public class VRLocomotionSetup : MonoBehaviour
    {
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private bool configureOnAwake = true;
        [SerializeField] private float snapTurnAmount = 30f;
        [SerializeField] private float snapTurnDebounceTime = 0.35f;

        private void Awake()
        {
            if (!configureOnAwake) return;

            if (xrOrigin == null) xrOrigin = GetComponent<XROrigin>();
            if (xrOrigin == null) return;

            ConfigureRig(xrOrigin);
        }

        /// <summary>
        /// XR Rig に TeleportationProvider / SnapTurnProvider を構成し、連続移動系を無効化する。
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

            var teleportationProvider = rig.GetComponent<TeleportationProvider>();
            if (teleportationProvider == null) teleportationProvider = rig.AddComponent<TeleportationProvider>();
            teleportationProvider.enabled = true;

            var snapTurnProvider = rig.GetComponent<SnapTurnProvider>();
            if (snapTurnProvider == null) snapTurnProvider = rig.AddComponent<SnapTurnProvider>();
            snapTurnProvider.turnAmount = snapTurnAmount;
            snapTurnProvider.debounceTime = snapTurnDebounceTime;
            snapTurnProvider.enabled = true;

            DisableProviders<ContinuousMoveProvider>(origin);
            DisableProviders<ContinuousTurnProvider>(origin);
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
