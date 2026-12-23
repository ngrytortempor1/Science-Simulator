using System;
using System.Collections.Generic;
namespace PlanetSurvival.ImpossibleScience {
 public static class CatalogTests {
  public static int Run(){
   int count=0;
   void Expect(bool b,string message){if(!b)throw new InvalidOperationException(message);count++;}
   var catalog=Catalog.Make();
   Expect(catalog.Length==14,"expected 14 labs");
   var ids=new HashSet<string>();
   foreach(var m in catalog){
    Expect(ids.Add(m.Id),"duplicate "+m.Id);
    Expect(m.Options.Count>=2&&m.Predictions.Count>=2,m.Id+" choices");
    foreach(var t in new[]{m.Title,m.Task,m.Variable,m.Question,m.Explanation})Expect(!string.IsNullOrWhiteSpace(t),m.Id+" missing display text");
    for(int i=0;i<m.Options.Count;i++){
     var a=m.Read(i);var b=m.Read(i);
     Expect(a.A==b.A&&a.B==b.B&&a.Observation==b.Observation&&a.Labels==b.Labels&&a.Visual==b.Visual,m.Id+" deterministic");
     Expect(!float.IsInfinity(a.A)&&!float.IsInfinity(a.B)&&a.A>=0&&a.B>=0,m.Id+" finite nonnegative");
     Expect(a.Visual>=0&&a.Visual<=4,m.Id+" visual range");
     Expect(!string.IsNullOrWhiteSpace(a.Observation)&&!string.IsNullOrWhiteSpace(a.Labels),m.Id+" description");
    }
    Expect(m.Read(m.Control).A!=m.Read(m.Experiment).A||m.Read(m.Control).B!=m.Read(m.Experiment).B,m.Id+" control differs from test");
    foreach(bool reverse in new[]{false,true}){
     var s=new LabSession(m);s.Record();
     Expect(!s.ControlLog.HasValue&&!s.ExperimentLog.HasValue,m.Id+" prediction required");
     var chosen=(m.Correct+1)%m.Predictions.Count;s.Predict(chosen);
     s.Set(reverse?m.Experiment:m.Control);Expect(s.Ready,m.Id+" ready");s.Record();
     Expect(!s.Ready&&!s.Completed,m.Id+" one reading");
     s.Predict(m.Correct);Expect(s.Prediction==chosen,m.Id+" lock");
     s.Set(reverse?m.Control:m.Experiment);Expect(s.Ready,m.Id+" ready on other condition");
     s.Record();Expect(s.Completed&&!s.Ready,m.Id+" complete even with wrong prediction");
     Expect(s.ControlLog.Value.A==m.Read(m.Control).A&&s.ExperimentLog.Value.B==m.Read(m.Experiment).B,m.Id+" observations");
    }
   }
   foreach(int group in new[]{1,2})for(int i=1;i<=7;i++)Expect(ids.Contains("s"+group+"-"+i),"missing unit");
   return count;
  }
 }
}
