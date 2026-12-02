using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// 落下実験ステーション。鉄球の落下ソケット監視・落下ボタン受付・着地センサーによる
    /// 落下時間計測・自動復帰を担う。設計 1-3（落下距離 2.0m、計測完了 1.5 秒後にソケットへ復帰）。
    /// </summary>
    /// <remarks>
    /// 本コンポーネントは着地判定用の <see cref="Collider"/>（IsTrigger）と同じ GameObject、
    /// またはそのトリガーに含まれる GameObject に付与する（<see cref="OnTriggerEnter"/> で着地を受ける）。
    /// </remarks>
    public class DropExperimentStation : MonoBehaviour
    {
        /// <summary>設計 1-3: 落下距離 h (m)。落下時間の理論値表示の前提値。</summary>
        public const float FallHeightMeters = 2.0f;

        /// <summary>設計 1-3: 計測完了後、鉄球を上部ソケットへ戻すまでの待ち時間 (秒)。</summary>
        public const float AutoResetDelaySeconds = 1.5f;

        const float k_FallTimeoutSeconds = 8f;

        [SerializeField] GravityFieldManager gravityFieldManager = null;
        [SerializeField] XRSocketInteractor dropSocket = null;
        [SerializeField] Rigidbody dropBall = null;
        [SerializeField] Transform ballRestPoint = null;

        readonly List<IXRSelectInteractable> m_SelectCopy = new List<IXRSelectInteractable>();

        XRGrabInteractable m_BallGrabInteractable;
        WaitForSeconds m_ResetWait;
        Coroutine m_ResetRoutine;

        GravityType m_DropGravityType;
        float m_DropStartTime;
        bool m_Falling;

        /// <summary>鉄球が落下ソケットに装着済みか。</summary>
        public bool HasBallSocketed
        {
            get { return dropSocket != null && dropSocket.hasSelection; }
        }

        /// <summary>落下時間の計測完了時 (gravity, 落下秒)。</summary>
        public event Action<GravityType, float> OnDropMeasured;

        void Awake()
        {
            m_ResetWait = new WaitForSeconds(AutoResetDelaySeconds);

            if (dropBall != null)
            {
                m_BallGrabInteractable = dropBall.GetComponentInChildren<XRGrabInteractable>(true);
            }
        }

        void Update()
        {
            if (m_Falling && Time.time - m_DropStartTime > k_FallTimeoutSeconds)
            {
                // 着地センサーを通過しなかった場合の取りこぼし防止。
                Debug.LogWarning("[DropExperimentStation] 着地を検出できないため鉄球を復帰します。", this);
                ResetStation();
            }
        }

        /// <summary>
        /// 落下ボタン（<c>PressableVRButton.OnPressed</c>）から接続する。ソケット装着中の鉄球を
        /// 切り離して落下開始し、着地センサーまでの経過時間を計測する。
        /// </summary>
        public void TriggerDrop()
        {
            if (m_Falling)
            {
                return;
            }

            if (dropBall == null || !HasBallSocketed)
            {
                Debug.LogWarning("[DropExperimentStation] 鉄球が落下ソケットに装着されていません。", this);
                return;
            }

            // 計測条件を確定してから切り離す（切り離し後の 1 フレーム分のズレを避ける）。
            m_DropGravityType = ResolveGravityType();
            m_DropStartTime = Time.time;
            m_Falling = true;

            ReleaseSocketSelection();
        }

        /// <summary>
        /// 鉄球を落下ソケットの初期位置へ復帰させる（リセットボタン・自動復帰・全体リセット用）。
        /// </summary>
        public void ResetStation()
        {
            StopResetRoutine();
            m_Falling = false;

            if (dropBall == null)
            {
                return;
            }

            var restPoint = ResolveRestPoint();
            if (restPoint == null)
            {
                return;
            }

            ReleaseBallSelection();

            dropBall.linearVelocity = Vector3.zero;
            dropBall.angularVelocity = Vector3.zero;
            dropBall.position = restPoint.position;
            dropBall.rotation = restPoint.rotation;
            dropBall.WakeUp();
        }

        void OnTriggerEnter(Collider other)
        {
            if (!m_Falling || other == null)
            {
                return;
            }

            if (!IsDropBall(other))
            {
                return;
            }

            m_Falling = false;
            float duration = Time.time - m_DropStartTime;

            if (OnDropMeasured != null)
            {
                OnDropMeasured(m_DropGravityType, duration);
            }

            StartResetRoutine();
        }

        bool IsDropBall(Collider other)
        {
            if (dropBall == null)
            {
                return false;
            }

            var body = other.attachedRigidbody;
            if (body != null)
            {
                return body == dropBall;
            }

            return other.transform == dropBall.transform || other.transform.IsChildOf(dropBall.transform);
        }

        GravityType ResolveGravityType()
        {
            if (gravityFieldManager == null)
            {
                gravityFieldManager = FindFirstObjectByType<GravityFieldManager>();
            }

            return gravityFieldManager != null ? gravityFieldManager.CurrentGravityType : GravityType.Earth;
        }

        Transform ResolveRestPoint()
        {
            if (ballRestPoint != null)
            {
                return ballRestPoint;
            }

            if (dropSocket != null && dropSocket.attachTransform != null)
            {
                return dropSocket.attachTransform;
            }

            return null;
        }

        /// <summary>
        /// ソケットの選択を解除する（XRI 3.x に <c>XRInteractionManager.CancelSelection</c> は存在しないため、
        /// <c>ResettableObject</c> と同じく対象インタラクターへ <c>SelectExit</c> を発行する）。
        /// </summary>
        void ReleaseSocketSelection()
        {
            if (dropSocket == null)
            {
                return;
            }

            var interactionManager = dropSocket.interactionManager;
            if (interactionManager == null)
            {
                interactionManager = FindFirstObjectByType<XRInteractionManager>();
            }

            if (interactionManager == null)
            {
                return;
            }

            var selected = dropSocket.interactablesSelected;
            if (selected == null || selected.Count == 0)
            {
                return;
            }

            m_SelectCopy.Clear();
            m_SelectCopy.AddRange(selected);

            for (int i = 0; i < m_SelectCopy.Count; i++)
            {
                var interactable = m_SelectCopy[i];
                if (interactable == null)
                {
                    continue;
                }

                if (!dropSocket.interactablesSelected.Contains(interactable))
                {
                    continue;
                }

                interactionManager.SelectExit(dropSocket, interactable);
            }

            m_SelectCopy.Clear();
        }

        /// <summary>
        /// プレイヤーの手で保持されている場合に選択を解除する（復帰時に手元へ引っ張られるのを防ぐ）。
        /// </summary>
        void ReleaseBallSelection()
        {
            if (m_BallGrabInteractable == null || !m_BallGrabInteractable.isSelected)
            {
                return;
            }

            var interactionManager = m_BallGrabInteractable.interactionManager;
            if (interactionManager == null)
            {
                interactionManager = FindFirstObjectByType<XRInteractionManager>();
            }

            if (interactionManager == null)
            {
                return;
            }

            var selectingInteractors = m_BallGrabInteractable.interactorsSelecting;
            if (selectingInteractors == null || selectingInteractors.Count == 0)
            {
                return;
            }

            var interactorCopy = new List<IXRSelectInteractor>(selectingInteractors);

            for (int i = 0; i < interactorCopy.Count; i++)
            {
                var interactor = interactorCopy[i];
                if (interactor == null)
                {
                    continue;
                }

                if (!interactor.interactablesSelected.Contains(m_BallGrabInteractable))
                {
                    continue;
                }

                interactionManager.SelectExit(interactor, m_BallGrabInteractable);
            }
        }

        void StartResetRoutine()
        {
            StopResetRoutine();
            if (isActiveAndEnabled)
            {
                m_ResetRoutine = StartCoroutine(ResetAfterDelay());
            }
        }

        void StopResetRoutine()
        {
            if (m_ResetRoutine == null)
            {
                return;
            }

            StopCoroutine(m_ResetRoutine);
            m_ResetRoutine = null;
        }

        IEnumerator ResetAfterDelay()
        {
            yield return m_ResetWait;
            m_ResetRoutine = null;
            ResetStation();
        }
    }
}
