// -----------------------------------------------------------------------------
// WindowsBuildPipeline.cs
//
// 役割:
//   ・Windows（PC VR / StandaloneWindows64）向けの PlayerSettings / XR Plug-in Management /
//     OpenXR Feature をコードから自動適用する
//   ・シーン Assets/Scenes/PlanetSurvivalMain.unity が無ければ
//     PlanetSurvivalSceneBuilder.BuildSceneCore() を先行実行する
//   ・exe を出力し、成功/失敗・出力パス・サイズ・所要時間をログに残す
//
// 構成の基準:
//   Assets/Editor/QuestBuildPipeline.cs（W3-02 / 889 行）の構造・XR 設定の適用方法・
//   ログ形式・終了コード処理にそのまま揃えてある。Android 固有部分だけを Standalone 用に
//   読み替えている（ConfigureQuestOpenXRSettings → ConfigureWindowsOpenXRSettings）。
//
// 実行方法:
//   Editor メニュー : PlanetSurvival/Build Windows PC VR
//   batchmode       : Unity -batchmode -nographics -quit -projectPath <ProjectPath>
//                     -executeMethod PlanetSurvival.EditorTools.WindowsBuildPipeline.BuildWindowsPlayer
//                     -logFile build_windows.log
//
// 出力先:
//   Builds/Windows/ScienceSimulator.exe（プロジェクトルート相対。フォルダが無ければ作成する）
//
// 依存する公開 API 契約:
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
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
// 注: コントローラプロファイルの型はパッケージのバージョンで名前空間が変わり得るため、
//     using でコンパイル時依存を持たず、型名から実行時に解決する（FindOpenXRFeatureType 参照）。
//     MetaQuestFeature は使用しない（openxr 1.16 で廃止済み）。

namespace PlanetSurvival.EditorTools
{
    /// <summary>
    /// Windows（PC VR / StandaloneWindows64）向けプレイヤーの自動設定＆ビルドパイプライン（Editor 専用）。
    /// </summary>
    public static class WindowsBuildPipeline
    {
        // =====================================================================
        // 定数
        // =====================================================================

        // 出力先（プロジェクトルート相対）
        const string k_OutputFolder = "Builds/Windows";
        const string k_ExecutableFileName = "ScienceSimulator.exe";

        const string k_ScenePath = "Assets/Scenes/PlanetSurvivalMain.unity";
        const string k_XrSettingsFolder = "Assets/XR/Settings";
        const string k_XrGeneralSettingsAssetPath = k_XrSettingsFolder + "/XRGeneralSettingsPerBuildTarget.asset";

        // PlayerSettings（QuestBuildPipeline と同じ定数値）
        const string k_CompanyName = "OshuSpaceDemo";
        const string k_ProductName = "PlanetSurvivalVR";
        const string k_BundleVersion = "0.1.1";

        const string k_LogPrefix = "[WindowsBuildPipeline] ";

        // 有効化するコントローラプロファイル（型が存在するものだけ適用する）
        static readonly string[] k_ControllerProfileTypeNames =
        {
            "OculusTouchControllerProfile",
            "ValveIndexControllerProfile",
            "MicrosoftMotionControllerProfile",
            "HPReverbG2ControllerProfile",
            "KhronosSimpleControllerProfile",
        };

        // 上と同順の Feature ID（型が解決できない場合の取得キー。実物の ID を確認済み）
        static readonly string[] k_ControllerProfileFeatureIds =
        {
            "com.unity.openxr.feature.input.oculustouch", "com.unity.openxr.feature.input.valveindex",
            "com.unity.openxr.feature.input.microsoftmotioncontroller", "com.unity.openxr.feature.input.hpreverb",
            "com.unity.openxr.feature.input.khrsimpleprofile",
        };

