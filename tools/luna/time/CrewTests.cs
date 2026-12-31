using System;
using Nsp.Time;

public static class CrewTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private const ulong Shift = 1UL << 6, Ctrl = 1UL << 7, Stage = 1UL << 22;
    private static readonly Guid Ship = Guid.NewGuid();

    private static KeySample Keys(long id, long seq, ulong keys, long focus = 1) =>
        new KeySample { Session = id, Seq = seq, Focus = focus, Vessel = Ship,
                        Revision = 5, Stamp = 10, Keys = keys };

    private static ulong Read(Contribution a, Contribution b, int count = 2)
    {
        int pilots = 0;
        ulong held = 0;
        a.Combine(Ship, ref held, ref pilots);
        b.Combine(Ship, ref held, ref pilots);
        Check(pilots == count, "Wrong crew size");
        return held;
    }

    private static void Pair(bool reverse, ulong second)
    {
        var a = new Contribution();
        var b = new Contribution();
        Action first = () => Check(a.Accept(Keys(10, 1, Shift), 10, 4, 5, 11, 0), "A rejected");
        Action last = () => Check(b.Accept(Keys(11, 1, second), 11, 4, 5, 11, 0), "B rejected");
        if (reverse) { last(); first(); } else { first(); last(); }
        Check(Read(a,b) == (Shift | second), "Arrival order won");
        var release = reverse ? b : a;
        long id = reverse ? 11 : 10;
        Check(release.Accept(Keys(id, 2, 0), id, 4, 5, 12, .1), "Release");
        Check(!release.Accept(Keys(id, 1, Shift), id, 4, 5, 13, .2), "Reordered hold");
        Check(Read(a,b) == (reverse ? Shift : second), "Lost hold");
        Check(!release.Accept(Keys(id + 1, 3, Shift), id, 4, 5, 14, .3), "Foreign session");
        Check(!release.Accept(Keys(id, 4, Shift), id, 6, 7, 14, .3), "Pre-pause input");
        Check(!release.Accept(Keys(id, 4, Shift), id, 1, 5, 20000000, .3), "Stale clock");
        var changed = Keys(id, 5, Ctrl, 3);
        changed.Vessel = Guid.NewGuid();
        Check(release.Accept(changed, id, 4, 5, 14, .3), "Switch");
        Check(!release.Accept(Keys(id, 6, Shift), id, 4, 5, 14, .4), "Old focus");
        Check(Read(a,b,1) == (reverse ? Shift : second), "Cross-vessel leak");
        a.Expire(.46); b.Expire(.46);
        Check(Read(a,b,0) == 0, "Key stuck after timeout");
        a.Clear(); b.Clear();
        Check(!release.Accept(changed, id, 4, 5, 14, .5), "Stale duplicate after clear");
    }

    public static int Main()
    {
        foreach (var reversed in new[]{false,true})
            foreach (var other in new[]{Shift,Ctrl}) Pair(reversed,other);
        var board = new JointKeyboard();
        board.Set(Shift | Stage); board.Set(Stage); board.Advance();
        Check(board.Down == (Stage|Shift) && board.Up == Shift && board.Held == Stage, "Short tap");
        board.Set(Stage); board.Advance();
        Check(board.Down == 0 && board.Up == 0 && board.Held == Stage, "Double staging");
        board.Set(0); board.Advance();
        Check(board.Up == Stage && board.Held == 0, "Release");
        board.Set(Stage); board.Reset(); board.Advance();
        Check((board.Up | board.Down | board.Held) == 0, "Pending input after reset");
        // Flight 80. Unity saw one physical press and a delayed copy after
        // its 450 ms shared-input lease had expired. A new, independent press
        // after neutral must still work, even without a full keyboard release.
        const ulong abort=1UL<<28, brakes=1UL<<26, sas=1UL<<20;
        const ulong analog=Shift|Ctrl|sas|brakes;
        var recovery = new KeyReentry();
        recovery.Timeout();
        board.Reset();
        board.Set(recovery.Filter(Stage|analog));board.Advance();
        Check(board.Down==analog && board.Held==analog,"old stage after timeout or lost continuous control");
        Check(recovery.Filter(Stage|abort|analog)==(abort|analog),"unrelated action lost");
        Check(recovery.Filter(analog)==analog && recovery.Filter(Stage|analog)==(Stage|analog),
            "release and new stage");
        recovery.Remember(Stage);
        Check(recovery.Filter(Stage|Ctrl)==Ctrl,"solo echo");
        recovery.Reset();
        Check(recovery.Filter(Stage)==Stage,"blocked after focus reset");
        foreach(bool explicitExpiry in new[]{true,false})
        {
            var missing=new Contribution();
            var active=new Contribution();
            var friend=new Contribution();
            Check(missing.Accept(Keys(10,1,Stage|abort|Shift),10,4,5,11,0),"missing pilot");
            Check(active.Accept(Keys(11,1,Ctrl),11,4,5,11,.36) &&
                  friend.Accept(Keys(12,1,0),12,4,5,11,.36),"active pilots");
            if(explicitExpiry) Check(missing.Expire(.46),"omitted expiry");
            Check(missing.Accept(Keys(10,2,Stage|abort|Shift),10,4,5,11,.65),"returning pilot");
            var merged=Read(missing,active);int count=2;
            friend.Combine(Ship,ref merged,ref count);
            Check(count==3 && merged==(Shift|Ctrl),"expired third pilot repeated stage or abort");
            Check(!missing.Accept(Keys(10,1,0),10,4,5,11,.66),"stale release");
            Check(missing.Accept(Keys(10,3,Stage),10,4,5,11,.67) &&
                  Read(missing,active)==Ctrl,"stage before release");
            Check(missing.Accept(Keys(10,4,0),10,4,5,11,.68) &&
                  missing.Accept(Keys(10,5,Stage),10,4,5,11,.69) &&
                  Read(missing,active)==(Stage|Ctrl),"lost fresh press");
            missing.Clear();
            Check(missing.Accept(Keys(10,6,Stage,2),10,4,5,11,.70) &&
                  Read(missing,active)==(Stage|Ctrl),"leak to new focus");
        }
        var packet = Keys(1, 1, Stage);
        var wire = packet.Encode();
        Check(wire.Length == KeySample.Bytes && KeySample.Parse(wire, wire.Length, false).Keys == Stage, "Wire");
        for (int i=0; i<wire.Length; i++) Check(KeySample.Parse(wire, i, false)==null, "Truncated input");
        Check(KeySample.Parse(wire, wire.Length, true) == null, "Unexpected direction");
        packet.Crew = 2;
        Check(KeySample.Parse(packet.Encode(), wire.Length, false) == null, "Forged crew count");
        Check(KeySample.Parse(packet.Encode(), wire.Length, true).Vessel == Ship, "Reply");
        packet.Keys = 1UL << 41;
        Check(KeySample.Parse(packet.Encode(), wire.Length, true) == null, "Invalid binding");
        Console.WriteLine("PASS shared keyboard, order, release, stale sessions, focus, single stage and wire");
        return 0;
    }
}
