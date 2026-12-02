using System.Collections;
using System.Collections.Generic;
using PlanetSurvival.Core.UI;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.XR.Management;

namespace PlanetSurvival.Core.Interaction
{
    /// <summary>
    /// デスクトップ確認用ビルド向けの簡易操作（マウス＋キーボード）。
    /// XR が初期化されなかった場合にだけ有効化され、VR ビルドでは一切動作しない。
    /// 操作：WASD 移動／マウス視点／左クリックで照準先をつかむ・押す／もう一度クリックで離す。
    /// </summary>
    public class DesktopTestController : MonoBehaviour
    {
        const float k_LookSensitivity = 0.15f;
        const float k_PitchLimit = 80f;
        const float k_WalkSpeed = 2.0f;
        const float k_DashSpeed = 4.0f;
        const float k_InteractDistance = 3.0f;
        const string k_HelpText =
            "WASD: 移動 / マウス: 視点 / 左クリック: つかむ・押す / もう一度クリック: はなす / Shift: ダッシュ / 1・2・3: コンソール前・作業台前・資材前へ移動 / G・H・J: 布・砂・小石をつかむ / F: ソケットへ入れる / Esc: マウスを離す";

        XROrigin origin;
        Transform cameraOffset;
        Camera mainCamera;
        EventSystem eventSystem;
        XRInteractionManager interactionManager;
        DesktopHandInteractor handInteractor;
        GraphicRaycaster consoleRaycaster;
        TMP_Text hoverLabel;

        bool desktopActive;
        bool cursorLocked;
        float yaw;
        float pitch;
        IXRSelectInteractable heldInteractable;
        string heldName = string.Empty;

        void Start()
        {
#if UNITY_EDITOR
            enabled = false;
            return;
#else
            StartCoroutine(WaitAndInit());
#endif
        }

        // XR ローダーの初期化（XRGeneralSettings の Start）より後に判定するための遅延初期化
        IEnumerator WaitAndInit()
        {
            yield return new WaitForSeconds(0.5f);

            bool xrReady = XRSettings.enabled;
            if (!xrReady)
            {
                XRGeneralSettings settings = XRGeneralSettings.Instance;
                if (settings != null && settings.Manager != null && settings.Manager.activeLoader != null)
                    xrReady = true;
            }

            if (xrReady)
            {
                enabled = false;
                yield break;
            }

            InitDesktop();
        }

        void InitDesktop()
        {
            origin = GetComponent<XROrigin>();
            if (origin == null) origin = GetComponentInChildren<XROrigin>(true);
            if (origin == null || origin.Camera == null)
            {
                Debug.LogWarning("[DesktopTest] XROrigin / Camera が見つからないため無効化します。");
                enabled = false;
                return;
            }

            mainCamera = origin.Camera;
            cameraOffset = origin.CameraFloorOffsetObject != null
                ? origin.CameraFloorOffsetObject.transform
                : null;

            yaw = cameraOffset != null ? cameraOffset.localEulerAngles.y : 0f;
            float startPitch = mainCamera.transform.localEulerAngles.x;
            pitch = startPitch > 180f ? startPitch - 360f : startPitch;

            // トラッキング・移動系プロバイダを止める（型名判定で InputSystem 版／XRI 版の両対応）
            foreach (Component component in GetComponentsInChildren<Component>(true))
            {
                if (component is Behaviour behaviour)
                {
                    string typeName = component.GetType().Name;
                    if (typeName == "TrackedPoseDriver" ||
                        typeName == "TeleportationProvider" ||
                        typeName == "SnapTurnProvider")
                    {
                        behaviour.enabled = false;
                    }
                }
            }

            // VR コントローラのモデルは消す
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                if (child.name == "Left Controller" || child.name == "Right Controller")
                    child.gameObject.SetActive(false);
            }

            interactionManager = FindFirstObjectByType<XRInteractionManager>();

