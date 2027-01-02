// Synthetic clients against the real lab host over loopback UDP. They send the
// same messages and cadence as the game client, without KSP or physics.
// Usage: LoopbackExit <mode> <port> [option]
//   paused    the partner vanishes during a burn, the pilot leaves in the pause
//   running   the pilot leaves during a burn without any pause
//             option stale: the host is expected to give back burned fuel
//   drop      partner for a real game. Vanishes after [option] seconds of burn
//   watch     partner for a real game. Reports the fuel of the returning pilot
//   game      stands in for the real game when rehearsing the lab scripts
//             option launch or return
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using Lidgren.Network;
using LmpCommon.Locks;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data;
using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Data.Lock;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using LmpCommon.Time;
using LunaConfigNode.CfgNode;
using Nsp.Time;

internal static class LoopbackExit
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly ClientMessageFactory Out = new ClientMessageFactory();
    private static readonly ServerMessageFactory In = new ServerMessageFactory();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static double Now => Clock.Elapsed.TotalSeconds;
    private const double StartFuel = 1430, FuelRate = 6.5, Ratio = 1.1 / 0.9;

    private sealed class Pilot
    {
        internal readonly string Name;
        internal readonly NetClient Net;
        internal readonly Dictionary<Guid, string> Ships = new Dictionary<Guid, string>();
        internal readonly List<FuelState> Samples = new List<FuelState>();
        internal Action<VesselResourceMsgData> Fuel;
        internal Wire.Frame Frame;
        internal Guid Ship;
        internal bool Mute;
        private long seq, fuelSeq;
        private double nextBeat, nextSample, nextReport;

        internal Pilot(string name, int port)
        {
            Name = name;
            var config = new NetPeerConfiguration("LMP") { LocalAddress = IPAddress.Loopback, PingInterval = .5f, ConnectionTimeout = 15 };
            Net = new NetClient(config);
            Net.Start();
            Net.Connect("127.0.0.1", port);
            Until(() => Net.ConnectionStatus == NetConnectionStatus.Connected, 10, "connect " + name);
            var hello = Out.CreateNewMessageData<HandshakeRequestMsgData>();
            hello.PlayerName = name; hello.UniqueIdentifier = "qa-" + name; hello.KspVersion = "1.12.5";
            Send(Out.CreateNew<HandshakeCliMsg>(hello));
            Until(() => Frame != null, 10, "clock frame for " + name);
            Beat();
        }

        internal void Send(IMessageBase message)
        {
            message.Data.SentTime = LunaNetworkTime.UtcNow.Ticks;
            var packet = Net.CreateMessage(message.GetMessageSize());
            message.Serialize(packet);
            Net.SendMessage(packet, message.NetDeliveryMethod, message.Channel);
        }

        private void Mod(string channel, byte[] bytes)
        {
            var data = Out.CreateNewMessageData<ModMsgData>();
            data.ModName = channel; data.Reliable = true; data.Relay = false;
            data.Data = bytes; data.NumBytes = bytes.Length;
            Send(Out.CreateNew<ModCliMsg>(data));
        }

        internal void Command(int rate, int reason, Guid vessel) => Mod(Wire.Channel, new Wire.Command {
            Session = Frame.Session, Seq = ++seq, Revision = Frame.Revision, Rate = rate, Reason = reason,
            Alarm = double.PositiveInfinity, Vessel = vessel, InAtmosphere = vessel != Guid.Empty,
            Warning = rate == 0 && reason == 0 ? Frame.Warning : 0 }.Encode());

        private void Beat() { Command(0, 0, Ship); nextBeat = Now + .4; }

        internal void Take(Guid ship, string text)
        {
            if (text != null)
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                var proto = Out.CreateNewMessageData<VesselProtoMsgData>();
                proto.VesselId = ship; proto.Data = bytes; proto.NumBytes = bytes.Length; proto.Reason = "QA";
                Send(Out.CreateNew<VesselCliMsg>(proto));
            }
            foreach (var type in new[] { LockType.Control, LockType.Update })
            {
                var data = Out.CreateNewMessageData<LockAcquireMsgData>();
                data.Lock = new LockDefinition(type, Name, ship); data.Force = true;
                Send(Out.CreateNew<LockCliMsg>(data));
            }
            Ship = ship;
            Wait(.5);
            Beat();
        }

        internal void Leave()
        {
            // Departure.Notify, then NetworkConnection.Disconnect
            Command(1, Wire.Leaving, Guid.Empty);
            Net.FlushSendQueue();
            Wait(.2);
            Net.Shutdown("Quit game");
            Thread.Sleep(300);
        }

        internal void Sync()
        {
            var data = Out.CreateNewMessageData<VesselSyncMsgData>();
            data.VesselIds = new Guid[0]; data.VesselsCount = 0;
            Send(Out.CreateNew<VesselCliMsg>(data));
        }

        // FuelTransfer samples every step of a small ship. ReportResources asks
        // for a Luna report every 100 ms while burning, the host keeps one per 2.5 s.
        internal void Burn(double fuel, bool final)
        {
            if (!final && Now < nextSample) return;
            nextSample = Now + .02;
            var f = new FuelState { Session = Frame.Session, Seq = ++fuelSeq, Revision = Frame.Revision,
                Vessel = Ship, Ut = Frame.Ut, Final = final, Tanks = new[] {
                    new FuelState.Tank { Part = 7, Name = "LiquidFuel", Amount = fuel, Capacity = 1440 },
                    new FuelState.Tank { Part = 7, Name = "Oxidizer", Amount = fuel * Ratio, Capacity = 1760 },
                    new FuelState.Tank { Part = 8, Name = "ElectricCharge", Amount = 500 + fuel, Capacity = 2000 } } };
            Samples.Add(f);
            Mod(FuelState.Channel, f.Encode());
            if (final || Now < nextReport) return;
            nextReport = Now + .1;
            Report(f.Tanks);
        }

        // A ship that is still loading reports no resources at all.
        internal void Report(params FuelState.Tank[] tanks)
        {
            var data = Out.CreateNewMessageData<VesselResourceMsgData>();
            data.VesselId = Ship; data.GameTime = Frame.Ut; data.ResourcesCount = tanks.Length;
            data.Resources = tanks.Select(t => new VesselResourceInfo {
                PartFlightId = t.Part, ResourceName = t.Name, Amount = t.Amount, FlowState = true }).ToArray();
            Send(Out.CreateNew<VesselCliMsg>(data));
        }

        internal void Pump()
        {
            NetIncomingMessage packet;
            while ((packet = Net.ReadMessage()) != null)
            {
                if (packet.MessageType == NetIncomingMessageType.Data)
                {
                    var message = In.Deserialize(packet, LunaNetworkTime.UtcNow.Ticks);
                    if (message.Data is ModMsgData mod && mod.ModName == Wire.Channel)
                    {
                        var value = Wire.Frame.Parse(mod.Data, mod.NumBytes);
                        if (value != null && (Frame == null || value.Serial > Frame.Serial)) Frame = value;
                    }
                    else if (message.Data is VesselProtoMsgData proto)
                        Ships[proto.VesselId] = Encoding.UTF8.GetString(proto.Data, 0, proto.NumBytes);
                    else if (message.Data is VesselResourceMsgData stock) Fuel?.Invoke(stock);
                }
                Net.Recycle(packet);
            }
            if (Frame != null && !Mute && seq > 0 && Now >= nextBeat) Beat();
        }

        internal void Until(Func<bool> done, double seconds, string what)
        {
            double end = Now + seconds;
            while (!done()) { if (Now > end) throw new TimeoutException(what); Pump(); Thread.Sleep(2); }
        }
        internal void Wait(double seconds) { double end = Now + seconds; while (Now < end) { Pump(); Thread.Sleep(2); } }
    }

    private static string Craft(Guid id, double fuel)
    {
        string Tank(string name, double amount, double max) =>
            $"RESOURCE\n{{\nname = {name}\namount = {amount.ToString("R", Inv)}\nmaxAmount = {max}\nflowState = True\n}}\n";
        return $"pid = {id:N}\nname = QA\nroot = 0\nORBIT\n{{\nSMA = 700000\n}}\n" +
            $"PART\n{{\nname = tank\nuid = 7\nparent = 0\n{Tank("LiquidFuel", fuel, 1440)}{Tank("Oxidizer", fuel * Ratio, 1760)}}}\n" +
            $"PART\n{{\nname = core\nuid = 8\nparent = 0\n{Tank("ElectricCharge", 500 + fuel, 2000)}}}\n" +
            "ACTIONGROUPS\n{\nSAS = False, 0\n}\nDISCOVERY\n{\nstate = -1\n}\nFLIGHTPLAN\n{\n}\nCTRLSTATE\n{\npitch = 0\n}\nVESSELMODULES\n{\n}\n";
    }

    private static double Saved(string text, string name) => new ConfigNode(text).GetNodes("PART")
        .SelectMany(p => p.Value.GetNodes("RESOURCE")).Where(r => r.Value.GetValues("name").Single().Value == name)
        .Sum(r => double.Parse(r.Value.GetValues("amount").Single().Value, Inv));

    private static void Say(FormattableString text)
    {
        Console.WriteLine(text.ToString(Inv));
        Console.Out.Flush();
    }

    // Luna relays the resource reports of the real game to every other client.
    private static int Partner(int port, double dropAfter)
    {
        var a = new Pilot("QA-A", port);
        Say($"PARTNER online players={a.Frame.Players}");
        Guid ship = Guid.Empty;
        double last = double.NaN, spentAt = 0, burnFrom = 0, told = 0;
        int seen = 0, players = a.Frame.Players;
        long incident = 0;
        bool asked = false;
        a.Fuel = m =>
        {
            var tanks = m.Resources.Take(m.ResourcesCount).Where(r => r.ResourceName == "LiquidFuel").ToArray();
            if (tanks.Length == 0) return; // still loading, not an empty tank
            double lf = tanks.Sum(r => r.Amount);
            if (m.VesselId != ship) { ship = m.VesselId; last = double.NaN; seen = 0; burnFrom = 0; }
            if (lf < last - 1e-6) { spentAt = Now; if (burnFrom == 0) burnFrom = Now; }
            else if (Now - spentAt > 3) burnFrom = 0;
            last = lf;
            seen++;
            if (seen == 1) Say($"PARTNER ship {ship:N} LF={lf:R}");
            if (burnFrom > 0 && Now - told >= 1) { told = Now; Say($"PARTNER burning {Now - burnFrom:F1} LF={lf:R}"); }
        };
        while (a.Net.ConnectionStatus == NetConnectionStatus.Connected)
        {
            a.Pump();
            Thread.Sleep(2);
            if (a.Frame.Players != players) Say($"PARTNER players={players = a.Frame.Players}");
            if (a.Frame.Incident != incident) Say($"PARTNER incident={incident = a.Frame.Incident}");
            if (burnFrom == 0 || Now - spentAt > 1 || Now - burnFrom < (dropAfter > 0 ? dropAfter : 8)) continue;
            if (dropAfter > 0)
            {
                Say($"PARTNER vanished LF={last:R}");
                Process.GetCurrentProcess().Kill(); // no goodbye, like a crash
            }
            else if (!asked) { asked = true; Say($"PARTNER enough LF={last:R}"); }
        }
        Say($"PARTNER disconnected");
        return 1;
    }

    private static int Game(int port, bool launch)
    {
        var b = new Pilot("QA-B", port);
        Guid ship = Guid.NewGuid();
        double fuel = StartFuel;
        b.Until(() => b.Frame.Players == 2, 20, "partner");
        if (launch) b.Take(ship, Craft(ship, StartFuel));
        else
        {
            b.Sync();
            b.Until(() => b.Ships.Count > 0, 10, "first sync");
            ship = b.Ships.Keys.First();
            fuel = Saved(b.Ships[ship], "LiquidFuel");
            b.Take(ship, null);
            b.Report();
            b.Wait(2.5);
        }
        for (double end = Now + 4; Now < end; b.Wait(.05)) b.Burn(fuel, false);
        double start = Now;
        while (b.Frame.Incident == 0 && Now - start < (launch ? 60 : 11))
        {
            b.Pump();
            b.Burn(fuel - FuelRate * (Now - start), false);
            Thread.Sleep(2);
        }
        if (launch) b.Wait(3);
        else b.Burn(fuel - FuelRate * (Now - start), true);
        b.Leave();
        return 0;
    }

    private static int Departure(int port, bool paused, bool stale)
    {
        Guid v = Guid.NewGuid();
        var a = new Pilot("QA-A", port);
        var b = new Pilot("QA-B", port);
        b.Take(v, Craft(v, StartFuel));
        b.Until(() => b.Frame.Players == 2 && b.Frame.Incident == 0, 5, "two players");

        double start = Now, fuel = StartFuel;
        void Fly(Func<bool> stop, double limit, string what)
        {
            double end = Now + limit;
            while (!stop())
            {
                if (Now > end) throw new TimeoutException(what);
                a.Pump(); b.Pump();
                if (b.Frame.Incident == 0) b.Burn(fuel = StartFuel - FuelRate * (Now - start), false);
                Thread.Sleep(2);
            }
        }
        Fly(() => Now - start > 6.3, 10, "burn");
        if (paused)
        {
            a.Mute = true; // the other game froze or was killed, nothing was announced
            Fly(() => b.Frame.Incident > 0, 15, "emergency pause");
            b.Wait(1.5);
        }
        else b.Burn(fuel, true);
        b.Leave();
        if (paused) a.Net.Shutdown("lost");
        Thread.Sleep(1500);

        var again = new Pilot("QA-B", port);
        again.Sync();
        again.Until(() => again.Ships.ContainsKey(v), 10, "first sync");
        double saved = Saved(again.Ships[v], "LiquidFuel"), ox = Saved(again.Ships[v], "Oxidizer"), charge = Saved(again.Ships[v], "ElectricCharge");
        double last = b.Samples.Last().Total("LiquidFuel");
        // The last packets can arrive after the host has stopped the universe.
        int late = b.Samples.Count - 1 - b.Samples.FindLastIndex(f => f.Total("LiquidFuel") == saved);
        bool exact = b.Samples.Any(f => f.Total("LiquidFuel") == saved) && late <= 15 && ox == saved * Ratio && charge == 500 + saved;
        long incident = again.Frame.Incident;
        again.Leave();
        if (!paused) a.Leave();
        Say($"{(paused ? "paused" : "running")}: pilot left LF={last:F3}, next join got LF={saved:F3}, returned={saved - last:F3} ({(saved - last) / FuelRate:F2} s of burn), samples after saved={late}, exact={exact}, incident on return={incident}");
        bool good = stale ? !exact && saved - last > .5 : exact;
        Say($"{(good ? "PASS" : "FAIL")} {(stale ? "old revision gives fuel back" : "burned fuel stays burned")}");
        return good ? 0 : 1;
    }

    public static int Main(string[] args)
    {
        int port = int.Parse(args[1], Inv);
        string option = args.Length > 2 ? args[2] : "";
        switch (args[0])
        {
            case "paused": return Departure(port, true, option == "stale");
            case "running": return Departure(port, false, false);
            case "drop": return Partner(port, double.Parse(option, Inv));
            case "watch": return Partner(port, 0);
            case "game": return Game(port, option == "launch");
            default: return 2;
        }
    }
}
