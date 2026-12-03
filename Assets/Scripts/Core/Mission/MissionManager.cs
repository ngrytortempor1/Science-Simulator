using System;
using System.Collections.Generic;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Interaction;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PlanetSurvival.Core.Mission
{
    /// <summary>
    /// ミッションの状態機械・イベント配信・全体リセットを担う。ミッション固有ロジックは持たない。
    /// </summary>
    /// <remarks>
    /// Feedback（<c>PlanetSurvival.Feedback</c>）の型は明示的に参照しない。SceneBuilder が本コンポーネントより
    /// 先に FeedbackServices を生成する前提を崩さないよう、名前一致の <see cref="FindFirstObjectByType{T}()"/> で
    /// 実行時に解決し、取得できた場合のみ SE を鳴らす（Feedback 型が存在しないビルドでもコンパイルは通る）。
    /// </remarks>
    public class MissionManager : MonoBehaviour
    {
        [SerializeField] private MissionRegistry missionRegistry;

        private readonly Dictionary<string, IMissionController> controllers = new Dictionary<string, IMissionController>();
        private readonly List<bool> completedSteps = new List<bool>();

        private MissionState currentState = MissionState.Idle;
        private MissionData currentMission;
        private MissionStepData currentStep;
        private int currentStepIndex = -1;

        /// <summary>Feedback の SE サービス名（名前一致解決用。Feedback 型は参照しない）。</summary>
        private const string FeedbackServiceTypeName = "HapticAudioFeedbackService";

        /// <summary>ミッション選択時（isImplemented == false のプレビュー時も含む）。</summary>
        public event Action<MissionData> OnMissionSelected;

        /// <summary>状態遷移時 (previousState, newState)。</summary>
        public event Action<MissionState, MissionState> OnStateChanged;

        /// <summary>現在ステップ変更時 (stepData, stepIndex)。ステップが無い場合は (null, -1)。</summary>
        public event Action<MissionStepData, int> OnStepChanged;

        /// <summary>ステップ完了時 (completedStepId)。AdvanceStep で実際に完了が記録されたステップのみ通知する。</summary>
        public event Action<string> OnStepCompleted;

        /// <summary>全リセット完了時。</summary>
        public event Action OnSessionReset;

        /// <summary>現在の状態。</summary>
        public MissionState CurrentState => currentState;

        /// <summary>選択中ミッション（未選択時は null）。</summary>
        public MissionData CurrentMission => currentMission;

        /// <summary>現在ステップ（無い場合は null）。</summary>
        public MissionStepData CurrentStep => currentStep;

        /// <summary>現在ステップ番号（0 起点、-1 = 無効）。</summary>
        public int CurrentStepIndex => currentStepIndex;

        /// <summary>注入済みの MissionRegistry（未設定なら null）。</summary>
        public MissionRegistry Registry => missionRegistry;

        private void Awake()
        {
            // シーン側の参照が null の場合は Resources から読み込む
            // （シーンビルド時にアセット参照が保存されないケースへの対策）
            if (missionRegistry == null)
                missionRegistry = Resources.Load<MissionRegistry>("MissionRegistry");
            if (missionRegistry != null) Initialize(missionRegistry);
        }

        /// <summary>
        /// 起動時に MissionRegistry を注入する。
        /// </summary>
        /// <param name="registry">ミッション一覧の登録簿。</param>
        public void Initialize(MissionRegistry registry)
        {
            missionRegistry = registry;
        }

        /// <summary>
        /// ミッション固有コントローラを missionId 照合で登録する。
        /// </summary>
        /// <param name="controller">登録するコントローラ。</param>
        public void RegisterController(IMissionController controller)
        {
            if (controller == null) return;

            var missionId = controller.MissionId;
            if (string.IsNullOrEmpty(missionId)) return;

            controllers[missionId] = controller;

            if (currentMission != null && currentState != MissionState.Idle &&
                string.Equals(currentMission.missionId, missionId, StringComparison.Ordinal))
            {
                controller.OnMissionBegin(currentMission, this);
                controller.OnStateEntered(currentState);
            }
        }

        /// <summary>
        /// ミッションを選択する。isImplemented == false の場合はプレビュー通知のみで Idle を維持する。
        /// </summary>
        /// <param name="missionId">選択するミッション識別子。</param>
        public void SelectMission(string missionId)
        {
            if (missionRegistry == null)
            {
                Debug.LogWarning("[MissionManager] MissionRegistry が未設定です。Initialize() で注入してください。", this);
                return;
            }

            var data = missionRegistry.GetById(missionId);
            if (data == null)
            {
                Debug.LogWarning($"[MissionManager] missionId '{missionId}' が MissionRegistry にありません。", this);
                return;
            }

            if (currentState != MissionState.Idle) ResetAll();
            SelectMissionInternal(data);
        }

        /// <summary>
        /// Briefing からミッションを開始し、Gathering へ遷移する。
        /// </summary>
        public void ConfirmStartMission()
        {
            if (currentMission == null || !currentMission.isImplemented) return;
            if (currentState != MissionState.Briefing) return;

            var controller = GetController(currentMission.missionId);
            if (controller != null) controller.OnMissionBegin(currentMission, this);

            TransitionTo(MissionState.Gathering);
        }

        /// <summary>
        /// 現在ステップの完了を記録し、次ステップへ進める。全ステップ完了時は次状態へ自動遷移する。
        /// </summary>
        /// <param name="completedStepId">完了したステップの stepId。</param>
        public void AdvanceStep(string completedStepId)
        {
            if (currentMission == null) return;

            var steps = currentMission.steps;
            if (steps == null || steps.Count == 0) return;

            int completedIndex = FindStepIndex(completedStepId);
            if (completedIndex < 0) completedIndex = currentStepIndex;
            if (completedIndex >= 0)
            {
                MarkCompleted(completedIndex);
                if (OnStepCompleted != null) OnStepCompleted(steps[completedIndex].stepId);
                PlayStepSuccessSound();
            }

            int nextIndex = FindNextIncompleteStep(completedIndex, steps);
            if (nextIndex < 0)
            {
                TransitionTo(GetNextState(currentState));
                return;
            }

            var nextState = steps[nextIndex].associatedState;
            if (nextState != currentState)
            {
                TransitionTo(nextState);
                if (currentStepIndex < 0) SetCurrentStep(nextIndex);
            }
            else
            {
                SetCurrentStep(nextIndex);
            }
        }

        /// <summary>
        /// 指定状態へ遷移し、イベント通知と IMissionController.OnStateEntered を実行する。
        /// </summary>
        /// <param name="nextState">遷移先の状態。</param>
        public void TransitionTo(MissionState nextState)
        {
            if (currentState == nextState) return;

            var previousState = currentState;
            currentState = nextState;
            if (OnStateChanged != null) OnStateChanged(previousState, nextState);

            UpdateStepForState(nextState);

            var controller = currentMission != null ? GetController(currentMission.missionId) : null;
            if (controller != null) controller.OnStateEntered(nextState);

            if (nextState == MissionState.Idle)
            {
                currentMission = null;
                completedSteps.Clear();
                SetCurrentStep(-1);
            }
        }

        /// <summary>
        /// 全 ResettableObject・ミッション固有オブジェクトを初期化し、Idle へ復帰する。
        /// </summary>
        public void ResetAll()
        {
            var resettables = FindObjectsByType<ResettableObject>(FindObjectsSortMode.None);
            for (int i = 0; i < resettables.Length; i++)
            {
                if (resettables[i] != null) resettables[i].ResetToInitialPose();
            }

            if (currentMission != null)
            {
                var controller = GetController(currentMission.missionId);
                if (controller != null)
                {
                    controller.ResetMissionObjects();
                    controller.OnStateEntered(MissionState.Idle);
                }
            }

            var previousState = currentState;
            currentState = MissionState.Idle;
            if (previousState != MissionState.Idle && OnStateChanged != null) OnStateChanged(previousState, MissionState.Idle);

            currentMission = null;
            completedSteps.Clear();
            SetCurrentStep(-1);

            if (OnSessionReset != null) OnSessionReset();
        }

        /// <summary>
        /// ステップ完了音（success_chime）を鳴らす。Feedback の SE サービスが未配置・未初期化なら何もしない。
        /// </summary>
        private void PlayStepSuccessSound()
        {
            var feedback = FindFeedbackServiceInLoadedScenes();
            if (feedback == null) return;

            var playStepSuccess = feedback.GetType().GetMethod("PlayStepSuccess");
            if (playStepSuccess == null) return;

            playStepSuccess.Invoke(feedback, new object[] { transform.position, 0f });
        }

        /// <summary>
        /// Feedback の SE サービス（HapticAudioFeedbackService）を名前一致で取得する。
        /// </summary>
        /// <returns>取得できなければ null。</returns>
        private static MonoBehaviour FindFeedbackServiceInLoadedScenes()
        {
            var scenes = SceneManager.sceneCount;
            for (int i = 0; i < scenes; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;

                var roots = scene.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                {
                    if (roots[r] == null) continue;

                    var components = roots[r].GetComponentsInChildren<MonoBehaviour>(true);
                    for (int c = 0; c < components.Length; c++)
                    {
                        var component = components[c];
                        if (component != null && component.GetType().Name == FeedbackServiceTypeName) return component;
                    }
                }
            }

            return null;
        }

        private void SelectMissionInternal(MissionData data)
        {
            currentMission = data;
            completedSteps.Clear();
            for (int i = 0; i < StepCount; i++) completedSteps.Add(false);

            SetCurrentStep(-1);

            if (OnMissionSelected != null) OnMissionSelected(data);

            if (!data.isImplemented) return;
            TransitionTo(MissionState.Briefing);
        }

        private void UpdateStepForState(MissionState state)
        {
            if (currentMission == null || currentMission.steps == null)
            {
                SetCurrentStep(-1);
                return;
            }

            int found = -1;
            for (int i = 0; i < currentMission.steps.Count; i++)
            {
                if (IsCompleted(i)) continue;
                var step = currentMission.steps[i];
                if (step == null) continue;
                if (step.associatedState == state)
                {
                    found = i;
                    break;
                }
            }

            SetCurrentStep(found);
        }

        private void SetCurrentStep(int index)
        {
            var steps = currentMission != null ? currentMission.steps : null;
            if (steps == null || index < 0 || index >= steps.Count)
            {
                currentStepIndex = -1;
                currentStep = null;
            }
            else
            {
                currentStepIndex = index;
                currentStep = steps[index];
            }

            if (OnStepChanged != null) OnStepChanged(currentStep, currentStepIndex);
        }

        private int FindStepIndex(string stepId)
        {
            var steps = currentMission != null ? currentMission.steps : null;
            if (steps == null || string.IsNullOrEmpty(stepId)) return -1;

            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                if (step == null) continue;
                if (string.Equals(step.stepId, stepId, StringComparison.Ordinal)) return i;
            }

            return -1;
        }

        private int FindNextIncompleteStep(int afterIndex, List<MissionStepData> steps)
        {
            for (int i = afterIndex + 1; i < steps.Count; i++)
            {
                if (!IsCompleted(i)) return i;
            }

            return -1;
        }

        private bool IsCompleted(int index)
        {
            return index >= 0 && index < completedSteps.Count && completedSteps[index];
        }

        private void MarkCompleted(int index)
        {
            if (index < 0) return;
            while (completedSteps.Count <= index) completedSteps.Add(false);
            completedSteps[index] = true;
        }

        private int StepCount => currentMission != null && currentMission.steps != null ? currentMission.steps.Count : 0;

        private IMissionController GetController(string missionId)
        {
            if (string.IsNullOrEmpty(missionId)) return null;
            IMissionController controller;
            return controllers.TryGetValue(missionId, out controller) ? controller : null;
        }

        private static MissionState GetNextState(MissionState state)
        {
            switch (state)
            {
                case MissionState.Briefing: return MissionState.Gathering;
                case MissionState.Gathering: return MissionState.Experimenting;
                case MissionState.Experimenting: return MissionState.Result;
                case MissionState.Result: return MissionState.Explanation;
                case MissionState.Explanation: return MissionState.Completed;
                default: return state;
            }
        }
    }
}
