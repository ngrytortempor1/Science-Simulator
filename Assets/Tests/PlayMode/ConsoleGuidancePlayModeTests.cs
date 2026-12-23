using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace PlanetSurvival.Tests.PlayMode
{
    // The game lives in Assembly-CSharp; the test asmdef cannot reference it directly.
    public class ConsoleGuidancePlayModeTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        Component guide;
        Component manager;
        Component waypoint;
        Camera eye;
        Vector3 console;

        static object Get(object obj, string name) => obj.GetType().GetProperty(name, Instance).GetValue(obj);
        static object Field(object obj, string name) => obj.GetType().GetField(name, Instance).GetValue(obj);
        static void Call(object obj, string name, params object[] args) =>
            obj.GetType().GetMethod(name, Instance).Invoke(obj, args);

        string State => Get(guide, "CurrentState").ToString();
        object Step => Get(guide, "CurrentStep");

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            SceneManager.sceneLoaded += OnSceneLoadedDisableSimulator;
            SceneManager.LoadScene("PlanetSurvivalMain", LoadSceneMode.Single);
            yield return null;
            var host = GameObject.Find("Services/Guide");
            Assert.That(host, Is.Not.Null);
            guide = host.GetComponent("GuideManager");
            waypoint = host.GetComponent("WaypointMarkerController");
            manager = GameObject.Find("MissionConsole").GetComponent("MissionManager");
            console = manager.transform.position;

            // Inject a disabled eye for deterministic distances without moving the XR rig.
            eye = new GameObject("Test eye").AddComponent<Camera>();
            eye.enabled = false;
            eye.transform.position = console + new Vector3(0f, 1.6f, -3f);
            guide.GetType().GetField("m_Camera", Instance).SetValue(guide, eye);
            Call(guide, "HideSubtitle");
            guide.GetType().GetField("m_AudioPlayer", Instance).SetValue(guide, null);
            Call(guide, "SetState", Enum.Parse(Get(guide, "CurrentState").GetType(), "Intro"), true);
            Call(guide, "BeginIntro");
        }

        [TearDown]
        public void TearDown()
        {
            SceneManager.sceneLoaded -= OnSceneLoadedDisableSimulator;
            if (eye != null) UnityEngine.Object.Destroy(eye.gameObject);
        }

        static void OnSceneLoadedDisableSimulator(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnSceneLoadedDisableSimulator;
            foreach (var simulator in UnityEngine.Object.FindObjectsByType<XRDeviceSimulator>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (simulator != null) simulator.gameObject.SetActive(false);
            }
        }

        [Test]
        public void StationaryPlayerGetsMarkerAndMovementHintWithoutSkippingWelcome()
        {
            Call(guide, "TickDistance");
            Assert.That(State, Is.EqualTo("Intro"));
            Call(guide, "TickLine", 60f);
            Assert.That(State, Is.EqualTo("GuideToConsole"));
            Assert.That(Field(Step, "stepId"), Is.EqualTo("INTRO_02"));
            Assert.That(Get(Get(waypoint, "Target"), "TargetId"), Is.EqualTo("Console"));

            Call(guide, "TickHints", 19f);
            Assert.That(Field(guide, "m_HintStage"), Is.EqualTo(0));
            Call(guide, "TickHints", 1f);
            Assert.That(Field(guide, "m_HintStage"), Is.EqualTo(1));
            var intro = Field(guide, "introSequence");
            string key = (bool)Field(guide, "m_XrActive") ? "HINT_MOVE_VR" : "HINT_MOVE_PC";
            var movement = intro.GetType().GetMethod("FindStep").Invoke(intro, new object[] { key });
            Assert.That(Field(guide, "m_HintLines"), Is.SameAs(Field(movement, "mainLines")));
        }

        [Test]
        public void ReEnablingTheGuideRestoresTheWelcomeAndTheWorldMarker()
        {
            Call(guide, "SetGuideEnabled", false);
            Call(guide, "SetGuideEnabled", true);
            Call(guide, "TickLine", 60f);
            Assert.That(State, Is.EqualTo("GuideToConsole"));
            Call(guide, "SetGuideEnabled", false);
            Assert.That(Get(waypoint, "Target"), Is.Null);
            Call(guide, "SetGuideEnabled", true);
            Assert.That(Get(Get(waypoint, "Target"), "TargetId"), Is.EqualTo("Console"));
        }

        [Test]
        public void SeatedAndStandingPlayersGetSelectionInsteadOfMovementAtSameDistance()
        {
            foreach (float height in new[] { 1f, 1.8f })
            {
                eye.transform.position = console + new Vector3(0f, height, -2.4f);
                Call(guide, "TickDistance");
                Assert.That(State, Is.EqualTo("GuideConsoleSelect"));
                Assert.That(Get(waypoint, "Target"), Is.Null);
                Assert.That(Field(Step, "stepId"), Is.EqualTo("INTRO_03"));
                Call(guide, "TickHints", 20f);
                Assert.That(Field(guide, "m_HintLines"), Is.SameAs(Field(Step, "mainLines")));

                eye.transform.position = console + new Vector3(0f, height, -4f);
                Call(guide, "TickDistance");
                Assert.That(State, Is.EqualTo("GuideConsoleSelect"), "Avoid flapping near the threshold.");
                eye.transform.position = console + new Vector3(0f, height, -5.1f);
                Call(guide, "TickDistance");
                Assert.That(State, Is.EqualTo("GuideToConsole"));
            }
        }

        [TestCase("gravity_experience")]
        [TestCase("do_not_mix")]
        public void OtherMissionsKeepTheirIdentityAndNeverCompleteWithWaterDialogue(string id)
        {
            Call(manager, "SelectMission", id);
            Call(manager, "ConfirmStartMission");
            eye.transform.position = console + Vector3.back * 6f;
            Call(guide, "TickDistance");
            Call(guide, "TickHints", 60f);
            Assert.That(State, Is.EqualTo("MissionGuiding"));
            Assert.That(Get(waypoint, "Target"), Is.Null);
            Assert.That(Field(guide, "m_HintLines"), Is.Null);

            var bridge = guide.GetComponent("MissionEventBridge");
            var completed = bridge.GetType().GetEvent("OnMissionStepCompleted");
            string reportedId = null;
            Action<string, string> capture = (mission, step) => reportedId = mission;
            completed.AddEventHandler(bridge, capture);
            try
            {
                Call(manager, "AdvanceStep", Field(Get(manager, "CurrentStep"), "stepId"));
                Assert.That(reportedId, Is.EqualTo(id));
            }
            finally
            {
                completed.RemoveEventHandler(bridge, capture);
            }

            eye.transform.position = console + Vector3.back;
            Call(guide, "HandleMissionCompleted", id);
            Assert.That(Field(guide, "m_CompleteLines"), Is.Null);
            Assert.That(Step, Is.Null, "Do not re-prompt for the water mission after another experiment.");
        }

        [Test]
        public void WaterStartsOncePerSelectionIncludingARestart()
        {
            var bridge = guide.GetComponent("MissionEventBridge");
            var started = bridge.GetType().GetEvent("OnMissionStarted");
            int starts = 0;
            Action<string> capture = id => { if (id == "water_purification") starts++; };
            started.AddEventHandler(bridge, capture);
            try
            {
                Call(manager, "SelectMission", "water_purification");
                Assert.That(starts, Is.EqualTo(1));
                Call(manager, "ConfirmStartMission");
                Call(manager, "AdvanceStep", "gather_materials");
                Assert.That(Field(Step, "stepId"), Is.EqualTo("M1_02"));

                Call(manager, "SelectMission", "water_purification");
                Assert.That(starts, Is.EqualTo(2));
                Assert.That(Field(Step, "stepId"), Is.EqualTo("M1_01"));
            }
            finally
            {
                started.RemoveEventHandler(bridge, capture);
            }
        }

        [Test]
        public void BottleCountsOnceAcrossBriefingAndDoesNotLeakIntoTheNextStepOrRetry()
        {
            var bridge = guide.GetComponent("MissionEventBridge");
            var progress = bridge.GetType().GetEvent("OnSubProgressChanged");
            int remaining = -1;
            Action<string, int, int> capture = (key, count, total) => { if (key == "gather") remaining = count; };

            void GrabBottle()
            {
                // The controller can advance to assembly before the bridge hears this same grab.
                Call(Field(bridge, "missionController"), "HandleMuddyBottleSelected", (object)null);
                Call(bridge, "HandleMuddyBottleSelected", (object)null);
            }

            progress.AddEventHandler(bridge, capture);
            try
            {
                Call(manager, "SelectMission", "water_purification");
                GrabBottle();
                GrabBottle();
                Call(manager, "ConfirmStartMission");
                Assert.That(remaining, Is.EqualTo(3));
                Assert.That(Field(guide, "m_ProgressText"), Is.EqualTo("あと3つ"));

                Call(manager, "ResetAll");
                Call(manager, "SelectMission", "water_purification");
                Call(manager, "ConfirmStartMission");
                Assert.That(remaining, Is.EqualTo(4));
                foreach (var layer in (Array)Field(bridge, "filterLayerItems"))
                    Call(layer, "HandleSelectEntered", (object)null);
                Assert.That(remaining, Is.EqualTo(1));
                GrabBottle();
                Assert.That(remaining, Is.EqualTo(0));
                Assert.That(Field(Step, "stepId"), Is.EqualTo("M1_02"));
                Assert.That(Field(guide, "m_ProgressText"), Is.Null);
            }
            finally
            {
                progress.RemoveEventHandler(bridge, capture);
            }
        }

        [Test]
        public void WaterStillHasItsOwnGuidanceAndCompletion()
        {
            Call(manager, "SelectMission", "water_purification");
            Call(manager, "ConfirmStartMission");
            Assert.That(Field(Step, "stepId"), Is.EqualTo("M1_01"));
            Call(guide, "HandleMissionCompleted", "water_purification");
            Assert.That(State, Is.EqualTo("MissionCompleted"));
            var water = Field(guide, "waterSequence");
            var finish = water.GetType().GetMethod("FindStep").Invoke(water, new object[] { "M1_07" });
            Assert.That(Field(guide, "m_CompleteLines"), Is.SameAs(Field(finish, "mainLines")));
        }
    }
}
