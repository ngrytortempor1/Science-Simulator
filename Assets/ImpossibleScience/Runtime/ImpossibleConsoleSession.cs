using System;
using System.Globalization;
namespace PlanetSurvival.ImpossibleScience
{
    public sealed class ImpossibleConsoleSession
    {
        static readonly Mission[] Models = Catalog.Make();
        public const string Prefix = "impossible_";
        public readonly LabSession Session;
        public readonly string Id;
        public int PredictionCursor { get; private set; }
        ImpossibleConsoleSession(Mission mission)
        {
            Session = new LabSession(mission);
            Id = Prefix + mission.Id;
        }
        public static ImpossibleConsoleSession Open(string id)
        {
            if (id == null || !id.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            string key = id.Substring(Prefix.Length);
            foreach (var m in Models)
                if (m.Id == key) return new ImpossibleConsoleSession(m);
            return null;
        }
        public void CyclePrediction() => PredictionCursor = (PredictionCursor + 1) % Session.Mission.Predictions.Count;
        public void CommitPrediction() => Session.Predict(PredictionCursor);
        public void CycleSetting() => Session.Set((Session.Setting + 1) % Session.Mission.Options.Count);
        public void SetNext() => Session.Set(Session.ControlLog.HasValue ? Session.Mission.Experiment : Session.Mission.Control);
        public bool Record()
        {
            if (!Session.Ready) return false;
            Session.Record();
            return true;
        }
        public string ReadingText(Reading r) => Session.Mission.Id == "s1-5" && r.A == 0
            ? "無重力：床には着かない"
            : string.Format(CultureInfo.InvariantCulture,"{0:0.##} ／ {1:0.##}（{2}）",r.A,r.B,r.Labels);
        public string Report()
        {
            if (!Session.Completed) return string.Empty;
            var m = Session.Mission;
            return m.Options[m.Control] + "： " + ReadingText(Session.ControlLog.Value) + "\n"
                + m.Options[m.Experiment] + "： " + ReadingText(Session.ExperimentLog.Value) + "\n"
                + (Session.Prediction == m.Correct ? "予想どおり！" : "予想との違いも発見だ。");
        }
    }
}
