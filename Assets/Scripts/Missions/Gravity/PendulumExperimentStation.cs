using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// 振り子実験ステーション。重りのソケット監視・手動リリース／スイングボタンの両対応・
    /// <see cref="HingeJoint"/> の角度が最下点（0°）を同方向へ通過した時間間隔による 1 往復周期計測を担う。
    /// 設計 1-3（紐長 L = 1.0m、初期角 30°、判定は「2 種以上の重力で計測済み」のみ）。
    /// </summary>
    public class PendulumExperimentStation : MonoBehaviour
    {
        /// <summary>設計 1-3: 紐の長さ L (m)。</summary>
        public const float PendulumLengthMeters = 1.0f;

        /// <summary>設計 1-3: スイング開始ボタン押下時の初期角 (度)。</summary>
        public const float InitialSwingAngleDeg = 30f;

        /// <summary>設計 1-3: 手動リリース判定角 (度)。これ以上傾けた状態から離すと計測を開始する。</summary>
        public const float ManualReleaseAngleDeg = 20f;

        const float k_MinPeriodSeconds = 0.2f;
        const float k_MaxPeriodSeconds = 30f;
        const float k_RestAngleDeg = 3f;
        const float k_RestAngularSpeed = 0.6f;

        [SerializeField] GravityFieldManager gravityFieldManager = null;
        [SerializeField] XRSocketInteractor weightSocket = null;
        [SerializeField] Rigidbody pendulumArm = null;
        [SerializeField] HingeJoint pendulumHinge = null;
        [SerializeField] Transform pendulumAnchorPoint = null;
        [SerializeField] Rigidbody pendulumWeight = null;
        [SerializeField] Transform weightRestPoint = null;

        /// <summary>任意: 支点と重りを結ぶ紐の描画。</summary>
        [SerializeField] LineRenderer pendulumLine = null;

        readonly List<IXRSelectInteractor> m_InteractorCopy = new List<IXRSelectInteractor>();

        XRGrabInteractable m_WeightGrabInteractable;

        Vector3 m_ArmInitialPosition;
        Quaternion m_ArmInitialRotation;
        Vector3 m_WeightInitialPosition;
        Quaternion m_WeightInitialRotation;

        bool m_ArmPoseCached;
        bool m_WeightPoseCached;
        bool m_Measuring;
        bool m_MeasurementDone;
        bool m_HasFirstCrossing;
        int m_FirstCrossingDirection;
        float m_FirstCrossingTime;
        float m_LastAngle;
        GravityType m_SwingGravityType;

        /// <summary>重りが振り子ソケットに装着済みか。</summary>
        public bool HasWeightSocketed
        {
            get { return weightSocket != null && weightSocket.hasSelection; }
        }

        /// <summary>1 往復周期の計測完了時 (gravity, 1 往復秒)。</summary>
        public event Action<GravityType, float> OnPendulumMeasured;

        void Awake()
        {
            if (pendulumHinge == null && pendulumArm != null)
            {
                pendulumHinge = pendulumArm.GetComponent<HingeJoint>();
            }

            if (pendulumArm != null)
            {
                m_ArmInitialPosition = pendulumArm.position;
                m_ArmInitialRotation = pendulumArm.rotation;
                m_ArmPoseCached = true;
            }

            if (pendulumWeight != null)
            {
                m_WeightInitialPosition = pendulumWeight.position;
                m_WeightInitialRotation = pendulumWeight.rotation;
                m_WeightPoseCached = true;
                m_WeightGrabInteractable = pendulumWeight.GetComponentInChildren<XRGrabInteractable>(true);
            }

            // 初期角 30° の位置から始めない（装着前は最下点で待機）。
            m_LastAngle = CurrentAngle;
        }

        void Update()
        {
            UpdatePendulumLine();
            TryRearmAfterRest();
        }

        void FixedUpdate()
        {
            if (!HasWeightSocketed || pendulumHinge == null)
            {
                return;
            }

            float angle = pendulumHinge.angle;

            if (!m_Measuring)
            {
                if (!m_MeasurementDone && Mathf.Abs(angle) >= ManualReleaseAngleDeg)
                {
                    BeginMeasurement(angle);
                }

                m_LastAngle = angle;
                return;
            }

            bool crossedToNegative = m_LastAngle > 0f && angle <= 0f;
            bool crossedToPositive = m_LastAngle < 0f && angle >= 0f;
            m_LastAngle = angle;

            if (!crossedToNegative && !crossedToPositive)
            {
                return;
            }

            int direction = crossedToNegative ? -1 : 1;

            if (!m_HasFirstCrossing)
            {
                m_HasFirstCrossing = true;
                m_FirstCrossingDirection = direction;
                m_FirstCrossingTime = Time.time;
                return;
            }

            if (direction != m_FirstCrossingDirection)
            {
                // 逆方向の通過（半周期）。設計 1-3 の「同方向へ通過する時間間隔」ではないため破棄する。
                return;
            }

            float period = Time.time - m_FirstCrossingTime;
            m_Measuring = false;
            m_MeasurementDone = true;

            if (period < k_MinPeriodSeconds || period > k_MaxPeriodSeconds)
            {
                return;
            }

            if (OnPendulumMeasured != null)
            {
                OnPendulumMeasured(m_SwingGravityType, period);
            }
        }

        /// <summary>
        /// スイング開始ボタン（<c>PressableVRButton.OnPressed</c>）から接続する。
        /// 重りを初期角 30° まで引き上げて静かに離し、周期計測を開始する。
        /// </summary>
        public void StartSwing()
        {
            if (pendulumArm == null || pendulumHinge == null)
            {
                Debug.LogWarning("[PendulumExperimentStation] 振り子アーム／HingeJoint が未設定です。", this);
                return;
            }

            if (!HasWeightSocketed)
            {
                Debug.LogWarning("[PendulumExperimentStation] 重りがソケットに装着されていません。", this);
                return;
            }

            ReleaseWeightSelection();

            Vector3 pivot = pendulumAnchorPoint != null ? pendulumAnchorPoint.position : pendulumArm.position;
            Vector3 axis = pendulumArm.transform.TransformDirection(pendulumHinge.axis);
            if (axis.sqrMagnitude < 0.0001f)
            {
                axis = pendulumArm.transform.right;
            }

            Quaternion swingRotation = Quaternion.AngleAxis(InitialSwingAngleDeg, axis.normalized);

            pendulumArm.linearVelocity = Vector3.zero;
            pendulumArm.angularVelocity = Vector3.zero;
            pendulumArm.position = pivot + swingRotation * (pendulumArm.position - pivot);
            pendulumArm.rotation = swingRotation * pendulumArm.rotation;
            pendulumArm.WakeUp();

            BeginMeasurement(pendulumHinge.angle);
        }

        /// <summary>
        /// 重りを装着位置へ復帰させ、アームを初期姿勢・周期計測未実施の状態へ戻す。
        /// </summary>
        public void ResetStation()
        {
            m_Measuring = false;
            m_MeasurementDone = false;
            m_HasFirstCrossing = false;
            m_FirstCrossingDirection = 0;

            if (pendulumArm != null)
            {
                pendulumArm.linearVelocity = Vector3.zero;
                pendulumArm.angularVelocity = Vector3.zero;

                if (m_ArmPoseCached)
                {
                    pendulumArm.position = m_ArmInitialPosition;
                    pendulumArm.rotation = m_ArmInitialRotation;
                }

                pendulumArm.WakeUp();
            }

            m_LastAngle = CurrentAngle;

            if (pendulumWeight == null)
            {
                return;
            }

            ReleaseWeightSelection();

            var restPoint = ResolveWeightRestPoint();
            pendulumWeight.linearVelocity = Vector3.zero;
            pendulumWeight.angularVelocity = Vector3.zero;

            if (restPoint != null)
            {
                pendulumWeight.position = restPoint.position;
                pendulumWeight.rotation = restPoint.rotation;
            }
            else if (m_WeightPoseCached)
            {
                pendulumWeight.position = m_WeightInitialPosition;
                pendulumWeight.rotation = m_WeightInitialRotation;
            }

            pendulumWeight.WakeUp();
        }

        float CurrentAngle
        {
            get { return pendulumHinge != null ? pendulumHinge.angle : 0f; }
        }

        void BeginMeasurement(float angle)
        {
            m_Measuring = true;
            m_MeasurementDone = false;
            m_HasFirstCrossing = false;
            m_FirstCrossingDirection = 0;
            m_FirstCrossingTime = 0f;
            m_LastAngle = angle;
            m_SwingGravityType = ResolveGravityType();
        }

        void TryRearmAfterRest()
        {
            if (!m_MeasurementDone || pendulumArm == null)
            {
                return;
            }

            if (Mathf.Abs(CurrentAngle) > k_RestAngleDeg)
            {
                return;
            }

            if (pendulumArm.angularVelocity.magnitude > k_RestAngularSpeed)
            {
                return;
            }

            // 振り子が静止したら次の計測を受け付ける（同重力での再測定・別重力での再測定用）。
            m_MeasurementDone = false;
        }

        void UpdatePendulumLine()
        {
            if (pendulumLine == null)
            {
                return;
            }

            Vector3 from = pendulumAnchorPoint != null
                ? pendulumAnchorPoint.position
                : (pendulumArm != null ? pendulumArm.position : transform.position);
            Vector3 to = pendulumWeight != null
                ? pendulumWeight.position
                : (pendulumArm != null ? pendulumArm.position : from);

            pendulumLine.positionCount = 2;
            pendulumLine.SetPosition(0, from);
            pendulumLine.SetPosition(1, to);
        }

        GravityType ResolveGravityType()
        {
            if (gravityFieldManager == null)
            {
                gravityFieldManager = FindFirstObjectByType<GravityFieldManager>();
            }

            return gravityFieldManager != null ? gravityFieldManager.CurrentGravityType : GravityType.Earth;
        }

        Transform ResolveWeightRestPoint()
        {
            if (weightRestPoint != null)
            {
                return weightRestPoint;
            }

            if (weightSocket != null && weightSocket.attachTransform != null)
            {
                return weightSocket.attachTransform;
            }

            return null;
        }

        /// <summary>
        /// 重りを掴んだままの状態を解除する（XRI 3.x に <c>CancelSelection</c> は無いため
        /// <c>SelectExit</c> を発行する。<c>ResettableObject</c> と同じ方式）。
        /// </summary>
        void ReleaseWeightSelection()
        {
            if (m_WeightGrabInteractable == null || !m_WeightGrabInteractable.isSelected)
            {
                return;
            }

            var interactionManager = m_WeightGrabInteractable.interactionManager;
            if (interactionManager == null)
            {
                interactionManager = FindFirstObjectByType<XRInteractionManager>();
            }

            if (interactionManager == null)
            {
                return;
            }

            var selectingInteractors = m_WeightGrabInteractable.interactorsSelecting;
            if (selectingInteractors == null || selectingInteractors.Count == 0)
            {
                return;
            }

            m_InteractorCopy.Clear();
            m_InteractorCopy.AddRange(selectingInteractors);

            for (int i = 0; i < m_InteractorCopy.Count; i++)
            {
                var interactor = m_InteractorCopy[i];
                if (interactor == null)
                {
                    continue;
                }

                if (!interactor.interactablesSelected.Contains(m_WeightGrabInteractable))
                {
                    continue;
                }

                interactionManager.SelectExit(interactor, m_WeightGrabInteractable);
            }

            m_InteractorCopy.Clear();
        }
    }
}
