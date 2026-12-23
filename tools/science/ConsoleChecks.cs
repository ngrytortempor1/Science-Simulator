using System;
using PlanetSurvival.ImpossibleScience;

static class ConsoleChecks
{
    public static int Run()
    {
        int n = 0;
        void Expect(bool pass) { if (!pass) throw new Exception("Console adapter check " + (n+1)); n++; }
        foreach (string id in new[] {null, "water_purification", "gravity_experience", "chemical_reaction", "impossible_s2-8"})
            Expect(ImpossibleConsoleSession.Open(id) == null);
        foreach(var m in Catalog.Make())
        {
            string id = ImpossibleConsoleSession.Prefix + m.Id;
            var x = ImpossibleConsoleSession.Open(id);
            Expect(x.Id == id && x.Session.Mission.Id == m.Id);
            Expect(!x.Record() && x.Report() == string.Empty);
            for (int i=0;i<m.Predictions.Count;i++) x.CyclePrediction();
            Expect(x.PredictionCursor == 0);
            x.CommitPrediction();
            for(int i=0;i<m.Options.Count;i++) x.CycleSetting();
            Expect(x.Session.Setting == m.Control);
            x.SetNext(); Expect(x.Record());
            Expect(!x.Record() && x.Report() == string.Empty);
            x.SetNext();
            Expect(x.Session.Setting == m.Experiment && x.Record());
            Expect(x.Report().Contains(m.Options[m.Control]) && x.Report().Contains(m.Options[m.Experiment]));
            Expect(x.Session.Completed && !x.Record());
            var fresh = ImpossibleConsoleSession.Open(id);
            Expect(!fresh.Session.Completed && fresh.Session.Prediction < 0);
        }
        return n;
    }
}
