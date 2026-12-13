using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// 投てきターゲット実験ステーション。投てきボールの復帰管理（床落下 2 秒後／リセットボタン）、
    /// ターゲットリングの Trigger 判定、軌跡（<see cref="TrailRenderer"/>）色の重力プリセット色追従を担う。
    /// 設計 1-3（半径 0.45m・距離 3.5m・高さ 1.8m、低重力での命中が完了条件）。
    /// </summary>
    /// <remarks>
    /// 本コンポーネントはターゲットリングの Trigger <see cref="Collider"/> と同じ GameObject に付与する
    /// （<see cref="OnTriggerEnter"/> で命中を受ける）。ボール／トレイの参照はシーン配線で与える。
    /// </remarks>
    public class TargetThrowStation : MonoBehaviour
    {
        /// <summary>設計 1-3: ターゲットリングの判定半径 (m)。</summary>
        public const float TargetRingRadiusMeters = 0.45f;

        /// <summary>設計 1-3: 実験台からターゲットまでの距離 (m)。</summary>
        public const float TargetDistanceMeters = 3.5f;

        /// <summary>設計 1-3: ターゲット中心の高さ (m)。</summary>
        public const float TargetHeightMeters = 1.8f;

        /// <summary>設計 1-3: ボールが床に落ちてからトレイへ復帰するまでの時間 (秒)。</summary>
        public const float BallRecallDelaySeconds = 2f;

        const float k_HitDebounceSeconds = 0.5f;

        [SerializeField] GravityFieldManager gravityFieldManager = null;
        [SerializeField] Rigidbody throwBall = null;
        [SerializeField] Transform ballTrayPoint = null;

        /// <summary>任意: 投てきトレイのソケット。未設定時はトレイ位置との距離で装着とみなす。</summary>
        [SerializeField] XRSocketInteractor traySocket = null;

        [SerializeField] TrailRenderer ballTrail = null;
        [SerializeField] float trayProximityMeters = 0.25f;
        [SerializeField] float floorHeight = 0.15f;

        XRGrabInteractable m_Grab;
        GravitySocket m_Filter;
        Vector3 m_BallRestPosition;
        Quaternion m_BallRestRotation;
        bool m_BallRestCached;
        bool m_BallOnFloor;
        bool m_InFreeFlight;
        float m_FloorTouchTime;
        float m_LastHitTime = -1000f;

        /// <summary>ボールが投てきトレイに復帰済みか（Gathering の装着条件）。</summary>
        public bool HasBallSocketed
        {
            get
            {
                if (traySocket != null)
                {
                    return m_Grab != null && traySocket.IsSelecting(m_Grab);
                }

                if (throwBall == null || ballTrayPoint == null)
                {
                    return false;
                }

                return Vector3.Distance(throwBall.position, ballTrayPoint.position) <= trayProximityMeters;
            }
        }

        /// <summary>リング命中時。引数は命中時の重力種別（低重力判定は購読側で行う）。</summary>
        public event Action<GravityType> OnTargetHit;

        void Awake()
        {
            if (throwBall != null)
            {
                m_Grab = throwBall.GetComponentInChildren<XRGrabInteractable>(true);
                m_BallRestPosition = throwBall.position;
                m_BallRestRotation = throwBall.rotation;
                m_BallRestCached = true;
            }

            ApplyTrailColor(ResolveGravityType());
        }

        void OnEnable()
        {
            m_Filter = new GravitySocket(traySocket, m_Grab);
            if (m_Grab != null) m_Grab.selectExited.AddListener(HandleRelease);
            ResolveManager();
            if (gravityFieldManager != null)
            {
                gravityFieldManager.OnGravityChanged += HandleGravityChanged;
                ApplyTrailColor(gravityFieldManager.CurrentGravityType);
            }
        }

        void OnDisable()
        {
            m_InFreeFlight = false;
            m_Filter?.Dispose();
            if (m_Grab != null) m_Grab.selectExited.RemoveListener(HandleRelease);
            if (gravityFieldManager != null)
            {
                gravityFieldManager.OnGravityChanged -= HandleGravityChanged;
            }
        }

        void Update()
        {
            UpdateFloorRecall();
        }

        /// <summary>
        /// 床落下 2 秒後、またはリセットボタン（<c>PressableVRButton.OnPressed</c>）から接続する。
        /// ボールを投てきトレイの位置へ復帰させ、軌跡を消去する。
        /// </summary>
        public void RecallBall()
        {
            m_BallOnFloor = false;

            if (throwBall == null || (m_Grab != null && m_Grab.isSelected))
            {
                return;
            }

            m_InFreeFlight = false;
            var restPoint = ResolveRestPoint();
            if (restPoint != null)
            {
                throwBall.linearVelocity = Vector3.zero;
                throwBall.angularVelocity = Vector3.zero;
                throwBall.position = restPoint.position;
                throwBall.rotation = restPoint.rotation;
                throwBall.WakeUp();
            }
            else if (m_BallRestCached)
            {
                throwBall.linearVelocity = Vector3.zero;
                throwBall.angularVelocity = Vector3.zero;
                throwBall.position = m_BallRestPosition;
                throwBall.rotation = m_BallRestRotation;
                throwBall.WakeUp();
            }

            GravitySocket.Reseat(traySocket, m_Grab);
            ClearTrail();
        }

        /// <summary>
        /// ボール復帰と命中履歴（デバウンス）を初期化する。ミッションリセット用。
        /// </summary>
        public void ResetStation()
        {
            m_LastHitTime = -1000f;
            RecallBall();
            ApplyTrailColor(ResolveGravityType());
        }

        void HandleRelease(SelectExitEventArgs args)
        {
            m_InFreeFlight = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (other == null || throwBall == null)
            {
                return;
            }

            // 持ったままリングに入れたり、飛んでいる間だけ重力を変えたりしても記録しない。
            if (!IsThrowBall(other) || (m_Grab != null && (m_Grab.isSelected || !m_InFreeFlight)))
            {
                return;
            }

            if (Time.unscaledTime - m_LastHitTime < k_HitDebounceSeconds)
            {
                return;
            }

            m_InFreeFlight = false;
            m_LastHitTime = Time.unscaledTime;

            if (OnTargetHit != null)
            {
                OnTargetHit(ResolveGravityType());
            }
        }

        bool IsThrowBall(Collider other)
        {
            var body = other.attachedRigidbody;
            if (body != null)
            {
                return body == throwBall;
            }

            return other.transform == throwBall.transform || other.transform.IsChildOf(throwBall.transform);
        }

        void UpdateFloorRecall()
        {
            if (throwBall == null || !isActiveAndEnabled)
            {
                return;
            }

            bool onFloor = throwBall.position.y <= floorHeight;

            if (!onFloor)
            {
                m_BallOnFloor = false;
                return;
            }

            if (!m_BallOnFloor)
            {
                m_BallOnFloor = true;
                m_FloorTouchTime = Time.time;
                return;
            }

            if (Time.time - m_FloorTouchTime >= BallRecallDelaySeconds)
            {
                RecallBall();
            }
        }

        GravityType ResolveGravityType()
        {
            ResolveManager();
            return gravityFieldManager != null ? gravityFieldManager.CurrentGravityType : GravityType.Earth;
        }

        void ResolveManager()
        {
            if (gravityFieldManager == null)
            {
                gravityFieldManager = FindFirstObjectByType<GravityFieldManager>();
            }
        }

        Transform ResolveRestPoint()
        {
            if (ballTrayPoint != null)
            {
                return ballTrayPoint;
            }

            if (traySocket != null && traySocket.attachTransform != null)
            {
                return traySocket.attachTransform;
            }

            return null;
        }

        void HandleGravityChanged(GravityType type, float acceleration)
        {
            m_InFreeFlight = false;
            ApplyTrailColor(type);
        }

        void ApplyTrailColor(GravityType type)
        {
            if (ballTrail == null)
            {
                return;
            }

            var color = GravityPresets.GetConsoleColor(type);
            ballTrail.startColor = color;
            ballTrail.endColor = new Color(color.r, color.g, color.b, 0f);
        }

        void ClearTrail()
        {
            if (ballTrail != null)
            {
                ballTrail.Clear();
            }
        }
    }
}
