// T11. One synthetic PilotoB using Luna's own protocol. Never opens a public
// endpoint, claims locks, writes ships or reconnects automatically.
// Visitor offline <flight-dir>  parse two local captures without a network
// Visitor refused              require the exact pre-authentication refusal
// Visitor returned [flight-dir] require the orbit and landing after manual join
// Visitor reloaded <flight-dir> verify a freshly restarted server, alone
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data;
using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using LmpCommon.Time;
using Nsp.Time;
using Hull=Server.System.Vessel.Classes.Vessel;

internal static class Visitor
{
    private const string Refusal="O host está recuperando um estágio com FMRS. Aguarde o aviso dele e tente entrar de novo.";
    private static readonly ClientMessageFactory Out=new ClientMessageFactory();
    private static readonly ServerMessageFactory In=new ServerMessageFactory();
    private static readonly Stopwatch Watch=Stopwatch.StartNew();
    private static readonly Dictionary<Guid,Hull> Fleet=new();
    private static NetClient net;
    private static Wire.Frame frame;
    private static bool admitted, connected, disconnected, asking, leaving;
    private static string reason;
    private static Guid primary, stage;
    private static long sequence;
    private static double heartbeat;
    private static double Now=>Watch.Elapsed.TotalSeconds;
    private static void Need(bool ok,string issue) { if (!ok) throw new InvalidOperationException(issue); }

    private static Hull Snapshot(string dir,string name)
    {
        var text=File.ReadAllText(Path.Combine(dir,"t11-"+name+".txt")).Trim();
        if (text.StartsWith("VESSEL",StringComparison.Ordinal) || text.StartsWith("{",StringComparison.Ordinal))
            text=text[(text.IndexOf('{')+1)..^1].Trim();
        return new Hull(text);
    }

