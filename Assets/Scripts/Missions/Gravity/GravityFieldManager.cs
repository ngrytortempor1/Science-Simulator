using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// 現在の <see cref="GravityType"/> を保持し、登録された <see cref="GravityAffectedBody"/> へ
    /// 重力ベクトルを供給する。設計 1-1 の通り <c>Physics.gravity</c> は絶対に変更しない
    /// （XR Rig・他オブジェクトへの副作用を防ぐため）。
    /// </summary>
    public class GravityFieldManager : MonoBehaviour
    {
        [SerializeField] GravityType initialGravityType = GravityType.Earth;

        readonly List<GravityAffectedBody> m_Bodies = new List<GravityAffectedBody>();

        /// <summary>現在の重力種別。</summary>
        public GravityType CurrentGravityType { get; private set; }

        /// <summary>現在の重力加速度ベクトル（<c>Vector3.down * GetAcceleration(CurrentGravityType)</c>）。</summary>
        public Vector3 CurrentGravityVector
        {
            get { return Vector3.down * GravityPresets.GetAcceleration(CurrentGravityType); }
        }

        /// <summary>重力切替時 (type, acceleration)。同じ種別への再設定では発火しない。</summary>
        public event Action<GravityType, float> OnGravityChanged;

        /// <summary>登録中の影響対象数（デバッグ・検証用）。</summary>
        public int RegisteredBodyCount
        {
            get { return m_Bodies.Count; }
        }

        void Awake()
        {
            CurrentGravityType = initialGravityType;
        }

        /// <summary>
        /// 重力の影響を受ける Rigidbody を登録する。重複登録は無視する。
        /// </summary>
        /// <param name="body">登録する対象。</param>
        public void Register(GravityAffectedBody body)
        {
            if (body == null || m_Bodies.Contains(body))
            {
                return;
            }

            m_Bodies.Add(body);
        }

        /// <summary>
        /// 重力の影響対象から除外する。
        /// </summary>
        /// <param name="body">除外する対象。</param>
        public void Unregister(GravityAffectedBody body)
        {
            if (body == null)
            {
                return;
            }

            m_Bodies.Remove(body);
        }

        /// <summary>
        /// 重力種別を切り替え、登録対象へ <see cref="OnGravityChanged"/> を通知する。
        /// <c>Physics.gravity</c> には触らない。
        /// </summary>
        /// <param name="type">切り替え後の重力種別。</param>
        public void SetGravity(GravityType type)
        {
            if (CurrentGravityType == type)
            {
                return;
            }

            CurrentGravityType = type;
            if (OnGravityChanged != null)
            {
                OnGravityChanged(type, GravityPresets.GetAcceleration(type));
            }
        }
    }
}
