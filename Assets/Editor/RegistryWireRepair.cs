// ============================================================================
// RegistryWireRepair.cs
//
// 役割:
//   保存済みシーンを開き、MissionManager / MissionConsoleUI の
//   missionRegistry 参照（MissionRegistry.asset）が null のまま保存されて
//   いる問題を、通常のインスペクタ編集と同じ手順で修復し、再読込して検証する。
//
// 背景:
//   PlanetSurvivalSceneBuilder.BuildSceneCore は CreateMissionAssets() の
//   戻り値を SetObjectField で配線しているが、保存後のシーンヤムルでは
//   両コンポーネントとも missionRegistry: {fileID: 0} になっており、
//   実行時に "[MissionConsoleUI] MissionRegistry が未設定です" と警告され
//   ミッション一覧が生成されない。シーン内オブジェクト参照は正常に保存
//   されるため、アセット参照のみが落ちる現象への対処として、保存済み
//   シーンに対する事後修復パスを用意する。
//
// 実行方法（batchmode）:
//   Unity -batchmode -quit -projectPath <proj>
//         -executeMethod PlanetSurvival.EditorTools.RegistryWireRepair.Run
//         -logFile <log>
//
// ログ目印: [RegistryWireRepair]
// ============================================================================

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Core.UI;

namespace PlanetSurvival.EditorTools
{
    public static class RegistryWireRepair
    {
        const string k_LogPrefix = "[RegistryWireRepair] ";
        const string k_ScenePath = "Assets/Scenes/PlanetSurvivalMain.unity";
        const string k_RegistryPath = "Assets/ScriptableObjects/MissionRegistry.asset";

        public static void Run()
        {
            Debug.Log(k_LogPrefix + "開始: scene=" + k_ScenePath + " registry=" + k_RegistryPath);

            var registry = AssetDatabase.LoadAssetAtPath<MissionRegistry>(k_RegistryPath);
            if (registry == null)
            {
                Debug.LogError(k_LogPrefix + "失敗: MissionRegistry.asset を読み込めませんでした: " + k_RegistryPath);
                return;
            }

            // 実行時フォールバック用に Resources へコピーを用意する
            // （MissionManager / MissionConsoleUI が Resources.Load で読む）
            const string resourcesFolder = "Assets/Resources";
            const string resourcesPath = resourcesFolder + "/MissionRegistry.asset";
            if (!AssetDatabase.IsValidFolder(resourcesFolder))
                AssetDatabase.CreateFolder("Assets", "Resources");
            if (AssetDatabase.LoadAssetAtPath<MissionRegistry>(resourcesPath) == null)
            {
                bool copied = AssetDatabase.CopyAsset(k_RegistryPath, resourcesPath);
                Debug.Log(k_LogPrefix + "Resources へレジストリをコピーしました: result=" + copied);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
            else
            {
                Debug.Log(k_LogPrefix + "Resources のレジストリは既にあります。");
            }

            Debug.Log(k_LogPrefix + "レジストリ読み込み OK: name=" + registry.name +
                      " / missions=" + (registry.GetAllMissions() != null
                                            ? registry.GetAllMissions().Count.ToString()
                                            : "null"));

            Scene scene = EditorSceneManager.OpenScene(k_ScenePath, OpenSceneMode.Single);
            Debug.Log(k_LogPrefix + "シーン読込: path=" + scene.path + " / isLoaded=" + scene.isLoaded +
                      " / rootCount=" + scene.rootCount);

            var manager = Object.FindFirstObjectByType<MissionManager>();
            var consoleUi = Object.FindFirstObjectByType<MissionConsoleUI>();
            if (manager == null || consoleUi == null)
            {
                Debug.LogError(k_LogPrefix + "失敗: シーン内に MissionManager / MissionConsoleUI が見つかりません" +
                               " (manager=" + (manager != null) + " / consoleUi=" + (consoleUi != null) + ")");
                return;
            }

            Debug.Log(k_LogPrefix + "対象: manager scene=" + manager.gameObject.scene.path +
                      " / consoleUi scene=" + consoleUi.gameObject.scene.path);
            Debug.Log(k_LogPrefix + "設定前: MissionManager.missionRegistry=" + Describe(ReadRegistry(manager)) +
                      " / MissionConsoleUI.missionRegistry=" + Describe(ReadRegistry(consoleUi)));

            bool changed = false;
            changed |= SetRegistry(manager, "MissionManager", registry, true);
            changed |= SetRegistry(consoleUi, "MissionConsoleUI", registry, true);
            Debug.Log(k_LogPrefix + "設定直後: MissionManager.missionRegistry=" + Describe(ReadRegistry(manager)) +
                      " / MissionConsoleUI.missionRegistry=" + Describe(ReadRegistry(consoleUi)));

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                bool saved = EditorSceneManager.SaveScene(scene, k_ScenePath);
                Debug.Log(k_LogPrefix + "シーン保存: result=" + saved);
            }
            else
            {
                Debug.Log(k_LogPrefix + "変更なし（両方とも設定済みでした）");
            }

            // --- 検証: 開き直して参照が残っているか確認する ---
            EditorSceneManager.OpenScene(k_ScenePath, OpenSceneMode.Single);
            var manager2 = Object.FindFirstObjectByType<MissionManager>();
            var consoleUi2 = Object.FindFirstObjectByType<MissionConsoleUI>();
            bool okManager = ReadRegistry(manager2) == registry;
            bool okConsole = ReadRegistry(consoleUi2) == registry;
            Debug.Log(k_LogPrefix + "検証: MissionManager.missionRegistry=" + (okManager ? "OK" : "NG") +
                      " / MissionConsoleUI.missionRegistry=" + (okConsole ? "OK" : "NG"));

            if (okManager && okConsole)
                Debug.Log(k_LogPrefix + "成功: 両コンポーネントの missionRegistry 参照を確認しました。");
            else
                Debug.LogError(k_LogPrefix + "失敗: 再読込後も参照が保持されていません。");
        }

        static bool SetRegistry(Object target, string label, MissionRegistry registry, bool force)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty("missionRegistry");
            if (property == null)
            {
                Debug.LogError(k_LogPrefix + label + ": フィールド 'missionRegistry' が見つかりません。");
                return false;
            }

            if (!force && property.objectReferenceValue == registry)
            {
                Debug.Log(k_LogPrefix + label + ": 設定済みのため変更なし。");
                return false;
            }

            property.objectReferenceValue = registry;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
            Debug.Log(k_LogPrefix + label + ": missionRegistry を設定しました。");
            return true;
        }

        static string Describe(MissionRegistry value)
        {
            return value == null ? "null" : ("asset:" + value.name);
        }

        static MissionRegistry ReadRegistry(Object target)
        {
            if (target == null) return null;
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty("missionRegistry");
            if (property == null) return null;
            return property.objectReferenceValue as MissionRegistry;
        }
    }
}
