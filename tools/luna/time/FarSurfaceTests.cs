using System;
using LmpClient.Nsp;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.Systems.VesselUpdateSys;

public class CelestialBody {}
public class OrbitDriver
{
    public enum UpdateMode { TRACK_Phys, UPDATE, IDLE }
    public UpdateMode updateMode=UpdateMode.UPDATE;
    public int changed;
    public void SetOrbitMode(UpdateMode next) { changed++; updateMode=next; }
}
public class Vessel
{
    public enum Situations { FLYING, LANDED, SPLASHED, PRELAUNCH, ORBITING }
    public Guid id=Guid.NewGuid();
    public bool loaded, Landed, Splashed, packed=true;
    public bool LandedOrSplashed => Landed || Splashed;
    public Situations situation;
    public OrbitDriver orbitDriver=new OrbitDriver();
    public CelestialBody mainBody=new CelestialBody();
}
public static class FlightGlobals
{
    public static Vessel ActiveVessel, Other;
    public static Vessel FindVessel(Guid id)=>Other.id==id ? Other : null;
}
public static class HighLogic { public static bool LoadedSceneIsFlight=true; }
namespace LmpClient.Nsp
{
    public class ClockClient
    {
        public static ClockClient Current=new ClockClient();
        public static bool HasClock=true, Paused;
        public int Rate=1;
        public long Session=1;
    }
}
namespace LmpClient.VesselUtilities
{
    public static class VesselCommon
    {
        public static bool local;
        public static bool DoVesselChecks(Guid id)=>!local;
    }
}
namespace LmpClient.Systems.VesselPositionSys
{
    public class VesselPositionUpdate
    {
        public Guid VesselId;
        public int SubspaceId;
        public CelestialBody Body;
        public double GameTimeStamp;
    }
}
namespace LmpClient.Systems.VesselUpdateSys
{
    public class VesselUpdate
    {
        public Guid VesselId;
        public double GameTime;
        public string Situation;
        public bool Landed,Splashed;
        public int Stage;
    }
}
public static class FarSurfaceTests
{
    private static void Check(bool ok,string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }
    public static void Run()
    {
        var v=FlightGlobals.Other=new Vessel();
        var driver=v.orbitDriver;
        void Fast(double ut,bool ground,bool water=false)
        {
            v.Landed=ground; v.Splashed=water;
            FarSurface.Position(v,new VesselPositionUpdate {VesselId=v.id, Body=v.mainBody, GameTimeStamp=ut});
        }
        VesselUpdate Slow(double ut,bool ground)
        {
            var m=new VesselUpdate {VesselId=v.id,GameTime=ut,Landed=ground,Situation=ground?"LANDED":"FLYING",Stage=3};
            FarSurface.Protect(m);
            return m;
        }
        Fast(100,false);
        Fast(101,true); Fast(101,true);
        Check(v.Landed && driver.updateMode==OrbitDriver.UpdateMode.IDLE && driver.changed==1,"Landing waited for slow mode");
        var previous=Slow(100.5,false);
        Check(previous.Situation=="LANDED" && previous.Landed && previous.Stage==3,"Late metadata erased landing");
        Fast(100,false);
        Check(v.Landed && driver.changed==1,"Late position erased landing");
        Fast(102,false);
        Check(!v.Landed && driver.updateMode==OrbitDriver.UpdateMode.UPDATE && driver.changed==2,"Did not leave IDLE");
        Check(Slow(102,true).Situation=="FLYING" && !Slow(101,true).Landed,"Old metadata re-landed craft");
        Fast(103,false,true);
        Check(driver.changed==3 && Slow(102,true).Situation=="SPLASHED","Splashdown not protected");
        Check(Slow(104,false).Situation=="FLYING","Newer takeoff suppressed");
        Fast(103,false,true);
        Check(!v.LandedOrSplashed && driver.changed==4,"Delayed splashdown after takeoff");
        ClockClient.Current.Session++;
        Fast(2,true);
        Check(v.Landed && driver.changed==5,"New session inherited stale timestamp");
        FarSurface.Reset();
        Check(!Slow(1,false).Landed,"Reset did not clear history");
        Fast(0.8,true);
        Check(!v.Landed && driver.updateMode==OrbitDriver.UpdateMode.UPDATE,"Older position beat initial metadata");
        Fast(1.0,true);
        Check(v.Landed && driver.updateMode==OrbitDriver.UpdateMode.IDLE,"Fast position lost time tie");
        v=FlightGlobals.Other=new Vessel(); driver=v.orbitDriver;
        v.loaded=true; Fast(10,true); v.loaded=false;
        v.packed=false; Fast(11,true); v.packed=true;
        FlightGlobals.ActiveVessel=v; Fast(12,true); FlightGlobals.ActiveVessel=null;
        ClockClient.Paused=true; Fast(13,true); ClockClient.Paused=false;
        ClockClient.Current.Rate=2; Fast(14,true); ClockClient.Current.Rate=1;
        LmpClient.VesselUtilities.VesselCommon.local=true; Fast(15,true); LmpClient.VesselUtilities.VesselCommon.local=false;
        v.situation=Vessel.Situations.PRELAUNCH; Fast(16,true);
        v.situation=Vessel.Situations.ORBITING; Fast(17,true);
        Check(driver.changed==0,"Out-of-scope craft was changed");
        Console.WriteLine("PASS remote packed landing, takeoff, splash, stale updates, session and scope");
    }
}
