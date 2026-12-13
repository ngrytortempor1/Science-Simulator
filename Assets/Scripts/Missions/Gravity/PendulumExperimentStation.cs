using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// 支点まわりの角加速度で駆動し、Rigidbody が最下点を同方向に通過する間隔を計る。
    /// XRI のソケットが保持する重りは表示・操作用で、物理的に連結された質量ではない。
    /// </summary>
    public class PendulumExperimentStation : MonoBehaviour
    {
        public const float PendulumLengthMeters = GravityInstruments.LengthMeters;
        public const float InitialSwingAngleDeg = GravityInstruments.ReleaseDegrees;
        public const float ManualReleaseAngleDeg = 20f;
        const float k_TimeoutSeconds = 12f;

        [SerializeField] GravityFieldManager gravityFieldManager = null;
        [SerializeField] XRSocketInteractor weightSocket = null;
        [SerializeField] Rigidbody pendulumArm = null;
        [SerializeField] HingeJoint pendulumHinge = null;
        [SerializeField] Transform pendulumAnchorPoint = null;
        [SerializeField] Rigidbody pendulumWeight = null;
        [SerializeField] Transform weightRestPoint = null;
        [SerializeField] LineRenderer pendulumLine = null;

        readonly PendulumClock m_Clock = new PendulumClock();
        XRGrabInteractable m_WeightGrabInteractable;
        GravitySocket m_Filter;
        Vector3 m_ArmInitialPosition;
        Quaternion m_ArmInitialRotation;
        Vector3 m_WeightInitialPosition;
        Quaternion m_WeightInitialRotation;
        Vector3 m_Axis;
        GravityType m_SwingGravityType;
        double m_StartTime;

        public bool HasWeightSocketed => weightSocket != null && m_WeightGrabInteractable != null
            && weightSocket.IsSelecting(m_WeightGrabInteractable);
        public bool IsMeasuring { get; private set; }

        public PendulumPass CurrentPass => IsMeasuring ? m_Clock.Pass : PendulumPass.Waiting;
        public double SecondsAtPass => m_Clock.ElapsedAtPass;
        public event Action<PendulumPass, Vector3> OnGateCrossed;
        public event Action<GravityType, float> OnPendulumMeasured;
        public event Action<string> OnInterrupted;

        void Awake()
        {
            if (gravityFieldManager == null) gravityFieldManager = FindFirstObjectByType<GravityFieldManager>();
            if (pendulumArm != null)
            {
                if (pendulumHinge == null) pendulumHinge = pendulumArm.GetComponent<HingeJoint>();
                m_ArmInitialPosition = pendulumArm.position;
                m_ArmInitialRotation = pendulumArm.rotation;
                if (pendulumHinge != null)
                {
                    m_Axis = (m_ArmInitialRotation * pendulumHinge.axis).normalized;
                    // 支点に作用する GravityAffectedBody の力は回転モーメントを持たない。
                    // 下で重りの復元モーメントに相当する角加速度だけを与える。
                    pendulumArm.centerOfMass = pendulumHinge.anchor;
                    pendulumArm.angularDamping = 0;
                }
            }
            if (pendulumWeight != null)
            {
                m_WeightInitialPosition = pendulumWeight.position;
                m_WeightInitialRotation = pendulumWeight.rotation;
                m_WeightGrabInteractable = pendulumWeight.GetComponentInChildren<XRGrabInteractable>(true);
            }
        }

        void OnEnable()
        {
            m_Filter = new GravitySocket(weightSocket, m_WeightGrabInteractable);
            if (weightSocket != null) weightSocket.selectExited.AddListener(HandleDetach);
            if (gravityFieldManager != null) gravityFieldManager.OnGravityChanged += CancelIfChanged;
        }

        void OnDisable()
        {
            m_Filter?.Dispose();
            if (weightSocket != null) weightSocket.selectExited.RemoveListener(HandleDetach);
            if (gravityFieldManager != null) gravityFieldManager.OnGravityChanged -= CancelIfChanged;
            if (IsMeasuring) StopSwing();
        }

        void LateUpdate()
        {
            if (pendulumLine == null || pendulumArm == null) return;
            // 未装着時にトレイまで「紐」が伸びないよう、先端は常に装着位置を示す。
            if (weightSocket == null) return;
            pendulumLine.SetPosition(0, pendulumAnchorPoint != null ? pendulumAnchorPoint.position : pendulumArm.position);
            pendulumLine.SetPosition(1, weightSocket.transform.position);
        }

        float Angle => Vector3.SignedAngle(m_ArmInitialRotation * Vector3.down,
            pendulumArm.rotation * Vector3.down, m_Axis);

        void FixedUpdate()
        {
            if (pendulumArm == null || pendulumHinge == null || gravityFieldManager == null) return;
            if (!HasWeightSocketed)
            {
                if (IsMeasuring) Interrupt("重りをつけ直してから振ろう");
                return;
            }

            float degrees = Angle;
            if (!IsMeasuring)
            {
                // 手動リリースも、ボタンと同じ初期条件にそろえる。
                if (Mathf.Abs(degrees) < ManualReleaseAngleDeg) return;
                StartSwing();
                if (!IsMeasuring) return;
                degrees = InitialSwingAngleDeg;
            }

            double time = Time.fixedTimeAsDouble;
            if (time - m_StartTime > k_TimeoutSeconds)
            {
                Interrupt("往復を検出できません。もう一度");
                return;
            }
            var previous = m_Clock.Pass;
            bool finished = m_Clock.Sample(time, degrees, out double period);
            // メトロノームではなく、物理演算で実際に最下点を通った時だけ発火する。
            if (previous != m_Clock.Pass && (!finished || period >= 0.2))
                OnGateCrossed?.Invoke(m_Clock.Pass, weightSocket.transform.position);
            if (finished)
            {
                StopSwing();
                if (period >= 0.2)
                    OnPendulumMeasured?.Invoke(m_SwingGravityType, (float)period);
                else
                    OnInterrupted?.Invoke("振り子を止めて計り直そう");
                return;
            }

            float g = GravityPresets.GetAcceleration(m_SwingGravityType);
            float alpha = (float)GravityInstruments.AngularAcceleration(degrees, PendulumLengthMeters, g);
            pendulumArm.AddTorque(m_Axis * alpha, ForceMode.Acceleration);
        }

        /// <summary>常に静止位置から 30°。重りのソケットを外さずに腕を動かす。</summary>
        public void StartSwing()
        {
            if (!isActiveAndEnabled || IsMeasuring) return;
            if (pendulumArm == null || pendulumHinge == null || gravityFieldManager == null ||
                !HasWeightSocketed || pendulumArm.isKinematic)
            {
                OnInterrupted?.Invoke("重りを振り子の先につけよう");
                return;
            }

            m_SwingGravityType = gravityFieldManager.CurrentGravityType;
            SetArmAngle(InitialSwingAngleDeg);
            m_StartTime = Time.fixedTimeAsDouble;
            m_Clock.Reset(m_StartTime, InitialSwingAngleDeg);
            IsMeasuring = true;
        }

        void SetArmAngle(float degrees)
        {
            pendulumArm.linearVelocity = Vector3.zero;
            pendulumArm.angularVelocity = Vector3.zero;
            pendulumArm.position = m_ArmInitialPosition;
            pendulumArm.rotation = Quaternion.AngleAxis(degrees, m_Axis) * m_ArmInitialRotation;
            pendulumArm.WakeUp();
        }

        void HandleDetach(SelectExitEventArgs args)
        {
            if (IsMeasuring) Interrupt("重りをつけ直してから振ろう");
        }

        void CancelIfChanged(GravityType type, float acceleration)
        {
            if (IsMeasuring && type != m_SwingGravityType)
                Interrupt("重力が変わったので振り子をやり直そう");
        }

        void Interrupt(string reason)
        {
            StopSwing();
            OnInterrupted?.Invoke(reason);
        }

        public void StopSwing()
        {
            IsMeasuring = false;
            if (pendulumArm != null && !pendulumArm.isKinematic) SetArmAngle(0);
        }

        public void ResetStation()
        {
            StopSwing();
            if (pendulumWeight == null) return;
            GravitySocket.Release(m_WeightGrabInteractable);
            pendulumWeight.linearVelocity = Vector3.zero;
            pendulumWeight.angularVelocity = Vector3.zero;
            pendulumWeight.position = weightRestPoint != null ? weightRestPoint.position : m_WeightInitialPosition;
            pendulumWeight.rotation = weightRestPoint != null ? weightRestPoint.rotation : m_WeightInitialRotation;
            pendulumWeight.WakeUp();
        }
    }
}
