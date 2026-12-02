// -----------------------------------------------------------------------------
// PlanetSurvivalSceneBuilder.cs  (W3-01)
//
// 役割:
//   ・シーン Assets/Scenes/PlanetSurvivalMain.unity の一括自動生成
//   ・ScriptableObject（MissionRegistry / Mission 01〜03）の生成と登録
//   ・URP マテリアル（ASSET_SPEC.md 第 2 節の 14 スロット）の生成
//   ・XROrigin / テレポート + スナップターン / XR Device Simulator の配置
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
            BuildXrDeviceSimulator(context);
            WireMissionFlow(context);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, k_ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string savedScenePath = string.IsNullOrEmpty(scene.path) ? k_ScenePath : scene.path;
            Debug.Log("[SceneBuilder] シーンを保存しました: " + savedScenePath);

            Debug.Log("[SceneBuilder] 構築完了: PlanetGround / BasePlatform / XROrigin / MissionConsole / " +
                      "LabWorkbench / FiltrationUnit / DistillationUnit / WaterSourceTank / 岩 x" + k_RockCount +
                      " / XRDeviceSimulator / ScriptableObjects 4 件 / マテリアル 14 件");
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
        // XR Origin / テレポート + スナップターン / XR Device Simulator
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

            // 移動系（テレポート + スナップターン: 30°, debounce 0.35 秒）。
            // LocomotionMediator はプロバイダ側の RequireComponent（または既製リグ）で付与される。
            if (UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>() == null)
            {
                var managerObject = new GameObject("XRInteractionManager");
                managerObject.AddComponent<XRInteractionManager>();
            }

            TeleportationProvider teleportationProvider = rigRoot.GetComponent<TeleportationProvider>();
            if (teleportationProvider == null) teleportationProvider = rigRoot.AddComponent<TeleportationProvider>();
            teleportationProvider.enabled = true;

            SnapTurnProvider snapTurnProvider = rigRoot.GetComponent<SnapTurnProvider>();
            if (snapTurnProvider == null) snapTurnProvider = rigRoot.AddComponent<SnapTurnProvider>();
            snapTurnProvider.turnAmount = 30f;
            snapTurnProvider.debounceTime = 0.35f;
            snapTurnProvider.enabled = true;

            // 連続移動 / 連続回転は生成しない（ARCHITECTURE.md 8 節: 酔い対策）
            var locomotionSetup = rigRoot.GetComponent<VRLocomotionSetup>();
            if (locomotionSetup == null) locomotionSetup = rigRoot.AddComponent<VRLocomotionSetup>();
            SetObjectField(locomotionSetup, "xrOrigin", origin);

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
            canvasObject.transform.localRotation = Quaternion.identity;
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

            // ろ過筒上部の WaterReceiver（中心 (0, 0.400, 0) / 半径 0.065）
            var receiverObject = new GameObject("WaterReceiver_Top");
            receiverObject.transform.SetParent(unitObject.transform, false);
            receiverObject.transform.localPosition = new Vector3(0f, k_FilterTopReceiverY, 0f);
            var receiverCollider = receiverObject.AddComponent<SphereCollider>();
            receiverCollider.radius = k_FilterTopReceiverRadius;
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

            context.FilterItems = new[] { cloth, sand, gravel };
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

            // ミッション 2 / 3 はデータ登録のみ（isImplemented = false）。
            // ARCHITECTURE.md に本文の記述が無いため、表示用の「準備中」文言のみを設定する。
            MissionData missionGravity = GetOrCreateMissionAsset("Mission_02_GravityExperience");
            missionGravity.missionId = k_MissionGravity;
            missionGravity.displayOrder = 2;
            missionGravity.isImplemented = false;
            missionGravity.title = "重力体感実験";
            missionGravity.summary = "このミッションは準備中です。";
            missionGravity.objective = "準備中";
            missionGravity.accentColor = new Color(0.85f, 0.62f, 0.20f);
            missionGravity.targetObjectIds = new string[0];
            missionGravity.steps = new List<MissionStepData>();
            missionGravity.predictionText = string.Empty;
            missionGravity.resultText = string.Empty;
            missionGravity.principleText = string.Empty;
            EditorUtility.SetDirty(missionGravity);

            MissionData missionDoNotMix = GetOrCreateMissionAsset("Mission_03_DoNotMix");
            missionDoNotMix.missionId = k_MissionDoNotMix;
            missionDoNotMix.displayOrder = 3;
            missionDoNotMix.isImplemented = false;
            missionDoNotMix.title = "混ぜるなキケン実験";
            missionDoNotMix.summary = "このミッションは準備中です。";
            missionDoNotMix.objective = "準備中";
            missionDoNotMix.accentColor = new Color(0.90f, 0.35f, 0.30f);
            missionDoNotMix.targetObjectIds = new string[0];
            missionDoNotMix.steps = new List<MissionStepData>();
            missionDoNotMix.predictionText = string.Empty;
            missionDoNotMix.resultText = string.Empty;
            missionDoNotMix.principleText = string.Empty;
            EditorUtility.SetDirty(missionDoNotMix);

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
        }
    }
}
