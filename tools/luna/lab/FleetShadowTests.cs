using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Shadow = Nsp.Server.FleetShadow;
using Kind = Nsp.Server.FleetShadow.Kind;

public static partial class FleetLedgerTests
{
    private static byte[] Wire(Guid id, uint[] ids, string stage="Ready")
    {
        var text = new StringBuilder("pid = "+id.ToString("N")+"\nname = Private fixture 🚀\n");
        foreach (uint uid in ids)
            text.Append("PART\n{\nuid = "+uid+"\nMODULE\n{\nuid = 999\nstate = "+stage+"\n}\n}\n");
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static void Feed(Shadow s, Guid id, double ut, int start, int count, string stage="Ready")
    {
        var payload = Wire(id,Range(start,count),stage);
        int n = payload.Length;
        Array.Resize(ref payload,n+8);
        payload[n]=255; // trailing garbage outside NumBytes must be ignored
        s.Proto(id,ut,payload,n);
        Array.Clear(payload,0,payload.Length); // simulated pooled buffer reuse
    }

    private static void DuplicateAndReordered()
    {
        var logs = new List<string>();
        var s = new Shadow(logs.Add);
        Feed(s,A,1,1,3); Feed(s,B,1,4,3);
        Feed(s,A,11,1,6,"Docked (docker)");
        Check(s.Transitions==0,"Proto without intent");
        s.Signal(Kind.Couple,A,B,1,4,10);
        s.Signal(Kind.Couple,A,B,1,4,10);
        Check(s.Transitions==1 && s.Duplicates==1,"Duplicate couple");
        s.Signal(Kind.Undock,A,C,4,0,15);
        Feed(s,C,16,4,3); Feed(s,A,14,1,3);
        Feed(s,A,16,1,3,"Disengage");
        Check(s.Transitions==1,"Old or transient split");
        Feed(s,A,17,1,3);
        Feed(s,A,18,1,3); s.Signal(Kind.Undock,A,C,4,0,15);
        Check(s.Transitions==2 && s.Duplicates==2,"Duplicate split");
        Check(logs.Last().Contains("revision=2 parts=6->3+3") && logs.All(x=>
            !x.Contains("Private") && !x.Contains(A.ToString("N")) && !x.Contains(A.ToString("D"))),
            "Unexpected evidence or sensitive output");
    }

    private static void Independent()
    {
        var s=new Shadow(_=>{});
        Feed(s,A,1,1,17); Feed(s,C,1,30,3); Feed(s,D,1,33,3);
        s.Signal(Kind.Decouple,A,B,6,0,5);
        s.Signal(Kind.Couple,C,D,30,33,20);
        Feed(s,B,6,6,12); Feed(s,C,21,30,6);
        Check(s.Transitions==1,"Blocked independent lineage");
        Feed(s,A,8,1,5);
        Check(s.Transitions==2,"Timestamp from unrelated group suppressed split");
        s.Signal(Kind.Undock,C,B,33,0,22);
        Feed(s,B,23,33,3); Feed(s,C,23,30,3);
        Check(s.Transitions==2,"Foreign vessel ID reused");
    }

    private static void InvalidSamples()
    {
        var s=new Shadow(_=>{});
        Feed(s,A,0,1,17); Feed(s,A,8,1,5);
        s.Signal(Kind.Decouple,A,B,6,0,7);
        Feed(s,B,6,6,12); Feed(s,B,9,5,12); Feed(s,B,10,7,12);
        Feed(s,B,11,6,12,"Acquire (dockee)"); Feed(s,B,18,6,12);
        var bytes=Wire(C,Range(6,12));
        s.Proto(B,8,bytes,bytes.Length);
        bytes=Wire(B,Range(6,12));
        s.Proto(B,8,bytes,bytes.Length+1);
        s.Proto(B,8,bytes,bytes.Length-5);
        Check(s.Transitions==0,"Mixed, stale, incomplete or wrong vessel");
        Feed(s,B,9,6,12);
        Check(s.Transitions==1,"Rejected valid retransmission after bad data");
    }

    private static void AsymmetricSizes()
    {
        foreach(var sizes in new[]{(1,1),(1,5),(3,14),(12,5),(2,109),(127,1025)})
        {
            var (left,right)=sizes;
            int count=left+right;
            var log=new List<string>();
            var s=new Shadow(log.Add);
            Feed(s,A,0,1,left);
            Feed(s,B,0,left+1,right);
            Feed(s,A,3,1,count); // post-image before intent at equal UT
            s.Signal(Kind.Couple,A,B,1,(uint)count,3);
            Check(s.Transitions==1 && log.Last().EndsWith("parts="+left+"+"+right+"->"+count),
                  "Unrecognized merge sizes "+sizes);
            s.Signal(Kind.Undock,A,C,1,0,5);
            Feed(s,C,6,1,left);
            Feed(s,A,6,left+1,right);
            Check(s.Transitions==2 && log.Last().EndsWith("parts="+count+"->"+right+"+"+left),
                  "Unrecognized split sizes "+sizes);
            s.Signal(Kind.Couple,A,C,(uint)count,1,7);
            Feed(s,A,6,1,count);
            Check(s.Transitions==2,"Old full snapshot confirmed a new event");
            Feed(s,A,8,1,count);
            s.Signal(Kind.Decouple,A,D,2,0,9);
            Feed(s,A,10,1,1);
            Feed(s,D,10,2,count-1);
            s.Signal(Kind.Decouple,A,D,2,0,9);
            Check(s.Transitions==4 && s.Duplicates==1,"Repeated merge and new partition "+sizes);
        }
    }

    private static void WrongUnion()
    {
        var s=new Shadow(_=>{});
        void Push(Guid ship, double ut, params uint[] ids)
        {
            var bytes=Wire(ship,ids);
            s.Proto(ship,ut,bytes,bytes.Length);
        }
        Push(A,0,11,37); Push(B,0,53,21,9,8);
        s.Signal(Kind.Couple,A,B,11,53,1);
        Push(A,2,11,37,53,21,9,9); // six entries but a repeated part
        Push(A,3,11,37,53,21,9,7); // valid count, foreign UID
        Check(s.Transitions==0,"Wrong union accepted");
        Push(A,4,8,11,37,53,9,21);
        s.Signal(Kind.Decouple,A,C,53,0,5);
        Push(C,6,53,21); Push(A,6,21,37,8,9); // overlap
        Push(A,6,53,11,37,8); Push(C,6,9,21); // pin on wrong vessel
        Check(s.Transitions==1,"Overlapping outputs or wrong child accepted");
        Push(A,7,37,9,8,11);
        Check(s.Transitions==2,"Non-contiguous split not observed");
        s.Signal(Kind.Couple,A,C,37,53,3);
        Push(A,8,8,11,37,53,9,21);
        Check(s.Transitions==2,"Late event replayed a previous transition");

        var t=new Shadow(_=>{});
        Feed(t,A,0,1,9);
        Feed(t,A,1,1,2);
        t.Signal(Kind.Undock,A,B,3,0,2);
        Feed(t,A,3,1,2);
        Feed(t,B,3,3,7);
        Check(t.Transitions==0,"Reused obsolete parent after a newer pre-event inventory");

        var u=new Shadow(_=>{});
        Feed(u,A,0,1,2); Feed(u,B,0,4,1); Feed(u,C,0,3,1);
        u.Signal(Kind.Couple,A,B,2,4,1);
        Feed(u,A,2,1,2); // cancelled approach to B
        u.Signal(Kind.Couple,A,C,2,3,3);
        Feed(u,A,4,1,3);
        Check(u.Transitions==1,"An unconfirmed intent reserved a vehicle");
    }

    private static void SizeBoundary()
    {
        var s=new Shadow(_=>{});
        Feed(s,A,0,1,65535);
        Feed(s,B,0,65536,2);
        s.Signal(Kind.Couple,A,B,1,65536,1);
        Feed(s,A,2,1,65537);
        Check(s.Transitions==0 && s.BufferedParts==65537,"Oversize group or sample accepted");
        Feed(s,C,0,65536,1);
        s.Signal(Kind.Couple,A,C,1,65536,1);
        Feed(s,A,2,1,65536);
        Check(s.Transitions==1,"Rejected an exact 65536-part partition");
    }

    public static int RunShadow()
    {
        DuplicateAndReordered();
        Independent();
        InvalidSamples();
        AsymmetricSizes();
        WrongUnion();
        SizeBoundary();
        return 6;
    }
}
