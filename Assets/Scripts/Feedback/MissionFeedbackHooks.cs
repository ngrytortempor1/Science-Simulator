using PlanetSurvival.Core.Interaction;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// 既存 Core / WaterPurification のファイルを編集せずに、ハプティクス・材質別 SE・
    /// 溜め／バウンス演出（設計 3-2）をインタラクティブへ接続する結線コンポーネント。
    /// SceneBuilder が各インタラクティブへ AddComponent し、同一 GameObject 上の
    /// <see cref="PressableVRButton"/> / <see cref="XRBaseInteractable"/> を自動解決して購読する。
    /// </summary>
    public class MissionFeedbackHooks : MonoBehaviour
    {
        [Header("材質（設計 3-2 の材質別ピック音）")]
        [SerializeField] SurfaceMaterialType surfaceMaterial = SurfaceMaterialType.Plastic;

        [Header("購読する操作")]
        [SerializeField] bool hookHover = true;
        [SerializeField] bool hookGrab = true;
        [SerializeField] bool hookPress = true;

        [Header("ボタン押下の上書き（0 以下なら設計 3-2 の値 0.45 / 0.05）")]
        [SerializeField] bool playPressSound = true;
        [SerializeField] float pressAmplitude = 0f;
        [SerializeField] float pressDuration = 0f;

        [Header("溜め／バウンス演出の対象（未設定なら自分）")]
        [SerializeField] Transform juiceTarget = null;
        [SerializeField] bool useJuice = true;

        [Header("解決済み参照（任意・SceneBuilder が設定）")]
        [SerializeField] PressableVRButton pressableButton = null;
        [SerializeField] XRBaseInteractable interactable = null;

        bool m_Subscribed;

        void Awake()
        {
            ResolveReferences();
        }

        void OnEnable()
        {
            ResolveReferences();
            Subscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
        }

        void ResolveReferences()
        {
            // 重力台の球は半径も計測条件。吸着演出は子メッシュだけに適用し、親の物理形状を保つ。
            if (juiceTarget == null) juiceTarget = transform.Find("BallMesh");
            if (juiceTarget == null) juiceTarget = transform;

            if (pressableButton == null) pressableButton = GetComponentInChildren<PressableVRButton>(true);
            if (interactable == null) interactable = GetComponent<XRBaseInteractable>();
            if (interactable == null) interactable = GetComponentInChildren<XRBaseInteractable>(true);
        }

        void Subscribe()
        {
            if (m_Subscribed) return;
            m_Subscribed = true;

            if (hookPress && pressableButton != null) pressableButton.OnPressed += HandlePressed;

            if (interactable != null)
            {
                if (hookHover)
                {
                    interactable.hoverEntered.AddListener(HandleHoverEntered);
                    interactable.hoverExited.AddListener(HandleHoverExited);
                }

                if (hookGrab)
                {
                    interactable.selectEntered.AddListener(HandleSelectEntered);
                    interactable.selectExited.AddListener(HandleSelectExited);
                }
            }
        }

        void Unsubscribe()
        {
            if (!m_Subscribed) return;
            m_Subscribed = false;

            if (pressableButton != null) pressableButton.OnPressed -= HandlePressed;

            if (interactable != null)
            {
                interactable.hoverEntered.RemoveListener(HandleHoverEntered);
                interactable.hoverExited.RemoveListener(HandleHoverExited);
                interactable.selectEntered.RemoveListener(HandleSelectEntered);
                interactable.selectExited.RemoveListener(HandleSelectExited);
            }
        }

        // =====================================================================
        // イベントハンドラ
        // =====================================================================

        void HandleHoverEntered(HoverEnterEventArgs args)
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            var controller = HapticAudioFeedbackService.ResolveControllerFromInteractor(args.interactorObject);
            feedback.PlayInteractionCue(InteractionSoundType.Hover, surfaceMaterial, transform.position, controller);

            // 設計 3-2: スケール 1.0 → 1.03（0.08s）
            if (useJuice && juiceTarget != null) ObjectJuiceUtility.PlayBounce(juiceTarget, 1.03f, 1.0f, 0.08f);
        }

        void HandleHoverExited(HoverExitEventArgs args)
        {
            // ホバー解除は音・ハプティクスなし（設計 3-2 に該当行がないため）
        }

        void HandleSelectEntered(SelectEnterEventArgs args)
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            bool socketed = args.interactorObject is XRSocketInteractor;
            var controller = HapticAudioFeedbackService.ResolveControllerFromInteractor(args.interactorObject);

            if (socketed)
            {
                // 設計 3-2: Snap = 0.65 / 0.08s ＋ 溜め 0.90 → 弾み 1.12 → 1.0
                feedback.PlayInteractionCue(InteractionSoundType.Snap, surfaceMaterial, transform.position, controller);

                var audio = AudioPlaybackService.Instance;
                if (audio != null) audio.PlayOneShot(audio.SuccessChime, transform.position, 1.1f, 0.35f);

                if (useJuice && juiceTarget != null)
                    ObjectJuiceUtility.PlayOvershoot(juiceTarget, 0.90f, 1.12f, 0.08f);

                return;
            }

            // 設計 3-2: Grab = 0.25 / 0.04s ＋ 1.0 → 0.94 → 1.0（0.10s）
            feedback.PlayInteractionCue(InteractionSoundType.Grab, surfaceMaterial, transform.position, controller);

            if (useJuice && juiceTarget != null) ObjectJuiceUtility.PlayBounce(juiceTarget, 0.94f, 1.02f, 0.10f);
        }

        void HandleSelectExited(SelectExitEventArgs args)
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            var controller = HapticAudioFeedbackService.ResolveControllerFromInteractor(args.interactorObject);
            feedback.PlayInteractionCue(InteractionSoundType.Release, surfaceMaterial, transform.position, controller);
        }

        void HandlePressed()
        {
            var feedback = HapticAudioFeedbackService.Instance;
            if (feedback == null) return;

            var simple = interactable as XRSimpleInteractable;
            var controller = HapticAudioFeedbackService.ResolveControllerFromInteractable(simple);

            float amplitude = pressAmplitude > 0f ? pressAmplitude : HapticAudioFeedbackService.PressAmplitude;
            float duration = pressDuration > 0f ? pressDuration : HapticAudioFeedbackService.PressDuration;

            feedback.PlayHaptic(controller, amplitude, duration);

            // playPressSound = false のボタン（重力切替など）は SE を MissionVfxBridge 側で鳴らす。
            if (!playPressSound) return;

            feedback.PlayMaterialSound(surfaceMaterial, InteractionSoundType.Press, transform.position);
        }
    }
}
