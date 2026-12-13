using System;
using System.Globalization;
using PlanetSurvival.Missions.Gravity;

static class GravityChecks
{
    static int checks;

    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    static void Near(double actual, double expected, double tolerance, string label)
    {
        Check(Math.Abs(expected - actual) <= tolerance, $"{label}: expected {expected}, got {actual}");
    }

    static void Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        // Independent reference: h = 2.00 - 0.10 - 0.05; K evaluated by numerical quadrature.
        CheckPlanet(GravityType.Earth, 0.614138549, 2.040989890);
        CheckPlanet(GravityType.Mars, 0.997308205, 3.314392115);
        CheckPlanet(GravityType.Moon, 1.511274501, 5.022475764);
        Near(GravityInstruments.PeriodSeconds(1, 9.81, 0), 2 * Math.PI / Math.Sqrt(9.81), 1e-12, "small-angle limit");
        Near(GravityInstruments.CrossTime(1, .12, 1.02, -.04), 1.015, 1e-12, "gate interpolation");
        CheckCrossings();
        CheckSession();
        Console.WriteLine($"PASS: {checks} checks (physics, timing, distinct conditions, comparison and reset)");
    }

    static void CheckPlanet(GravityType planet, double fall, double period)
    {
        double g = GravityPresets.GetAcceleration(planet);
        Near(GravityInstruments.FallSeconds(1.85, g), fall, 1e-7, "gate");
        Near(GravityInstruments.PeriodSeconds(1, g, 30), period, 1e-7, "30 degree pendulum");
        Near(GravityInstruments.AngularAcceleration(30, 1, g), -g / 2, 1e-10, "torque sign");
        // Independent of PhysX: feed samples of a semi-implicit Euler trajectory into the production clock.
        foreach (double dt in new[] { 0.01, 0.02, 1.0 / 72.0 })
        {
            var clock = new PendulumClock();
            double angle = 30, speed = 0, elapsed = 0, measured = 0;
            clock.Reset(0, angle);
            while (elapsed < 9)
            {
                speed += GravityInstruments.AngularAcceleration(angle, 1, g) * dt;
                angle += speed * dt * 180 / Math.PI;
                elapsed += dt;
                if (clock.Sample(elapsed, angle, out measured)) break;
            }
            Near(measured, period, .001, $"{planet} period dt={dt}");
        }
    }

    static void CheckCrossings()
    {
        var clock = new PendulumClock();
        clock.Reset(0, 30);
        Check(clock.Pass == PendulumPass.Waiting, "no tick at release");
        Check(!clock.Sample(.5, 0, out _), "first crossing");
        Check(clock.Pass == PendulumPass.Start && clock.ElapsedAtPass == 0, "start tick");
        Check(!clock.Sample(.6, 0, out _), "rest at zero");
        Check(clock.Pass == PendulumPass.Start, "no extra tick on zero plateau");
        Check(!clock.Sample(1, -30, out _), "first negative maximum");
        Check(!clock.Sample(1.5, 0, out _), "half-period");
        Check(clock.Pass == PendulumPass.Half, "lower tick at return");
        Near(clock.ElapsedAtPass, 1, 1e-12, "half on display");
        Check(!clock.Sample(2, 30, out _), "return");
        Check(clock.Sample(2.5, 0, out var period), "same direction");
        Near(period, 2, 1e-12, "full period");
        Check(clock.Pass == PendulumPass.Full && clock.ElapsedAtPass == period, "matching final tick");
        clock.Reset(3, 30);
        Check(clock.Pass == PendulumPass.Waiting && clock.ElapsedAtPass == 0, "clear gate on reset");
        Check(!clock.Sample(3.5, -1, out _), "cannot reuse old crossing");
    }

    static void CheckSession()
    {
        const GravityType earth = GravityType.Earth, mars = GravityType.Mars, moon = GravityType.Moon;
        var book = new GravityNotebook(1.85);
        Check(book.Drop(moon).Summary() == "未測定", "no fabricated data");
        Check(!book.RecordDrop(earth, 2, .64), "different gate");
        Check(!book.RecordDrop(earth, 1.85, double.NaN), "invalid time");
        Check(!book.RecordSwing(earth, double.PositiveInfinity), "infinite time");
        Check(!book.RecordSwing(earth, 0), "zero time");
        book.RecordTarget(earth);
        Check(!book.TargetHit, "Earth does not count");
        book.RecordTarget(moon);
        Check(!book.Complete, "target alone");
        book.RecordSwing(mars, 3.31);
        book.RecordSwing(moon, 5.02);
        Check(book.SwingsComplete && !book.Complete, "out-of-order swings");
        book.RecordDrop(earth, 1.85, .61);
        book.RecordDrop(earth, 1.85, .63);
        Check(!book.DropsComplete && book.DropPlanets == 1, "repetition is not another planet");
        Near(book.Drop(earth).MeanSeconds, .62, 1e-12, "mean");
        Near(book.Drop(earth).DifferencePercent, .95442, .001, "signed relative difference");
        book.RecordDrop(moon, 1.85, 1.51);
        Check(book.Complete, "all three tasks in different orders");
        Check(book.ResultText().Contains("0.62 / 0.61"), "invariant output");
        Check(book.Comparison().Contains("月は地球の 2.44 倍"), "measured ratio");
        Check(book.Comparison().Contains("理論 2.46 倍"), "theory ratio");
        Check(book.SwingComparison().Contains("月は火星の 1.52 倍"), "compare only measured pendulum pair");
        Check(book.SwingComparison().Contains("理論 1.52 倍"), "pendulum reference ratio");
        Near(GravityInstruments.FallSeconds(1.85, 9.81 / 4) / GravityInstruments.FallSeconds(1.85, 9.81),
            2, 1e-12, "fall scales as inverse square root");
        Near(GravityInstruments.PeriodSeconds(1, 9.81 / 4, 30) / GravityInstruments.PeriodSeconds(1, 9.81, 30),
            2, 1e-12, "finite-angle period scales as inverse square root");
        book = new GravityNotebook(1.85);
        Check(!book.Complete && !book.TargetHit && book.SwingPlanets + book.DropPlanets == 0, "new session");
    }
}
