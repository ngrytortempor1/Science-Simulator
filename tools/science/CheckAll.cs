using System;
using PlanetSurvival.ImpossibleScience;
static class RunTests {
 static int Main(){
  Console.WriteLine("Catalog: "+CatalogTests.Run());
  Console.WriteLine("Earth: "+EarthFixtures.Run());
  Console.WriteLine("Matter: "+MatterChecks.Run());
  Console.WriteLine("Console adapter: "+ConsoleChecks.Run());
  return LifeChecks.Main();
 }
}
