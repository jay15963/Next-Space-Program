using System;
using LmpClient.Nsp;

public static class SurfaceLeadTests
{
    private static void Check(double expected, double actual)
    {
        if (!(Math.Abs(expected - actual) < 1e-8))
            throw new Exception("Surface projection mismatch: " + expected + " vs " + actual);
    }

    public static int Main()
    {
        // Two vehicles flying side by side. Each client sees its own vessel
        // now and the other pilot's 280 ms old surface coordinates.
        const double speed = 340, gap = 10, age = .28;
        double dt = SurfaceLead.Seconds(42.28, 41.96, 42.04, .5, 25000, speed);
        Check(age, dt);
        double a = speed * age, b = a + gap;
        Check(gap, gap + speed * dt - a);
        Check(gap, b - speed * dt);
        Check(0, SurfaceLead.Seconds(10, 11, 11, 1, 2000, speed)); // future
        Check(0, SurfaceLead.Seconds(10, 9.9, 9.6, 1, 2000, speed)); // reversed
        Check(0, SurfaceLead.Seconds(12, 9, 11.9, .5, 2000, speed)); // gap
        Check(0, SurfaceLead.Seconds(10, 9.9, 9.9, 1, 3, 200));
        Check(.1, SurfaceLead.Seconds(10, 9.7, 9.7, 1, 23, 100));
        Check(.5, SurfaceLead.Seconds(18, 7, 7.1, 1, 2000, speed));
        // T11: replica age and packet interval observed during the stalled
        // guest link. Neither a short freeze nor a rewind when packets resume.
        Check(1.2664, SurfaceLead.Seconds(131.7547,130.4283,130.4883,1,26300,speed));
        Check(1.2664, SurfaceLead.Seconds(131.7547,130.4883,131.3483,0,26300,speed));
        Check(.7064, SurfaceLead.Seconds(133.2547,132.4883,132.5483,1,27400,speed));
        Check(1.5, SurfaceLead.Seconds(18,7,7.1,1,50000,speed));
        Check(.75, SurfaceLead.Seconds(18,7,7.1,1,4083,speed));
        Check(0, SurfaceLead.Seconds(15,10,12,1,25000,speed));
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Check(0, SurfaceLead.Seconds(invalid, 9, 9, .5, 5000, speed));
            Check(0, SurfaceLead.Seconds(10, 9, 9, invalid, 5000, speed));
            Check(0, SurfaceLead.Seconds(10, 9, 9, .5, invalid, speed));
            Check(0, SurfaceLead.Seconds(10, 9, 9, .5, 5000, invalid));
        }
        Console.WriteLine("PASS atmospheric lead, interpolation, saturation, terrain, invalid data");
        return 0;
    }
}
