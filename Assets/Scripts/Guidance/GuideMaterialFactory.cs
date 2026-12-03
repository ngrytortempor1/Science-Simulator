using UnityEngine;
using UnityEngine.Rendering;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// ガイド用の発光マテリアルをコード生成する共通ヘルパー。
    /// .mat アセットは作らず、ランタイム（<see cref="WaypointMarkerController"/> /
    /// <see cref="HighlightController"/>）が必要なぶんだけ生成して破棄する。
    /// </summary>
    /// <remarks>
    /// シェーダはプロジェクト既定（URP なら URP Lit）を使う。発光は <c>_EmissionColor</c> を
    /// 有効化して行い、透明はサーフェス種別を Transparent に切り替えて表現する。
    /// URP 以外（Built-in）でも名前付きプロパティが無い場合は SetFloat / SetColor が無視されるだけで、
    /// 例外は出ない。
    /// </remarks>
    internal static class GuideMaterialFactory
    {
        /// <summary>光の柱のシアン（設計書 §5-1/§5-2）。</summary>
        public static readonly Color Cyan = new Color(0.302f, 0.816f, 0.882f, 1f);   // #4DD0E1

        /// <summary>地面の小物のイエロー（設計書 §5-2）。</summary>
        public static readonly Color Yellow = new Color(1f, 0.835f, 0.310f, 1f);     // #FFD54F

        /// <summary>強調時に混ぜる白（点滅のピークで明度を上げる）。</summary>
        public static readonly Color HighlightPeak = new Color(1f, 1f, 1f, 1f);

        /// <summary>
        /// 透明発光マテリアルを生成する。呼び出し側が Destroy する所有権を持つ。
        /// </summary>
        /// <param name="color">発光色（アルファは不透明度として使う）。</param>
        /// <param name="alpha">不透明度（0〜1）。</param>
        public static Material CreateEmissiveTransparent(Color color, float alpha)
        {
            var material = new Material(ResolveShader());
            material.name = "GuideBeacon_Runtime";

            // 透明（URP Lit / Built-in Standard どちらでも通用する名前付きプロパティ）
            material.SetFloat("_Surface", 1f);      // 0=Opaque / 1=Transparent
            material.SetFloat("_Blend", 0f);        // Alpha ブレンド
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            if (material.HasProperty("_Mode")) material.SetFloat("_Mode", 3f);  // Standard の Transparent

            var baseColor = new Color(color.r, color.g, color.b, Mathf.Clamp01(alpha));
            material.SetColor("_BaseColor", baseColor);
            material.SetColor("_Color", baseColor);

            // 発光（非対応シェーダなら無視されるだけ）
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", new Color(color.r, color.g, color.b) * 1.5f);

            // URP 14+ はキーワードでもシェーダバリアントを切り替えるため、明示的に立てる
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        /// <summary>
        /// 発光色だけを差し替える（<see cref="MaterialPropertyBlock"/> を経由しない検証用の簡易版）。
        /// </summary>
        /// <param name="material">対象マテリアル。</param>
        /// <param name="color">発光色。</param>
        public static void SetEmission(Material material, Color color)
        {
            if (material == null || !material.HasProperty("_EmissionColor")) return;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color);
        }

        static Shader ResolveShader()
        {
            Shader shader = null;

            // URP Lit を最優先（このプロジェクトは URP 前提）
            shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            if (shader == null)
            {
                Debug.LogWarning("[Guide] 発光マテリアル用シェーダが見つからないため、既定シェーダで生成します。");
                return Shader.Find("Hidden/InternalErrorShader");
            }

            return shader;
        }
    }
}
