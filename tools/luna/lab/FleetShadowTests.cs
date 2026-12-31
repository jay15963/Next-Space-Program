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

    public static int RunShadow()
    {
        DuplicateAndReordered();
        Independent();
        InvalidSamples();
        return 3;
    }
}
