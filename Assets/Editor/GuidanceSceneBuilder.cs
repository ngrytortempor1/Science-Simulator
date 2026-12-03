// -----------------------------------------------------------------------------
// GuidanceSceneBuilder.cs  (DS チュートリアル Phase 2)
//
// 役割:
//   ・Services/Guide に WaypointMarkerController / HighlightController / OffscreenIndicator を追加し、
//     GuideManager の 3 フィールド（markerController / highlightController / offscreenIndicator）へ配線する
//   ・Phase 2 で使う targetId の一覧を正本として公開する（アンカー配置は
//     PlanetSurvivalSceneBuilder.BuildGuidanceAnchors が BuildContext の参照で行う）
//
// 制約:
//   ・.unity / .prefab の YAML を直接編集しない（このスクリプトは PlanetSurvivalSceneBuilder から呼ぶ）
//   ・マーカー・矢印・ミニビーコンのプリミティブとマテリアルはランタイム側がコード生成する
//     （ここでは .mat アセットを作らない）
//   ・シーン探索は増やさない（BuildContext の参照のみを使う）
// -----------------------------------------------------------------------------

using PlanetSurvival.Guidance;
using UnityEngine;

namespace PlanetSurvival.EditorTools
{
    /// <summary>
    /// Phase 2（視覚誘導）の targetId 定義とマーカー類の配線を行う Editor 専用ビルダー。
    /// <see cref="PlanetSurvivalSceneBuilder.BuildGuidanceSystem"/> から呼ばれる。
    /// </summary>
    public static class GuidanceSceneBuilder
    {
        // ---- データ側（GuideSequenceAssetBuilder）が使う targetId と同じ文字列 ----
        public const string TargetConsole = "Console";
        public const string TargetMaterialArea = "MaterialArea";
        public const string TargetFilterTube = "FilterTube";
        public const string TargetFilterTubeOpening = "FilterTubeOpening";
        public const string TargetItemCloth = "Item_Cloth";
        public const string TargetItemSand = "Item_Sand";
        public const string TargetItemPebble = "Item_Pebble";
        public const string TargetItemMuddyBottle = "Item_MuddyBottle";
        public const string TargetDistillationUnit = "DistillationUnit";
        public const string TargetHeaterPlate = "HeaterPlate";
        public const string TargetPowerButton = "PowerButton";
        public const string TargetWorkbench = "Workbench";

        /// <summary>Phase 2 で配置を試みる全 targetId（P2-5 の照合に使う）。</summary>
        public static readonly string[] AllTargetIds =
        {
            TargetConsole, TargetMaterialArea, TargetFilterTube, TargetFilterTubeOpening,
            TargetItemCloth, TargetItemSand, TargetItemPebble, TargetItemMuddyBottle,
            TargetDistillationUnit, TargetHeaterPlate, TargetPowerButton, TargetWorkbench
        };

        /// <summary>
        /// Services/Guide に視覚誘導コンポーネントを追加し、GuideManager の 3 フィールドへ配線する。
        /// </summary>
        /// <param name="guideRoot">Services/Guide の Transform。</param>
        /// <param name="guide">配線先の GuideManager。</param>
        public static void BuildMarkers(Transform guideRoot, GuideManager guide)
        {
            if (guideRoot == null || guide == null)
            {
                Debug.LogWarning("[SceneBuilder] GuideManager または Services/Guide が無いため、視覚誘導を配線できません。");
                return;
            }

            var waypoint = guideRoot.gameObject.AddComponent<WaypointMarkerController>();
            var highlight = guideRoot.gameObject.AddComponent<HighlightController>();
            var indicator = guideRoot.gameObject.AddComponent<OffscreenIndicator>();

            // フィールド名は GuideManager の [SerializeField] 名と完全一致させること
            PlanetSurvivalSceneBuilder.SetGuideVisualField(guide, "markerController", waypoint);
            PlanetSurvivalSceneBuilder.SetGuideVisualField(guide, "highlightController", highlight);
            PlanetSurvivalSceneBuilder.SetGuideVisualField(guide, "offscreenIndicator", indicator);

            Debug.Log("[SceneBuilder] 視覚誘導コンポーネントを配線しました: Services/Guide に " +
                      "WaypointMarkerController / HighlightController / OffscreenIndicator" +
                      "（GuideManager の markerController / highlightController / offscreenIndicator）");
        }

        /// <summary>
        /// Services/Guide に <see cref="GuideAudioPlayer"/>（2D 専用 AudioSource を持つ再生器）を追加し、
        /// GuideManager の guideAudioPlayerHost フィールドへ配線する。
        /// 既存の視覚誘導 3 フィールド配線には触れない。
        /// </summary>
        /// <param name="guideRoot">Services/Guide の Transform（GuideManager と同じ GameObject）。</param>
        /// <param name="guide">配線先の GuideManager。</param>
        public static void BuildAudioPlayer(Transform guideRoot, GuideManager guide)
        {
            if (guideRoot == null || guide == null)
            {
                Debug.LogWarning("[SceneBuilder] GuideManager または Services/Guide が無いため、ガイド音声を配線できません。");
                return;
            }

            var player = guideRoot.GetComponent<GuideAudioPlayer>();
            if (player == null) player = guideRoot.gameObject.AddComponent<GuideAudioPlayer>();

            // フィールド名は GuideManager の [SerializeField] 名と完全一致させること
            PlanetSurvivalSceneBuilder.SetGuideVisualField(guide, "guideAudioPlayerHost", guideRoot);

            Debug.Log("[SceneBuilder] ガイド音声プレイヤーを配線しました: Services/Guide に " +
                      "GuideAudioPlayer（GuideManager の guideAudioPlayerHost）");
        }
    }
}
