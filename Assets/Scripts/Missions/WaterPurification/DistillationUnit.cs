using System;
using PlanetSurvival.Core.Interaction;
using PlanetSurvival.Core.UI;
using UnityEngine;

namespace PlanetSurvival.Missions.WaterPurification
{
    /// <summary>
    /// 蒸留装置。加熱条件の検証、8 秒の加熱タイマー、湯気・滴下パーティクル、
    /// 冷却先ビーカーへの濁度 0.0 固定注入（純水化）を担う。
    /// </summary>
    public class DistillationUnit : MonoBehaviour
    {
        const float k_Duration = 8.0f;
        const float k_SteamStartT = 0.25f;
        const float k_DripStartT = 0.35f;
        const float k_MinFlaskWaterAmount = 0.35f;
        const float k_DistillateMinWaterAmount = 0.35f;
        const float k_DistillateMaxTurbidity = 0.02f;
        const float k_BeakerDistanceTolerance = 0.25f;
        const float k_CooldownDuration = 1.5f;
        const float k_HintSeconds = 2.5f;

        [SerializeField] HeaterPlateController heaterPlate = null;
        [SerializeField] WaterContainerState flask = null;
        [SerializeField] WaterContainerState distillateBeaker = null;
        [SerializeField] Transform condenserOutlet = null;
        [SerializeField] ParticleSystem steamParticles = null;
        [SerializeField] ParticleSystem dripParticles = null;
        [SerializeField] ProximityPromptUI promptUI = null;

        float m_Elapsed;
        float m_TransferRatePerSecond;
        float m_CooldownRemaining;
        bool m_SteamStarted;
        bool m_DripStarted;

        /// <summary>加熱タイマーが動作中か。</summary>
        public bool IsDistilling { get; private set; }

        /// <summary>8 秒の加熱が完了した時に 1 回だけ発火する。</summary>
        public event Action OnDistillationCompleted;

        void OnEnable()
        {
            if (heaterPlate != null)
                heaterPlate.OnPowerButtonPressed += HandlePowerButtonPressed;
        }

        void OnDisable()
        {
            if (heaterPlate != null)
                heaterPlate.OnPowerButtonPressed -= HandlePowerButtonPressed;
        }

        void Update()
        {
            if (IsDistilling)
            {
                TickDistillation();
                return;
            }

            if (m_CooldownRemaining > 0f)
                TickCooldown();
        }

        /// <summary>
        /// 蒸留開始条件（フラスコ装着・水量・受けビーカー配置）を検証し、満たせば加熱を開始する。
        /// 条件不足時は <see cref="ProximityPromptUI"/> にヒントを表示して false を返す。
        /// </summary>
        /// <returns>加熱を開始したら true。</returns>
        public bool TryStartDistillation()
        {
            if (IsDistilling)
                return false;

            if (heaterPlate == null || heaterPlate.FlaskSocket == null || !heaterPlate.FlaskSocket.hasSelection)
            {
                ShowHint("蒸留装置", "フラスコを加熱台にセットしよう！");
                return false;
            }

            if (flask == null)
            {
                ShowHint("蒸留装置", "フラスコが見つからないよ");
                return false;
            }

            if (flask.waterAmount < k_MinFlaskWaterAmount)
            {
                ShowHint("蒸留装置", "ろ過した水をフラスコに入れよう！");
                return false;
            }

            if (!IsDistillateBeakerUnderOutlet())
            {
                ShowHint("蒸留装置", "出口の下にビーカーを置こう！");
                return false;
            }

            IsDistilling = true;
            m_Elapsed = 0f;
            m_SteamStarted = false;
            m_DripStarted = false;
            m_CooldownRemaining = 0f;
            m_TransferRatePerSecond = flask.waterAmount / (k_Duration * (1f - k_DripStartT));

            heaterPlate.SetPowerButtonState(true, false);
            heaterPlate.SetHeatingVisual(0f);
            return true;
        }

