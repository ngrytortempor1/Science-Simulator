// -----------------------------------------------------------------------------
// QuestBuildPipeline.cs  (W3-02)
//
// 役割:
//   ・Meta Quest 3S（Android / OpenXR）向けの PlayerSettings / XR Plug-in Management /
//     OpenXR Feature をコードから自動適用する（ARCHITECTURE.md 第 11.2 節）
//   ・シーン Assets/Scenes/PlanetSurvivalMain.unity が無ければ
//     PlanetSurvivalSceneBuilder.BuildSceneCore() を先行実行する（第 11.2 節 5 項）
//   ・APK を出力し、成功/失敗・出力パス・サイズをログに残す
//
// 実行方法:
//   Editor メニュー : PlanetSurvival/Build Quest APK
//   batchmode       : Unity -batchmode -nographics -quit -projectPath <ProjectPath>
//                     -executeMethod PlanetSurvival.EditorTools.QuestBuildPipeline.BuildAndroidApk
//                     -logFile build_apk.log
//   （-executeMethod は名前空間を含む完全修飾名で指定する。IMPLEMENTATION_PLAN.md 第 2.7 節の
//     とおり名前空間は PlanetSurvival.EditorTools であり、ファイル名とクラス名は
//     QuestBuildPipeline で固定）
//
// 出力先:
//   Builds/Android/PlanetSurvivalVR.apk
//   ※ W3b の作業指示「Builds/Android/ フォルダへ出力」に従う。ARCHITECTURE.md 第 11.1 節 /
//     IMPLEMENTATION_PLAN.md 第 2.7 節の注記は "Builds/PlanetSurvivalVR.apk" であり差異があるため、
//     k_OutputFolder / k_ApkFileName の 2 定数だけを変更すれば切り替えられるようにしてある。
//
// 依存する公開 API 契約: IMPLEMENTATION_PLAN.md 第 2.7 節
//   PlanetSurvival.EditorTools.PlanetSurvivalSceneBuilder.BuildSceneCore() を呼ぶのみ。
//   本ファイルは Assets/Editor 配下のためビルド対象外。他ファイルの生成・変更は行わない。
// -----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
// 注: UnityEngine.XR.OpenXR.Features.MetaQuestSupport は openxr 1.16 で廃止されたため using しない。
//     MetaQuestFeature は型名からリフレクションで解決する（FindOpenXRFeatureType 参照）。

namespace PlanetSurvival.EditorTools
{
    /// <summary>
    /// Meta Quest 3S 向け APK の自動設定＆ビルドパイプライン（Editor 専用）。
    /// </summary>
    public static class QuestBuildPipeline
    {
        // =====================================================================
        // 定数
        // =====================================================================

        // 出力先（作業指示: Builds/Android/ フォルダ）
        const string k_OutputFolder = "Builds/Android";
        const string k_ApkFileName = "PlanetSurvivalVR.apk";

        const string k_ScenePath = "Assets/Scenes/PlanetSurvivalMain.unity";
        const string k_XrSettingsFolder = "Assets/XR/Settings";
        const string k_XrGeneralSettingsAssetPath = k_XrSettingsFolder + "/XRGeneralSettingsPerBuildTarget.asset";

        // PlayerSettings（ARCHITECTURE.md 第 11.2 節 2 項）
        const string k_CompanyName = "OshuSpaceDemo";
        const string k_ProductName = "PlanetSurvivalVR";
        const string k_BundleVersion = "0.1.1";
        const int k_AndroidBundleVersionCode = 2;
        const string k_ApplicationIdentifier = "jp.oshuspace.planetsurvivalvr";

        const string k_LogPrefix = "[QuestBuildPipeline] ";

        // =====================================================================
        // エントリポイント
        // =====================================================================

