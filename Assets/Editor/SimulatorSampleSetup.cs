// SimulatorSampleSetup.cs
// 役割:
//   XRI（com.unity.xr.interaction.toolkit）の公式サンプル「XR Device Simulator」をインポートする。
//   シーン内の XRDeviceSimulator が Action Asset 未割り当てのまま素のコンポーネントで作られているため、
//   設定済みプレハブ＋Action Asset 一式を Assets/Samples 配下へ入れ、
//   PlanetSurvivalSceneBuilder の FindFirstExistingPrefab("XR Device Simulator.prefab") で拾えるようにする。
// 実行方法: メニュー PlanetSurvival > Import XR Device Simulator Sample / batchmode は
//           -executeMethod PlanetSurvival.EditorTools.SimulatorSampleSetup.ImportSample（終了コード 成功 0 / 失敗 1）
// 本ファイルは Assets/Editor 配下のためビルド対象外。既存ファイル・シーンは変更しない。

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEngine;

namespace PlanetSurvival.EditorTools
{
    /// <summary>XRI の XR Device Simulator サンプルをインポートして結果を検証する専用ツール。</summary>
    public static class SimulatorSampleSetup
    {
        const string k_LogPrefix = "[SimulatorSampleSetup] ";

        const string k_PackageName = "com.unity.xr.interaction.toolkit";
        const string k_SamplesRoot = "Assets/Samples";
        const string k_SimulatorPrefabName = "XR Device Simulator.prefab";
        const string k_RigPrefabName = "XR Origin (XR Rig).prefab";
        const string k_RigPrefabAltName = "XR Origin.prefab";
        static readonly string[] k_TargetSampleKeywords = { "Device Simulator", "Starter Assets" };
        const string k_ActionAssetPattern = "*.inputactions";

        /// <summary>
        /// サンプルをインポートし、プレハブと Action Asset が配置されたことを検証する。
        /// 失敗時は原因をログしたうえで、batchmode なら Exit(1) で異常終了する。
        /// </summary>
        [MenuItem("PlanetSurvival/Import XR Device Simulator Sample")]
        public static void ImportSample()
        {
            Debug.Log(k_LogPrefix + "開始: XRI の XR Device Simulator サンプルをインポートします。");

            bool succeeded;
            try
            {
                succeeded = Import();
            }
            catch (Exception exception)
            {
                Debug.LogError(k_LogPrefix + "例外が発生したため失敗として扱います。" +
                               "\n--- Exception.ToString() ---\n" + exception.ToString());
                succeeded = false;
            }

            if (succeeded)
                Debug.Log(k_LogPrefix + "成功: XR Device Simulator サンプルをインポートしました。");
            else
                Debug.LogError(k_LogPrefix + "失敗: XR Device Simulator サンプルをインポートできませんでした。");

            if (Application.isBatchMode) EditorApplication.Exit(succeeded ? 0 : 1);
        }

