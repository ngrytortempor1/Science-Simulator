using UnityEditor;
using UnityEngine;

namespace Tide.Observations.Editor
{
    // Preview creates a temporary, self-removing rig in Play Mode only.
    // No scene save, project hooks, camera movement, lights or physics changes.
    static class TideSamples
    {
        const string Menu = "PlanetSurvival/TIDE/Preview three cues (Play Mode)";
        static GameObject sample;

        [MenuItem(Menu, true)]
        static bool CanPreview() => EditorApplication.isPlaying && !EditorApplication.isPaused && !sample;

        [MenuItem(Menu)]
        static void Preview()
        {
            string path = AssetDatabase.GUIDToAssetPath("9f5ed275dd2d5d268a07bb39c2daa63b");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Camera cam = Camera.main;
            if (!prefab || !prefab.GetComponent<ObservationCues>() || !cam)
            {
                Debug.LogWarning("TIDE: need the supplied prefab and an enabled MainCamera.");
                return;
            }
            Vector3 front = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (front.sqrMagnitude < .0001f) front = Vector3.forward;
            front.Normalize();
            Quaternion facing = Quaternion.LookRotation(-front, Vector3.up);
            Vector3 right = Vector3.Cross(Vector3.up, front);
            Vector3 basePos = cam.transform.position + front * 1.12f - .42f * Vector3.up;
            sample = Object.Instantiate(prefab);
            sample.name = "TIDE / temporary preview";
            var cues = sample.GetComponent<ObservationCues>();
            cues.ObserveWater(basePos - .44f * right, facing, .65f);
            cues.ShowDrop(basePos - .08f * right, facing, 1.47f, Mathf.Sqrt(2f * 1.85f / 1.62f));
            cues.ShowExtraction(basePos + .11f * right + .40f * Vector3.up, facing, 2f);
            Object.Destroy(sample, 2.3f);
        }
    }
}
