using System;
using System.Collections.Generic;

namespace PlanetSurvival.ImpossibleScience
{
    // Use with Mission.cs + EarthMissions.cs and either the other missions or
    // the isolated runner defined below. Never copied into Assets automatically.
    public static class EarthFixtures
    {
        public static int Run()
        {
            int checks = 0;
            void Require(bool ok, string clue)
            {
                if (!ok) throw new InvalidOperationException(clue);
                ++checks;
            }

            var missions = new Dictionary<string, Mission>();
            foreach (var m in EarthMissions.Create()) missions.Add(m.Id, m);
            Require(missions.Count == 4, "Earth catalogue size");
            void Fixture(string id, int correct, int a, int b, int[] expectA, int[] expectB)
            {
                var m = missions[id];
                Require(m.Control == a && m.Experiment == b && m.Correct == correct, id + " prompt");
                Require(m.Options.Count == 5 && m.Predictions.Count == 3, id + " controls");
                var distinct = new HashSet<string>();
                for (int i = 0; i < m.Options.Count; ++i)
                {
                    var r = m.Read(i);
                    Require(distinct.Add(m.Options[i]), id + " duplicate preset");
                    Require(r.Visual == i && r.A == expectA[i] && r.B == expectB[i], id + " sample " + i);
                    var again = m.Read(i);
                    Require(again.Equals(r), id + " repeatability at " + i);
                    Require(r.Observation.Length > 0 && r.Labels.Length > 0, id + " feedback");
                }
                foreach (int bad in new[] { -1, 5 })
                {
                    bool rejected = false;
                    try { m.Read(bad); } catch (ArgumentOutOfRangeException) { rejected = true; }
                    Require(rejected, id + " bounds");
                }
                var s = new LabSession(m);
                s.Predict(correct);
                s.Set(b); s.Record();
                Require(!s.Completed && s.ExperimentLog.HasValue, id + " experiment first");
                s.Set(a); s.Record();
                Require(s.Completed && s.ControlLog.Value.A == expectA[a] &&
                    s.ExperimentLog.Value.A == expectA[b], id + " session comparison");
            }
            Fixture("s2-2", 1, 1, 3, new[] { 0, 6, 12, 18, 24 }, new[] { 12, 6, 0, 6, 12 });
            Fixture("s2-4", 0, 0, 4, new[] { 2500, 2000, 1500, 1000, 500 }, new[] { 5, 10, 15, 20, 25 });
            Fixture("s2-6", 2, 0, 2, new[] { 0, 15, 50, 85, 100 }, new[] { 100, 85, 50, 15, 0 });
            Fixture("s2-7", 1, 2, 3, new[] { 3, 2, 1, 0, 0 }, new[] { 0, 1, 2, 3, 4 });
            for (int i = 0; i < 5; ++i)
            {
                var layer = missions["s2-2"].Read(i);
                Require(layer.B == Math.Abs(layer.A - 12), "distance to ash");
                var cloud = missions["s2-4"].Read(i);
                Require(cloud.B == 30 - cloud.A / 100 && cloud.B == 10 + 4*i - cloud.A / 500, "T equals Td");
                var moon = missions["s2-6"].Read(i);
                Require(moon.A + moon.B == 100 && moon.A == missions["s2-6"].Read(4-i).B, "disk symmetry");
                var town = missions["s2-7"].Read(i);
                float drained = 6 - 1 - town.A - town.B;
                Require(drained >= 0 && drained <= 2 && town.B <= i && (town.A == 0 || drained == 2), "rain budget");
            }
            return checks;
        }
    }

#if EARTH_FIXTURES_ISOLATED
    // Catalog.Make references sibling missions. These empty stand-ins are only
    // compiled for the isolated CLI check, not for Unity or the integrated build.
    static class PhysicsMissions { public static Mission[] Create() => Array.Empty<Mission>(); }
    static class LifeMissions { public static Mission[] Create() => Array.Empty<Mission>(); }
    static class MatterMissions { public static Mission[] Create() => Array.Empty<Mission>(); }
    static class TestDriver
    {
        public static void Main() { Console.WriteLine("Earth fixtures passed: " + EarthFixtures.Run()); }
    }
#endif
}
