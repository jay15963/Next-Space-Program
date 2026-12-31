using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using LunaConfigNode.CfgNode;
using Server.Client;
using Server.Context;
using Server.Message;
using Server.System;

// Test the real server Sync handler in an offline process. Do not construct a
// ClientStructure normally: its constructor starts the send worker.
internal static class ReadbackTests
{
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static void Require(bool ok,string label) { if(!ok)throw new InvalidDataException(label); }
    static string Value(ConfigNode node,string key)=>node.GetValues(key).Single().Value;

    static ClientStructure Mailbox()
    {
        var c=(ClientStructure)RuntimeHelpers.GetUninitializedObject(typeof(ClientStructure));
        var queue=typeof(ClientStructure).GetField("<SendMessageQueue>k__BackingField",BindingFlags.NonPublic|BindingFlags.Instance);
        queue.SetValue(c,new ConcurrentQueue<IServerMessageBase>());
        c.PlayerName="OfflineLab";
        Require(c.SendThread==null&&c.Connection==null,"unexpected transport");
        return c;
    }

    // The real payload header and QuickLZ paths work entirely on buffers.
    static IMessageBase RoundTrip(IMessageBase msg,FactoryBase factory)
    {
        var output=(NetOutgoingMessage)Activator.CreateInstance(typeof(NetOutgoingMessage),true);
        output.Data=new byte[256];
        msg.Serialize(output);
        var input=(NetIncomingMessage)Activator.CreateInstance(typeof(NetIncomingMessage),true);
        input.Data=output.Data.ToArray();
        input.LengthBits=output.LengthBits;
        var read=factory.Deserialize(input,1);
        Require(!read.VersionMismatch&&input.Position==input.LengthBits,"message did not round-trip");
        return read;
    }

    static Dictionary<Guid,string> Fetch(params Guid[] known)
    {
        var client=Mailbox();
        var factory=ServerContext.ClientMessageFactory;
        var sync=factory.CreateNewMessageData<VesselSyncMsgData>();
        sync.VesselIds=known.ToArray();sync.VesselsCount=known.Length;
        var request=(IClientMessageBase)RoundTrip(factory.CreateNew<VesselCliMsg>(sync),factory);
        new VesselMsgReader().HandleMessage(client,request);
        var result=new Dictionary<Guid,string>();
        while(client.SendMessageQueue.TryDequeue(out var message))
        {
            var src=(VesselProtoMsgData)message.Data;
            string expected=VesselStoreSystem.GetVesselInConfigNodeFormat(src.VesselId);
            int bytes=Utf8.GetByteCount(expected);
            Require(src.NumBytes==bytes&&src.Data.Length>=bytes,"server did not count UTF-8 bytes");
            var msg=(VesselProtoMsgData)RoundTrip(message,ServerContext.ServerMessageFactory).Data;
            string loaded=Utf8.GetString(msg.Data,0,msg.NumBytes);
            Require(msg.VesselId==src.VesselId&&msg.NumBytes==bytes&&loaded==expected,"receiver bytes changed");
            Require(Guid.ParseExact(Value(new ConfigNode(loaded),"pid"),"N")==msg.VesselId,"received PID");
            result.Add(msg.VesselId,loaded);
        }
        Require(client.SendThread==null&&client.Connection==null,"transport constructed");
        Require(result.Keys.ToHashSet().SetEquals(VesselStoreSystem.CurrentVessels.Keys.Except(known)),"unexpected response set");
        return result;
    }


