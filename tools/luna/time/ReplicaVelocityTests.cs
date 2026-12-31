using System;
using LmpClient.Nsp;

// One axis is enough to check the three velocity terms and call routing.
internal struct Vector3d
{
    public double value;
    public static Vector3d zero => new Vector3d();
    public static Vector3d operator -(Vector3d a,Vector3d b) => new Vector3d { value=a.value-b.value };
}
namespace UnityEngine
{
    internal struct Vector3
    {
        public double value;
        public static Vector3 zero => new Vector3();
        public static explicit operator Vector3(Vector3d v) => new Vector3 { value=v.value };
    }
}
internal static class Krakensbane
{
    public static Vector3d GetFrameVelocity() => new Vector3d { value=5 };
}
internal sealed class TestBody
{
    public bool inverseRotation;
    public Vector3d getRFrmVel(double x) => new Vector3d { value=2*x };
}
internal sealed class TestOrbit
{
    public TestBody referenceBody = new TestBody();
    public Vector3d GetVel() => new Vector3d { value=38 };
}
internal sealed class TestShip
{
    public bool packed=true, LandedOrSplashed;
}
internal sealed class TestRb
{
    public bool isKinematic=true;
    public double position=4;
}
internal sealed class Part
{
    public TestShip vessel = new TestShip();
    public TestRb rb = new TestRb(), servoRb, partTransform = new TestRb();
    public TestOrbit orbit = new TestOrbit();
    public UnityEngine.Vector3 vel;
    public int calls;
    public void ResumeVelocity() => calls++;
}
public static class ReplicaVelocityTests
{
    private static void Check(bool result)
    {
        if (!result) throw new Exception("Incorrect replica velocity path");
    }
    public static void Run()
    {
        var p = new Part();
        ReplicaVelocity.Refresh(p);
        Check(p.calls==0 && p.vel.value==33);
        p.orbit.referenceBody.inverseRotation=true;
        ReplicaVelocity.Refresh(p);
        Check(p.calls==0 && p.vel.value==25);
        p.vessel.LandedOrSplashed=true;
        p.orbit=null;
        ReplicaVelocity.Refresh(p);
        Check(p.calls==0 && p.vel.value==0);
        p.vessel.packed=false;
        ReplicaVelocity.Refresh(p);
        Check(p.calls==1);
        p.vessel.packed=true;
        p.rb.isKinematic=false;
        ReplicaVelocity.Refresh(p);
        Check(p.calls==2);
        p.rb.isKinematic=true;
        p.servoRb=new TestRb();
        ReplicaVelocity.Refresh(p);
        Check(p.calls==3);
        p.servoRb=null;
        p.rb=null;
        ReplicaVelocity.Refresh(p);
        Check(p.calls==4);
        Console.WriteLine("PASS packed replica velocity, rotating frame, docking and servo routing");
    }
}
