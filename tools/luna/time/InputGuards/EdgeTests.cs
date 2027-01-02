using System;
using System.Reflection;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;
using Nsp.Time;

namespace InputFixture
{
    public static class Tests
    {
        private static void Check(bool pass, string name)
        {
            if (!pass) throw new InvalidOperationException(name);
            Console.WriteLine("PASS " + name);
        }

        public static void Run()
        {
            var change=typeof(PartMenu).GetMethod("Change",BindingFlags.NonPublic|BindingFlags.Static);
            var owner=LockSystem.LockQuery.Owners;
            var v=FlightGlobals.ActiveVessel=new Vessel();
            var part=new Part{vessel=v,flightID=10};
            v.parts.Add(part);
            bool Editable(bool allowed) =>
                PartMenu.AllowButton(new UIPartActionButton{Part=part})==allowed &&
                (bool)change.Invoke(null,new object[]{new UIPartActionFieldItem{Part=part}})==allowed;

            var clock=new Wire.Frame();
            owner[v.id]="other";
            VesselCommon.IsSpectating=true;
            FlightKeys.Tick(clock);
            PartMenu.RefreshButtons(v,10);
            Check(FlightKeys.Joined==v.id && FlightKeys.Crew==2 && PartMenu.Observing &&
                UIPartActionController.Instance.displayDirty,"watch a split and display remote ignition");
            Check(Editable(false) && !ClockClient.ReportResources(v) && EngineHandoff.Calls==0,
                "observer cannot edit PAW, publish resources or seed engine state");
            owner.Remove(v.id);
            FlightKeys.Tick(clock);
            Check(FlightKeys.Joined==Guid.Empty && Editable(false) && !ClockClient.ReportResources(v),
                "no command between release and new grant");
            owner[v.id]="pilot";
            FlightKeys.Tick(clock);
            Check(Editable(false) && !ClockClient.ReportResources(v) && EngineHandoff.Calls==0,
                "spectator lock still pending removal");
            VesselCommon.IsSpectating=false;
            FlightKeys.Tick(clock);
            Check(Editable(true) && ClockClient.ReportResources(v) && EngineHandoff.Calls==1 &&
                FlightKeys.Joined==Guid.Empty,"new pilot recovers local controls and resource reports");
            ClockClient.Paused=true;
            Check(Editable(false) && !ClockClient.ReportResources(v),"pause blocks PAW and resources");
            ClockClient.Paused=false;
            owner[v.id]="other";
            v.mainThrottle=1;
            Check(Editable(false) && !ClockClient.ReportResources(v),"owner changed before spectator lock arrived");
            var other=FlightGlobals.ActiveVessel=new Vessel();
            owner[other.id]="pilot";
            Check(Editable(false) && !ClockClient.ReportResources(v) && ClockClient.ReportResources(other),
                "stale PAW after focus switch cannot edit another pilot's vessel");
            var set = new BaseEvent { name="SetAsTarget" };
            var clear = new BaseEvent { name="UnsetTarget" };
            var port = new ModuleDockingNode { part=part, evtSetAsTarget=set, evtUnsetTarget=clear };
            var row = new UIPartActionButton { Part=part, IsModule=true };
            Check(PartMenu.LocalTarget(row,port,set) && PartMenu.LocalTarget(row,port,clear) &&
                !PartMenu.LocalTarget(row,port,new BaseEvent { name="Undock" }) &&
                !PartMenu.LocalTarget(row,port,new BaseEvent { name="SetAsTarget" }) && Editable(false),
                "pilot can set a remote port target locally, not command it");
            VesselCommon.IsSpectating=true;
            Check(PartMenu.LocalTarget(row,port,set) && !PartMenu.AllowButton(row),"spectator navigation only");
            ClockClient.Paused=true;
            Check(!PartMenu.LocalTarget(row,port,set),"target paused");
            ClockClient.Paused=false; VesselCommon.IsSpectating=false;
            owner.Remove(v.id);
            Check(Editable(true),"unattended EVA interactions remain local");
            HighLogic.LoadedSceneIsFlight=false;
            Check(Editable(true),"editor remains available");
        }
    }
}
