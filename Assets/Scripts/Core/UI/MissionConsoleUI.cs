using System.Collections.Generic;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.ImpossibleScience;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace PlanetSurvival.Core.UI
{
    /// <summary>
    /// 拠点コンソールの 3 ペイン UI。ミッション一覧の動的生成、状態連動表示、1 ボタンリセットを担う。
    /// </summary>
    public class MissionConsoleUI : MonoBehaviour
    {
        [SerializeField] private MissionManager missionManager;
        [SerializeField] private MissionRegistry missionRegistry;

        [SerializeField] private RectTransform missionListContainer;
        [SerializeField] private TMP_Text detailsTitleText;
        [SerializeField] private TMP_Text detailsBodyText;
        [SerializeField] private RectTransform checklistContainer;
        [SerializeField] private Button primaryButton;
        [SerializeField] private TMP_Text primaryButtonLabel;
        [SerializeField] private Button resetButton;
        [SerializeField] private TMP_Text stateLabel;
        [SerializeField] private TMP_Text footerText;

        [SerializeField] private Color accentColor = new Color(0.15f, 0.72f, 0.95f);
        [SerializeField] private Color panelColor = new Color(0.04f, 0.07f, 0.11f, 0.92f);
        [SerializeField] private Color resetColor = new Color(0.85f, 0.28f, 0.12f, 0.95f);
        [SerializeField] private Color rowIdleColor = new Color(0.80f, 0.86f, 0.92f, 1f);

        [SerializeField] private float titleFontSize = 34f;
        [SerializeField] private float bodyFontSize = 22f;
        [SerializeField] private float rowFontSize = 20f;
        [SerializeField] private float buttonFontSize = 24f;

        private readonly List<GameObject> listButtonObjects = new List<GameObject>();
        private readonly List<GameObject> checklistRowObjects = new List<GameObject>();
        private bool uiPrepared;
        private bool reduceLabMotion;
        private const int PageSize = 5;
        private int missionPage;
        private ImpossibleConsoleSession impossible;
        private ImpossibleBoard board;
        private readonly List<GameObject> experimentObjects = new List<GameObject>();

        private void Awake()
        {
            PrepareUi();
        }

        private void OnEnable()
        {
            if (missionManager == null) return;

            missionManager.OnMissionSelected += HandleMissionSelected;
            missionManager.OnStateChanged += HandleStateChanged;
            missionManager.OnStepChanged += HandleStepChanged;
            missionManager.OnSessionReset += HandleSessionReset;
        }

        private void OnDisable()
        {
            if (missionManager == null) return;

            missionManager.OnMissionSelected -= HandleMissionSelected;
            missionManager.OnStateChanged -= HandleStateChanged;
            missionManager.OnStepChanged -= HandleStepChanged;
            missionManager.OnSessionReset -= HandleSessionReset;
        }

        private void Start()
        {
            BuildMissionList();
            RefreshView();
        }

        /// <summary>
        /// MissionRegistry を走査してミッション一覧ボタンを動的生成する。
        /// </summary>
        public void BuildMissionList()
        {
            PrepareUi();
            if (missionRegistry == null && missionManager != null) missionRegistry = missionManager.Registry;
            ClearSpawned(listButtonObjects);

            if (missionListContainer == null || missionRegistry == null) return;

            var missions = missionRegistry.GetAllMissions();
            int pageCount = Mathf.Max(1, (missions.Count + PageSize - 1) / PageSize);
            missionPage = Mathf.Clamp(missionPage, 0, pageCount - 1);
            int first = missionPage * PageSize;
            for (int i = first; i < Mathf.Min(first + PageSize, missions.Count); i++)
            {
                var data = missions[i];
                if (data == null) continue;

                string label = (i + 1) + ". " + data.title;
                if (!data.isImplemented) label += "  [準備中]";

                var button = CreateButton(missionListContainer, "MissionButton_" + data.missionId, label);
                var image = button.targetGraphic as Image;
                if (image != null)
                {
                    var color = data.accentColor;
                    image.color = data.isImplemented
                        ? color
                        : new Color(color.r, color.g, color.b, color.a * 0.45f);
                }

                string missionId = data.missionId;
                button.onClick.AddListener(delegate { OnClickMission(missionId); });

                listButtonObjects.Add(button.gameObject);
            }

            if (pageCount > 1)
            {
                string nav = "ミッション一覧 " + (missionPage + 1) + "/" + pageCount + "　次へ";
                var next = CreateButton(missionListContainer, "MissionPageNext", nav);
                next.onClick.AddListener(() => { missionPage = (missionPage + 1) % pageCount; BuildMissionList(); });
                listButtonObjects.Add(next.gameObject);
            }
        }

        /// <summary>
        /// 現在の MissionState / ステップに合わせて 3 ペインを再描画する。
        /// </summary>
        public void RefreshView()
        {
            PrepareUi();
            if (missionManager == null)
            {
                SetDetails("ミッションを選んでください", "MissionManager が見つかりません。");
                return;
            }

            var mission = missionManager.CurrentMission;
            var state = missionManager.CurrentState;

            if (impossible != null && mission != null && mission.missionId == impossible.Id)
            {
                RefreshExperiment(mission, state);
            }
            else
            {
                ClearExperiment();
                UpdateDetails(mission, state);
                UpdateChecklist(mission, state);
                UpdatePrimaryButton(mission, state);
            }

            if (stateLabel != null) stateLabel.text = GetStateLabel(state);
            if (footerText != null)
            {
                // フォールバック配置ではフッターが主ボタンに重なる。
                footerText.text = primaryButton != null && primaryButton.gameObject.activeSelf
                    ? string.Empty : "右下の【最初からリセット】で全てもどります";
            }
        }

        /// <summary>
        /// 【最初からリセット】押下時の処理。確認なしで MissionManager.ResetAll() を即時実行する。
        /// </summary>
        public void OnClickResetAll()
        {
            if (missionManager == null) missionManager = FindFirstObjectByType<MissionManager>();
            if (missionManager == null) return;

            missionManager.ResetAll();
            RefreshView();
        }

        private void OnClickMission(string missionId)
        {
            if (missionManager == null) return;
            missionManager.SelectMission(missionId);
            RefreshView();
        }

        private void HandleMissionSelected(MissionData data)
        {
            impossible = data == null ? null : ImpossibleConsoleSession.Open(data.missionId);
            RefreshView();
        }

        private void HandleStateChanged(MissionState previousState, MissionState newState)
        {
            RefreshView();
        }

        private void HandleStepChanged(MissionStepData step, int stepIndex)
        {
            RefreshView();
        }

        private void HandleSessionReset()
        {
            impossible = null;
            RefreshView();
        }

        private void ClearExperiment()
        {
            ClearSpawned(experimentObjects);
            RestoreDetailsLayout();
            if (board != null) board.gameObject.SetActive(false);
        }

        private void RefreshExperiment(MissionData data, MissionState state)
        {
            ClearSpawned(checklistRowObjects);
            ClearSpawned(experimentObjects);
            var run = impossible;
            var lab = run.Session;
            var model = lab.Mission;
            if (board == null && detailsBodyText != null)
            {
                var panel = new GameObject("ImpossibleScienceBoard", typeof(RectTransform), typeof(CanvasRenderer), typeof(ImpossibleBoard));
                board = panel.GetComponent<ImpossibleBoard>();
                var rect = (RectTransform)panel.transform;
                rect.SetParent(detailsBodyText.transform.parent, false);
                rect.anchorMin = new Vector2(.36f, .49f);
                rect.anchorMax = new Vector2(.98f, .74f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                board.raycastTarget = false;
                board.SetReducedMotion(reduceLabMotion);
            }

            bool handsOn = state == MissionState.Gathering || state == MissionState.Experimenting;
            if (board != null)
            {
                board.gameObject.SetActive(handsOn);
                if (handsOn) board.Show(model.Id, model.Read(lab.Setting), lab.Setting);
            }
            if (detailsBodyText != null)
            {
                // Default layout gives the right side 36% of console height. Split
                // graphic, observations and two input rows without touching other missions.
                var rect = detailsBodyText.rectTransform;
                if (handsOn && !experimentLayout)
                {
                    originalBodyMin = rect.anchorMin; originalBodyMax = rect.anchorMax;
                    rect.anchorMin = new Vector2(.36f, .30f); rect.anchorMax = new Vector2(.98f, .48f);
                    experimentLayout = true;
                }
                else if (!handsOn) RestoreDetailsLayout();
            }
            string report = run.Report();
            switch (state)
            {
                case MissionState.Briefing:
                    SetDetails(data.title, model.Task + "\n\n" + model.Question);
                    break;
                case MissionState.Gathering:
                    SetDetails("予想してみよう", model.Question + "\n選択： " + model.Predictions[run.PredictionCursor]);
                    ExperimentButton(0, "予想を切り替え", () => { run.CyclePrediction(); RefreshView(); });
                    ExperimentButton(1, reduceLabMotion ? "アニメ：オフ" : "アニメ：オン", () =>
                    {
                        reduceLabMotion = !reduceLabMotion;
                        if (board != null) board.SetReducedMotion(reduceLabMotion);
                        RefreshView();
                    });
                    break;
                case MissionState.Experimenting:
                    var reading = model.Read(lab.Setting);
                    string next = lab.ControlLog.HasValue ? model.Options[model.Experiment] : model.Options[model.Control];
                    SetDetails(data.title, model.Variable + "： " + model.Options[lab.Setting] + "\n"
                        + run.ReadingText(reading) + "\n" + reading.Observation);
                    ExperimentButton(0, "条件を切り替え", () => { run.CycleSetting(); RefreshView(); });
                    ExperimentButton(1, "次に記録する条件： " + next, () => { run.SetNext(); RefreshView(); });
                    break;
                case MissionState.Result:
                    SetDetails("観測結果", report);
                    break;
                case MissionState.Explanation:
                    SetDetails(data.title + "｜原理", report + "\n\n" + model.Explanation);
                    break;
                case MissionState.Completed:
                    SetDetails("発見を記録したよ", data.title + "\n" + report);
                    break;
                default:
                    SetDetails(data.title, data.summary);
                    break;
            }
            UpdatePrimaryButton(data, state);
        }

        private Vector2 originalBodyMin, originalBodyMax;
        private bool experimentLayout;
        private void RestoreDetailsLayout()
        {
            if (!experimentLayout || detailsBodyText == null) return;
            detailsBodyText.rectTransform.anchorMin = originalBodyMin;
            detailsBodyText.rectTransform.anchorMax = originalBodyMax;
            experimentLayout = false;
        }

        private void ExperimentButton(int i, string text, UnityEngine.Events.UnityAction action)
        {
            if (detailsBodyText == null) return;
            var root = detailsBodyText.transform.parent as RectTransform;
            if (root == null) return;
            float x = i == 0 ? .36f : .67f;
            var b = CreateButton(root, "ImpossibleOption_" + i, text, new Vector2(x, .21f),
                new Vector2(x + .30f, .29f));
            b.onClick.AddListener(action);
            experimentObjects.Add(b.gameObject);
        }

        private void ConfirmImpossiblePrediction()
        {
            if (impossible != null && missionManager != null && missionManager.CurrentState == MissionState.Gathering)
            {
                impossible.CommitPrediction();
                missionManager.AdvanceStep("impossible_prepare");
            }
        }

        private void RecordImpossibleReading()
        {
            if (impossible == null || missionManager == null || missionManager.CurrentState != MissionState.Experimenting) return;
            if (!impossible.Record()) return;
            if (impossible.Session.Completed) missionManager.AdvanceStep("impossible_record");
            else { impossible.SetNext(); RefreshView(); }
        }

        private void UpdateDetails(MissionData mission, MissionState state)
        {
            if (mission == null)
            {
                SetDetails("ミッションを選んでください", "左の一覧から、やってみたいミッションを選ぼう。");
                return;
            }

            string title;
            string body;

            if (state == MissionState.Briefing)
            {
                title = mission.title;
                body = "【目的】" + mission.objective + "\n\n【予想】" + mission.predictionText;
            }
            else if (state == MissionState.Gathering || state == MissionState.Experimenting)
            {
                var step = missionManager != null ? missionManager.CurrentStep : null;
                title = step != null && !string.IsNullOrEmpty(step.shortGuideTitle)
                    ? step.shortGuideTitle
                    : "ミッション進行中";
                body = step != null ? step.shortGuideBody : mission.objective;
            }
            else if (state == MissionState.Result)
            {
                title = mission.title + " の結果";
                body = missionManager.Observations?.GetResultText() ?? mission.resultText;
            }
            else if (state == MissionState.Explanation)
            {
                title = "原理解説";
                body = missionManager.Observations?.GetExplanationText() ??
                       ("① 予想\n" + mission.predictionText
                       + "\n\n② 結果\n" + mission.resultText
                       + "\n\n③ 原理\n" + mission.principleText);
            }
            else if (state == MissionState.Completed)
            {
                title = "ミッション完了";
                body = mission.title + " をクリアした！\n\n【もう一度あそぶ】で最初からやり直せます。";
            }
            else
            {
                title = mission.title;
                body = mission.summary + "\n\n【目的】" + mission.objective;
                if (!mission.isImplemented) body += "\n\n※このミッションは準備中です。";
            }

            SetDetails(title, body);
        }

        private void SetDetails(string title, string body)
        {
            if (detailsTitleText != null)
            {
                detailsTitleText.text = title;
                detailsTitleText.color = accentColor;
            }

            if (detailsBodyText != null) detailsBodyText.text = body;
        }

        private void UpdateChecklist(MissionData mission, MissionState state)
        {
            ClearSpawned(checklistRowObjects);
            if (checklistContainer == null || mission == null || mission.steps == null) return;
            if (state != MissionState.Briefing && state != MissionState.Gathering &&
                state != MissionState.Experimenting) return;

            int currentIndex = missionManager != null ? missionManager.CurrentStepIndex : -1;

            for (int i = 0; i < mission.steps.Count; i++)
            {
                var step = mission.steps[i];
                if (step == null) continue;

                string mark = i < currentIndex ? "✓" : (i == currentIndex ? "▶" : "○");
                var row = CreateText(checklistContainer, "StepRow_" + i, rowFontSize, TextAlignmentOptions.Left,
                    Vector2.zero, Vector2.one);
                row.text = mark + "  " + step.shortGuideTitle;
                row.color = i == currentIndex ? accentColor : rowIdleColor;

                var element = row.gameObject.AddComponent<LayoutElement>();
                element.minHeight = 28f;
                element.preferredHeight = 28f;

                checklistRowObjects.Add(row.gameObject);
            }
        }

        private void UpdatePrimaryButton(MissionData mission, MissionState state)
        {
            if (primaryButton == null) return;

            primaryButton.onClick.RemoveAllListeners();

            string label = null;
            UnityEngine.Events.UnityAction action = null;

            if (state == MissionState.Briefing && mission != null && mission.isImplemented)
            {
                label = "ミッション開始";
                action = HandlePrimaryStart;
            }
            else if (impossible != null && state == MissionState.Gathering)
            {
                label = "この予想で調べる";
                action = ConfirmImpossiblePrediction;
            }
            else if (impossible != null && state == MissionState.Experimenting)
            {
                if (impossible.Session.Ready)
                {
                    label = "この条件を記録";
                    action = RecordImpossibleReading;
                }
            }
            else if (state == MissionState.Result)
            {
                label = "原理解説を見る";
                action = HandlePrimaryExplanation;
            }
            else if (state == MissionState.Explanation)
            {
                label = "ミッション完了";
                action = HandlePrimaryComplete;
            }
            else if (state == MissionState.Completed)
            {
                label = "もう一度あそぶ";
                action = HandlePrimaryPlayAgain;
            }

            bool visible = label != null && action != null;
            primaryButton.gameObject.SetActive(visible);

            if (!visible) return;

            if (primaryButtonLabel != null) primaryButtonLabel.text = label;
            primaryButton.onClick.AddListener(action);
        }

        /// <summary>
        /// primaryButton に現在割り当てられている onClick リスナーをそのまま発火する
        /// （デスクトップ検証支援キー用。状態の直接書き換えは行わない）。
        /// </summary>
        public void InvokePrimaryButton()
        {
            if (primaryButton != null) primaryButton.onClick.Invoke();
        }

        private void HandlePrimaryStart()
        {
            if (missionManager != null) missionManager.ConfirmStartMission();
        }

        private void HandlePrimaryExplanation()
        {
            if (missionManager == null) return;
            missionManager.TransitionTo(MissionState.Explanation);
        }

        private void HandlePrimaryComplete()
        {
            if (missionManager == null) return;
            missionManager.TransitionTo(MissionState.Completed);
        }

        private void HandlePrimaryPlayAgain()
        {
            if (missionManager == null) return;
            missionManager.ResetAll();
        }

        private static string GetStateLabel(MissionState state)
        {
            switch (state)
            {
                case MissionState.Idle: return "待機中";
                case MissionState.Briefing: return "受注・説明";
                case MissionState.Gathering: return "探索・収集";
                case MissionState.Experimenting: return "実験中";
                case MissionState.Result: return "結果確認";
                case MissionState.Explanation: return "原理解説";
                case MissionState.Completed: return "完了";
                default: return string.Empty;
            }
        }

        private void PrepareUi()
        {
            if (uiPrepared) return;
            uiPrepared = true;

            if (missionManager == null) missionManager = GetComponentInParent<MissionManager>();
            if (missionManager == null) missionManager = FindFirstObjectByType<MissionManager>();
            if (missionRegistry == null && missionManager != null) missionRegistry = missionManager.Registry;
            if (missionRegistry == null) missionRegistry = Resources.Load<MissionRegistry>("MissionRegistry");

            if (missionRegistry == null)
            {
                Debug.LogWarning("[MissionConsoleUI] MissionRegistry が未設定です。インスペクタで割り当ててください。", this);
            }

            if (missionListContainer == null || detailsBodyText == null || checklistContainer == null ||
                primaryButton == null || resetButton == null)
            {
                BuildFallbackLayout();
            }

            if (resetButton != null)
            {
                resetButton.onClick.RemoveAllListeners();
                resetButton.onClick.AddListener(OnClickResetAll);
            }
        }

        private void BuildFallbackLayout()
        {
            var existingCanvas = GetComponentInChildren<Canvas>(true);
            RectTransform root;

            if (existingCanvas != null)
            {
                root = existingCanvas.transform as RectTransform;
            }
            else
            {
                var canvasObject = new GameObject("ConsoleUIRoot", typeof(RectTransform), typeof(Canvas),
                    typeof(TrackedDeviceGraphicRaycaster));
                root = canvasObject.GetComponent<RectTransform>();
                root.SetParent(transform, false);
                root.localPosition = new Vector3(0f, 1.25f, 0.26f);
                root.localRotation = Quaternion.identity;
                root.localScale = new Vector3(0.001f, 0.001f, 0.001f);
                root.sizeDelta = new Vector2(1120f, 680f);

                var createdCanvas = canvasObject.GetComponent<Canvas>();
                createdCanvas.renderMode = RenderMode.WorldSpace;
            }

            if (root == null) return;

            if (missionListContainer == null)
            {
                missionListContainer = CreatePanel(root, "MissionListPanel",
                    new Vector2(0.02f, 0.14f), new Vector2(0.34f, 0.98f));

                var listLayout = missionListContainer.gameObject.AddComponent<VerticalLayoutGroup>();
                listLayout.spacing = 8f;
                listLayout.padding = new RectOffset(10, 10, 10, 10);
                listLayout.childControlHeight = true;
                listLayout.childControlWidth = true;
                listLayout.childForceExpandHeight = false;
                listLayout.childForceExpandWidth = true;
                listLayout.childAlignment = TextAnchor.UpperCenter;
            }

            if (stateLabel == null)
            {
                stateLabel = CreateText(root, "StateLabel", bodyFontSize, TextAlignmentOptions.Left,
                    new Vector2(0.02f, 0.02f), new Vector2(0.66f, 0.12f));
            }

            if (detailsTitleText == null)
            {
                detailsTitleText = CreateText(root, "DetailsTitle", titleFontSize, TextAlignmentOptions.TopLeft,
                    new Vector2(0.36f, 0.80f), new Vector2(0.98f, 0.98f));
            }

            if (detailsBodyText == null)
            {
                detailsBodyText = CreateText(root, "DetailsBody", bodyFontSize, TextAlignmentOptions.TopLeft,
                    new Vector2(0.36f, 0.42f), new Vector2(0.98f, 0.78f));
            }

            if (checklistContainer == null)
            {
                checklistContainer = CreatePanel(root, "ChecklistPanel",
                    new Vector2(0.36f, 0.22f), new Vector2(0.98f, 0.40f));

                var checkLayout = checklistContainer.gameObject.AddComponent<VerticalLayoutGroup>();
                checkLayout.spacing = 4f;
                checkLayout.padding = new RectOffset(8, 8, 8, 8);
                checkLayout.childControlHeight = true;
                checkLayout.childControlWidth = true;
                checkLayout.childForceExpandHeight = false;
                checkLayout.childForceExpandWidth = true;
            }

            if (primaryButton == null)
            {
                primaryButton = CreateButton(root, "PrimaryButton", "ミッション開始",
                    new Vector2(0.36f, 0.08f), new Vector2(0.70f, 0.20f));
                if (primaryButtonLabel == null) primaryButtonLabel = primaryButton.GetComponentInChildren<TMP_Text>(true);
            }

            if (resetButton == null)
            {
                resetButton = CreateButton(root, "ResetButton", "最初からリセット",
                    new Vector2(0.72f, 0.02f), new Vector2(0.98f, 0.12f));
                var resetImage = resetButton.targetGraphic as Image;
                if (resetImage != null) resetImage.color = resetColor;
            }

            if (footerText == null)
            {
                footerText = CreateText(root, "FooterText", rowFontSize * 0.9f, TextAlignmentOptions.Right,
                    new Vector2(0.36f, 0.12f), new Vector2(0.70f, 0.20f));
                // FooterText の rect は PrimaryButton（y 0.08–0.20）の上部 2/3 と重なり、
                // 後に生成されるためレイキャスト最前面になる。TMP_Text の既定 raycastTarget=true
                // だと開始ボタンのクリック／ホバーを横取りしてしまうためレイキャスト対象外にする。
                // （2026-12-03 診断：itest17 で開始ボタンが3回不発になった原因）
                footerText.raycastTarget = false;
            }
        }

        private RectTransform CreatePanel(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
        {
            var panelObject = new GameObject(name, typeof(RectTransform));
            panelObject.transform.SetParent(parent, false);

            var rect = (RectTransform)panelObject.transform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var image = panelObject.AddComponent<Image>();
            image.color = panelColor;
            image.raycastTarget = false;

            return rect;
        }

        private TMP_Text CreateText(RectTransform parent, string name, float fontSize,
            TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax)
        {
            var textObject = new GameObject(name, typeof(RectTransform));
            textObject.transform.SetParent(parent, false);

            var rect = (RectTransform)textObject.transform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var text = textObject.AddComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null) text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = Color.white;
            text.text = string.Empty;

            return text;
        }

        private Button CreateButton(RectTransform parent, string name, string label)
        {
            var buttonObject = new GameObject(name, typeof(RectTransform));
            buttonObject.transform.SetParent(parent, false);

            var rect = (RectTransform)buttonObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var image = buttonObject.AddComponent<Image>();
            image.color = accentColor;

            var button = buttonObject.AddComponent<Button>();
            button.targetGraphic = image;

            var text = CreateText(rect, "Label", buttonFontSize, TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            text.text = label;
            text.rectTransform.offsetMin = new Vector2(8f, 4f);
            text.rectTransform.offsetMax = new Vector2(-8f, -4f);

            var element = buttonObject.AddComponent<LayoutElement>();
            element.minHeight = 78f;
            element.preferredHeight = 78f;
            element.flexibleWidth = 1f;

            return button;
        }

        private Button CreateButton(RectTransform parent, string name, string label, Vector2 anchorMin,
            Vector2 anchorMax)
        {
            var button = CreateButton(parent, name, label);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return button;
        }

        private void ClearSpawned(List<GameObject> objects)
        {
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] != null) { objects[i].SetActive(false); Destroy(objects[i]); }
            }

            objects.Clear();
        }
    }
}
