using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Missions.WaterPurification
{
    /// <summary>
    /// ろ過筒の 3 層ソケット。層種別と 1 段下の装着状況を検証し、布 → 砂 → 小石の順序を強制する。
    /// </summary>
    public class FilterLayerSocket : XRSocketInteractor
    {
        /// <summary>このソケットが受け付ける層種別。</summary>
        public FilterLayerType requiredLayer;

        /// <summary>1 段下のソケット。<see cref="FilterLayerType.Cloth"/> ソケットは null。</summary>
        public FilterLayerSocket prerequisiteSocket;

        /// <summary>層種別違い・順序違いのアイテムが近づいた時に発火する（引数は試行されたアイテム。識別できなければ null）。</summary>
        public event Action<FilterLayerItem> OnInvalidLayerAttempted;

        const float k_InvalidHintCooldownSeconds = 2.5f;

        FilterLayerItem m_LastReportedItem;
        float m_NextReportTime;

        /// <summary>
        /// ホバー可否。層種別が一致し、かつ前提ソケットが装着済みの時のみ true。
        /// </summary>
        public override bool CanHover(IXRHoverInteractable interactable)
        {
            if (!base.CanHover(interactable))
                return false;

            var item = ResolveLayerItem(interactable.transform);
            if (IsOrderSatisfied(item))
                return true;

            ReportInvalidAttempt(item);
            return false;
        }

        /// <summary>
        /// 選択可否。<c>CanHover</c> と同じ検証を行い、条件を満たした時のみ true。
        /// </summary>
        public override bool CanSelect(IXRSelectInteractable interactable)
        {
            if (!base.CanSelect(interactable))
                return false;

            var item = ResolveLayerItem(interactable.transform);
            if (IsOrderSatisfied(item))
                return true;

            ReportInvalidAttempt(item);
            return false;
        }

        bool IsOrderSatisfied(FilterLayerItem item)
        {
            if (item == null || item.layerType != requiredLayer)
                return false;

            return prerequisiteSocket == null || prerequisiteSocket.hasSelection;
        }

        static FilterLayerItem ResolveLayerItem(Transform target)
        {
            if (target == null)
                return null;

            return target.GetComponentInParent<FilterLayerItem>();
        }

        void ReportInvalidAttempt(FilterLayerItem item)
        {
            if (item != null && item == m_LastReportedItem && Time.unscaledTime < m_NextReportTime)
                return;

            m_LastReportedItem = item;
            m_NextReportTime = Time.unscaledTime + k_InvalidHintCooldownSeconds;
            OnInvalidLayerAttempted?.Invoke(item);
        }
    }
}
