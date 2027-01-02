// T05. Métodos do host em uma cópia descartável, sem iniciar rede ou servidor.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;
using Server.Message;
using Hull = Server.System.Vessel.Classes.Vessel;
using Store = Server.System.VesselStoreSystem;

internal static class CrewHostTests
{
    private static readonly VesselMsgReader Reader = new VesselMsgReader();
    private static readonly Dictionary<Guid,string> Expected = new Dictionary<Guid,string>();
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();
    private static readonly Guid EvaA = Guid.NewGuid(), EvaB = Guid.NewGuid();
    private const string Ana = "Ana Kerman", Bia = "Bia Kerman";
    private static ClientStructure listener;
    private static bool backedUp;

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception("T05 " + detail);
    }

    // O construtor do Luna iniciaria um worker. Só usamos as filas locais e
    // um endereço fictício distinto por conexão, como em HostHookTests.
    private static ClientStructure Peer(int port, bool register = true)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var peer = (ClientStructure)FormatterServices.GetUninitializedObject(typeof(ClientStructure));
        var connection = typeof(ClientStructure).GetField("<Connection>k__BackingField", flags);
        var transport = FormatterServices.GetUninitializedObject(connection.FieldType);
        connection.FieldType.GetField("m_remoteEndPoint", flags).SetValue(transport,
            new IPEndPoint(IPAddress.Loopback, port));
        connection.SetValue(peer, transport);
        typeof(ClientStructure).GetField("<SendMessageQueue>k__BackingField", flags)
            .SetValue(peer, new ConcurrentQueue<IServerMessageBase>());
        peer.ConnectionStatus = LmpCommon.Enums.ConnectionStatus.Connected;
        peer.PlayerName = "T05-" + port;
        if (register) Check(ServerContext.Clients.TryAdd(peer.Endpoint, peer), "conexão repetida");
        return peer;
    }

    private static string Craft(Guid id, string parts, string eva = null)
    {
        var text = new StringBuilder($"pid = {id:N}\nname = {eva ?? "Estação " + id}\ntype = {(eva == null ? "Ship" : "EVA")}\n");
        foreach (var group in new[] { "ORBIT", "ACTIONGROUPS", "DISCOVERY", "FLIGHTPLAN", "CTRLSTATE", "VESSELMODULES" })
            text.Append(group + "\n{\n\tn = 1\n}\n");
        return text.Append(parts).ToString();
    }

    private static string Part(int uid, string name, string crew = null, string module = "")
    {
        string seat = crew == null ? "" : "\tcrew = " + crew + "\n";
        return $"PART\n{{\n\tname = {name}\n\tuid = {uid}\n{seat}{module}}}\n";
    }

    // Carga sintética em uma cabine. A luminária instalada e o painel
    // reparado têm UIDs diferentes. O ocupante do assento 102 nunca sai.
    private static string ShipA(string crew, bool built = false, bool repaired = false)
    {
        string stock = "\tMODULE\n\t{\n\t\tname = ModuleInventoryPart\n\t\tSTOREDPARTS\n\t\t{\n" +
            "\t\t\tSTOREDPART\n\t\t\t{\n\t\t\t\tpartName = spotLight1\n\t\t\t\tslotIndex = 0\n" +
            "\t\t\t\tquantity = " + (built ? 1 : 2) + "\n\t\t\t}\n\t\t}\n\t}\n";
        string panel = "\tMODULE\n\t{\n\t\tname = ModuleDeployableSolarPanel\n\t\tdeployState = " +
            (repaired ? "RETRACTED" : "BROKEN") + "\n\t}\n";
        return Craft(A, Part(101, "mk1pod.v2", crew, stock) + Part(102, "mk1pod.v2", "Caio Kerman") +
            Part(103, "solarPanels4", null, panel) + (built ? Part(104, "spotLight1") : ""));
    }

    private static string ShipB(string crew, bool moved = false) => Craft(B,
        Part(201, "mk1pod.v2", moved ? null : crew) + Part(202, "mk1pod.v2", moved ? crew : null));

    private static void Send(ClientStructure pilot, VesselBaseMsgData packet) =>
        Reader.HandleMessage(pilot, ServerContext.ClientMessageFactory.CreateNew<VesselCliMsg>(packet));

    private static void Proto(ClientStructure pilot, Guid id, string text, double time, string reason)
    {
        var proto = ServerContext.ClientMessageFactory.CreateNewMessageData<VesselProtoMsgData>();
        proto.GameTime = time;
        proto.VesselId = id;
        proto.Reason = reason;
        proto.ForceReload = reason != "EVA construction: part attached";
        proto.Data = Encoding.UTF8.GetBytes(text);
        proto.NumBytes = proto.Data.Length;
        Send(pilot, proto);
    }

    private static void Board(ClientStructure pilot, Guid id, double time)
    {
        var remove = ServerContext.ClientMessageFactory.CreateNewMessageData<VesselRemoveMsgData>();
        remove.GameTime = time;
        remove.VesselId = id;
        remove.Reason = "Kerbal boarded vessel";
        remove.AddToKillList = false;
        remove.KillOnReceive = false;
        Send(pilot, remove);
    }

    private static string Canonical(string text) => new Hull(text).ToString();

    private static void Replies(ClientStructure peer, IEnumerable<Guid> ids, string step)
    {
        var pending = new HashSet<Guid>(ids);
        while (peer.SendMessageQueue.TryDequeue(out var message))
        {
            var packet = (VesselBaseMsgData)message.Data;
            var id = packet.VesselId;
            Check(pending.Remove(id), $"{step} envio indevido ou repetido de {id}");
            if (Expected.TryGetValue(id, out var text))
                Check(packet is VesselProtoMsgData p && Canonical(Encoding.UTF8.GetString(p.Data, 0, p.NumBytes)) == text,
                    $"{step} conteúdo divergente de {id}");
            else
                Check(packet is VesselRemoveMsgData r && r.AddToKillList && r.Reason == "Kerbal boarded vessel",
                    $"{step} remoção divergente de {id}");
        }
        Check(pending.Count == 0, step + " faltou resposta de " + string.Join(", ", pending));
    }

    // Conferir todos os registros, inclusive as naves que não mudaram, na
    // memória, no sync de um recém-chegado e no backup entre dois pacotes.
    private static void Verify(string step, params Guid[] relayed)
    {
        var actual = Store.CurrentVessels.ToArray();
        var crew = actual.SelectMany(v => v.Value.Parts.GetAllValues())
            .SelectMany(p => p.Fields.GetAll()).Where(f => f.Key == "crew").Select(f => f.Value).ToArray();
        Check(crew.Length == 3 && new HashSet<string>(crew).SetEquals(new[] { Ana, Bia, "Caio Kerman" }),
            step + " tripulação encontrada [" + string.Join(", ", crew) + "]");
        Check(actual.Length == Expected.Count && actual.All(v => Expected.TryGetValue(v.Key, out var text)
            && v.Value.ToString() == text), step + " nave, assento, montagem ou inventário divergente");
        Replies(listener, relayed, step + " transmissão");
        var observer = Peer(19004, false);
        var sync = ServerContext.ClientMessageFactory.CreateNewMessageData<VesselSyncMsgData>();
        sync.VesselsCount = 0;
        Send(observer, sync);
        Replies(observer, Expected.Keys, step + " sync");
        // O primeiro par de lançamentos só vai ao disco no backup normal.
        // As edições de tripulação precisam sobreviver mesmo antes dele.
        if (backedUp) CheckDisk(step + " antes do backup");
        Store.BackupVessels();
        backedUp = true;
        CheckDisk(step + " após o backup");
    }

    private static void CheckDisk(string step)
    {
        Check(Directory.GetFiles(Store.VesselsPath, "*.txt").Length == Expected.Count &&
            Expected.All(v => File.ReadAllText(Path.Combine(Store.VesselsPath, v.Key + ".txt")) == v.Value),
            step + " projeção divergente");
    }

    private static void Reload(string step)
    {
        Store.CurrentVessels.Clear();
        Server.System.VesselContext.RemovedVessels.Clear();
        Store.LoadExistingVessels();
        Verify(step + " após recarga");
    }

    public static void Main()
    {
        string universe = ServerContext.UniverseDirectory;
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "NSP-HookTest.flag")) ||
            Directory.GetFileSystemEntries(universe).Length != 0)
            throw new Exception("T05 exige pasta de teste marcada e universo vazio");
        universe = Path.Combine(AppContext.BaseDirectory, "Universe-T05");
        Check(!Directory.Exists(universe), "pasta de teste já ocupada");
        ServerContext.UniverseDirectory = universe;
        Store.VesselsPath = Path.Combine(universe, "Vessels");
        Directory.CreateDirectory(Store.VesselsPath);
        Server.Settings.Structures.GeneralSettings.SettingsStore.ModControl = false;
        Store.LoadExistingVessels();
        listener = Peer(19003);
        var pilotA = Peer(19001);
        var pilotB = Peer(19002);
        string outA = Craft(EvaA, Part(301, "kerbalEVA", Ana), Ana);
        string outB = Craft(EvaB, Part(401, "kerbalEVA", Bia), Bia);
        void Reconnect()
        {
            ClientConnectionHandler.DisconnectClient(pilotA, "T05");
            ClientConnectionHandler.DisconnectClient(pilotB, "T05");
            Check(ServerContext.Clients.Count == 1, "pilotos não saíram");
            pilotA = Peer(19001);
            pilotB = Peer(19002);
        }

        Proto(pilotA, A, ShipA(Ana), 1, "Flight ready (launch)");
        Proto(pilotB, B, ShipB(Bia), 1, "Flight ready (launch)");
        Expected[A] = Canonical(ShipA(Ana));
        Expected[B] = Canonical(ShipB(Bia));
        Check(Expected[A].Contains("quantity = 2") && Expected[A].Contains("deployState = BROKEN"),
            "dados sintéticos de estoque ou avaria não foram lidos");
        Verify("início", A, B);

        // Ordem oposta, com as duas saídas em andamento no mesmo instante.
        void FirstExit(double time)
        {
            Proto(pilotA, A, ShipA(null), time, "Crew modified");
            Verify("saída A, só cabine");
            Proto(pilotB, EvaB, outB, time, "Kerbal EVA");
            Verify("saída B, só EVA");
        }
        FirstExit(2);
        Reconnect();
        Proto(pilotA, EvaA, outA, 2.25, "Kerbal EVA");
        Proto(pilotB, B, ShipB(null), 2.25, "Crew modified");
        Verify("saída, segunda metade em outra conexão");
        Reload("saída interrompida");

        FirstExit(4);
        Proto(pilotA, EvaA, outA, 4.25, "Kerbal EVA");
        Expected[A] = Canonical(ShipA(null));
        Expected[EvaA] = Canonical(outA);
        Verify("somente Ana fora", A, EvaA);
        Proto(pilotB, B, ShipB(null), 4.25, "Crew modified");
        Expected[B] = Canonical(ShipB(null));
        Expected[EvaB] = Canonical(outB);
        Verify("duas EVAs", B, EvaB);
        // Exercise the real startup path after a synthetic interruption
        // between writing the cabin and writing the EVA file.
        string log = Path.Combine(universe, "NSP-Crew.pending");
        string evaFile = Path.Combine(Store.VesselsPath, EvaB + ".txt");
        var edits = new Dictionary<Guid,string> { [B]=Expected[B], [EvaB]=Expected[EvaB] };
        var times = new Dictionary<Guid,double> { [B]=4.25, [EvaB]=4 };
        File.WriteAllText(log, System.Text.Json.JsonSerializer.Serialize(new { Vessels=edits, Times=times }));
        File.Move(evaFile, evaFile+".interrupted");
        Reload("gravação de EVA interrompida");
        Check(!File.Exists(log), "registro temporário não consumido");
        Reload("segunda recarga da mesma EVA");
        Console.WriteLine("PASS T05 retomada de gravação interrompida e segunda leitura");
        Proto(pilotA, A, ShipA(Ana), 1, "Flight ready (launch)");
        Proto(pilotB, EvaB, outB, 4, "Kerbal EVA");
        Verify("saída, cabine atrasada e EVA repetida");
        Console.WriteLine("PASS T05 duas saídas intercaladas em ordens opostas, queda, repetição e atraso");

        void Attach() => Proto(pilotA, A, ShipA(null, true), 5, "EVA construction: part attached");
        Attach();
        Expected[A] = Canonical(ShipA(null, true));
        Check(Expected[A].Contains("quantity = 1") && Expected[A].Contains("uid = 104"), "montagem sintética");
        Verify("instalação", A);
        void Repair() => Proto(pilotB, A, ShipA(null, true, true), 6, "EVA repair");
        Repair();
        Expected[A] = Canonical(ShipA(null, true, true));
        Check(Expected[A].Contains("deployState = RETRACTED"), "reparo sintético");
        Verify("reparo por outro piloto", A);
        Repair();
        Attach();
        Verify("reparo repetido e montagem atrasada");
        Reload("duas EVAs e montagem");
        Console.WriteLine("PASS T05 estoque 2 -> 1, instalação 104, reparo 103, repetição e recarga");

        // Os Kerbals entram nas naves um do outro. O primeiro pacote pode
        // ser tanto a remoção da EVA quanto o proto já com o novo ocupante.
        void FirstBoard(double time)
        {
            Board(pilotA, EvaA, time);
            Verify("embarque de Ana, só remoção");
            Proto(pilotB, A, ShipA(Bia, true, true), time, "Crew boarded");
            Verify("embarque de Bia, só cabine");
        }
        FirstBoard(7);
        Reconnect();
        Proto(pilotA, B, ShipB(Ana), 7.25, "Crew boarded");
        Board(pilotB, EvaB, 7.25);
        Verify("embarque, segunda metade em outra conexão");
        Reload("embarque interrompido");

        FirstBoard(9);
        Board(pilotB, EvaB, 9.25);
        Expected.Remove(EvaB);
        Expected[A] = Canonical(ShipA(Bia, true, true));
        Verify("Bia em A", EvaB, A);
        Proto(pilotA, B, ShipB(Ana), 9.25, "Crew boarded");
        Expected.Remove(EvaA);
        Expected[B] = Canonical(ShipB(Ana));
        Verify("Ana em B", EvaA, B);
        Board(pilotA, EvaA, 9);
        Proto(pilotA, B, ShipB(Ana), 9.25, "Crew boarded");
        Verify("embarque repetido");
        Reconnect();
        var control = new LmpCommon.Locks.LockDefinition(LmpCommon.Locks.LockType.Control, pilotB.PlayerName, B);
        Check(Server.System.LockSystem.AcquireLock(control, false, out _), "controle de B não concedido");
        Proto(pilotA, B, ShipB(Ana, true), 9.75, "Crew modified");
        Verify("piloto sem controle não sobrescreve a cabine");
        Proto(pilotB, B, ShipB(Ana, true), 10, "Crew modified");
        Check(Server.System.LockSystem.ReleaseLock(control), "controle de B não liberado");
        Expected[B] = Canonical(ShipB(Ana, true));
        Verify("outro piloto transfere Ana do 201 ao 202", B);
        Proto(pilotB, B, ShipB(Ana, true), 10, "Crew modified");
        Proto(pilotA, B, ShipB(Ana), 9.25, "Crew boarded");
        Verify("transferência repetida e assento antigo");
        Proto(pilotB, B, Craft(B, Part(201, "mk1pod.v2", Ana) + Part(202, "mk1pod.v2", Ana)), 11, "Crew modified");
        Verify("dois assentos com o mesmo nome recusados");
        var clone = Guid.NewGuid();
        Proto(pilotA, clone, Craft(clone, Part(501, "mk1pod.v2", Ana)), 12, "Flight ready (launch)");
        Verify("lançamento com tripulante já ocupado recusado");
        Reload("transferência");
        Proto(pilotA, EvaA, outA, 4.25, "Kerbal EVA");
        Verify("EVA atrasada após recarga");
        Proto(pilotB, B, ShipB(Ana), 9.5, "Crew modified");
        Verify("assento antigo após recarga");
        // An abandoned departure followed by an unrelated older EVA packet
        // must not revive the previous spacesuit.
        Proto(pilotA, B, ShipB(null), 12, "Crew modified");
        Verify("EVA anterior não completa outra caminhada");
        Reload("descartar saída incompleta");
        var walk = Guid.NewGuid();
        var next = Craft(walk, Part(402, "kerbalEVAfemale", Ana), Ana);
        Proto(pilotA, B, ShipB(null), 13, "Crew modified");
        Proto(pilotB, walk, next, 13.1, "Kerbal EVA");
        Verify("não misturar pilotos para a mesma pessoa");
        Proto(pilotA, walk, next, 13.2, "Kerbal EVA");
        Expected[walk] = Canonical(next);
        Expected[B] = Canonical(ShipB(null));
        Verify("nova saída com outro traje", B, walk);
        // The pilot who left the cabin hands the EVA to the other
        // player. The focus switch releases the suit and claims the cabin
        // before the paired boarding packets have both reached the server.
        var suitControl = new LmpCommon.Locks.LockDefinition(LmpCommon.Locks.LockType.Control, pilotB.PlayerName, walk);
        Check(Server.System.LockSystem.AcquireLock(suitControl, false, out _), "assumir o traje de outro piloto");
        Board(pilotB, walk, 14);
        Check(Server.System.LockSystem.ReleaseLock(suitControl), "liberar o traje antes do segundo pacote");
        Check(Server.System.LockSystem.AcquireLock(control, false, out _), "assumir a cabine no embarque");
        Proto(pilotB, B, ShipB(Ana, true), 14.1, "Crew boarded");
        Check(Server.System.LockSystem.ReleaseLock(control), "liberar a cabine");
        Expected.Remove(walk);
        Expected[B] = Canonical(ShipB(Ana, true));
        Verify("retorno à própria nave com outro piloto", walk, B);
        Proto(pilotA, walk, next, 13.9, "Kerbal EVA");
        Verify("réplica antiga não recria o traje após embarque");
        Reload("regresso");
        Console.WriteLine("PASS T05 controle, duas conexões, nova saída e retorno à origem");
        Console.WriteLine("PASS T05 embarque cruzado, queda, assento 201 -> 202, atraso, sync e disco");
    }
}
