using System;
using LmpClient.Nsp;

public static class StageTests
{
    public static int Main()
    {
        var g = new StageGate();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        if (g.Changed(a, 2, 0) || g.Changed(a, 2, 5) || !g.Changed(a, 1, 6) ||
            g.Changed(a, 1, 6.09) || !g.Changed(a, 1, 6.13) || g.Changed(a, 1, 7))
            throw new InvalidOperationException("Unexpected stage traffic");
        if (!g.Changed(a, 0, 8) || !g.Changed(a, 3, 8.05) ||
            g.Changed(a, 3, 8.14) || !g.Changed(a, 3, 8.19))
            throw new InvalidOperationException("Updated stage lost during retry");
        if (!g.Changed(a, 2, 9) || g.Changed(b, 2, 9.2) || g.Changed(b, 2, 11))
            throw new InvalidOperationException("Retry crossed a focus change");
        if (!g.Accept(a, 19) || g.Accept(a, 18) || g.Accept(a, 19) || !g.Accept(b, 18) ||
            g.Accept(a, double.NaN) || g.Accept(a, double.PositiveInfinity) || !g.Accept(a, 20))
            throw new InvalidOperationException("Stale or invalid vessel update");
        g.FocusLost();
        if (g.Changed(b, 0, 15) || g.Accept(a, 19))
            throw new InvalidOperationException("Lost focus erased temporal protection");
        g.Reset();
        if (!g.Accept(a, 0)) throw new InvalidOperationException("Prior session leaked");
        Console.WriteLine("PASS stage change, one retry, focus, freshness, session");
        return 0;
    }
}
