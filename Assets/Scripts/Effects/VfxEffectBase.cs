using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Effects
{
    /// <summary>
    /// ランタイム生成 VFX コンポーネントの共通基底クラス。
    /// Play / Stop / SetIntensity の統一インターフェースと、生成リソースの安全な破棄を提供する。
    /// </summary>
    public abstract class VfxEffectBase : MonoBehaviour
    {
        [SerializeField, Range(0f, 2f)]
        protected float defaultIntensity = 1f;

        private readonly List<Material> m_OwnedMaterials = new List<Material>();
        private readonly List<Texture2D> m_OwnedTextures = new List<Texture2D>();
        private bool m_Initialized;

        /// <summary>現在の再生状態。</summary>
        public bool IsPlaying { get; protected set; }

        /// <summary>現在の強度（0.0 以上）。</summary>
        public float CurrentIntensity { get; protected set; } = 1f;

        protected virtual void Awake()
        {
            EnsureInitialized();
        }

        protected virtual void OnDestroy()
        {
            for (int i = 0; i < m_OwnedMaterials.Count; i++)
            {
                if (m_OwnedMaterials[i] != null)
                    Destroy(m_OwnedMaterials[i]);
            }
            m_OwnedMaterials.Clear();

            for (int i = 0; i < m_OwnedTextures.Count; i++)
            {
                if (m_OwnedTextures[i] != null)
                    Destroy(m_OwnedTextures[i]);
            }
            m_OwnedTextures.Clear();
        }

        /// <summary>エフェクトを再生する。</summary>
        public virtual void Play()
        {
            EnsureInitialized();
            IsPlaying = true;
            OnPlay();
        }

        /// <summary>エフェクトを停止する。</summary>
        public virtual void Stop()
        {
            if (!m_Initialized)
            {
                IsPlaying = false;
                return;
            }
            IsPlaying = false;
            OnStop();
        }

        /// <summary>エフェクト強度を設定する（通常 0.0〜1.0、強調時は 1.0 超も許容）。</summary>
        public virtual void SetIntensity(float intensity)
        {
            EnsureInitialized();
            CurrentIntensity = Mathf.Max(0f, intensity);
            OnIntensityChanged(CurrentIntensity);
        }

        protected void EnsureInitialized()
        {
            if (m_Initialized) return;
            m_Initialized = true;
            CurrentIntensity = Mathf.Max(0f, defaultIntensity);
            BuildEffect();
            OnIntensityChanged(CurrentIntensity);
        }

        protected Material CreateTrackedParticleMaterial(Texture2D texture, bool additive = false)
        {
            var mat = VfxRuntimeUtility.CreateParticleMaterial(texture, additive, out Texture2D fallbackTex);
            if (mat != null) m_OwnedMaterials.Add(mat);
            if (fallbackTex != null) m_OwnedTextures.Add(fallbackTex);
            return mat;
        }

        protected abstract void BuildEffect();
        protected abstract void OnPlay();
        protected abstract void OnStop();
        protected virtual void OnIntensityChanged(float intensity) { }
    }
}
