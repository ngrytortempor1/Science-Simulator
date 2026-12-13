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
            "WASD 移動 / Shift ダッシュ / マウス 視点 / 左クリック つかむ・離す・押す / Esc カーソル / Enter 決定\n" +
            "1 拠点 / 2 水 / 3 資材 / 4 重力 / F 取り付け / M 振り子の重り / N ボールを持つ・投げる\n" +
            "G・H・J 布・砂・小石 / B 泥水 / K フラスコ / L ろ過ビーカー / R 注ぐ / P 受け口 / T 蒸留";

        // ---- 注水検証支援（R / P / 診断ログ）の定数 ----
        // 保持物の実効傾きの目標角。110° > 注水閾値 55°（PourableContainer は
        // Vector3.Dot(transform.up, Vector3.up) < cos(55°)=0.574 で注水と判定する）。
        const float k_PourPoseTiltDeg = 110f;
        // P キーで合わせる「受け口の真上」の高さ（許容は真上 0〜0.60m）。
        const float k_PourHoverHeight = 0.35f;
        // WaterReceiver_Top が見つからないときのフォールバック座標（コード側の定義から検算した値）。
        static readonly Vector3 k_WaterReceiverTopFallback = new Vector3(2.4f, 1.26f, -0.3f);
        const string k_WaterReceiverTopName = "WaterReceiver_Top";
        const string k_ReceivingBeakerName = "Beaker_Filtration";
        // 診断ログの出力間隔（Time.time ベース）。
        const float k_PourDiagInterval = 1.0f;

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

        // 注水検証支援用の状態
        Transform handTransform;                 // ハンド（カメラの子）の Transform。R の姿勢適用先
        bool pourPoseActive;                     // R の注水姿勢が ON か
        Transform pourAlignTarget;               // P で選んだ整列先 receiver の Transform
        IXRSelectInteractable pourAlignHeld;     // P を押した時点の保持物（別物に持ち替えたら整列保持しない）
        float nextPourDiagTime;                  // [PourDiag] の次回出力時刻（Time.time）
        Transform cachedWaterReceiverTop;        // WaterReceiver_Top のキャッシュ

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
                        typeName == "SnapTurnProvider" ||
                        typeName == "ContinuousMoveProvider" ||
                        typeName == "DynamicMoveProvider" ||
                        typeName == "ContinuousTurnProvider" ||
                        typeName == "GravityProvider" ||
                        typeName == "ControllerInputActionManager")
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

            // R の注水姿勢はこのハンド（カメラの子）の localRotation を操作して作る
            handTransform = handObject.transform;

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
                new Vector2(1060f, 74f), 16f, TextAlignmentOptions.TopLeft);
            RectTransform helpRect = help.rectTransform;
            helpRect.anchorMax = new Vector2(1, 1);
            helpRect.sizeDelta = new Vector2(-24, 74);
            help.enableAutoSizing = true;
            help.fontSizeMin = 10;
            help.fontSizeMax = 16;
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
            else if (keyboard.digit4Key.wasPressedThisFrame)
            {
                var station = GameObject.Find("GravityStation");
                if (station != null)
                    TeleportTo(station.transform.TransformPoint(new Vector3(-0.3f, 0, 1.2f)),
                        station.transform.eulerAngles.y + 180, 14f);
            }

            // テスト支援：照準合わせなしで対象を直接つかむ／ソケットへ入れる
            // （選択・装着の判定そのものは通常の XR Interaction 経路を通る）
            if (keyboard.gKey.wasPressedThisFrame) GrabByName("Cloth");
            else if (keyboard.hKey.wasPressedThisFrame) GrabByName("Sand");
            else if (keyboard.jKey.wasPressedThisFrame) GrabByName("Gravel");
            else if (keyboard.bKey.wasPressedThisFrame) GrabByName("MuddyWaterBottle");
            else if (keyboard.kKey.wasPressedThisFrame) GrabByName("DistillationFlask");
            else if (keyboard.lKey.wasPressedThisFrame) GrabByName("Beaker_Filtration");
            else if (keyboard.mKey.wasPressedThisFrame) GrabByName("PendulumWeight");
            else if (keyboard.nKey.wasPressedThisFrame) HoldOrTossBall();
            else if (keyboard.fKey.wasPressedThisFrame) InsertIntoNearestSocket();
            else if (keyboard.rKey.wasPressedThisFrame) TogglePourPose();
            else if (keyboard.pKey.wasPressedThisFrame) AlignPourOriginToReceiver();
            else if (keyboard.enterKey.wasPressedThisFrame) InvokePrimaryButton();
            else if (keyboard.tKey.wasPressedThisFrame) PressPowerButton();

            UpdateHoverAndClick(clicked);

            // 注水検証支援：R 姿勢の毎フレーム適用・保持解除時の自動 OFF・[PourDiag] の定期出力
            UpdatePourPoseAndDiag();
        }

        void TeleportTo(Vector3 position, float newYaw, float newPitch)
        {
            transform.position = position;
            yaw = newYaw;
            pitch = newPitch;
            if (cameraOffset != null) cameraOffset.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (mainCamera != null) mainCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        /// <summary>
        /// Enter：シーン内の MissionConsoleUI の primaryButton を、現在割り当たっている
        /// onClick リスナーのまま発火する（開始時は ConfirmStartMission に至る正規経路）。
        /// </summary>
        void InvokePrimaryButton()
        {
            MissionConsoleUI consoleUi = FindFirstObjectByType<MissionConsoleUI>();
            if (consoleUi == null)
            {
                Debug.LogWarning("[DesktopTest] MissionConsoleUI が見つからないため、開始キーは無効です。");
                return;
            }

            consoleUi.InvokePrimaryButton();
            Debug.Log("[DesktopTest] 開始キー: PrimaryButton を Invoke しました");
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

        // マウスを勢いよく振れない場合も、視線の方向に一定の速さで投げて比べられる。
        // リング判定・重力・自動復帰は VR と同じ。ボール以外やリセット済みの選択には作用しない。
        void HoldOrTossBall()
        {
            if (heldInteractable == null)
            {
                GrabByName("ThrowBall");
                return;
            }
            if (heldName != "ThrowBall" || mainCamera == null || interactionManager == null ||
                !(heldInteractable is XRGrabInteractable grab) || !grab.IsSelected(handInteractor)) return;
            var body = grab.GetComponent<Rigidbody>();
            if (body == null) return;

            bool restoreThrow = grab.throwOnDetach;
            grab.throwOnDetach = false;
            interactionManager.SelectExit(handInteractor, heldInteractable);
            heldInteractable = null;
            heldName = string.Empty;
            if (!body.isKinematic && !grab.isSelected)
            {
                body.linearVelocity = mainCamera.transform.forward * 5.5f;
                body.angularVelocity = Vector3.zero;
            }
            if (restoreThrow) StartCoroutine(RestoreThrowAfterDetach(grab));
        }

        static IEnumerator RestoreThrowAfterDetach(XRGrabInteractable ball)
        {
            // XRGrabInteractable.Detach は同じフレームの LateUpdate で実行される。
            yield return null;
            if (ball != null) ball.throwOnDetach = true;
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
                // XRI の選択フィルター（重力実験台の器具違いなど）も通常の手操作と同じく通す。
                bool can = interactionManager.IsSelectPossible(socket, select);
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

        /// <summary>
        /// T: 蒸留装置の電源ボタンを XR Interaction 経路で押す。
        /// マウス照準のクリックでは小さいボタンに当たらないため、コンソール開始（Enter）や
        /// ソケット装着（F）と同じく、対象のインタラクタブルをハンドで直接 Select する。
        /// 発火経路は実プレイと同一（selectEntered → PressableVRButton.OnPressed →
        /// HeaterPlateController.OnPowerButtonPressed → DistillationUnit.TryStartDistillation）。
        /// </summary>
        void PressPowerButton()
        {
            if (interactionManager == null || handInteractor == null)
            {
                Debug.LogWarning("[DesktopTest] T: InteractionManager / ハンドが無いため電源ボタンを押せません。");
                return;
            }

            if (heldInteractable != null)
            {
                Debug.LogWarning("[DesktopTest] T: 保持中のため電源ボタンを押しません（先に離してください）。");
                return;
            }

            PressableVRButton target = null;
            foreach (PressableVRButton candidate in FindObjectsByType<PressableVRButton>(FindObjectsSortMode.None))
            {
                if (candidate == null) continue;
                Transform node = candidate.transform;
                bool underDistillation = false;
                while (node != null)
                {
                    if (node.name == "DistillationUnit") { underDistillation = true; break; }
                    node = node.parent;
                }
                if (underDistillation) { target = candidate; break; }
            }

            if (target == null)
            {
                Debug.LogWarning("[DesktopTest] T: 蒸留装置の電源ボタンが見つかりません。");
                return;
            }

            var simple = target.GetComponent<XRSimpleInteractable>();
            if (simple == null)
            {
                Debug.LogWarning("[DesktopTest] T: 電源ボタンに XRSimpleInteractable がありません。");
                return;
            }

            Debug.Log("[DesktopTest] T: 電源ボタンを押します: " + target.gameObject.name);
            StartCoroutine(PressButtonRoutine(simple));
        }

        IEnumerator PressButtonRoutine(XRSimpleInteractable simple)
        {
            var select = (IXRSelectInteractable)simple;
            interactionManager.SelectEnter(handInteractor, select);
            Debug.Log("[DesktopTest] T: SelectEnter 完了 selected=" + select.isSelected);
            yield return new WaitForSeconds(0.4f);
            if (select.isSelected)
                interactionManager.SelectExit(handInteractor, select);
            Debug.Log("[DesktopTest] T: SelectExit 完了");
        }

        // =====================================================================
        // 注水検証支援（R: 注水姿勢 / P: 受け口の真上へ移動 / [PourDiag]: 診断ログ）
        // 通常の XR Interaction 経路（Select 中のインタラクタブルが attachTransform に追従する仕組み）
        // だけを使い、保持物の Transform や PourableContainer には一切介入しない。
        // =====================================================================

        /// <summary>R: 保持中に注水姿勢（実効傾き 110°）を ON/OFF トグルする。</summary>
        void TogglePourPose()
        {
            if (heldInteractable == null)
            {
                Debug.Log("[DesktopTest] R: 保持していないため注水姿勢は切り替えません。");
                return;
            }

            pourPoseActive = !pourPoseActive;
            ApplyPourPose();
            Debug.Log("[DesktopTest] 注水姿勢: " + (pourPoseActive ? "ON" : "OFF") +
                      " 対象=" + heldName + " pitch=" + pitch.ToString("F1"));
        }

        /// <summary>
        /// R の姿勢をハンドへ適用する。ON 中は毎フレーム pitch 補正して適用し、OFF／非保持なら identity。
        /// </summary>
        void ApplyPourPose()
        {
            if (handTransform == null) return;

            if (!pourPoseActive || heldInteractable == null)
            {
                handTransform.localRotation = Quaternion.identity;
                return;
            }

            // ハンドはカメラ（pitch で X 回転する）の子なので、local X をそのまま 110° にすると
            // 実効傾きが pitch 分ずれる。カメラと同じ X 軸で打ち消すため local X = 110° − pitch とする
            // （yaw はカメラ側の Y 回転、回転軸は X のみなので yaw 方向は変えない）。
            // これで保持物の up と鉛直のなす角（実効傾き）はカメラの pitch に依らず約 110° になる。
            // 実効傾き 110° > 注水閾値 55°（PourableContainer: Dot(up, Vector3.up) < cos55° = 0.574 で注水）。
            handTransform.localRotation = Quaternion.Euler(k_PourPoseTiltDeg - pitch, 0f, 0f);
        }

        /// <summary>
        /// R 姿勢の毎フレーム適用と保持解除時の自動 OFF、および [PourDiag] の 1 秒間隔出力。
        /// </summary>
        void UpdatePourPoseAndDiag()
        {
            if (heldInteractable == null)
            {
                if (pourPoseActive)
                {
                    pourPoseActive = false;
                    Debug.Log("[DesktopTest] 注水姿勢: OFF（保持解除）");
                }
                pourAlignTarget = null;
                pourAlignHeld = null;
                ApplyPourPose();          // identity に戻す
                nextPourDiagTime = 0f;    // 次に保持したら即座に 1 行出す
                return;
            }

            ApplyPourPose();
            if (pourPoseActive) MaintainPourAlignment();

            if (Time.time >= nextPourDiagTime)
            {
                nextPourDiagTime = Time.time + k_PourDiagInterval;
                LogPourDiag();
            }
        }

        /// <summary>
        /// P の整列先 receiver を決める。ろ過ビーカー保持時は蒸留フラスコの口、
        /// それ以外はろ過装置の WaterReceiver_Top。
        /// </summary>
        Transform ResolvePourTargetReceiver()
        {
            if (!string.IsNullOrEmpty(heldName) && heldName.Contains("Beaker"))
            {
                GameObject flask = GameObject.Find("DistillationFlask");
                if (flask != null)
                {
                    Transform flaskReceiver = flask.transform.Find("WaterReceiver");
                    if (flaskReceiver != null) return flaskReceiver;
                }
            }
            return FindWaterReceiverTop();
        }

        /// <summary>P: 保持物の注ぎ口が受け口の真上 0.35m に来るようリグごと移動する。</summary>
        void AlignPourOriginToReceiver()
        {
            if (heldInteractable == null)
            {
                Debug.Log("[DesktopTest] P: 保持していないため位置調整は行いません。");
                return;
            }

            Transform held = heldInteractable.transform;
            Transform pourOrigin = FindPourOrigin(held);
            if (pourOrigin == null)
            {
                Debug.LogWarning("[DesktopTest] P: 注ぎ口（PourOrigin）が解決できないため位置調整を中止します。");
                return;
            }

            pourAlignTarget = ResolvePourTargetReceiver();
            pourAlignHeld = heldInteractable;
            Vector3 receiverPosition = pourAlignTarget != null
                ? pourAlignTarget.position
                : ResolveWaterReceiverTopPosition();
            Vector3 target = receiverPosition + new Vector3(0f, k_PourHoverHeight, 0f);

            // 保持物はカメラ子ハンドに追従するので、リグを差分だけ動かせば PourOrigin は目標点へ一致する。
            Vector3 before = pourOrigin.position;
            Vector3 offset = before - target;
            transform.position -= offset;

            Debug.Log("[DesktopTest] P: リグ移動 移動量=" + FormatVector(-offset) +
                      " 移動前 PourOrigin=" + FormatVector(before) +
                      " 目標（受け口の真上0.35m）=" + FormatVector(target) +
                      " 受け口=" + FormatVector(receiverPosition));

            // 保持物の位置はオブジェクト自身の Update（ハンド追従）で更新されるため、
            // 移動後の実測は 1 フレーム後に取る。
            StartCoroutine(LogPourAlignmentAfterFrame());
        }

        /// <summary>
        /// P の整列を毎フレーム維持する。保持物の注ぎ口が整列先の真上
        /// k_PourHoverHeight に留まるよう、ずれた分だけリグを補正する。
        /// 注水姿勢（R）が有効で、P を押したときと同じ物を保持している間だけ働く。
        /// </summary>
        void MaintainPourAlignment()
        {
            if (pourAlignTarget == null || heldInteractable == null) return;
            if (heldInteractable != pourAlignHeld) return;

            Transform pourOrigin = FindPourOrigin(heldInteractable.transform);
            if (pourOrigin == null) return;

            Vector3 target = pourAlignTarget.position + new Vector3(0f, k_PourHoverHeight, 0f);
            Vector3 offset = pourOrigin.position - target;
            if (offset.sqrMagnitude > 1e-6f)
            {
                transform.position -= offset;
            }
        }

        /// <summary>P の移動結果（PourOrigin の実測・受け口との距離）を次フレームで出力する。</summary>
        IEnumerator LogPourAlignmentAfterFrame()
        {
            yield return null;

            if (heldInteractable == null)
            {
                Debug.Log("[DesktopTest] P: 保持が解除されたため移動後の計測は行いません。");
                yield break;
            }

            Transform held = heldInteractable.transform;
            Transform pourOrigin = FindPourOrigin(held);
            Vector3 pourPosition = pourOrigin != null ? pourOrigin.position : held.position;
            Vector3 receiverPosition = ResolveWaterReceiverTopPosition();
            float horizontal = Vector2.Distance(new Vector2(pourPosition.x, pourPosition.z),
                                                new Vector2(receiverPosition.x, receiverPosition.z));
            float heightDiff = pourPosition.y - receiverPosition.y;

            Debug.Log("[DesktopTest] P: 移動後 PourOrigin=" + FormatVector(pourPosition) +
                      " 受け口=" + FormatVector(receiverPosition) +
                      " 水平距離=" + horizontal.ToString("F3") + "m" +
                      " 高さ差=" + heightDiff.ToString("F3") + "m");
        }

        /// <summary>保持物の子 "PourOrigin"（無ければ保持物自身）を返す。</summary>
        static Transform FindPourOrigin(Transform held)
        {
            if (held == null) return null;
            Transform pourOrigin = held.Find("PourOrigin");
            return pourOrigin != null ? pourOrigin : held;
        }

        /// <summary>
        /// WaterReceiver_Top のワールド座標。実行時に名前で検索し、無ければフォールバック定数を使う。
        /// </summary>
        Vector3 ResolveWaterReceiverTopPosition()
        {
            if (pourAlignTarget != null) return pourAlignTarget.position;

            Transform receiver = FindWaterReceiverTop();
            if (receiver != null) return receiver.position;

            Debug.LogWarning("[DesktopTest] P: WaterReceiver_Top が見つからないためフォールバック座標 " +
                             FormatVector(k_WaterReceiverTopFallback) + " を使用します。");
            return k_WaterReceiverTopFallback;
        }

        Transform FindWaterReceiverTop()
        {
            if (cachedWaterReceiverTop != null) return cachedWaterReceiverTop;

            GameObject found = GameObject.Find(k_WaterReceiverTopName);
            if (found != null)
            {
                cachedWaterReceiverTop = found.transform;
                return cachedWaterReceiverTop;
            }

            // GameObject.Find は非アクティブを拾わないので、念のため総当たりでも探す
            foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                if (candidate.name != k_WaterReceiverTopName) continue;
                cachedWaterReceiverTop = candidate;
                return cachedWaterReceiverTop;
            }

            return null;
        }

        /// <summary>
        /// [PourDiag] 診断ログ。PourableContainer.FindReceiver と同じ SphereCast 条件をここで再現する
        /// （PourableContainer.cs は変更しない）。
        /// </summary>
        void LogPourDiag()
        {
            if (heldInteractable == null) return;

            Transform held = heldInteractable.transform;

            // 1) 保持物の傾き（up と鉛直のなす角）
            float tiltDeg = Vector3.Angle(held.up, Vector3.up);

            // 2) FindReceiver と同条件の SphereCast（半径 0.045m / 距離 0.60m / 全層 / トリガー含む）
            Transform pourOrigin = FindPourOrigin(held);
            Vector3 castStart = pourOrigin != null ? pourOrigin.position : held.position;
            string castInfo;
            if (Physics.SphereCast(castStart, 0.045f, Vector3.down, out RaycastHit hit, 0.60f,
                    ~0, QueryTriggerInteraction.Collide))
            {
                string hitName = hit.collider != null ? hit.collider.gameObject.name : "null";
                WaterReceiver receiver = hit.collider != null
                    ? hit.collider.GetComponentInParent<WaterReceiver>()
                    : null;
                string receiverName = receiver != null ? receiver.gameObject.name : "none";
                bool isTop = receiver != null && receiver.gameObject.name == k_WaterReceiverTopName;
                castInfo = "hit=" + hitName + " receiver=" + receiverName + " isTop=" + isTop;
            }
            else
            {
                castInfo = "hit=none";
            }

            // 3) 保持物の水量
            string heldWater = "n/a";
            WaterContainerState heldState = held.GetComponentInParent<WaterContainerState>();
            if (heldState != null) heldWater = heldState.waterAmount.ToString("F3");

            // 4) 受けビーカーの水量（毎回検索）
            string beakerWater = "n/a";
            GameObject beakerObject = GameObject.Find(k_ReceivingBeakerName);
            if (beakerObject != null)
            {
                WaterContainerState beakerState = beakerObject.GetComponentInParent<WaterContainerState>();
                if (beakerState != null) beakerWater = beakerState.waterAmount.ToString("F3");
            }

            // 5) R の注水姿勢
            Debug.Log("[PourDiag] item=" + heldName +
                      " tilt=" + tiltDeg.ToString("F1") + "deg" +
                      " pourPose=" + (pourPoseActive ? "ON" : "OFF") +
                      " " + castInfo +
                      " heldWater=" + heldWater +
                      " beaker=" + beakerWater);
        }

        static string FormatVector(Vector3 v)
        {
            return "(" + v.x.ToString("F3") + ", " + v.y.ToString("F3") + ", " + v.z.ToString("F3") + ")";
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

            // 2) リセット時に XRI 側で強制解除された選択を持ち越さない。
            if (heldInteractable != null && !heldInteractable.interactorsSelecting.Contains(handInteractor))
            {
                heldInteractable = null;
                heldName = string.Empty;
            }
            if (heldInteractable != null)
            {
                if (hoverLabel != null) hoverLabel.text = heldName == "ThrowBall"
                    ? "ボール   N で視線の方向へ投げる" : heldName;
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
