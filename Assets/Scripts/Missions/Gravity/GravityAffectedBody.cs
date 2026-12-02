using UnityEngine;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// <see cref="GravityFieldManager"/> の重力を <c>ForceMode.Acceleration</c> で受ける Rigidbody。
    /// 設計 1-1 の通り <c>Rigidbody.useGravity</c> を強制 false にし、毎 FixedUpdate で
    /// 現在の重力ベクトルを加算する。<c>Physics.gravity</c> には一切触らない。
    /// 既存の <see cref="PlanetSurvival.Core.Interaction.ResettableObject"/>（姿勢・液体の復帰）と共存する。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class GravityAffectedBody : MonoBehaviour
    {
        [SerializeField] GravityFieldManager gravityFieldManager = null;

        Rigidbody m_Body;
        bool m_Registered;
        bool m_MissingManagerWarned;

        void Awake()
        {
            ResolveBody();
        }

        void OnEnable()
        {
            ResolveBody();
            ResolveManager();
            TryRegister();
        }

        void OnDisable()
        {
            UnregisterSelf();
        }

        void FixedUpdate()
        {
            if (m_Body == null || m_Body.isKinematic)
            {
                return;
            }

            var manager = gravityFieldManager;
            if (manager == null)
            {
                if (!m_MissingManagerWarned)
                {
                    m_MissingManagerWarned = true;
                    Debug.LogWarning(
                        "[GravityAffectedBody] GravityFieldManager が未設定です。重力は適用されません。",
                        this);
                }

                return;
            }

            // 設計 1-1: 対象 Rigidbody にだけ現在重力を加算する（Physics.gravity は変更しない）。
            m_Body.AddForce(manager.CurrentGravityVector, ForceMode.Acceleration);
        }

        /// <summary>
        /// 速度をゼロ化し、重力適用状態へ戻す。
        /// <see cref="PlanetSurvival.Core.Mission.MissionManager.ResetAll"/> →
        /// <see cref="PlanetSurvival.Core.Interaction.ResettableObject.ResetToInitialPose"/> と連動して呼ばれる
        /// （姿勢自体は ResettableObject が担当する）。
        /// </summary>
        public void ResetToInitialPose()
        {
            ResolveBody();

            if (m_Body != null)
            {
                m_Body.linearVelocity = Vector3.zero;
                m_Body.angularVelocity = Vector3.zero;
                m_Body.useGravity = false;
                m_Body.WakeUp();
            }

            m_MissingManagerWarned = false;
            ResolveManager();
            TryRegister();
        }

        void ResolveBody()
        {
            if (m_Body == null)
            {
                m_Body = GetComponent<Rigidbody>();
            }

            if (m_Body != null)
            {
                m_Body.useGravity = false;
            }
        }

        void ResolveManager()
        {
            if (gravityFieldManager != null)
            {
                return;
            }

            gravityFieldManager = FindFirstObjectByType<GravityFieldManager>();
        }

        void TryRegister()
        {
            if (m_Registered || gravityFieldManager == null)
            {
                return;
            }

            gravityFieldManager.Register(this);
            m_Registered = true;
        }

        void UnregisterSelf()
        {
            if (!m_Registered)
            {
                return;
            }

            if (gravityFieldManager != null)
            {
                gravityFieldManager.Unregister(this);
            }

            m_Registered = false;
        }
    }
}
