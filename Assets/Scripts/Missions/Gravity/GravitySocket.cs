using System;
using System.Collections.Generic;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Missions.Gravity
{
    // 3 種の球体は同じ XRI レイヤー。別の器具を置いても吸着・課題達成しないようにする。
    sealed class GravitySocket : IDisposable
    {
        readonly XRSocketInteractor m_Socket;
        readonly XRHoverFilterDelegate m_Hover;
        readonly XRSelectFilterDelegate m_Select;

        public GravitySocket(XRSocketInteractor socket, XRGrabInteractable expected, Func<bool> available = null)
        {
            m_Socket = socket;
            if (socket == null || expected == null) return;
            m_Hover = new XRHoverFilterDelegate((_, item) =>
                ReferenceEquals(item, expected) && (available == null || available()));
            m_Select = new XRSelectFilterDelegate((_, item) =>
                ReferenceEquals(item, expected) && (available == null || available()));
            socket.hoverFilters.Add(m_Hover);
            socket.selectFilters.Add(m_Select);
        }

        public void Dispose()
        {
            if (m_Socket == null || m_Select == null) return;
            m_Socket.hoverFilters.Remove(m_Hover);
            m_Socket.selectFilters.Remove(m_Select);
        }

        public static void Release(XRGrabInteractable item)
        {
            if (item == null || !item.isSelected || item.interactionManager == null) return;
            // SelectExit のコールバックでリストが変わるので、明示的なリセット時のみコピーする。
            var selectors = new List<IXRSelectInteractor>(item.interactorsSelecting);
            foreach (var selector in selectors)
                if (selector != null && selector.interactablesSelected.Contains(item))
                    item.interactionManager.SelectExit(selector, item);
        }

        // 物理落下を待つと、リセット直後の XRI 再吸着待ち時間中に球がソケットを通り過ぎる。
        public static void Reseat(XRSocketInteractor socket, XRGrabInteractable ball)
        {
            if (socket == null || !socket.isSelectActive || ball == null || ball.isSelected) return;
            var manager = socket.interactionManager;
            if (manager != null && manager.IsSelectPossible(socket, ball))
                manager.SelectEnter((IXRSelectInteractor)socket, ball);
        }
    }
}
