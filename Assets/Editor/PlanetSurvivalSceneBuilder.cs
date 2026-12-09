// -----------------------------------------------------------------------------
// PlanetSurvivalSceneBuilder.cs  (W3-01)
//
// 役割:
//   ・シーン Assets/Scenes/PlanetSurvivalMain.unity の一括自動生成
//   ・ScriptableObject（MissionRegistry / Mission 01〜03）の生成と登録
//   ・URP マテリアル（ASSET_SPEC.md 第 2 節の 14 スロット）の生成
//   ・XROrigin / テレポート + スナップターン + スティック連続移動 / XR Device Simulator の配置
//   ・拠点コンソール + ミッション選択 UI（World Space Canvas）の配置
//   ・実験装置一式（ろ過装置・蒸留装置・容器・ろ過資材）の配置
//   ・Assets/Art/Models/<assetName>.fbx があればそれを、無ければ ASSET_SPEC.md の
//     寸法どおりのプリミティブでフォールバック生成する
//
// 実行方法:
//   Editor メニュー : PlanetSurvival/Build Main Scene
//   batchmode       : Unity -batchmode -nographics -quit -projectPath <ProjectPath>
//                     -executeMethod PlanetSurvival.EditorTools.PlanetSurvivalSceneBuilder.BuildSceneFromCli
//                     -logFile build_scene.log
//   （-executeMethod には名前空間を含めた完全修飾名が必要。
//     IMPLEMENTATION_PLAN.md 第 2.7 節のとおり名前空間は PlanetSurvival.EditorTools）
//
// 依存する公開 API 契約: IMPLEMENTATION_PLAN.md 第 2 節（W1 Core / W2 WaterPurification）
// 本ファイルは Assets/Editor 配下のためビルド対象外。他ファイルの生成・変更は行わない。
// -----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Interaction;
using PlanetSurvival.Core.Locomotion;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Core.UI;
using PlanetSurvival.Effects;
using PlanetSurvival.Feedback;
using PlanetSurvival.Guidance;
using PlanetSurvival.Missions.Chemical;
using PlanetSurvival.Missions.Gravity;
using PlanetSurvival.Missions.WaterPurification;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace PlanetSurvival.EditorTools
{
    /// <summary>
    /// シーン・ScriptableObject・マテリアル・XRI リグを一括生成する Editor 専用ビルダー。
    /// </summary>
    public static class PlanetSurvivalSceneBuilder
    {
        // =====================================================================
        // 定数
        // =====================================================================

        const string k_SceneFolder = "Assets/Scenes";
        const string k_ScenePath = k_SceneFolder + "/PlanetSurvivalMain.unity";
        const string k_ScriptableObjectFolder = "Assets/ScriptableObjects";
        const string k_MaterialFolder = "Assets/Art/Materials";
        const string k_ModelFolder = "Assets/Art/Models";
        const string k_FontFolder = "Assets/Art/Fonts";

        // TMP デフォルトフォント保証（TMP Essential Resources 未導入対策）
        const string k_TmpEssentialPackageFileName = "TMP Essential Resources.unitypackage";
        const string k_UguiPackageCachePrefix = "com.unity.ugui@";
        const string k_UguiEmbeddedPackageFolder = "Packages/com.unity.ugui";
        const string k_LiberationSansSdfPath =
            "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        // プロジェクト内フォント（M PLUS 1p / OFL）。これが最優先のフォント供給元。
        const string k_ProjectFontRegularPath = k_FontFolder + "/MPLUS1p-Regular.ttf";
        const string k_ProjectFontBoldPath = k_FontFolder + "/MPLUS1p-Bold.ttf";
        const string k_ProjectFontRegularName = "MPLUS1p-Regular";
        const string k_ProjectFontBoldName = "MPLUS1p-Bold";

        // FontAssetSetup（Assets/Editor/FontAssetSetup.cs）が事前生成しておく保存済みフォントアセット。
        // これが存在すれば生成を試みずに読み込んで使う（最優先の供給元）。
        const string k_ProjectFontAssetRegularPath = k_FontFolder + "/" + k_ProjectFontRegularName + " SDF.asset";
        const string k_ProjectFontAssetBoldPath = k_FontFolder + "/" + k_ProjectFontBoldName + " SDF.asset";
        const int k_FontSamplingPointSize = 90;
        const int k_FontAtlasPadding = 9;
        const int k_FontAtlasSize = 1024;
        const string k_DynamicPopulationModeName = "Dynamic";
        const string k_SdfRenderModeName = "SDFAA";

        // 日本語グリフを持つ OS フォント（優先順。Yu Gothic UI → Yu Gothic → Meiryo）
        static readonly string[] k_OsFontCandidates = { "Yu Gothic UI", "Yu Gothic", "Meiryo" };

        // マテリアルスロット名（ASSET_SPEC.md 第 2 節。綴り変更禁止）
        const string MatLiquidWater = "Mat_Liquid_Water";
        const string MatHeaterGlow = "Mat_Heater_Glow";
        const string MatButtonPower = "Mat_Button_Power";
        const string MatGlassClear = "Mat_Glass_Clear";
        const string MatMetalStand = "Mat_Metal_Stand";
        const string MatMetalDark = "Mat_Metal_Dark";
        const string MatMetalCap = "Mat_Metal_Cap";
        const string MatRubberStopper = "Mat_Rubber_Stopper";
        const string MatFilterCloth = "Mat_Filter_Cloth";
        const string MatFilterSand = "Mat_Filter_Sand";
        const string MatFilterGravel = "Mat_Filter_Gravel";
        const string MatBaseBody = "Mat_Base_Body";
        const string MatAccentCyan = "Mat_Accent_Cyan";
        const string MatPlanetRock = "Mat_Planet_Rock";
        const string MatTargetRing = "Mat_Target_Ring";
        const string MatRubber = "Mat_Rubber";

        // 必須子オブジェクト名（ASSET_SPEC.md 第 2 節 / ARCHITECTURE.md 第 13 節の契約）
        const string LiquidMeshName = "LiquidMesh";
        const string PowerButtonMeshName = "PowerButtonMesh";

        const string UrpLitShaderName = "Universal Render Pipeline/Lit";

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // シーン空間レイアウト（ARCHITECTURE.md 10.3）
        static readonly Vector3 SpawnPosition = new Vector3(0f, 0.01f, -1.6f);
        static readonly Vector3 ConsolePosition = new Vector3(0f, 0.01f, 1.4f);
        static readonly Vector3 WorkbenchPosition = new Vector3(2.4f, 0.01f, 0.2f);
        static readonly Vector3 WaterTankPosition = new Vector3(-6.5f, 0f, 5.5f);
        const float k_WaterTankYaw = 140f;
        static readonly Vector3 SupplyAreaPosition = new Vector3(-4.5f, 0f, 7.5f);
        const float k_GroundSize = 60f;
        const float k_BasePlatformSize = 8f;

        // 実験装置レイアウト（ARCHITECTURE.md 7.2 / 7.3: 作業台ローカル座標）
        const float k_WorkbenchTopY = 0.85f;
        static readonly Vector3 FiltrationUnitLocal = new Vector3(-0.50f, k_WorkbenchTopY, 0f);
        static readonly Vector3 DistillationUnitLocal = new Vector3(0.20f, k_WorkbenchTopY, 0f);
        static readonly Vector3 HeaterSocketLocal = new Vector3(0f, 0.060f, 0f);
        static readonly Vector3 CondenserLocal = new Vector3(0.260f, 0f, 0f);
        static readonly Vector3 CondenserOutletLocal = new Vector3(0.450f, 0.150f, 0f);
        static readonly Vector3 DistillateBeakerLocal = new Vector3(0.650f, k_WorkbenchTopY, 0f);
        const float k_SocketClothY = 0.200f;
        const float k_SocketSandY = 0.225f;
        const float k_SocketGravelY = 0.290f;
        const float k_BeakerSocketY = 0.015f;
        const float k_FilterTopReceiverY = 0.400f;
        const float k_FilterTopReceiverRadius = 0.065f;
        const float k_FilterNozzleY = 0.160f;

        // フォールバック寸法（ASSET_SPEC.md 第 3 節の W×H×D）
        static readonly Vector3 SizeFilterTube = new Vector3(0.18f, 0.42f, 0.18f);
        static readonly Vector3 SizeReceivingBeaker = new Vector3(0.10f, 0.12f, 0.10f);
        static readonly Vector3 SizeMuddyWaterBottle = new Vector3(0.09f, 0.22f, 0.09f);
        static readonly Vector3 SizeFilterCloth = new Vector3(0.088f, 0.020f, 0.088f);
        static readonly Vector3 SizeFilterSand = new Vector3(0.088f, 0.060f, 0.088f);
        static readonly Vector3 SizeFilterGravel = new Vector3(0.088f, 0.060f, 0.088f);
        static readonly Vector3 SizeDistillationFlask = new Vector3(0.14f, 0.24f, 0.14f);
        static readonly Vector3 SizeCondenserTube = new Vector3(0.38f, 0.30f, 0.12f);
        static readonly Vector3 SizeHeaterPlate = new Vector3(0.24f, 0.06f, 0.24f);
        static readonly Vector3 SizeMissionConsole = new Vector3(1.40f, 1.65f, 0.65f);
        static readonly Vector3 SizeLabWorkbench = new Vector3(1.80f, 0.85f, 0.80f);
        static readonly Vector3 SizePlanetRock = new Vector3(1.60f, 1.10f, 1.40f);
        static readonly Vector3 SizeWaterSourceTank = new Vector3(1.20f, 1.40f, 1.00f);

        // ---- W6 追加: 重力／化学ステーション（計画 §3.2 / §3.3 / C-6 の座標） ----
        static readonly Vector3 GravityStationPosition = new Vector3(-2.4f, 0.01f, 0.2f);
        static readonly Vector3 ChemicalStationPosition = new Vector3(-2.4f, 0.01f, -1.8f);
        const float k_StationYaw = 90f;

        static readonly Vector3 SizeGravityFrame = new Vector3(0.90f, 2.20f, 0.50f);
        static readonly Vector3 SizeTargetRing = new Vector3(0.90f, 0.90f, 0.12f);
        static readonly Vector3 SizeDraftChamber = new Vector3(0.90f, 0.55f, 0.60f);
        static readonly Vector3 SizeChemicalBottle = new Vector3(0.07f, 0.16f, 0.07f);
        static readonly Vector3 SizeReactionBeaker = new Vector3(0.12f, 0.14f, 0.12f);
        static readonly Vector3 SizeSpringDoll = new Vector3(0.10f, 0.26f, 0.10f);

        // 重力フレームの配置。設計 1-3 の落下距離 2.0m を確保するため、フレームは作業台の天板ではなく
        // 床（ステーション直下）へ置き、落下経路が作業台に干渉しない位置へ逃がす。
        // フレームの支柱（幅 0.90 の両端）が実験台（x ±0.90）に食い込まない位置へ置く。
        const float k_GravityFrameLocalX = -1.45f;
        const float k_GravityFrameLocalZ = -0.05f;
        const float k_DropSocketWorldHeight = 2.0f;

        // 重力フレーム内の必須子オブジェクト（FBX に無くても同名生成する。§3.2）
        const string k_DropSocketPointName = "DropSocketPoint";
        const string k_PendulumAnchorPointName = "PendulumAnchorPoint";
        const string k_PendulumArmName = "PendulumArm";

        // 設計 1-3 の寸法（フレーム内ローカル）
        const float k_PendulumAnchorLocalY = 2.06f;
        const float k_PendulumLength = 1.00f;
        const float k_DropLandingSensorY = 0.05f;

        // ターゲットリングの回転面（ローカル +X 方向の投てき）
        const float k_TargetRingRadius = 0.45f;

        // シーン内ターゲット ID（W6 追加。MissionData.targetObjectId と一致させる）
        const string k_TargetGravityStation = "GravityStation";
        const string k_TargetChemicalStation = "ChemicalStation";

        // 音声・VFX テクスチャのアセットフォルダ（司令塔決定 C-4: Assets/Audio 直下の WAV 20 種）
        const string k_AudioFolder = "Assets/Audio";
        const string k_EffectTextureFolder = "Assets/Art/Effects";

        // 化学ステーションの薬品ボトル 5 本（司令塔決定: 5 本で確定）
        static readonly ChemicalType[] k_ChemicalBottleTypes =
        {
            ChemicalType.ChlorineBleach, ChemicalType.AcidCleaner, ChemicalType.StrongAcid,
            ChemicalType.StrongAlkali, ChemicalType.BakingSoda
        };

        static readonly string[] k_ChemicalBottleObjectNames =
        {
            "ChemicalBottle_A_ChlorineBleach", "ChemicalBottle_B_AcidCleaner",
            "ChemicalBottle_C_StrongAcid", "ChemicalBottle_D_StrongAlkali",
            "ChemicalBottle_E_BakingSoda"
        };

        // 惑星の岩の散在配置（ARCHITECTURE.md 10.3 / ASSET_SPEC.md 4.4）
        const int k_RockCount = 14;
        const int k_RockSeed = 20261202;
        const float k_RockMinRadius = 9f;
        const float k_RockMaxRadius = 24f;
        const float k_RockMinScale = 0.4f;
        const float k_RockMaxScale = 2.5f;

        // ミッション ID（ARCHITECTURE.md 3.2）
        const string k_MissionWater = "water_purification";
        const string k_MissionGravity = "gravity_experience";
        const string k_MissionDoNotMix = "do_not_mix";

        // シーン内ターゲット ID（MissionData.targetObjectId と一致させる）
        const string k_TargetWaterSourceTank = "WaterSourceTank";
        const string k_TargetFiltrationUnit = "FiltrationUnit";
        const string k_TargetDistillationUnit = "DistillationUnit";

        // UI 寸法（ARCHITECTURE.md 5.1 / 9 節）
        static readonly Vector2 PromptCanvasSize = new Vector2(420f, 150f);
        const float k_UiCanvasScale = 0.001f;
        static readonly Vector2 ConsoleCanvasSize = new Vector2(1120f, 680f);

        static SceneMaterials s_Materials;
        static TMP_FontAsset s_UiFontAsset;

        // W6 追加: 化学反応テーブル（CreateMissionAssets が生成し、BuildChemicalStation が配線する）
        static ChemicalReactionTable s_ReactionTable;

        // 太字用フォントアセット（タイトル等）。生成できない場合は null で、通常ウェイト＋Bold スタイルで代用する。
        static TMP_FontAsset s_UiFontAssetBold;

        // =====================================================================
        // エントリポイント
        // =====================================================================

        /// <summary>
        /// Editor メニューからの実行エントリポイント。
        /// </summary>
        [MenuItem("PlanetSurvival/Build Main Scene")]
        public static void BuildSceneFromMenu()
        {
            try
            {
                BuildSceneCore();
                Debug.Log("[SceneBuilder] シーン生成が完了しました: " + k_ScenePath);
            }
            catch (Exception exception)
            {
                Debug.LogError("[SceneBuilder] シーン生成に失敗しました。");
                Debug.LogException(exception);
            }
        }

        /// <summary>
        /// batchmode からの実行エントリポイント。正常終了で Exit(0)、例外で Exit(1)。
        /// </summary>
        public static void BuildSceneFromCli()
        {
            try
            {
                BuildSceneCore();
                Debug.Log("[SceneBuilder] シーン生成が完了しました: " + k_ScenePath);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("[SceneBuilder] シーン生成に失敗しました。");
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 共通本体。QuestBuildPipeline からも呼ばれる（Exit はしない）。
        /// </summary>
        public static void BuildSceneCore()
        {
            EnsureFolder(k_SceneFolder);
            EnsureFolder(k_MaterialFolder);
            EnsureFolder(k_ScriptableObjectFolder);
            EnsureFolder(k_ModelFolder);
            EnsureFolder(k_FontFolder);

            // テキスト生成に先立ち、全 TextMeshProUGUI へ割り当てるフォントを保証する
            // （TMP_Settings.defaultFontAsset が null のまま TMP のテキストを生成すると
            //   TMP 内部で NullReferenceException になりシーン生成全体が中断する）
            s_UiFontAsset = EnsureUiFontAsset();

            s_Materials = CreateMaterials();
            MissionRegistry registry = CreateMissionAssets();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var context = new BuildContext();
            context.Materials = s_Materials;
            context.Registry = registry;

            BuildEnvironment(context);
            BuildXrRig(context);
            BuildUiEventSystem();
            BuildMissionConsole(context);
            BuildWorkbench(context);
            BuildFiltrationUnit(context);
            BuildDistillationUnit(context);
            BuildInteractiveItems(context);
            BuildExplorationArea(context);
            BuildRocks(context);

            // ---- W6 追加（計画 §3）: 重力／化学ステーション・VFX 6 種・Feedback 結線 ----
            BuildGravityStation(context);
            BuildChemicalStation(context);
            BuildVfxObjects(context);
            BuildFeedbackServices(context);

            BuildXrDeviceSimulator(context);
            WireMissionFlow(context);
            BuildGuidanceSystem(context);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, k_ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string savedScenePath = string.IsNullOrEmpty(scene.path) ? k_ScenePath : scene.path;
            Debug.Log("[SceneBuilder] シーンを保存しました: " + savedScenePath);

            Debug.Log("[SceneBuilder] 構築完了: PlanetGround / BasePlatform / XROrigin / MissionConsole / " +
                      "LabWorkbench / FiltrationUnit / DistillationUnit / WaterSourceTank / 岩 x" + k_RockCount +
                      " / GravityStation / ChemicalStation / VFX 一式 / FeedbackServices / " +
                      "XRDeviceSimulator / ScriptableObjects 5 件 / マテリアル 16 件");

            // SetObjectField 経由の参照は保存時に落ちることがあるため、保存済みシーンへ
            // レジストリ参照の再結線と Resources コピーを自動で適用する
            RegistryWireRepair.Run();
        }

        // =====================================================================
        // 環境（ライト・地面・拠点フロア・岩）
        // =====================================================================

        static void BuildEnvironment(BuildContext context)
        {
            // ライト（シーンを可視化するための最小構成）
            var lightObject = new GameObject("PlanetSun");
            lightObject.transform.position = new Vector3(0f, 12f, 0f);
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.color = new Color(1.0f, 0.96f, 0.90f);
            light.shadows = LightShadows.Soft;

            // 惑星地面 60 × 60 m（Plane プリミティブは 10 × 10 単位）
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "PlanetGround";
            ground.transform.SetParent(null);
            ground.transform.position = Vector3.zero;
            ground.transform.rotation = Quaternion.identity;
            ground.transform.localScale = new Vector3(k_GroundSize / 10f, 1f, k_GroundSize / 10f);
            ApplyMaterial(ground, context.Materials.PlanetRock);
            ground.AddComponent<TeleportationArea>();

            // 拠点フロア 8 × 8 m（上面 Y = 0.01）
            var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.name = "BasePlatform";
            platform.transform.SetParent(null);
            platform.transform.position = Vector3.zero;
            platform.transform.rotation = Quaternion.identity;
            platform.transform.localScale = new Vector3(k_BasePlatformSize, 0.02f, k_BasePlatformSize);
            ApplyMaterial(platform, context.Materials.MetalDark);
            platform.AddComponent<TeleportationArea>();

            context.Ground = ground.transform;
            context.BasePlatform = platform.transform;
        }

        static void BuildRocks(BuildContext context)
        {
            var container = new GameObject("PlanetRocks");
            container.transform.SetParent(null);
            container.transform.position = Vector3.zero;

            UnityEngine.Random.InitState(k_RockSeed);

            for (int i = 0; i < k_RockCount; i++)
            {
                GameObject rock = LoadModelOrFallback("planet_rock", SizePlanetRock, container.transform);
                rock.name = "PlanetRock_" + (i + 1).ToString("00");

                float angle = (360f / k_RockCount) * i + UnityEngine.Random.Range(-12f, 12f);
                float radius = UnityEngine.Random.Range(k_RockMinRadius, k_RockMaxRadius);
                float rad = angle * Mathf.Deg2Rad;

                rock.transform.localPosition = new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
                rock.transform.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);

                float scale = UnityEngine.Random.Range(k_RockMinScale, k_RockMaxScale);
                rock.transform.localScale = new Vector3(scale, scale, scale);
            }
        }

        // =====================================================================
        // XR Origin / テレポート + スナップターン + スティック連続移動 / XR Device Simulator
        // =====================================================================

        static void BuildXrRig(BuildContext context)
        {
            // XRI の既製リグ（Samples 由来）があれば使用し、無ければコードで最小リグを組む
            GameObject rigRoot = null;
            string rigPrefabPath = FindFirstExistingPrefab("XR Origin (XR Rig).prefab", "XR Origin.prefab");
            if (!string.IsNullOrEmpty(rigPrefabPath))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(rigPrefabPath);
                if (prefab != null)
                {
                    rigRoot = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    rigRoot.name = "XROrigin";
                    Debug.Log("[SceneBuilder] XRI リグプレハブを使用します: " + rigPrefabPath);
                }
            }

            if (rigRoot == null) rigRoot = BuildFallbackXrRig();

            rigRoot.transform.SetParent(null);
            rigRoot.transform.position = SpawnPosition;
            rigRoot.transform.rotation = Quaternion.identity;

            XROrigin origin = rigRoot.GetComponent<XROrigin>();
            if (origin == null) origin = rigRoot.GetComponentInChildren<XROrigin>(true);
            if (origin == null)
            {
                origin = rigRoot.AddComponent<XROrigin>();
                Debug.LogWarning("[SceneBuilder] XROrigin コンポーネントが無かったため追加しました。");
            }

            // 移動系（テレポート + スナップターン: 30°, debounce 0.35 秒 + スティック連続移動）。
            // LocomotionMediator 配下でプロバイダが動作する（無ければ下で付与する）。
            if (UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>() == null)
            {
                var managerObject = new GameObject("XRInteractionManager");
                managerObject.AddComponent<XRInteractionManager>();
            }

            // XRI 3.x の移動プロバイダは LocomotionMediator が無いと動作しないため、無ければ付与する
            // （XRBodyTransformer は LocomotionMediator の RequireComponent で付与される）
            LocomotionMediator locomotionMediator = rigRoot.GetComponentInChildren<LocomotionMediator>(true);
            if (locomotionMediator == null) locomotionMediator = rigRoot.AddComponent<LocomotionMediator>();

            // 既製リグ（Samples 由来）のプロバイダは子階層にあるため、配下を含めて探す
            TeleportationProvider teleportationProvider =
                rigRoot.GetComponentInChildren<TeleportationProvider>(true);
            if (teleportationProvider == null) teleportationProvider = rigRoot.AddComponent<TeleportationProvider>();
            if (teleportationProvider.mediator == null) teleportationProvider.mediator = locomotionMediator;
            teleportationProvider.enabled = true;

            SnapTurnProvider snapTurnProvider = rigRoot.GetComponentInChildren<SnapTurnProvider>(true);
            if (snapTurnProvider == null) snapTurnProvider = rigRoot.AddComponent<SnapTurnProvider>();
            if (snapTurnProvider.mediator == null) snapTurnProvider.mediator = locomotionMediator;
            snapTurnProvider.turnAmount = 30f;
            snapTurnProvider.debounceTime = 0.35f;
            snapTurnProvider.enabled = true;

            // スティック連続移動（左手スティック）。連続回転（スムーズターン）は無効のまま（ARCHITECTURE.md 8 節: 酔い対策）
            ContinuousMoveProvider continuousMoveProvider =
                rigRoot.GetComponentInChildren<ContinuousMoveProvider>(true);
            if (continuousMoveProvider == null)
                continuousMoveProvider = rigRoot.AddComponent<ContinuousMoveProvider>();
            if (continuousMoveProvider.mediator == null)
                continuousMoveProvider.mediator = locomotionMediator;
            continuousMoveProvider.moveSpeed = 2.0f;
            continuousMoveProvider.enableStrafe = true;
            continuousMoveProvider.enableFly = false;
            continuousMoveProvider.enabled = true;
            // DynamicMoveProvider 側の forwardSource（自身の合成 Transform）は上書きしない
            if (continuousMoveProvider.forwardSource == null && origin.Camera != null)
                continuousMoveProvider.forwardSource = origin.Camera.transform;

            foreach (GravityProvider gravityProvider
                     in rigRoot.GetComponentsInChildren<GravityProvider>(true))
            {
                if (gravityProvider == null) continue;
                if (gravityProvider.mediator == null) gravityProvider.mediator = locomotionMediator;
                gravityProvider.useGravity = true;
            }

            foreach (ContinuousTurnProvider continuousTurnProvider
                     in rigRoot.GetComponentsInChildren<ContinuousTurnProvider>(true))
            {
                continuousTurnProvider.enabled = false;
            }

            var locomotionSetup = rigRoot.GetComponent<VRLocomotionSetup>();
            if (locomotionSetup == null) locomotionSetup = rigRoot.AddComponent<VRLocomotionSetup>();
            SetObjectField(locomotionSetup, "xrOrigin", origin);
            SetBoolField(locomotionSetup, "enableContinuousMove", true);
            SetFloatField(locomotionSetup, "moveSpeed", 2.0f);
            SetBoolField(locomotionSetup, "enableStrafe", true);
            SetBoolField(locomotionSetup, "enableFly", false);
            SetBoolField(locomotionSetup, "useGravity", true);
            SetFloatField(locomotionSetup, "snapTurnAmount", 30f);
            SetFloatField(locomotionSetup, "snapTurnDebounceTime", 0.35f);

            // デスクトップ確認用：XR が初期化されなかった場合のみ DesktopTestController が有効化される
            if (rigRoot.GetComponent<DesktopTestController>() == null)
                rigRoot.AddComponent<DesktopTestController>();

            context.XrOrigin = origin;
            context.XrRig = rigRoot.transform;
            context.XrCamera = rigRoot.GetComponentInChildren<Camera>(true);

            // 主要ポイントのテレポートアンカー（ARCHITECTURE.md 8 節）
            CreateTeleportAnchor("TeleportAnchor_Console",
                new Vector3(0f, 0.011f, -0.9f), ConsolePosition);
            CreateTeleportAnchor("TeleportAnchor_Workbench",
                new Vector3(1.2f, 0.011f, 0.2f), WorkbenchPosition);
        }

        static GameObject BuildFallbackXrRig()
        {
            var rig = new GameObject("XROrigin");
            var origin = rig.AddComponent<XROrigin>();

            var cameraOffset = new GameObject("Camera Offset");
            cameraOffset.transform.SetParent(rig.transform, false);
            cameraOffset.transform.localPosition = Vector3.zero;
            cameraOffset.transform.localRotation = Quaternion.identity;

            var cameraObject = new GameObject("Main Camera");
            cameraObject.transform.SetParent(cameraOffset.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            cameraObject.transform.localRotation = Quaternion.identity;
            cameraObject.tag = "MainCamera";

            var camera = cameraObject.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 200f;
            cameraObject.AddComponent<AudioListener>();

            // ハンド（テレポートレイ用のレイインタラクター。入力アクションの割り当ては
            // XRI Starter Assets のプレハブ利用時にそちらが担う）
            var leftHand = new GameObject("LeftHand Controller");
            leftHand.transform.SetParent(cameraOffset.transform, false);
            leftHand.transform.localPosition = new Vector3(-0.2f, 1.1f, 0.3f);
            TryAddComponent(leftHand, "UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor");

            var rightHand = new GameObject("RightHand Controller");
            rightHand.transform.SetParent(cameraOffset.transform, false);
            rightHand.transform.localPosition = new Vector3(0.2f, 1.1f, 0.3f);
            TryAddComponent(rightHand, "UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor");

            ConfigureXrOrigin(origin, rig, cameraOffset, camera);

            return rig;
        }

        static void BuildXrDeviceSimulator(BuildContext context)
        {
            string simulatorPrefabPath = FindFirstExistingPrefab("XR Device Simulator.prefab");
            GameObject simulatorObject = null;

            if (!string.IsNullOrEmpty(simulatorPrefabPath))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(simulatorPrefabPath);
                if (prefab != null)
                {
                    simulatorObject = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    Debug.Log("[SceneBuilder] XR Device Simulator プレハブを使用します: " + simulatorPrefabPath);
                }
            }

            if (simulatorObject == null)
            {
                simulatorObject = new GameObject("XRDeviceSimulator");
                Component simulator = TryAddComponent(simulatorObject,
                    "UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRDeviceSimulator");
                if (simulator == null)
                {
                    Debug.LogWarning("[SceneBuilder] XRDeviceSimulator コンポーネントが見つかりません。" +
                                     "XRI の XR Device Simulator サンプルをインポートしてください。");
                }
            }

            simulatorObject.name = "XRDeviceSimulator";
            simulatorObject.transform.SetParent(null);
            simulatorObject.transform.position = SpawnPosition;
            simulatorObject.transform.rotation = Quaternion.identity;

            // 実機（Android ビルド）では EditorOnly タグによりビルド時に自動除外される
            try
            {
                simulatorObject.tag = "EditorOnly";
            }
            catch (UnityException)
            {
                Debug.LogWarning("[SceneBuilder] 'EditorOnly' タグが未定義のため XRDeviceSimulator の自動無効化を設定できませんでした。");
            }
        }

        static GameObject CreateTeleportAnchor(string name, Vector3 worldPosition, Vector3 lookTarget)
        {
            var anchorObject = new GameObject(name);
            anchorObject.transform.SetParent(null);
            anchorObject.transform.position = worldPosition;

            Vector3 direction = lookTarget - worldPosition;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
            {
                anchorObject.transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            }

            var collider = anchorObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.04f, 0f);
            collider.size = new Vector3(1.2f, 0.08f, 1.2f);
            collider.isTrigger = false;

            anchorObject.AddComponent<TeleportationAnchor>();
            return anchorObject;
        }

        // =====================================================================
        // UI 入力（World Space Canvas 用の EventSystem）
        // =====================================================================

        static void BuildUiEventSystem()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;

            var eventSystemObject = new GameObject("EventSystem");
            eventSystemObject.transform.SetParent(null);
            eventSystemObject.AddComponent<EventSystem>();

            // XRI 3.x の XRUIInputModule（型が見つからない場合は警告のみで継続）
            TryAddComponent(eventSystemObject, "UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule");
        }

        // =====================================================================
        // 拠点コンソール + ミッション選択 UI
        // =====================================================================

        static void BuildMissionConsole(BuildContext context)
        {
            var consoleRoot = new GameObject("MissionConsole");
            consoleRoot.transform.SetParent(null);
            consoleRoot.transform.position = ConsolePosition;
            consoleRoot.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            context.Console = consoleRoot.transform;

            LoadModelOrFallback("mission_console", SizeMissionConsole, consoleRoot.transform);

            var manager = consoleRoot.AddComponent<MissionManager>();
            SetObjectField(manager, "missionRegistry", context.Registry);
            context.MissionManager = manager;

            var consoleUi = consoleRoot.AddComponent<MissionConsoleUI>();
            SetObjectField(consoleUi, "missionManager", manager);
            SetObjectField(consoleUi, "missionRegistry", context.Registry);
            context.ConsoleUI = consoleUi;

            // World Space Canvas（ARCHITECTURE.md 9 節: ローカル (0, 1.25, 0.26)）
            var canvasObject = new GameObject("ConsoleUIRoot", typeof(RectTransform), typeof(Canvas),
                typeof(TrackedDeviceGraphicRaycaster));
            canvasObject.transform.SetParent(consoleRoot.transform, false);
            canvasObject.transform.localPosition = new Vector3(0f, 1.25f, 0.26f);
            // コンソール本体が Y=180° 回転しているため、キャンバスの可読面をプレイヤー側へ向ける
            canvasObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            canvasObject.transform.localScale = new Vector3(k_UiCanvasScale, k_UiCanvasScale, k_UiCanvasScale);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            var rect = canvasObject.GetComponent<RectTransform>();
            rect.sizeDelta = ConsoleCanvasSize;

            // 3 ペインの内部レイアウトは MissionConsoleUI が MissionRegistry を走査して構築する
            context.ConsoleCanvas = canvasObject.transform;
        }

        // =====================================================================
        // 作業台
        // =====================================================================

        static void BuildWorkbench(BuildContext context)
        {
            var workbenchRoot = new GameObject("LabWorkbench");
            workbenchRoot.transform.SetParent(null);
            workbenchRoot.transform.position = WorkbenchPosition;
            workbenchRoot.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
            context.Workbench = workbenchRoot.transform;

            LoadModelOrFallback("lab_workbench", SizeLabWorkbench, workbenchRoot.transform);

            // FBX モデルにはコライダが無く、Rigidbody 付きの小物（受けビーカー等）が
            // 作業台をすり抜けて床まで落ちてしまうため、天板を含む箱コライダを持たせる。
            // 箱の上面がちょうど k_WorkbenchTopY（= SizeLabWorkbench.y）の高さになる。
            EnsureBoxCollider(workbenchRoot, new Vector3(0f, SizeLabWorkbench.y * 0.5f, 0f),
                SizeLabWorkbench, false);
        }

        // =====================================================================
        // ろ過装置（FiltrationUnit）
        // =====================================================================

        static void BuildFiltrationUnit(BuildContext context)
        {
            var unitObject = new GameObject("FiltrationUnit");
            unitObject.transform.SetParent(context.Workbench, false);
            unitObject.transform.localPosition = FiltrationUnitLocal;
            unitObject.transform.localRotation = Quaternion.identity;
            context.FiltrationTransform = unitObject.transform;

            GameObject filterTube = LoadModelOrFallback("filter_tube", SizeFilterTube, unitObject.transform);
            filterTube.name = "FilterTube";
            context.FilterTube = filterTube.transform;

            // 3 層ソケット（ARCHITECTURE.md 7.2 のローカル座標 / 順序: 布 → 砂 → 小石）
            FilterLayerSocket clothSocket = CreateFilterLayerSocket(unitObject.transform, "Socket_Cloth",
                k_SocketClothY, FilterLayerType.Cloth, null);
            FilterLayerSocket sandSocket = CreateFilterLayerSocket(unitObject.transform, "Socket_Sand",
                k_SocketSandY, FilterLayerType.Sand, clothSocket);
            FilterLayerSocket gravelSocket = CreateFilterLayerSocket(unitObject.transform, "Socket_Gravel",
                k_SocketGravelY, FilterLayerType.Gravel, sandSocket);

            context.ClothSocket = clothSocket;
            context.SandSocket = sandSocket;
            context.GravelSocket = gravelSocket;

            // ろ過筒上部の WaterReceiver（中心 (0, 0.400, 0) / 検出ボリュームは上方に伸ばした縦長カプセル）
            var receiverObject = new GameObject("WaterReceiver_Top");
            receiverObject.transform.SetParent(unitObject.transform, false);
            receiverObject.transform.localPosition = new Vector3(0f, k_FilterTopReceiverY, 0f);
            var receiverCollider = receiverObject.AddComponent<CapsuleCollider>();
            receiverCollider.direction = 1; // Y 軸方向
            receiverCollider.center = new Vector3(0f, 0.140f, 0f);
            receiverCollider.radius = 0.11f;
            receiverCollider.height = 0.36f;
            receiverCollider.isTrigger = true;
            var receiver = receiverObject.AddComponent<WaterReceiver>();
            context.FilterTopReceiver = receiver;

            // 下部滴下ノズル (0, 0.160, 0)
            var nozzle = new GameObject("DripNozzle");
            nozzle.transform.SetParent(unitObject.transform, false);
            nozzle.transform.localPosition = new Vector3(0f, k_FilterNozzleY, 0f);
            context.DripNozzle = nozzle.transform;

            ParticleSystem dripParticles = CreateParticles(unitObject.transform, "FiltrationDripParticles",
                new Vector3(0f, k_FilterNozzleY, 0f), context.Materials.LiquidWater,
                0.012f, 0.12f, 0.5f, 28f, new Color(0.80f, 0.78f, 0.65f, 0.80f));
            context.FiltrationDripParticles = dripParticles;

            // 短文ガイド UI（ろ過装置の上方）
            context.FiltrationPrompt = CreatePromptUI(unitObject.transform, "FiltrationUnit_Prompt",
                k_TargetFiltrationUnit, new Vector3(0f, 0.62f, 0f), context.XrCamera);

            var filtrationUnit = unitObject.AddComponent<FiltrationUnit>();
            context.Filtration = filtrationUnit;

            SetObjectField(filtrationUnit, "clothSocket", clothSocket);
            SetObjectField(filtrationUnit, "sandSocket", sandSocket);
            SetObjectField(filtrationUnit, "gravelSocket", gravelSocket);
            SetObjectField(filtrationUnit, "topWaterReceiver", receiver);
            SetObjectField(filtrationUnit, "dripNozzle", nozzle.transform);
            SetObjectField(filtrationUnit, "dripParticles", dripParticles);
            SetObjectField(filtrationUnit, "promptUI", context.FiltrationPrompt);
        }

        static FilterLayerSocket CreateFilterLayerSocket(Transform parent, string name, float localY,
            FilterLayerType layerType, FilterLayerSocket prerequisite)
        {
            var socketObject = new GameObject(name);
            socketObject.transform.SetParent(parent, false);
            socketObject.transform.localPosition = new Vector3(0f, localY, 0f);
            socketObject.transform.localRotation = Quaternion.identity;

            var collider = socketObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.045f, 0f);
            collider.size = new Vector3(0.10f, 0.09f, 0.10f);
            collider.isTrigger = true;

            // 装着位置（資材のピボットは底面中央のため、層の底面に一致させる）
            var attach = new GameObject("AttachTransform");
            attach.transform.SetParent(socketObject.transform, false);
            attach.transform.localPosition = Vector3.zero;
            attach.transform.localRotation = Quaternion.identity;

            var socket = socketObject.AddComponent<FilterLayerSocket>();
            socket.requiredLayer = layerType;
            socket.prerequisiteSocket = prerequisite;
            socket.attachTransform = attach.transform;
            return socket;
        }

        // =====================================================================
        // 蒸留装置（DistillationUnit）
        // =====================================================================

        static void BuildDistillationUnit(BuildContext context)
        {
            var unitObject = new GameObject("DistillationUnit");
            unitObject.transform.SetParent(context.Workbench, false);
            unitObject.transform.localPosition = DistillationUnitLocal;
            unitObject.transform.localRotation = Quaternion.identity;
            context.DistillationTransform = unitObject.transform;

            // 加熱プレート（P_heater）
            GameObject heater = LoadModelOrFallback("heater_plate", SizeHeaterPlate, unitObject.transform);
            heater.name = "HeaterPlate";
            context.HeaterModel = heater.transform;
            PressableVRButton powerButton = EnsurePowerButton(heater.transform);

            // 熱源ソケット（AttachTransform ローカル (0, 0.060, 0)）
            var socketObject = new GameObject("FlaskSocket");
            socketObject.transform.SetParent(unitObject.transform, false);
            socketObject.transform.localPosition = HeaterSocketLocal;
            socketObject.transform.localRotation = Quaternion.identity;

            var socketCollider = socketObject.AddComponent<BoxCollider>();
            socketCollider.center = new Vector3(0f, 0.06f, 0f);
            socketCollider.size = new Vector3(0.20f, 0.12f, 0.20f);
            socketCollider.isTrigger = true;

            var attach = new GameObject("AttachTransform");
            attach.transform.SetParent(socketObject.transform, false);
            attach.transform.localPosition = Vector3.zero;
            attach.transform.localRotation = Quaternion.identity;

            var flaskSocket = socketObject.AddComponent<XRSocketInteractor>();
            flaskSocket.attachTransform = attach.transform;
            context.FlaskSocket = flaskSocket;

            var heaterController = unitObject.AddComponent<HeaterPlateController>();
            SetObjectField(heaterController, "flaskSocket", flaskSocket);
            SetObjectField(heaterController, "powerButton", powerButton);
            context.Heater = heaterController;

            // 冷却管（P_heater + (0.260, 0, 0)）
            GameObject condenser = LoadModelOrFallback("condenser_tube", SizeCondenserTube, unitObject.transform);
            condenser.name = "CondenserTube";
            condenser.transform.localPosition = CondenserLocal;
            context.Condenser = condenser.transform;

            // 右冷却滴下口 (0.450, 0.150, 0)
            var outlet = new GameObject("CondenserOutlet");
            outlet.transform.SetParent(unitObject.transform, false);
            outlet.transform.localPosition = CondenserOutletLocal;
            context.CondenserOutlet = outlet.transform;

            // 湯気・滴下パーティクル
            ParticleSystem steamParticles = CreateParticles(unitObject.transform, "DistillationSteamParticles",
                new Vector3(0f, 0.32f, 0f), context.Materials.LiquidWater,
                0.03f, 0.18f, 1.0f, 18f, new Color(0.95f, 0.97f, 1.0f, 0.35f));
            context.SteamParticles = steamParticles;

            ParticleSystem dripParticles = CreateParticles(unitObject.transform, "DistillationDripParticles",
                CondenserOutletLocal, context.Materials.LiquidWater,
                0.012f, 0.15f, 0.5f, 24f, new Color(0.78f, 0.94f, 1.0f, 0.80f));
            context.DistillationDripParticles = dripParticles;

            // 短文ガイド UI（蒸留装置の上方）
            context.DistillationPrompt = CreatePromptUI(unitObject.transform, "DistillationUnit_Prompt",
                k_TargetDistillationUnit, new Vector3(0.20f, 0.62f, 0f), context.XrCamera);

            var distillationUnit = unitObject.AddComponent<DistillationUnit>();
            context.Distillation = distillationUnit;

            SetObjectField(distillationUnit, "heaterPlate", heaterController);
            SetObjectField(distillationUnit, "condenserOutlet", outlet.transform);
            SetObjectField(distillationUnit, "steamParticles", steamParticles);
            SetObjectField(distillationUnit, "dripParticles", dripParticles);
            SetObjectField(distillationUnit, "promptUI", context.DistillationPrompt);
        }

        /// <summary>
        /// 加熱プレートの PowerButtonMesh に PressableVRButton を確保する。
        /// FBX / フォールバックに無い場合は ASSET_SPEC.md 4.3 の位置・寸法で生成する。
        /// </summary>
        static PressableVRButton EnsurePowerButton(Transform heaterModel)
        {
            Transform buttonTransform = FindDescendant(heaterModel, PowerButtonMeshName);

            if (buttonTransform == null)
            {
                GameObject buttonObject = AddPart(heaterModel, PowerButtonMeshName, PrimitiveType.Cube,
                    new Vector3(0f, 0.030f, 0.110f), new Vector3(0.050f, 0.020f, 0.030f),
                    s_Materials.ButtonPower, true, null);
                buttonTransform = buttonObject.transform;
            }

            if (buttonTransform.GetComponent<Collider>() == null)
            {
                var box = buttonTransform.gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(0.050f, 0.020f, 0.030f);
            }

            // PressableVRButton は同一 GameObject の XRSimpleInteractable を操作対象にする
            if (buttonTransform.GetComponent<XRSimpleInteractable>() == null)
            {
                buttonTransform.gameObject.AddComponent<XRSimpleInteractable>();
            }

            var pressable = buttonTransform.GetComponent<PressableVRButton>();
            if (pressable == null) pressable = buttonTransform.gameObject.AddComponent<PressableVRButton>();
            return pressable;
        }

        // =====================================================================
        // 把持アイテム（泥水ボトル / ビーカー / 蒸留フラスコ / ろ過資材）
        // =====================================================================

        static void BuildInteractiveItems(BuildContext context)
        {
            // 泥水ボトル（満水・濁度 1.0）: 水源タンク前の採水トレイ付近
            Vector3 bottlePosition = WaterTankPosition +
                                     Quaternion.Euler(0f, k_WaterTankYaw, 0f) * new Vector3(0f, 0f, 0.95f);
            bottlePosition.y = 0.02f;

            GrabbableContainer bottle = CreateGrabbableContainer("MuddyWaterBottle", "muddy_water_bottle",
                SizeMuddyWaterBottle, bottlePosition, Quaternion.identity, 1.0f, 1.0f, new Vector3(0f, 0.215f, 0f));
            context.Bottle = bottle.Container;
            context.BottleGrab = bottle.Grab;

            // 受けビーカー 2 個（ろ過用 / 蒸留受水用。ARCHITECTURE.md 7.1 の詰み防止設計）
            Vector3 filterBeakerPosition = context.FiltrationTransform.TransformPoint(
                new Vector3(0f, k_BeakerSocketY, 0f));
            GrabbableContainer filterBeaker = CreateGrabbableContainer("Beaker_Filtration", "receiving_beaker",
                SizeReceivingBeaker, filterBeakerPosition, context.Workbench.rotation, 0f, 0f,
                new Vector3(0f, 0.115f, 0.045f));
            context.BeakerFiltration = filterBeaker.Container;

            Vector3 distillBeakerPosition = context.Workbench.TransformPoint(DistillateBeakerLocal);
            GrabbableContainer distillBeaker = CreateGrabbableContainer("Beaker_Distillation", "receiving_beaker",
                SizeReceivingBeaker, distillBeakerPosition, context.Workbench.rotation, 0f, 0f,
                new Vector3(0f, 0.115f, 0.045f));
            context.BeakerDistillation = distillBeaker.Container;

            // 蒸留フラスコ（作業台手前に置く。熱源ソケットのトリガー外に配置し、
            // ろ過水を注いだ後にプレイヤーが加熱プレートへ装着する）
            Vector3 flaskPosition = context.Workbench.TransformPoint(
                new Vector3(DistillationUnitLocal.x, k_WorkbenchTopY, 0.26f));
            GrabbableContainer flask = CreateGrabbableContainer("DistillationFlask", "distillation_flask",
                SizeDistillationFlask, flaskPosition, context.Workbench.rotation, 0f, 0f,
                new Vector3(0.070f, 0.180f, 0f));
            context.Flask = flask.Container;

            SetObjectField(context.Distillation, "flask", context.Flask);
            SetObjectField(context.Distillation, "distillateBeaker", context.BeakerDistillation);
            SetObjectField(context.Filtration, "receivingBeaker", context.BeakerFiltration);

            // ろ過資材（探索エリア (-4.5, 0, 7.5) 付近に視認性良く配置）
            FilterLayerItem cloth = CreateFilterLayerItem("FilterCloth", "filter_cloth", SizeFilterCloth,
                SupplyAreaPosition + new Vector3(-0.12f, 0.02f, -0.10f), FilterLayerType.Cloth);
            FilterLayerItem sand = CreateFilterLayerItem("FilterSand", "filter_sand", SizeFilterSand,
                SupplyAreaPosition + new Vector3(0.02f, 0.02f, 0.06f), FilterLayerType.Sand);
            FilterLayerItem gravel = CreateFilterLayerItem("FilterGravel", "filter_gravel", SizeFilterGravel,
                SupplyAreaPosition + new Vector3(0.16f, 0.02f, -0.06f), FilterLayerType.Gravel);

            // ろ過資材にも材質別の把持・離脱音／ハプティクスを付ける（布＝Fabric、砂・小石＝Rock）。
            AddFeedbackHooks(cloth.gameObject, SurfaceMaterialType.Fabric);
            AddFeedbackHooks(sand.gameObject, SurfaceMaterialType.Rock);
            AddFeedbackHooks(gravel.gameObject, SurfaceMaterialType.Rock);

            context.FilterItems = new[] { cloth, sand, gravel };

            // 誘導マーカー用の資材エリア中心（既存オブジェクトの位置は変えず、中心に空 GameObject を置く）
            var supplyArea = new GameObject("MaterialAreaAnchor");
            supplyArea.transform.SetParent(null);
            supplyArea.transform.position = SupplyAreaPosition + new Vector3(0.02f, 0.02f, -0.03f);
            supplyArea.transform.rotation = Quaternion.identity;
            context.SupplyArea = supplyArea.transform;
        }

        sealed class GrabbableContainer
        {
            public WaterContainerState Container;
            public XRGrabInteractable Grab;
        }

        static GrabbableContainer CreateGrabbableContainer(string objectName, string assetName, Vector3 fallbackSize,
            Vector3 worldPosition, Quaternion worldRotation, float initialWaterAmount, float initialTurbidity,
            Vector3 pourOriginLocal)
        {
            var root = new GameObject(objectName);
            root.transform.SetParent(null);
            root.transform.position = worldPosition;
            root.transform.rotation = worldRotation;

            LoadModelOrFallback(assetName, fallbackSize, root.transform);
            EnsureBoxCollider(root, new Vector3(0f, fallbackSize.y * 0.5f, 0f), fallbackSize, false);

            var grab = root.AddComponent<XRGrabInteractable>();
            Rigidbody body = root.GetComponent<Rigidbody>();
            if (body == null) body = root.AddComponent<Rigidbody>();
            body.useGravity = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            var container = root.AddComponent<WaterContainerState>();
            container.waterAmount = Mathf.Clamp01(initialWaterAmount);
            container.turbidity = Mathf.Clamp01(initialTurbidity);

            // 注ぎ口
            var pourable = root.AddComponent<PourableContainer>();
            var pourOrigin = new GameObject("PourOrigin");
            pourOrigin.transform.SetParent(root.transform, false);
            pourOrigin.transform.localPosition = pourOriginLocal;
            SetObjectField(pourable, "pourOrigin", pourOrigin.transform);

            // 自分の口にも WaterReceiver を置く（他容器から注がれる側）
            var receiverObject = new GameObject("WaterReceiver");
            receiverObject.transform.SetParent(root.transform, false);
            receiverObject.transform.localPosition = new Vector3(0f, fallbackSize.y * 0.98f, 0f);
            var receiverCollider = receiverObject.AddComponent<SphereCollider>();
            receiverCollider.radius = fallbackSize.x * 0.4f;
            receiverCollider.isTrigger = true;
            var receiver = receiverObject.AddComponent<WaterReceiver>();
            SetObjectField(receiver, "targetContainer", container);

            ParticleSystem pourParticles = CreateParticles(root.transform, "PourParticles", pourOriginLocal,
                s_Materials.LiquidWater, 0.008f, 0.10f, 0.4f, 18f, container.GetCurrentLiquidColor());
            SetObjectField(pourable, "pourParticles", pourParticles);

            var resettable = root.AddComponent<ResettableObject>();
            SetObjectField(resettable, "grabInteractable", grab);
            SetObjectField(resettable, "waterContainerState", container);

            var result = new GrabbableContainer();
            result.Container = container;
            result.Grab = grab;
            return result;
        }

        static FilterLayerItem CreateFilterLayerItem(string objectName, string assetName, Vector3 fallbackSize,
            Vector3 worldPosition, FilterLayerType layerType)
        {
            var root = new GameObject(objectName);
            root.transform.SetParent(null);
            root.transform.position = worldPosition;
            root.transform.rotation = Quaternion.identity;

            LoadModelOrFallback(assetName, fallbackSize, root.transform);
            EnsureBoxCollider(root, new Vector3(0f, fallbackSize.y * 0.5f, 0f), fallbackSize, false);

            var grab = root.AddComponent<XRGrabInteractable>();
            Rigidbody body = root.GetComponent<Rigidbody>();
            if (body == null) body = root.AddComponent<Rigidbody>();
            body.useGravity = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var item = root.AddComponent<FilterLayerItem>();
            item.layerType = layerType;

            var resettable = root.AddComponent<ResettableObject>();
            SetObjectField(resettable, "grabInteractable", grab);

            return item;
        }

        // =====================================================================
        // 探索エリア（水源タンク + テレポートアンカー + ボトル補充用 WaterReceiver）
        // =====================================================================

        static void BuildExplorationArea(BuildContext context)
        {
            var tankRoot = new GameObject("WaterSourceTank");
            tankRoot.transform.SetParent(null);
            tankRoot.transform.position = WaterTankPosition;
            tankRoot.transform.rotation = Quaternion.Euler(0f, k_WaterTankYaw, 0f);
            context.WaterTank = tankRoot.transform;

            LoadModelOrFallback("water_source_tank", SizeWaterSourceTank, tankRoot.transform);

            // ボトル補充用の受入口（タンク正面の採水トレイ位置）
            var receiverObject = new GameObject("WaterReceiver_Tank");
            receiverObject.transform.SetParent(tankRoot.transform, false);
            receiverObject.transform.localPosition = new Vector3(0f, 0.78f, 0.42f);
            var receiverCollider = receiverObject.AddComponent<SphereCollider>();
            receiverCollider.radius = 0.12f;
            receiverCollider.isTrigger = true;
            var receiver = receiverObject.AddComponent<WaterReceiver>();
            if (context.Bottle != null) SetObjectField(receiver, "targetContainer", context.Bottle);

            // 短文ガイド UI
            context.WaterSourcePrompt = CreatePromptUI(tankRoot.transform, "WaterSourceTank_Prompt",
                k_TargetWaterSourceTank, new Vector3(0f, 1.65f, 0f), context.XrCamera);

            // テレポートアンカー（タンク正面）
            Vector3 anchorPosition = WaterTankPosition +
                                     Quaternion.Euler(0f, k_WaterTankYaw, 0f) * new Vector3(0f, 0f, 1.5f);
            anchorPosition.y = 0.005f;
            CreateTeleportAnchor("TeleportAnchor_WaterSourceTank", anchorPosition, WaterTankPosition);

            // 資材探索エリア前（ARCHITECTURE.md 8 節: 主要 4 ポイントにアンカーを置く）
            Vector3 supplyAnchorPosition = SupplyAreaPosition + new Vector3(0f, 0.011f, -1.2f);
            CreateTeleportAnchor("TeleportAnchor_SupplyArea", supplyAnchorPosition,
                SupplyAreaPosition + new Vector3(0f, 0.5f, 0f));
        }

        // =====================================================================
        // W6 追加: 重力実験ステーション（計画 §3.2）
        // =====================================================================

        static void BuildGravityStation(BuildContext context)
        {
            var stationRoot = new GameObject(k_TargetGravityStation);
            stationRoot.transform.SetParent(null);
            stationRoot.transform.position = GravityStationPosition;
            stationRoot.transform.rotation = Quaternion.Euler(0f, k_StationYaw, 0f);
            context.GravityStationRoot = stationRoot.transform;

            var fieldManager = stationRoot.AddComponent<GravityFieldManager>();
            context.GravityFieldManager = fieldManager;

            // 実験台（§3.2: 既存 lab_workbench を流用）
            var bench = new GameObject("GravityWorkbench");
            bench.transform.SetParent(stationRoot.transform, false);
            bench.transform.localPosition = Vector3.zero;
            bench.transform.localRotation = Quaternion.identity;
            LoadModelOrFallback("lab_workbench", SizeLabWorkbench, bench.transform);
            context.GravityWorkbench = bench.transform;

            // ---- 落下＆振り子フレーム（床上に置き、落下距離 2.0m を確保する） ----
            var frame = new GameObject("GravityFrame");
            frame.transform.SetParent(stationRoot.transform, false);
            frame.transform.localPosition = new Vector3(k_GravityFrameLocalX, 0f, k_GravityFrameLocalZ);
            frame.transform.localRotation = Quaternion.identity;
            LoadModelOrFallback("gravity_frame", SizeGravityFrame, frame.transform);
            context.GravityFrame = frame.transform;

            // 必須子オブジェクト（FBX に無くても同名生成する。§3.2）
            Transform dropSocketPoint = EnsureNamedChild(frame.transform, k_DropSocketPointName,
                new Vector3(0f, k_DropSocketWorldHeight, 0f));
            Transform pendulumAnchor = EnsureNamedChild(frame.transform, k_PendulumAnchorPointName,
                new Vector3(0f, k_PendulumAnchorLocalY, -0.25f));

            // ---- 振り子アーム（原点＝支点。HingeJoint はワールド固定アンカーへ接続） ----
            Transform armTransform = EnsureNamedChild(frame.transform, k_PendulumArmName,
                pendulumAnchor.localPosition);

            Rigidbody armBody = armTransform.gameObject.GetComponent<Rigidbody>();
            if (armBody == null) armBody = armTransform.gameObject.AddComponent<Rigidbody>();
            armBody.useGravity = false;
            armBody.mass = 0.05f;
            armBody.interpolation = RigidbodyInterpolation.Interpolate;

            HingeJoint hinge = armTransform.gameObject.GetComponent<HingeJoint>();
            if (hinge == null) hinge = armTransform.gameObject.AddComponent<HingeJoint>();
            hinge.autoConfigureConnectedAnchor = false;
            hinge.connectedBody = null;
            hinge.anchor = Vector3.zero;
            hinge.connectedAnchor = armTransform.position;
            hinge.axis = Vector3.forward;
            hinge.useLimits = false;

            if (FindDescendant(armTransform, "ArmRod") == null)
            {
                AddPart(armTransform, "ArmRod", PrimitiveType.Cylinder,
                    new Vector3(0f, -k_PendulumLength * 0.5f, 0f),
                    new Vector3(0.02f, k_PendulumLength, 0.02f), s_Materials.MetalStand, false, null);
            }

            var armGravityBody = armTransform.gameObject.AddComponent<GravityAffectedBody>();
            SetObjectField(armGravityBody, "gravityFieldManager", fieldManager);

            // 重りソケット（アーム先端 = 支点から 1.0m 下）
            var weightSocketObject = new GameObject("PendulumWeightSocket");
            weightSocketObject.transform.SetParent(armTransform, false);
            weightSocketObject.transform.localPosition = new Vector3(0f, -k_PendulumLength, 0f);
            AddSocketCollider(weightSocketObject, new Vector3(0.14f, 0.14f, 0.14f));
            var weightSocket = weightSocketObject.AddComponent<XRSocketInteractor>();
            weightSocket.attachTransform = CreateAttachTransform(weightSocketObject.transform).transform;

            // ---- 落下装置（着地センサーは自身の Trigger で鉄球を検出する） ----
            var landingSensor = new GameObject("DropLandingSensor");
            landingSensor.transform.SetParent(frame.transform, false);
            landingSensor.transform.localPosition = new Vector3(0f, k_DropLandingSensorY, 0f);
            var landingCollider = landingSensor.AddComponent<BoxCollider>();
            landingCollider.center = Vector3.zero;
            landingCollider.size = new Vector3(0.90f, 0.10f, 0.50f);
            landingCollider.isTrigger = true;

            // 落下ソケット（上部横梁中央 = 高さ 2.0m）
            var dropSocketObject = new GameObject("DropSocket");
            dropSocketObject.transform.SetParent(dropSocketPoint, false);
            dropSocketObject.transform.localPosition = Vector3.zero;
            AddSocketCollider(dropSocketObject, new Vector3(0.20f, 0.20f, 0.20f));
            var dropSocket = dropSocketObject.AddComponent<XRSocketInteractor>();
            dropSocket.attachTransform = CreateAttachTransform(dropSocketObject.transform).transform;

            XRGrabInteractable ironBallGrab;
            Rigidbody ironBall = CreateGravityBall("DropBall_Iron", dropSocketPoint.position, 0.10f,
                s_Materials.MetalDark, fieldManager, out ironBallGrab);
            AddFeedbackHooks(ironBall.gameObject, SurfaceMaterialType.Metal);

            var dropStation = landingSensor.AddComponent<DropExperimentStation>();
            SetObjectField(dropStation, "gravityFieldManager", fieldManager);
            SetObjectField(dropStation, "dropSocket", dropSocket);
            SetObjectField(dropStation, "dropBall", ironBall);
            SetObjectField(dropStation, "ballRestPoint", dropSocketPoint);
            context.DropStation = dropStation;

            // ---- 振り子の重り（トレイに置く。装着はプレイヤー操作） ----
            XRGrabInteractable pendulumWeightGrab;
            Rigidbody pendulumWeight = CreateGravityBall("PendulumWeight",
                bench.transform.TransformPoint(new Vector3(-0.55f, 0.92f, 0.25f)), 0.08f,
                s_Materials.MetalCap, fieldManager, out pendulumWeightGrab);
            AddFeedbackHooks(pendulumWeight.gameObject, SurfaceMaterialType.Metal);

            // 紐（支点-重り間。PendulumExperimentStation が毎フレーム更新する）
            Transform lineObject = EnsureNamedChild(frame.transform, "PendulumLine", Vector3.zero);
            LineRenderer pendulumLine = lineObject.gameObject.GetComponent<LineRenderer>();
            if (pendulumLine == null) pendulumLine = lineObject.gameObject.AddComponent<LineRenderer>();
            pendulumLine.useWorldSpace = true;
            pendulumLine.positionCount = 2;
            pendulumLine.widthMultiplier = 0.006f;
            pendulumLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pendulumLine.sharedMaterial = s_Materials.AccentCyan;

            var pendulumStation = landingSensor.AddComponent<PendulumExperimentStation>();
            SetObjectField(pendulumStation, "gravityFieldManager", fieldManager);
            SetObjectField(pendulumStation, "weightSocket", weightSocket);
            SetObjectField(pendulumStation, "pendulumArm", armBody);
            SetObjectField(pendulumStation, "pendulumHinge", hinge);
            SetObjectField(pendulumStation, "pendulumAnchorPoint", pendulumAnchor);
            SetObjectField(pendulumStation, "pendulumWeight", pendulumWeight);
            // 重りの復帰位置（トレイ上の空オブジェクト）
            var weightRestPoint = new GameObject("PendulumWeightRest");
            weightRestPoint.transform.SetParent(bench.transform, false);
            weightRestPoint.transform.localPosition = new Vector3(-0.55f, 0.92f, 0.25f);
            weightRestPoint.transform.localRotation = Quaternion.identity;
            SetObjectField(pendulumStation, "weightRestPoint", weightRestPoint.transform);
            SetObjectField(pendulumStation, "pendulumLine", pendulumLine);
            context.PendulumStation = pendulumStation;

            // ---- 投てきターゲットリング（正面 +X 方向 3.5m / 中心高さ 1.8m） ----
            var ringRoot = new GameObject("TargetRing");
            ringRoot.transform.SetParent(stationRoot.transform, false);
            ringRoot.transform.localPosition = new Vector3(
                TargetThrowStation.TargetDistanceMeters, TargetThrowStation.TargetHeightMeters, 0f);
            ringRoot.transform.localRotation = Quaternion.identity;
            LoadModelOrFallback("target_ring", SizeTargetRing, ringRoot.transform);

            var ringTrigger = ringRoot.AddComponent<SphereCollider>();
            ringTrigger.center = Vector3.zero;
            ringTrigger.radius = k_TargetRingRadius;
            ringTrigger.isTrigger = true;
            context.TargetRingTransform = ringRoot.transform;

            // ---- 投てきボール（軌跡付き） ----
            Vector3 throwBallRest = bench.transform.TransformPoint(new Vector3(-0.30f, 0.92f, 0.30f));
            XRGrabInteractable throwBallGrab;
            Rigidbody throwBall = CreateGravityBall("ThrowBall", throwBallRest, 0.07f,
                s_Materials.Rubber, fieldManager, out throwBallGrab);
            AddFeedbackHooks(throwBall.gameObject, SurfaceMaterialType.Rubber);

            var trail = throwBall.gameObject.AddComponent<TrailRenderer>();
            trail.time = 1.2f;
            trail.startWidth = 0.02f;
            trail.endWidth = 0.002f;
            trail.numCapVertices = 2;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.sharedMaterial = s_Materials.TargetRing;

            // 投てきトレイのソケット（装着判定を確実にするため任意フィールドも配線する）
            var traySocketObject = new GameObject("ThrowBallTraySocket");
            traySocketObject.transform.SetParent(stationRoot.transform, false);
            traySocketObject.transform.position = throwBallRest;
            traySocketObject.transform.rotation = bench.transform.rotation;
            AddSocketCollider(traySocketObject, new Vector3(0.14f, 0.14f, 0.14f));
            var traySocket = traySocketObject.AddComponent<XRSocketInteractor>();
            traySocket.attachTransform = CreateAttachTransform(traySocketObject.transform).transform;

            var throwStation = ringRoot.AddComponent<TargetThrowStation>();
            SetObjectField(throwStation, "gravityFieldManager", fieldManager);
            SetObjectField(throwStation, "throwBall", throwBall);
            SetObjectField(throwStation, "ballTrayPoint", traySocketObject.transform);
            SetObjectField(throwStation, "traySocket", traySocket);
            SetObjectField(throwStation, "ballTrail", trail);
            context.ThrowStation = throwStation;

            // ---- ジャンプ人形（任意課題。ボタンで垂直初速を与える） ----
            var springDollObject = new GameObject("SpringDoll");
            springDollObject.transform.SetParent(bench.transform, false);
            springDollObject.transform.localPosition = new Vector3(0.35f, 0.87f, 0.25f);
            springDollObject.transform.localRotation = Quaternion.identity;
            LoadModelOrFallback("spring_doll", SizeSpringDoll, springDollObject.transform);
            var springDollBody = springDollObject.AddComponent<Rigidbody>();
            springDollBody.useGravity = false;
            springDollBody.mass = 0.05f;
            var springDollCollider = springDollObject.AddComponent<CapsuleCollider>();
            springDollCollider.height = SizeSpringDoll.y;
            springDollCollider.radius = SizeSpringDoll.x * 0.5f;
            springDollCollider.center = new Vector3(0f, SizeSpringDoll.y * 0.5f, 0f);
            var springDollGravity = springDollObject.AddComponent<GravityAffectedBody>();
            SetObjectField(springDollGravity, "gravityFieldManager", fieldManager);
            context.SpringDoll = springDollBody;

            // ---- 重力切替コンソール（ボタン + ホログラム枠） ----
            var buttonRow = new GameObject("GravityConsole");
            buttonRow.transform.SetParent(bench.transform, false);
            buttonRow.transform.localPosition = Vector3.zero;
            buttonRow.transform.localRotation = Quaternion.identity;

            Transform consoleFrame = AddPart(buttonRow.transform, "GravityConsoleFrame", PrimitiveType.Cube,
                new Vector3(-0.10f, 0.92f, 0.06f), new Vector3(1.55f, 0.05f, 0.02f),
                s_Materials.AccentCyan, false, null).transform;
            context.GravityConsoleFrame = consoleFrame.GetComponent<Renderer>();

            var earthButton = CreateStationButton(buttonRow.transform, "Btn_Gravity_Earth",
                new Vector3(-0.62f, 0.87f, 0.30f), StationButtonBinder.StationCommand.GravityEarth);
            var marsButton = CreateStationButton(buttonRow.transform, "Btn_Gravity_Mars",
                new Vector3(-0.44f, 0.87f, 0.30f), StationButtonBinder.StationCommand.GravityMars);
            var moonButton = CreateStationButton(buttonRow.transform, "Btn_Gravity_Moon",
                new Vector3(-0.26f, 0.87f, 0.30f), StationButtonBinder.StationCommand.GravityMoon);
            var dropButton = CreateStationButton(buttonRow.transform, "Btn_Drop",
                new Vector3(0.08f, 0.87f, 0.30f), StationButtonBinder.StationCommand.DropBall);
            var swingButton = CreateStationButton(buttonRow.transform, "Btn_SwingStart",
                new Vector3(0.26f, 0.87f, 0.30f), StationButtonBinder.StationCommand.StartSwing);
            var recallButton = CreateStationButton(buttonRow.transform, "Btn_RecallBall",
                new Vector3(0.44f, 0.87f, 0.30f), StationButtonBinder.StationCommand.RecallBall);
            var dollButton = CreateStationButton(buttonRow.transform, "Btn_SpringDollJump",
                new Vector3(0.62f, 0.87f, 0.30f), StationButtonBinder.StationCommand.SpringDollJump);

            // 重力切替 3 ボタンは button_click を鳴らさない。SE は MissionVfxBridge.HandleGravityChanged が
            // PlayGravitySwitchCue（gravity_switch・ピッチ変調）で 1 回だけ鳴らす（重複再生の解消）。
            SetBoolField(earthButton.GetComponent<MissionFeedbackHooks>(), "playPressSound", false);
            SetBoolField(marsButton.GetComponent<MissionFeedbackHooks>(), "playPressSound", false);
            SetBoolField(moonButton.GetComponent<MissionFeedbackHooks>(), "playPressSound", false);

            // ---- ミッションコントローラ（MissionManager への登録は Start で自己登録する） ----
            var gravityController = stationRoot.AddComponent<GravityMissionController>();
            SetObjectField(gravityController, "gravityFieldManager", fieldManager);
            SetObjectField(gravityController, "dropStation", dropStation);
            SetObjectField(gravityController, "pendulumStation", pendulumStation);
            SetObjectField(gravityController, "throwStation", throwStation);
            SetObjectField(gravityController, "springDoll", springDollBody);
            context.GravityController = gravityController;

            // 短文ガイド UI（フレーム直上）
            context.GravityPrompt = CreatePromptUI(frame.transform, "GravityStation_Prompt",
                k_TargetGravityStation, new Vector3(0f, SizeGravityFrame.y + 0.15f, 0f), context.XrCamera);
            SetObjectField(gravityController, "promptUI", context.GravityPrompt);

            // ボタン配線（StationButtonBinder が OnPressed を購読する）
            BindStationButton(earthButton, StationButtonBinder.StationCommand.GravityEarth,
                fieldManager, dropStation, pendulumStation, throwStation, gravityController);
            BindStationButton(marsButton, StationButtonBinder.StationCommand.GravityMars,
                fieldManager, dropStation, pendulumStation, throwStation, gravityController);
            BindStationButton(moonButton, StationButtonBinder.StationCommand.GravityMoon,
                fieldManager, dropStation, pendulumStation, throwStation, gravityController);
            BindStationButton(dropButton, StationButtonBinder.StationCommand.DropBall,
                fieldManager, dropStation, pendulumStation, throwStation, gravityController);
            BindStationButton(swingButton, StationButtonBinder.StationCommand.StartSwing,
                fieldManager, dropStation, pendulumStation, throwStation, gravityController);
            BindStationButton(recallButton, StationButtonBinder.StationCommand.RecallBall,
                fieldManager, dropStation, pendulumStation, throwStation, gravityController);
            BindStationButton(dollButton, StationButtonBinder.StationCommand.SpringDollJump,
                fieldManager, dropStation, pendulumStation, throwStation, gravityController);

            Debug.Log("[SceneBuilder] GravityStation を構築しました（フレーム / 落下 / 振り子 / ターゲット / ボタン 7 個）");
        }

        // =====================================================================
        // W6 追加: 化学ステーション（計画 §3.3）
        // =====================================================================

        static void BuildChemicalStation(BuildContext context)
        {
            var stationRoot = new GameObject(k_TargetChemicalStation);
            stationRoot.transform.SetParent(null);
            stationRoot.transform.position = ChemicalStationPosition;
            stationRoot.transform.rotation = Quaternion.Euler(0f, k_StationYaw, 0f);
            context.ChemicalStationRoot = stationRoot.transform;

            // 実験台（§3.3: 既存 lab_workbench を流用）
            var bench = new GameObject("ChemicalWorkbench");
            bench.transform.SetParent(stationRoot.transform, false);
            bench.transform.localPosition = Vector3.zero;
            bench.transform.localRotation = Quaternion.identity;
            LoadModelOrFallback("lab_workbench", SizeLabWorkbench, bench.transform);
            context.ChemicalWorkbench = bench.transform;

            // ---- ドラフトチャンバー ----
            var chamber = new GameObject("DraftChamber");
            chamber.transform.SetParent(bench.transform, false);
            chamber.transform.localPosition = new Vector3(0.15f, k_WorkbenchTopY, 0f);
            chamber.transform.localRotation = Quaternion.identity;
            LoadModelOrFallback("draft_chamber", SizeDraftChamber, chamber.transform);

            Transform shutter = EnsureNamedChild(chamber.transform, DraftChamberController.ShutterObjectName,
                new Vector3(0f, SizeDraftChamber.y * 0.26f, SizeDraftChamber.z * 0.5f));

            // ---- 警告回転灯（シリンダー + ドーム + 赤 PointLight） ----
            var lampRoot = new GameObject("WarningLamp");
            lampRoot.transform.SetParent(chamber.transform, false);
            lampRoot.transform.localPosition = new Vector3(0f, 0.58f, 0f);
            lampRoot.transform.localRotation = Quaternion.identity;
            AddPart(lampRoot.transform, "LampBody", PrimitiveType.Cylinder,
                new Vector3(0f, 0.03f, 0f), new Vector3(0.08f, 0.06f, 0.08f), s_Materials.MetalCap, false, null);
            GameObject lampDome = AddPart(lampRoot.transform, "LampDome", PrimitiveType.Sphere,
                new Vector3(0f, 0.08f, 0f), new Vector3(0.075f, 0.075f, 0.075f), s_Materials.TargetRing, false, null);

            var warningLightObject = new GameObject("WarningLampLight");
            warningLightObject.transform.SetParent(lampRoot.transform, false);
            warningLightObject.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            var warningLight = warningLightObject.AddComponent<Light>();
            warningLight.type = LightType.Point;
            warningLight.color = new Color(1f, 0.12f, 0.10f, 1f);
            warningLight.intensity = 0f;
            warningLight.range = 2.5f;

            // 安全ランプ（緑。組 3 の安全反応時に点灯）
            var safeLightObject = new GameObject("SafeLampLight");
            safeLightObject.transform.SetParent(chamber.transform, false);
            safeLightObject.transform.localPosition = new Vector3(0f, 0.30f, SizeDraftChamber.z * 0.5f);
            var safeLight = safeLightObject.AddComponent<Light>();
            safeLight.type = LightType.Point;
            safeLight.color = new Color(0.25f, 0.95f, 0.45f, 1f);
            safeLight.intensity = 0f;
            safeLight.range = 1.5f;

            // ---- 反応ビーカー（チャンバー中央に固定） ----
            var beakerRoot = new GameObject("ReactionBeaker");
            beakerRoot.transform.SetParent(chamber.transform, false);
            beakerRoot.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            beakerRoot.transform.localRotation = Quaternion.identity;
            LoadModelOrFallback("receiving_beaker", SizeReactionBeaker, beakerRoot.transform);

            var beakerContainer = beakerRoot.AddComponent<WaterContainerState>();
            beakerContainer.SetState(0f, 0f);

            var beakerCollider = beakerRoot.AddComponent<SphereCollider>();
            beakerCollider.center = new Vector3(0f, SizeReactionBeaker.y * 0.9f, 0f);
            beakerCollider.radius = SizeReactionBeaker.x * 0.55f;
            beakerCollider.isTrigger = true;

            var beakerReceiver = beakerRoot.AddComponent<WaterReceiver>();
            SetObjectField(beakerReceiver, "targetContainer", beakerContainer);

            var reactionBeaker = beakerRoot.AddComponent<ReactionBeaker>();
            SetObjectField(reactionBeaker, "reactionTable", s_ReactionTable);
            SetObjectField(reactionBeaker, "waterReceiver", beakerReceiver);
            SetObjectField(reactionBeaker, "containerState", beakerContainer);
            context.ReactionBeakerObject = reactionBeaker;

            EnsureNamedChild(beakerRoot.transform, "BeakerMouth", new Vector3(0f, SizeReactionBeaker.y, 0f));

            // ---- 薬品ボトル 5 本（棚に並べる） ----
            // 薬品棚はドラフトチャンバーの左手前（チャンバーの占有領域 x -0.30〜0.60 / z -0.30〜0.30 の外）へ置く
            var shelf = new GameObject("ChemicalShelf");
            shelf.transform.SetParent(bench.transform, false);
            shelf.transform.localPosition = new Vector3(-0.60f, k_WorkbenchTopY, -0.22f);
            shelf.transform.localRotation = Quaternion.identity;
            AddPart(shelf.transform, "ShelfBoard", PrimitiveType.Cube,
                new Vector3(0f, 0f, 0f), new Vector3(0.62f, 0.02f, 0.24f), s_Materials.MetalStand, true, null);
            AddPart(shelf.transform, "ShelfRiser", PrimitiveType.Cube,
                new Vector3(0f, -0.06f, -0.10f), new Vector3(0.60f, 0.12f, 0.02f), s_Materials.MetalDark, false, null);

            for (int i = 0; i < k_ChemicalBottleTypes.Length; i++)
            {
                CreateChemicalBottle(shelf.transform, k_ChemicalBottleObjectNames[i], k_ChemicalBottleTypes[i],
                    new Vector3(-0.24f + 0.12f * i, 0.012f, 0f));
            }

            // ---- 作業トレイのソケット 5 個（Gathering 判定に使う） ----
            var trayRoot = new GameObject("TraySockets");
            trayRoot.transform.SetParent(bench.transform, false);
            trayRoot.transform.localPosition = new Vector3(0.15f, k_WorkbenchTopY, 0.36f);
            trayRoot.transform.localRotation = Quaternion.identity;
            AddPart(trayRoot.transform, "TrayBoard", PrimitiveType.Cube,
                new Vector3(0f, 0f, 0f), new Vector3(0.72f, 0.02f, 0.16f), s_Materials.MetalStand, true, null);

            var traySockets = new XRSocketInteractor[k_ChemicalBottleTypes.Length];
            for (int i = 0; i < traySockets.Length; i++)
            {
                var socketObject = new GameObject("TraySocket_" + (i + 1));
                socketObject.transform.SetParent(trayRoot.transform, false);
                socketObject.transform.localPosition = new Vector3(-0.28f + 0.14f * i, 0.02f, 0f);
                socketObject.transform.localRotation = Quaternion.identity;
                AddSocketCollider(socketObject, new Vector3(0.10f, 0.20f, 0.10f));
                var socket = socketObject.AddComponent<XRSocketInteractor>();
                socket.attachTransform = CreateAttachTransform(socketObject.transform).transform;
                traySockets[i] = socket;
            }

            context.TraySockets = traySockets;

            // ---- 強制排気＆洗浄ボタン ----
            PressableVRButton exhaustButton = CreateStationButton(bench.transform, "Btn_ExhaustWash",
                new Vector3(0.72f, k_WorkbenchTopY + 0.02f, 0.30f), StationButtonBinder.StationCommand.None);
            context.ExhaustButton = exhaustButton;

            // ---- ドラフトチャンバーコントローラ ----
            var draftChamber = stationRoot.AddComponent<DraftChamberController>();
            SetObjectField(draftChamber, "reactionBeaker", reactionBeaker);
            SetObjectField(draftChamber, "exhaustButton", exhaustButton);
            SetObjectField(draftChamber, "shutter", shutter);
            SetObjectField(draftChamber, "warningLampRotator", lampRoot.transform);
            SetObjectField(draftChamber, "warningLampLight", warningLight);
            SetObjectField(draftChamber, "warningLampRenderer", lampDome.GetComponent<Renderer>());
            SetObjectField(draftChamber, "safeLampLight", safeLight);
            context.DraftChamber = draftChamber;
            context.ShutterTransform = shutter;

            // ---- ミッションコントローラ ----
            var chemicalController = stationRoot.AddComponent<ChemicalMissionController>();
            SetObjectField(chemicalController, "consoleUI", context.ConsoleUI);
            SetObjectField(chemicalController, "draftChamber", draftChamber);
            var socketObjects = new UnityEngine.Object[traySockets.Length];
            for (int i = 0; i < traySockets.Length; i++) socketObjects[i] = traySockets[i];
            SetObjectArrayField(chemicalController, "traySockets", socketObjects);
            context.ChemicalController = chemicalController;

            // 短文ガイド UI（チャンバー直上）
            context.ChemicalPrompt = CreatePromptUI(chamber.transform, "ChemicalStation_Prompt",
                k_TargetChemicalStation, new Vector3(0f, SizeDraftChamber.y + 0.15f, 0f), context.XrCamera);
            SetObjectField(chemicalController, "promptUI", context.ChemicalPrompt);

            Debug.Log("[SceneBuilder] ChemicalStation を構築しました（ドラフトチャンバー / 薬品ボトル 5 本 / トレイソケット 5 個 / 排気ボタン）");
        }

        /// <summary>
        /// 薬品ボトルを生成する（§3.3）。<see cref="PourableContainer"/> + <see cref="WaterContainerState"/> +
        /// <see cref="ChemicalBottle"/> を既存 <see cref="CreateGrabbableContainer"/> と同じ構成で付与する。
        /// </summary>
        static ChemicalBottle CreateChemicalBottle(Transform parent, string objectName, ChemicalType chemicalType,
            Vector3 localPosition)
        {
            var root = new GameObject(objectName);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = Quaternion.identity;

            LoadModelOrFallback("muddy_water_bottle", SizeChemicalBottle, root.transform);
            EnsureBoxCollider(root, new Vector3(0f, SizeChemicalBottle.y * 0.5f, 0f), SizeChemicalBottle, false);

            // ラベル面（ChemicalBottle が labelColor を _BaseColor へ反映する）
            GameObject labelPart = AddPart(root.transform, "Label", PrimitiveType.Cube,
                new Vector3(0f, 0.085f, 0f), new Vector3(0.078f, 0.05f, 0.078f), s_Materials.BaseBody, false, null);

            var grab = root.AddComponent<XRGrabInteractable>();
            Rigidbody body = root.GetComponent<Rigidbody>();
            if (body == null) body = root.AddComponent<Rigidbody>();
            body.useGravity = true;
            body.mass = 0.10f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            var container = root.AddComponent<WaterContainerState>();
            container.waterAmount = 1.0f;
            container.turbidity = 0.0f;

            var pourable = root.AddComponent<PourableContainer>();
            Transform pourOrigin = EnsureNamedChild(root.transform, "PourOrigin", new Vector3(0f, 0.24f, 0f));
            SetObjectField(pourable, "pourOrigin", pourOrigin);

            var receiverObject = new GameObject("WaterReceiver");
            receiverObject.transform.SetParent(root.transform, false);
            receiverObject.transform.localPosition = new Vector3(0f, SizeChemicalBottle.y * 0.98f, 0f);
            var receiverCollider = receiverObject.AddComponent<SphereCollider>();
            receiverCollider.radius = SizeChemicalBottle.x * 0.4f;
            receiverCollider.isTrigger = true;
            var receiver = receiverObject.AddComponent<WaterReceiver>();
            SetObjectField(receiver, "targetContainer", container);

            ParticleSystem pourParticles = CreateParticles(root.transform, "PourParticles",
                new Vector3(0f, 0.24f, 0f), s_Materials.LiquidWater,
                0.008f, 0.10f, 0.4f, 18f, ChemicalPresets.GetLabelColor(chemicalType));
            SetObjectField(pourable, "pourParticles", pourParticles);

            var chemicalBottle = root.AddComponent<ChemicalBottle>();
            SetIntField(chemicalBottle, "chemicalType", (int)chemicalType);
            SetColorField(chemicalBottle, "labelColor", ChemicalPresets.GetLabelColor(chemicalType));
            SetColorField(chemicalBottle, "liquidColor", ChemicalPresets.GetLabelColor(chemicalType));
            SetObjectField(chemicalBottle, "pourableContainer", pourable);
            SetObjectField(chemicalBottle, "labelRenderer", labelPart.GetComponent<Renderer>());

            var resettable = root.AddComponent<ResettableObject>();
            SetObjectField(resettable, "grabInteractable", grab);
            SetObjectField(resettable, "waterContainerState", container);

            AddFeedbackHooks(root, SurfaceMaterialType.Glass);
            return chemicalBottle;
        }

        // =====================================================================
        // W6 追加: VFX 6 種のシーン配置（計画 §3.5。C-3 対応）
        // =====================================================================

        static void BuildVfxObjects(BuildContext context)
        {
            var vfxRoot = new GameObject("VfxRoot");
            vfxRoot.transform.SetParent(null);
            vfxRoot.transform.position = Vector3.zero;
            vfxRoot.transform.rotation = Quaternion.identity;
            context.VfxRoot = vfxRoot.transform;

            // ---- 注水流（M1 ろ過筒上部 / M3 反応ビーカー上方） ----
            context.PourStreamFiltration = CreateEffectObject<PourStreamEffect>("Vfx_PourStream_Filtration",
                context.FiltrationTransform, new Vector3(0f, k_FilterTopReceiverY + 0.05f, 0f));
            SetObjectField(context.PourStreamFiltration, "dropletTexture", LoadEffectTexture("droplet"));

            context.PourStreamBeaker = CreateEffectObject<PourStreamEffect>("Vfx_PourStream_Beaker",
                context.ReactionBeakerObject.transform, new Vector3(0f, SizeReactionBeaker.y + 0.04f, 0f));
            SetObjectField(context.PourStreamBeaker, "dropletTexture", LoadEffectTexture("droplet"));

            // ---- 着水・飛沫（ろ過滴下口 / 蒸留出口 / 反応ビーカー） ----
            context.SplashFiltration = CreateEffectObject<SplashEffect>("Vfx_Splash_Filtration",
                context.FiltrationTransform, new Vector3(0f, k_FilterNozzleY, 0f));
            SetObjectField(context.SplashFiltration, "dropletTexture", LoadEffectTexture("droplet"));
            SetObjectField(context.SplashFiltration, "ringTexture", LoadEffectTexture("ring"));

            context.SplashDistillation = CreateEffectObject<SplashEffect>("Vfx_Splash_Distillation",
                context.DistillationTransform, CondenserOutletLocal);
            SetObjectField(context.SplashDistillation, "dropletTexture", LoadEffectTexture("droplet"));
            SetObjectField(context.SplashDistillation, "ringTexture", LoadEffectTexture("ring"));

            context.SplashBeaker = CreateEffectObject<SplashEffect>("Vfx_Splash_Beaker",
                context.ReactionBeakerObject.transform, new Vector3(0f, SizeReactionBeaker.y * 0.8f, 0f));
            SetObjectField(context.SplashBeaker, "dropletTexture", LoadEffectTexture("droplet"));
            SetObjectField(context.SplashBeaker, "ringTexture", LoadEffectTexture("ring"));

            // ---- 泡（蒸留フラスコ / 反応ビーカー） ----
            context.BubbleFlask = CreateEffectObject<BubbleEffect>("Vfx_Bubble_Flask",
                context.DistillationTransform, new Vector3(0f, 0.08f, 0f));
            SetObjectField(context.BubbleFlask, "softCircleTexture", LoadEffectTexture("soft_circle"));

            context.BubbleBeaker = CreateEffectObject<BubbleEffect>("Vfx_Bubble_Beaker",
                context.ReactionBeakerObject.transform, new Vector3(0f, 0.04f, 0f));
            SetObjectField(context.BubbleBeaker, "softCircleTexture", LoadEffectTexture("soft_circle"));

            // ---- 蒸気（蒸留フラスコ / 反応ビーカー / 黄緑バリアント） ----
            context.SteamFlask = CreateEffectObject<SteamEffect>("Vfx_Steam_Flask",
                context.DistillationTransform, new Vector3(0f, 0.30f, 0f));
            SetObjectField(context.SteamFlask, "steamPuffTexture", LoadEffectTexture("steam_puff"));

            context.SteamBeaker = CreateEffectObject<SteamEffect>("Vfx_Steam_Beaker",
                context.ReactionBeakerObject.transform, new Vector3(0f, SizeReactionBeaker.y, 0f));
            SetObjectField(context.SteamBeaker, "steamPuffTexture", LoadEffectTexture("steam_puff"));

            // 組 1（有毒ガス）用の黄緑バリアント。VFX クラスは変更せず色だけ差し替える（§3.5）。
            context.SteamBeakerChlorine = CreateEffectObject<SteamEffect>("Vfx_Steam_Chlorine",
                context.ReactionBeakerObject.transform, new Vector3(0f, SizeReactionBeaker.y, 0f));
            SetObjectField(context.SteamBeakerChlorine, "steamPuffTexture", LoadEffectTexture("steam_puff"));
            var chlorineColor = new Color(0.65f, 0.92f, 0.18f, 0.85f);
            SetColorField(context.SteamBeakerChlorine, "normalSteamColor", chlorineColor);
            SetColorField(context.SteamBeakerChlorine, "overheatSteamColor", chlorineColor);

            // ---- 発熱グロー（加熱面 / 反応ビーカー底） ----
            context.HeaterGlowPlate = CreateEffectObject<HeaterGlowEffect>("Vfx_HeaterGlow_Plate",
                context.DistillationTransform, new Vector3(0f, 0.03f, 0f));
            SetObjectField(context.HeaterGlowPlate, "emberTexture", LoadEffectTexture("spark"));

            context.HeaterGlowBeaker = CreateEffectObject<HeaterGlowEffect>("Vfx_HeaterGlow_Beaker",
                context.ReactionBeakerObject.transform, new Vector3(0f, 0.01f, 0f));
            SetObjectField(context.HeaterGlowBeaker, "emberTexture", LoadEffectTexture("spark"));

            // ---- 成功スパーク（純水完成 / ターゲット命中 / ミッション完了） ----
            context.PureWaterSparkle = CreateEffectObject<SuccessSparkleEffect>("Vfx_Sparkle_PureWater",
                context.BeakerDistillation.transform, new Vector3(0f, 0.16f, 0f));
            SetObjectField(context.PureWaterSparkle, "sparkTexture", LoadEffectTexture("spark"));
            SetObjectField(context.PureWaterSparkle, "ringTexture", LoadEffectTexture("ring"));

            context.TargetRingSparkle = CreateEffectObject<SuccessSparkleEffect>("Vfx_Sparkle_TargetRing",
                context.TargetRingTransform, Vector3.zero);
            SetObjectField(context.TargetRingSparkle, "sparkTexture", LoadEffectTexture("spark"));
            SetObjectField(context.TargetRingSparkle, "ringTexture", LoadEffectTexture("ring"));

            context.CompletedSparkle = CreateEffectObject<SuccessSparkleEffect>("Vfx_Sparkle_Completed",
                context.Console, new Vector3(0f, 1.95f, 0f));
            SetObjectField(context.CompletedSparkle, "sparkTexture", LoadEffectTexture("spark"));
            SetObjectField(context.CompletedSparkle, "ringTexture", LoadEffectTexture("ring"));

            Debug.Log("[SceneBuilder] VFX 一式を配置しました（PourStream x2 / Splash x3 / Bubble x2 / Steam x3 / HeaterGlow x2 / Sparkle x3）");
        }

        // =====================================================================
        // W6 追加: Feedback サービスの配置と結線（計画 §3.1 / §4.3）
        // =====================================================================

        static void BuildFeedbackServices(BuildContext context)
        {
            var servicesRoot = new GameObject("FeedbackServices");
            servicesRoot.transform.SetParent(null);
            servicesRoot.transform.position = Vector3.zero;
            servicesRoot.transform.rotation = Quaternion.identity;

            // ---- 音声再生層（Assets/Audio の WAV 全 20 種を割り当てる） ----
            var audioService = servicesRoot.AddComponent<AudioPlaybackService>();
            context.AudioService = audioService;

            SetObjectField(audioService, "uiSelect", LoadAudioClip("ui_select"));
            SetObjectField(audioService, "grab", LoadAudioClip("grab"));
            SetObjectField(audioService, "socketSnap", LoadAudioClip("socket_snap"));
            SetObjectField(audioService, "pourLoop", LoadAudioClip("pour_loop"));
            SetObjectField(audioService, "splash", LoadAudioClip("splash"));
            SetObjectField(audioService, "filterBubbling", LoadAudioClip("filter_bubbling"));
            SetObjectField(audioService, "clogError", LoadAudioClip("clog_error"));
            SetObjectField(audioService, "buttonClick", LoadAudioClip("button_click"));
            SetObjectField(audioService, "heaterHum", LoadAudioClip("heater_hum"));
            SetObjectField(audioService, "boiling", LoadAudioClip("boiling"));
            SetObjectField(audioService, "steamHiss", LoadAudioClip("steam_hiss"));
            SetObjectField(audioService, "successChime", LoadAudioClip("success_chime"));
            SetObjectField(audioService, "missionComplete", LoadAudioClip("mission_complete"));
            SetObjectField(audioService, "drink", LoadAudioClip("drink"));
            SetObjectField(audioService, "reset", LoadAudioClip("reset"));
            SetObjectField(audioService, "gravitySwitch", LoadAudioClip("gravity_switch"));
            SetObjectField(audioService, "metalDrop", LoadAudioClip("metal_drop"));
            SetObjectField(audioService, "ballBounce", LoadAudioClip("ball_bounce"));
            SetObjectField(audioService, "alarmLoop", LoadAudioClip("alarm_loop"));
            SetObjectField(audioService, "exhaustFan", LoadAudioClip("exhaust_fan"));

            var hapticService = servicesRoot.AddComponent<HapticAudioFeedbackService>();
            SetObjectField(hapticService, "audioService", audioService);
            context.HapticAudioService = hapticService;

            // ---- イベント → VFX 仲介ブリッジ ----
            var bridge = servicesRoot.AddComponent<MissionVfxBridge>();
            context.VfxBridge = bridge;

            SetObjectField(bridge, "filtrationUnit", context.Filtration);
            SetObjectField(bridge, "distillationUnit", context.Distillation);
            SetObjectField(bridge, "heaterPlate", context.Heater);

            var pourSources = UnityEngine.Object.FindObjectsByType<PourableContainer>(FindObjectsSortMode.None);
            var pourSourceObjects = new UnityEngine.Object[pourSources.Length];
            for (int i = 0; i < pourSources.Length; i++) pourSourceObjects[i] = pourSources[i];
            SetObjectArrayField(bridge, "pourSources", pourSourceObjects);

            SetObjectField(bridge, "throwStation", context.ThrowStation);
            SetObjectField(bridge, "gravityFieldManager", context.GravityFieldManager);
            SetObjectField(bridge, "gravityConsoleFrame", context.GravityConsoleFrame);
            SetObjectField(bridge, "reactionBeaker", context.ReactionBeakerObject);
            SetObjectField(bridge, "draftChamber", context.DraftChamber);
            SetObjectField(bridge, "beakerShakeTarget", context.ReactionBeakerObject.transform);
            SetObjectField(bridge, "missionManager", context.MissionManager);

            SetObjectField(bridge, "pureWaterSparkle", context.PureWaterSparkle);
            SetObjectField(bridge, "targetRingSparkle", context.TargetRingSparkle);
            SetObjectField(bridge, "completedSparkle", context.CompletedSparkle);

            SetObjectField(bridge, "pourStreamFiltration", context.PourStreamFiltration);
            SetObjectField(bridge, "pourStreamBeaker", context.PourStreamBeaker);
            SetObjectField(bridge, "splashFiltration", context.SplashFiltration);
            SetObjectField(bridge, "splashDistillation", context.SplashDistillation);
            SetObjectField(bridge, "splashBeaker", context.SplashBeaker);
            SetObjectField(bridge, "bubbleFlask", context.BubbleFlask);
            SetObjectField(bridge, "bubbleBeaker", context.BubbleBeaker);
            SetObjectField(bridge, "steamFlask", context.SteamFlask);
            SetObjectField(bridge, "steamBeaker", context.SteamBeaker);
            SetObjectField(bridge, "steamBeakerChlorine", context.SteamBeakerChlorine);
            SetObjectField(bridge, "heaterGlowPlate", context.HeaterGlowPlate);
            SetObjectField(bridge, "heaterGlowBeaker", context.HeaterGlowBeaker);

            // ---- 純水完成の褒め演出（設計 3-3） ----
            var celebration = servicesRoot.AddComponent<PureWaterCelebrationSequence>();
            SetObjectField(celebration, "distillationUnit", context.Distillation);
            SetObjectField(celebration, "vfxBridge", bridge);
            SetObjectField(celebration, "beakerTarget", context.BeakerDistillation.transform);
            Transform liquidMesh = FindDescendant(context.BeakerDistillation.transform, LiquidMeshName);
            if (liquidMesh != null) SetObjectField(celebration, "liquidRenderer", liquidMesh.GetComponent<Renderer>());
            SetObjectField(celebration, "finalDropSplash", context.SplashDistillation);
            SetObjectField(celebration, "sparkle", context.PureWaterSparkle);
            SetObjectField(celebration, "heaterGlowEffect", context.HeaterGlowPlate);
            SetObjectField(celebration, "bubbleEffect", context.BubbleFlask);
            SetObjectField(celebration, "steamEffect", context.SteamFlask);

            var celebrationLightObject = new GameObject("CelebrationLight");
            celebrationLightObject.transform.SetParent(context.BeakerDistillation.transform, false);
            celebrationLightObject.transform.localPosition = new Vector3(0f, 0.20f, 0f);
            var celebrationLight = celebrationLightObject.AddComponent<Light>();
            celebrationLight.type = LightType.Point;
            celebrationLight.color = new Color(0.55f, 0.95f, 1f, 1f);
            celebrationLight.intensity = 0f;
            celebrationLight.range = 1.6f;
            SetObjectField(celebration, "celebrationLight", celebrationLight);

            Transform labelRoot;
            TMP_Text labelText = CreateWorldLabel(context.BeakerDistillation.transform, "PureWaterLabel",
                new Vector3(0f, 0.34f, 0f), PureWaterCelebrationSequence.DefaultLabelText, true, out labelRoot);
            SetObjectField(celebration, "hologramLabelRoot", labelRoot);
            SetObjectField(celebration, "hologramLabelText", labelText);

            // ---- 任意ボーナス：純水の飲水アクション（設計 3-3 末尾） ----
            var drinkable = context.BeakerDistillation.gameObject.AddComponent<DrinkableWaterInteractable>();
            SetObjectField(drinkable, "grabInteractable", context.BeakerDistillation.GetComponent<XRGrabInteractable>());
            Transform beakerMouth = EnsureNamedChild(context.BeakerDistillation.transform, "BeakerMouth",
                new Vector3(0f, SizeReceivingBeaker.y, 0f));
            SetObjectField(drinkable, "beakerMouth", beakerMouth);
            SetObjectField(drinkable, "container", context.BeakerDistillation);
            if (context.XrCamera != null) SetObjectField(drinkable, "targetCamera", context.XrCamera);
            SetObjectField(drinkable, "missionManager", context.MissionManager);

            Transform badgeRoot;
            TMP_Text badgeText = CreateWorldLabel(context.BeakerDistillation.transform, "DrinkBonusBadge",
                new Vector3(0f, 0.46f, 0f), DrinkableWaterInteractable.BonusBadgeText, false, out badgeRoot);
            SetObjectField(drinkable, "bonusBadgeRoot", badgeRoot.gameObject);
            SetObjectField(drinkable, "bonusBadgeText", badgeText);

            var badgeLightObject = new GameObject("BadgeLight");
            badgeLightObject.transform.SetParent(context.BeakerDistillation.transform, false);
            badgeLightObject.transform.localPosition = new Vector3(0f, 0.30f, 0f);
            var badgeLight = badgeLightObject.AddComponent<Light>();
            badgeLight.type = LightType.Point;
            badgeLight.color = new Color(1f, 0.92f, 0.45f, 1f);
            badgeLight.intensity = 0f;
            badgeLight.range = 1.2f;
            SetObjectField(drinkable, "badgeLight", badgeLight);

            // ---- 既存インタラクティブへのハプティクス・SE 結線（W6-08） ----
            AddFeedbackHooks(context.Filtration.gameObject, SurfaceMaterialType.Glass);
            AddFeedbackHooks(context.Distillation.gameObject, SurfaceMaterialType.Metal);
            AddFeedbackHooks(context.Heater.gameObject, SurfaceMaterialType.Metal);
            AddFeedbackHooks(context.BottleGrab.gameObject, SurfaceMaterialType.Plastic);
            AddFeedbackHooks(context.BeakerFiltration.gameObject, SurfaceMaterialType.Glass);
            AddFeedbackHooks(context.BeakerDistillation.gameObject, SurfaceMaterialType.Glass);
            AddFeedbackHooks(context.Flask.gameObject, SurfaceMaterialType.Glass);

            Debug.Log("[SceneBuilder] FeedbackServices を構築しました（AudioClip 20 種 / ハプティクス / VFX ブリッジ / 純水演出 / 飲水ボーナス）");
        }

        // =====================================================================
        // W6 追加: ステーション共通ヘルパー
        // =====================================================================

        /// <summary>指定名の子 Transform を探し、無ければ生成して返す（FBX の必須子オブジェクト契約用）。</summary>
        static Transform EnsureNamedChild(Transform parent, string childName, Vector3 localPosition)
        {
            Transform found = FindDescendant(parent, childName);
            if (found != null) return found;

            var child = new GameObject(childName);
            child.transform.SetParent(parent, false);
            child.transform.localPosition = localPosition;
            child.transform.localRotation = Quaternion.identity;
            return child.transform;
        }

        static void AddSocketCollider(GameObject target, Vector3 size)
        {
            var box = target.GetComponent<BoxCollider>();
            if (box == null) box = target.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = size;
            box.isTrigger = true;
        }

        static GameObject CreateAttachTransform(Transform parent)
        {
            var attach = new GameObject("AttachTransform");
            attach.transform.SetParent(parent, false);
            attach.transform.localPosition = Vector3.zero;
            attach.transform.localRotation = Quaternion.identity;
            return attach;
        }

        /// <summary>
        /// 重力の影響を受ける球体オブジェクト（鉄球 / 重り / 投てきボール）を生成する。
        /// </summary>
        static Rigidbody CreateGravityBall(string objectName, Vector3 worldPosition, float diameter,
            Material material, GravityFieldManager fieldManager, out XRGrabInteractable grab)
        {
            var root = new GameObject(objectName);
            root.transform.SetParent(null);
            root.transform.position = worldPosition;
            root.transform.rotation = Quaternion.identity;

            AddPart(root.transform, "BallMesh", PrimitiveType.Sphere, Vector3.zero,
                new Vector3(diameter, diameter, diameter), material, false, null);

            var collider = root.AddComponent<SphereCollider>();
            collider.radius = diameter * 0.5f;
            collider.center = Vector3.zero;

            grab = root.AddComponent<XRGrabInteractable>();

            // XRGrabInteractable は RequireComponent(Rigidbody) を持つため、この時点で Rigidbody は既に付与されている。
            // ここで AddComponent<Rigidbody>() を呼ぶと重複追加になり null が返るため、既存を取得してから無い場合のみ追加する。
            Rigidbody body = root.GetComponent<Rigidbody>();
            if (body == null) body = root.AddComponent<Rigidbody>();
            body.mass = 0.2f;
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            var gravityBody = root.AddComponent<GravityAffectedBody>();
            SetObjectField(gravityBody, "gravityFieldManager", fieldManager);

            var resettable = root.AddComponent<ResettableObject>();
            SetObjectField(resettable, "grabInteractable", grab);

            return body;
        }

        /// <summary>
        /// 物理ボタン（Cube 本体 + 子 ButtonMesh + XRSimpleInteractable + PressableVRButton）を生成する。
        /// </summary>
        static PressableVRButton CreateStationButton(Transform parent, string objectName, Vector3 localPosition,
            StationButtonBinder.StationCommand command)
        {
            var buttonObject = new GameObject(objectName);
            buttonObject.transform.SetParent(parent, false);
            buttonObject.transform.localPosition = localPosition;
            buttonObject.transform.localRotation = Quaternion.identity;

            GameObject mesh = AddPart(buttonObject.transform, "ButtonMesh", PrimitiveType.Cube,
                new Vector3(0f, 0.008f, 0f), new Vector3(0.12f, 0.016f, 0.12f), s_Materials.ButtonPower, false, null);
            EnsureBoxCollider(buttonObject, new Vector3(0f, 0.008f, 0f), new Vector3(0.12f, 0.016f, 0.12f), false);

            var interactable = buttonObject.AddComponent<XRSimpleInteractable>();
            var pressable = buttonObject.AddComponent<PressableVRButton>();
            SetObjectField(pressable, "simpleInteractable", interactable);
            SetObjectField(pressable, "buttonRenderer", mesh.GetComponent<Renderer>());
            SetObjectField(pressable, "buttonVisual", mesh.transform);

            var binder = buttonObject.AddComponent<StationButtonBinder>();
            SetIntField(binder, "command", (int)command);
            SetObjectField(binder, "button", pressable);

            AddFeedbackHooks(buttonObject, SurfaceMaterialType.Plastic);
            return pressable;
        }

        static void BindStationButton(PressableVRButton button, StationButtonBinder.StationCommand command,
            GravityFieldManager fieldManager, DropExperimentStation dropStation,
            PendulumExperimentStation pendulumStation, TargetThrowStation throwStation,
            GravityMissionController gravityController)
        {
            if (button == null) return;

            var binder = button.GetComponent<StationButtonBinder>();
            if (binder == null) binder = button.gameObject.AddComponent<StationButtonBinder>();

            SetIntField(binder, "command", (int)command);
            SetObjectField(binder, "button", button);
            SetObjectField(binder, "gravityFieldManager", fieldManager);
            SetObjectField(binder, "dropStation", dropStation);
            SetObjectField(binder, "pendulumStation", pendulumStation);
            SetObjectField(binder, "throwStation", throwStation);
            SetObjectField(binder, "gravityController", gravityController);
        }

        /// <summary>
        /// Effects シーン配置用の空 GameObject + コンポーネントを生成する（§3.5。prefab 化しない）。
        /// </summary>
        static T CreateEffectObject<T>(string objectName, Transform parent, Vector3 localPosition)
            where T : Component
        {
            var effectObject = new GameObject(objectName);
            effectObject.transform.SetParent(parent, false);
            effectObject.transform.localPosition = localPosition;
            effectObject.transform.localRotation = Quaternion.identity;
            effectObject.transform.localScale = Vector3.one;
            return effectObject.AddComponent<T>();
        }

        static void AddFeedbackHooks(GameObject target, SurfaceMaterialType material)
        {
            if (target == null) return;

            var hooks = target.GetComponent<MissionFeedbackHooks>();
            if (hooks == null) hooks = target.AddComponent<MissionFeedbackHooks>();
            SetIntField(hooks, "surfaceMaterial", (int)material);
        }

        static void SetBoolField(UnityEngine.Object target, string fieldName, bool value)
        {
            if (target == null) return;

            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[SceneBuilder] シリアライズフィールド '" + fieldName + "' が " +
                                 target.GetType().Name + " に見つかりません。");
                return;
            }

            property.boolValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static Texture2D LoadEffectTexture(string fileName)
        {
            string path = k_EffectTextureFolder + "/" + fileName + ".png";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
            {
                Debug.LogWarning("[SceneBuilder] VFX テクスチャが見つかりません（手続き生成のフォールバックを使用）: " + path);
            }

            return texture;
        }

        static AudioClip LoadAudioClip(string fileName)
        {
            string path = k_AudioFolder + "/" + fileName + ".wav";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null)
            {
                Debug.LogWarning("[SceneBuilder] 効果音が見つかりません: " + path);
            }

            return clip;
        }

        /// <summary>
        /// World Space の簡易テキストラベルを生成する（純水完成ラベル / 飲水バッジ用）。
        /// 返す <paramref name="labelRoot"/> は等倍スケール（1.0）のホルダーで、
        /// 演出側が localScale を 0→1 へ動かせるようにする。実際の Canvas はその子で 0.001 倍。
        /// </summary>
        /// <param name="startVisible">true なら表示状態（スケール 0）、false なら非表示で生成する。</param>
        static TMP_Text CreateWorldLabel(Transform parent, string objectName, Vector3 localPosition,
            string text, bool startVisible, out Transform labelRoot)
        {
            var holder = new GameObject(objectName);
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = localPosition;
            // 親（蒸留ビーカー）は作業台の向きに合わせて回転しており、そのままだと
            // Canvas の表側がプレイヤーと反対を向いて鏡文字になるため 180° 回す
            holder.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            holder.transform.localScale = startVisible ? Vector3.zero : Vector3.one;
            holder.SetActive(startVisible);

            var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            canvasObject.transform.SetParent(holder.transform, false);
            canvasObject.transform.localPosition = Vector3.zero;
            canvasObject.transform.localRotation = Quaternion.identity;
            canvasObject.transform.localScale = new Vector3(k_UiCanvasScale, k_UiCanvasScale, k_UiCanvasScale);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            var canvasRect = canvasObject.GetComponent<RectTransform>();
            canvasRect.sizeDelta = PromptCanvasSize;

            Image background = CreateImage(canvasRect, "Background",
                new Color(10f / 255f, 18f / 255f, 30f / 255f, 0.82f));
            background.rectTransform.anchorMin = Vector2.zero;
            background.rectTransform.anchorMax = Vector2.one;
            background.rectTransform.offsetMin = Vector2.zero;
            background.rectTransform.offsetMax = Vector2.zero;

            TMP_Text label = CreateText(canvasRect, "Label", 34f, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, true);
            label.text = text;

            labelRoot = holder.transform;
            return label;
        }

        // =====================================================================
        // ミッション進行の配線
        // =====================================================================

        static void WireMissionFlow(BuildContext context)
        {
            var controller = context.Console.gameObject.AddComponent<WaterPurificationMissionController>();
            context.MissionController = controller;

            SetObjectField(controller, "missionManager", context.MissionManager);
            SetObjectField(controller, "filtrationUnit", context.Filtration);
            SetObjectField(controller, "distillationUnit", context.Distillation);
            SetObjectField(controller, "muddyWaterBottle", context.BottleGrab);
            SetObjectField(controller, "promptUI", context.WaterSourcePrompt);

            if (context.FilterItems != null && context.FilterItems.Length > 0)
            {
                var items = new UnityEngine.Object[context.FilterItems.Length];
                for (int i = 0; i < context.FilterItems.Length; i++) items[i] = context.FilterItems[i];
                SetObjectArrayField(controller, "filterLayerItems", items);
            }

            // ---- W6 追加（計画 §3.1）: M2 / M3 コントローラも同じ MissionManager へ結線する ----
            // 各コントローラは Start で MissionManager.RegisterController(this) を自己実行する。
            if (context.GravityController != null)
            {
                SetObjectField(context.GravityController, "missionManager", context.MissionManager);
            }

            if (context.ChemicalController != null)
            {
                SetObjectField(context.ChemicalController, "missionManager", context.MissionManager);
                SetObjectField(context.ChemicalController, "consoleUI", context.ConsoleUI);
            }
        }

        // =====================================================================
        // チュートリアル／動線ナビゲーション Phase 1（字幕のみ・音声なし）
        // =====================================================================

        /// <summary>
        /// ガイド基盤（Services/Guide）を生成し、字幕 View / ブリッジ / マネージャと
        /// 既存ミッション基盤の public 依存を配線する。
        /// 既存スクリプトは変更せず、購読による接続のみで成立させる（レビュー A-2 / A-3）。
        /// </summary>
        static void BuildGuidanceSystem(BuildContext context)
        {
            // ---- データアセット（手書き YAML は作らず Editor スクリプト経由：レビュー B-3） ----
            context.GuideIntroSequence = GuideSequenceAssetBuilder.BuildIntroSequence();
            context.GuideWaterSequence = GuideSequenceAssetBuilder.BuildWaterPurificationSequence();

            // ---- Services/Guide ルート（シーン直下のサービス置き場を 1 か所に集約する規約） ----
            // BuildFeedbackServices が先に作るサービス群と同じ階層にぶら下げる。
            Transform servicesRoot = null;
            var existingServices = GameObject.Find("Services");
            if (existingServices != null) servicesRoot = existingServices.transform;

            GameObject guideRoot;
            if (servicesRoot != null)
            {
                guideRoot = servicesRoot.gameObject;
            }
            else
            {
                guideRoot = new GameObject("Services");
                guideRoot.transform.SetParent(null);
                guideRoot.transform.position = Vector3.zero;
                guideRoot.transform.rotation = Quaternion.identity;
            }

            var guideChild = new GameObject("Guide");
            guideChild.transform.SetParent(guideRoot.transform, false);

            // ---- 字幕 View（Canvas は DesktopSubtitleView が実行時に生成する） ----
            var desktopView = guideChild.AddComponent<DesktopSubtitleView>();
            context.DesktopSubtitleView = desktopView;

            // ---- 字幕 Presenter ----
            var presenter = guideChild.AddComponent<SubtitlePresenter>();
            SetObjectField(presenter, "desktopView", desktopView);
            context.SubtitlePresenter = presenter;

            // ---- ミッションイベント・ブリッジ ----
            var bridge = guideChild.AddComponent<MissionEventBridge>();
            context.GuideBridge = bridge;

            SetObjectField(bridge, "missionManager", context.MissionManager);
            SetObjectField(bridge, "missionController", context.MissionController);
            SetObjectField(bridge, "filtrationUnit", context.Filtration);
            SetObjectField(bridge, "distillationUnit", context.Distillation);
            SetObjectField(bridge, "muddyWaterBottle", context.BottleGrab);

            SetObjectField(bridge, "clothSocket", context.ClothSocket);
            SetObjectField(bridge, "sandSocket", context.SandSocket);
            SetObjectField(bridge, "gravelSocket", context.GravelSocket);

            if (context.FilterItems != null && context.FilterItems.Length > 0)
            {
                var items = new UnityEngine.Object[context.FilterItems.Length];
                for (int i = 0; i < context.FilterItems.Length; i++) items[i] = context.FilterItems[i];
                SetObjectArrayField(bridge, "filterLayerItems", items);
            }

            // ---- ガイドの司令塔 ----
            var guide = guideChild.AddComponent<GuideManager>();
            context.Guide = guide;

            SetObjectField(guide, "introSequence", context.GuideIntroSequence);
            SetObjectField(guide, "waterSequence", context.GuideWaterSequence);
            SetObjectField(guide, "bridge", bridge);
            SetObjectField(guide, "missionManager", context.MissionManager);
            SetObjectField(guide, "subtitlePresenter", presenter);
            SetObjectField(guide, "guideTargetConsole", context.Console);

            // ---- Phase 2（視覚誘導）: マーカー類の配線とアンカー配置 ----
            GuidanceSceneBuilder.BuildMarkers(guideChild.transform, guide);

            // ---- ガイド音声（Phase 3）: Services/Guide に GuideAudioPlayer を追加し guideAudioPlayerHost へ配線 ----
            GuidanceSceneBuilder.BuildAudioPlayer(guideChild.transform, guide);
            BuildGuidanceAnchors(context);

            Debug.Log("[SceneBuilder] ガイド基盤を配線しました: Services/Guide（GuideManager / MissionEventBridge / " +
                      "SubtitlePresenter / DesktopSubtitleView） / シーケンス 2 件 / ソケット 3 本 / " +
                      "FiltrationUnit・DistillationUnit・FilterLayerItem・泥水ボトル / " +
                      "視覚誘導（WaypointMarkerController / HighlightController / OffscreenIndicator） / " +
                      "ガイド音声（GuideAudioPlayer）");
        }

        /// <summary>
        /// Phase 2：GuideTargetAnchor を BuildContext の既存参照へ配置する。
        /// 既存オブジェクトの position / rotation は変更せず、markerPoint が必要な場合は子 GameObject を追加する。
        /// 参照が無いものはアンカーを作らず警告ログを出す（データは無理に書き換えない）。
        /// </summary>
        static void BuildGuidanceAnchors(BuildContext context)
        {
            int placed = 0;

            // ---- Console（LargeStation）: コンソール中央上部。ハイライトは ConsoleCanvas 配下の画面 ----
            if (context.Console != null)
            {
                Transform markerPoint = CreateAnchorMarkerPoint(context.Console, "MarkerPoint_Console",
                    new Vector3(0f, 1.2f, 0f));
                Renderer[] screenRenderers = CollectRenderers(context.ConsoleCanvas, "ConsoleScreen");
                placed += AttachAnchor(context.Console.gameObject, GuidanceSceneBuilder.TargetConsole,
                    TargetCategory.LargeStation, markerPoint, screenRenderers, "[Console]");
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] context.Console が未設定のため targetId 'Console' のアンカーを作れません。");
            }

            // ---- MaterialArea（Area）: 資材エリア（SupplyAreaPosition）の中心 ----
            if (context.SupplyArea != null)
            {
                placed += AttachAnchor(context.SupplyArea.gameObject, GuidanceSceneBuilder.TargetMaterialArea,
                    TargetCategory.Area, null, new Renderer[0], "[MaterialArea]");
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] context.SupplyArea が未設定のため 'MaterialArea' のアンカーを作れません。");
            }

            // ---- FilterTube（LargeStation）: ろ過筒の上部 ----
            if (context.FilterTube != null)
            {
                Transform markerPoint = CreateAnchorMarkerPoint(context.FilterTube, "MarkerPoint_FilterTube",
                    new Vector3(0f, 0.3f, 0f));
                placed += AttachAnchor(context.FilterTube.gameObject, GuidanceSceneBuilder.TargetFilterTube,
                    TargetCategory.LargeStation, markerPoint, new Renderer[0], "[FilterTube]");
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] context.FilterTube が未設定のため 'FilterTube' のアンカーを作れません。");
            }

            // ---- FilterTubeOpening（LargeStation）: 投入口（WaterReceiver_Top） ----
            Transform opening = context.FilterTopReceiver != null
                ? context.FilterTopReceiver.transform
                : null;
            if (opening == null && context.FilterTube != null)
            {
                // 投入口 Transform が無い場合はろ過筒の子として markerPoint 用の空オブジェクトを作る
                opening = CreateAnchorMarkerPoint(context.FilterTube, "MarkerPoint_FilterTubeOpening",
                    new Vector3(0f, 0.4f, 0f));
            }

            if (opening != null)
            {
                placed += AttachAnchor(opening.gameObject, GuidanceSceneBuilder.TargetFilterTubeOpening,
                    TargetCategory.LargeStation, null, new Renderer[0], "[FilterTubeOpening]");
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] ろ過筒の投入口が未設定のため 'FilterTubeOpening' のアンカーを作れません。");
            }

            // ---- 小物 3 種（SmallItem）: context.FilterItems[0..2] = cloth / sand / gravel ----
            placed += AttachFilterItemAnchor(context, 0, GuidanceSceneBuilder.TargetItemCloth, "[Item_Cloth]");
            placed += AttachFilterItemAnchor(context, 1, GuidanceSceneBuilder.TargetItemSand, "[Item_Sand]");
            placed += AttachFilterItemAnchor(context, 2, GuidanceSceneBuilder.TargetItemPebble, "[Item_Pebble]");

            // ---- Item_MuddyBottle（SmallItem）: 泥水ボトル ----
            if (context.BottleGrab != null)
            {
                Renderer[] renderers = context.BottleGrab.GetComponentsInChildren<Renderer>(true);
                placed += AttachAnchor(context.BottleGrab.gameObject, GuidanceSceneBuilder.TargetItemMuddyBottle,
                    TargetCategory.SmallItem, null, renderers, "[Item_MuddyBottle]");
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] context.BottleGrab が未設定のため 'Item_MuddyBottle' のアンカーを作れません。");
            }

            // ---- DistillationUnit（LargeStation）: 装置上部 ----
            if (context.DistillationTransform != null)
            {
                Transform markerPoint = CreateAnchorMarkerPoint(context.DistillationTransform,
                    "MarkerPoint_DistillationUnit", new Vector3(0f, 0.5f, 0f));
                placed += AttachAnchor(context.DistillationTransform.gameObject,
                    GuidanceSceneBuilder.TargetDistillationUnit, TargetCategory.LargeStation, markerPoint,
                    new Renderer[0], "[DistillationUnit]");
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] context.DistillationTransform が未設定のため " +
                                 "'DistillationUnit' のアンカーを作れません。");
            }

            // ---- HeaterPlate（LargeStation）: 加熱プレート ----
            Transform heater = context.Heater != null ? context.Heater.transform : null;
            if (heater == null && context.DistillationTransform != null)
            {
                heater = FindDescendant(context.DistillationTransform, "HeaterPlate");
            }

            if (heater != null)
            {
                Renderer[] renderers = heater.GetComponentsInChildren<Renderer>(true);
                placed += AttachAnchor(heater.gameObject, GuidanceSceneBuilder.TargetHeaterPlate,
                    TargetCategory.LargeStation, null, renderers, "[HeaterPlate]");
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] 加熱プレートが見つからないため 'HeaterPlate' のアンカーを作れません。");
            }

            // ---- PowerButton（LargeStation）: 蒸留装置の電源スイッチ ----
            Transform powerButton = FindPowerButton(context);
            if (powerButton != null)
            {
                Renderer[] renderers = powerButton.GetComponentsInChildren<Renderer>(true);
                placed += AttachAnchor(powerButton.gameObject, GuidanceSceneBuilder.TargetPowerButton,
                    TargetCategory.LargeStation, null, renderers, "[PowerButton]");
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] 蒸留装置の操作スイッチが見つからないため " +
                                 "'PowerButton' のアンカーを作れません（無理に生成しない）。");
            }

            // ---- Workbench（LargeStation）: M2/M3 横展開の下地 ----
            if (context.Workbench != null)
            {
                Transform markerPoint = CreateAnchorMarkerPoint(context.Workbench, "MarkerPoint_Workbench",
                    new Vector3(0f, 1.0f, 0f));
                placed += AttachAnchor(context.Workbench.gameObject, GuidanceSceneBuilder.TargetWorkbench,
                    TargetCategory.LargeStation, markerPoint, new Renderer[0], "[Workbench]");
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] context.Workbench が未設定のため 'Workbench' のアンカーを作れません。");
            }

            Debug.Log("[SceneBuilder] 視覚誘導アンカーを " + placed + " 件配置しました " +
                      "（対象: Console / MaterialArea / FilterTube / FilterTubeOpening / Item_Cloth / Item_Sand / " +
                      "Item_Pebble / Item_MuddyBottle / DistillationUnit / HeaterPlate / PowerButton / Workbench）");
        }

        /// <summary>ろ過資材（FilterLayerItem）に SmallItem アンカーを付ける。配置できたら 1。</summary>
        static int AttachFilterItemAnchor(BuildContext context, int index, string targetId, string label)
        {
            if (context.FilterItems == null || index >= context.FilterItems.Length ||
                context.FilterItems[index] == null)
            {
                Debug.LogWarning("[SceneBuilder] context.FilterItems[" + index + "] が未設定のため targetId '" +
                                 targetId + "' のアンカーを作れません。");
                return 0;
            }

            FilterLayerItem item = context.FilterItems[index];
            Renderer[] renderers = item.GetComponentsInChildren<Renderer>(true);
            return AttachAnchor(item.gameObject, targetId, TargetCategory.SmallItem, null, renderers, label);
        }

        /// <summary>
        /// 既存 GameObject へ GuideTargetAnchor を追加し、ID・種別・markerPoint・ハイライト対象を設定する。
        /// </summary>
        /// <returns>配置できたら 1、既に同名アンカーがある等で配置しなかったら 0。</returns>
        static int AttachAnchor(GameObject host, string targetId, TargetCategory category,
            Transform markerPoint, Renderer[] renderers, string label)
        {
            if (host == null) return 0;

            var anchor = host.GetComponent<GuideTargetAnchor>();
            if (anchor != null && !string.Equals(anchor.TargetId, targetId, StringComparison.Ordinal))
            {
                Debug.LogWarning("[SceneBuilder] " + label + " に別 ID の GuideTargetAnchor が既にあるため、" +
                                 "targetId '" + targetId + "' を設定できません（既存=" + anchor.TargetId + "）。");
                return 0;
            }

            if (anchor == null) anchor = host.AddComponent<GuideTargetAnchor>();

            SetTextField(anchor, "targetId", targetId);
            anchor.SetCategory(category);
            SetObjectField(anchor, "markerPoint", markerPoint);
            anchor.SetHighlightRenderers(renderers ?? new Renderer[0]);

            if (renderers == null || renderers.Length == 0)
            {
                Debug.LogWarning("[SceneBuilder] " + label + " の highlightRenderers が空です（マーカーのみ表示）。");
            }

            return 1;
        }

        /// <summary>
        /// 親の位置・回転を変えずに markerPoint 用の空 GameObject を子として追加する。
        /// 同名の子があれば再利用する。
        /// </summary>
        static Transform CreateAnchorMarkerPoint(Transform parent, string name, Vector3 localOffset)
        {
            if (parent == null) return null;

            Transform existing = parent.Find(name);
            if (existing != null) return existing;

            var markerPoint = new GameObject(name);
            markerPoint.transform.SetParent(parent, false);
            markerPoint.transform.localPosition = localOffset;
            markerPoint.transform.localRotation = Quaternion.identity;
            return markerPoint.transform;
        }

        /// <summary>
        /// 指定ルート配下の Renderer を集める。preferredName に一致する子があればそれだけを使い、
        /// 無ければ全 Renderer を返す。
        /// </summary>
        static Renderer[] CollectRenderers(Transform root, string preferredName)
        {
            if (root == null) return new Renderer[0];

            if (!string.IsNullOrEmpty(preferredName))
            {
                var named = new List<Renderer>();
                Renderer[] all = root.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] == null) continue;
                    if (all[i].gameObject.name.IndexOf(preferredName, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        named.Add(all[i]);
                    }
                }

                if (named.Count > 0) return named.ToArray();
            }

            return root.GetComponentsInChildren<Renderer>(true);
        }

        /// <summary>
        /// 蒸留装置の電源スイッチを解決する。BuildDistillationUnit が
        /// HeaterPlate 配下に "PowerButtonMesh" を生成しているので、それを優先する
        /// （"Button" / "Switch" を含む名前でも探す）。
        /// </summary>
        static Transform FindPowerButton(BuildContext context)
        {
            if (context.DistillationTransform == null) return null;

            if (context.HeaterModel != null)
            {
                Transform named = FindDescendant(context.HeaterModel, PowerButtonMeshName);
                if (named != null) return named;

                var pressable = context.HeaterModel.GetComponentInChildren<PressableVRButton>(true);
                if (pressable != null) return pressable.transform;
            }

            Transform heaterRoot = context.Heater != null ? context.Heater.transform : context.DistillationTransform;
            return FindDescendantByNameContains(heaterRoot, "Button", "Switch");
        }

        /// <summary>名前またはその親の名前に指定語を含む Transform を探す。</summary>
        static Transform FindDescendantByNameContains(Transform root, params string[] keywords)
        {
            if (root == null) return null;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child == null) continue;

                for (int k = 0; k < keywords.Length; k++)
                {
                    if (child.name.IndexOf(keywords[k], StringComparison.OrdinalIgnoreCase) >= 0) return child;
                    if (root.name.IndexOf(keywords[k], StringComparison.OrdinalIgnoreCase) >= 0) return child;
                }

                Transform found = FindDescendantByNameContains(child, keywords);
                if (found != null) return found;
            }

            return null;
        }

        /// <summary>シリアライズ文字列フィールドを設定する（既存の SetObjectField の文字列版）。</summary>
        static void SetTextField(UnityEngine.Object target, string fieldName, string value)
        {
            if (target == null) return;

            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[SceneBuilder] 文字列フィールド '" + fieldName + "' が " +
                                 target.GetType().Name + " に見つかりません。");
                return;
            }

            property.stringValue = value ?? string.Empty;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // =====================================================================
        // 短文ガイド UI（ProximityPromptUI 用の World Space Canvas）
        // =====================================================================

        static ProximityPromptUI CreatePromptUI(Transform parent, string objectName, string targetObjectId,
            Vector3 localPosition, Camera targetCamera)
        {
            var canvasObject = new GameObject(objectName, typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            canvasObject.transform.SetParent(parent, false);
            canvasObject.transform.localPosition = localPosition;
            canvasObject.transform.localRotation = Quaternion.identity;
            canvasObject.transform.localScale = new Vector3(k_UiCanvasScale, k_UiCanvasScale, k_UiCanvasScale);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            var canvasRect = canvasObject.GetComponent<RectTransform>();
            canvasRect.sizeDelta = PromptCanvasSize;

            // 背景（ダーク半透明）: rgba(10,18,30,0.82)
            Image background = CreateImage(canvasRect, "Background",
                new Color(10f / 255f, 18f / 255f, 30f / 255f, 0.82f));
            background.rectTransform.anchorMin = Vector2.zero;
            background.rectTransform.anchorMax = Vector2.one;
            background.rectTransform.offsetMin = Vector2.zero;
            background.rectTransform.offsetMax = Vector2.zero;

            // 強調枠（SetHighlight で enabled が切り替わる）
            Image highlight = CreateImage(canvasRect, "HighlightFrame", new Color(0.15f, 0.72f, 0.95f, 0.55f));
            highlight.rectTransform.anchorMin = Vector2.zero;
            highlight.rectTransform.anchorMax = Vector2.one;
            highlight.rectTransform.offsetMin = new Vector2(4f, 4f);
            highlight.rectTransform.offsetMax = new Vector2(-4f, -4f);
            highlight.enabled = false;

            // 見出し →本文 の順で生成する（ProximityPromptUI は子の TMP_Text を順に解決する）
            TMP_Text titleText = CreateText(canvasRect, "Title", 40f, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 0.50f), new Vector2(1f, 1f), true);
            TMP_Text bodyText = CreateText(canvasRect, "Body", 26f, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 0f), new Vector2(1f, 0.52f));

            var prompt = canvasObject.AddComponent<ProximityPromptUI>();
            prompt.targetObjectId = targetObjectId;

            SetObjectField(prompt, "canvasGroup", canvasObject.GetComponent<CanvasGroup>());
            SetObjectField(prompt, "canvas", canvas);
            SetObjectField(prompt, "titleText", titleText);
            SetObjectField(prompt, "bodyText", bodyText);
            SetObjectField(prompt, "highlightFrame", highlight);
            if (targetCamera != null) SetObjectField(prompt, "targetCamera", targetCamera);

            return prompt;
        }

        static Image CreateImage(RectTransform parent, string name, Color color)
        {
            var imageObject = new GameObject(name, typeof(RectTransform));
            imageObject.transform.SetParent(parent, false);

            var rect = (RectTransform)imageObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var image = imageObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static TMP_Text CreateText(RectTransform parent, string name, float fontSize,
            TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax, bool useBoldFont = false)
        {
            var textObject = new GameObject(name, typeof(RectTransform));
            textObject.transform.SetParent(parent, false);

            var rect = (RectTransform)textObject.transform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = new Vector2(12f, 6f);
            rect.offsetMax = new Vector2(-12f, -6f);

            var text = textObject.AddComponent<TextMeshProUGUI>();
            // フォントは他のプロパティより先に割り当てる（TMP_Settings.defaultFontAsset が
            // null の状態で fontSize 等へ触れると TMP 内部で NullReferenceException になる）
            TMP_FontAsset font = ResolveUiFontAsset(useBoldFont);
            if (font != null)
            {
                text.font = font;
                // 太字用アセットを用意できなかった場合だけ、通常ウェイト＋太字スタイルで代用する
                if (useBoldFont && s_UiFontAssetBold == null) text.fontStyle = FontStyles.Bold;
            }
            else
            {
                Debug.LogWarning("[SceneBuilder] テキスト '" + name + "' に割り当てるフォントがありません。");
            }
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = new Color(0.82f, 0.88f, 0.94f, 1f);
            text.text = string.Empty;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>
        /// テキストへ割り当てるフォントアセットを返す。
        /// 太字指定かつ Bold アセットがある場合はそれを使い、無ければ通常ウェイト。
        /// どちらも無い場合は TMP デフォルト（最後の保険）を返す。
        /// </summary>
        static TMP_FontAsset ResolveUiFontAsset(bool useBoldFont)
        {
            if (useBoldFont && s_UiFontAssetBold != null) return s_UiFontAssetBold;
            if (s_UiFontAsset != null) return s_UiFontAsset;
            return GetTmpDefaultFontAsset();
        }

        // =====================================================================
        // パーティクル
        // =====================================================================

        static ParticleSystem CreateParticles(Transform parent, string name, Vector3 localPosition,
            Material material, float startSize, float startSpeed, float lifetime, float rate, Color color)
        {
            var particlesObject = new GameObject(name);
            particlesObject.transform.SetParent(parent, false);
            particlesObject.transform.localPosition = localPosition;
            particlesObject.transform.localRotation = Quaternion.identity;

            var particles = particlesObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.playOnAwake = false;
            main.startLifetime = lifetime;
            main.startSpeed = startSpeed;
            main.startSize = startSize;
            main.startColor = new ParticleSystem.MinMaxGradient(color);
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = rate;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 6f;
            shape.radius = 0.01f;

            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var renderer = particlesObject.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;

            return particles;
        }

        // =====================================================================
        // FBX 自動ロード & プリミティブフォールバック
        // =====================================================================

        /// <summary>
        /// Assets/Art/Models/&lt;assetName&gt;.fbx があればそれをインスタンス化し、
        /// 無ければ ASSET_SPEC.md の寸法どおりのプリミティブでフォールバックを生成する。
        /// ピボットは底面中央 (0, 0, 0) に統一する。
        /// </summary>
        /// <param name="assetName">アセット名（拡張子なし）。</param>
        /// <param name="fallbackSize">フォールバック時の実寸 W×H×D [m]。</param>
        /// <param name="parent">親 Transform。</param>
        /// <returns>生成したモデルのルート GameObject。</returns>
        public static GameObject LoadModelOrFallback(string assetName, Vector3 fallbackSize, Transform parent)
        {
            if (s_Materials == null) s_Materials = CreateMaterials();

            string fbxPath = k_ModelFolder + "/" + assetName + ".fbx";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);

            GameObject instance;
            if (prefab != null)
            {
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                instance.name = assetName;
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;
                ValidateModelMaterials(instance);
                Debug.Log("[SceneBuilder] FBX を使用: " + fbxPath);
            }
            else
            {
                instance = BuildFallbackModel(assetName, fallbackSize, parent);
            }

            return instance;
        }

        static GameObject BuildFallbackModel(string assetName, Vector3 size, Transform parent)
        {
            var root = new GameObject(assetName);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            switch (assetName)
            {
                case "filter_tube":
                    BuildFilterTubeFallback(root.transform, size);
                    break;
                case "receiving_beaker":
                    BuildReceivingBeakerFallback(root.transform, size);
                    break;
                case "muddy_water_bottle":
                    BuildMuddyWaterBottleFallback(root.transform, size);
                    break;
                case "filter_cloth":
                    AddPart(root.transform, "Body", PrimitiveType.Cylinder,
                        new Vector3(0f, size.y * 0.5f, 0f), size, s_Materials.FilterCloth, true, null);
                    break;
                case "filter_sand":
                    AddPart(root.transform, "Body", PrimitiveType.Cylinder,
                        new Vector3(0f, size.y * 0.5f, 0f), size, s_Materials.FilterSand, true, null);
                    break;
                case "filter_gravel":
                    BuildFilterGravelFallback(root.transform, size);
                    break;
                case "distillation_flask":
                    BuildDistillationFlaskFallback(root.transform, size);
                    break;
                case "condenser_tube":
                    BuildCondenserTubeFallback(root.transform, size);
                    break;
                case "heater_plate":
                    BuildHeaterPlateFallback(root.transform, size);
                    break;
                case "mission_console":
                    BuildMissionConsoleFallback(root.transform, size);
                    break;
                case "lab_workbench":
                    BuildLabWorkbenchFallback(root.transform, size);
                    break;
                case "planet_rock":
                    BuildPlanetRockFallback(root.transform, size);
                    break;
                case "water_source_tank":
                    BuildWaterSourceTankFallback(root.transform, size);
                    break;
                case "gravity_frame":
                    BuildGravityFrameFallback(root.transform, size);
                    break;
                case "target_ring":
                    BuildTargetRingFallback(root.transform, size);
                    break;
                case "draft_chamber":
                    BuildDraftChamberFallback(root.transform, size);
                    break;
                case "spring_doll":
                    BuildSpringDollFallback(root.transform, size);
                    break;
                default:
                    Debug.LogWarning("[SceneBuilder] フォールバック形状が未定義のアセットです: " + assetName);
                    AddPart(root.transform, "Body", PrimitiveType.Cube,
                        new Vector3(0f, size.y * 0.5f, 0f), size, s_Materials.BaseBody, true, null);
                    break;
            }

            return root;
        }

        // ---- 個別フォールバック（ASSET_SPEC.md 第 4 節の形状・寸法） ----

        static void BuildFilterTubeFallback(Transform root, Vector3 size)
        {
            // 台座 0.18 × 0.015 × 0.18
            AddPart(root, "StandBase", PrimitiveType.Cube, new Vector3(0f, 0.0075f, 0f),
                new Vector3(size.x, 0.015f, size.z), s_Materials.MetalStand, true, null);

            // 支柱 2 本（Y 0.015〜0.190）。正面 +Z は受けビーカーの出し入れのため開ける
            const float pillarHeight = 0.175f;
            AddPart(root, "Pillar_L", PrimitiveType.Cube,
                new Vector3(-0.055f, 0.015f + pillarHeight * 0.5f, 0.03f),
                new Vector3(0.02f, pillarHeight, 0.02f), s_Materials.MetalStand, false, null);
            AddPart(root, "Pillar_R", PrimitiveType.Cube,
                new Vector3(0.055f, 0.015f + pillarHeight * 0.5f, 0.03f),
                new Vector3(0.02f, pillarHeight, 0.02f), s_Materials.MetalStand, false, null);

            // 透明筒 Ø0.10 × 0.23（Y 0.190〜0.420）
            AddPart(root, "GlassTube", PrimitiveType.Cylinder,
                new Vector3(0f, 0.190f + 0.115f, 0f),
                new Vector3(0.10f, 0.230f, 0.10f), s_Materials.GlassClear, false, null);

            // 漏斗 / 滴下ノズル（Y 0.160〜0.190）
            AddPart(root, "Nozzle", PrimitiveType.Cylinder,
                new Vector3(0f, 0.175f, 0f),
                new Vector3(0.045f, 0.030f, 0.045f), s_Materials.GlassClear, false, null);
        }

        static void BuildReceivingBeakerFallback(Transform root, Vector3 size)
        {
            // 本体 Ø0.10 × 0.12
            AddPart(root, "Glass", PrimitiveType.Cylinder,
                new Vector3(0f, size.y * 0.5f, 0f), size, s_Materials.GlassClear, true, null);

            // 子 LiquidMesh（底面ピボット (0, 0.008, 0) / 満水高 0.095）
            AddLiquidMesh(root, new Vector3(0f, 0.008f + 0.0475f, 0f), new Vector3(0.088f, 0.095f, 0.088f));
        }

        static void BuildMuddyWaterBottleFallback(Transform root, Vector3 size)
        {
            // 胴体 Ø0.09 × 0.155
            AddPart(root, "Body", PrimitiveType.Cylinder,
                new Vector3(0f, 0.0775f, 0f), new Vector3(0.09f, 0.155f, 0.09f), s_Materials.GlassClear, true, null);

            // 首 Ø0.04 × 0.06（Y 0.160〜0.220）
            AddPart(root, "Neck", PrimitiveType.Cylinder,
                new Vector3(0f, 0.190f, 0f), new Vector3(0.04f, 0.060f, 0.04f), s_Materials.GlassClear, false, null);

            AddPart(root, "Cap", PrimitiveType.Cylinder,
                new Vector3(0f, 0.212f, 0f), new Vector3(0.042f, 0.016f, 0.042f), s_Materials.MetalCap, false, null);

            // 子 LiquidMesh（底面ピボット (0, 0.010, 0) / 満水高 0.140）
            AddLiquidMesh(root, new Vector3(0f, 0.010f + 0.070f, 0f), new Vector3(0.080f, 0.140f, 0.080f));
        }

        static void BuildFilterGravelFallback(Transform root, Vector3 size)
        {
            AddPart(root, "Body", PrimitiveType.Cylinder,
                new Vector3(0f, size.y * 0.5f, 0f), size, s_Materials.FilterGravel, true, null);

            // 小石を表面に散らす（砂層とシルエットで区別できるようにする）
            const int pebbleCount = 10;
            const float pebbleRadius = 0.030f;
            for (int i = 0; i < pebbleCount; i++)
            {
                float rad = (360f / pebbleCount) * i * Mathf.Deg2Rad;
                AddPart(root, "Pebble_" + i, PrimitiveType.Sphere,
                    new Vector3(Mathf.Sin(rad) * pebbleRadius, size.y * 0.92f, Mathf.Cos(rad) * pebbleRadius),
                    new Vector3(0.020f, 0.020f, 0.020f), s_Materials.FilterGravel, false, null);
            }
        }

        static void BuildDistillationFlaskFallback(Transform root, Vector3 size)
        {
            // 胴体（Ø0.14 / Y 0.000〜0.130）
            AddPart(root, "Body", PrimitiveType.Sphere,
                new Vector3(0f, 0.065f, 0f), new Vector3(0.14f, 0.14f, 0.14f), s_Materials.GlassClear, true, null);

            // 首（Y 0.130〜0.220）
            AddPart(root, "Neck", PrimitiveType.Cylinder,
                new Vector3(0f, 0.175f, 0f), new Vector3(0.042f, 0.090f, 0.042f), s_Materials.GlassClear, false, null);

            // ゴム栓（Y 0.210〜0.240）
            AddPart(root, "Stopper", PrimitiveType.Cylinder,
                new Vector3(0f, 0.225f, 0f), new Vector3(0.050f, 0.030f, 0.050f), s_Materials.RubberStopper, false, null);

            // 側管ノズル（+X 方向 / Y 0.180 / 先端 X = +0.070）
            AddPart(root, "SideTube", PrimitiveType.Cylinder,
                new Vector3(0.035f, 0.180f, 0f), new Vector3(0.018f, 0.070f, 0.018f), s_Materials.GlassClear, false,
                Quaternion.Euler(0f, 0f, 90f));

            // 子 LiquidMesh（底面ピボット (0, 0.008, 0) / 満水高 0.090）
            AddLiquidMesh(root, new Vector3(0f, 0.008f + 0.045f, 0f), new Vector3(0.110f, 0.090f, 0.110f));
        }

        static void BuildCondenserTubeFallback(Transform root, Vector3 size)
        {
            // スタンド（右側出口の下 X = +0.140〜+0.240 はビーカー用に空ける）
            AddPart(root, "StandBase", PrimitiveType.Cube,
                new Vector3(-0.150f, 0.0075f, 0f), new Vector3(0.10f, 0.015f, 0.10f), s_Materials.MetalStand, false, null);
            AddPart(root, "StandPost", PrimitiveType.Cube,
                new Vector3(-0.150f, 0.150f, 0.045f), new Vector3(0.02f, 0.300f, 0.02f), s_Materials.MetalStand, false, null);

            // 冷却管: (-0.190, 0.240, 0) → (+0.190, 0.150, 0)
            Vector3 inlet = new Vector3(-0.190f, 0.240f, 0f);
            Vector3 outlet = new Vector3(0.190f, 0.150f, 0f);
            Vector3 axis = outlet - inlet;
            float length = axis.magnitude;
            Vector3 center = (inlet + outlet) * 0.5f;
            Quaternion rotation = Quaternion.FromToRotation(Vector3.up, axis.normalized);

            AddPart(root, "CoolingTube", PrimitiveType.Cylinder, center,
                new Vector3(0.035f, length, 0.035f), s_Materials.GlassClear, false, rotation);

            // 冷却フィン（アクセント色）
            for (int i = 0; i < 3; i++)
            {
                Vector3 finPosition = Vector3.Lerp(inlet, outlet, 0.2f + i * 0.3f);
                AddPart(root, "CoolingFin_" + i, PrimitiveType.Cube, finPosition,
                    new Vector3(0.060f, 0.012f, 0.050f), s_Materials.AccentCyan, false, rotation);
            }

            // 吸気口 / 滴下口の目印
            AddPart(root, "Inlet", PrimitiveType.Cylinder, inlet,
                new Vector3(0.030f, 0.020f, 0.030f), s_Materials.AccentCyan, false, Quaternion.Euler(90f, 0f, 0f));
            AddPart(root, "Outlet", PrimitiveType.Cylinder, outlet,
                new Vector3(0.030f, 0.020f, 0.030f), s_Materials.AccentCyan, false, null);
        }

        static void BuildHeaterPlateFallback(Transform root, Vector3 size)
        {
            // 本体（0.24 × 0.055 × 0.24）
            AddPart(root, "Body", PrimitiveType.Cube,
                new Vector3(0f, 0.0275f, 0f), new Vector3(size.x, 0.055f, size.z), s_Materials.BaseBody, true, null);

            // 発熱面円盤（Ø0.16 × 0.005 / 上面 Y = 0.060）
            AddPart(root, "HeaterDisc", PrimitiveType.Cylinder,
                new Vector3(0f, 0.0575f, 0f), new Vector3(0.160f, 0.005f, 0.160f), s_Materials.HeaterGlow, false, null);

            // 電源ボタン（ローカル (0, 0.030, 0.110) / ASSET_SPEC.md 4.3）
            AddPart(root, PowerButtonMeshName, PrimitiveType.Cube,
                new Vector3(0f, 0.030f, 0.110f), new Vector3(0.050f, 0.020f, 0.030f), s_Materials.ButtonPower, true, null);
        }

        static void BuildMissionConsoleFallback(Transform root, Vector3 size)
        {
            // ベース（1.40 × 0.10 × 0.65）
            AddPart(root, "Base", PrimitiveType.Cube,
                new Vector3(0f, 0.05f, 0f), new Vector3(size.x, 0.10f, size.z), s_Materials.MetalDark, true, null);

            // 筐体（1.30 × 0.75 × 0.55）
            AddPart(root, "Body", PrimitiveType.Cube,
                new Vector3(0f, 0.475f, 0f), new Vector3(1.30f, 0.75f, 0.55f), s_Materials.BaseBody, true, null);

            // 腰部レッジ（Y 0.85〜0.91）
            AddPart(root, "Ledge", PrimitiveType.Cube,
                new Vector3(0f, 0.88f, 0f), new Vector3(1.30f, 0.06f, 0.62f), s_Materials.BaseBody, false, null);

            // 画面ベゼル（背面 Z = +0.215 / Y 0.91〜1.59）
            AddPart(root, "Bezel", PrimitiveType.Cube,
                new Vector3(0f, 1.25f, 0.215f), new Vector3(1.10f, 0.68f, 0.05f), s_Materials.MetalDark, false, null);

            // アクセントライン
            AddPart(root, "Accent_L", PrimitiveType.Cube,
                new Vector3(-0.60f, 1.25f, 0.240f), new Vector3(0.03f, 0.70f, 0.02f), s_Materials.AccentCyan, false, null);
            AddPart(root, "Accent_R", PrimitiveType.Cube,
                new Vector3(0.60f, 1.25f, 0.240f), new Vector3(0.03f, 0.70f, 0.02f), s_Materials.AccentCyan, false, null);
        }

        static void BuildLabWorkbenchFallback(Transform root, Vector3 size)
        {
            // 天板（1.80 × 0.05 × 0.80 / 上面 Y = 0.850）
            AddPart(root, "TableTop", PrimitiveType.Cube,
                new Vector3(0f, 0.825f, 0f), new Vector3(size.x, 0.05f, size.z), s_Materials.BaseBody, true, null);

            // 4 脚（高さ 0.80）
            const float legX = 0.85f;
            const float legZ = 0.35f;
            const float legHeight = 0.80f;
            AddPart(root, "Leg_00", PrimitiveType.Cube, new Vector3(-legX, legHeight * 0.5f, -legZ),
                new Vector3(0.06f, legHeight, 0.06f), s_Materials.MetalDark, false, null);
            AddPart(root, "Leg_01", PrimitiveType.Cube, new Vector3(legX, legHeight * 0.5f, -legZ),
                new Vector3(0.06f, legHeight, 0.06f), s_Materials.MetalDark, false, null);
            AddPart(root, "Leg_10", PrimitiveType.Cube, new Vector3(-legX, legHeight * 0.5f, legZ),
                new Vector3(0.06f, legHeight, 0.06f), s_Materials.MetalDark, false, null);
            AddPart(root, "Leg_11", PrimitiveType.Cube, new Vector3(legX, legHeight * 0.5f, legZ),
                new Vector3(0.06f, legHeight, 0.06f), s_Materials.MetalDark, false, null);

            // アクセント帯
            AddPart(root, "Accent", PrimitiveType.Cube,
                new Vector3(0f, 0.790f, size.z * 0.5f), new Vector3(size.x, 0.02f, 0.01f),
                s_Materials.AccentCyan, false, null);
        }

        static void BuildPlanetRockFallback(Transform root, Vector3 size)
        {
            AddPart(root, "Rock_Main", PrimitiveType.Sphere,
                new Vector3(0f, size.y * 0.5f, 0f), size, s_Materials.PlanetRock, true, null);
            AddPart(root, "Rock_Side", PrimitiveType.Sphere,
                new Vector3(size.x * 0.28f, size.y * 0.30f, size.z * 0.18f),
                new Vector3(size.x * 0.55f, size.y * 0.55f, size.z * 0.55f), s_Materials.PlanetRock, false,
                Quaternion.Euler(20f, 35f, 10f));
            AddPart(root, "Rock_Top", PrimitiveType.Sphere,
                new Vector3(-size.x * 0.18f, size.y * 0.72f, -size.z * 0.12f),
                new Vector3(size.x * 0.42f, size.y * 0.48f, size.z * 0.42f), s_Materials.PlanetRock, false,
                Quaternion.Euler(-15f, 60f, 25f));
        }

        static void BuildWaterSourceTankFallback(Transform root, Vector3 size)
        {
            // クレードル
            AddPart(root, "Cradle", PrimitiveType.Cube,
                new Vector3(0f, 0.05f, 0f), new Vector3(size.x, 0.10f, size.z), s_Materials.MetalDark, true, null);

            // タンク（Ø1.00 × 1.20 / Y 0.10〜1.30）
            AddPart(root, "Tank", PrimitiveType.Cylinder,
                new Vector3(0f, 0.70f, 0f), new Vector3(1.00f, 1.20f, 1.00f), s_Materials.BaseBody, true, null);

            // 残量確認窓（正面 +Z）: 外側ガラス + 内側液体
            AddPart(root, "WindowGlass", PrimitiveType.Cube,
                new Vector3(0f, 0.780f, 0.480f), new Vector3(0.30f, 0.60f, 0.05f), s_Materials.GlassClear, false, null);
            AddPart(root, "WindowLiquid", PrimitiveType.Cube,
                new Vector3(0f, 0.780f, 0.475f), new Vector3(0.26f, 0.55f, 0.04f), s_Materials.LiquidWater, false, null);

            // 採水トレイ + 蛇口（Y = 0.750 / 奥行き 0.20）
            AddPart(root, "Tray", PrimitiveType.Cube,
                new Vector3(0f, 0.750f, 0.550f), new Vector3(0.40f, 0.03f, 0.20f), s_Materials.MetalStand, false, null);
            AddPart(root, "Faucet", PrimitiveType.Cylinder,
                new Vector3(0f, 0.830f, 0.520f), new Vector3(0.04f, 0.10f, 0.04f), s_Materials.MetalDark, false, null);
        }

        /// <summary>
        /// 落下フレームのフォールバック（計画 §3.2）。高さ <c>size.y</c>（2.2m）の門型パイプ。
        /// 落下ソケット（上部横梁中央）と振り子支点を兼ねる。必須子（DropSocketPoint /
        /// PendulumAnchorPoint / PendulumArm）は呼び出し側が EnsureNamedChild で補う。
        /// </summary>
        static void BuildGravityFrameFallback(Transform root, Vector3 size)
        {
            const float postSize = 0.05f;

            // 左右の支柱（床から横梁まで）
            AddPart(root, "Post_Left", PrimitiveType.Cylinder,
                new Vector3(-size.x * 0.5f, size.y * 0.5f, 0f),
                new Vector3(postSize, size.y, postSize), s_Materials.MetalStand, false, null);
            AddPart(root, "Post_Right", PrimitiveType.Cylinder,
                new Vector3(size.x * 0.5f, size.y * 0.5f, 0f),
                new Vector3(postSize, size.y, postSize), s_Materials.MetalStand, false, null);

            // 上部横梁（落下ソケットと振り子支点の支持）
            AddPart(root, "TopBeam", PrimitiveType.Cube,
                new Vector3(0f, size.y - 0.05f, 0f),
                new Vector3(size.x, 0.05f, size.z * 0.5f), s_Materials.MetalStand, false, null);

            // 振り子支点用の張り出し梁（-Z 側 0.25m）
            AddPart(root, "PendulumBeam", PrimitiveType.Cube,
                new Vector3(0f, size.y - 0.10f, -0.25f),
                new Vector3(0.06f, 0.04f, 0.50f), s_Materials.MetalStand, false, null);

            // ベース（床置きの安定脚）
            AddPart(root, "BasePlate", PrimitiveType.Cube,
                new Vector3(0f, 0.01f, 0f),
                new Vector3(size.x, 0.02f, size.z), s_Materials.MetalDark, true, null);
        }

        /// <summary>
        /// ターゲットリングのフォールバック（計画 §3.2）。外径 0.9m のドーナツ代替として
        /// 16 分割のリング片を Emission マテリアルで円環状に並べる（中心は投てき用に開ける）。
        /// リングの面法線はローカル +X（投てき方向）に直交させる。
        /// </summary>
        static void BuildTargetRingFallback(Transform root, Vector3 size)
        {
            const int segmentCount = 16;
            float radius = size.y * 0.5f;

            for (int i = 0; i < segmentCount; i++)
            {
                float angle = (360f / segmentCount) * i * Mathf.Deg2Rad;
                var localPosition = new Vector3(0f, Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                AddPart(root, "RingSegment_" + i, PrimitiveType.Cube, localPosition,
                    new Vector3(0.05f, size.y * 0.18f, 0.05f), s_Materials.TargetRing, false,
                    Quaternion.Euler(-angle * Mathf.Rad2Deg, 0f, 0f));
            }

            // 支柱（リング下部から床まで）
            AddPart(root, "RingStand", PrimitiveType.Cylinder,
                new Vector3(0f, -radius - 0.10f, 0f),
                new Vector3(0.04f, 0.20f, 0.04f), s_Materials.MetalStand, false, null);
        }

        /// <summary>
        /// ドラフトチャンバーのフォールバック（計画 §3.3）。底面＋背面＋左右フレーム＋
        /// 前面アクリル（固定窓 + 可動シャッター <c>ChamberWindow_Shutter</c>）の 2 パーツ構成。
        /// 上面は開放（プレイヤーが上から薬品を注げるようにするため）。
        /// </summary>
        static void BuildDraftChamberFallback(Transform root, Vector3 size)
        {
            float halfX = size.x * 0.5f;
            float halfZ = size.z * 0.5f;

            AddPart(root, "ChamberFloor", PrimitiveType.Cube,
                new Vector3(0f, 0.01f, 0f), new Vector3(size.x, 0.02f, size.z), s_Materials.MetalDark, true, null);

            AddPart(root, "ChamberBack", PrimitiveType.Cube,
                new Vector3(0f, size.y * 0.5f, -halfZ),
                new Vector3(size.x, size.y, 0.02f), s_Materials.MetalDark, false, null);

            AddPart(root, "ChamberFrame_Left", PrimitiveType.Cube,
                new Vector3(-halfX, size.y * 0.5f, halfZ),
                new Vector3(0.03f, size.y, 0.03f), s_Materials.MetalStand, false, null);
            AddPart(root, "ChamberFrame_Right", PrimitiveType.Cube,
                new Vector3(halfX, size.y * 0.5f, halfZ),
                new Vector3(0.03f, size.y, 0.03f), s_Materials.MetalStand, false, null);

            // 固定窓（上半分）と可動シャッター（下半分）の 2 パーツ前面アクリル
            AddPart(root, "ChamberWindow_Fixed", PrimitiveType.Cube,
                new Vector3(0f, size.y * 0.72f, halfZ),
                new Vector3(size.x * 0.96f, size.y * 0.44f, 0.012f), s_Materials.GlassClear, false, null);
            AddPart(root, DraftChamberController.ShutterObjectName, PrimitiveType.Cube,
                new Vector3(0f, size.y * 0.26f, halfZ),
                new Vector3(size.x * 0.96f, size.y * 0.48f, 0.012f), s_Materials.GlassClear, false, null);
        }

        /// <summary>
        /// ジャンプ人形のフォールバック（計画 §3.2 の任意課題）。カプセル＋球の簡易フィギュア。
        /// </summary>
        static void BuildSpringDollFallback(Transform root, Vector3 size)
        {
            AddPart(root, "Body", PrimitiveType.Capsule,
                new Vector3(0f, size.y * 0.55f, 0f), new Vector3(size.x * 0.8f, size.y * 0.72f, size.x * 0.8f),
                s_Materials.BaseBody, false, null);
            AddPart(root, "Head", PrimitiveType.Sphere,
                new Vector3(0f, size.y * 0.94f, 0f), new Vector3(size.x * 0.9f, size.x * 0.9f, size.x * 0.9f),
                s_Materials.AccentCyan, false, null);
            AddPart(root, "Base", PrimitiveType.Cylinder,
                new Vector3(0f, size.y * 0.08f, 0f), new Vector3(size.x * 0.7f, size.y * 0.16f, size.x * 0.7f),
                s_Materials.MetalStand, false, null);
        }

        /// <summary>
        /// 子オブジェクト LiquidMesh（Mat_Liquid_Water）を生成する。
        /// ピボットを液体底面に置き、localScale.y で液面を上下させる契約に従う。
        /// </summary>
        static void AddLiquidMesh(Transform parent, Vector3 centerLocal, Vector3 size)
        {
            AddPart(parent, LiquidMeshName, PrimitiveType.Cylinder, centerLocal, size,
                s_Materials.LiquidWater, false, null);
        }

        /// <summary>
        /// プリミティブの子メッシュを生成する。centerLocal は親ローカル座標での中心位置。
        /// </summary>
        static GameObject AddPart(Transform parent, string name, PrimitiveType type, Vector3 centerLocal,
            Vector3 size, Material material, bool keepCollider, Quaternion? localRotation)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = centerLocal;
            part.transform.localRotation = localRotation.HasValue ? localRotation.Value : Quaternion.identity;

            if (type == PrimitiveType.Cylinder)
            {
                // Unity の Cylinder は高さ 2 単位のため半分にする
                part.transform.localScale = new Vector3(size.x, size.y * 0.5f, size.z);
            }
            else
            {
                part.transform.localScale = size;
            }

            ApplyMaterial(part, material);

            if (!keepCollider)
            {
                Collider partCollider = part.GetComponent<Collider>();
                if (partCollider != null) UnityEngine.Object.DestroyImmediate(partCollider);
            }

            return part;
        }

        static void ApplyMaterial(GameObject target, Material material)
        {
            if (material == null || target == null) return;

            Renderer renderer = target.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;
        }

        /// <summary>
        /// FBX インスタンスの未割当 / ピンク（エラーシェーダー）マテリアルを URP マテリアルで補修する。
        /// </summary>
        static void ValidateModelMaterials(GameObject instance)
        {
            if (instance == null || s_Materials == null) return;

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;

                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0)
                {
                    renderer.sharedMaterial = GuessMaterial(renderer.gameObject);
                    continue;
                }

                bool changed = false;
                for (int j = 0; j < materials.Length; j++)
                {
                    if (IsBrokenMaterial(materials[j]))
                    {
                        materials[j] = GuessMaterial(renderer.gameObject);
                        changed = true;
                    }
                }

                if (changed) renderer.sharedMaterials = materials;
            }
        }

        static bool IsBrokenMaterial(Material material)
        {
            if (material == null) return true;
            if (material.shader == null) return true;
            return material.shader.name.Contains("InternalErrorShader");
        }

        static Material GuessMaterial(GameObject target)
        {
            string objectName = target.name;

            if (objectName.Contains(LiquidMeshName)) return s_Materials.LiquidWater;
            if (objectName.Contains(PowerButtonMeshName)) return s_Materials.ButtonPower;
            if (objectName.ToLowerInvariant().Contains("glow")) return s_Materials.HeaterGlow;
            if (objectName.ToLowerInvariant().Contains("liquid")) return s_Materials.LiquidWater;

            return s_Materials.BaseBody;
        }

        // =====================================================================
        // マテリアル生成（ASSET_SPEC.md 第 2 節の 14 スロット）
        // =====================================================================

        static SceneMaterials CreateMaterials()
        {
            var materials = new SceneMaterials();

            materials.LiquidWater = GetOrCreateMaterial(MatLiquidWater,
                new Color(0.42f, 0.29f, 0.16f, 0.96f), 0.0f, 0.35f, null, true);
            materials.HeaterGlow = GetOrCreateMaterial(MatHeaterGlow,
                new Color(0.35f, 0.12f, 0.08f, 1f), 0.10f, 0.30f, Color.black, false);
            materials.ButtonPower = GetOrCreateMaterial(MatButtonPower,
                new Color(0.80f, 0.82f, 0.85f, 1f), 0.20f, 0.45f, null, false);
            materials.GlassClear = GetOrCreateMaterial(MatGlassClear,
                new Color(0.72f, 0.88f, 0.95f, 0.22f), 0.0f, 0.90f, null, true);
            materials.MetalStand = GetOrCreateMaterial(MatMetalStand,
                new Color(0.78f, 0.80f, 0.82f, 1f), 0.70f, 0.65f, null, false);
            materials.MetalDark = GetOrCreateMaterial(MatMetalDark,
                new Color(0.20f, 0.22f, 0.25f, 1f), 0.60f, 0.45f, null, false);
            materials.MetalCap = GetOrCreateMaterial(MatMetalCap,
                new Color(0.65f, 0.68f, 0.72f, 1f), 0.80f, 0.60f, null, false);
            materials.RubberStopper = GetOrCreateMaterial(MatRubberStopper,
                new Color(0.12f, 0.12f, 0.13f, 1f), 0.0f, 0.20f, null, false);
            materials.FilterCloth = GetOrCreateMaterial(MatFilterCloth,
                new Color(0.93f, 0.92f, 0.88f, 1f), 0.0f, 0.10f, null, false);
            materials.FilterSand = GetOrCreateMaterial(MatFilterSand,
                new Color(0.78f, 0.68f, 0.50f, 1f), 0.0f, 0.10f, null, false);
            materials.FilterGravel = GetOrCreateMaterial(MatFilterGravel,
                new Color(0.55f, 0.50f, 0.46f, 1f), 0.0f, 0.20f, null, false);
            materials.BaseBody = GetOrCreateMaterial(MatBaseBody,
                new Color(0.90f, 0.92f, 0.94f, 1f), 0.10f, 0.40f, null, false);
            materials.AccentCyan = GetOrCreateMaterial(MatAccentCyan,
                new Color(0.10f, 0.85f, 0.95f, 1f), 0.20f, 0.60f, new Color(0.05f, 0.55f, 0.70f, 1f), false);
            materials.PlanetRock = GetOrCreateMaterial(MatPlanetRock,
                new Color(0.45f, 0.26f, 0.18f, 1f), 0.0f, 0.15f, null, false);

            // W6 追加（計画 §3.2 / §3.3）: ターゲットリングの発光マテリアルと投てきボール用ゴム
            materials.TargetRing = GetOrCreateMaterial(MatTargetRing,
                new Color(0.95f, 0.55f, 0.12f, 1f), 0.30f, 0.65f, new Color(1.00f, 0.62f, 0.12f, 1f), false);
            materials.Rubber = GetOrCreateMaterial(MatRubber,
                new Color(0.18f, 0.18f, 0.20f, 1f), 0.0f, 0.25f, null, false);

            return materials;
        }

        static Material GetOrCreateMaterial(string materialName, Color baseColor, float metallic, float smoothness,
            Color? emissionColor, bool transparent)
        {
            Shader shader = Shader.Find(UrpLitShaderName);
            if (shader == null)
            {
                throw new InvalidOperationException(
                    "URP Lit シェーダー ('" + UrpLitShaderName + "') が見つかりません。URP プロジェクトか確認してください。");
            }

            string assetPath = k_MaterialFolder + "/" + materialName + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (material == null)
            {
                material = new Material(shader);
                material.name = materialName;
                AssetDatabase.CreateAsset(material, assetPath);
            }

            material.shader = shader;
            material.SetColor(BaseColorId, baseColor);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);

            if (transparent)
            {
                material.SetOverrideTag("RenderType", "Transparent");
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.DisableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                material.SetOverrideTag("RenderType", "Opaque");
                material.SetFloat("_Surface", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.One);
                material.SetFloat("_DstBlend", (float)BlendMode.Zero);
                material.SetFloat("_ZWrite", 1f);
                material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Geometry;
            }

            if (emissionColor.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor(EmissionColorId, emissionColor.Value);
            }
            else
            {
                material.DisableKeyword("_EMISSION");
                material.SetColor(EmissionColorId, Color.black);
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        // =====================================================================
        // ScriptableObject（MissionRegistry / ミッション 1〜3）
        // =====================================================================

        static MissionRegistry CreateMissionAssets()
        {
            MissionData missionWater = GetOrCreateMissionAsset("Mission_01_WaterPurification");
            missionWater.missionId = k_MissionWater;
            missionWater.displayOrder = 1;
            missionWater.isImplemented = true;
            missionWater.title = "水のろ過・蒸留";
            missionWater.summary = "惑星の泥水を、ろ過と蒸留の2つの方法できれいにしていく実験です。";
            missionWater.objective = "惑星の泥水から飲める水を作ろう！";
            missionWater.accentColor = new Color(0.15f, 0.72f, 0.95f);
            missionWater.targetObjectIds = new[]
            {
                k_TargetWaterSourceTank, k_TargetFiltrationUnit, k_TargetDistillationUnit,
            };
            missionWater.steps = new List<MissionStepData>
            {
                new MissionStepData
                {
                    stepId = WaterPurificationMissionController.StepGatherMaterials,
                    associatedState = MissionState.Gathering,
                    shortGuideTitle = "資材（しざい）あつめ",
                    shortGuideBody = "泥水（どろみず）ボトルと 布・砂・小石（こいし）を あつめよう",
                    targetObjectId = k_TargetWaterSourceTank,
                },
                new MissionStepData
                {
                    stepId = WaterPurificationMissionController.StepAssembleFilter,
                    associatedState = MissionState.Experimenting,
                    shortGuideTitle = "ろ過装置を組もう",
                    shortGuideBody = "下から 布（ぬの）→ 砂（すな）→ 小石（こいし）の順にはめよう",
                    targetObjectId = k_TargetFiltrationUnit,
                },
                new MissionStepData
                {
                    stepId = WaterPurificationMissionController.StepPourFilter,
                    associatedState = MissionState.Experimenting,
                    shortGuideTitle = "泥水（どろみず）を注ごう",
                    shortGuideBody = "ろ過筒（ろかとう）の上から 泥水を注（そそ）ごう",
                    targetObjectId = k_TargetFiltrationUnit,
                },
                new MissionStepData
                {
                    stepId = WaterPurificationMissionController.StepDistillWater,
                    associatedState = MissionState.Experimenting,
                    shortGuideTitle = "蒸留（じょうりゅう）しよう",
                    shortGuideBody = "フラスコを加熱台（かねつだい）にのせて 電源（でんげん）を押そう",
                    targetObjectId = k_TargetDistillationUnit,
                },
            };
            // 予想 / 結果 / 原理は ARCHITECTURE.md 7.1 節 6 の文言をそのまま使用する
            missionWater.predictionText = "泥をこす（ろ過する）だけで飲める水になるかな？";
            missionWater.resultText = "ろ過で大きな砂や泥は取れてきれいになったけれど、うすいにごりが残った。" +
                                      "さらに蒸留すると、完全に透き通った飲み水ができた！";
            missionWater.principleText = "【ろ過】小石→砂→布とすき間を細かくすることで、大きな粒から順にこし取る。" +
                                         "【蒸留】水を温めて水蒸気（気体）にし、冷やして液体に戻すことで、" +
                                         "水に溶けた不純物を残して純粋な水だけを取り出せる。";
            EditorUtility.SetDirty(missionWater);

            // ---- ミッション 2「重力体感実験」（W6 追加。§3.6 のとおり isImplemented = true へ切替） ----
            // 文言は ADDITIONAL_DESIGN.md §1-2 の Briefing / Result / Explanation を転記する。
            MissionData missionGravity = GetOrCreateMissionAsset("Mission_02_GravityExperience");
            missionGravity.missionId = k_MissionGravity;
            missionGravity.displayOrder = 2;
            missionGravity.isImplemented = true;
            missionGravity.title = "重力体感実験";
            missionGravity.summary = "落下・振り子・投てきの3つの実験で、重力の違いを調べよう。";
            missionGravity.objective = "未知の惑星で生き抜くため、重力による運動の違いを3つの実験で調べよう";
            missionGravity.accentColor = new Color(0.85f, 0.62f, 0.20f);
            missionGravity.targetObjectIds = new[] { k_TargetGravityStation };
            missionGravity.steps = new List<MissionStepData>
            {
                new MissionStepData
                {
                    stepId = GravityMissionController.StepGatherTools,
                    associatedState = MissionState.Gathering,
                    shortGuideTitle = "3つの器具あつめ",
                    shortGuideBody = "鉄球（てっきゅう）・重（おも）り・ボールを 所定（しょてい）の位置へ",
                    targetObjectId = k_TargetGravityStation,
                },
                new MissionStepData
                {
                    stepId = GravityMissionController.StepDropTest,
                    associatedState = MissionState.Experimenting,
                    shortGuideTitle = "落下（らっか）テスト",
                    shortGuideBody = "2種類（しゅるい）以上の重力で 2m の落下時間（らっかじかん）を計ろう",
                    targetObjectId = k_TargetGravityStation,
                },
                new MissionStepData
                {
                    stepId = GravityMissionController.StepPendulumTest,
                    associatedState = MissionState.Experimenting,
                    shortGuideTitle = "振り子（ふりこ）テスト",
                    shortGuideBody = "2種類以上の重力で 1往復（いっぷく）の周期（しゅうき）を計ろう",
                    targetObjectId = k_TargetGravityStation,
                },
                new MissionStepData
                {
                    stepId = GravityMissionController.StepThrowTest,
                    associatedState = MissionState.Experimenting,
                    shortGuideTitle = "投（な）げて当てよう",
                    shortGuideBody = "低（ひく）い重力で 3.5m 先のリングに ボールを当てよう",
                    targetObjectId = k_TargetGravityStation,
                },
            };
            missionGravity.predictionText = "重力が小さいと、落下（らっか）や振り子（ふりこ）は どう変（か）わるかな？";
            missionGravity.resultText = "2m 落下時間（じかん）：地球（ちきゅう）0.64秒／火星（かせい）1.04秒／" +
                                        "月（つき）1.57秒。 振り子の1往復（いっぷく）：地球 2.01秒／火星 3.26秒／月 4.94秒。" +
                                        "重力（じゅうりょく）が小（ちい）さいほど、落下は遅（おそ）く、振り子はゆっくりになった！";
            missionGravity.principleText = "重力（じゅうりょく）が小さいほど、落下は遅（おそ）く、振り子の周期（しゅうき）は" +
                                           "長くなり、投（な）げた物体（ぶったい）は遠（とお）くへ飛（と）ぶ。" +
                                           "落下は h=1/2gt²、振り子は T=2π√(L/g) で表（あらわ）せる。";
            EditorUtility.SetDirty(missionGravity);

            // ---- ミッション 3「混ぜるなキケン実験」（W6 追加。§3.6 のとおり isImplemented = true へ切替） ----
            // 文言は ADDITIONAL_DESIGN.md §2-1 / §2-2 を転記する（模倣防止の警告文を含む）。
            MissionData missionDoNotMix = GetOrCreateMissionAsset("Mission_03_DoNotMix");
            missionDoNotMix.missionId = k_MissionDoNotMix;
            missionDoNotMix.displayOrder = 3;
            missionDoNotMix.isImplemented = true;
            missionDoNotMix.title = "混ぜるなキケン実験";
            missionDoNotMix.summary = "密閉（みっぺい）チャンバーの中で 薬品（やくひん）の危険（きけん）な反応（はんのう）を" +
                                      "調（しら）べ、危険物質（きけんぶっしつ）データベースを完成（かんせい）させよう。";
            missionDoNotMix.objective = "ドラフト内のビーカーに2種の薬品を注ぎ、反応を確認後、必ず換気・洗浄しよう";
            missionDoNotMix.accentColor = new Color(0.90f, 0.35f, 0.30f);
            missionDoNotMix.targetObjectIds = new[] { k_TargetChemicalStation };
            missionDoNotMix.steps = new List<MissionStepData>
            {
                new MissionStepData
                {
                    stepId = ChemicalMissionController.StepGatherBottles,
                    associatedState = MissionState.Gathering,
                    shortGuideTitle = "ボトルをならべよう",
                    shortGuideBody = "薬品（やくひん）ボトル5本（ほん）を 作業（さぎょう）トレイに ならべよう",
                    targetObjectId = k_TargetChemicalStation,
                },
                new MissionStepData
                {
                    stepId = "run_reactions",
                    associatedState = MissionState.Experimenting,
                    shortGuideTitle = "反応（はんのう）を調べる",
                    shortGuideBody = "2本（ほん）ずつ注（そそ）いで 反応を見（み）たら 排気（はいき）しよう",
                    targetObjectId = k_TargetChemicalStation,
                },
            };
            missionDoNotMix.predictionText = "2種類の薬品を混（ま）ぜると、何（なに）が起（お）きるかな？" +
                                             "泡（あわ）が出るだけの組（くみ）もあるよ。";
            missionDoNotMix.resultText = "組1：塩素系漂白剤＋酸性洗剤＝黄緑（きみどり）の有毒（ゆうどく）ガス。" +
                                         "組2：強酸性＋強アルカリ＝急激（きゅうげき）な発熱（はつねつ）・突沸（とっぷつ）。" +
                                         "組3：重曹水（じゅうそうすい）＋酸性洗剤＝二酸化炭素（にさんかたんそ）の泡（安全）。";
            missionDoNotMix.principleText = "⚠ 警告：これは VR 内の安全シミュレーションです。" +
                                            "現実では洗剤（せんざい）や薬品を絶対（ぜったい）に混（ま）ぜないでください。" +
                                            "家庭（かてい）でよくある事故（じこ）は、お風呂場（ふろば）のカビ取（と）り剤（ざい）" +
                                            "（塩素系）＋トイレ用（よう）酸性洗剤。万（まん）が一（いち）混ぜてしまったら、" +
                                            "すぐに換気（かんき）し、その場（ば）から離（はな）れる。";
            EditorUtility.SetDirty(missionDoNotMix);

            // ---- 化学反応テーブル（§3.6-3: 全 3 組の定義を保持する ScriptableObject） ----
            s_ReactionTable = GetOrCreateChemicalReactionTable();

            // MissionRegistry（displayOrder 昇順で 3 件を登録）
            string registryPath = k_ScriptableObjectFolder + "/MissionRegistry.asset";
            MissionRegistry registry = AssetDatabase.LoadAssetAtPath<MissionRegistry>(registryPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<MissionRegistry>();
                AssetDatabase.CreateAsset(registry, registryPath);
            }

            var serializedRegistry = new SerializedObject(registry);
            SerializedProperty missionsProperty = serializedRegistry.FindProperty("missions");
            if (missionsProperty == null)
            {
                Debug.LogWarning("[SceneBuilder] MissionRegistry.missions が見つかりません（W1 の実装を確認してください）。");
            }
            else
            {
                missionsProperty.arraySize = 3;
                missionsProperty.GetArrayElementAtIndex(0).objectReferenceValue = missionWater;
                missionsProperty.GetArrayElementAtIndex(1).objectReferenceValue = missionGravity;
                missionsProperty.GetArrayElementAtIndex(2).objectReferenceValue = missionDoNotMix;
                serializedRegistry.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            return registry;
        }

        static MissionData GetOrCreateMissionAsset(string assetFileName)
        {
            string assetPath = k_ScriptableObjectFolder + "/" + assetFileName + ".asset";
            MissionData mission = AssetDatabase.LoadAssetAtPath<MissionData>(assetPath);
            if (mission == null)
            {
                mission = ScriptableObject.CreateInstance<MissionData>();
                AssetDatabase.CreateAsset(mission, assetPath);
            }

            return mission;
        }

        /// <summary>
        /// 化学反応テーブル（全 3 組）のアセットを生成・更新する（計画 §3.6-3）。
        /// 反応定義は <see cref="ChemicalReactionTable.CreateDesignDefaults"/> の設計値をそのまま使う。
        /// </summary>
        static ChemicalReactionTable GetOrCreateChemicalReactionTable()
        {
            string assetPath = k_ScriptableObjectFolder + "/ChemicalReactionTable.asset";
            ChemicalReactionTable table = AssetDatabase.LoadAssetAtPath<ChemicalReactionTable>(assetPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<ChemicalReactionTable>();
                AssetDatabase.CreateAsset(table, assetPath);
            }

            table.reactions = new List<ChemicalReactionData>(ChemicalReactionTable.CreateDesignDefaults());
            EditorUtility.SetDirty(table);
            return table;
        }

        // =====================================================================
        // 汎用ヘルパー
        // =====================================================================

        static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;

            string parent = Path.GetDirectoryName(folderPath);
            string leaf = Path.GetFileName(folderPath);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;
            parent = parent.Replace('\\', '/');

            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        // =====================================================================
        // UI フォント保証（プロジェクト内フォント → TMP デフォルト → OS フォント）
        // =====================================================================

        /// <summary>
        /// 作成する全 TextMeshProUGUI に割り当てるフォントを解決する（優先順位の高い順）。
        /// 0) 事前生成済みアセット Assets/Art/Fonts/MPLUS1p-Regular SDF.asset が存在すればそれを読み込んで使う
        ///    （FontAssetSetup.CreateAndSave が生成したもの。生成は試みない）
        /// 1) プロジェクト内フォント Assets/Art/Fonts/MPLUS1p-Regular.ttf から動的 SDF アセットを生成
        /// 2) TMP_Settings.defaultFontAsset（未設定なら TMP Essential Resources を取り込む）
        /// 3) OS フォント（Yu Gothic UI / Yu Gothic / Meiryo）から動的 SDF アセットを生成
        /// 4) LiberationSans SDF（日本語グリフ無し。警告を出す）
        /// 太字用アセットも用意できた場合は s_UiFontAssetBold に保持し、タイトル等へ割り当てる。
        /// </summary>
        static TMP_FontAsset EnsureUiFontAsset()
        {
            s_UiFontAssetBold = null;

            // 0) 事前生成済みのフォントアセット（FontAssetSetup が生成）— 最優先
            TMP_FontAsset preparedFont = TryLoadPreparedFontAsset(
                k_ProjectFontAssetRegularPath, k_ProjectFontAssetBoldPath);
            if (preparedFont != null)
            {
                LogSelectedFontAsset(preparedFont, "事前生成フォントアセット（FontAssetSetup）");
                return preparedFont;
            }

            // 1) プロジェクト内フォント（最優先）
            TMP_FontAsset projectFont = TryCreateProjectFontAsset(
                k_ProjectFontRegularPath, k_ProjectFontRegularName);
            if (projectFont != null)
            {
                s_UiFontAssetBold = TryCreateProjectFontAsset(
                    k_ProjectFontBoldPath, k_ProjectFontBoldName);
                LogSelectedFontAsset(projectFont, "プロジェクト内フォント");
                return projectFont;
            }

            // 2) TMP デフォルトフォント（TMP Essential Resources 未導入なら取り込んでから再取得）
            EnsureTmpEssentialResourcesIfNeeded();
            TMP_FontAsset tmpDefault = GetTmpDefaultFontAsset();
            if (tmpDefault != null)
            {
                LogSelectedFontAsset(tmpDefault, "TMP デフォルトフォント");
                return tmpDefault;
            }

            // 3) OS フォントから生成
            TMP_FontAsset osFont = TryCreateJapaneseFontAsset();
            if (osFont != null)
            {
                LogSelectedFontAsset(osFont, "OS フォント");
                return osFont;
            }

            // 4) 最終フォールバック
            TMP_FontAsset fallback = FindFallbackFontAsset();
            Debug.LogWarning("[SceneBuilder] 日本語対応フォントアセットを生成できなかったため、" +
                             (fallback != null
                                 ? "LiberationSans SDF にフォールバックします（日本語のガイド文は豆腐表示になります）。"
                                 : "フォールバック先の LiberationSans SDF も見つかりませんでした（日本語のガイド文は表示できません）。"));
            return fallback;
        }

        /// <summary>
        /// FontAssetSetup.CreateAndSave が生成した「&lt;fontName&gt; SDF.asset」があれば読み込んで返す（生成は試みない）。
        /// Regular が無ければ null を返し、呼び出し側が次の供給元（ttf からの生成）へフォールバックする。
        /// 太字用アセットがあれば s_UiFontAssetBold に保持する。
        /// </summary>
        static TMP_FontAsset TryLoadPreparedFontAsset(string regularAssetPath, string boldAssetPath)
        {
            if (string.IsNullOrEmpty(regularAssetPath)) return null;

            TMP_FontAsset regular = null;
            try
            {
                regular = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(regularAssetPath);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SceneBuilder] 事前生成フォントアセットの読み込みで例外: " + regularAssetPath +
                                 " / " + exception.Message + "（プロジェクト内フォントからの生成を試みます）");
                return null;
            }

            if (regular == null)
            {
                Debug.Log("[SceneBuilder] 事前生成フォントアセットは未作成のため、" +
                          "プロジェクト内フォントからの生成を試みます: " + regularAssetPath);
                return null;
            }

            Debug.Log("[SceneBuilder] 事前生成フォントアセットを読み込みました: " + regularAssetPath);

            if (!string.IsNullOrEmpty(boldAssetPath))
            {
                try
                {
                    s_UiFontAssetBold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(boldAssetPath);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[SceneBuilder] 事前生成の太字フォントアセットの読み込みで例外: " + boldAssetPath +
                                     " / " + exception.Message);
                    s_UiFontAssetBold = null;
                }

                if (s_UiFontAssetBold != null)
                    Debug.Log("[SceneBuilder] 事前生成の太字フォントアセットを読み込みました: " + boldAssetPath);
                else
                    Debug.LogWarning("[SceneBuilder] 事前生成の太字フォントアセットが見つかりません: " + boldAssetPath +
                                     "（太字スタイルで代用します）");
            }

            return regular;
        }

        /// <summary>
        /// 採用したフォントアセット名を [SceneBuilder] ログで明示する（どの供給元を使ったかも出す）。
        /// </summary>
        static void LogSelectedFontAsset(TMP_FontAsset fontAsset, string source)
        {
            if (fontAsset == null) return;

            string assetPath = AssetDatabase.GetAssetPath(fontAsset);
            Debug.Log("[SceneBuilder] 使用するフォントアセット: " + fontAsset.name +
                      (string.IsNullOrEmpty(assetPath) ? "（未保存）" : "（" + assetPath + "）") +
                      " [供給元: " + source + "]" +
                      (s_UiFontAssetBold != null
                          ? " / 太字: " + s_UiFontAssetBold.name
                          : " / 太字: なし（通常ウェイト＋太字スタイルで代用）"));
        }

        /// <summary>
        /// プロジェクト内フォント（Assets/Art/Fonts/*.ttf）から AtlasPopulationMode.Dynamic の
        /// TMP_FontAsset を生成し、"Assets/Art/Fonts/&lt;baseName&gt; SDF.asset" として保存して返す。
        /// 保存済みアセットがあれば再利用する。失敗時は null（呼び出し側が次段へフォールバックする）。
        /// </summary>
        static TMP_FontAsset TryCreateProjectFontAsset(string fontPath, string fontAssetBaseName)
        {
            if (string.IsNullOrEmpty(fontPath) || string.IsNullOrEmpty(fontAssetBaseName)) return null;

            // 再実行時は保存済みアセットを再利用する
            string savedAssetPath = k_FontFolder + "/" + fontAssetBaseName + " SDF.asset";
            TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(savedAssetPath);
            if (existing != null)
            {
                Debug.Log("[SceneBuilder] 生成済みフォントアセットを再利用します: " + savedAssetPath);
                return existing;
            }

            if (!ProjectFileExists(fontPath))
            {
                Debug.LogWarning("[SceneBuilder] プロジェクト内フォントが見つかりません: " + fontPath +
                                 "（このフォントを使えないため次の供給元へフォールバックします）。");
                return null;
            }

            try
            {
                Font projectFont = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
                if (projectFont == null)
                {
                    // 配置直後などで未インポートのときは同期的に取り込んでから再試行する
                    AssetDatabase.ImportAsset(fontPath,
                        ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    projectFont = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
                }

                if (projectFont == null)
                {
                    Debug.LogWarning("[SceneBuilder] プロジェクト内フォントを読み込めませんでした: " + fontPath);
                    return null;
                }

                TMP_FontAsset generated = CreateDynamicFontAsset(projectFont, fontAssetBaseName);
                if (generated == null)
                {
                    // TMP の必須リソース（SDF シェーダ等）が未導入だとマテリアル生成に失敗して
                    // null が返ることがあるため、一度だけ取り込んでから再試行する
                    Debug.Log("[SceneBuilder] フォントアセット生成が null だったため、" +
                              "TMP Essential Resources を取り込んで再試行します: " + fontPath);
                    EnsureTmpEssentialResourcesIfNeeded();

                    Font reloaded = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
                    if (reloaded != null) projectFont = reloaded;

                    generated = CreateDynamicFontAsset(projectFont, fontAssetBaseName);
                }

                if (generated == null)
                {
                    Debug.LogWarning("[SceneBuilder] プロジェクト内フォント '" + fontPath +
                                     "' からフォントアセットを生成できませんでした。");
                    return null;
                }

                TMP_FontAsset saved = SaveFontAsset(generated);
                if (saved == null)
                {
                    Debug.LogWarning("[SceneBuilder] フォントアセットの保存に失敗しました: " + fontAssetBaseName);
                    return null;
                }

                return saved;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SceneBuilder] プロジェクト内フォント '" + fontPath +
                                 "' からのフォントアセット生成で例外: " + exception.Message);
                return null;
            }
        }

        /// <summary>
        /// プロジェクト相対パスの実ファイルが存在するかを、カレントディレクトリに依存せずに判定する。
        /// </summary>
        static bool ProjectFileExists(string assetRelativePath)
        {
            if (string.IsNullOrEmpty(assetRelativePath)) return false;
            if (File.Exists(assetRelativePath)) return true;

            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            if (string.IsNullOrEmpty(projectRoot)) return false;

            string absolutePath = Path.Combine(
                projectRoot, assetRelativePath.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(absolutePath);
        }

        /// <summary>
        /// TMP_Settings.defaultFontAsset が null のとき、ugui パッケージ同梱の
        /// 「TMP Essential Resources.unitypackage」を取り込む。
        /// </summary>
        static void EnsureTmpEssentialResourcesIfNeeded()
        {
            if (GetTmpDefaultFontAsset() != null) return;

            string packagePath = FindTmpEssentialResourcesPackage();
            if (string.IsNullOrEmpty(packagePath))
            {
                Debug.LogWarning("[SceneBuilder] '" + k_TmpEssentialPackageFileName + "' が見つかりません" +
                                 "（Library/PackageCache/" + k_UguiPackageCachePrefix + "* を確認してください）。");
                return;
            }

            try
            {
                Debug.Log("[SceneBuilder] TMP のデフォルトフォントが未設定のため取り込みます: " + packagePath);
                AssetDatabase.ImportPackage(packagePath, false);
                AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
                ReloadTmpSettings();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SceneBuilder] TMP Essential Resources の取り込みに失敗しました: " + exception.Message);
                return;
            }

            if (GetTmpDefaultFontAsset() == null)
            {
                Debug.LogWarning("[SceneBuilder] TMP Essential Resources 取り込み後も " +
                                 "TMP_Settings.defaultFontAsset が null です。");
            }
            else
            {
                Debug.Log("[SceneBuilder] TMP Essential Resources を取り込みました: " + packagePath);
            }
        }

        /// <summary>
        /// Library/PackageCache/com.unity.ugui@*（無ければ埋め込みパッケージ Packages/com.unity.ugui）から
        /// 「TMP Essential Resources.unitypackage」を探す。見つからない場合は null。
        /// </summary>
        static string FindTmpEssentialResourcesPackage()
        {
            var roots = new List<string>();

            const string packageCache = "Library/PackageCache";
            if (Directory.Exists(packageCache))
            {
                string[] cachedPackages = Directory.GetDirectories(
                    packageCache, k_UguiPackageCachePrefix + "*", SearchOption.TopDirectoryOnly);
                if (cachedPackages != null) roots.AddRange(cachedPackages);
            }
            if (Directory.Exists(k_UguiEmbeddedPackageFolder)) roots.Add(k_UguiEmbeddedPackageFolder);

            for (int r = 0; r < roots.Count; r++)
            {
                string[] found = Directory.GetFiles(
                    roots[r], k_TmpEssentialPackageFileName, SearchOption.AllDirectories);
                if (found != null && found.Length > 0) return found[0].Replace('\\', '/');
            }

            return null;
        }

        /// <summary>
        /// TMP_Settings の静的インスタンスを読み直す（取り込み直後のキャッシュを捨てるため）。
        /// </summary>
        static void ReloadTmpSettings()
        {
            MethodInfo loadDefaultSettings = typeof(TMP_Settings).GetMethod(
                "LoadDefaultSettings", BindingFlags.Public | BindingFlags.Static);
            if (loadDefaultSettings == null || loadDefaultSettings.GetParameters().Length != 0) return;

            try
            {
                loadDefaultSettings.Invoke(null, null);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SceneBuilder] TMP_Settings の再読み込みに失敗しました: " + exception.Message);
            }
        }

        /// <summary>
        /// TMP_Settings.defaultFontAsset を安全に取得する。
        /// TMP Settings アセット未導入時は instance が null になり NullReferenceException になるため捕捉する。
        /// </summary>
        static TMP_FontAsset GetTmpDefaultFontAsset()
        {
            try
            {
                return TMP_Settings.defaultFontAsset as TMP_FontAsset;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// インストール済み OS フォントから k_OsFontCandidates の優先順でフォント名を 1 つ選ぶ。
        /// どれも無ければ null。
        /// </summary>
        static string FindInstalledOsFont()
        {
            string[] installedFontNames;
            try
            {
                installedFontNames = Font.GetOSInstalledFontNames();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SceneBuilder] OS フォント一覧の取得に失敗しました: " + exception.Message);
                return null;
            }

            if (installedFontNames == null) return null;

            for (int c = 0; c < k_OsFontCandidates.Length; c++)
            {
                for (int i = 0; i < installedFontNames.Length; i++)
                {
                    if (!string.Equals(installedFontNames[i], k_OsFontCandidates[c],
                            StringComparison.OrdinalIgnoreCase)) continue;
                    return installedFontNames[i];
                }
            }

            return null;
        }

        /// <summary>
        /// OS フォントから動的な TMP_FontAsset を生成し、Assets/Art/Fonts/ に保存して返す。
        /// プロジェクト内フォントが使えなかった場合の第三候補。失敗時は null。
        /// </summary>
        static TMP_FontAsset TryCreateJapaneseFontAsset()
        {
            string familyName = FindInstalledOsFont();
            if (string.IsNullOrEmpty(familyName))
            {
                Debug.LogWarning("[SceneBuilder] OS フォント（" + string.Join(" / ", k_OsFontCandidates) +
                                 "）が見つかりません。");
                return null;
            }

            try
            {
                Font osFont = Font.CreateDynamicFontFromOSFont(familyName, k_FontSamplingPointSize);
                if (osFont == null)
                {
                    Debug.LogWarning("[SceneBuilder] OS フォント '" + familyName + "' を読み込めませんでした。");
                    return null;
                }

                TMP_FontAsset generated = CreateDynamicFontAsset(osFont, familyName);
                if (generated == null)
                {
                    Debug.LogWarning("[SceneBuilder] OS フォント '" + familyName + "' からフォントアセットを生成できませんでした。");
                    return null;
                }

                TMP_FontAsset saved = SaveFontAsset(generated);
                if (saved == null)
                {
                    Debug.LogWarning("[SceneBuilder] フォントアセットの保存に失敗しました: " + familyName);
                    return null;
                }

                Debug.Log("[SceneBuilder] OS フォントからフォントアセットを生成しました: " +
                          AssetDatabase.GetAssetPath(saved) + "（" + familyName + "）");
                return saved;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SceneBuilder] OS フォント '" + familyName + "' からのフォントアセット生成で例外: " +
                                 exception.Message);
                return null;
            }
        }

        /// <summary>
        /// Font（プロジェクト内フォント／OS フォント）から AtlasPopulationMode.Dynamic の TMP_FontAsset を
        /// 生成する。CreateFontAsset はパッケージ版でオーバーロード・既定値が変わるためリフレクションで解決する。
        /// 生成したアセット名は "&lt;fontAssetBaseName&gt; SDF"（保存パスは SaveFontAsset が決める）。
        /// </summary>
        static TMP_FontAsset CreateDynamicFontAsset(Font font, string fontAssetBaseName)
        {
            if (font == null) return null;

            MethodInfo createFontAsset = FindCreateFontAssetMethod();
            if (createFontAsset == null)
            {
                Debug.LogWarning("[SceneBuilder] TMP_FontAsset.CreateFontAsset(Font, ...) が見つかりません。");
                return null;
            }

            ParameterInfo[] parameters = createFontAsset.GetParameters();
            var arguments = new object[parameters.Length];
            arguments[0] = font;
            for (int i = 1; i < parameters.Length; i++)
            {
                arguments[i] = GetCreateFontAssetArgument(parameters[i]);
            }

            var generated = createFontAsset.Invoke(null, arguments) as TMP_FontAsset;
            if (generated == null)
            {
                Debug.LogWarning("[SceneBuilder] TMP_FontAsset.CreateFontAsset がフォントアセットを返しませんでした" +
                                 "（引数 " + parameters.Length + " 個のオーバーロードを使用）。");
                return null;
            }

            generated.name = fontAssetBaseName + " SDF";

            // 動的アトラス（実行時に日本語グリフを追加生成できる）であることを明示する
            SetPropertyIfWritable(generated, "atlasPopulationMode", k_DynamicPopulationModeName);
            SetPropertyIfWritable(generated, "isMultiAtlasTexturesEnabled", true);

            return generated;
        }

        /// <summary>
        /// TMP_FontAsset.CreateFontAsset のうち、第 1 引数が Font で
        /// AtlasPopulationMode を指定できる版（Dynamic 版）を優先して選ぶ。
        /// デリゲート等の埋められない引数を持つ版は対象外にする。
        /// </summary>
        static MethodInfo FindCreateFontAssetMethod()
        {
            const string populationModeTypeName = "AtlasPopulationMode";

            MethodInfo withPopulationMode = null;
            MethodInfo withoutPopulationMode = null;
            MethodInfo[] methods = typeof(TMP_FontAsset).GetMethods(BindingFlags.Public | BindingFlags.Static);

            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo candidate = methods[i];
                if (!string.Equals(candidate.Name, "CreateFontAsset", StringComparison.Ordinal)) continue;

                ParameterInfo[] candidateParameters = candidate.GetParameters();
                if (candidateParameters.Length == 0) continue;
                if (candidateParameters[0].ParameterType != typeof(Font)) continue;
                if (!AreParametersFillable(candidateParameters)) continue;

                bool hasPopulationMode = false;
                for (int p = 1; p < candidateParameters.Length; p++)
                {
                    Type parameterType = candidateParameters[p].ParameterType;
                    if (!string.Equals(parameterType.Name, populationModeTypeName, StringComparison.Ordinal)) continue;
                    hasPopulationMode = true;
                    break;
                }

                // 引数が多い版（アトラス設定まで指定できる版）を優先する
                if (hasPopulationMode)
                {
                    if (withPopulationMode == null ||
                        candidateParameters.Length > withPopulationMode.GetParameters().Length)
                    {
                        withPopulationMode = candidate;
                    }
                }
                else if (withoutPopulationMode == null ||
                         candidateParameters.Length > withoutPopulationMode.GetParameters().Length)
                {
                    withoutPopulationMode = candidate;
                }
            }

            return withPopulationMode != null ? withPopulationMode : withoutPopulationMode;
        }

        /// <summary>
        /// CreateFontAsset の全引数を既定値で埋められるか（Font / int / bool / 列挙のみ許可）。
        /// デリゲートや未知の型を含む版は Invoke で失敗するため除外する。
        /// </summary>
        static bool AreParametersFillable(ParameterInfo[] parameters)
        {
            for (int i = 1; i < parameters.Length; i++)
            {
                Type type = parameters[i].ParameterType;
                if (type == typeof(int) || type == typeof(bool) || type.IsEnum) continue;
                return false;
            }

            return true;
        }

        /// <summary>CreateFontAsset の引数を既定値で埋める（int / 列挙 / bool を型と名前から判定）。</summary>
        static object GetCreateFontAssetArgument(ParameterInfo parameter)
        {
            Type type = parameter.ParameterType;
            string parameterName = parameter.Name ?? string.Empty;

            if (type == typeof(int))
            {
                if (parameterName.IndexOf("padding", StringComparison.OrdinalIgnoreCase) >= 0)
                    return k_FontAtlasPadding;
                if (parameterName.IndexOf("width", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    parameterName.IndexOf("height", StringComparison.OrdinalIgnoreCase) >= 0)
                    return k_FontAtlasSize;
                if (parameterName.IndexOf("point", StringComparison.OrdinalIgnoreCase) >= 0)
                    return k_FontSamplingPointSize;
                return k_FontAtlasSize;
            }

            if (type == typeof(bool)) return true;

            if (type.IsEnum)
            {
                bool isPopulationMode = string.Equals(
                    type.Name, "AtlasPopulationMode", StringComparison.Ordinal);
                string[] candidates = isPopulationMode
                    ? new[] { k_DynamicPopulationModeName }
                    : new[] { k_SdfRenderModeName, "SDFAA", "SDF8" };

                for (int i = 0; i < candidates.Length; i++)
                {
                    if (!Enum.IsDefined(type, candidates[i])) continue;
                    return Enum.Parse(type, candidates[i]);
                }

                return Activator.CreateInstance(type);
            }

            if (parameter.HasDefaultValue && parameter.DefaultValue != null &&
                parameter.DefaultValue != Type.Missing)
            {
                return parameter.DefaultValue;
            }

            return type.IsValueType ? Activator.CreateInstance(type) : null;
        }

        /// <summary>書き込み可能なプロパティがあれば値を設定する（版差でプロパティが無い場合は何もしない）。</summary>
        static void SetPropertyIfWritable(UnityEngine.Object target, string propertyName, object value)
        {
            if (target == null || value == null) return;

            PropertyInfo property = target.GetType().GetProperty(
                propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property == null || !property.CanWrite) return;

            try
            {
                if (value is string && property.PropertyType.IsEnum)
                {
                    property.SetValue(target, Enum.Parse(property.PropertyType, (string)value));
                    return;
                }

                if (property.PropertyType == value.GetType())
                {
                    property.SetValue(target, value);
                }
            }
            catch (Exception)
            {
                // 版差で設定できなくても致命的ではないため継続する
            }
        }

        /// <summary>
        /// 生成したフォントアセットを Assets/Art/Fonts/ に保存して返す。
        /// アトラステクスチャとマテリアルはサブアセットとして保存する。
        /// 保存に失敗してもメモリ上のアセットで処理を継続する。
        /// </summary>
        static TMP_FontAsset SaveFontAsset(TMP_FontAsset fontAsset)
        {
            if (fontAsset == null) return null;

            EnsureFolder(k_FontFolder);
            string assetPath = k_FontFolder + "/" + fontAsset.name.Replace('/', '_') + ".asset";

            TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null)
            {
                // 再実行時は生成済みアセットを再利用する
                return existing;
            }

            try
            {
                Texture2D[] atlasTextures = GetFontAtlasTextures(fontAsset);
                if (atlasTextures != null)
                {
                    for (int i = 0; i < atlasTextures.Length; i++)
                    {
                        if (atlasTextures[i] == null) continue;
                        atlasTextures[i].name = atlasTextures.Length > 1
                            ? fontAsset.name + " Atlas " + i
                            : fontAsset.name + " Atlas";
                    }
                }
                if (fontAsset.material != null) fontAsset.material.name = fontAsset.name + " Material";

                AssetDatabase.CreateAsset(fontAsset, assetPath);

                if (atlasTextures != null)
                {
                    for (int i = 0; i < atlasTextures.Length; i++)
                    {
                        if (atlasTextures[i] != null)
                            AssetDatabase.AddObjectToAsset(atlasTextures[i], fontAsset);
                    }
                }
                if (fontAsset.material != null)
                    AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);

                EditorUtility.SetDirty(fontAsset);
                AssetDatabase.SaveAssets();

                TMP_FontAsset saved = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
                return saved != null ? saved : fontAsset;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SceneBuilder] フォントアセットの保存に失敗しました" +
                                 "（メモリ上のアセットで継続します）: " + exception.Message);
                return fontAsset;
            }
        }

        /// <summary>フォントアセットのアトラステクスチャ配列を取得する（版差に耐えるためリフレクション）。</summary>
        static Texture2D[] GetFontAtlasTextures(TMP_FontAsset fontAsset)
        {
            if (fontAsset == null) return null;

            PropertyInfo property = typeof(TMP_FontAsset).GetProperty(
                "atlasTextures", BindingFlags.Public | BindingFlags.Instance);
            if (property != null) return property.GetValue(fontAsset) as Texture2D[];

            FieldInfo field = typeof(TMP_FontAsset).GetField(
                "atlasTextures", BindingFlags.Public | BindingFlags.Instance);
            return field != null ? field.GetValue(fontAsset) as Texture2D[] : null;
        }

        /// <summary>フォールバック先の LiberationSans SDF（TMP 既定フォント）を探す。</summary>
        static TMP_FontAsset FindFallbackFontAsset()
        {
            TMP_FontAsset settingsFont = GetTmpDefaultFontAsset();
            if (settingsFont != null) return settingsFont;

            TMP_FontAsset liberationSans = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(k_LiberationSansSdfPath);
            if (liberationSans != null) return liberationSans;

            string[] guids = AssetDatabase.FindAssets("LiberationSans SDF t:TMP_FontAsset");
            if (guids != null)
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (string.IsNullOrEmpty(path)) continue;

                    TMP_FontAsset candidate = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                    if (candidate != null) return candidate;
                }
            }

            return null;
        }

        static void EnsureBoxCollider(GameObject target, Vector3 center, Vector3 size, bool isTrigger)
        {
            var box = target.GetComponent<BoxCollider>();
            if (box == null) box = target.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            box.isTrigger = isTrigger;
        }

        static Transform FindDescendant(Transform root, string name)
        {
            if (root == null) return null;
            if (string.Equals(root.name, name, StringComparison.Ordinal)) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDescendant(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
        }

        /// <summary>
        /// 視覚誘導（Phase 2）の 3 フィールド配線用。既存の SetObjectField をそのまま使う
        /// （<see cref="GuidanceSceneBuilder"/> から呼べるよう internal の入口だけ用意する）。
        /// </summary>
        internal static void SetGuideVisualField(UnityEngine.Object target, string fieldName, UnityEngine.Object value)
        {
            SetObjectField(target, fieldName, value);
        }

        static void SetObjectField(UnityEngine.Object target, string fieldName, UnityEngine.Object value)
        {
            if (target == null)
            {
                Debug.LogWarning("[SceneBuilder] 設定対象が null のため '" + fieldName + "' を設定できません。");
                return;
            }

            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[SceneBuilder] シリアライズフィールド '" + fieldName + "' が " +
                                 target.GetType().Name + " に見つかりません（公開 API 契約を確認してください）。");
                return;
            }

            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// XROrigin の参照（Origin / Camera Offset / Camera / 目線高さ）を配線する。
        /// Origin は公開プロパティ（Origin）で設定する。XR CoreUtils 2.6 のシリアライズ
        /// フィールド名は 'm_OriginBaseGameObject' であり、'm_Origin' は存在しない。
        /// </summary>
        static void ConfigureXrOrigin(XROrigin origin, GameObject originRoot, GameObject cameraOffset, Camera camera)
        {
            if (origin == null) return;

            // 公開プロパティ Origin（XR CoreUtils 2.x で get/set 公開）で設定する
            origin.Origin = originRoot;

            // シリアライズ側に反映されたかを確認し、反映されていない場合のみ
            // XR CoreUtils 2.6 のシリアライズフィールド名で設定する
            if (!HasSerializedReference(origin, originRoot))
            {
                Debug.LogWarning("[SceneBuilder] XROrigin.Origin プロパティの設定がシリアライズに" +
                                 "反映されなかったため、フィールド 'm_OriginBaseGameObject' で設定します。");
                SetObjectField(origin, "m_OriginBaseGameObject", originRoot);
            }

            SetObjectField(origin, "m_CameraFloorOffsetObject", cameraOffset);
            SetObjectField(origin, "m_Camera", camera);
            SetFloatField(origin, "m_CameraYOffset", 0f);
        }

        /// <summary>
        /// 対象オブジェクトのシリアライズフィールドのいずれかが value を参照しているかを調べる。
        /// （プロパティ経由の設定がシリアライズへ反映されたかの検証用）
        /// </summary>
        static bool HasSerializedReference(UnityEngine.Object target, UnityEngine.Object value)
        {
            if (target == null || value == null) return false;

            var serialized = new SerializedObject(target);
            SerializedProperty iterator = serialized.GetIterator();
            while (iterator.NextVisible(true))
            {
                if (iterator.propertyType != SerializedPropertyType.ObjectReference) continue;
                if (iterator.objectReferenceValue == value) return true;
            }

            return false;
        }

        static void SetFloatField(UnityEngine.Object target, string fieldName, float value)
        {
            if (target == null) return;

            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[SceneBuilder] シリアライズフィールド '" + fieldName + "' が " +
                                 target.GetType().Name + " に見つかりません。");
                return;
            }

            property.floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetIntField(UnityEngine.Object target, string fieldName, int value)
        {
            if (target == null) return;

            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[SceneBuilder] シリアライズフィールド '" + fieldName + "' が " +
                                 target.GetType().Name + " に見つかりません。");
                return;
            }

            property.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetColorField(UnityEngine.Object target, string fieldName, Color value)
        {
            if (target == null) return;

            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[SceneBuilder] シリアライズフィールド '" + fieldName + "' が " +
                                 target.GetType().Name + " に見つかりません。");
                return;
            }

            property.colorValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 完全修飾型名からコンポーネントを追加する（パッケージ版差による型名の揺れに耐えるため）。
        /// 見つからない場合は null を返す。
        /// </summary>
        static Component TryAddComponent(GameObject target, string fullTypeName)
        {
            if (target == null) return null;

            Type type = FindType(fullTypeName);
            if (type == null)
            {
                Debug.LogWarning("[SceneBuilder] 型 '" + fullTypeName + "' が見つかりませんでした。");
                return null;
            }

            Component existing = target.GetComponent(type);
            if (existing != null) return existing;

            return target.AddComponent(type);
        }

        static Type FindType(string fullTypeName)
        {
            if (string.IsNullOrEmpty(fullTypeName)) return null;

            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullTypeName);
                if (type != null) return type;
            }

            return null;
        }

        static void SetObjectArrayField(UnityEngine.Object target, string fieldName, UnityEngine.Object[] values)
        {
            if (target == null) return;

            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[SceneBuilder] シリアライズフィールド '" + fieldName + "' が " +
                                 target.GetType().Name + " に見つかりません（公開 API 契約を確認してください）。");
                return;
            }

            int count = values != null ? values.Length : 0;
            property.arraySize = count;
            for (int i = 0; i < count; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static string FindFirstExistingPrefab(params string[] fileNames)
        {
            string[] roots = { "Assets/Samples", "Assets" };
            for (int r = 0; r < roots.Length; r++)
            {
                string root = roots[r];
                if (!Directory.Exists(root)) continue;

                for (int f = 0; f < fileNames.Length; f++)
                {
                    string[] found = Directory.GetFiles(root, fileNames[f], SearchOption.AllDirectories);
                    if (found != null && found.Length > 0) return found[0].Replace('\\', '/');
                }
            }

            return null;
        }

        // =====================================================================
        // 内部データ構造
        // =====================================================================

        sealed class SceneMaterials
        {
            public Material LiquidWater;
            public Material HeaterGlow;
            public Material ButtonPower;
            public Material GlassClear;
            public Material MetalStand;
            public Material MetalDark;
            public Material MetalCap;
            public Material RubberStopper;
            public Material FilterCloth;
            public Material FilterSand;
            public Material FilterGravel;
            public Material BaseBody;
            public Material AccentCyan;
            public Material PlanetRock;
            public Material TargetRing;
            public Material Rubber;

        }

        sealed class BuildContext
        {
            public SceneMaterials Materials;
            public MissionRegistry Registry;
            public MissionManager MissionManager;
            public MissionConsoleUI ConsoleUI;
            public WaterPurificationMissionController MissionController;

            public Transform Ground;
            public Transform BasePlatform;
            public Transform XrRig;
            public XROrigin XrOrigin;
            public Camera XrCamera;

            public Transform Console;
            public Transform ConsoleCanvas;
            public Transform Workbench;

            public Transform FiltrationTransform;
            public Transform FilterTube;
            public FilterLayerSocket ClothSocket;
            public FilterLayerSocket SandSocket;
            public FilterLayerSocket GravelSocket;
            public WaterReceiver FilterTopReceiver;
            public Transform DripNozzle;
            public ParticleSystem FiltrationDripParticles;
            public ProximityPromptUI FiltrationPrompt;
            public FiltrationUnit Filtration;

            public Transform DistillationTransform;
            public Transform HeaterModel;
            public Transform Condenser;
            public Transform CondenserOutlet;
            public ParticleSystem SteamParticles;
            public ParticleSystem DistillationDripParticles;
            public ProximityPromptUI DistillationPrompt;
            public HeaterPlateController Heater;
            public DistillationUnit Distillation;
            public XRSocketInteractor FlaskSocket;

            public WaterContainerState Bottle;
            public XRGrabInteractable BottleGrab;
            public WaterContainerState BeakerFiltration;
            public WaterContainerState BeakerDistillation;
            public WaterContainerState Flask;
            public FilterLayerItem[] FilterItems;

            public Transform WaterTank;
            public ProximityPromptUI WaterSourcePrompt;

            // ---- W6 追加（計画 §3.1 の BuildContext 拡張） ----
            public Transform GravityStationRoot;
            public Transform GravityWorkbench;
            public Transform GravityFrame;
            public Transform TargetRingTransform;
            public GravityFieldManager GravityFieldManager;
            public DropExperimentStation DropStation;
            public PendulumExperimentStation PendulumStation;
            public TargetThrowStation ThrowStation;
            public Rigidbody SpringDoll;
            public ProximityPromptUI GravityPrompt;
            public Renderer GravityConsoleFrame;
            public GravityMissionController GravityController;

            public Transform ChemicalStationRoot;
            public Transform ChemicalWorkbench;
            public DraftChamberController DraftChamber;
            public Transform ShutterTransform;
            public ReactionBeaker ReactionBeakerObject;
            public XRSocketInteractor[] TraySockets;
            public PressableVRButton ExhaustButton;
            public ProximityPromptUI ChemicalPrompt;
            public ChemicalMissionController ChemicalController;

            public Transform VfxRoot;
            public PourStreamEffect PourStreamFiltration;
            public PourStreamEffect PourStreamBeaker;
            public SplashEffect SplashFiltration;
            public SplashEffect SplashDistillation;
            public SplashEffect SplashBeaker;
            public BubbleEffect BubbleFlask;
            public BubbleEffect BubbleBeaker;
            public SteamEffect SteamFlask;
            public SteamEffect SteamBeaker;
            public SteamEffect SteamBeakerChlorine;
            public HeaterGlowEffect HeaterGlowPlate;
            public HeaterGlowEffect HeaterGlowBeaker;
            public SuccessSparkleEffect PureWaterSparkle;
            public SuccessSparkleEffect TargetRingSparkle;
            public SuccessSparkleEffect CompletedSparkle;

            public AudioPlaybackService AudioService;
            public HapticAudioFeedbackService HapticAudioService;
            public MissionVfxBridge VfxBridge;

            // ---- チュートリアル／動線ナビゲーション Phase 1 ----
            // ---- チュートリアル Phase 2（視覚誘導のアンカー）----
            public Transform SupplyArea;

            public GuideSequenceData GuideIntroSequence;
            public GuideSequenceData GuideWaterSequence;
            public GuideManager Guide;
            public MissionEventBridge GuideBridge;
            public SubtitlePresenter SubtitlePresenter;
            public DesktopSubtitleView DesktopSubtitleView;
        }
    }
}