    // The only source of expected amounts is the server's actual exit receipt.
    // No clock extrapolation, battery balancing, config edits or image builder.
    sealed class Receipt
    {
        public Guid Id;
        public long Session;
        public int Size;
        public Dictionary<uint,(double amount,double capacity)> Batteries=new();
        public HashSet<uint> Parts;
        public readonly Dictionary<uint,double> ArchivedAmounts=new();
    }
    static double Number(string s)
    {
        Require(double.TryParse(s,NumberStyles.Float,Inv,out var n)&&double.IsFinite(n)&&n>=0,"bad numeric quantity");
        return n;
    }
    static uint Uid(string text)
    {
        Require(uint.TryParse(text,NumberStyles.None,Inv,out uint uid)&&uid>0,"missing or invalid uid");
        return uid;
    }
    static Dictionary<Guid,Receipt> Receipts(string archive)
    {
        var lines=File.ReadAllLines(Path.Combine(archive,"host-out.log"),Utf8);
        var offsets=Enumerable.Range(0,lines.Length).ToArray();
        int[] At(string s)=>offsets.Where(i=>lines[i].Contains("[NSP.Clock] "+s)).ToArray();
        int[] exits=At("fuel exit "),freezes=At("fuel freeze transfer=-1 "),departures=At("voluntary departure ");
        Require(exits.Length==2&&freezes.Length==2&&departures.Length==2,"need two exits with final freezes and departures");
        var end=offsets.Last(i=>lines[i].Contains("[NSP.Clock] r="));
        Require(end>departures.Last()&&Regex.IsMatch(lines[end],@" n=0 ut=\S+ rate=0 "),"universe not stopped");
        var receipts=new Dictionary<Guid,Receipt>();
        for(int j=0;j<2;j++)
        {
            Require(freezes[j]<exits[j]&&exits[j]<departures[j]&&(j==0||departures[j-1]<freezes[j]),"unexpected host event order");
            var m=Regex.Match(lines[exits[j]],@"\[NSP.Clock\] fuel exit vessel=([0-9a-f]{32}) session=([1-9]\d*) seq=([1-9]\d*) ut=(\S+) batteries=(\S+)$");
            Require(m.Success,"malformed exit");
            var r=new Receipt{Id=Guid.ParseExact(m.Groups[1].Value,"N"),Session=long.Parse(m.Groups[2].Value,Inv)};
            var freeze=Regex.Match(lines[freezes[j]],@"fuel freeze transfer=-1 seq=([1-9]\d*) ut=(\S+) tanks=(4|6) LF=");
            Require(freeze.Success&&freeze.Groups[1].Value==m.Groups[3].Value&&
                Math.Abs(Number(freeze.Groups[2].Value)-Number(m.Groups[4].Value))<=5.1e-7&&
                lines[departures[j]].EndsWith($"voluntary departure session={r.Session}"),"mismatched freeze or session");
            r.Size=freeze.Groups[3].Value=="4"?5:12;
            foreach(string b in m.Groups[5].Value.Split(','))
            {
                var fields=b.Split('/');
                Require(fields.Length==3,"malformed battery receipt");
                double amount=Number(fields[1]),capacity=Number(fields[2]);
                Require(capacity>0&&amount<=capacity,"invalid battery receipt");
                r.Batteries.Add(Uid(fields[0]),(amount,capacity));
            }
            Require(r.Id!=Guid.Empty&&r.Batteries.Count==2,"missing receipt or battery");
            receipts.Add(r.Id,r);
        }
        Require(receipts.Values.Select(r=>r.Session).Distinct().Count()==2&&receipts.Values.Sum(r=>r.Size)==17,
            "expected separate upper and booster exits");
        return receipts;
    }

