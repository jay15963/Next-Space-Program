using System;
using LmpClient.Nsp;

public static class SoiTests
{
    public static int Main()
    {
        // Slow outbound crossing. The preceding tick places the vessel
        // within 1.38 m of the sphere. The body travels about 110 m per tick.
        for (int i = 0; i <= 10; ++i)
        {
            double clearance = 0.137 * i;
            double depth = 110.1 - 1.02 * 68.65 - clearance;
            bool Test(double age = 1.02, double v = 68.65, double step = .02,
                      double slip = 110.1, double extra = 0, double previous = 68.65)
                => SoiBoundary.OneStepSlip(age, depth + extra, v, slip, step, previous, clearance);
            if (!Test() || Test(v: -1) || Test(v: 0) || Test(previous: -1) ||
                Test(slip: -110.1) || Test(age: 0) || Test(age: 3.01) ||
                Test(extra: 20) || Test(extra: -100) || Test(step: .05) ||
                Test(extra: double.NaN))
                throw new InvalidOperationException("SOI boundary check failed");
        }
        Console.WriteLine("PASS SOI outbound step and negative controls");
        return 0;
    }
}
