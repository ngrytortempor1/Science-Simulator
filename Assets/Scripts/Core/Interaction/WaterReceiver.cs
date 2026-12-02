using System;
using UnityEngine;

namespace PlanetSurvival.Core.Interaction
{
    /// <summary>
    /// 液体の受入口。トリガーコライダーと組み合わせて使い、受け取った量と濁度をイベントで通知する。
    /// </summary>
    public class WaterReceiver : MonoBehaviour
    {
        [SerializeField] private WaterContainerState targetContainer;
        [SerializeField] private float capacity = 1f;

        /// <summary>液体を受け取った時 (amount, turbidity)。</summary>
        public event Action<float, float> OnWaterReceived;

        private void Awake()
        {
            if (targetContainer == null) targetContainer = GetComponentInParent<WaterContainerState>();
        }

        /// <summary>
        /// 現在この受入口が液体を受け取れるか。
        /// </summary>
        /// <returns>受入可能なら true。紐づく容器が満水なら false。</returns>
        public bool CanReceive()
        {
            if (!isActiveAndEnabled) return false;
            if (targetContainer == null) return true;
            return targetContainer.waterAmount < Mathf.Clamp01(capacity) - 0.0001f;
        }

        /// <summary>
        /// 液体を受け取る。紐づく容器があれば加算し、OnWaterReceived を発火する。
        /// </summary>
        /// <param name="amount">受け取る正規化水量。</param>
        /// <param name="turbidity">受け取る液体の濁度。</param>
        public void ReceiveWater(float amount, float turbidity)
        {
            if (amount <= 0f) return;

            if (targetContainer != null) targetContainer.AddWater(amount, turbidity);

            if (OnWaterReceived != null) OnWaterReceived(amount, turbidity);
        }
    }
}