    private static string Field(Hull v,string key)=>v.Fields.GetSingle(key)?.Value;
    private static Guid Id(Hull v)=>Guid.Parse(Field(v,"pid"));
    private static uint[] Parts(Hull v)=>v.Parts.GetAllValues().Select(p=>uint.Parse(p.Fields.GetSingle("uid").Value)).OrderBy(id=>id).ToArray();
    private static Hull origin, split, final;
    private static double Fuel(Hull vessel,string name)
    {
        var amounts=System.Text.RegularExpressions.Regex.Matches(vessel.ToString(),
            @"(?m)^\s*name = "+name+@"\s+amount = (\S+)");
        Need(amounts.Count>0,"no "+name);
        return amounts.Cast<System.Text.RegularExpressions.Match>()
            .Sum(m=>double.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture));
    }
    private static void LoadReferences(string dir)
    {
        origin=Snapshot(dir,"primary"); split=Snapshot(dir,"stage"); final=Snapshot(dir,"final");
        primary=Id(origin); stage=Id(split);
        Need(primary!=stage && primary!=Guid.Empty && stage!=Guid.Empty,"invalid reference ids");
    }

    private static bool Complete()
    {
        if (origin!=null) return Fleet.ContainsKey(primary) && Fleet.ContainsKey(stage);
        var high=Fleet.Where(p=>Field(p.Value,"sit")=="ORBITING" && Parts(p.Value).Length==5).ToArray();
        var low=Fleet.Where(p=>Field(p.Value,"sit")=="LANDED" && Parts(p.Value).Length==12).ToArray();
        if (high.Length!=1 || low.Length!=1) return false;
        primary=high[0].Key; stage=low[0].Key;
        return true;
    }

    private static void Verify()
    {
        Need(Complete(),"could not identify both test ships");
        var a=Fleet[primary]; var b=Fleet[stage];
        Need(Id(a)==primary && Id(b)==stage && Field(a,"sit")=="ORBITING" &&
            Field(b,"sit")=="LANDED" && Field(b,"landed")=="True","incorrect vessel state");
        var all=Parts(a).Concat(Parts(b)).ToArray();
        Need(Parts(a).Length==5 && Parts(b).Length==12 && all.All(u=>u!=0) && all.Distinct().Count()==17,"part duplication or loss");
        if (origin!=null) Need(Parts(a).SequenceEqual(Parts(origin)) && Parts(b).SequenceEqual(Parts(split)),"changed flight ids");
        if (origin!=null)
        {
            foreach(var key in new[]{"LiquidFuel","Oxidizer"})
            {
                Need(Math.Abs(Fuel(a,key)-Fuel(origin,key))<0.001,"primary "+key+" drift");
                Need(Math.Abs(Fuel(b,key)-Fuel(final,key))<0.001,"booster "+key+" drift");
            }
            Console.WriteLine("PASS T11 both propellant totals match flight to 0.001");
        }
        foreach(var p in Fleet.Where(x=>x.Key!=primary && x.Key!=stage))
            Need(!Parts(p.Value).Intersect(all).Any(),"duplicate part on third vessel");
        Console.WriteLine("Primary ORBITING n=5, booster LANDED n=12, 17 unique flight IDs, matched reference="+(origin!=null));
    }

    private static void Send(IMessageBase msg)
    {
        msg.Data.SentTime=LunaNetworkTime.UtcNow.Ticks;
        var packet=net.CreateMessage(msg.GetMessageSize());
        msg.Serialize(packet);
        net.SendMessage(packet,msg.NetDeliveryMethod,msg.Channel);
        net.FlushSendQueue();
    }

    private static void Command(bool depart)
    {
        var bytes=new Wire.Command { Session=frame.Session, Revision=frame.Revision, Seq=++sequence,
            Rate=depart?1:0, Reason=depart?Wire.Leaving:0, Alarm=double.PositiveInfinity,
            Vessel=Guid.Empty, Warning=depart?0:frame.Warning }.Encode();
        var msg=Out.CreateNewMessageData<ModMsgData>();
        msg.ModName=Wire.Channel; msg.Reliable=true; msg.Relay=false; msg.Data=bytes; msg.NumBytes=bytes.Length;
        Send(Out.CreateNew<ModCliMsg>(msg));
        heartbeat=Now+0.4;
    }

    private static void Pump()
    {
        while (net.ReadMessage(out var packet))
        {
            try
            {
                if (packet.MessageType==NetIncomingMessageType.StatusChanged)
                {
                    var state=(NetConnectionStatus)packet.ReadByte();
                    if (state==NetConnectionStatus.Connected) connected=true;
                    if (state==NetConnectionStatus.Disconnected) { disconnected=true; reason=packet.ReadString(); }
                }
                if (packet.MessageType!=NetIncomingMessageType.Data) continue;
                var m=In.Deserialize(packet,LunaNetworkTime.UtcNow.Ticks);
                if (m==null) continue;
                if (m.Data is HandshakeReplyMsgData hello)
                {
                    Need(hello.Response==HandshakeReply.HandshookSuccessfully,"handshake error "+hello.Response);
                    admitted=true;
                }
                if (m.Data is ModMsgData mod && mod.ModName==Wire.Channel && mod.Reliable && !mod.Relay)
                {
                    var f=Wire.Frame.Parse(mod.Data,mod.NumBytes);
                    if (f!=null && (frame==null || frame.Serial<f.Serial)) frame=f;
                }
                if (asking && m.Data is VesselProtoMsgData p && p.GameTime==0)
                    Fleet[p.VesselId]=new Hull(Encoding.UTF8.GetString(p.Data,0,p.NumBytes));
            }
            finally { net.Recycle(packet); }
        }
        if (!leaving && !disconnected && frame!=null && sequence>0 && Now>=heartbeat) Command(false);
    }

    private static void Until(Func<bool> done,double seconds,string label)
    {
        var deadline=Now+seconds;
        while (true)
        {
            Pump();
            if (done()) return;
            Need(!disconnected,"connection closed unexpectedly at "+label);
            Need(Now<deadline,"timeout at "+label);
            Thread.Sleep(10);
        }
    }

    private static void Connect(bool refusal,bool reloaded=false)
    {
        net=new NetClient(new NetPeerConfiguration("LMP") {
            LocalAddress=IPAddress.Loopback, PingInterval=0.5f, ConnectionTimeout=12
        });
        net.Start();
        try
        {
            net.Connect(new IPEndPoint(IPAddress.Loopback,8800));
            Until(()=>connected,8,"transport");
            var h=Out.CreateNewMessageData<HandshakeRequestMsgData>();
            h.PlayerName="PilotoB"; h.UniqueIdentifier="qa-PilotoB"; h.KspVersion="1.13.0";
            Send(Out.CreateNew<HandshakeCliMsg>(h));
            Until(()=>disconnected || (admitted && frame!=null),8,"admission");
            if (refusal)
            {
                Need(disconnected && !admitted && frame==null && reason==Refusal,"did not receive expected FMRS pre-admission refusal");
                Console.WriteLine("PASS T11 pre-auth refusal: "+Refusal);
                return;
            }
            Need(admitted && frame!=null && frame.Players==(reloaded?1:2),"unexpected number of players");
            Command(false);
            Until(()=>frame.Ack>=1,4,"observer membership");
            var sync=Out.CreateNewMessageData<VesselSyncMsgData>();
            sync.VesselIds=Array.Empty<Guid>(); sync.VesselsCount=0;
            asking=true;
            Send(Out.CreateNew<VesselCliMsg>(sync));
            Until(Complete,9,"vessel synchronization");
            var collect=Now+0.35;
            Until(()=>Now>=collect,1,"remaining ships");
            Verify();
            Console.WriteLine("PASS T11 guest joined manually, UT="+frame.Ut.ToString("R",CultureInfo.InvariantCulture));
        }
        finally
        {
            try
            {
                if (frame!=null && !disconnected)
                {
                    leaving=true;
                    if (sequence==0) Command(false);
                    Command(true);
                    Until(()=>frame.Ack>=sequence,3,"voluntary departure");
                    Console.WriteLine("PASS T11 departure acknowledged");
                }
            }
            finally { net.Shutdown("Quit game"); Thread.Sleep(350); }
        }
    }

    public static int Main(string[] args)
    {
        try
        {
            Need(args.Length==1 || args.Length==2,"use offline <dir>, refused, returned [dir] or reloaded <dir>");
            if (args.Length==2) LoadReferences(args[1]);
            if (args[0]=="offline" && args.Length==2)
            {
                Fleet.Add(primary,origin);
                Fleet.Add(stage,Snapshot(args[1],"final"));
                Verify();
                Console.WriteLine("PASS T11 offline captures only");
            }
            else if (args[0]=="refused" && args.Length==1) Connect(true);
            else if (args[0]=="returned") Connect(false);
            else if (args[0]=="reloaded" && args.Length==2) Connect(false,true);
            else throw new InvalidOperationException("unknown mode");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine("T11 visitor: "+e.Message); return 1; }
    }
}
