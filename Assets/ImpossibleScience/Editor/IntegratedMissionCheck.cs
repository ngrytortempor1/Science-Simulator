using System;
using PlanetSurvival.Core.Data;
using PlanetSurvival.Core.Mission;
using PlanetSurvival.Core.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace PlanetSurvival.ImpossibleScience.Editor
{
    public static class IntegratedMissionCheck
    {
        [MenuItem("PlanetSurvival/Impossible Science/Verify in main scene (Play Mode)")]
        public static void Verify()
        {
            if (!Application.isPlaying)
                throw new InvalidOperationException("検証用コピーで PlanetSurvivalMain の Play を開始してください。");
            var manager = UnityEngine.Object.FindFirstObjectByType<MissionManager>();
            var ui = UnityEngine.Object.FindFirstObjectByType<MissionConsoleUI>();
            if (!manager || !ui || manager.Registry == null)
                throw new InvalidOperationException("拠点コンソールまたはミッション登録簿が見つかりません。");
            if (manager.CurrentState != MissionState.Idle)
                throw new InvalidOperationException("実験の途中では実行しません。リセット後に再試行してください。");
            var list = manager.Registry.GetAllMissions();
            Expect(list.Count == 17, "17 total missions");
            int tested = 0;
            foreach(var row in list)
            {
                if (ImpossibleConsoleSession.Open(row.missionId) == null) continue;
                var button = FindButton("MissionButton_" + row.missionId);
                for(int page=0;button==null && page<4;page++)
                {
                    var next = FindButton("MissionPageNext");
                    if (!next) break;
                    next.onClick.Invoke();
                    button = FindButton("MissionButton_" + row.missionId);
                }
                Expect(button != null, "can navigate to " + row.missionId);
                button.onClick.Invoke();
                Expect(manager.CurrentMission == row && manager.CurrentState == MissionState.Briefing, "same registry + brief");
                ui.InvokePrimaryButton();
                Expect(manager.CurrentState == MissionState.Gathering, "predict");
                Click("ImpossibleOption_0");
                ui.InvokePrimaryButton();
                Expect(manager.CurrentState == MissionState.Experimenting, "observe");
                Click("ImpossibleOption_1");
                ui.InvokePrimaryButton();
                Expect(manager.CurrentState == MissionState.Experimenting, "one record only");
                Click("ImpossibleOption_1");
                ui.InvokePrimaryButton();
                Expect(manager.CurrentState == MissionState.Result, "two records");
                ui.InvokePrimaryButton();
                Expect(manager.CurrentState == MissionState.Explanation, "explanation");
                ui.InvokePrimaryButton();
                Expect(manager.CurrentState == MissionState.Completed, "completion");
                manager.ResetAll();
                Expect(manager.CurrentState == MissionState.Idle, "reset");
                Expect(FindButton("ImpossibleOption_0") == null, "no leftover experiment input");
                ++tested;
            }
            Expect(tested == 14, "all new missions tested");
            for (int i = 0; i < 3; ++i)
            {
                var data = list[i];
                Expect(ImpossibleConsoleSession.Open(data.missionId) == null, "legacy remains a legacy mission");
                manager.SelectMission(data.missionId);
                Expect(manager.CurrentState == MissionState.Briefing && FindButton("ImpossibleOption_0") == null, "legacy briefing");
                manager.ResetAll();
            }
            Debug.Log("拠点コンソール: 新規14ミッションの全経路、既存3ミッションの受注、リセットに合格しました。");
        }
        static void Click(string id)
        {
            var b = FindButton(id); Expect(b != null, id); b.onClick.Invoke();
        }
        static Button FindButton(string id)
        {
            foreach(var b in UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
                if (b.gameObject.name == id) return b;
            return null;
        }
        static void Expect(bool ok, string reason) { if(!ok) throw new InvalidOperationException(reason); }
    }
}
