using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>静止した鉄球の底がセンサー上端を横切るまでを固定物理時計で測る。</summary>
    public class DropExperimentStation : MonoBehaviour
    {
        // 公称の放球点。球の半径とセンサー上端を除いた実測区間とは区別する。
        public const float FallHeightMeters = 2f;
        public const float AutoResetDelaySeconds = 1.5f;
        const float k_FallTimeoutSeconds = 8f;

        [SerializeField] GravityFieldManager gravityFieldManager = null;
        [SerializeField] XRSocketInteractor dropSocket = null;
        [SerializeField] Rigidbody dropBall = null;
        [SerializeField] Transform ballRestPoint = null;

        XRGrabInteractable m_BallGrabInteractable;
        SphereCollider m_Ball;
        BoxCollider m_Gate;
        GravitySocket m_Filter;
        GravityType m_DropGravityType;
        double m_StartTime;
        double m_PreviousTime;
        float m_PreviousHeight;
        float m_GateHeight;
        float m_BallRadius;
        bool m_ThrowOnDetach;
        Coroutine m_ResetRoutine;

        public bool HasBallSocketed => dropSocket != null && m_BallGrabInteractable != null
            && dropSocket.IsSelecting(m_BallGrabInteractable);
        public bool IsMeasuring { get; private set; }
        public bool IsReturning => m_ResetRoutine != null;
        public float LastDistance { get; private set; }
        public Vector3 GateTop => m_Gate != null
            ? new Vector3(m_Gate.bounds.center.x, m_Gate.bounds.max.y, m_Gate.bounds.center.z) : transform.position;
        public float MeasurementDistance => RestPoint != null && m_Gate != null && m_Ball != null
            ? RestPoint.position.y - m_Gate.bounds.max.y - m_BallRadius : 0;
        Transform RestPoint => ballRestPoint != null ? ballRestPoint : (dropSocket != null ? dropSocket.attachTransform : null);

        public event Action<GravityType, float> OnDropMeasured;
        public event Action<string> OnInterrupted;

        void Awake()
        {
            m_Gate = GetComponent<BoxCollider>();
            if (gravityFieldManager == null) gravityFieldManager = FindFirstObjectByType<GravityFieldManager>();
            if (dropBall == null) return;
            m_Ball = dropBall.GetComponent<SphereCollider>();
            // 吸着フィードバックで表示が伸縮する前の物理半径で校正。
            if (m_Ball != null) m_BallRadius = m_Ball.bounds.extents.y;
            m_BallGrabInteractable = dropBall.GetComponentInChildren<XRGrabInteractable>(true);
        }

        void OnEnable()
        {
            m_Filter = new GravitySocket(dropSocket, m_BallGrabInteractable, () => !IsMeasuring);
            if (gravityFieldManager != null) gravityFieldManager.OnGravityChanged += CancelIfChanged;
            if (m_BallGrabInteractable != null) m_BallGrabInteractable.selectEntered.AddListener(HandleGrab);
        }

        void OnDisable()
        {
            m_Filter?.Dispose();
            if (gravityFieldManager != null) gravityFieldManager.OnGravityChanged -= CancelIfChanged;
            if (m_BallGrabInteractable != null) m_BallGrabInteractable.selectEntered.RemoveListener(HandleGrab);
            StopMeasurement();
            StopResetRoutine();
        }

        public void TriggerDrop()
        {
            if (!isActiveAndEnabled || IsMeasuring || IsReturning) return;
            var manager = dropSocket != null ? dropSocket.interactionManager : null;
            if (!HasBallSocketed || manager == null || gravityFieldManager == null || MeasurementDistance <= 0)
            {
                OnInterrupted?.Invoke("鉄球を離して「球を戻す」を押そう");
                return;
            }

            m_DropGravityType = gravityFieldManager.CurrentGravityType;
            LastDistance = MeasurementDistance;
            m_GateHeight = m_Gate.bounds.max.y + m_BallRadius;
            m_ThrowOnDetach = m_BallGrabInteractable.throwOnDetach;
            // XRI は SelectExit 後、LateUpdate でも離した速度を書き込む。初速 0 を保つ。
            m_BallGrabInteractable.throwOnDetach = false;
            IsMeasuring = true;
            manager.SelectExit((IXRSelectInteractor)dropSocket, m_BallGrabInteractable);
            if (m_BallGrabInteractable.isSelected || dropBall.isKinematic)
            {
                StopMeasurement();
                OnInterrupted?.Invoke("鉄球を離してやり直そう");
                return;
            }

            PlaceAtRest();
            m_StartTime = m_PreviousTime = Time.fixedTimeAsDouble;
            m_PreviousHeight = LastDistance;
        }

        void FixedUpdate()
        {
            if (!IsMeasuring) return;
            // ここでは直前の物理演算結果を読む。Trigger 通知が 1 フレーム遅れても
            // 通過を取りこぼさないよう、同じセンサーの水平範囲内でのみ補間する。
            Sample(Time.fixedTimeAsDouble - Time.fixedDeltaTime);
            if (IsMeasuring && Time.fixedTimeAsDouble - m_StartTime > k_FallTimeoutSeconds)
            {
                ResetStation();
                OnInterrupted?.Invoke("落下を検出できません。もう一度");
            }
        }

        void OnTriggerEnter(Collider other)
        {
            if (IsMeasuring && other == m_Ball) Sample(Time.fixedTimeAsDouble);
        }

        void Sample(double time)
        {
            if (time <= m_PreviousTime) return;
            var position = dropBall.position;
            float height = position.y - m_GateHeight;
            var start = RestPoint.position;
            if (Mathf.Abs(position.x - start.x) > 0.02f || Mathf.Abs(position.z - start.z) > 0.02f ||
                height > m_PreviousHeight + 0.001f)
            {
                ResetStation();
                OnInterrupted?.Invoke("鉄球の進路が変わりました。もう一度");
                return;
            }
            if (m_PreviousHeight > 0 && height <= 0)
            {
                var gate = m_Gate.bounds;
                if (!gate.Contains(new Vector3(position.x, gate.center.y, position.z)))
                {
                    ResetStation();
                    OnInterrupted?.Invoke("受け台から外れたので計り直そう");
                    return;
                }

                double crossing = GravityInstruments.CrossTime(m_PreviousTime, m_PreviousHeight, time, height);
                StopMeasurement();
                m_ResetRoutine = StartCoroutine(ResetAfterDelay());
                OnDropMeasured?.Invoke(m_DropGravityType, (float)(crossing - m_StartTime));
                return;
            }
            m_PreviousTime = time;
            m_PreviousHeight = height;
        }

        void HandleGrab(SelectEnterEventArgs args)
        {
            if (!IsMeasuring && !IsReturning) return;
            bool interrupted = IsMeasuring;
            StopMeasurement();
            StopResetRoutine(); // 手で拾った球を自動復帰で奪わない。
            if (interrupted) OnInterrupted?.Invoke("鉄球をつかんだので計り直そう");
        }

        void CancelIfChanged(GravityType type, float acceleration)
        {
            if (!IsMeasuring || type == m_DropGravityType) return;
            ResetStation();
            OnInterrupted?.Invoke("重力が変わったので落下をやり直そう");
        }

        void StopMeasurement()
        {
            if (IsMeasuring && m_BallGrabInteractable != null)
                m_BallGrabInteractable.throwOnDetach = m_ThrowOnDetach;
            IsMeasuring = false;
        }

        // 他ミッションの全リセット直後は、XRI の再吸着待ち中に鉄球が落ちていることがある。
        public void PrepareBall()
        {
            if (m_BallGrabInteractable != null && !m_BallGrabInteractable.isSelected) ResetStation();
        }

        public void ResetStation()
        {
            StopResetRoutine();
            StopMeasurement();
            if (dropBall == null || RestPoint == null || HasBallSocketed) return;
            GravitySocket.Release(m_BallGrabInteractable);
            PlaceAtRest();
            GravitySocket.Reseat(dropSocket, m_BallGrabInteractable);
        }

        void PlaceAtRest()
        {
            dropBall.linearVelocity = Vector3.zero;
            dropBall.angularVelocity = Vector3.zero;
            dropBall.position = RestPoint.position;
            dropBall.rotation = RestPoint.rotation;
            dropBall.WakeUp();
        }

        void StopResetRoutine()
        {
            if (m_ResetRoutine == null) return;
            StopCoroutine(m_ResetRoutine);
            m_ResetRoutine = null;
        }

        IEnumerator ResetAfterDelay()
        {
            yield return new WaitForSeconds(AutoResetDelaySeconds);
            m_ResetRoutine = null;
            ResetStation();
        }
    }
}
