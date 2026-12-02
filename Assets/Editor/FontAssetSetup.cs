// -----------------------------------------------------------------------------
// FontAssetSetup.cs  (W3a / FIX4)
//
// 役割:
//   日本語 TMP フォントアセット（MPLUS1p-Regular / MPLUS1p-Bold の動的 SDF アセット）を、
//   TMP_FontAsset.CreateFontAsset(Font) の基本オーバーロードを「直接」呼んで生成・保存する。
//   PlanetSurvivalSceneBuilder 側の reflection 経由の生成が TargetInvocationException で
//   内側の原因を隠してしまうため、切り分け用に reflection を一切使わない最小スクリプトとして分離したもの。
//   失敗の原因を隠さないこと（例外は Exception.ToString() 全文を Debug.LogError で出す）を優先する。
//
// 実行方法（batchmode）:
//   Unity -batchmode -nographics -quit -projectPath <ProjectPath>
//         -executeMethod PlanetSurvival.EditorTools.FontAssetSetup.CreateAndSave
//         -logFile font_setup.log
//
// 出力:
//   Assets/Art/Fonts/MPLUS1p-Regular SDF.asset
//   Assets/Art/Fonts/MPLUS1p-Bold SDF.asset
//
// 終了コード: 成功 0 / 失敗 1（EditorApplication.Exit）
// 本ファイルは Assets/Editor 配下のためビルド対象外。他ファイルの生成・変更は行わない。
// -----------------------------------------------------------------------------

