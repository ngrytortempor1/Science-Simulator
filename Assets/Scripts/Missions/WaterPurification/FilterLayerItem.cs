using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PlanetSurvival.Missions.WaterPurification
{
    /// <summary>
    /// つかめるろ過資材（布・砂・小石）の識別コンポーネント。
    /// <see cref="XRGrabInteractable"/> と <c>ResettableObject</c> に共存して付与する。
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class FilterLayerItem : MonoBehaviour
    {
        /// <summary>この資材が対応するろ過層の種別。</summary>
        public FilterLayerType layerType;

        /// <summary>プレイヤーに把持された（＝収集された）ことがあるか。Gathering 達成判定に使う。</summary>
        public bool IsCollected { get; private set; }

        /// <summary>初回把持時に 1 回だけ発火する。</summary>
        public event Action<FilterLayerItem> OnCollected;

        XRGrabInteractable m_GrabInteractable;

        void Awake()
        {
            m_GrabInteractable = GetComponent<XRGrabInteractable>();
        }

        void OnEnable()
        {
            if (m_GrabInteractable != null)
                m_GrabInteractable.selectEntered.AddListener(HandleSelectEntered);
        }

        void OnDisable()
        {
            if (m_GrabInteractable != null)
                m_GrabInteractable.selectEntered.RemoveListener(HandleSelectEntered);
        }

        /// <summary>
        /// 収集フラグを未収集状態へ戻す（Gathering やり直し・ミッションリセット用）。
        /// </summary>
        public void ResetCollected()
        {
            IsCollected = false;
        }

        void HandleSelectEntered(SelectEnterEventArgs args)
        {
            if (IsCollected)
                return;

            IsCollected = true;
            OnCollected?.Invoke(this);
        }
    }
}
