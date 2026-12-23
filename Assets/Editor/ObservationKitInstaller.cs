// Run only on a disposable project copy, before building. No scene-builder regeneration.
using System;
using System.Collections.Generic;
using System.IO;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using Tide.Observations;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PlanetSurvival.EditorTools
{
    public static class ObservationKitInstaller
    {
        const string ScenePath = "Assets/Scenes/PlanetSurvivalMain.unity";
        const string FieldPath = "Assets/SSBasalt/BasaltField.calderafield";
        const string RegistryPath = "Assets/Resources/MissionRegistry.asset";

        // CLI: -batchmode -executeMethod PlanetSurvival.EditorTools.ObservationKitInstaller.InstallInCopy
        //      -observationKitCopy -quit
        public static void InstallInCopy()
        {
            if (!Application.isBatchMode || Array.IndexOf(Environment.GetCommandLineArgs(), "-observationKitCopy") < 0)
                throw new InvalidOperationException("Use -batchmode -observationKitCopy in a disposable project copy.");

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (scene.path != ScenePath || !scene.isLoaded)
                throw new InvalidDataException("Expected the complete main scene.");
            ValidateMissions(scene);
            var field = AssetDatabase.LoadAssetAtPath<GameObject>(FieldPath);
            if (!field) throw new InvalidDataException("Caldera import missing: " + FieldPath);
            ValidateField(field);

            bool changed = false;
            if (!FieldIn(scene))
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(field, scene);
                if (!instance) throw new InvalidDataException("Failed to instantiate Caldera.");
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                instance.transform.localScale = Vector3.one;
                changed = true;
            }

            if (!Only<TideMissionBridge>(scene))
            {
                if (Only<ObservationCues>(scene))
                    throw new InvalidDataException("Existing TIDE cues have no bridge. Resolve the partial setup first.");
                TideMissionBridge.InstallInActiveScene();
                changed = true;
            }

            ValidateInstalled(scene);
            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new IOException("Could not save the verification scene.");
                // Immediately re-open the serialized scene to catch broken references.
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                ValidateInstalled(scene);
            }
            Debug.Log("[ObservationKit] Verified: 17 missions, Caldera, TIDE.");
        }

        static T Only<T>(Scene scene) where T : Component
        {
            T found = null;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var component in root.GetComponentsInChildren<T>(true))
            {
                if (found) throw new InvalidDataException("Duplicate component: " + typeof(T).Name);
                found = component;
            }
            return found;
        }

        static GameObject FieldIn(Scene scene)
        {
            GameObject field = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                bool isField = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root) == FieldPath;
                if (!isField && root.name != "BasaltField") continue;
                if (!isField || field) throw new InvalidDataException("Ambiguous or duplicate BasaltField.");
                field = root;
            }
            return field;
        }

        static void ValidateMissions(Scene scene)
        {
            var manager = Only<MissionManager>(scene);
            if (!manager) throw new InvalidDataException("MissionManager missing.");
            var registry = manager.Registry ? manager.Registry : AssetDatabase.LoadAssetAtPath<MissionRegistry>(RegistryPath);
            if (!registry) throw new InvalidDataException("Registry missing.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int added = 0;
            foreach (var mission in registry.GetPlayableMissions())
            {
                if (string.IsNullOrEmpty(mission.missionId) || !ids.Add(mission.missionId))
                    throw new InvalidDataException("Invalid or duplicate mission ID.");
                if (mission.missionId.StartsWith("impossible_", StringComparison.Ordinal)) added++;
            }
            if (ids.Count != 17 || added != 14 || !ids.Contains("water_purification") ||
                !ids.Contains("gravity_experience") || !ids.Contains("do_not_mix"))
                throw new InvalidDataException("Expected the original three and all 14 additional missions.");
        }

        static void ValidateField(GameObject field)
        {
            if (!field || !field.activeSelf || field.transform.position != Vector3.zero ||
                field.transform.rotation != Quaternion.identity || field.transform.localScale != Vector3.one)
                throw new InvalidDataException("Caldera requires an enabled root at the origin with unit scale.");
            var meshes = field.GetComponentsInChildren<MeshFilter>(true);
            if (meshes.Length != 14 || field.GetComponentsInChildren<Collider>(true).Length != 0)
                throw new InvalidDataException("Expected 14 decorative meshes and no added colliders.");
            int vertices = 0;
            long indices = 0;
            foreach (var filter in meshes)
            {
                var mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!mesh || !renderer || !renderer.sharedMaterial || !renderer.sharedMaterial.shader ||
                    ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader))
                    throw new InvalidDataException("Bad mesh or shader: " + filter.name);
                vertices += mesh.vertexCount;
                indices += mesh.GetIndexCount(0);
            }
            if (vertices != 37102 || indices != 23716 * 3)
                throw new InvalidDataException("Unexpected Caldera geometry.");
        }

        static void ValidateInstalled(Scene scene)
        {
            ValidateMissions(scene);
            ValidateField(FieldIn(scene));
            var bridge = Only<TideMissionBridge>(scene);
            var cues = Only<ObservationCues>(scene);
            if (!bridge || !cues || bridge.gameObject != cues.gameObject ||
                !bridge.enabled || !cues.enabled || !bridge.gameObject.activeInHierarchy)
                throw new InvalidDataException("TIDE readouts missing, inactive or disconnected.");
            var bindings = new SerializedObject(bridge);
            foreach (string key in new[] { "distiller", "beaker", "outlet", "drop", "chamber", "chamberFrame", "missions" })
            {
                var target = bindings.FindProperty(key)?.objectReferenceValue as Component;
                if (!target || target.gameObject.scene != scene)
                    throw new InvalidDataException("TIDE scene reference missing: " + key);
            }
            var assets = new SerializedObject(cues);
            var shader = assets.FindProperty("ink")?.objectReferenceValue as Shader;
            var atlas = assets.FindProperty("atlas")?.objectReferenceValue as TextAsset;
            if (!shader || ShaderUtil.ShaderHasError(shader) || !atlas || string.IsNullOrEmpty(atlas.text))
                throw new InvalidDataException("TIDE shader or atlas missing or invalid.");
        }
    }
}
