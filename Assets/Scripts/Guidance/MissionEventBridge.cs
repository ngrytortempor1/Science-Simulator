using System;
using System.Collections.Generic;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Missions.WaterPurification;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// 既存ミッション基盤とガイドの唯一の接続点。既存スクリプトを一切変更せず、
    /// public イベントの購読だけでガイド用の統一イベントへ変換するアダプタ。
    /// </summary>
    /// <remarks>
    /// 購読する既存イベント（いずれも public、既存コード改変ゼロ）:
    /// <list type="bullet">
    /// <item><see cref="MissionManager.OnMissionSelected"/> / <see cref="MissionManager.OnStateChanged"/> /
    /// <see cref="MissionManager.OnStepCompleted"/> / <see cref="MissionManager.OnSessionReset"/></item>
    /// <item><see cref="FilterLayerItem.OnCollected"/> / <see cref="FiltrationUnit.OnFiltrationTargetReached"/> /
    /// <see cref="DistillationUnit.OnDistillationCompleted"/>（＋ <see cref="DistillationUnit.IsDistillateSafeForDrinking"/>）</item>
    /// <item><see cref="XRBaseInteractor.selectEntered"/>（<see cref="FilterLayerSocket"/>、
    /// <see cref="FilterLayerSocket.requiredLayer"/> で層判別）</item>
    /// </list>
    /// </remarks>
    public class MissionEventBridge : MonoBehaviour
    {
        [Header("ミッション基盤")]
        [SerializeField] MissionManager missionManager;
        [SerializeField] WaterPurificationMissionController missionController;

        [Header("ミッション 1 の public 依存（購読用）")]
        [SerializeField] FiltrationUnit filtrationUnit;
        [SerializeField] DistillationUnit distillationUnit;
        [SerializeField] FilterLayerItem[] filterLayerItems = Array.Empty<FilterLayerItem>();
        [SerializeField] XRGrabInteractable muddyWaterBottle;

        [Header("ろ過ソケット（層種別で判別）")]
        [SerializeField] FilterLayerSocket clothSocket;
        [SerializeField] FilterLayerSocket sandSocket;
        [SerializeField] FilterLayerSocket gravelSocket;

        [Header("ミッション識別子")]
        [SerializeField] string waterMissionId = "water_purification";

        /// <summary>ミッション1 の収集対象数（布・砂・小石＋泥水ボトル）。レビュー A-1。</summary>
        const int k_GatherTargetTotal = 4;
        const string k_BottleKey = "bottle";
        const int k_FilterLayerCount = 3;

        readonly HashSet<string> m_CompletedMissions = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<FilterLayerType> m_InsertedLayers = new HashSet<FilterLayerType>();
        readonly HashSet<string> m_CollectedItemKeys = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>ミッション受注（Briefing 遷移、または isImplemented なミッションの選択）。</summary>
        public event Action<string> OnMissionStarted;

        /// <summary>ミッション選択（プレビュー含む）。</summary>
        public event Action<string> OnMissionSelectedEvent;

        /// <summary>ミッション状態遷移 (previous, next)。</summary>
        public event Action<MissionState, MissionState> OnMissionStateChanged;

        /// <summary>ステップ完了 (missionId, stepId)。</summary>
        public event Action<string, string> OnMissionStepCompleted;

        /// <summary>ミッション完了 (missionId)。</summary>
        public event Action<string> OnMissionCompleted;

        /// <summary>中断／リセット (missionId。不明時は空文字)。</summary>
        public event Action<string> OnMissionInterrupted;

        /// <summary>ろ過ソケットへの装着 (layerType, completedLayerCount)。</summary>
        public event Action<FilterLayerType, int> OnLayerInserted;

        /// <summary>
        /// サブ進捗 (key, remaining, total)。key は "gather" または "rows"。
        /// </summary>
        public event Action<string, int, int> OnSubProgressChanged;

        /// <summary>
        /// 蒸留完了 (isSafeForDrinking)。false は「蒸留し直そう」のリトライパス（レビュー B-2）。
        /// </summary>
        public event Action<bool> OnDistillationFinished;

        /// <summary>収集対象の総数（布・砂・小石・泥水ボトルの 4 対象。レビュー A-1）。</summary>
        public int GatherTargetTotal { get; private set; }

        /// <summary>ミッション完了済みのミッション ID 群（全クリア判定用）。</summary>
        public IReadOnlyCollection<string> CompletedMissions => m_CompletedMissions;

        /// <summary>直近の蒸留で安全な飲み水が得られたか（未完了時は false）。</summary>
        public bool LastDistillationSafe { get; private set; }

        void OnEnable()
        {
            if (missionManager != null)
            {
                missionManager.OnMissionSelected += HandleMissionSelected;
                missionManager.OnStateChanged += HandleStateChanged;
                missionManager.OnStepCompleted += HandleStepCompletedEvent;
                missionManager.OnSessionReset += HandleSessionReset;
            }

            if (filterLayerItems != null)
            {
                for (int i = 0; i < filterLayerItems.Length; i++)
                {
                    var item = filterLayerItems[i];
                    if (item != null) item.OnCollected += HandleLayerItemCollected;
                }
            }

            if (filtrationUnit != null) filtrationUnit.OnFiltrationTargetReached += HandleFiltrationTargetReached;
            if (distillationUnit != null) distillationUnit.OnDistillationCompleted += HandleDistillationCompleted;
            if (muddyWaterBottle != null) muddyWaterBottle.selectEntered.AddListener(HandleMuddyBottleSelected);

            SubscribeSocket(clothSocket);
            SubscribeSocket(sandSocket);
            SubscribeSocket(gravelSocket);

            PublishGatherProgress();
        }

        void OnDisable()
        {
            if (missionManager != null)
            {
                missionManager.OnMissionSelected -= HandleMissionSelected;
                missionManager.OnStateChanged -= HandleStateChanged;
                missionManager.OnStepCompleted -= HandleStepCompletedEvent;
                missionManager.OnSessionReset -= HandleSessionReset;
            }

            if (filterLayerItems != null)
            {
                for (int i = 0; i < filterLayerItems.Length; i++)
                {
                    var item = filterLayerItems[i];
                    if (item != null) item.OnCollected -= HandleLayerItemCollected;
                }
            }

            if (filtrationUnit != null) filtrationUnit.OnFiltrationTargetReached -= HandleFiltrationTargetReached;
            if (distillationUnit != null) distillationUnit.OnDistillationCompleted -= HandleDistillationCompleted;
            if (muddyWaterBottle != null) muddyWaterBottle.selectEntered.RemoveListener(HandleMuddyBottleSelected);

            UnsubscribeSocket(clothSocket);
            UnsubscribeSocket(sandSocket);
            UnsubscribeSocket(gravelSocket);
        }

        // ------------------------------------------------------------------
        // ミッション基盤（MissionManager の 4 public イベントの読み替え）
        // ------------------------------------------------------------------

        void HandleMissionSelected(MissionData data)
        {
            if (data == null) return;

            OnMissionSelectedEvent?.Invoke(data.missionId);

            // 「ミッション受注」= isImplemented なミッションの選択（Briefing 遷移は続けて OnStateChanged で来る）
            if (data.isImplemented) OnMissionStarted?.Invoke(data.missionId);
        }

        void HandleStateChanged(MissionState previous, MissionState next)
        {
            string missionId = missionManager != null && missionManager.CurrentMission != null
                ? missionManager.CurrentMission.missionId
                : WaterMissionIdOrDefault;

            OnMissionStateChanged?.Invoke(previous, next);

            switch (next)
            {
                case MissionState.Briefing:
                    OnMissionStarted?.Invoke(missionId);
                    break;
                case MissionState.Completed:
                    if (!string.IsNullOrEmpty(missionId)) m_CompletedMissions.Add(missionId);
                    OnMissionCompleted?.Invoke(missionId);
                    break;
                case MissionState.Idle:
                    OnMissionInterrupted?.Invoke(previous != MissionState.Idle ? missionId : string.Empty);
                    break;
            }

            if (next == MissionState.Gathering)
            {
                m_InsertedLayers.Clear();
                SyncCollectedItems();
                PublishGatherProgress();
            }
        }

        void HandleStepCompletedEvent(string completedStepId)
        {
            // AdvanceStep のイベント元は 3 ミッションで共通。選択中の実験の ID を保つ。
            var mission = missionManager != null ? missionManager.CurrentMission : null;
            if (mission == null) return;
            OnMissionStepCompleted?.Invoke(mission.missionId, completedStepId);

            if (string.Equals(completedStepId, WaterPurificationMissionController.StepAssembleFilter, StringComparison.Ordinal))
            {
                PublishRowProgress();
            }
        }

        void HandleSessionReset()
        {
            m_InsertedLayers.Clear();
            m_CollectedItemKeys.Clear();
            LastDistillationSafe = false;
            OnMissionInterrupted?.Invoke(string.Empty);
            PublishGatherProgress();
            PublishRowProgress();
        }

        // ------------------------------------------------------------------
        // ミッション 1 の sub 進捗（レビュー A-1 / A-2）
        // ------------------------------------------------------------------

        void HandleLayerItemCollected(FilterLayerItem item)
        {
            if (item == null) return;

            m_CollectedItemKeys.Add("layer:" + (int)item.layerType);
            PublishGatherProgress();
        }

        void HandleMuddyBottleSelected(SelectEnterEventArgs args)
        {
            m_CollectedItemKeys.Add(k_BottleKey);
            PublishGatherProgress();
        }

        void HandleFiltrationTargetReached()
        {
            PublishRowProgress();
        }

        void HandleDistillationCompleted()
        {
            bool safe = distillationUnit != null && distillationUnit.IsDistillateSafeForDrinking();
            LastDistillationSafe = safe;
            OnDistillationFinished?.Invoke(safe);
        }

        void HandleSocketSelectEntered(FilterLayerType layer)
        {
            m_InsertedLayers.Add(layer);
            OnLayerInserted?.Invoke(layer, m_InsertedLayers.Count);
            PublishRowProgress();
        }

        /// <summary>
        /// 収集進捗を発火する。対象は「布・砂・小石」＋「泥水ボトル」の 4 点（レビュー A-1）。
        /// 総数は配線状況に依存させない（泥水ボトルの参照が未配線でも 4 のまま数える）。
        /// </summary>
        public void PublishGatherProgress()
        {
            SyncCollectedItems();

            int total = Mathf.Max(k_GatherTargetTotal, GatherTargetTotal);
            int collected = 0;
            for (int i = 0; i < (filterLayerItems != null ? filterLayerItems.Length : 0); i++)
            {
                if (filterLayerItems[i] != null && filterLayerItems[i].IsCollected) collected++;
            }
            if (m_CollectedItemKeys.Contains(k_BottleKey)) collected++;

            OnSubProgressChanged?.Invoke("gather", Mathf.Max(0, total - collected), total);
        }

        void PublishRowProgress()
        {
            // ろ過筒の 3 層のうち装着済みの数（設計書 M1_02〜M1_04 の分割進行に対応）。
            // ソケット参照が未配線でも進むよう、FiltrationUnit.IsFilterReady も併用する。
            SyncInsertedLayers();
            bool filterReady = filtrationUnit != null && filtrationUnit.IsFilterReady;
            int inserted = filterReady ? k_FilterLayerCount : m_InsertedLayers.Count;
            OnSubProgressChanged?.Invoke("rows", Mathf.Max(0, k_FilterLayerCount - inserted), k_FilterLayerCount);
        }

        void SyncInsertedLayers()
        {
            AddInsertedIfSelected(clothSocket, FilterLayerType.Cloth);
            AddInsertedIfSelected(sandSocket, FilterLayerType.Sand);
            AddInsertedIfSelected(gravelSocket, FilterLayerType.Gravel);
        }

        void AddInsertedIfSelected(FilterLayerSocket socket, FilterLayerType layer)
        {
            if (socket != null && socket.hasSelection) m_InsertedLayers.Add(layer);
        }

        void SyncCollectedItems()
        {
            m_CollectedItemKeys.RemoveWhere(key =>
                key.StartsWith("layer:", StringComparison.Ordinal) || key == k_BottleKey);

            if (filterLayerItems != null)
            {
                for (int i = 0; i < filterLayerItems.Length; i++)
                {
                    var item = filterLayerItems[i];
                    if (item == null) continue;
                    if (item.IsCollected) m_CollectedItemKeys.Add("layer:" + (int)item.layerType);
                }
            }

            GatherTargetTotal = k_GatherTargetTotal;
        }

        // ------------------------------------------------------------------
        // ソケット購読（参照は SceneBuilder 配線。未配線でも警告を出さずに動作する）
        // ------------------------------------------------------------------

        void SubscribeSocket(FilterLayerSocket socket)
        {
            if (socket == null) return;

            var events = socket.selectEntered;
            if (events == null) return;

            if (socket == clothSocket) events.AddListener(HandleClothSocketEntered);
            else if (socket == sandSocket) events.AddListener(HandleSandSocketEntered);
            else if (socket == gravelSocket) events.AddListener(HandleGravelSocketEntered);
        }

        void UnsubscribeSocket(FilterLayerSocket socket)
        {
            if (socket == null) return;

            var events = socket.selectEntered;
            if (events == null) return;

            if (socket == clothSocket) events.RemoveListener(HandleClothSocketEntered);
            else if (socket == sandSocket) events.RemoveListener(HandleSandSocketEntered);
            else if (socket == gravelSocket) events.RemoveListener(HandleGravelSocketEntered);
        }

        void HandleClothSocketEntered(SelectEnterEventArgs args) => HandleSocketSelectEntered(FilterLayerType.Cloth);

        void HandleSandSocketEntered(SelectEnterEventArgs args) => HandleSocketSelectEntered(FilterLayerType.Sand);

        void HandleGravelSocketEntered(SelectEnterEventArgs args) => HandleSocketSelectEntered(FilterLayerType.Gravel);

        string WaterMissionIdOrDefault =>
            string.IsNullOrEmpty(waterMissionId) ? "water_purification" : waterMissionId;
    }
}