            // コンソール UI をマウス／照準クリック対応にする
            MissionConsoleUI consoleUi = FindFirstObjectByType<MissionConsoleUI>();
            if (consoleUi != null)
            {
                Canvas canvas = consoleUi.GetComponentInChildren<Canvas>(true);
                if (canvas != null)
                {
                    canvas.worldCamera = mainCamera;
                    TrackedDeviceGraphicRaycaster tracked = canvas.GetComponent<TrackedDeviceGraphicRaycaster>();
                    if (tracked != null) tracked.enabled = false;
                    consoleRaycaster = canvas.GetComponent<GraphicRaycaster>();
                    if (consoleRaycaster == null)
                        consoleRaycaster = canvas.gameObject.AddComponent<GraphicRaycaster>();
                }
            }

            eventSystem = FindFirstObjectByType<EventSystem>();
            if (eventSystem != null)
            {
                XRUIInputModule xrModule = eventSystem.GetComponent<XRUIInputModule>();
                if (xrModule != null) xrModule.enabled = false;
                if (eventSystem.GetComponent<InputSystemUIInputModule>() == null)
                    eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
            }

            // 照準でつかむためのハンド・インタラクター（カメラの子、右下に保持）
            var handObject = new GameObject("DesktopHand");
            handObject.SetActive(false);
            handObject.transform.SetParent(mainCamera.transform, false);
            handObject.transform.localPosition = new Vector3(0.22f, -0.18f, 0.55f);
            handObject.transform.localRotation = Quaternion.identity;
            handInteractor = handObject.AddComponent<DesktopHandInteractor>();
            handInteractor.interactionManager = interactionManager;
            handInteractor.attachTransform = handObject.transform;
            handObject.SetActive(true);

            BuildOverlay();

            desktopActive = true;
            Debug.Log("[DesktopTest] デスクトップ操作モードで起動しました。");
        }

        void BuildOverlay()
        {
            var overlayObject = new GameObject("DesktopTestOverlay", typeof(RectTransform), typeof(Canvas));
            overlayObject.transform.SetParent(null);
            Canvas overlayCanvas = overlayObject.GetComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 999;

            var dotObject = new GameObject("Crosshair", typeof(RectTransform), typeof(Image));
            dotObject.transform.SetParent(overlayObject.transform, false);
            RectTransform dotRect = dotObject.GetComponent<RectTransform>();
            dotRect.anchorMin = new Vector2(0.5f, 0.5f);
            dotRect.anchorMax = new Vector2(0.5f, 0.5f);
            dotRect.pivot = new Vector2(0.5f, 0.5f);
            dotRect.sizeDelta = new Vector2(8f, 8f);
            dotRect.anchoredPosition = Vector2.zero;
            dotObject.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.9f);