        /// <summary>
        /// 加熱タイマー・発光・パーティクル・電源ボタン色を初期状態へ戻す（ミッションリセット時）。
        /// </summary>
        public void ResetUnit()
        {
            IsDistilling = false;
            m_Elapsed = 0f;
            m_TransferRatePerSecond = 0f;
            m_CooldownRemaining = 0f;
            m_SteamStarted = false;
            m_DripStarted = false;

            StopParticles(steamParticles);
            StopParticles(dripParticles);

            if (heaterPlate != null)
            {
                heaterPlate.SetHeatingVisual(0f);
                heaterPlate.SetPowerButtonState(false, false);
            }
        }

        void HandlePowerButtonPressed()
        {
            if (IsDistilling)
                return;

            TryStartDistillation();
        }

        void TickDistillation()
        {
            m_Elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(m_Elapsed / k_Duration);

            if (heaterPlate != null)
                heaterPlate.SetHeatingVisual(t);

            if (t >= k_SteamStartT)
                StartParticles(steamParticles, ref m_SteamStarted);

            if (t >= k_DripStartT)
            {
                StartParticles(dripParticles, ref m_DripStarted);
                TransferWater(Time.deltaTime);
            }

            if (m_Elapsed >= k_Duration)
                CompleteDistillation();
        }

        void TransferWater(float deltaTime)
        {
            if (flask == null || distillateBeaker == null)
                return;

            float delta = Mathf.Min(m_TransferRatePerSecond * deltaTime, flask.waterAmount);
            if (delta <= 0f)
                return;

            flask.RemoveWater(delta);
            distillateBeaker.AddWater(delta, 0f);
        }

        void CompleteDistillation()
        {
            // 端数の取りこぼしを防ぐため残量を全て転送する（この時点で濁度 0.0 の純水のみが加算される）
            if (flask != null && distillateBeaker != null && flask.waterAmount > 0f)
            {
                float remainder = flask.waterAmount;
                flask.RemoveWater(remainder);
                distillateBeaker.AddWater(remainder, 0f);
            }

            IsDistilling = false;
            m_CooldownRemaining = k_CooldownDuration;

            StopParticles(steamParticles);
            StopParticles(dripParticles);

            if (heaterPlate != null)
                heaterPlate.SetPowerButtonState(false, true);

            OnDistillationCompleted?.Invoke();
        }

        void TickCooldown()
        {
            m_CooldownRemaining -= Time.deltaTime;

            if (heaterPlate == null)
            {
                m_CooldownRemaining = 0f;
                return;
            }

            float t = Mathf.Clamp01(m_CooldownRemaining / k_CooldownDuration);
            heaterPlate.SetHeatingVisual(t);

            if (m_CooldownRemaining <= 0f)
                m_CooldownRemaining = 0f;
        }

        bool IsDistillateBeakerUnderOutlet()
        {
            if (distillateBeaker == null || !distillateBeaker.gameObject.activeInHierarchy)
                return false;

            if (condenserOutlet == null)
                return true;

            return Vector3.Distance(distillateBeaker.transform.position, condenserOutlet.position) <= k_BeakerDistanceTolerance;
        }

        static void StartParticles(ParticleSystem particles, ref bool started)
        {
            if (started || particles == null)
                return;

            started = true;
            particles.Play();
        }

        static void StopParticles(ParticleSystem particles)
        {
            if (particles != null)
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void ShowHint(string title, string body)
        {
            if (promptUI != null)
                promptUI.ShowTemporaryHint(title, body, k_HintSeconds);
        }

        /// <summary>
        /// 受けビーカーが目標品質（水量 0.35 以上かつ濁度 0.02 以下）に達しているかを返す。
        /// </summary>
        /// <returns>飲用可能な純水が得られていれば true。</returns>
        public bool IsDistillateSafeForDrinking()
        {
            if (distillateBeaker == null)
                return false;

            // 転送を細分加算するため、境界値は 1e-3 の許容を設ける
            return distillateBeaker.waterAmount >= k_DistillateMinWaterAmount - 1e-3f &&
                   distillateBeaker.turbidity <= k_DistillateMaxTurbidity;
        }
    }
}