        /// <summary>
        /// Meta Quest 3S 向け APK をビルドする。
        /// メニューからも -executeMethod からも呼べる。失敗時は batchmode で Exit(1)。
        /// </summary>
        [MenuItem("PlanetSurvival/Build Quest APK")]
        public static void BuildAndroidApk()
        {
            DateTime startedAt = DateTime.Now;

            try
            {
                Debug.Log(k_LogPrefix + "==== Quest 3S 向け APK ビルド開始 ====");

                if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    throw new BuildFailedException(
                        "Android Build Support（Unity Hub の Android Build Support + SDK/NDK/JDK）が " +
                        "インストールされていないため APK をビルドできません。");
                }

                // 1) OpenXR / Meta Quest / Android PlayerSettings を自動適用
                ConfigureQuestOpenXRSettings();

                // 2) シーンが無ければ SceneBuilder を先行実行（第 11.2 節 5 項）
                EnsureMainSceneExists();

                // 3) Build Settings にシーンを登録
                RegisterSceneInBuildSettings();
                AssetDatabase.SaveAssets();

                // 4) APK 出力
                string apkPath = GetApkOutputPath();
                string outputDirectory = Path.GetDirectoryName(apkPath);
                if (!string.IsNullOrEmpty(outputDirectory))
                {
                    Directory.CreateDirectory(outputDirectory);
                }

                if (File.Exists(apkPath))
                {
                    File.Delete(apkPath);
                }

                Debug.Log(k_LogPrefix + "BuildPipeline.BuildPlayer 実行: " + apkPath);
                BuildReport report = BuildPipeline.BuildPlayer(CreateBuildPlayerOptions(apkPath));

                // 5) 結果検証＋ログ（成功/失敗・出力パス・サイズ）
                LogBuildReport(report, apkPath);
                ValidateBuildResult(report, apkPath);

                TimeSpan elapsed = DateTime.Now - startedAt;
                long sizeBytes = new FileInfo(apkPath).Length;
                Debug.Log(string.Format(
                    "{0}ビルド結果: 成功 / 出力パス: {1} / サイズ: {2:F2} MB ({3} bytes) / 所要時間: {4:F1} 秒",
                    k_LogPrefix, ToProjectRelativePath(apkPath), sizeBytes / (1024f * 1024f), sizeBytes,
                    elapsed.TotalSeconds));
                Debug.Log(k_LogPrefix + "==== Quest 3S 向け APK ビルド完了 ====");

                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(0);
                }
            }
            catch (Exception exception)
            {
                Debug.LogError(k_LogPrefix + "ビルド結果: 失敗 — " + exception.Message);
                Debug.LogException(exception);

                if (Application.isBatchMode)
                {
                    // batchmode では終了コードに反映させる（受け入れ条件: 失敗時 Exit(1)）
                    EditorApplication.Exit(1);
                }
                else
                {
                    // Editor 上では例外をそのまま伝搬させ、コンソールにスタックトレースを残す
                    throw;
                }
            }
        }

        /// <summary>
        /// OpenXR（Meta Quest）と Android PlayerSettings をコードから自動構成する。
        /// 失敗時は例外を投げる（呼び出し側が終了コードへ反映する）。
        /// </summary>
        public static void ConfigureQuestOpenXRSettings()
        {
            var applied = new List<string>();

            // 1. BuildTarget 切替
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                throw new BuildFailedException(
                    "BuildTarget を Android に切り替えられませんでした（現在: " +
                    EditorUserBuildSettings.activeBuildTarget + "）。");
            }
            applied.Add("activeBuildTarget = Android");

            // 2. PlayerSettings（Android）
            ApplyAndroidPlayerSettings(applied);

            // 3. XR Plug-in Management（Android）: OpenXRLoader を有効化
            ConfigureXrManagementForAndroid(applied);

            // 4. OpenXR Feature（Android）: Single Pass Instanced + Meta Quest 対応
            ConfigureOpenXRFeaturesForAndroid(applied);

            // APK 固定（App Bundle ではなく APK を出力する）
            EditorUserBuildSettings.buildAppBundle = false;
            applied.Add("buildAppBundle = false (APK 出力)");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 適用結果をログ出力（受け入れ条件: 適用内容がログで確認できること）
            Debug.Log(k_LogPrefix + "ConfigureQuestOpenXRSettings が以下の " + applied.Count + " 項目を適用しました:");
            for (int i = 0; i < applied.Count; i++)
            {
                Debug.Log(k_LogPrefix + "  適用[" + (i + 1) + "/" + applied.Count + "] " + applied[i]);
            }

            LogEffectiveAndroidSettings();
        }

        // =====================================================================
        // 2. PlayerSettings（Android）
        // =====================================================================

        static void ApplyAndroidPlayerSettings(List<string> applied)
        {
            PlayerSettings.companyName = k_CompanyName;
            applied.Add("companyName = " + k_CompanyName);

            PlayerSettings.productName = k_ProductName;
            applied.Add("productName = " + k_ProductName);

            PlayerSettings.bundleVersion = k_BundleVersion;
            applied.Add("bundleVersion = " + k_BundleVersion);

            PlayerSettings.Android.bundleVersionCode = k_AndroidBundleVersionCode;
            applied.Add("bundleVersionCode(Android) = " + k_AndroidBundleVersionCode);

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, k_ApplicationIdentifier);
            applied.Add("applicationIdentifier(Android) = " + k_ApplicationIdentifier);

            // Quest 3S は IL2CPP + ARM64 が必須
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            applied.Add("scriptingBackend(Android) = IL2CPP");

            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            applied.Add("targetArchitectures(Android) = ARM64 のみ");

            // Quest 3S は API 32+ だが互換性確保のため API 29 を最小に設定（ARCHITECTURE.md 11.2）
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            applied.Add("minSdkVersion(Android) = AndroidApiLevel29");

            PlayerSettings.colorSpace = ColorSpace.Linear;
            applied.Add("colorSpace = Linear");

            // Vulkan 優先 / OpenGLES3 フォールバック
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(
                BuildTarget.Android,
                new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
            applied.Add("graphicsAPIs(Android) = Vulkan, OpenGLES3（自動選択 OFF）");

            // Single Pass Instanced
            PlayerSettings.stereoRenderingPath = StereoRenderingPath.Instancing;
            applied.Add("stereoRenderingPath = Instancing (Single Pass Instanced)");

            PlayerSettings.Android.forceSDCardPermission = false;
            applied.Add("forceSDCardPermission(Android) = false");
        }

        // =====================================================================
        // 3. XR Plug-in Management（Android）
        // =====================================================================

        static void ConfigureXrManagementForAndroid(List<string> applied)
        {
            XRGeneralSettingsPerBuildTarget buildTargetSettings = null;
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out buildTargetSettings);

            if (buildTargetSettings == null)
            {
                buildTargetSettings = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(
                    k_XrGeneralSettingsAssetPath);
            }

            if (buildTargetSettings == null)
            {
                EnsureFolder(k_XrSettingsFolder);
                buildTargetSettings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                buildTargetSettings.name = "XRGeneralSettingsPerBuildTarget";
                AssetDatabase.CreateAsset(buildTargetSettings, k_XrGeneralSettingsAssetPath);
                Debug.Log(k_LogPrefix + "XRGeneralSettingsPerBuildTarget を新規作成: " + k_XrGeneralSettingsAssetPath);
            }

            // プロジェクト設定へ登録（既存キーがあれば上書き）
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, buildTargetSettings, true);

            XRGeneralSettings androidSettings = buildTargetSettings.SettingsForBuildTarget(BuildTargetGroup.Android);
            if (androidSettings == null)
            {
                androidSettings = ScriptableObject.CreateInstance<XRGeneralSettings>();
                androidSettings.name = "Android XR Settings";
                AssetDatabase.AddObjectToAsset(androidSettings, buildTargetSettings);
                buildTargetSettings.SetSettingsForBuildTarget(BuildTargetGroup.Android, androidSettings);
            }

            if (androidSettings.Manager == null)
            {
                XRManagerSettings manager = ScriptableObject.CreateInstance<XRManagerSettings>();
                manager.name = "Android XR Manager";
                AssetDatabase.AddObjectToAsset(manager, androidSettings);
                androidSettings.Manager = manager;
            }

            androidSettings.InitManagerOnStart = true;
            applied.Add("XRGeneralSettings(Android).InitManagerOnStart = true");

            string loaderTypeName = typeof(OpenXRLoader).FullName;
            bool assigned = XRPackageMetadataStore.AssignLoader(
                androidSettings.Manager, loaderTypeName, BuildTargetGroup.Android);
            if (!assigned)
            {
                throw new BuildFailedException(
                    "Android の XR Plug-in Management に OpenXRLoader（" + loaderTypeName +
                    "）を割り当てられませんでした。com.unity.xr.openxr の導入を確認してください。");
            }
            applied.Add("XRPackageMetadataStore.AssignLoader(Android, " + loaderTypeName + ") = 成功");

            EditorUtility.SetDirty(androidSettings.Manager);
            EditorUtility.SetDirty(androidSettings);
            EditorUtility.SetDirty(buildTargetSettings);
        }

        // =====================================================================
        // 4. OpenXR Feature（Android）
        // =====================================================================

        // Meta Quest Feature は openxr 1.16 で Unity 側（OpenXR パッケージ）から廃止され、
        // Meta XR SDK 側へ移行した。型の有無でコンパイルが壊れないよう、型名から実行時に解決する。
        const string k_MetaQuestFeatureTypeName = "MetaQuestFeature";
        const string k_MetaQuestFeatureNamespace = "UnityEngine.XR.OpenXR.Features.MetaQuestSupport";

        static void ConfigureOpenXRFeaturesForAndroid(List<string> applied)
        {
            OpenXRSettings settings = GetOrCreateOpenXRSettingsForAndroid();

            settings.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            applied.Add("OpenXRSettings(Android).renderMode = SinglePassInstanced");

            // Meta Quest 3S サポート（targetDevices に Quest 3 / Quest 3S を含める）
            // openxr 1.16 では Unity 側の MetaQuestFeature が廃止され Meta XR SDK 側へ移行している。
            // Quest は標準 OpenXR ランタイムを持つため、取得できなくても警告に留めてビルドを継続する。
            Type metaQuestFeatureType = FindOpenXRFeatureType(k_MetaQuestFeatureTypeName, k_MetaQuestFeatureNamespace);
            OpenXRFeature metaQuestFeature = EnableOpenXRFeature(settings, metaQuestFeatureType, applied);
            if (metaQuestFeature == null)
            {
                Debug.LogWarning(k_LogPrefix +
                    "MetaQuestFeature が見つかりません（openxr 1.16 では Unity 側の Meta Quest Feature は廃止され、" +
                    "Meta XR SDK 側へ移行しています）。標準 OpenXR ランタイム + Oculus Touch コントローラ" +
                    "プロファイルの構成でビルドを継続します。");
                applied.Add("MetaQuestFeature = 未適用（openxr 1.16 では廃止、標準 OpenXR で継続）");
            }
            else
            {
                EnableQuest3FamilyTargetDevices(metaQuestFeature, metaQuestFeatureType, applied);
            }

            // コントローラプロファイル（Quest 3S 実機の入力に必須）
            // 型は com.unity.xr.openxr 1.16.1 に実在することを確認済みのため、型名検索ではなく
            // OpenXR 標準 API（OpenXRSettings.GetFeature<TFeature>()）で取得して enabled = true にする。
            // 取得できなかった場合は警告ログ＋「未適用」記録に留め、ビルドは継続する。
            bool anyControllerProfileEnabled = false;

            // 1) MetaQuestTouchPlusControllerProfile（Quest 3 / 3S の Touch Plus。最優先）
            anyControllerProfileEnabled |=
                EnableControllerProfile<MetaQuestTouchPlusControllerProfile>(settings, applied);

            // 2) MetaQuestTouchProControllerProfile（Touch Pro）
            anyControllerProfileEnabled |=
                EnableControllerProfile<MetaQuestTouchProControllerProfile>(settings, applied);

            // 3) OculusTouchControllerProfile（Oculus Touch / Quest 2 互換）
            anyControllerProfileEnabled |=
                EnableControllerProfile<OculusTouchControllerProfile>(settings, applied);

            if (!anyControllerProfileEnabled)
            {
                Debug.LogWarning(k_LogPrefix +
                    "コントローラプロファイルが 1 つも有効化されていません。実機でコントローラ入力が" +
                    "効かない恐れがあります。OpenXRSettings(Android) の features にプロファイルが" +
                    "登録されているかを確認してください。");
            }

            EditorUtility.SetDirty(settings);
        }

        static OpenXRSettings GetOrCreateOpenXRSettingsForAndroid()
        {
            OpenXRSettings settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings != null)
            {
                return settings;
            }

            // パッケージ側が自動作成しなかった場合: 既存アセットを型で検索
            string[] guids = AssetDatabase.FindAssets("t:OpenXRSettings");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                OpenXRSettings candidate = AssetDatabase.LoadAssetAtPath<OpenXRSettings>(path);
                if (candidate != null)
                {
                    Debug.Log(k_LogPrefix + "OpenXR 設定アセットを既存アセットから取得: " + path);
                    return candidate;
                }
            }

            // ここに来る場合はプロジェクトに OpenXR 設定資産が存在しない
            throw new BuildFailedException(
                "Android 用 OpenXRSettings を取得できませんでした。" +
                "Edit > Project Settings > XR Plug-in Management > OpenXR（Android タブ）を一度開いて" +
                "設定アセットを生成してから再実行してください。");
        }

        /// <summary>
        /// コントローラプロファイル（OpenXRInteractionFeature）を OpenXR 標準 API で取得し、有効化する。
        /// 取得できた場合は enabled = true にして applied へ記録し true を返す。
        /// 取得できない場合は警告ログ＋「未適用」記録のみ行い false を返す（呼び出し側はビルドを継続する）。
        /// </summary>
        static bool EnableControllerProfile<TFeature>(OpenXRSettings settings, List<string> applied)
            where TFeature : OpenXRFeature
        {
            string typeName = typeof(TFeature).Name;

            TFeature feature = settings != null ? settings.GetFeature<TFeature>() : null;
            if (feature == null)
            {
                Debug.LogWarning(k_LogPrefix + typeName +
                    " を OpenXRSettings(Android) から取得できませんでした（未適用）。" +
                    "このプロファイルが無効のままだと対応コントローラの入力が効かない可能性があります。" +
                    "OpenXRSettings の features にプロファイルが登録されているか確認してください。");
                applied.Add(typeName + " = 未適用（settings.GetFeature<" + typeName + ">() で取得できず）");
                return false;
            }

            bool alreadyEnabled = feature.enabled;
            feature.enabled = true;
            EditorUtility.SetDirty(feature);

            string displayName = string.IsNullOrEmpty(feature.name) ? typeName : feature.name;
            applied.Add(typeName + "(\"" + displayName + "\") = enabled" +
                        (alreadyEnabled ? "（既に有効）" : string.Empty));
            return true;
        }

        /// <summary>
        /// 実行時に解決した型の OpenXRFeature を有効化する（ジェネリック版と同じ扱い）。
        /// 型が解決できない、または設定アセットに Feature が存在しない場合は null を返す。
        /// </summary>
        static OpenXRFeature EnableOpenXRFeature(OpenXRSettings settings, Type featureType, List<string> applied)
        {
            if (settings == null || featureType == null)
            {
                return null;
            }

            OpenXRFeature feature = GetFeatureByType(settings, featureType);
            if (feature == null)
            {
                return null;
            }

            bool alreadyEnabled = feature.enabled;
            feature.enabled = true;
            EditorUtility.SetDirty(feature);

            string displayName = string.IsNullOrEmpty(feature.name) ? featureType.Name : feature.name;
            applied.Add(featureType.Name + "(\"" + displayName + "\") = enabled" +
                        (alreadyEnabled ? "（既に有効）" : string.Empty));
            return feature;
        }

        /// <summary>
        /// OpenXRSettings.GetFeature&lt;TFeature&gt;() を実行時の型で呼び出す。
        /// </summary>
        static OpenXRFeature GetFeatureByType(OpenXRSettings settings, Type featureType)
        {
            MethodInfo[] methods = typeof(OpenXRSettings).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method.Name != "GetFeature" || !method.IsGenericMethodDefinition ||
                    method.GetParameters().Length != 0)
                {
                    continue;
                }

                return method.MakeGenericMethod(featureType).Invoke(settings, null) as OpenXRFeature;
            }

            return null;
        }

        /// <summary>
        /// OpenXRFeature 派生型を型名からリフレクションで解決する（見つからなければ null）。
        /// 名前空間を含むフルネーム一致を優先し、次に単純名で全アセンブリを走査する。
        /// </summary>
        static Type FindOpenXRFeatureType(string typeName, string namespaceName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                return null;
            }

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            string fullName = string.IsNullOrEmpty(namespaceName) ? typeName : namespaceName + "." + typeName;

            // 1. フルネーム一致（従来の名前空間に型がある場合）
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type exact = assemblies[i].GetType(fullName, false);
                if (exact != null && typeof(OpenXRFeature).IsAssignableFrom(exact))
                {
                    return exact;
                }
            }

            // 2. 単純名一致（名前空間が変更されている場合のフォールバック）
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (Exception)
                {
                    // 型列挙できないアセンブリ（動的アセンブリ等）は走査をスキップする
                    continue;
                }

                for (int j = 0; j < types.Length; j++)
                {
                    if (types[j].Name == typeName && typeof(OpenXRFeature).IsAssignableFrom(types[j]))
                    {
                        return types[j];
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// MetaQuestFeature.targetDevices から Quest 3 / Quest 3S のエントリを有効化する。
        /// targetDevices の要素型（TargetDevice）は OpenXR パッケージのバージョンで
        /// フィールド構成が変わる可能性があるため、リフレクションで安全に扱い、
        /// 検出できなかった場合は「未適用」であることをログに明示する（黙って成功扱いにしない）。
        /// </summary>
        static void EnableQuest3FamilyTargetDevices(OpenXRFeature feature, Type featureType, List<string> applied)
        {
            const BindingFlags kFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            FieldInfo listField = featureType.GetField("targetDevices", kFlags);
            if (listField == null)
            {
                Debug.LogWarning(k_LogPrefix +
                    "MetaQuestFeature.targetDevices フィールドを検出できませんでした。" +
                    "Quest 3 / Quest 3S の個別有効化は未適用です。");
                applied.Add("MetaQuestFeature.targetDevices = 未適用（フィールド未検出）");
                return;
            }

            var devices = listField.GetValue(feature) as System.Collections.IList;
            if (devices == null)
            {
                Debug.LogWarning(k_LogPrefix +
                    "MetaQuestFeature.targetDevices がリストではありませんでした。" +
                    "Quest 3 / Quest 3S の個別有効化は未適用です。");
                applied.Add("MetaQuestFeature.targetDevices = 未適用（リスト型でない）");
                return;
            }

            int matched = 0;
            int enabledCount = 0;
            for (int i = 0; i < devices.Count; i++)
            {
                object device = devices[i];
                if (device == null)
                {
                    continue;
                }

                string signature = ReadDeviceSignature(device);
                if (!IsQuest3FamilySignature(signature))
                {
                    continue;
                }

                matched++;
                if (TrySetBoolMember(ref device, "enabled", true))
                {
                    devices[i] = device; // struct の場合があるため書き戻す
                    enabledCount++;
                    Debug.Log(k_LogPrefix + "MetaQuestFeature.targetDevices[" + i + "] を有効化: " + signature);
                }
                else
                {
                    Debug.LogWarning(k_LogPrefix +
                        "MetaQuestFeature.targetDevices[" + i + "] に enabled メンバーが無いため変更できません: " +
                        signature);
                }
            }

            if (matched == 0)
            {
                // パッケージ側に Quest 3 / 3S のエントリが無い場合は「未確認」を明示する
                Debug.LogWarning(k_LogPrefix +
                    "MetaQuestFeature.targetDevices に Quest 3 / Quest 3S のエントリが見つかりませんでした。" +
                    "MetaQuestFeature 自体は有効ですが、Quest 3S の個別フラグは未確認です。");
                applied.Add("MetaQuestFeature.targetDevices: Quest 3 / Quest 3S エントリ未検出（未確認）");
            }
            else
            {
                applied.Add("MetaQuestFeature.targetDevices: Quest 3 / Quest 3S = " +
                            enabledCount + "/" + matched + " 件を有効化");
            }

            EditorUtility.SetDirty(feature);
        }

        static string ReadDeviceSignature(object device)
        {
            string deviceId = ReadStringMember(device, "deviceId");
            string displayName = ReadStringMember(device, "displayName");
            string manifestName = ReadStringMember(device, "manifestName");
            return (deviceId + "|" + displayName + "|" + manifestName);
        }

        static bool IsQuest3FamilySignature(string signature)
        {
            if (string.IsNullOrEmpty(signature))
            {
                return false;
            }

            // "Quest 3" / "quest3" / "quest3s" / "Quest 3S" を同一視し、Quest 2 / Quest Pro は除外
            string normalized = signature.ToLowerInvariant()
                .Replace(" ", string.Empty)
                .Replace("-", string.Empty)
                .Replace("_", string.Empty);
            return normalized.Contains("quest3");
        }

        static string ReadStringMember(object target, string memberName)
        {
            if (target == null || string.IsNullOrEmpty(memberName))
            {
                return null;
            }

            const BindingFlags kFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type type = target.GetType();

            FieldInfo field = type.GetField(memberName, kFlags);
            if (field != null && field.FieldType == typeof(string))
            {
                return field.GetValue(target) as string;
            }

            PropertyInfo property = type.GetProperty(memberName, kFlags);
            if (property != null && property.PropertyType == typeof(string) && property.CanRead)
            {
                return property.GetValue(target) as string;
            }

            return null;
        }

        static bool TrySetBoolMember(ref object target, string memberName, bool value)
        {
            if (target == null || string.IsNullOrEmpty(memberName))
            {
                return false;
            }

            const BindingFlags kFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type type = target.GetType();

            FieldInfo field = type.GetField(memberName, kFlags);
            if (field != null && field.FieldType == typeof(bool))
            {
                field.SetValue(target, value);
                return true;
            }

            PropertyInfo property = type.GetProperty(memberName, kFlags);
            if (property != null && property.PropertyType == typeof(bool) && property.CanWrite)
            {
                property.SetValue(target, value);
                return true;
            }

            return false;
        }

        // =====================================================================
        // シーン・ビルド設定
        // =====================================================================

        static void EnsureMainSceneExists()
        {
            if (File.Exists(ToAbsoluteProjectPath(k_ScenePath)))
            {
                Debug.Log(k_LogPrefix + "シーンを確認: " + k_ScenePath);
                return;
            }

            Debug.Log(k_LogPrefix + "シーンが存在しないため PlanetSurvivalSceneBuilder.BuildSceneCore() を先行実行します。");
            PlanetSurvivalSceneBuilder.BuildSceneCore();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (!File.Exists(ToAbsoluteProjectPath(k_ScenePath)))
            {
                throw new BuildFailedException(
                    "シーン生成後も " + k_ScenePath + " が存在しません。PlanetSurvivalSceneBuilder の実行結果を確認してください。");
            }

            Debug.Log(k_LogPrefix + "シーンを生成しました: " + k_ScenePath);
        }

        static void RegisterSceneInBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int index = scenes.FindIndex(
                scene => string.Equals(scene.path, k_ScenePath, StringComparison.OrdinalIgnoreCase));

            if (index >= 0)
            {
                scenes[index].enabled = true;
            }
            else
            {
                scenes.Insert(0, new EditorBuildSettingsScene(k_ScenePath, true));
            }

            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log(k_LogPrefix + "EditorBuildSettings.scenes に " + k_ScenePath + " を登録（有効化）しました。");
        }

        static BuildPlayerOptions CreateBuildPlayerOptions(string apkPath)
        {
            return new BuildPlayerOptions
            {
                scenes = new[] { k_ScenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            };
        }

        // =====================================================================
        // 結果ログ・検証
        // =====================================================================

        static void LogBuildReport(BuildReport report, string apkPath)
        {
            if (report == null)
            {
                Debug.LogError(k_LogPrefix + "BuildReport が null です（BuildPipeline.BuildPlayer が結果を返しませんでした）。");
                return;
            }

            BuildSummary summary = report.summary;
            Debug.Log(string.Format(
                "{0}BuildReport: result={1} / totalErrors={2} / totalWarnings={3} / totalSize={4:F2} MB / totalTime={5:F1} 秒 / output={6}",
                k_LogPrefix, summary.result, summary.totalErrors, summary.totalWarnings,
                summary.totalSize / (1024f * 1024f), summary.totalTime.TotalSeconds,
                ToProjectRelativePath(apkPath)));

            // 失敗原因の詳細（ステップ内メッセージ）をログへ流す
            if (summary.result == BuildResult.Succeeded)
            {
                return;
            }

            for (int i = 0; i < report.steps.Length; i++)
            {
                BuildStep step = report.steps[i];
                if (step.messages == null)
                {
                    continue;
                }

                for (int j = 0; j < step.messages.Length; j++)
                {
                    BuildStepMessage message = step.messages[j];
                    if (message.type == LogType.Error || message.type == LogType.Exception ||
                        message.type == LogType.Assert)
                    {
                        Debug.LogError(k_LogPrefix + "[" + step.name + "] " + message.content);
                    }
                }
            }
        }

        static void ValidateBuildResult(BuildReport report, string apkPath)
        {
            if (report == null)
            {
                throw new BuildFailedException("BuildReport が null のためビルド結果を判定できません。");
            }

            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new BuildFailedException(
                    "APK ビルドに失敗しました（result=" + report.summary.result +
                    " / errors=" + report.summary.totalErrors + "）。ログを確認してください。");
            }

            if (!File.Exists(apkPath))
            {
                throw new BuildFailedException(
                    "ビルドは成功と報告されましたが APK が存在しません: " + ToProjectRelativePath(apkPath));
            }
        }

        static void LogEffectiveAndroidSettings()
        {
            GraphicsDeviceType[] graphicsApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            var apiNames = new List<string>(graphicsApis.Length);
            for (int i = 0; i < graphicsApis.Length; i++)
            {
                apiNames.Add(graphicsApis[i].ToString());
            }

            Debug.Log(string.Format(
                "{0}検証（実効値）: applicationIdentifier={1} / scriptingBackend={2} / targetArchitectures={3} / " +
                "minSdkVersion={4} / colorSpace={5} / stereoRenderingPath={6} / graphicsAPIs={7}",
                k_LogPrefix,
                PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android),
                PlayerSettings.Android.targetArchitectures,
                PlayerSettings.Android.minSdkVersion,
                PlayerSettings.colorSpace,
                PlayerSettings.stereoRenderingPath,
                string.Join(", ", apiNames.ToArray())));
        }

        // =====================================================================
        // パス・フォルダヘルパー
        // =====================================================================

        /// <summary>APK の出力パス（絶対パス）を返す。</summary>
        static string GetApkOutputPath()
        {
            return ToAbsoluteProjectPath(k_OutputFolder + "/" + k_ApkFileName);
        }

        /// <summary>プロジェクトルートからの相対パスを絶対パスへ変換する。</summary>
        static string ToAbsoluteProjectPath(string projectRelativePath)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.GetFullPath(Path.Combine(projectRoot, projectRelativePath));
        }

        /// <summary>絶対パスをプロジェクトルート相対の表示用パスへ変換する。</summary>
        static string ToProjectRelativePath(string absolutePath)
        {
            if (string.IsNullOrEmpty(absolutePath))
            {
                return absolutePath;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullPath = Path.GetFullPath(absolutePath);
            if (fullPath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                return fullPath.Substring(projectRoot.Length).TrimStart('/', '\\').Replace('\\', '/');
            }

            return fullPath.Replace('\\', '/');
        }

        static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folderPath);
            string leaf = Path.GetFileName(folderPath);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf))
            {
                return;
            }

            parent = parent.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
