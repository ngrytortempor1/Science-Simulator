using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Tests.PlayMode
{
    // アプリ側は Assembly-CSharp。テスト asmdef からは実シーン上のコンポーネント名で解決する。
    public class GravityLabPlayModeTests
    {
        Component m_Manager;
        Component m_Console;
        Component m_Gravity;
        Component m_Drop;
        Component m_Swing;
        int m_CaptureFramerate;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            m_CaptureFramerate = Time.captureFramerate;
            Time.captureFramerate = 30;
            SceneManager.sceneLoaded += OnSceneLoadedDisableSimulator;
            SceneManager.LoadScene("PlanetSurvivalMain", LoadSceneMode.Single);
            yield return null;
            yield return null;
            m_Manager = ComponentAt("MissionConsole", "MissionManager");
            m_Console = ComponentAt("MissionConsole", "MissionConsoleUI");
            m_Gravity = ComponentAt("GravityStation", "GravityMissionController");
            m_Drop = ComponentAt("DropLandingSensor", "DropExperimentStation");
            m_Swing = ComponentAt("DropLandingSensor", "PendulumExperimentStation");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureFramerate = m_CaptureFramerate;
            SceneManager.sceneLoaded -= OnSceneLoadedDisableSimulator;
            if (m_Manager != null) Call(m_Manager, "ResetAll");
            yield return null;
        }

        static void OnSceneLoadedDisableSimulator(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnSceneLoadedDisableSimulator;
            foreach (var simulator in Object.FindObjectsByType<XRDeviceSimulator>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (simulator != null) simulator.gameObject.SetActive(false);
            }
        }

        [UnityTest]
        public IEnumerator MainScene_OtherMissionsAndWrongInstrumentsCannotEarnCredit()
        {
            Begin("water_purification");
            AttachWeight();
            yield return null;
            yield return null;
            Call(m_Manager, "AdvanceStep", "gather_gravity_tools");
            Press("Btn_Drop");
            Assert.AreEqual("Gathering", State());
            Assert.IsFalse(Get<bool>(m_Drop, "IsMeasuring"));

            Begin("gravity_experience");
            yield return null;
            var socket = GameObject.Find("PendulumWeightSocket").GetComponent<XRSocketInteractor>();
            var iron = GameObject.Find("DropBall_Iron").GetComponent<XRGrabInteractable>();
            var dropSocket = GameObject.Find("DropSocket").GetComponent<XRSocketInteractor>();
            Assert.IsTrue(dropSocket.IsSelecting(iron));
            // 既に選択されたものは無条件で拒否されるため、空いている器具同士でフィルターを調べる。
            dropSocket.interactionManager.SelectExit((IXRSelectInteractor)dropSocket, iron);
            Assert.IsFalse(iron.isSelected);
            Assert.IsFalse(socket.interactionManager.IsSelectPossible(socket, iron));
            Assert.IsTrue(dropSocket.interactionManager.IsSelectPossible(dropSocket, iron));
            dropSocket.interactionManager.SelectEnter((IXRSelectInteractor)dropSocket, iron);
            var tray = GameObject.Find("ThrowBallTraySocket").GetComponent<BoxCollider>();
            var moon = GameObject.Find("Btn_Gravity_Moon").GetComponent<BoxCollider>();
            Assert.IsFalse(tray.bounds.Intersects(moon.bounds), "トレイで月ボタンを覆わない");
            Assert.That(Get<float>(m_Drop, "MeasurementDistance"), Is.EqualTo(1.85f).Within(0.001f));
            Assert.AreEqual("Gathering", State());
            AttachWeight();
            yield return null;
            yield return null;
            Assert.AreEqual("Experimenting", State());
            Press("Btn_SwingStart");
            Press("Btn_Drop");
            yield return null;
            Assert.IsTrue(Get<bool>(m_Swing, "IsMeasuring"));
            Assert.IsTrue(Get<bool>(m_Drop, "IsMeasuring"));
            Press("Btn_Gravity_Moon");
            Press("Btn_Gravity_Earth");
            yield return null;
            yield return null;
            Assert.IsFalse(Get<bool>(m_Swing, "IsMeasuring"));
            Assert.IsFalse(Get<bool>(m_Drop, "IsMeasuring"));
            StringAssert.Contains("未記録", TextAt("GravityStation/GravityNotebook/Status"));
            Assert.AreEqual("未測定", TextAt("GravityStation/GravityNotebook/Drop0"));
            Assert.AreEqual("未測定", TextAt("GravityStation/GravityNotebook/Swing0"));
            Assert.IsTrue(Get<bool>(m_Drop, "HasBallSocketed"));

            yield return new WaitForSeconds(0.2f);
            Press("Btn_SwingStart");
            yield return new WaitForSeconds(0.2f);
            var weight = GameObject.Find("PendulumWeight").GetComponent<XRGrabInteractable>();
            socket.interactionManager.SelectExit((IXRSelectInteractor)socket, weight);
            yield return null;
            Assert.IsFalse(Get<bool>(m_Swing, "IsMeasuring"));
            Assert.AreEqual("未測定", TextAt("GravityStation/GravityNotebook/Swing0"));
        }

        [UnityTest]
        public IEnumerator MainScene_EarlyHitThenTwoRealDropsAndSwingsFinishOnce()
        {
            Begin("gravity_experience");
            AttachWeight();
            yield return null;
            yield return null;
            Assert.AreEqual("Experimenting", State());
            Call(m_Manager, "AdvanceStep", "throw_test");
            Assert.AreEqual(1, Get<int>(m_Manager, "CurrentStepIndex"));
            Press("Btn_Gravity_Mars");
            // 本物のトリガーを通す。腕の投げ方やヘッドセットの追跡は別途手動確認する。
            var socket = GameObject.Find("ThrowBallTraySocket").GetComponent<XRSocketInteractor>();
            var ball = GameObject.Find("ThrowBall").GetComponent<XRGrabInteractable>();
            Assert.IsTrue(socket.IsSelecting(ball));
            socket.interactionManager.SelectExit((IXRSelectInteractor)socket, ball);
            ball.GetComponent<Rigidbody>().position = GameObject.Find("TargetRing").transform.position;
            yield return new WaitForSeconds(0.15f);
            Assert.IsTrue(Get<bool>(m_Gravity, "IsThrowTestCleared"));
            Assert.AreEqual(1, Get<int>(m_Manager, "CurrentStepIndex"));

            Press("Btn_Gravity_Earth");
            Press("Btn_Drop");
            Press("Btn_SwingStart");
            yield return new WaitForSeconds(1f);
            const string gate = "GravityStation/FallScale/PendulumGate/";
            StringAssert.Contains("開始", TextAt(gate + "Pass"));
            yield return new WaitForSeconds(1f);
            StringAssert.Contains("半分", TextAt(gate + "Pass"));
            CheckReading(TextAt(gate + "Time").Split(' ')[0], 1.02, 0.06, "half");
            yield return new WaitForSeconds(1f);
            StringAssert.Contains("1 往復", TextAt(gate + "Pass"));
            Assert.IsTrue(Get<bool>(m_Drop, "HasBallSocketed"));
            Assert.IsTrue(Get<bool>(m_Swing, "HasWeightSocketed"));
            CheckTime("Drop0", 0.614, 0.05);
            CheckTime("Swing0", 2.041, 0.07);
            Press("Btn_Drop");
            yield return new WaitForSeconds(2.6f);
            Assert.IsFalse(Get<bool>(m_Gravity, "IsDropTestCleared"));
            StringAssert.Contains("2回", TextAt("GravityStation/GravityNotebook/Drop0Delta"));

            Press("Btn_Gravity_Moon");
            Press("Btn_SwingStart");
            yield return new WaitForSeconds(7f);
            CheckTime("Swing2", 5.022, 0.10);
            Assert.AreEqual(1, Get<int>(m_Manager, "CurrentStepIndex"));
            Press("Btn_Drop");
            yield return new WaitForSeconds(2f);
            CheckTime("Drop2", 1.511, 0.05);
            Assert.AreEqual("Result", State());
            StringAssert.Contains("重力", TextAt("MissionConsole/ConsoleUIRoot/DetailsTitle"));
            StringAssert.Contains("未測定", TextAt("MissionConsole/ConsoleUIRoot/DetailsBody"));
            Call(m_Console, "InvokePrimaryButton");
            StringAssert.Contains("月は地球の", TextAt("MissionConsole/ConsoleUIRoot/DetailsBody"));
            Call(m_Console, "InvokePrimaryButton");
            Assert.AreEqual("Completed", State());
            Call(m_Console, "InvokePrimaryButton");
            yield return null;
            Assert.AreEqual("Idle", State());
            Assert.IsFalse(Get<bool>(m_Gravity, "IsDropTestCleared"));
            Assert.IsFalse(Get<bool>(m_Gravity, "IsPendulumTestCleared"));
            Assert.IsFalse(Get<bool>(m_Gravity, "IsThrowTestCleared"));
        }

        void Begin(string mission)
        {
            Call(m_Manager, "SelectMission", mission);
            Call(m_Console, "InvokePrimaryButton");
        }

        static void AttachWeight()
        {
            var socket = GameObject.Find("PendulumWeightSocket").GetComponent<XRSocketInteractor>();
            var weight = GameObject.Find("PendulumWeight").GetComponent<XRGrabInteractable>();
            socket.interactionManager.SelectEnter((IXRSelectInteractor)socket, weight);
            Assert.IsTrue(socket.IsSelecting(weight));
        }

        static void Press(string name)
        {
            var button = ComponentAt(name, "PressableVRButton");
            button.GetType().GetField("lastPressTime", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(button, -1000f);
            button.GetType().GetMethod("Press", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(button, null);
        }

        static void CheckTime(string cell, double seconds, double tolerance)
        {
            string text = TextAt("GravityStation/GravityNotebook/" + cell);
            string[] values = text.Split('/');
            Assert.AreEqual(2, values.Length, text);
            CheckReading(values[0], seconds, tolerance, cell);
        }

        static void CheckReading(string value, double seconds, double tolerance, string cell)
        {
            Assert.That(double.Parse(value, System.Globalization.CultureInfo.InvariantCulture),
                Is.EqualTo(seconds).Within(tolerance), cell);
        }

        static string TextAt(string path) => Get<string>(ComponentAt(path, "TextMeshProUGUI"), "text");
        string State() => Get<object>(m_Manager, "CurrentState").ToString();

        static Component ComponentAt(string name, string component)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, name);
            var value = go.GetComponent(component);
            Assert.IsNotNull(value, component);
            return value;
        }

        static T Get<T>(Component value, string property) =>
            (T)value.GetType().GetProperty(property).GetValue(value);

        static void Call(Component value, string method, params object[] args) =>
            value.GetType().GetMethod(method).Invoke(value, args);
    }
}