            hoverLabel = CreateOverlayText(overlayObject.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, -30f),
                new Vector2(600f, 30f), 20f, TextAlignmentOptions.Center);

            TMP_Text help = CreateOverlayText(overlayObject.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -12f),
                new Vector2(1400f, 30f), 16f, TextAlignmentOptions.TopLeft);
            help.text = k_HelpText;
        }

        static TMP_Text CreateOverlayText(Transform parent, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions alignment)
        {
            var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(parent, false);
            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null) text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = Color.white;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            return text;
        }

        void Update()
        {
            if (!desktopActive) return;

            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;
            if (mouse == null || keyboard == null) return;

            if (cursorLocked && Cursor.lockState != CursorLockMode.Locked)
                cursorLocked = false;

            if (keyboard.escapeKey.wasPressedThisFrame && cursorLocked)
            {
                Cursor.lockState = CursorLockMode.None;
                cursorLocked = false;
            }

            bool clicked = mouse.leftButton.wasPressedThisFrame;

            if (!cursorLocked)
            {
                if (clicked)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    cursorLocked = true;
                }
                return;
            }

            // 視点
            Vector2 delta = mouse.delta.ReadValue();
            // フォーカス復帰時などに発生する異常な大デルタ（カーソル再センタリング等）は
            // 視点が吹き飛ぶので 1 フレーム分を制限する
            delta.x = Mathf.Clamp(delta.x, -120f, 120f);
            delta.y = Mathf.Clamp(delta.y, -120f, 120f);
            yaw += delta.x * k_LookSensitivity;
            pitch = Mathf.Clamp(pitch - delta.y * k_LookSensitivity, -k_PitchLimit, k_PitchLimit);
            if (cameraOffset != null) cameraOffset.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (mainCamera != null) mainCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);

            // 移動（XZ 平面のみ）
            Vector3 move = Vector3.zero;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move += Vector3.forward;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move += Vector3.back;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move += Vector3.left;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move += Vector3.right;
            if (move.sqrMagnitude > 0f)
            {
                float speed = (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
                    ? k_DashSpeed
                    : k_WalkSpeed;
                Vector3 world = Quaternion.Euler(0f, yaw, 0f) * move.normalized;
                transform.position += world * (speed * Time.deltaTime);
            }

            // テスト・確認用の近道移動（各ステーションの正面へ瞬間移動する）
            if (keyboard.digit1Key.wasPressedThisFrame) TeleportTo(new Vector3(0f, 0.01f, 0f), 0f, 5f);
            else if (keyboard.digit2Key.wasPressedThisFrame) TeleportTo(new Vector3(2.4f, 0.01f, -0.85f), 0f, 30f);
            else if (keyboard.digit3Key.wasPressedThisFrame) TeleportTo(new Vector3(-4.5f, 0.01f, 5.6f), 0f, 20f);

            // テスト支援：照準合わせなしで対象を直接つかむ／ソケットへ入れる
            // （選択・装着の判定そのものは通常の XR Interaction 経路を通る）
            if (keyboard.gKey.wasPressedThisFrame) GrabByName("Cloth");
            else if (keyboard.hKey.wasPressedThisFrame) GrabByName("Sand");
            else if (keyboard.jKey.wasPressedThisFrame) GrabByName("Gravel");
            else if (keyboard.fKey.wasPressedThisFrame) InsertIntoNearestSocket();

            UpdateHoverAndClick(clicked);
        }

        void TeleportTo(Vector3 position, float newYaw, float newPitch)
        {
            transform.position = position;
            yaw = newYaw;
            pitch = newPitch;
            if (cameraOffset != null) cameraOffset.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (mainCamera != null) mainCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        void GrabByName(string namePart)
        {
            if (heldInteractable != null || interactionManager == null || mainCamera == null) return;
            foreach (XRGrabInteractable grab in FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None))
            {
                if (!grab.gameObject.name.Contains(namePart)) continue;
                if (Vector3.Distance(mainCamera.transform.position, grab.transform.position) > 4.5f) continue;
                var select = (IXRSelectInteractable)grab;
                if (select.isSelected)
                {
                    var current = new List<IXRSelectInteractor>(select.interactorsSelecting);
                    foreach (IXRSelectInteractor selector in current)
                        interactionManager.SelectExit(selector, select);
                }
                interactionManager.SelectEnter(handInteractor, select);
                if (select.isSelected)
                {
                    heldInteractable = select;
                    heldName = grab.gameObject.name;
                }
                return;
            }
        }

        void InsertIntoNearestSocket()
        {
            if (heldInteractable == null || interactionManager == null) return;
            var select = heldInteractable;
            Vector3 itemPos = select.transform.position;

            // 候補ソケットを距離順に集める（同一ソケットの重複コライダは除く）
            var candidates = new List<KeyValuePair<float, XRSocketInteractor>>();
            foreach (Collider col in Physics.OverlapSphere(itemPos, 1.6f))
            {
                var socket = col.GetComponentInParent<XRSocketInteractor>();
                if (socket == null) continue;
                float d = Vector3.Distance(socket.transform.position, itemPos);
                bool dup = false;
                foreach (var kv in candidates) if (kv.Value == socket) { dup = true; break; }
                if (!dup) candidates.Add(new KeyValuePair<float, XRSocketInteractor>(d, socket));
            }
            candidates.Sort((a, b) => a.Key.CompareTo(b.Key));

            // XRGrabInteractable は SelectMode.Single のため、手が選択中の間は
            // ソケットの CanSelect が常に false になる。先に手の選択を解除してから
            // 候補を距離順に試し、全滅なら握り直して保持を継続する（落とさない）。
            string itemName = heldName;
            interactionManager.SelectExit(handInteractor, select);
            heldInteractable = null;
            heldName = string.Empty;
            foreach (var kv in candidates)
            {
                var socket = kv.Value;
                bool can = socket.CanSelect(select);
                Debug.Log("[DesktopTest] 装着試行: item=" + itemName + " socket=" + socket.gameObject.name +
                          " dist=" + kv.Key.ToString("F2") + " canSelect=" + can);
                if (!can) continue;
                interactionManager.SelectEnter((IXRSelectInteractor)socket, select);
                Debug.Log("[DesktopTest] 装着結果: socket=" + socket.gameObject.name +
                          " selected=" + select.isSelected);
                if (select.isSelected) return;
            }
            interactionManager.SelectEnter(handInteractor, select);
            if (select.isSelected)
            {
                heldInteractable = select;
                heldName = itemName;
            }
            Debug.Log("[DesktopTest] 装着失敗: 受け入れ可能なソケットなし（握り直して保持継続） item=" +
                      itemName + " candidates=" + candidates.Count);
        }

        void UpdateHoverAndClick(bool clicked)
        {
            // 1) コンソール UI（画面中央の照準でボタンを押す）
            if (consoleRaycaster != null && eventSystem != null)
            {
                var data = new PointerEventData(eventSystem)
                {
                    position = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)
                };
                var results = new List<RaycastResult>();
                consoleRaycaster.Raycast(data, results);
                if (results.Count > 0)
                {
                    Button button = results[0].gameObject.GetComponentInParent<Button>();
                    if (hoverLabel != null)
                        hoverLabel.text = button != null ? button.gameObject.name : string.Empty;
                    if (clicked && button != null) button.onClick.Invoke();
                    return;
                }
            }

            // 2) 保持中はクリックで離すだけ
            if (heldInteractable != null)
            {
                if (hoverLabel != null) hoverLabel.text = heldName;
                if (clicked)
                {
                    interactionManager.SelectExit(handInteractor, heldInteractable);
                    heldInteractable = null;
                    heldName = string.Empty;
                }
                return;
            }

            // 3) ワールドのインタラクタブル
            XRBaseInteractable target = null;
            if (mainCamera != null)
            {
                var ray = new Ray(mainCamera.transform.position, mainCamera.transform.forward);
                if (Physics.Raycast(ray, out RaycastHit hit, k_InteractDistance))
                    target = hit.collider.GetComponentInParent<XRBaseInteractable>();
            }

            if (hoverLabel != null)
                hoverLabel.text = target != null ? target.gameObject.name : string.Empty;

            if (!clicked || target == null || interactionManager == null) return;

            if (target is XRGrabInteractable grab)
            {
                var select = (IXRSelectInteractable)grab;
                // ソケット等に選択されている場合は先に外してから握る
                if (select.isSelected)
                {
                    var current = new List<IXRSelectInteractor>(select.interactorsSelecting);
                    foreach (IXRSelectInteractor selector in current)
                        interactionManager.SelectExit(selector, select);
                }
                interactionManager.SelectEnter(handInteractor, select);
                if (select.isSelected)
                {
                    heldInteractable = select;
                    heldName = grab.gameObject.name;
                }
            }
            else if (target is XRSimpleInteractable simple)
            {
                StartCoroutine(PulseSelect(simple));
            }
        }

        IEnumerator PulseSelect(XRSimpleInteractable simple)
        {
            var select = (IXRSelectInteractable)simple;
            interactionManager.SelectEnter(handInteractor, select);
            yield return null;
            if (select.isSelected) interactionManager.SelectExit(handInteractor, select);
        }
    }

    /// <summary>
    /// DesktopTestController が照準レイから直接 SelectEnter / SelectExit するための最小インタラクター。
    /// </summary>
    sealed class DesktopHandInteractor : XRBaseInteractor
    {
        public override bool CanHover(IXRHoverInteractable interactable) => true;

        public override bool CanSelect(IXRSelectInteractable interactable) => true;

        public override void GetValidTargets(List<IXRInteractable> targets)
        {
            targets.Clear();
        }
    }
}
