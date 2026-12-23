using System;
using System.Collections.Generic;
namespace PlanetSurvival.ImpossibleScience {
 public readonly struct Reading {
   public readonly float A,B; public readonly string Labels,Observation; public readonly int Visual;
   public Reading(float observedA,float observedB,string labelsAndUnits,string observation,int visual){
      A=observedA;B=observedB;Labels=labelsAndUnits;Observation=observation;Visual=visual;
   }
 }
 public sealed class Mission {
   public readonly string Id,Title,Task,Variable,Question,Explanation;
   public readonly IReadOnlyList<string> Options,Predictions;
   public readonly int Correct,Control,Experiment;
   readonly Func<int,Reading> evaluate;
   public Mission(string id,string title,string task,string variable,string[] options,string question,string[] predictions,int correct,int control,int experiment,Func<int,Reading> evaluate,string explanation) {
     Id=id;Title=title;Task=task;Variable=variable;Options=Array.AsReadOnly((string[])options.Clone());Predictions=Array.AsReadOnly((string[])predictions.Clone());Question=question;Correct=correct;Control=control;Experiment=experiment;this.evaluate=evaluate??throw new ArgumentNullException(nameof(evaluate));Explanation=explanation;
     if(correct<0||correct>=Predictions.Count||control<0||control>=Options.Count||experiment<0||experiment>=Options.Count||control==experiment) throw new ArgumentException(id);
   }
   public Reading Read(int setting) { if(setting<0||setting>=Options.Count) throw new ArgumentOutOfRangeException(nameof(setting));return evaluate(setting); }
 }
 public sealed class LabSession {
   public readonly Mission Mission;
   public int Prediction {get;private set;} = -1;
   public int Setting {get;private set;}
   public Reading? ControlLog {get;private set;}
   public Reading? ExperimentLog {get;private set;}
   public bool Completed => ControlLog.HasValue && ExperimentLog.HasValue;
   public bool Ready => Prediction>=0 && ((Setting==Mission.Control&&!ControlLog.HasValue)||(Setting==Mission.Experiment&&!ExperimentLog.HasValue));
   public LabSession(Mission mission){Mission=mission;Setting=mission.Control;}
   public void Predict(int choice){if(ControlLog.HasValue||ExperimentLog.HasValue)return;if(choice<0||choice>=Mission.Predictions.Count)throw new ArgumentOutOfRangeException(nameof(choice));Prediction=choice;}
   public void Set(int choice){Mission.Read(choice);Setting=choice;}
   public void Record(){if(!Ready)return;var r=Mission.Read(Setting);if(Setting==Mission.Control)ControlLog=r;else ExperimentLog=r;}
 }
 public static class Catalog {
  public static Mission[] Make(){
   var all=new List<Mission>();all.AddRange(PhysicsMissions.Create());all.AddRange(MatterMissions.Create());all.AddRange(LifeMissions.Create());all.AddRange(EarthMissions.Create());
   all.Sort((a,b)=>string.CompareOrdinal(a.Id,b.Id)); return all.ToArray();
  }
 }
}
