// Optional for ngrytortempor1/Science-Simulator v0.1.1. Copy into Assets/TideObservations/Runtime.
// No script execution on import. The install action only creates a new, undoable scene object.
using PlanetSurvival.Core.Interaction;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Missions.Chemical;
using PlanetSurvival.Missions.Gravity;
using PlanetSurvival.Missions.WaterPurification;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.SceneManagement;
#endif

namespace Tide.Observations
{
    [DisallowMultipleComponent, RequireComponent(typeof(ObservationCues))]
    [DefaultExecutionOrder(50)]
    public sealed class TideMissionBridge : MonoBehaviour
    {
        [SerializeField] DistillationUnit distiller;
        [SerializeField] WaterContainerState beaker;
        [SerializeField] Transform outlet;
        [SerializeField] DropExperimentStation drop;
        [SerializeField] DraftChamberController chamber;
        [SerializeField] Transform chamberFrame;
        [SerializeField] MissionManager missions;

        [Tooltip("Release centre to gate top minus sphere radius. Set 0 to hide the ideal reference.")]
        [SerializeField, Min(0f)] float referenceMetres = 1.85f;

        [Header("Metres in the corresponding station's local space")]
        [SerializeField] Vector3 outletToPad = new Vector3(0f, -.144f, 0f);
        [SerializeField] Vector3 sensorToPlate = new Vector3(0f, -.024f, 0f);
        [SerializeField] Vector3 shutterCenter = new Vector3(0f, .275f, .320f);

        ObservationCues cues;
        float previousWater;
        bool wasDistilling, checkingExhaust;

        void OnEnable()
        {
            cues = GetComponent<ObservationCues>();
            previousWater = beaker ? beaker.waterAmount : 0f;
            wasDistilling = distiller && distiller.IsDistilling;
            if (drop) drop.OnDropMeasured += Measured;
            if (chamber) chamber.OnExhaustStarted += Started;
            if (missions) missions.OnSessionReset += ResetReadings;
        }

        void OnDisable()
        {
            if (drop) drop.OnDropMeasured -= Measured;
            if (chamber) chamber.OnExhaustStarted -= Started;
            if (missions) missions.OnSessionReset -= ResetReadings;
            ResetReadings();
        }

        void ResetReadings()
        {
            if (cues) cues.ClearAll();
            wasDistilling = checkingExhaust = false;
            previousWater = beaker ? beaker.waterAmount : 0f;
        }

        void LateUpdate()
        {
            if (!cues) return;
            // StartCoroutine invokes OnExhaustStarted before m_ExhaustRoutine is assigned.
            // Check the public state here, not in the start callback.
            if (checkingExhaust && (!chamber || !chamber.isActiveAndEnabled || !chamber.IsExhausting))
            {
                cues.StopExtraction();
                checkingExhaust = false;
            }
            if (!distiller || !beaker || !outlet) return;
            bool heating = distiller.isActiveAndEnabled && distiller.IsDistilling;
            float amount = beaker.waterAmount;
            if (heating || wasDistilling)
            {
                Vector3 center = outlet.TransformPoint(outletToPad);
                Vector3 delta = beaker.transform.position - center;
                // A moved or missing beaker should not leave a misleading fill readout.
                if (!beaker.gameObject.activeInHierarchy || delta.sqrMagnitude > .075f * .075f)
                    cues.StopWater();
                else if (amount > previousWater + .000001f)
                    cues.ObserveWater(center, outlet.rotation, amount);
            }
            wasDistilling = heating;
            previousWater = amount;
        }

        void Measured(GravityType type, float seconds)
        {
            if (!cues || !drop) return;
            float g = GravityPresets.GetAcceleration(type);
            float ideal = g > 0f && referenceMetres > 0f ? Mathf.Sqrt(2f * referenceMetres / g) : -1f;
            cues.ShowDrop(drop.transform.TransformPoint(sensorToPlate), drop.transform.rotation, seconds, ideal);
        }

        void Started(float seconds)
        {
            if (!cues || !chamberFrame) return;
            checkingExhaust = true;
            cues.ShowExtraction(chamberFrame.TransformPoint(shutterCenter), chamberFrame.rotation, seconds);
        }

#if UNITY_EDITOR
        const string InstallMenu = "PlanetSurvival/TIDE/Install mission readouts in active scene";

        [MenuItem(InstallMenu, true)]
        static bool CanInstall() => !EditorApplication.isPlayingOrWillChangePlaymode &&
            UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage() == null;

        [MenuItem(InstallMenu)]
        public static void InstallInActiveScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded) return;
            if (First<TideMissionBridge>(scene))
            {
                Debug.LogWarning("TIDE: a mission bridge already exists in this scene. No changes made.");
                return;
            }

            var water = First<DistillationUnit>(scene);
            var sensor = First<DropExperimentStation>(scene);
            var chamber = First<DraftChamberController>(scene);
            var manager = First<MissionManager>(scene);
            var frame = chamber ? chamber.transform.Find("ChemicalWorkbench/DraftChamber") : null;
            Transform outlet = null;
            WaterContainerState beaker = null;
            if (water)
            {
                // Read the builder's serialized references; do not touch the source component.
                var source = new SerializedObject(water);
                outlet = source.FindProperty("condenserOutlet")?.objectReferenceValue as Transform;
                beaker = source.FindProperty("distillateBeaker")?.objectReferenceValue as WaterContainerState;
            }

            string path = AssetDatabase.GUIDToAssetPath("9f5ed275dd2d5d268a07bb39c2daa63b");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab || !prefab.GetComponent<ObservationCues>() || !water || !beaker ||
                !outlet || !sensor || !chamber || !frame || !manager)
            {
                Debug.LogWarning("TIDE: missing prefab or mission references. Open a copy of the complete v0.1.1 scene. No changes made.");
                return;
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Install TIDE readouts");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(instance, "Create observation cues");
            var bridge = Undo.AddComponent<TideMissionBridge>(instance);
            Undo.RecordObject(bridge, "Connect existing mission references");
            bridge.distiller = water;
            bridge.outlet = outlet;
            bridge.beaker = beaker;
            bridge.drop = sensor;
            bridge.chamber = chamber;
            bridge.chamberFrame = frame;
            bridge.missions = manager;
            EditorUtility.SetDirty(bridge);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(group);
            if (!Application.isBatchMode) Selection.activeGameObject = instance;
            Debug.Log("TIDE: created one readout rig. Review its references before saving your copy.", instance);
        }

        static T First<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var component = root.GetComponentInChildren<T>(true);
                if (component) return component;
            }
            return null;
        }
#endif
    }
}