using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace PlanetSurvival.EditorTools
{
    /// <summary>
    /// 日本語フォント（ttf）から TMP の動的 SDF フォントアセットを生成・保存する専用セットアップ。
    /// reflection を使わず TMP の公開 API を直接呼ぶため、失敗時は原因の例外がそのまま出る。
    /// </summary>
    public static class FontAssetSetup
    {
        // =====================================================================
        // 定数
        // =====================================================================

        const string k_LogPrefix = "[FontAssetSetup] ";
        const string k_FontFolder = "Assets/Art/Fonts";

        const string k_RegularFontPath = k_FontFolder + "/MPLUS1p-Regular.ttf";
        const string k_RegularFontAssetPath = k_FontFolder + "/MPLUS1p-Regular SDF.asset";

        const string kBoldFontPath = k_FontFolder + "/MPLUS1p-Bold.ttf";
        const string kBoldFontAssetPath = k_FontFolder + "/MPLUS1p-Bold SDF.asset";

        // =====================================================================
        // エントリポイント（batchmode の -executeMethod から呼ぶ）
        // =====================================================================

        /// <summary>
        /// MPLUS1p-Regular / MPLUS1p-Bold から TMP フォントアセットを生成して保存する。
        /// 失敗時は原因を明示ログしたうえで EditorApplication.Exit(1) で異常終了する。
        /// </summary>
        public static void CreateAndSave()
        {
            Debug.Log(k_LogPrefix + "開始: TMP フォントアセット生成" +
                      "（reflection 不使用 / TMP_FontAsset.CreateFontAsset(Font) を直接呼び出す）");

            if (!EnsureFolder(k_FontFolder))
            {
                Debug.LogError(k_LogPrefix + "保存先フォルダを用意できませんでした: " + k_FontFolder);
                EditorApplication.Exit(1);
                return;
            }

            Debug.Log(k_LogPrefix + "--- 1 件目（Regular）---");
            if (!CreateFontAssetFile(k_RegularFontPath, k_RegularFontAssetPath))
            {
                Debug.LogError(k_LogPrefix + "Regular のフォントアセット生成に失敗したため終了します: " +
                                k_RegularFontPath);
                EditorApplication.Exit(1);
                return;
            }

            Debug.Log(k_LogPrefix + "--- 2 件目（Bold）---");
            if (!CreateFontAssetFile(kBoldFontPath, kBoldFontAssetPath))
            {
                Debug.LogError(k_LogPrefix + "Bold のフォントアセット生成に失敗したため終了します: " + kBoldFontPath);
                EditorApplication.Exit(1);
                return;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(k_LogPrefix + "成功: フォントアセット 2 件を生成・保存しました。" +
                      "（" + k_RegularFontAssetPath + " / " + kBoldFontAssetPath + "）");
            EditorApplication.Exit(0);
        }

        // =====================================================================
        // 1 件分の生成処理
        // =====================================================================

        /// <summary>
        /// ttf を読み込み、CreateFontAsset を直接呼んで動的フォントアセットとして保存する。
        /// 失敗時は理由を（例外なら ToString() 全文で）ログして false を返す。Exit はしない。
        /// </summary>
        static bool CreateFontAssetFile(string fontPath, string fontAssetPath)
        {
            string label = Path.GetFileNameWithoutExtension(fontPath);

            // --- 1/5 フォント読み込み ---
            Debug.Log(k_LogPrefix + "[" + label + "] 1/5 フォントを読み込みます: " + fontPath);

            Font font = null;
            try
            {
                font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            }
            catch (Exception exception)
            {
                Debug.LogError(k_LogPrefix + "[" + label + "] フォントの読み込みで例外が発生しました: " + fontPath +
                               "\n--- Exception.ToString() ---\n" + exception.ToString());
                return false;
            }

            if (font == null)
            {
                Debug.LogError(k_LogPrefix + "[" + label + "] フォントが null です" +
                               "（AssetDatabase.LoadAssetAtPath<Font> が null を返しました）: " + fontPath);
                return false;
            }

            Debug.Log(k_LogPrefix + "[" + label + "] フォントを読み込みました: name='" + font.name +
                      "' / type=" + font.GetType().FullName);

            // --- 2/5 CreateFontAsset を直接呼ぶ（reflection 不使用） ---
            Debug.Log(k_LogPrefix + "[" + label + "] 2/5 TMP_FontAsset.CreateFontAsset(Font font) を呼び出します" +
                      "（基本オーバーロード / TMPro の現行 API）");

            TMP_FontAsset fontAsset = null;
            try
            {
                fontAsset = TMP_FontAsset.CreateFontAsset(font);
            }
            catch (Exception exception)
            {
                Debug.LogError(k_LogPrefix + "[" + label + "] TMP_FontAsset.CreateFontAsset(font) で例外が発生しました: " +
                               fontPath + "\n--- Exception.ToString() ---\n" + exception.ToString());
                return false;
            }

            if (fontAsset == null)
            {
                Debug.LogError(k_LogPrefix + "[" + label + "] TMP_FontAsset.CreateFontAsset(font) が null を返しました: " +
                               fontPath);
                return false;
            }

            Debug.Log(k_LogPrefix + "[" + label + "] CreateFontAsset がフォントアセットを返しました: name='" +
                      fontAsset.name + "'");

            // --- 3/5 動的アトラスへ設定 ---
            fontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            // 日本語グリフは 1024 のアトラス 1 枚に収まらないため、追加アトラスを許可する
            fontAsset.isMultiAtlasTexturesEnabled = true;

            Debug.Log(k_LogPrefix + "[" + label + "] 3/5 atlasPopulationMode = " + fontAsset.atlasPopulationMode +
                      " / isMultiAtlasTexturesEnabled = " + fontAsset.isMultiAtlasTexturesEnabled);

            // --- 4/5 アセット名を決める（保存ファイル名と一致させる） ---
            fontAsset.name = Path.GetFileNameWithoutExtension(fontAssetPath);

            // --- 5/5 保存 ---
            return SaveFontAsset(fontAsset, fontAssetPath, label);
        }

        // =====================================================================
        // 保存処理
        // =====================================================================

        /// <summary>
        /// 生成したフォントアセットを AssetDatabase.CreateAsset で保存する。
        /// アトラステクスチャとマテリアルは TMP 標準どおりサブアセットとして同梱する
        /// （同梱しないと再読み込み時にアトラスが失われ、グリフが描画されない）。
        /// </summary>
        static bool SaveFontAsset(TMP_FontAsset fontAsset, string assetPath, string label)
        {
            Debug.Log(k_LogPrefix + "[" + label + "] 4/5 アセットとして保存します: " + assetPath);

            try
            {
                TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
                if (existing != null)
                {
                    Debug.Log(k_LogPrefix + "[" + label + "] 既存アセットがあるため削除して作り直します: " + assetPath);
                    if (!AssetDatabase.DeleteAsset(assetPath))
                    {
                        Debug.LogError(k_LogPrefix + "[" + label + "] 既存アセットを削除できませんでした: " + assetPath);
                        return false;
                    }
                }

                Texture2D[] atlasTextures = fontAsset.atlasTextures;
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
                Debug.Log(k_LogPrefix + "[" + label + "] AssetDatabase.CreateAsset 完了: " + assetPath);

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
                AssetDatabase.Refresh();

                TMP_FontAsset saved = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
                if (saved == null)
                {
                    Debug.LogError(k_LogPrefix + "[" + label + "] 保存したアセットを読み戻せませんでした: " + assetPath);
                    return false;
                }

                Debug.Log(k_LogPrefix + "[" + label + "] 5/5 保存を確認しました: " + assetPath +
                          " / atlasPopulationMode = " + saved.atlasPopulationMode +
                          " / atlasTextures = " + (saved.atlasTextures == null ? 0 : saved.atlasTextures.Length) +
                          " / material = " + (saved.material == null ? "null" : saved.material.name));
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError(k_LogPrefix + "[" + label + "] フォントアセットの保存で例外が発生しました: " + assetPath +
                               "\n--- Exception.ToString() ---\n" + exception.ToString());
                return false;
            }
        }

        // =====================================================================
        // フォルダ
        // =====================================================================

        /// <summary>保存先フォルダが無ければ作る（プロジェクトに既にある場合は何もしない）。</summary>
        static bool EnsureFolder(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath)) return false;
            if (AssetDatabase.IsValidFolder(folderPath)) return true;

            string parent = Path.GetDirectoryName(folderPath);
            string leaf = Path.GetFileName(folderPath);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return false;

            parent = parent.Replace('\\', '/');

            if (!AssetDatabase.IsValidFolder(parent) && !EnsureFolder(parent)) return false;

            AssetDatabase.CreateFolder(parent, leaf);
            Debug.Log(k_LogPrefix + "フォルダを作成しました: " + folderPath);
            return AssetDatabase.IsValidFolder(folderPath);
        }
    }
}