    static void ReadLayouts(string archive,Dictionary<Guid,Receipt> receipts)
    {
        var traces=Directory.GetFiles(Path.Combine(archive,"traces"),"T-*.log");
        Require(traces.Length==3,"need original B, C and returning C traces");
        var launch=new HashSet<uint>();
        var allSessions=new HashSet<long>();
        long previous=0,original=0;
        foreach(var trace in traces)
        {
            string role=null,pending=null;
            bool rejoined=false,split=false;
            long session=0;
            foreach(string line in File.ReadLines(trace,Utf8))
            {
                if(line.Contains(" ready role="))
                {
                    Require(role==null,"duplicate trace header");
                    role=Regex.Match(line,@" ready role=([BC]) wire=3$").Groups[1].Value;
                }
                if(line.Contains(" REJOIN "))
                {
                    var re=Regex.Match(line,@" REJOIN source=(\d+) id=([0-9a-f]{32})$");
                    Require(!rejoined&&role=="C"&&re.Success&&receipts[Guid.ParseExact(re.Groups[2].Value,"N")].Size==12,"rejoin marker");
                    previous=long.Parse(re.Groups[1].Value,Inv);
                    rejoined=true;
                }
                if(line.Contains(" CLOCK ")||line.Contains(" HOLD "))
                {
                    var observed=long.Parse(Regex.Match(line,@" session=(\d+) ").Groups[1].Value,Inv);
                    Require(observed>0&&(session==0||observed==session),"mixed clock sessions");
                    session=observed;
                }
                if(line.Contains(" LAYOUT "))
                {
                    Require(pending==null,"missing IDS");
                    var match=Regex.Match(line,@" LAYOUT UT=\S+ (.+)$");
                    Require(match.Success,"invalid layout");
                    pending=match.Groups[1].Value;
                }
                if(!line.Contains(" IDS "))continue;
                Require(pending!=null,"orphan IDS");
                var vessels=pending.Split(" ; ");pending=null;
                var ids=Regex.Match(line,@" IDS (\S+)$").Groups[1].Value.Split(',').Select(s=>Guid.ParseExact(s,"N")).ToArray();
                Require(ids.Length==vessels.Length&&ids.Distinct().Count()==ids.Length&&ids.Length>=1&&ids.Length<=2,"bad ID set");
                if(ids.Length==2)split=true;
                for(int j=0;j<ids.Length;j++)
                {
                    var r=receipts[ids[j]];
                    var ship=Regex.Match(vessels[j],@"^([0-9a-f]{8})/(?:True|False)/(?:True|False)\[([0-9,]+)\]$");
                    Require(ship.Success&&r.Id.ToString("N").StartsWith(ship.Groups[1].Value),"layout prefix");
                    var parts=ship.Groups[2].Value.Split(',').Select(Uid).ToArray();
                    Require(parts.Distinct().Count()==parts.Length,"duplicate layout uid");
                    if(!split)
                    {
                        Require(parts.Length==17&&r.Size==5&&!rejoined,"invalid launch layout");
                        if(launch.Count==0)launch.UnionWith(parts);
                        Require(launch.SetEquals(parts),"launch parts changed");
                    }
                    else
                    {
                        Require(ids.Length==2&&parts.Length==r.Size,"unexpected post-split vessel or size");
                        r.Parts??=parts.ToHashSet();
                        Require(r.Parts.SetEquals(parts),"split parts changed");
                    }
                }
            }
            Require(split&&pending==null&&(role=="B"||role=="C")&&session>0&&allSessions.Add(session),"incomplete trace or repeated session");
            if(role=="C"&&!rejoined)original=session;
            else Require(receipts.Values.Single(r=>r.Size==(role=="B"?5:12)).Session==session,"departure from another session");
        }
        Require(previous>0&&previous==original&&launch.Count==17&&launch.SetEquals(receipts.Values.SelectMany(r=>r.Parts)),"inconsistent origin or partition");
    }