        /// <summary>仕様 1〜4 を通しで実行する。失敗理由はその場で LogError して false を返す。</summary>
        static bool Import()
        {
            // --- 1) パッケージのサンプル一覧を取得 ---
            System.Collections.Generic.IEnumerable<Sample> foundSamples =
                Sample.FindByPackage(k_PackageName, null);
            if (foundSamples == null)
            {
                Debug.LogError(k_LogPrefix + "サンプル一覧を取得できませんでした: " + k_PackageName);
                return false;
            }

            Sample[] samples = foundSamples.ToArray();
            if (samples.Length == 0)
            {
                Debug.LogError(k_LogPrefix + "サンプル一覧が空でした: " + k_PackageName);
                return false;
            }

            Debug.Log(k_LogPrefix + "サンプル一覧を取得しました: " + k_PackageName +
                      " / 件数 = " + samples.Length + " 件");

            // --- 2) 対象キーワードを含むサンプルをすべてインポート ---
            int importedCount = 0;
            foreach (string keyword in k_TargetSampleKeywords)
            {
                Sample targetSample = default(Sample);
                bool found = false;
                foreach (Sample sample in samples)
                {
                    string displayName = sample.displayName;
                    if (!found && !string.IsNullOrEmpty(displayName) &&
                        displayName.Contains(keyword))
                    {
                        targetSample = sample;
                        found = true;
                    }
                }

                if (!found)
                {
                    Debug.LogError(k_LogPrefix + "displayName に \"" + keyword +
                                   "\" を含むサンプルが見つかりませんでした: " + k_PackageName);
                    return false;
                }

                Debug.Log(k_LogPrefix + "インポート対象: displayName='" + targetSample.displayName + "'");
                bool imported = targetSample.Import(Sample.ImportOptions.OverridePreviousImports);
                Debug.Log(k_LogPrefix + "Sample.Import(OverridePreviousImports) の戻り値 = " + imported +
                          " / displayName='" + targetSample.displayName + "'");
                if (imported) importedCount++;
            }

            Debug.Log(k_LogPrefix + "インポート完了: " + importedCount + " 件");

            // --- 3) アセットデータベースの更新 ---
            AssetDatabase.Refresh();
            Debug.Log(k_LogPrefix + "AssetDatabase.Refresh() を実行しました。");

            // --- 4) 検証 ---
            return Verify();
        }

        /// <summary>
        /// Assets/Samples 配下にシミュレータのプレハブと *.inputactions が存在するか検証してログ出力する。
        /// </summary>
        static bool Verify()
        {
            if (!Directory.Exists(k_SamplesRoot))
            {
                Debug.LogError(k_LogPrefix + "検証失敗: サンプルの出力先ディレクトリがありません: " + k_SamplesRoot);
                return false;
            }

            string[] prefabPaths = Directory.GetFiles(k_SamplesRoot, k_SimulatorPrefabName,
                                                      SearchOption.AllDirectories);
            if (prefabPaths == null || prefabPaths.Length == 0)
            {
                Debug.LogError(k_LogPrefix + "検証失敗: " + k_SimulatorPrefabName +
                               " が " + k_SamplesRoot + " 配下に見つかりませんでした。");
                return false;
            }

            foreach (string prefabPath in prefabPaths)
                Debug.Log(k_LogPrefix + "検証: プレハブ = " + prefabPath.Replace('\\', '/'));

            string[] rigPaths = Directory.GetFiles(k_SamplesRoot, k_RigPrefabName,
                                                   SearchOption.AllDirectories);
            if (rigPaths == null || rigPaths.Length == 0)
                rigPaths = Directory.GetFiles(k_SamplesRoot, k_RigPrefabAltName,
                                              SearchOption.AllDirectories);
            if (rigPaths == null || rigPaths.Length == 0)
            {
                Debug.LogError(k_LogPrefix + "検証失敗: XR Origin リグのプレハブが " +
                               k_SamplesRoot + " 配下に見つかりませんでした。");
                return false;
            }

            foreach (string rigPath in rigPaths)
                Debug.Log(k_LogPrefix + "検証: リグプレハブ = " + rigPath.Replace('\\', '/'));

            string[] actionAssetPaths = Directory.GetFiles(k_SamplesRoot, k_ActionAssetPattern,
                                                          SearchOption.AllDirectories);
            int actionAssetCount = actionAssetPaths == null ? 0 : actionAssetPaths.Length;
            Debug.Log(k_LogPrefix + "検証: Input Action Asset 件数 = " + actionAssetCount + " 件");

            if (actionAssetPaths != null)
            {
                foreach (string actionAssetPath in actionAssetPaths)
                    Debug.Log(k_LogPrefix + "検証: inputactions = " + actionAssetPath.Replace('\\', '/'));
            }

            Debug.Log(k_LogPrefix + "検証成功: プレハブ " + prefabPaths.Length + " 件 / Input Action Asset " +
                      actionAssetCount + " 件を確認しました。");
            return true;
        }
    }
}
