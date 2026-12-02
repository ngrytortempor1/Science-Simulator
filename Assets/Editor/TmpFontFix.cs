// TmpFontFix.cs
// 役割:
//   ランタイム UI（MissionConsoleUI）がフォント未指定で生成する TMP テキストは TMP_Settings の
//   デフォルト（LiberationSans SDF = ラテン文字のみ）を使うため日本語が □ に化ける。
//   本スクリプトは TMP Settings アセットへ日本語フォント（MPLUS1p-Regular / Bold の動的 SDF）を
//   デフォルト＋フォールバックとして書き込み、両アセットの atlasPopulationMode も Dynamic に揃える。
//   TMP_Settings のプロパティに public setter があるか不明なため、書き込みは必ず SerializedObject 経由。
// 実行方法: メニュー PlanetSurvival > Fix TMP Japanese Font / batchmode は
//           -executeMethod PlanetSurvival.EditorTools.TmpFontFix.ApplyAndSave（終了コード 成功 0 / 失敗 1）
// 本ファイルは Assets/Editor 配下のためビルド対象外。既存ファイル・シーンは変更しない。

using System;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace PlanetSurvival.EditorTools
{
    /// <summary>TMP Settings のデフォルト／フォールバックへ日本語フォントを設定する専用ツール。</summary>
    public static class TmpFontFix
    {
        const string k_LogPrefix = "[TmpFontFix] ";

        const string k_TmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        const string k_RegularFontAssetPath = "Assets/Art/Fonts/MPLUS1p-Regular SDF.asset";
        const string kBoldFontAssetPath = "Assets/Art/Fonts/MPLUS1p-Bold SDF.asset";

        // TMP_Settings のシリアライズ済みフィールド名
        const string k_DefaultFontAssetProperty = "m_defaultFontAsset";
        const string k_FallbackFontAssetsProperty = "m_fallbackFontAssets";

        /// <summary>
        /// TMP Settings へ日本語フォントを設定して保存する。
        /// 失敗時は原因をログしたうえで、batchmode なら Exit(1) で異常終了する。
        /// </summary>
        [MenuItem("PlanetSurvival/Fix TMP Japanese Font")]
        public static void ApplyAndSave()
        {
            Debug.Log(k_LogPrefix + "開始: TMP のデフォルトフォントを日本語フォントへ差し替えます。");

            bool succeeded;
            try
            {
                succeeded = Apply();
            }
            catch (Exception exception)
            {
                Debug.LogError(k_LogPrefix + "例外が発生したため失敗として扱います。" +
                               "\n--- Exception.ToString() ---\n" + exception.ToString());
                succeeded = false;
            }

            if (succeeded)
                Debug.Log(k_LogPrefix + "成功: TMP Settings を日本語フォントで保存しました。");
            else
                Debug.LogError(k_LogPrefix + "失敗: TMP Settings の設定を完了できませんでした。");

            if (Application.isBatchMode) EditorApplication.Exit(succeeded ? 0 : 1);
        }

        /// <summary>仕様 1〜5 を通しで実行する。失敗理由はその場で LogError して false を返す。</summary>
        static bool Apply()
        {
            // --- 1) 対象アセット 3 件の読み込み ---
            TMP_Settings settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(k_TmpSettingsPath);
            if (settings == null)
            {
                Debug.LogError(k_LogPrefix + "TMP Settings を読み込めませんでした: " + k_TmpSettingsPath);
                return false;
            }

            TMP_FontAsset regular = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(k_RegularFontAssetPath);
            if (regular == null)
            {
                Debug.LogError(k_LogPrefix + "Regular フォントアセットを読み込めませんでした: " + k_RegularFontAssetPath);
                return false;
            }

            TMP_FontAsset bold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(kBoldFontAssetPath);
            if (bold == null)
            {
                Debug.LogError(k_LogPrefix + "Bold フォントアセットを読み込めませんでした: " + kBoldFontAssetPath);
                return false;
            }

            Debug.Log(k_LogPrefix + "読み込み完了: settings='" + settings.name +
                      "' / regular='" + regular.name + "' / bold='" + bold.name + "'");

            // --- 2) 両フォントを動的アトラスへ揃える ---
            if (!EnsureDynamicPopulation(regular, "Regular")) return false;
            if (!EnsureDynamicPopulation(bold, "Bold")) return false;

            // --- 3) TMP Settings へ SerializedObject 経由で書き込む ---
            SerializedObject settingsObject = new SerializedObject(settings);

            SerializedProperty defaultFontAssetProperty = settingsObject.FindProperty(k_DefaultFontAssetProperty);
            if (defaultFontAssetProperty == null)
            {
                Debug.LogError(k_LogPrefix + "TMP Settings に " + k_DefaultFontAssetProperty +
                               " が見つかりません: " + k_TmpSettingsPath);
                return false;
            }

            SerializedProperty fallbackFontAssetsProperty = settingsObject.FindProperty(k_FallbackFontAssetsProperty);
            if (fallbackFontAssetsProperty == null || !fallbackFontAssetsProperty.isArray)
            {
                Debug.LogError(k_LogPrefix + "TMP Settings に配列 " + k_FallbackFontAssetsProperty +
                               " が見つかりません: " + k_TmpSettingsPath);
                return false;
            }

            defaultFontAssetProperty.objectReferenceValue = regular;

            // フォールバックは [Bold, Regular] の 2 件に置き換える（既存要素は捨てる）
            fallbackFontAssetsProperty.arraySize = 2;
            fallbackFontAssetsProperty.GetArrayElementAtIndex(0).objectReferenceValue = bold;
            fallbackFontAssetsProperty.GetArrayElementAtIndex(1).objectReferenceValue = regular;

            settingsObject.ApplyModifiedProperties();
            EditorUtility.SetDirty(settings);

            Debug.Log(k_LogPrefix + "TMP Settings を更新しました: default='" + regular.name +
                      "' / fallbacks=[0]='" + bold.name + "' [1]='" + regular.name + "'");

            // --- 4) 保存 ---
            AssetDatabase.SaveAssets();
            Debug.Log(k_LogPrefix + "AssetDatabase.SaveAssets() を実行しました。");

            // --- 5) 検証（TMP_Settings.instance を再取得して実際の設定値を読む） ---
            return Verify(regular);
        }

        /// <summary>atlasPopulationMode を Dynamic に揃える。変更前後の値をログに出し、結果を返す。</summary>
        static bool EnsureDynamicPopulation(TMP_FontAsset fontAsset, string label)
        {
            AtlasPopulationMode before = fontAsset.atlasPopulationMode;
            Debug.Log(k_LogPrefix + "[" + label + "] atlasPopulationMode 変更前 = " + before);

            if (before != AtlasPopulationMode.Dynamic)
            {
                fontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                EditorUtility.SetDirty(fontAsset);
            }

            AtlasPopulationMode after = fontAsset.atlasPopulationMode;
            Debug.Log(k_LogPrefix + "[" + label + "] atlasPopulationMode 変更後 = " + after);

            if (after != AtlasPopulationMode.Dynamic)
            {
                Debug.LogError(k_LogPrefix + "[" + label + "] atlasPopulationMode を Dynamic にできませんでした: " +
                               fontAsset.name);
                return false;
            }

            return true;
        }

        /// <summary>
        /// TMP_Settings.instance を再取得し、defaultFontAsset とフォールバックを検証・ログ出力する。
        /// 読み出しは（public setter の有無に依存しない）SerializedObject と公開 getter を使う。
        /// </summary>
        static bool Verify(TMP_FontAsset regular)
        {
            TMP_Settings refreshed = TMP_Settings.instance;
            if (refreshed == null)
            {
                Debug.LogError(k_LogPrefix + "検証失敗: TMP_Settings.instance を再取得できませんでした。");
                return false;
            }

            TMP_FontAsset defaultFontAsset = TMP_Settings.defaultFontAsset;
            Debug.Log(k_LogPrefix + "検証: TMP_Settings.instance = '" + refreshed.name +
                      "' / defaultFontAsset = '" + (defaultFontAsset == null ? "null" : defaultFontAsset.name) + "'");

            SerializedObject verifyObject = new SerializedObject(refreshed);
            SerializedProperty fallbacks = verifyObject.FindProperty(k_FallbackFontAssetsProperty);
            int fallbackCount = (fallbacks != null && fallbacks.isArray) ? fallbacks.arraySize : 0;

            Debug.Log(k_LogPrefix + "検証: fallbackFontAssets 件数 = " + fallbackCount + " 件");
            for (int i = 0; i < fallbackCount; i++)
            {
                TMP_FontAsset fallback = fallbacks.GetArrayElementAtIndex(i).objectReferenceValue as TMP_FontAsset;
                Debug.Log(k_LogPrefix + "検証: fallbackFontAssets[" + i + "] = '" +
                          (fallback == null ? "null" : fallback.name) + "'");
            }

            if (defaultFontAsset == null || defaultFontAsset.name != regular.name)
            {
                Debug.LogError(k_LogPrefix + "検証失敗: defaultFontAsset が Regular の名前ではありません。期待='" +
                               regular.name + "' / 実際='" +
                               (defaultFontAsset == null ? "null" : defaultFontAsset.name) + "'");
                return false;
            }

            Debug.Log(k_LogPrefix + "検証成功: defaultFontAsset = '" + regular.name + "'");
            return true;
        }
    }
}
