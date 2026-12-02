using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Interaction;
using PlanetSurvival.Core.Mission;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// 設計 3-3 末尾の「Result 状態での任意ボーナス飲水」。純水ビーカーを口元へ近づけて傾けると
    /// 飲水演出（SE・ハプティクス・液面減少・バッジ表示）を再生する。進行条件ではないため、
    /// 飲まなくても「解説へ」で先へ進める。
    /// </summary>
    public class DrinkableWaterInteractable : MonoBehaviour
    {
        /// <summary>飲水判定の距離（設計 3-3: 0.25m 未満）。</summary>
        public const float DrinkDistanceMeters = 0.25f;

        /// <summary>飲水判定の傾き（設計 3-3: 35° 超）。</summary>
        public const float DrinkTiltDegrees = 35f;

        /// <summary>飲水判定の継続時間（設計 3-3: 0.3 秒）。</summary>
        public const float DrinkHoldSeconds = 0.3f;

        /// <summary>1 回の飲水で減る水量（正規化）。</summary>
        public const float SipAmount = 0.12f;

        /// <summary>飲水ハプティクスの振幅（設計 3-3: 0.25 / 0.08s × 3 回）。</summary>
        public const float DrinkHapticAmplitude = 0.25f;

        /// <summary>飲水ハプティクスの 1 パルス秒数。</summary>
        public const float DrinkHapticDuration = 0.08f;

        /// <summary>飲水ハプティクスのパルス回数。</summary>
        public const int DrinkHapticPulses = 3;

        /// <summary>バッジ表示文言（設計 3-3）。</summary>
        public const string BonusBadgeText = "おいしい！水分補給完了！";

        [Header("対象")]
        [SerializeField] XRGrabInteractable grabInteractable = null;
        [SerializeField] Transform beakerMouth = null;
        [SerializeField] WaterContainerState container = null;
        [SerializeField] Camera targetCamera = null;
        [SerializeField] MissionManager missionManager = null;

        [Header("判定")]
        [Tooltip("true なら Result 状態中のみ飲水できる（設計 3-3）")]
        [SerializeField] bool requireResultState = true;
        [SerializeField] float drinkDistance = DrinkDistanceMeters;
        [SerializeField] float drinkTiltDegrees = DrinkTiltDegrees;
        [SerializeField] float holdSeconds = DrinkHoldSeconds;

        [Header("演出")]
        [SerializeField] ParticleSystem pourParticles = null;
        [SerializeField] GameObject bonusBadgeRoot = null;
        [SerializeField] TMP_Text bonusBadgeText = null;
        [SerializeField] Light badgeLight = null;

        float m_HoldTimer;
        bool m_HasDrunk;

        /// <summary>このビーカーで飲水済みか。</summary>
        public bool HasDrunk => m_HasDrunk;

        void Awake()
        {
            ResolveReferences();
        }

        void OnEnable()
        {
            ResolveReferences();
            SetBadgeVisible(false);
        }

        void Update()
        {
            if (m_HasDrunk) return;
            if (!IsDrinkableState()) return;
            if (!IsGrabbed()) return;
            if (container != null && container.waterAmount <= 0.01f) return;
            if (!IsNearMouth() || !IsTilted())
            {
                m_HoldTimer = 0f;
                return;
            }

            m_HoldTimer += Time.deltaTime;
            if (m_HoldTimer < Mathf.Max(0.01f, holdSeconds)) return;

            Drink();
        }

        /// <summary>
        /// 飲水状態を初期化する（ミッションリセット用）。
        /// </summary>
        public void ResetDrink()
        {
            m_HoldTimer = 0f;
            m_HasDrunk = false;
            SetBadgeVisible(false);
        }

        void Drink()
        {
            m_HasDrunk = true;
            m_HoldTimer = 0f;

            Vector3 position = beakerMouth != null ? beakerMouth.position : transform.position;
            var audio = AudioPlaybackService.Instance;
            if (audio != null) audio.PlayOneShot(audio.Drink, position, 1f, 0.9f);

            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback != null)
            {
                feedback.PlayBothHandsPulse(DrinkHapticAmplitude, DrinkHapticDuration, DrinkHapticPulses, 0.12f);
            }

            if (container != null) container.RemoveWater(SipAmount);

            if (pourParticles != null)
            {
                pourParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            SetBadgeVisible(true);
        }

        bool IsDrinkableState()
        {
            if (!requireResultState) return true;
            if (missionManager == null) return true;

            return missionManager.CurrentState == MissionState.Result;
        }

        bool IsGrabbed()
        {
            return grabInteractable != null && grabInteractable.isSelected;
        }

        bool IsNearMouth()
        {
            Camera camera = targetCamera != null ? targetCamera : Camera.main;
            if (camera == null) return false;

            Vector3 mouthPosition = beakerMouth != null ? beakerMouth.position : transform.position;
            return Vector3.Distance(mouthPosition, camera.transform.position) < Mathf.Max(0f, drinkDistance);
        }

        bool IsTilted()
        {
            float angle = Vector3.Angle(transform.up, Vector3.up);
            return angle > drinkTiltDegrees;
        }

        void SetBadgeVisible(bool visible)
        {
            if (bonusBadgeRoot != null) bonusBadgeRoot.SetActive(visible);
            if (bonusBadgeText != null && visible) bonusBadgeText.text = BonusBadgeText;
            if (badgeLight != null) badgeLight.enabled = visible;
        }

        void ResolveReferences()
        {
            if (grabInteractable == null) grabInteractable = GetComponent<XRGrabInteractable>();
            if (container == null) container = GetComponent<WaterContainerState>();
            if (beakerMouth == null)
            {
                var mouth = transform.Find("WaterReceiver");
                beakerMouth = mouth != null ? mouth : transform;
            }

            if (missionManager == null) missionManager = FindFirstObjectByType<MissionManager>();
        }
    }
}
