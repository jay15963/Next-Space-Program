using System;
using LmpClient.Nsp;

namespace Waterfall
{
    public sealed class ThrottleController
    {
        public bool overridden { get; set; }
        public float overrideValue { get; set; }
        public float[] Values = new float[1];
        public float[] Get() { return Values; }
    }

    public sealed class ModuleWaterfallFX
    {
        public string moduleID = "swivelFX";
        public ThrottleController Controller = new ThrottleController();
        public int Wakes;
        public ThrottleController FindController(string name) { return name == "throttle" ? Controller : null; }
        public void SetControllerValue(string name, float value)
        {
            if (name != "throttle" || value != 0f) throw new Exception("Unexpected controller wake");
            ++Wakes;
        }
    }
}

public static class WaterfallDriveTests
{
    static void Expect(bool ok) { if (!ok) throw new Exception("Waterfall binding failed"); }
    public static int Main()
    {
        var fx = new Waterfall.ModuleWaterfallFX();
        const string id = "swivelFX";
        Expect(WaterfallDrive.Bind(null, id) == null && WaterfallDrive.Bind(new object(), id) == null);
        Expect(WaterfallDrive.Bind(fx, "terrierFX") == null);
        var c = fx.Controller;
        fx.Controller = null;
        Expect(WaterfallDrive.Bind(fx, id) == null);
        fx.Controller = c;
        c.Values = new float[2];
        Expect(WaterfallDrive.Bind(fx, id) == null);
        c.Values = new float[1];
        c.overridden = true;
        Expect(WaterfallDrive.Bind(fx, id) == null);
        c.overridden = false;
        c.overrideValue = .23f;
        var d = WaterfallDrive.Bind(fx, id);
        Expect(!d.Show(0) && !d.Show(1.1f) && !d.Show(float.NaN) && !c.overridden);
        Expect(d.Show(.4f) && c.overridden && c.overrideValue == .4f);
        Expect(d.Show(1f) && c.overrideValue == 1f);
        d.Release();
        d.Release();
        Expect(!c.overridden && c.overrideValue == .23f && fx.Wakes == 1);
        Expect(d.Show(.5f));
        c.overrideValue = .2f;
        Expect(!d.Show(.7f));
        d.Release();
        Expect(c.overridden && c.overrideValue == .2f && fx.Wakes == 1);
        return 0;
    }
}