    // Check raw on-disk and round-tripped values separately. The expected data
    // is never written to the copied files, the store or any outbound packet.
    static int CheckImage(Receipt receipt,string image,string phase)
    {
        var node=new ConfigNode(image);
        var seen=new HashSet<uint>();
        var found=new HashSet<uint>();
        int mismatch=0;
        Require(Guid.ParseExact(Value(node,"pid"),"N")==receipt.Id,"wrong saved ID");
        Require(Value(node,"sit")== (receipt.Size==5?"ORBITING":"LANDED"),"wrong saved situation");
        foreach(var item in node.GetNodes("PART"))
        {
            var part=item.Value;
            uint uid=Uid(Value(part,"uid"));
            Require(seen.Add(uid),"duplicate PART uid");
            foreach(var r in part.GetNodes("RESOURCE"))
            {
                var resource=r.Value;
                if(Value(resource,"name")!="ElectricCharge")continue;
                Require(found.Add(uid),"duplicate EC cell");
                Require(receipt.Batteries.TryGetValue(uid,out var b),"unknown EC cell");
                var amount=Number(Value(resource,"amount"));
                var capacity=Number(Value(resource,"maxAmount"));
                Require(amount<=capacity&&capacity==b.capacity,"wrong capacity");
                if(phase=="file")receipt.ArchivedAmounts.Add(uid,amount);
                else Require(receipt.ArchivedAmounts[uid]==amount,"protocol amount differs from archived bytes");
                if(amount!=b.amount)mismatch++;
                Console.WriteLine($"{phase} pid={receipt.Id:N} parts={receipt.Size} uid={uid} expected={b.amount:R} actual={amount:R} capacity={capacity:R} exact={amount==b.amount}");
            }
        }
        Require(seen.SetEquals(receipt.Parts)&&found.SetEquals(receipt.Batteries.Keys),"lost, moved or unexpected PART or battery");
        return mismatch;
    }

    public static int Main(string[] args)
    {
        try
        {
            CultureInfo.CurrentCulture=Inv;
            Require(args.Length==1,"need archived network folder");
            var archive=Path.GetFullPath(args[0]);
            var expected=Receipts(archive);
            ReadLayouts(archive,expected);
            var root=new DirectoryInfo(AppContext.BaseDirectory);
            Require(root.Name.StartsWith("case-")&&root.Exists&&(root.Attributes&FileAttributes.ReparsePoint)==0,"scratch only");
            var dir=Path.Combine(root.FullName,"Universe","Vessels");
            Require(!Directory.Exists(Path.Combine(root.FullName,"Universe"))&&dir==VesselStoreSystem.VesselsPath&&
                ServerContext.Clients.IsEmpty&&!ServerContext.ServerRunning,"dirty or non-isolated store");
            Directory.CreateDirectory(dir);
            var originals=new Dictionary<Guid,byte[]>();
            int diskMismatch=0,wireMismatch=0;
            foreach(var r in expected.Values)
            {
                var path=Path.Combine(archive,"LMPServer","Universe","Vessels",$"{r.Id:D}.txt");
                var copy=Path.Combine(dir,$"{r.Id:D}.txt");
                File.Copy(path,copy);
                originals.Add(r.Id,File.ReadAllBytes(path));
                Require(originals[r.Id].SequenceEqual(File.ReadAllBytes(copy)),"copy differs");
                diskMismatch+=CheckImage(r,File.ReadAllText(copy,Utf8),"file");
            }

            VesselStoreSystem.LoadExistingVessels();
            Require(VesselStoreSystem.CurrentVessels.Keys.ToHashSet().SetEquals(expected.Keys),"stored IDs");
            var reply=Fetch();
            foreach(var r in expected.Values)
            {
                wireMismatch+=CheckImage(r,reply[r.Id],"proto");
                Require(originals[r.Id].SequenceEqual(File.ReadAllBytes(Path.Combine(dir,$"{r.Id:D}.txt"))),"load changed a file");
            }
            Require(Fetch(expected.Keys.ToArray()).Count==0,"known vessels sent twice");
            Require(ServerContext.Clients.IsEmpty&&!ServerContext.ServerRunning,"unexpected transport");
            if(diskMismatch==4&&wireMismatch==4)
            {
                Console.Error.WriteLine("REJECT: four battery amounts differ from receipts on disk and in the first protocol reply");
                return 2;
            }
            Require(diskMismatch==0&&wireMismatch==0,"partial battery mismatch");
            Console.WriteLine("PASS: 2 exits, 17 part UIDs, 4 exact battery slots from disk and first Sync/Proto");
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
