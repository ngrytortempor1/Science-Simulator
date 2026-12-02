using System;
using System.Collections.Generic;
using PlanetSurvival.Core.Interaction;
using UnityEngine;

namespace PlanetSurvival.Missions.Chemical
{
    /// <summary>
    /// ドラフトチャンバー中央に固定された反応ビーカー。注がれた薬品 2 種を
    /// <see cref="ChemicalReactionTable"/> で照合し、反応定義を <see cref="OnReactionTriggered"/> で通知する。
    /// VFX・SE・ハプティクスは本クラスから直接呼ばず、イベント購読側（Feedback 層 / <see cref="DraftChamberController"/>）が担う。
    /// </summary>
    [RequireComponent(typeof(WaterReceiver))]
    [RequireComponent(typeof(WaterContainerState))]
    public class ReactionBeaker : MonoBehaviour
    {
        /// <summary>注ぎ元（薬品ボトル）を探索する既定距離（メートル）。</summary>
        public const float DefaultSourceProbeDistance = 2.0f;

        [SerializeField] ChemicalReactionTable reactionTable = null;
        [SerializeField] WaterReceiver waterReceiver = null;
        [SerializeField] WaterContainerState containerState = null;
        [SerializeField] float sourceProbeDistance = DefaultSourceProbeDistance;

        readonly List<ChemicalType> m_Contents = new List<ChemicalType>();

        bool m_ReactionTriggered;
        bool m_IgnoredWaterLogged;
        ChemicalReactionData m_CurrentReaction;

        /// <summary>注入済みの薬品（最大 2 種、注入順）。</summary>
        public IReadOnlyList<ChemicalType> Contents => m_Contents;

        /// <summary>反応が確定したか（<see cref="ClearAndWash"/> まで true）。</summary>
        public bool IsReactionTriggered => m_ReactionTriggered;

        /// <summary>直近に確定した反応定義（未確定時は null）。</summary>
        public ChemicalReactionData CurrentReaction => m_CurrentReaction;

        /// <summary>反応が確定した時（2 種目の注入時）。未定義ペアは reactionId = None で発火する。</summary>
        public event Action<ChemicalReactionData> OnReactionTriggered;

        /// <summary>内容物を洗浄した時（VFX の停止要求に使う）。</summary>
        public event Action OnBeakerCleared;

        void Awake()
        {
            ResolveReferences();
        }

        void OnEnable()
        {
            ResolveReferences();
            if (waterReceiver != null) waterReceiver.OnWaterReceived += HandleWaterReceived;
        }

        void OnDisable()
        {
            if (waterReceiver != null) waterReceiver.OnWaterReceived -= HandleWaterReceived;
        }

        /// <summary>
        /// 内容物をリセットして洗浄状態（空・濁度 0）へ戻す。
        /// </summary>
        public void ClearAndWash()
        {
            m_Contents.Clear();
            m_ReactionTriggered = false;
            m_CurrentReaction = null;
            m_IgnoredWaterLogged = false;

            if (containerState != null) containerState.SetState(0f, 0f);

            if (OnBeakerCleared != null) OnBeakerCleared();
        }

        void HandleWaterReceived(float amount, float turbidity)
        {
            if (amount <= 0f) return;

            // 反応確定後は、洗浄（排気）まで追加の注入を受け付けない。
            if (m_ReactionTriggered)
            {
                RejectWater(amount);
                return;
            }

            var bottle = ChemicalBottle.FindPouringSource(transform.position, sourceProbeDistance);
            if (bottle == null)
            {
                // 薬品ボトル以外（泥水など）は薬品として扱わない。
                RejectWater(amount);
                return;
            }

            var type = bottle.chemicalType;

            // 1 種目は自動ロックする（同じ薬品の注ぎ足しは無視する）。
            if (m_Contents.Count == 1 && m_Contents[0] == type)
            {
                RejectWater(amount);
                return;
            }

            m_Contents.Add(type);

            // 2 種目が入った時点で照合・発火する。
            if (m_Contents.Count >= 2) TriggerReaction();
        }

        void TriggerReaction()
        {
            m_ReactionTriggered = true;

            if (reactionTable != null)
            {
                m_CurrentReaction = reactionTable.Lookup(m_Contents[0], m_Contents[1]);
            }
            else
            {
                m_CurrentReaction = CreateUndefinedReaction(m_Contents[0], m_Contents[1]);
                Debug.LogWarning("[ReactionBeaker] ChemicalReactionTable が未設定です。未定義ペアとして扱います。", this);
            }

            if (OnReactionTriggered != null) OnReactionTriggered(m_CurrentReaction);
        }

        /// <summary>
        /// 受け付けない注水を容器から取り除く。<see cref="WaterReceiver"/> が先に加算しているため、
        /// 同量を減算して液量の水増しを防ぐ（濁度の加重平均は完全には戻らないが表示上のみの差異）。
        /// </summary>
        /// <param name="amount">取り除く正規化水量。</param>
        void RejectWater(float amount)
        {
            if (!m_IgnoredWaterLogged)
            {
                m_IgnoredWaterLogged = true;
                Debug.Log("[ReactionBeaker] 薬品以外の注水、または確定後の注水を受け付けませんでした（液量を戻します）。", this);
            }

            if (containerState != null) containerState.RemoveWater(amount);
        }

        static ChemicalReactionData CreateUndefinedReaction(ChemicalType a, ChemicalType b)
        {
            return new ChemicalReactionData
            {
                reactionId = ChemicalReactionId.None,
                typeA = a,
                typeB = b,
                reactionName = ChemicalReactionTable.UndefinedReactionName,
                bubbleIntensity = 0f,
                useSteam = false,
                useHeaterGlow = false,
                useSplash = false,
                isDangerous = false
            };
        }

        void ResolveReferences()
        {
            if (waterReceiver == null) waterReceiver = GetComponent<WaterReceiver>();
            if (containerState == null) containerState = GetComponentInParent<WaterContainerState>();

            if (sourceProbeDistance <= 0f) sourceProbeDistance = DefaultSourceProbeDistance;
        }
    }
}
