using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Core.Data
{
    /// <summary>
    /// 全ミッションの登録簿。コンソール UI はここを走査してボタンを動的生成する。
    /// </summary>
    [CreateAssetMenu(fileName = "MissionRegistry", menuName = "PlanetSurvival/Mission Registry")]
    public class MissionRegistry : ScriptableObject
    {
        [SerializeField] private List<MissionData> missions = new List<MissionData>();

        /// <summary>
        /// 登録済みミッションを displayOrder 昇順で返す。
        /// </summary>
        /// <returns>displayOrder 昇順のミッション一覧（null 要素は除外）。</returns>
        public IReadOnlyList<MissionData> GetAllMissions()
        {
            var result = new List<MissionData>(missions != null ? missions.Count : 0);
            if (missions != null)
            {
                for (int i = 0; i < missions.Count; i++)
                {
                    var mission = missions[i];
                    if (mission != null) result.Add(mission);
                }
            }

            result.Sort(CompareByDisplayOrder);
            return result;
        }

        /// <summary>
        /// missionId 一致のミッションを返す。
        /// </summary>
        /// <param name="missionId">検索するミッション識別子。</param>
        /// <returns>一致したミッション。無ければ null。</returns>
        public MissionData GetById(string missionId)
        {
            if (string.IsNullOrEmpty(missionId) || missions == null) return null;

            for (int i = 0; i < missions.Count; i++)
            {
                var mission = missions[i];
                if (mission == null) continue;
                if (string.Equals(mission.missionId, missionId, StringComparison.Ordinal)) return mission;
            }

            return null;
        }

        /// <summary>
        /// 開始可能（isImplemented == true）なミッションのみを displayOrder 昇順で返す。
        /// </summary>
        /// <returns>開始可能なミッション一覧。</returns>
        public IReadOnlyList<MissionData> GetPlayableMissions()
        {
            var all = GetAllMissions();
            var result = new List<MissionData>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].isImplemented) result.Add(all[i]);
            }

            return result;
        }

        private static int CompareByDisplayOrder(MissionData a, MissionData b)
        {
            if (a == b) return 0;
            if (a == null) return 1;
            if (b == null) return -1;
            return a.displayOrder.CompareTo(b.displayOrder);
        }
    }
}
