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
        Check(1, SurfaceLead.SamePhase(false,.08,.029,.008) ? 1 : 0);
        Check(0, SurfaceLead.SamePhase(false,.26,0,.008) ? 1 : 0);
        Check(0, SurfaceLead.SamePhase(false,.2,.25,.25) ? 1 : 0);
        Check(1, SurfaceLead.SamePhase(true,.48,1.0105,.024) ? 1 : 0);
        Check(0, SurfaceLead.SamePhase(true,.48,1.0105,.31) ? 1 : 0);
        Check(0, SurfaceLead.SamePhase(true,1.11,.1,.1) ? 1 : 0);
        Check(0, SurfaceLead.SamePhase(true,.48,3,.01) ? 1 : 0);
        Check(0, SurfaceLead.SamePhase(true,.48,double.NaN,.01) ? 1 : 0);
        Check(1, SurfaceLead.Coasting(-1.7321,328.96-311.63,8.97) ? 1 : 0);
        Check(1, SurfaceLead.Coasting(.24,309.49-311.63,8.97) ? 1 : 0);
        Check(0, SurfaceLead.Coasting(.16,361.91-360.22,8.97) ? 1 : 0);
        Check(0, SurfaceLead.Coasting(-.01,.089,8.97) ? 1 : 0);
        Check(0, SurfaceLead.Coasting(-3,26.91,8.97) ? 1 : 0);
        Check(.5*8.97*.76*.76, SurfaceLead.CoastDrop(.76,311,27000,8.97));
        Check(0, SurfaceLead.CoastDrop(.76,-98,300,8.97));
        Check(0, SurfaceLead.CoastDrop(.76,311,300,8.97));
        Check(0, SurfaceLead.CoastDrop(.76,-98,27000,8.97));
        Check(0, SurfaceLead.CoastDrop(1.6,311,27000,8.97));
        Check(0, SurfaceLead.CoastDrop(.76,311,27000,double.NaN));
        // One relative tick at altitude. Neither ascent speed is a position
        // correction. Step37 had 59.063 m/s relative vertical speed at +1 s.
        Check(1.18126, 59.063 * SurfaceLead.PackedStep(1, .02, 27000, 300, 243, 59, 60));
        Check(1.5, 90 * SurfaceLead.PackedStep(1, .02, 27000, 300, 243, 89, 90));
        Check(1.1, 90 * SurfaceLead.PackedStep(1, .02, 27000, 300, 110, 89, 90));
        Check(0, SurfaceLead.PackedStep(1, .02, 300, 300, 243, 59, 60));   // near ground
        Check(0, SurfaceLead.PackedStep(1, .02, 27000, -90, 243, 59, 60)); // landing
        Check(0, SurfaceLead.PackedStep(1, .02, 27000, 300, 8, 59, 60));   // staging or docking
        Check(0, SurfaceLead.PackedStep(1, .02, 27000, 300, 243, -59, 60));// converging
        Check(0, SurfaceLead.PackedStep(1, .02, 27000, 300, 243, 1, 1));   // formation
        Check(0, SurfaceLead.PackedStep(1, .02, 27000, 300, 243, 25, 60)); // crossing
        Check(0, SurfaceLead.PackedStep(1, .1, 27000, 300, 243, 59, 60));
        Check(0, SurfaceLead.PackedStep(1.51, .02, 27000, 300, 243, 59, 60));
        // 113. The original first anchor advanced 459 m linearly.
        // Its missing acceleration alone accounted for about 9 m.
        bool First(double t, double a, double b, double dv, double f=0) =>
            SurfaceLead.FirstPair(t,126.805,130.27574,a,b,f,26447,340.31,339.73,dv);
        Check(0, First(131.624944,130.27574,130.27574,0)?1:0);
        Check(1, First(131.70494,130.27574,130.33574,.58)?1:0);
        Check(0, First(131.70494,130.27574,130.33574,0)?1:0);
        Check(0, First(131.70494,130.27574,130.33574,4)?1:0);
        Check(0, First(131.70494,130.2,130.33574,.58)?1:0);
        Check(0, First(131.70494,130.33574,130.27574,.58)?1:0);
        Check(0, First(131.70494,131.65,131.71,.58)?1:0);
        Check(0, First(131.80494,130.27574,130.33574,.58)?1:0);
        Check(0, First(131.70494,130.27574,130.33574,.58,double.NaN)?1:0);
        Check(0, First(131.70494,130.27574,130.33574,double.NaN)?1:0);
        // Near105 was already 1121 m apart, the older short pair was 245 m.
        Check(1, SurfaceLead.DistantRelease(1.04,1121,27000,110,110.1)?1:0);
        Check(0, SurfaceLead.DistantRelease(1.04,245,27000,60,60.1)?1:0);
        Check(0, SurfaceLead.DistantRelease(1.04,1121,324,110,110.1)?1:0);
        Check(0, SurfaceLead.DistantRelease(1.04,1121,27000,-110,110.1)?1:0);
        Check(0, SurfaceLead.DistantRelease(1.6,1121,27000,110,110.1)?1:0);
        Check(2.20029658, 110.014829 * SurfaceLead.DynamicStep(.02,1.06,1121,27000,110,110.1));
        Check(8.24, 412 * SurfaceLead.DynamicStep(.02,15,4775,30000,412,412.1));
        Check(0, SurfaceLead.DynamicStep(.02,1,100,25000,110,110.1));
        Check(0, SurfaceLead.DynamicStep(.02,1,1121,950,110,110.1));
        Check(0, SurfaceLead.DynamicStep(.02,1,1121,25000,-110,110.1));
        Check(0, SurfaceLead.DynamicStep(.04,1,1121,25000,110,110.1));
        Check(.02, SurfaceLead.DynamicStep(.02,20,1121,25000,110,110.1));
        Check(.02, SurfaceLead.DynamicStep(.02,17.5,1121,25000,110,110.1));
        // The 136 pair crossed the old time, speed and distance fades
        // while both roots were still integrating a full dynamic step.
        Check(.02, SurfaceLead.DynamicStep(.02,14.2,5595,31000,487,487.67));
        Check(.02, SurfaceLead.DynamicStep(.02,15,5993,31000,506,506.14));
        Check(.02, SurfaceLead.DynamicStep(.02,16,6511,31000,529,529.39));
        Check(.02, SurfaceLead.DynamicStep(.02,20.36,9045,31000,630,630.66));
        Check(.02, SurfaceLead.DynamicStep(.02,24.42,11818,31000,730,730.68));
        Check(.02, SurfaceLead.DynamicStep(.02,37.42,22382,31000,879.43,896.49));
        Check(.01, SurfaceLead.DynamicStep(.02,21,400,31000,50,50));
        Check(.01, SurfaceLead.DynamicStep(.02,21,8800,2000,500,500));
        Check(.01, SurfaceLead.DynamicStep(.02,21,8800,31000,225,600));
        Check(.01, SurfaceLead.DynamicStep(.02,21,600,31000,600,600));
        Check(0, SurfaceLead.DynamicStep(.02,21,8800,31000,0,600));
        Check(0, SurfaceLead.DynamicStep(.02,21,8800,31000,601,600));
        Check(0, SurfaceLead.DynamicStep(.02,21,8800,31000,1200,1200));
        Check(0, SurfaceLead.DynamicStep(.02,-.1,8800,31000,500,500));
        Check(.01, SurfaceLead.DynamicStep(.01,37,21800,31000,850,890));
        for (int v=10; v<=1300; v+=10)
        {
            double applied = v * SurfaceLead.DynamicStep(.02,38,22000,31000,v,v);
            if (!(applied >= 0 && applied <= 20.000001 && applied <= v * .020001))
                throw new Exception("Excessive pre-physics displacement");
        }
        Check(0, SurfaceLead.StepWeight(-.02));
        Check(0, SurfaceLead.StepWeight(0));
        Check(.5, SurfaceLead.StepWeight(.25));
        Check(1, SurfaceLead.StepWeight(.5));
        double previous = 0;
        for (int i = 1; i <= 50; i++)
        {
            double offset = SurfaceLead.StepWeight(.02 * i - .5) * 1.5;
            if (offset < previous || offset - previous > .09) throw new Exception("Abrupt packed correction");
            previous = offset;
        }
        // Before the 1.5 s ceiling, a client with its own physics and no
        // clock must stop advancing. A fresh clock, solo or warp is different.
        if (SurfaceLead.HoldFlight(.99, 2, 1) || !SurfaceLead.HoldFlight(1, 2, 1) ||
            !SurfaceLead.HoldFlight(14, 3, 1) || SurfaceLead.HoldFlight(2, 1, 1) ||
            SurfaceLead.HoldFlight(2, 2, 4) || SurfaceLead.HoldFlight(double.NaN, 2, 1))
            throw new Exception("Lost clock in atmospheric flight");
        if (!SurfaceLead.CrossesPause(134.1298, 135.8247, 135.784657) ||
            !SurfaceLead.CrossesPause(7, 8.9999999, 9) ||
            SurfaceLead.CrossesPause(7, 8.999, 9) || SurfaceLead.CrossesPause(9, 9.02, 9) ||
            SurfaceLead.CrossesPause(7, 10.501, 9) || SurfaceLead.CrossesPause(7, 9, double.NaN) ||
            SurfaceLead.Resuming(9, 10) || SurfaceLead.Resuming(0, -1) ||
            !SurfaceLead.Resuming(10.5, 9) || SurfaceLead.Resuming(10.501, 9))
            throw new Exception("Emergency interpolation boundary");
        if (!SurfaceLead.StartupVelocity(137.67465, 137.65465, 0, 312.5) ||
            SurfaceLead.StartupVelocity(137.67465, 137.65465, 310, 312.5) ||
            SurfaceLead.StartupVelocity(137.67465, 137.65465, 0, 1) ||
            SurfaceLead.StartupVelocity(137.67465, 137.65465, 0, double.NaN) ||
            SurfaceLead.StartupVelocity(137.85465, 137.65465, 0, 312.5) ||
            SurfaceLead.StartupVelocity(137.63465, 137.65465, 0, 312.5))
            throw new Exception("Packed vessel startup velocity");
        if (!SurfaceLead.CoherentCenter(7.4511, 0) || !SurfaceLead.CoherentCenter(7.4511, 372.5) ||
            SurfaceLead.CoherentCenter(double.NaN, 372) || SurfaceLead.CoherentCenter(200, 5000) ||
            SurfaceLead.CoherentCenter(12.01, 0) || SurfaceLead.CoherentCenter(0, 0))
            throw new Exception("Packed centre correction bounds");
        if (!SurfaceLead.AtPause(135.864400399994, 135.8644) ||
            SurfaceLead.AtPause(135.8444, 135.8644) || SurfaceLead.AtPause(135.8844, 135.8644) ||
            SurfaceLead.AtPause(0, double.NaN) || SurfaceLead.AtPause(-1, -1))
            throw new Exception("Pause timestamp boundary");
        // Two vehicles flying side by side. Each client sees its own vessel
        // now and the other pilot's 280 ms old surface coordinates.
        // Flight 44. First sample is .605 s in the future. A .980 s
        // interval later completes in .32 s just as the player takes over.
        Check(-.60515, SurfaceLead.SplitTime(134.02218,134.62733,134.62733,1,25380,370,369));
        Check(-.30515, SurfaceLead.SplitTime(136.82218,136.14733,137.12733,1,26272,345,344));
        for (int i=0; i<=16; ++i)
        {
            double pct=i/16.0, span=.98, t=.355+i*.02;
            double dt0=SurfaceLead.SplitTime(t,0,span,pct,26272,345,344);
            if (dt0==0) continue;
            double dz=345*span-5*span*span;
            double v0=345-10*pct*span;
            double f0=SurfaceLead.VelocityDeltaFactor(span,pct,dt0,26272,v0,10*span);
            Check(345*t-5*t*t, pct*dz + dt0*v0 - 10*span*f0);
        }
        Check(0,SurfaceLead.SplitTime(1,2,2,1,1000,345,344));
        Check(0,SurfaceLead.SplitTime(1,2,2,1,25000,345,-345));
        Check(0,SurfaceLead.SplitTime(1,4,4,1,25000,345,345));
        Check(0,SurfaceLead.SplitTime(1,2,1,1,25000,345,345));
        Check(0,SurfaceLead.SplitTime(1,2,2,1,25000,0,0));
        Check(0,SurfaceLead.SplitTime(double.NaN,2,2,1,25000,345,345));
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
        // During a blackout, approximate the two opposite accelerations.
        // Split21: parent ready at age 1.328, second queue ready 120 ms later.
        if (!SurfaceLead.WaitForPeer(1.328, 0, 25000, speed, false) ||
            !SurfaceLead.WaitForPeer(1.448, .12, 25000, speed, false) ||
            SurfaceLead.WaitForPeer(.28, 0, 25000, speed, false) ||
            SurfaceLead.WaitForPeer(1.5, .12, 25000, speed, false) ||
            SurfaceLead.WaitForPeer(1.4, .18, 25000, speed, false) ||
            SurfaceLead.WaitForPeer(1.4, .1, 2000, speed, false) ||
            SurfaceLead.WaitForPeer(double.NaN, 0, 25000, speed, false) ||
            // Split22: accepting a booster pose 38 ms early at 367 m/s
            // reverses the apparent order of the two stages.
            SurfaceLead.Due(133.0089, 133.0469) || SurfaceLead.Due(133.0289, 133.0469) ||
            !SurfaceLead.Due(133.0489, 133.0469) ||
            !SurfaceLead.WaitForPeer(.822, .06, 25000, 367, true))
            throw new Exception("Split recovery budget");
        double missing = 1.3;
        double predicted = SurfaceLead.VelocityDeltaFactor(.04, 1, missing, 26700, 334, .4);
        Check(-8.45, predicted * -.4);
        Check(8.45, predicted * .4);
        // With the next packet, a linear interpolation at 50% is ahead
        // of the physical parabola by a*t^2/8. Correct both terms.
        Check(0, SurfaceLead.VelocityDeltaFactor(1.2, .5, .6, 26700, 334, 12));
        Check(0, SurfaceLead.VelocityDeltaFactor(.01, 1, 1, 26700, 334, .1));
        Check(0, SurfaceLead.VelocityDeltaFactor(.04, 1, 1, 1000, 334, .4));
        Check(0, SurfaceLead.VelocityDeltaFactor(.04, 1, 1, 999, 334, .4));
        Check(0, SurfaceLead.VelocityDeltaFactor(.04, 1, 1, 26700, 334, double.NaN));
        Check(0, SurfaceLead.VelocityDeltaFactor(.04, 1, 1, 26700, 334, 10));
        Check(3, SurfaceLead.VelocityDeltaFactor(.04, 1, 1, 26700, 30, 1));
        if (!SurfaceLead.Late(161.465,161.425) || SurfaceLead.Late(5,5) ||
            SurfaceLead.Late(5,5.04) || !SurfaceLead.Late(5,3.5) || SurfaceLead.Late(5,3.499) || SurfaceLead.Late(5,2) || SurfaceLead.Late(5,double.NaN))
            throw new Exception("Out-of-order target handling");
        Check(1.5, SurfaceLead.Seconds(18,7,7.1,1,50000,speed));
        Check(.75, SurfaceLead.Seconds(18,7,7.1,1,4083,speed));
        Check(0, SurfaceLead.Seconds(15,10,12,1,25000,speed));
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Check(0, SurfaceLead.PackedStep(1, .02, 27000, 300, 243, 59, invalid));
            Check(0, SurfaceLead.PackedStep(1, .02, 27000, invalid, 243, 59, 60));
            Check(0, SurfaceLead.StepWeight(invalid));
            Check(0, SurfaceLead.DynamicStep(.02,1,1121,27000,110,invalid));
            Check(0, SurfaceLead.DynamicStep(.02,1,1121,invalid,110,110.1));
            Check(0, SurfaceLead.DynamicStep(.02,invalid,1121,25000,110,110.1));
            Check(0, SurfaceLead.DynamicStep(.02,1,invalid,25000,110,110.1));
            Check(0, SurfaceLead.DynamicStep(.02,1,1121,25000,invalid,110.1));
            Check(0, SurfaceLead.DynamicStep(invalid,1,1121,25000,110,110.1));
            Check(0, SurfaceLead.DistantRelease(1,1121,27000,invalid,110)?1:0);
            Check(0, SurfaceLead.Seconds(invalid, 9, 9, .5, 5000, speed));
            Check(0, SurfaceLead.Seconds(10, 9, 9, invalid, 5000, speed));
            Check(0, SurfaceLead.Seconds(10, 9, 9, .5, invalid, speed));
            Check(0, SurfaceLead.Seconds(10, 9, 9, .5, 5000, invalid));
        }
        Console.WriteLine("PASS atmospheric lead, interpolation, saturation, terrain, invalid data");
        return 0;
    }
}
