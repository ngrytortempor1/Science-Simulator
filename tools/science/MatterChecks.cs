// Offline model checks. Keep outside Assets; define MATTER_SELF_TEST for the CLI entry point.
using System;
using System.Globalization;

namespace PlanetSurvival.ImpossibleScience
{
    public static class MatterChecks
    {
        private static int checkedCount;
        private static void Expect(bool b, string label)
        {
            if (!b) throw new Exception(label);
            checkedCount++;
        }

        // Observe through the same LabSession and Mission entry points as the GUI.
#if MATTER_SELF_TEST
        public static void Main()
        {
            Console.WriteLine("PASS: " + Run() + " independent matter checks against live Mission and LabSession.");
        }
#endif
        public static int Run()
        {
            checkedCount = 0;
            var labs = MatterMissions.Create();
            Expect(labs.Length == 4, "expected four missions");
            string[] ids = { "s1-2", "s1-3", "s1-4", "s1-6" };
            int[] answers = { 1, 2, 0, 1 };
            int[] experiments = { 2, 1, 2, 2 };
            float[,] first = { { 99.63083f, 45.82513f, 36.17572f }, { 15, 60, 0 },
                { 12, 10, 8 }, { 2, 4, 4 } };
            float[,] second = { { 40, 40, 40 }, { 15, 30, 0 }, { 24, 24, 24 }, { 0, 0, 1 } };
            int[,] visuals = { { 0, 0, 4 }, { 1, 4, 0 }, { 0, 2, 4 }, { 2, 4, 4 } };
            for (int k = 0; k < labs.Length; k++)
            {
                var m = labs[k];
                Expect(m.Id == ids[k] && m.Options.Count == 3 && m.Predictions.Count == 3, m.Id + " choices");
                Expect(m.Correct == answers[k] && m.Control == 0 && m.Experiment == experiments[k], m.Id + " prompt");
                foreach (int i in new int[] { -1, 3, int.MaxValue })
                {
                    bool rejected = false;
                    try { m.Read(i); } catch (ArgumentOutOfRangeException) { rejected = true; }
                    Expect(rejected, m.Id + " invalid choice");
                }
                for (int i = 0; i < m.Options.Count; ++i)
                {
                    Reading r = m.Read(i);
                    Expect(Math.Abs(r.A - first[k,i]) < 0.0001f, m.Id + " A");
                    Expect(r.B == second[k,i], m.Id + " B");
                    Expect(r.Visual == visuals[k,i], m.Id + " visual");
                    Expect(r.Labels.Length > 0 && r.Observation.Length > 0, m.Id + " empty labels");
                    m.Read((i + 2) % 3);
                    Expect(r.Equals(m.Read(i)), m.Id + " replay");
                    switch (m.Id)
                    {
                        case "s1-2":
                            Expect((r.A <= r.B) == (r.Visual > 0), "no boiling bubbles below boiling temperature");
                            Expect(r.Observation.Contains(r.A.ToString("0.0", CultureInfo.InvariantCulture)), "boiling text");
                            break;
                        case "s1-3":
                            Expect(r.A == (i == 1 ? 2 * r.B : r.B), "series continuity / parallel junction");
                            Expect((r.A == 0f) == (r.Visual == 0), "open circuit");
                            break;
                        case "s1-4":
                            int xx = 4 - r.Visual, yy = 8 - 2 * r.Visual, yxy = 2 * r.Visual;
                            Expect(r.A == xx + yy + yxy, "molecule budget");
                            Expect(2 * xx + yxy == 8 && 2 * yy + 2 * yxy == 16 && r.B == 24, "element budget");
                            break;
                        case "s1-6":
                            Expect(r.A == 2 * (i + 1 - r.B), "two electrons accepted per reduced copper ion");
                            Expect(r.A <= 4 && r.Observation.Contains("銅の原子が" + (i + 1 - (int)r.B) + "個"), "donor cap and copper report");
                            break;
                    }
#if MATTER_SELF_TEST
                    Console.WriteLine(FormattableString.Invariant($"{m.Id} [{i}] {m.Options[i]} | {r.A:0.000} | {r.B} | {r.Visual}"));
#endif
                }
                var s = new LabSession(m);
                s.Predict((m.Correct + 1) % 3);
                s.Set(3 - m.Control - m.Experiment);
                Expect(!s.Ready, m.Id + " free exploration not evidence for target pair");
                s.Record();
                Expect(!s.Completed && !s.ControlLog.HasValue && !s.ExperimentLog.HasValue, m.Id + " free exploration safe");
                s.Set(m.Experiment); s.Record(); s.Set(m.Control); s.Record();
                Expect(s.Completed && s.Prediction != m.Correct, m.Id + " unexpected results still complete");
            }
            Expect(labs[1].Read(1).A == 4 * labs[1].Read(0).A, "circuit answer");
            Expect(labs[0].Read(0).A > labs[0].Read(1).A && labs[0].Read(1).A > labs[0].Read(2).A, "pressure trend");
            Expect(labs[3].Read(1).A == labs[3].Read(2).A && labs[3].Read(1).B < labs[3].Read(2).B, "zinc limited plateau");
            return checkedCount;
        }
    }
}
