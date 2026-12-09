// -----------------------------------------------------------------------------
// DesktopBuildPipeline.cs
//
// 役割:
//   ・ヘッドセット無しで PC の画面・マウス・キーボードだけで起動／操作確認できる
//     「デスクトップ確認用」Windows プレイヤーをビルドする
//   ・Standalone の XRGeneralSettings を InitManagerOnStart = false にして OpenXR を
//     起動させない（Loader の割り当ては変更しない）
//   ・シーン内の XRDeviceSimulator は EditorOnly タグ付きで通常ビルドから除外されるため、
//     ビルド用の一時シーンに限り Untagged + 有効化して含める
//   ・ビルド後は PlayerSettings / XR 設定 / 一時シーンを元（PC VR 向け）に戻す
//
// 構成の基準: Assets/Editor/WindowsBuildPipeline.cs（構造・PlayerSettings・ログ形式・終了コード）
// 実行方法   : メニュー PlanetSurvival/Build Windows Desktop (確認用)
//              batchmode は -executeMethod
//              PlanetSurvival.EditorTools.DesktopBuildPipeline.BuildWindowsDesktop
// 出力先     : Builds/WindowsDesktop/ScienceSimulatorDesktop.exe（プロジェクトルート相対）
// 一時シーン : Assets/Scenes/PlanetSurvivalMain_Desktop.unity（成否に関わらず必ず削除）
//
// 本ファイルは Assets/Editor 配下のためビルド対象外。他ファイルの生成・変更は行わない。
// -----------------------------------------------------------------------------

using System;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
// 注: MetaQuestFeature は使用しない（openxr 1.16 で廃止済み）。

namespace PlanetSurvival.EditorTools
{
    /// <summary>
    /// デスクトップ確認用 Windows プレイヤーの自動設定＆ビルドパイプライン（Editor 専用）。
    /// ヘッドセット無しで XRDeviceSimulator（マウス／キーボード）による操作確認を行う。
    /// </summary>
    public static class DesktopBuildPipeline
    {
        // --- 出力先（プロジェクトルート相対） ------------------------------------
        const string k_OutputFolder = "Builds/WindowsDesktop";
        const string k_ExecutableFileName = "ScienceSimulatorDesktop.exe";

        // --- シーン（元シーンは変更しない／一時シーンはビルド後に削除する） -------
        const string k_ScenePath = "Assets/Scenes/PlanetSurvivalMain.unity";
        const string k_TempScenePath = "Assets/Scenes/PlanetSurvivalMain_Desktop.unity";
        const string k_XrGeneralSettingsAssetPath =
            "Assets/XR/Settings/XRGeneralSettingsPerBuildTarget.asset";

        // --- シーン内のデバイスシミュレータ（SceneBuilder と同名） ---------------
        const string k_SimulatorObjectName = "XRDeviceSimulator";
        const string k_SimulatorTypeName =
            "UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRDeviceSimulator";

        // --- PlayerSettings（WindowsBuildPipeline.cs と同じ定数値） --------------
        const string k_CompanyName = "OshuSpaceDemo";
        const string k_ProductName = "PlanetSurvivalVR";
        const string k_BundleVersion = "0.1.1";

        const string k_LogPrefix = "[DesktopBuildPipeline] ";

        /// <summary>ビルド中だけ書き換えた値の記録（後片付けで元に戻す）。</summary>
        sealed class BuildState
        {
            public bool tempSceneCreated;
            public bool xrSettingCaptured;
            public bool originalInitManagerOnStart;
        }

        // ---------------------------------------------------------------------
        // エントリポイント
        // ---------------------------------------------------------------------

