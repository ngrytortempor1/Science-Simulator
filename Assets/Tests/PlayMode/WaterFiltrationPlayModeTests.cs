using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Tests.PlayMode
{
    // The test asmdef cannot reference Assembly-CSharp. Use only its public members
    // through reflection; socket selection goes through the scene's real XRI manager.
    public class WaterFiltrationPlayModeTests
    {
        XRSocketInteractor cloth, gravel, sand;
        Component unit, inlet, beaker;

        [UnitySetUp]
        public IEnumerator LoadMainScene()
        {
            // The sample simulator overlay reads keyboard bindings during Start. Batch
            // players may have no keyboard. Keep the real scene's XRI manager and sockets.
            SceneManager.sceneLoaded += DisableSampleSimulator;
            try
            {
                SceneManager.LoadScene("PlanetSurvivalMain", LoadSceneMode.Single);
                yield return null;
            }
            finally
            {
                SceneManager.sceneLoaded -= DisableSampleSimulator;
            }
            yield return null;
            cloth = Find("Socket_Cloth").GetComponent<XRSocketInteractor>();
            gravel = Find("Socket_Gravel").GetComponent<XRSocketInteractor>();
            sand = Find("Socket_Sand").GetComponent<XRSocketInteractor>();
            Assert.NotNull(cloth);
            Assert.NotNull(gravel);
            Assert.NotNull(sand);
            unit = Script("FiltrationUnit", "FiltrationUnit");
            inlet = Script("WaterReceiver_Top", "WaterReceiver");
            beaker = Script("Beaker_Filtration", "WaterContainerState");
        }

        static void DisableSampleSimulator(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var simulator in root.GetComponentsInChildren<XRDeviceSimulator>(true))
                    simulator.gameObject.SetActive(false);
        }

        [UnityTest]
        public IEnumerator MainScene_RejectsWrongOrderAndIncompleteFilter()
        {
            Assert.Less(cloth.transform.position.y, gravel.transform.position.y);
            Assert.Less(gravel.transform.position.y, sand.transform.position.y);
            Assert.Greater(inlet.transform.position.y, sand.transform.position.y);
            Assert.IsNull(Read(cloth, "prerequisiteSocket"));
            Assert.AreSame(cloth, Read(gravel, "prerequisiteSocket"));
            Assert.AreSame(gravel, Read(sand, "prerequisiteSocket"));
            Assert.IsFalse(gravel.CanSelect(Item("Gravel")));
            Assert.IsFalse(sand.CanSelect(Item("Sand")));
            Assert.IsFalse(cloth.CanSelect(Item("Sand")));

            Insert(cloth, "Cloth");
            Assert.IsFalse(sand.CanSelect(Item("Sand")), "Old cloth -> sand order must fail.");
            Assert.IsFalse(gravel.CanSelect(Item("Sand")), "Wrong layer in the middle.");
            Insert(gravel, "Gravel");
            Assert.IsFalse((bool)Read(unit, "IsFilterReady"));
            Call(inlet, "ReceiveWater", 0.6f, 1f);
            yield return null;
            Assert.AreEqual(0f, (float)Read(beaker, "waterAmount"));
            Assert.IsFalse((bool)Read(unit, "IsFilterReady"));
        }

        [UnityTest]
        public IEnumerator MainScene_GuideTracksSocketsAndFilteredWaterReachesTargetOnce()
        {
            var mission = Script("MissionConsole", "MissionManager");
            var guide = Script("Guide", "GuideManager");
            Call(mission, "SelectMission", "water_purification");
            Call(mission, "ConfirmStartMission");
            AssertStep(mission, "gather_materials");
            AssertStep(guide, "M1_01");
            // This fixture begins after gathering. Do not advance any filtration steps manually.
            Call(mission, "AdvanceStep", "gather_materials");
            AssertStep(mission, "assemble_filter");
            AssertLayer(guide, "M1_02", "Cloth", "Item_Cloth", "布");
            Insert(cloth, "Cloth");
            AssertLayer(guide, "M1_03", "Gravel", "Item_Pebble", "小石");
            Insert(gravel, "Gravel");
            AssertLayer(guide, "M1_04", "Sand", "Item_Sand", "砂");
            Insert(sand, "Sand");
            yield return null;
            Assert.IsTrue((bool)Read(unit, "IsFilterReady"));
            AssertStep(mission, "pour_filter");
            AssertStep(guide, "M1_05");

            int reached = 0;
            var target = unit.GetType().GetEvent("OnFiltrationTargetReached");
            Assert.NotNull(target);
            Action count = () => reached++;
            target.AddEventHandler(unit, count);
            try
            {
                // Inject at the actual upper receiver, not directly into the beaker.
                Call(inlet, "ReceiveWater", 0.50f, 1f);
                Assert.AreEqual(0.475f, (float)Read(beaker, "waterAmount"), 0.0001f);
                Assert.AreEqual(0, reached);
                AssertStep(mission, "pour_filter");
                Call(inlet, "ReceiveWater", 0.10f, 1f);
                Assert.AreEqual(0.57f, (float)Read(beaker, "waterAmount"), 0.0001f);
                Assert.AreEqual(0.25f, (float)Read(beaker, "turbidity"), 0.0001f);
                Assert.AreEqual(1, reached);
                AssertStep(mission, "distill_water");
                AssertStep(guide, "M1_06");
                Call(inlet, "ReceiveWater", 0.05f, 1f);
                yield return null;
                Assert.AreEqual(1, reached);
            }
            finally
            {
                target.RemoveEventHandler(unit, count);
            }
        }

        [UnityTest]
        public IEnumerator MainScene_DirectWaterDoesNotCountAsFilteredWater()
        {
            var mission = Script("MissionConsole", "MissionManager");
            Call(mission, "SelectMission", "water_purification");
            Call(mission, "ConfirmStartMission");
            Call(mission, "AdvanceStep", "gather_materials");
            Call(beaker, "AddWater", 0.60f, 1f);
            yield return null;
            Insert(cloth, "Cloth");
            Insert(gravel, "Gravel");
            Insert(sand, "Sand");
            yield return null;
            AssertStep(mission, "pour_filter");
            Call(inlet, "ReceiveWater", 0.10f, 1f);
            AssertStep(mission, "pour_filter");
            // Clean water placed directly in the beaker must not count either.
            Call(beaker, "SetState", 0.45f, 0f);
            Call(inlet, "ReceiveWater", 0.10f, 1f);
            AssertStep(mission, "pour_filter");
            Call(beaker, "SetState", 0f, 0f);
            Call(inlet, "ReceiveWater", 0.50f, 1f);
            Call(beaker, "RemoveWater", 0.40f);
            Call(inlet, "ReceiveWater", 0.10f, 1f);
            AssertStep(mission, "pour_filter");
            Call(inlet, "ReceiveWater", 0.40f, 1f);
            AssertStep(mission, "distill_water");
        }

        [UnityTest]
        public IEnumerator MainScene_MirrorTaskIgnoresWaterEventsAndWaterGuide()
        {
            var mission = Script("MissionConsole", "MissionManager");
            var guide = Script("Guide", "GuideManager");
            Call(mission, "SelectMission", "impossible_s1-1");
            Call(mission, "ConfirmStartMission");
            AssertStep(mission, "impossible_prepare");
            Assert.IsNull(Read(guide, "CurrentStep"));
            Call(mission, "AdvanceStep", "gather_materials");
            Call(mission, "AdvanceStep", "impossible_record");
            yield return null;
            AssertStep(mission, "impossible_prepare");
            Call(mission, "AdvanceStep", "impossible_prepare");
            Call(mission, "AdvanceStep", "impossible_prepare");
            AssertStep(mission, "impossible_record");
            Call(mission, "AdvanceStep", "impossible_record");
            var stateType = Read(mission, "CurrentState").GetType();
            Call(mission, "TransitionTo", Enum.Parse(stateType, "Explanation"));
            Call(mission, "TransitionTo", Enum.Parse(stateType, "Completed"));
            // No water-specific M1_07 playback during unrelated completion.
            Assert.AreEqual("GuideToConsole", Read(guide, "CurrentState").ToString());
        }

        [UnityTest]
        public IEnumerator MainScene_GuideSkipsLayersInstalledBeforeGatheringEnds()
        {
            var mission = Script("MissionConsole", "MissionManager");
            var guide = Script("Guide", "GuideManager");
            Call(mission, "SelectMission", "water_purification");
            Call(mission, "ConfirmStartMission");
            Insert(cloth, "Cloth");
            Insert(gravel, "Gravel");
            yield return null;
            AssertStep(guide, "M1_01");
            // Stand in for picking up the last supplies after two trips to the bench.
            Call(mission, "AdvanceStep", "gather_materials");
            AssertStep(guide, "M1_04");
            Insert(sand, "Sand");
            yield return null;
            AssertStep(mission, "pour_filter");
            AssertStep(guide, "M1_05");
            Call(inlet, "ReceiveWater", 0.6f, 1f);
            AssertStep(mission, "distill_water");
            AssertStep(guide, "M1_06");
        }

        static void AssertLayer(Component guide, string id, string layer, string anchor, string label)
        {
            var step = AssertStep(guide, id);
            Assert.AreEqual(layer, Read(step, "completionLayer").ToString());
            CollectionAssert.Contains((string[])Read(step, "highlightTargetIds"), anchor);
            Assert.AreEqual(anchor, Read(Script("Filter" + layer, "GuideTargetAnchor"), "TargetId"));
            var lines = (Array)Read(step, "mainLines");
            Assert.Greater(lines.Length, 0);
            StringAssert.Contains(label, (string)Read(lines.GetValue(0), "text"));
        }

        static object AssertStep(Component owner, string expected)
        {
            var step = Read(owner, "CurrentStep");
            Assert.NotNull(step, expected);
            Assert.AreEqual(expected, Read(step, "stepId"));
            return step;
        }

        static IXRSelectInteractable Item(string layer)
        {
            var item = Find("Filter" + layer).GetComponent<XRGrabInteractable>();
            Assert.NotNull(item, layer);
            return item;
        }

        static void Insert(XRSocketInteractor socket, string layer)
        {
            var item = Item(layer);
            Assert.IsTrue(socket.CanSelect(item), layer);
            socket.interactionManager.SelectEnter((IXRSelectInteractor)socket, item);
            Assert.AreSame(item, socket.firstInteractableSelected, layer);
        }

        static GameObject Find(string name)
        {
            var go = GameObject.Find(name);
            Assert.NotNull(go, name);
            return go;
        }

        static Component Script(string name, string script)
        {
            var component = Find(name).GetComponent(script);
            Assert.NotNull(component, name + "." + script);
            return component;
        }

        static object Read(object target, string name)
        {
            var type = target.GetType();
            var field = type.GetField(name);
            if (field != null) return field.GetValue(target);
            var property = type.GetProperty(name);
            Assert.NotNull(property, type.Name + "." + name);
            return property.GetValue(target);
        }

        static void Call(object target, string name, params object[] args)
        {
            var method = target.GetType().GetMethod(name);
            Assert.NotNull(method, name);
            method.Invoke(target, args);
        }
    }
}
