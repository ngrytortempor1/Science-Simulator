using System;
using System.Linq;

namespace PlanetSurvival.ImpossibleScience
{
    /// <summary>Compile with the Mission, Physics, Matter, Earth and Life source files. No Unity scene is required.</summary>
    static class LifeChecks
    {
        static int passed;
        static void Check(bool ok, string note)
        {
            if (!ok) throw new InvalidOperationException(note);
            passed++;
        }

        static void ExpectRange(Action attempt)
        {
            try { attempt(); }
            catch (ArgumentOutOfRangeException) { Check(true, "Range checked"); return; }
            throw new InvalidOperationException("Invalid setting did not fail");
        }

        public static int Main()
        {
            var catalog = Catalog.Make();
            var expected = new []
            {
                new [] { (4,1), (2,3), (2,3), (1,4) },
                new [] { (5,17), (0,17), (5,0), (0,0) },
                new [] { (100,0), (75,25), (50,50), (0,100) }
            };
            string[] ids = { "s2-1", "s2-3", "s2-5" };
            string[] answers = { "ツバメとコウモリ", "裏だけ", "25%" };
            string[] names = { "トンボ", "アゲハ", "ツバメ", "コウモリ", "クモ" };
            string[] included = { "11110", "11000", "00110", "00100" };
            string[] paths = { "RrRrRrRr", "RRRrRrrr", "RrRrrrrr", "rrrrrrrr" };
            for (int n = 0; n < ids.Length; n++)
            {
                var m = catalog.Single(item => item.Id == ids[n]);
                Check(m.Predictions[m.Correct] == answers[n], m.Id + " answer");
                Check(m.Control == (n == 1 ? 1 : 0) && m.Experiment == (n == 1 ? 2 : 1), m.Id + " comparison");
                ExpectRange(() => m.Read(-1));
                ExpectRange(() => m.Read(m.Options.Count));
                for (int i = 0; i < 4; i++)
                {
                    var read = m.Read(i);
                    var (a, b) = expected[n][i];
                    Check(read.A == a && read.B == b, m.Id + " numerical example");
                    Check(read.Visual == i, m.Id + " drawing");
                    Check(read.Equals(m.Read(i)), m.Id + " deterministic");
                    if (n == 0)
                    {
                        for (int j = 0; j < 5; j++)
                        {
                            Check(LifeMissions.Matches(i, j) == (included[i][j] == '1'), "trait " + i + "/" + j);
                            Check(LifeMissions.AnimalName(j) == names[j] && read.Observation.Contains(names[j]), "animal " + j);
                        }
                    }
                    if (n == 1)
                    {
                        Check(LifeMissions.Sealed(i, true) == (a == 0), "upper membrane");
                        Check(LifeMissions.Sealed(i, false) == (b == 0), "lower membrane");
                        Check(read.Observation.Contains("合計" + (a + b) + "点"), "water sum");
                    }
                    if (n == 2)
                    {
                        string genotype = string.Concat(Enumerable.Range(0, 4).Select(j => LifeMissions.SeedPair(i, j)));
                        Check(genotype == paths[i], "exact gamete paths " + i);
                        Check(a + b == 100, "probability");
                    }
                    Console.WriteLine(m.Id + "  " + m.Options[i] + "  " + a + "/" + b + "  " + read.Observation);
                }

                foreach (int p in Enumerable.Range(0, m.Predictions.Count))
                foreach (bool reverse in new[] { true, false })
                {
                    var session = new LabSession(m);
                    session.Record();
                    Check(!session.ControlLog.HasValue && !session.ExperimentLog.HasValue, "prediction needed");
                    session.Predict(p);
                    session.Set((m.Experiment + 1) % 4);
                    session.Record();
                    Check(!session.Completed && !session.Ready, "extra experiment does not count");
                    session.Set(reverse ? m.Experiment : m.Control);
                    session.Record();
                    Check(!session.Completed && !session.Ready, "first reading");
                    session.Predict((p + 1) % 3);
                    Check(session.Prediction == p, "prediction recorded");
                    session.Set(reverse ? m.Control : m.Experiment);
                    session.Record();
                    Check(session.Completed && !session.Ready, "two readings");
                    Check(session.ControlLog.Value.Equals(m.Read(m.Control)) &&
                          session.ExperimentLog.Value.Equals(m.Read(m.Experiment)), "saved results");
                }
            }
            Console.WriteLine("LifeChecks PASS: " + passed);
            return 0;
        }
    }
}