        /// <summary>
        /// デスクトップ確認用 Windows プレイヤーをビルドする。
        /// メニューからも -executeMethod からも呼べる。失敗時は batchmode で Exit(1)。
        /// </summary>
        [MenuItem("PlanetSurvival/Build Windows Desktop (確認用)")]
        public static void BuildWindowsDesktop()
        {
            DateTime startedAt = DateTime.Now;
            var state = new BuildState();
            Exception failure = null;
            bool succeeded = false;

            try
            {
                Debug.Log(k_LogPrefix + "==== Windows（デスクトップ確認用）向けビルド開始 ====");

                // 1) Windows ビルドサポートの有無を確認
                if (!BuildPipeline.IsBuildTargetSupported(
                        BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                {
                    throw new BuildFailedException(
                        "Windows Build Support (StandaloneWindows64) がインストールされていないため " +
                        "exe をビルドできません。Unity Hub の Windows Build Support (Mono) を確認してください。");
                }
                Debug.Log(k_LogPrefix + "1) Windows Build Support を確認: StandaloneWindows64");

                // 2) BuildTarget 切替
                SwitchToStandaloneWindows64();

                // 3) PlayerSettings（Standalone）
                ApplyStandalonePlayerSettings();

                // 4) XR 無効化（Standalone）
                DisableXrInitializationForStandalone(state);

                // 5) 一時シーン作成（XRDeviceSimulator を有効化した複製）
                CreateTemporaryDesktopScene(state);

                // 6) exe 出力
                string exePath = GetExecutableOutputPath();
                string outputDirectory = Path.GetDirectoryName(exePath);
                if (!string.IsNullOrEmpty(outputDirectory)) Directory.CreateDirectory(outputDirectory);
                if (File.Exists(exePath)) File.Delete(exePath);

                Debug.Log(k_LogPrefix + "6) BuildPipeline.BuildPlayer 実行: " +
                    ToProjectRelativePath(exePath));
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
                Debug.Log(k_LogPrefix + "==== Windows（デスクトップ確認用）向けビルド完了 ====");

                succeeded = true;
            }
            catch (Exception exception)
            {
                failure = exception;
                Debug.LogError(k_LogPrefix + "ビルド結果: 失敗 — " + exception.Message);
                Debug.LogException(exception);
            }
            finally
            {
                // 7) 後片付け（成否に関わらず必ず実行する）
                RunCleanup(state);
            }

            // 9) 終了コード（batchmode 時のみ）
            if (succeeded)
            {
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }

            if (Application.isBatchMode)
            {
                // batchmode では終了コードに反映させる（失敗時 Exit(1)）
                EditorApplication.Exit(1);
            }
            else if (failure != null)
            {
                // Editor 上では例外をそのまま伝搬させ、コンソールにスタックトレースを残す
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        // ---------------------------------------------------------------------
        // 2. BuildTarget 切替（WindowsBuildPipeline と同じ手順）
        // ---------------------------------------------------------------------

        static void SwitchToStandaloneWindows64()
        {
            EditorUserBuildSettings.SwitchActiveBuildTarget(
                BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            {
                throw new BuildFailedException(
                    "BuildTarget を StandaloneWindows64 に切り替えられませんでした（現在: " +
                    EditorUserBuildSettings.activeBuildTarget + "）。");
            }

            Debug.Log(k_LogPrefix + "2) activeBuildTarget = StandaloneWindows64");
        }

        // ---------------------------------------------------------------------
        // 3. PlayerSettings（Standalone / WindowsBuildPipeline と同じ値）
        // ---------------------------------------------------------------------

        static void ApplyStandalonePlayerSettings()
        {
            // IL2CPP は使わない（Visual Studio 依存を避けるため Mono2x）。
            // 旧 BuildTargetGroup 版 API は obsolete 警告のみのため、警告を抑制して使用する。
#pragma warning disable 618
            PlayerSettings.SetScriptingBackend(
                BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
#pragma warning restore 618

            PlayerSettings.companyName = k_CompanyName;
            PlayerSettings.productName = k_ProductName;
            PlayerSettings.bundleVersion = k_BundleVersion;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(string.Format(
                "{0}3) PlayerSettings 適用: companyName={1} / productName={2} / bundleVersion={3} / " +
                "scriptingBackend(Standalone)={4}",
                k_LogPrefix, PlayerSettings.companyName, PlayerSettings.productName,
                PlayerSettings.bundleVersion,
                PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone)));
        }

        // ---------------------------------------------------------------------
        // 4. XR 無効化（Standalone）
        // ---------------------------------------------------------------------

        /// <summary>
        /// Standalone の InitManagerOnStart を false にして起動時の XR 初期化を止める。
        /// 元の値（PC VR 向けに true のはず）を state に保持し、後片付けで戻す。
        /// </summary>
        static void DisableXrInitializationForStandalone(BuildState state)
        {
            XRGeneralSettingsPerBuildTarget buildTargetSettings = LoadXrGeneralSettingsPerBuildTarget();
            if (buildTargetSettings == null)
            {
                Debug.LogWarning(k_LogPrefix +
                    "XRGeneralSettingsPerBuildTarget が見つかりません。XR 無効化は未適用として継続します。確認パス: " +
                    k_XrGeneralSettingsAssetPath);
                return;
            }

            XRGeneralSettings standaloneSettings =
                buildTargetSettings.SettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (standaloneSettings == null)
            {
                Debug.LogWarning(k_LogPrefix +
                    "XRGeneralSettings(Standalone) が未作成です。XR 無効化は未適用として継続します。");
                return;
            }

            state.originalInitManagerOnStart = standaloneSettings.InitManagerOnStart;
            state.xrSettingCaptured = true;

            standaloneSettings.InitManagerOnStart = false;
            EditorUtility.SetDirty(standaloneSettings);
            EditorUtility.SetDirty(buildTargetSettings);
            AssetDatabase.SaveAssets();

            Debug.Log(k_LogPrefix + "4) XRGeneralSettings(Standalone).InitManagerOnStart = false" +
                "（元の値: " + state.originalInitManagerOnStart + " / Loader 割り当ては変更しません）");
        }

        static XRGeneralSettingsPerBuildTarget LoadXrGeneralSettingsPerBuildTarget()
        {
            XRGeneralSettingsPerBuildTarget buildTargetSettings = null;
            EditorBuildSettings.TryGetConfigObject(
                XRGeneralSettings.k_SettingsKey, out buildTargetSettings);

            if (buildTargetSettings == null)
            {
                buildTargetSettings = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(
                    k_XrGeneralSettingsAssetPath);
            }

            return buildTargetSettings;
        }

        // ---------------------------------------------------------------------
        // 5. 一時シーン作成
        // ---------------------------------------------------------------------

        /// <summary>
        /// 元シーンを開き、XRDeviceSimulator をビルドに含められる状態へ変更したうえで、
        /// 一時シーンとして saveAsCopy する（元シーンのファイルは変更しない）。
        /// </summary>
        static void CreateTemporaryDesktopScene(BuildState state)
        {
            if (!File.Exists(ToAbsoluteProjectPath(k_ScenePath)))
            {
                throw new BuildFailedException(
                    "元シーンが存在しません: " + k_ScenePath +
                    "（PlanetSurvivalSceneBuilder でシーンを生成してから実行してください）。");
            }

            // 5-1) 元シーンを開く
            Scene scene = EditorSceneManager.OpenScene(k_ScenePath, OpenSceneMode.Single);
            Debug.Log(k_LogPrefix + "5) 元シーンを開きました: " + k_ScenePath);

            // 5-2) 名前が XRDeviceSimulator の GameObject を探す
            GameObject simulator = FindGameObjectByName(scene, k_SimulatorObjectName);
            if (simulator == null)
            {
                throw new BuildFailedException(
                    "シーン " + k_ScenePath + " 内に '" + k_SimulatorObjectName +
                    "' が見つかりません。PlanetSurvivalSceneBuilder でシーンを再生成してください。");
            }

            // 5-3) EditorOnly タグを外してビルドに含めるが、操作は DesktopTestController が
            //      担うためシミュレータは無効化しておく（二重入力の防止）
            try
            {
                simulator.tag = "Untagged";
            }
            catch (UnityException exception)
            {
                Debug.LogWarning(k_LogPrefix + "XRDeviceSimulator の tag を Untagged にできませんでした: " +
                    exception.Message);
            }
            simulator.SetActive(false);

            Type simulatorType = FindTypeByName(k_SimulatorTypeName);
            if (simulatorType == null)
            {
                Debug.LogWarning(k_LogPrefix + "型 " + k_SimulatorTypeName +
                    " が見つかりません。XRDeviceSimulator コンポーネントの有効化はスキップして続行します" +
                    "（XRI の XR Device Simulator サンプルが未インポートの可能性があります）。");
            }
            else
            {
                // 型名指定で取得したコンポーネントを Behaviour として enabled にする
                var behaviour = simulator.GetComponent(simulatorType) as Behaviour;
                if (behaviour == null)
                {
                    Debug.LogWarning(k_LogPrefix + "GameObject '" + k_SimulatorObjectName + "' に " +
                        k_SimulatorTypeName + " コンポーネントが付いていません。" +
                        "有効化はスキップして続行します。");
                }
                else
                {
                    behaviour.enabled = false;
                    Debug.Log(k_LogPrefix + "XRDeviceSimulator: tag=Untagged / active=false / enabled=false（DesktopTestController 方式）");
                }
            }

            // 5-4) 一時シーンとして保存（saveAsCopy: 元シーンのファイルは変更しない）
            if (!EditorSceneManager.SaveScene(scene, k_TempScenePath, true))
            {
                throw new BuildFailedException("一時シーンの保存に失敗しました: " + k_TempScenePath);
            }

            state.tempSceneCreated = true;
            AssetDatabase.Refresh();
            Debug.Log(k_LogPrefix + "一時シーンを作成しました: " + k_TempScenePath +
                "（元シーンは変更していません）");
        }

        /// <summary>シーン内（非アクティブを含む）から名前一致の GameObject を探す。</summary>
        static GameObject FindGameObjectByName(Scene scene, string objectName)
        {
            if (!scene.IsValid()) return null;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null) continue;
                if (root.name == objectName) return root;

                Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
                for (int j = 0; j < transforms.Length; j++)
                {
                    Transform candidate = transforms[j];
                    if (candidate != null && candidate.name == objectName) return candidate.gameObject;
                }
            }

            return null;
        }

        /// <summary>
        /// 型名（名前空間付き完全名）から型をリフレクションで解決する（見つからなければ null）。
        /// XRI の型をコンパイル時の依存にしないための実行時解決。
        /// </summary>
        static Type FindTypeByName(string fullTypeName)
        {
            if (string.IsNullOrEmpty(fullTypeName)) return null;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type exact = assemblies[i].GetType(fullTypeName, false);
                if (exact != null) return exact;
            }

            // フォールバック: 単純名一致で全走査する
            string simpleName = fullTypeName.Substring(fullTypeName.LastIndexOf('.') + 1);
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try { types = assemblies[i].GetTypes(); }
                catch (Exception) { continue; } // 型列挙できないアセンブリは走査しない

                for (int j = 0; j < types.Length; j++)
                {
                    if (types[j].Name == simpleName) return types[j];
                }
            }

            return null;
        }

        // ---------------------------------------------------------------------
        // 6. ビルド
        // ---------------------------------------------------------------------

        static BuildPlayerOptions CreateBuildPlayerOptions(string exePath)
        {
            return new BuildPlayerOptions
            {
                scenes = new[] { k_TempScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };
        }

        // ---------------------------------------------------------------------
        // 7. 後片付け（ビルドの成否に関わらず実行）
        // ---------------------------------------------------------------------

        static void RunCleanup(BuildState state)
        {
            if (state.tempSceneCreated)
            {
                DeleteTemporaryScene();
                state.tempSceneCreated = false;
            }

            if (state.xrSettingCaptured)
            {
                RestoreXrInitialization(state);
                state.xrSettingCaptured = false;
            }

            AssetDatabase.SaveAssets();
            Debug.Log(k_LogPrefix + "7) 後片付け完了（一時シーン削除 / XR 設定を元の値へ復帰）");
        }

        static void DeleteTemporaryScene()
        {
            string absolutePath = ToAbsoluteProjectPath(k_TempScenePath);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(k_TempScenePath) == null &&
                !File.Exists(absolutePath))
            {
                return;
            }

            if (!AssetDatabase.DeleteAsset(k_TempScenePath))
            {
                Debug.LogWarning(k_LogPrefix + "AssetDatabase.DeleteAsset で一時シーンを削除できませんでした: " +
                    k_TempScenePath + "（ファイル削除で代替します）");

                if (File.Exists(absolutePath)) File.Delete(absolutePath);
                if (File.Exists(absolutePath + ".meta")) File.Delete(absolutePath + ".meta");
                AssetDatabase.Refresh();
            }

            Debug.Log(k_LogPrefix + "一時シーンを削除しました: " + k_TempScenePath);
        }

        static void RestoreXrInitialization(BuildState state)
        {
            XRGeneralSettingsPerBuildTarget buildTargetSettings = LoadXrGeneralSettingsPerBuildTarget();
            XRGeneralSettings standaloneSettings = buildTargetSettings == null
                ? null
                : buildTargetSettings.SettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (standaloneSettings == null)
            {
                Debug.LogWarning(k_LogPrefix +
                    "XRGeneralSettings(Standalone) が見つからないため InitManagerOnStart を戻せませんでした。");
                return;
            }

            standaloneSettings.InitManagerOnStart = state.originalInitManagerOnStart;
            EditorUtility.SetDirty(standaloneSettings);
            EditorUtility.SetDirty(buildTargetSettings);
            AssetDatabase.SaveAssets();

            Debug.Log(k_LogPrefix + "XRGeneralSettings(Standalone).InitManagerOnStart = " +
                standaloneSettings.InitManagerOnStart + "（元の値へ復帰）");
        }

        // ---------------------------------------------------------------------
        // 8. 結果ログ・検証（WindowsBuildPipeline と同じ形式）
        // ---------------------------------------------------------------------

        static void LogBuildReport(BuildReport report, string exePath)
        {
            if (report == null)
            {
                Debug.LogError(k_LogPrefix +
                    "BuildReport が null です（BuildPipeline.BuildPlayer が結果を返しませんでした）。");
                return;
            }

            BuildSummary summary = report.summary;
            Debug.Log(string.Format(
                "{0}BuildReport: result={1} / totalErrors={2} / totalWarnings={3} / totalSize={4:F2} MB / totalTime={5:F1} 秒 / output={6}",
                k_LogPrefix, summary.result, summary.totalErrors, summary.totalWarnings,
                summary.totalSize / (1024f * 1024f), summary.totalTime.TotalSeconds,
                ToProjectRelativePath(exePath)));

            if (summary.result == BuildResult.Succeeded) return;

            // 失敗原因の詳細（ステップ内メッセージ）をログへ流す
            for (int i = 0; i < report.steps.Length; i++)
            {
                BuildStep step = report.steps[i];
                if (step.messages == null) continue;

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
                    "デスクトップ確認用プレイヤーのビルドに失敗しました（result=" +
                    report.summary.result + " / errors=" + report.summary.totalErrors +
                    "）。ログを確認してください。");
            }

            if (!File.Exists(exePath))
            {
                throw new BuildFailedException(
                    "ビルドは成功と報告されましたが exe が存在しません: " +
                    ToProjectRelativePath(exePath));
            }
        }

        // ---------------------------------------------------------------------
        // パスヘルパー
        // ---------------------------------------------------------------------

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
            if (string.IsNullOrEmpty(absolutePath)) return absolutePath;

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullPath = Path.GetFullPath(absolutePath);
            if (fullPath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                return fullPath.Substring(projectRoot.Length).TrimStart('/', '\\').Replace('\\', '/');
            }

            return fullPath.Replace('\\', '/');
        }
    }
}