        // 型探索で優先する名前空間（com.unity.xr.openxr の標準。見つからなければ単純名で全走査する）
        static readonly string[] k_OpenXRFeatureNamespaceCandidates =
        {
            "UnityEngine.XR.OpenXR.Features.Interactions",
            "UnityEngine.XR.OpenXR.Features",
            "UnityEngine.XR.OpenXR.Features.KhronosSimpleController",
        };

        // =====================================================================
        // エントリポイント
        // =====================================================================

        /// <summary>
        /// Windows（PC VR）向けプレイヤーをビルドする。
        /// メニューからも -executeMethod からも呼べる。失敗時は batchmode で Exit(1)。
        /// </summary>
        [MenuItem("PlanetSurvival/Build Windows PC VR")]
        public static void BuildWindowsPlayer()
        {
            DateTime startedAt = DateTime.Now;

            try
            {
                Debug.Log(k_LogPrefix + "==== Windows（PC VR）向けビルド開始 ====");

                // 1) Windows ビルドサポートの有無を確認
                if (!BuildPipeline.IsBuildTargetSupported(
                        BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                {
                    throw new BuildFailedException(
                        "Windows Build Support (StandaloneWindows64) がインストールされていないため " +
                        "exe をビルドできません。Unity Hub の Windows Build Support (Mono) を確認してください。");
                }

                // 2)〜5) BuildTarget 切替 / XR・OpenXR・PlayerSettings の自動適用
                ConfigureWindowsOpenXRSettings();

                // 6) シーンが無ければ SceneBuilder を先行実行し、Build Settings へ登録
                EnsureMainSceneExists();
                RegisterSceneInBuildSettings();
                AssetDatabase.SaveAssets();

                // 7) exe 出力
                string exePath = GetExecutableOutputPath();
                string outputDirectory = Path.GetDirectoryName(exePath);
                if (!string.IsNullOrEmpty(outputDirectory))
                {
                    Directory.CreateDirectory(outputDirectory);
                }

                if (File.Exists(exePath))
                {
                    File.Delete(exePath);
                }

                Debug.Log(k_LogPrefix + "BuildPipeline.BuildPlayer 実行: " + ToProjectRelativePath(exePath));
                BuildReport report = BuildPipeline.BuildPlayer(CreateBuildPlayerOptions(exePath));

                // 8) 結果検証＋ログ
                LogBuildReport(report, exePath);
                ValidateBuildResult(report, exePath);

                Debug.Log(k_LogPrefix + "ビルド結果: 成功");

                TimeSpan elapsed = DateTime.Now - startedAt;
                long sizeBytes = new FileInfo(exePath).Length;
                Debug.Log(string.Format(
                    "{0}ビルド結果: 成功 / 出力パス: {1} / サイズ: {2:F2} MB ({3} bytes) / 所要時間: {4:F1} 秒",
                    k_LogPrefix, ToProjectRelativePath(exePath), sizeBytes / (1024f * 1024f), sizeBytes,
                    elapsed.TotalSeconds));
                Debug.Log(k_LogPrefix + "==== Windows（PC VR）向けビルド完了 ====");

                // 9) 終了コード（batchmode 時のみ）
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
                    // batchmode では終了コードに反映させる（失敗時 Exit(1)）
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
        /// Windows（Standalone）向けの XR / OpenXR / PlayerSettings をコードから自動構成する。
        /// 失敗時は例外を投げる（呼び出し側が終了コードへ反映する）。
        /// </summary>
        public static void ConfigureWindowsOpenXRSettings()
        {
            var applied = new List<string>();

            // 2. BuildTarget 切替
            EditorUserBuildSettings.SwitchActiveBuildTarget(
                BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            {
                throw new BuildFailedException(
                    "BuildTarget を StandaloneWindows64 に切り替えられませんでした（現在: " +
                    EditorUserBuildSettings.activeBuildTarget + "）。");
            }
            applied.Add("activeBuildTarget = StandaloneWindows64");

            // 3. XR Plug-in Management（Standalone）: OpenXRLoader を有効化
            ConfigureXrManagementForStandalone(applied);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 4. OpenXR Feature（Standalone）: コントローラプロファイル
            ConfigureOpenXRFeaturesForStandalone(applied);

            // 5. PlayerSettings（Standalone）
            ApplyStandalonePlayerSettings(applied);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 適用結果をログ出力（適用内容がログで確認できること）
            Debug.Log(k_LogPrefix + "ConfigureWindowsOpenXRSettings が以下の " + applied.Count + " 項目を適用しました:");
            for (int i = 0; i < applied.Count; i++)
            {
                Debug.Log(k_LogPrefix + "  適用[" + (i + 1) + "/" + applied.Count + "] " + applied[i]);
            }

            LogEffectiveStandaloneSettings();
        }

        // =====================================================================
        // 3. XR Plug-in Management（Standalone）
        // =====================================================================

        static void ConfigureXrManagementForStandalone(List<string> applied)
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

            XRGeneralSettings standaloneSettings =
                buildTargetSettings.SettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (standaloneSettings == null)
            {
                standaloneSettings = ScriptableObject.CreateInstance<XRGeneralSettings>();
                standaloneSettings.name = "Standalone XR Settings";
                AssetDatabase.AddObjectToAsset(standaloneSettings, buildTargetSettings);
                buildTargetSettings.SetSettingsForBuildTarget(BuildTargetGroup.Standalone, standaloneSettings);
            }

            if (standaloneSettings.Manager == null)
            {
                XRManagerSettings manager = ScriptableObject.CreateInstance<XRManagerSettings>();
                manager.name = "Standalone XR Manager";
                AssetDatabase.AddObjectToAsset(manager, standaloneSettings);
                standaloneSettings.Manager = manager;
            }

            // Manager の自動初期化（PC VR は起動時に XR を自動ロード／自動実行する）
            standaloneSettings.Manager.automaticLoading = true;
            applied.Add("XRManagerSettings(Standalone).automaticLoading = true");

            standaloneSettings.Manager.automaticRunning = true;
            applied.Add("XRManagerSettings(Standalone).automaticRunning = true");

            standaloneSettings.InitManagerOnStart = true;
            applied.Add("XRGeneralSettings(Standalone).InitManagerOnStart = true");

            string loaderTypeName = typeof(OpenXRLoader).FullName;
            bool assigned = XRPackageMetadataStore.AssignLoader(
                standaloneSettings.Manager, loaderTypeName, BuildTargetGroup.Standalone);
            if (!assigned)
            {
                throw new BuildFailedException(
                    "Standalone の XR Plug-in Management に OpenXRLoader（" + loaderTypeName +
                    "）を割り当てられませんでした。com.unity.xr.openxr の導入を確認してください。");
            }
            applied.Add("XRPackageMetadataStore.AssignLoader(Standalone, " + loaderTypeName + ") = 成功");

            EditorUtility.SetDirty(standaloneSettings.Manager);
            EditorUtility.SetDirty(standaloneSettings);
            EditorUtility.SetDirty(buildTargetSettings);
        }

        // =====================================================================
        // 4. OpenXR Feature（Standalone）
        // =====================================================================

        static void ConfigureOpenXRFeaturesForStandalone(List<string> applied)
        {
            // 対象グループの Feature 一覧が未生成だと GetFeature<T>() が null を返すため、先に一覧を生成する
            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Standalone);

            OpenXRSettings settings = GetOrCreateOpenXRSettingsForStandalone();

            // コントローラプロファイル（PC VR 実機の入力に必要）
            // 型の有無でコンパイルが壊れないよう、型名から実行時に解決して GetFeature<T> 相当を
            // リフレクションで呼び、enabled = true にする。取得できなかった場合は警告ログ＋
            // 「未適用」記録に留め、ビルドは継続する。
            bool anyControllerProfileEnabled = false;
            for (int i = 0; i < k_ControllerProfileTypeNames.Length; i++)
            {
                string typeName = k_ControllerProfileTypeNames[i];
                OpenXRFeature feature = ResolveControllerProfileFeature(settings, i);
                if (feature == null)
                {
                    // 型が無い場合と、型はあるが取得できなかった場合とで記録を分ける（従来のログ形式を維持）
                    if (FindOpenXRFeatureType(typeName) == null)
                    {
                        Debug.LogWarning(k_LogPrefix + typeName +
                            " 型が見つかりません（このバージョンの OpenXR パッケージには存在しません）。未適用として継続します。");
                        applied.Add(typeName + " = 未適用（型が存在しない）");
                    }
                    else
                    {
                        Debug.LogWarning(k_LogPrefix + typeName +
                            " を OpenXRSettings(Standalone) から取得できませんでした（未適用）。" +
                            "OpenXRSettings の features にプロファイルが登録されているか確認してください。");
                        applied.Add(typeName + " = 未適用（settings.GetFeature<" + typeName + ">() で取得できず）");
                    }
                    continue;
                }

                bool alreadyEnabled = feature.enabled;
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
                anyControllerProfileEnabled = true;

                string displayName = string.IsNullOrEmpty(feature.name) ? typeName : feature.name;
                applied.Add(typeName + "(\"" + displayName + "\") = enabled" +
                            (alreadyEnabled ? "（既に有効）" : string.Empty));
            }

            if (!anyControllerProfileEnabled)
            {
                Debug.LogWarning(k_LogPrefix +
                    "コントローラプロファイルが 1 つも有効化されていません。実機でコントローラ入力が" +
                    "効かない恐れがあります。OpenXRSettings(Standalone) の features にプロファイルが" +
                    "登録されているかを確認してください。");
                applied.Add("コントローラプロファイル = 全件未適用（要確認）");
            }

            // 有効化できた数を再取得して数える
            int enabledProfileCount = 0;
            for (int i = 0; i < k_ControllerProfileFeatureIds.Length; i++)
            {
                OpenXRFeature verified = ResolveControllerProfileFeature(settings, i);
                enabledProfileCount += (verified != null && verified.enabled) ? 1 : 0;
            }
            Debug.Log(k_LogPrefix + "コントローラプロファイル有効化: " + enabledProfileCount + "/" + k_ControllerProfileFeatureIds.Length);

            EditorUtility.SetDirty(settings);
        }

        static OpenXRSettings GetOrCreateOpenXRSettingsForStandalone()
        {
            OpenXRSettings settings =
                OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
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

            throw new BuildFailedException(
                "Standalone 用 OpenXRSettings を取得できませんでした。" +
                "Edit > Project Settings > XR Plug-in Management > OpenXR（Windows タブ）を一度開いて" +
                "設定アセットを生成してから再実行してください。");
        }

        /// <summary>
        /// OpenXRSettings.GetFeature&lt;TFeature&gt;() を実行時の型で呼び出す。
        /// </summary>
        static OpenXRFeature GetFeatureByType(OpenXRSettings settings, Type featureType)
        {
            if (settings == null || featureType == null)
            {
                return null;
            }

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

        // 型名 → GetFeature<T>() を優先し、取れなければ Feature ID 経由で取得する（取れなければ null）
        static OpenXRFeature ResolveControllerProfileFeature(OpenXRSettings settings, int index)
        {
            Type profileType = FindOpenXRFeatureType(k_ControllerProfileTypeNames[index]);
            OpenXRFeature feature = profileType == null ? null : GetFeatureByType(settings, profileType);
            return feature != null ? feature : GetFeatureById(BuildTargetGroup.Standalone, k_ControllerProfileFeatureIds[index]);
        }

        // FeatureHelpers.GetFeaturesWithIdsForBuildTarget で Feature ID から取得する（無ければ null）
        static OpenXRFeature GetFeatureById(BuildTargetGroup buildTargetGroup, string featureId)
        {
            OpenXRFeature[] features = FeatureHelpers.GetFeaturesWithIdsForBuildTarget(
                buildTargetGroup, new string[] { featureId });
            return features.Length > 0 ? features[0] : null;
        }

        /// <summary>
        /// OpenXRFeature 派生型を型名からリフレクションで解決する（見つからなければ null）。
        /// 既知の名前空間を優先し、次に単純名で全アセンブリを走査する。
        /// </summary>
        static Type FindOpenXRFeatureType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                return null;
            }

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();

            // 1. 既知の名前空間との完全一致
            for (int n = 0; n < k_OpenXRFeatureNamespaceCandidates.Length; n++)
            {
                string fullName = k_OpenXRFeatureNamespaceCandidates[n] + "." + typeName;
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Type exact = assemblies[i].GetType(fullName, false);
                    if (exact != null && typeof(OpenXRFeature).IsAssignableFrom(exact))
                    {
                        return exact;
                    }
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

        // =====================================================================
        // 5. PlayerSettings（Standalone）
        // =====================================================================

        static void ApplyStandalonePlayerSettings(List<string> applied)
        {
            // IL2CPP は使わない（Visual Studio 依存を避けるため Mono2x）
            // 旧 BuildTargetGroup 版 API は obsolete 警告のみのため、警告を抑制して使用する。
#pragma warning disable 618
            PlayerSettings.SetScriptingBackend(
                BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
#pragma warning restore 618
            applied.Add("scriptingBackend(Standalone) = Mono2x");

            PlayerSettings.companyName = k_CompanyName;
            applied.Add("companyName = " + k_CompanyName);

            PlayerSettings.productName = k_ProductName;
            applied.Add("productName = " + k_ProductName);

            PlayerSettings.bundleVersion = k_BundleVersion;
            applied.Add("bundleVersion = " + k_BundleVersion);

            // Application Identifier は Standalone では設定しない
        }

        // =====================================================================
        // 6. シーン・ビルド設定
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

        static BuildPlayerOptions CreateBuildPlayerOptions(string exePath)
        {
            return new BuildPlayerOptions
            {
                scenes = new[] { k_ScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };
        }

        // =====================================================================
        // 8. 結果ログ・検証
        // =====================================================================

        static void LogBuildReport(BuildReport report, string exePath)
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
                ToProjectRelativePath(exePath)));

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

        static void ValidateBuildResult(BuildReport report, string exePath)
        {
            if (report == null)
            {
                throw new BuildFailedException("BuildReport が null のためビルド結果を判定できません。");
            }

            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new BuildFailedException(
                    "Windows プレイヤーのビルドに失敗しました（result=" + report.summary.result +
                    " / errors=" + report.summary.totalErrors + "）。ログを確認してください。");
            }

            if (!File.Exists(exePath))
            {
                throw new BuildFailedException(
                    "ビルドは成功と報告されましたが exe が存在しません: " + ToProjectRelativePath(exePath));
            }
        }

        static void LogEffectiveStandaloneSettings()
        {
            Debug.Log(string.Format(
                "{0}検証（実効値）: companyName={1} / productName={2} / bundleVersion={3} / " +
                "scriptingBackend={4} / activeBuildTarget={5}",
                k_LogPrefix,
                PlayerSettings.companyName,
                PlayerSettings.productName,
                PlayerSettings.bundleVersion,
                PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone),
                EditorUserBuildSettings.activeBuildTarget));
        }

        // =====================================================================
        // パス・フォルダヘルパー
        // =====================================================================

        /// <summary>exe の出力パス（絶対パス）を返す。</summary>
        static string GetExecutableOutputPath()
        {
            return ToAbsoluteProjectPath(k_OutputFolder + "/" + k_ExecutableFileName);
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
