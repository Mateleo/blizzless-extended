using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Collections.Concurrent;
using System.Net.Sockets;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.ClientSystem.Base;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Connection;

DiIiS_NA.Core.Logging.LogManager.Enabled = true;
DiIiS_NA.Core.Logging.LogManager.AttachLogTarget(new TestLogTarget());

var failures = 0;
if (args is ["--monster-health", var gameDataPath])
{
    MonsterHealthChecks.Run(Check, gameDataPath);
    return failures == 0 ? 0 : 1;
}
if (args is ["--guardians-path", var guardiansGameDataPath])
{
    GuardiansPathChecks.Run(Check, guardiansGameDataPath);
    return failures == 0 ? 0 : 1;
}
if (args.Contains("--gem-tooltips"))
{
    LegendaryGemChecks.Tooltips(Check);
    return failures == 0 ? 0 : 1;
}
Check("coalesced packets retain order", () =>
{
    using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    var client = new RecordingClient(new Connection(socket));
    client.Receive(Packet(1).Concat(Packet(2)).Concat(Packet(3)).ToArray());
    client.Expect(1, 2, 3);
});
Check("fragmented headers and payloads survive across receives", () =>
{
    var packet = Packet(2);
    for (var split = 1; split < packet.Length; split++)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        var client = new RecordingClient(new Connection(socket));
        client.Receive(Packet(1).Concat(packet.Take(split)).ToArray());
        client.WaitForCount(1);
        client.Receive(packet.Skip(split).Concat(Packet(3)).ToArray());
        client.Expect(1, 2, 3);
    }
});
Check("packet boundaries do not change ping replies", () =>
{
    for (var seed = 0; seed < 32; seed++)
    {
        var random = new Random(seed);
        var counters = new[] { int.MinValue, -1, 0, int.MaxValue }
            .Concat(Enumerable.Range(0, random.Next(1, 48)).Select(_ => random.Next())).ToArray();
        var stream = counters.SelectMany(Packet).ToArray();
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        var client = new RecordingClient(new Connection(socket));
        var chunks = new List<int>();
        for (int offset = 0; offset < stream.Length;)
        {
            int length = Math.Min(stream.Length - offset, random.Next(1, 36));
            chunks.Add(length);
            client.Receive(stream.AsSpan(offset, length).ToArray());
            offset += length;
        }
        try { client.Expect(counters); }
        catch (Exception ex)
        {
            throw new Exception($"seed {seed}, chunk lengths [{string.Join(", ", chunks)}]", ex);
        }
    }
});
Check("receive buffer is owned before the socket reuses it", () =>
{
    using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var client = new RecordingClient(new Connection(socket), entered, release);
    client.Receive(Packet(0));
    if (!entered.Wait(TimeSpan.FromSeconds(3))) throw new Exception("Parser did not start");
    try
    {
        var reused = Packet(1);
        client.Receive(Enumerate(reused));
        Packet(2).CopyTo(reused, 0);
        client.Receive(Enumerate(reused));
    }
    finally { release.Set(); }
    client.Expect(0, 1, 2);
});
Check("a burst behind a blocked handler stays in receive order", () =>
{
    using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var client = new RecordingClient(new Connection(socket), entered, release);
    client.Receive(Packet(0));
    if (!entered.Wait(TimeSpan.FromSeconds(3))) throw new Exception("Parser did not start");
    try
    {
        for (var i = 1; i <= 200; i++) client.Receive(Packet(i));
    }
    finally { release.Set(); }
    client.Expect(Enumerable.Range(0, 201).ToArray());
});
Check("empty packets do not hide the next message", () =>
{
    using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    var client = new RecordingClient(new Connection(socket));
    var header = new GameBitBuffer(4);
    header.WriteInt(32, 4);
    client.Receive(header.Data.Take(4).Concat(Packet(7)).ToArray());
    client.Expect(7);
});
Check("invalid packet lengths close the connection", () =>
{
    foreach (var size in new[] { 0, 3, -1, int.MaxValue })
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        var connection = new Connection(socket);
        var client = new RecordingClient(connection);
        var header = new GameBitBuffer(4);
        header.WriteInt(32, size);
        client.Receive(header.Data.Take(4).ToArray());
        if (!SpinWait.SpinUntil(() => !connection.IsOpen(), TimeSpan.FromSeconds(3)))
            throw new Exception($"Invalid size {size} was not rejected");
    }
});
Check("messages cannot consume bytes from the next packet", () =>
{
    using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    var connection = new Connection(socket);
    var client = new RecordingClient(connection);
    var malformed = Packet(1);
    var header = new GameBitBuffer(4);
    header.WriteInt(32, 6);
    Array.Copy(header.Data, malformed, 4);
    client.Receive(malformed.Concat(Packet(2)).ToArray());
    if (!SpinWait.SpinUntil(() => !connection.IsOpen(), TimeSpan.FromSeconds(3)))
        throw new Exception("A message crossed its declared packet boundary");
});
TargetingChecks.Run(Check);
EvasiveFireChecks.Run(Check);
ConversationEligibilityChecks.Run(Check);
RiftAndGoblinChecks.Run(Check);
PilotApiChecks.Run(Check);
GameModsReloadChecks.Run(Check);
ClockChecks.Run(Check);
QuiverAndResourceChecks.Run(Check);
MovementChecks.Run(Check);
LootParityChecks.Run(Check);
PlaythroughRuleChecks.Run(Check);
PrimordialAshesChecks.Run(Check);
EtchedSigilChecks.Run(Check);
TwistedSwordChecks.Run(Check);
TwisterCubeChecks.Run(Check);
WizardChannelingChecks.Run(Check);
EquippedLegendaryChecks.Run(Check);
SkillUnlockChecks.Run(Check);
Check("dev-only test actors (Hidden Camp Wardrobe) never spawn", () =>
{
    var sno = DiIiS_NA.D3_GameServer.Core.Types.SNO.ActorSno._wardrobetest;
    if (!DiIiS_NA.GameServer.GSSystem.ActorSystem.ActorFactory.IsDevOnly(sno)) throw new Exception("_wardrobetest is not flagged dev-only");
    if (DiIiS_NA.GameServer.GSSystem.ActorSystem.ActorFactory.Create(null, sno, new DiIiS_NA.GameServer.Core.Types.TagMap.TagMap()) != null)
        throw new Exception("ActorFactory created _wardrobetest");
});
Check("character sheet Damage/Toughness/Recovery match the 2.8.0 client's sheet", () =>
{
    // Values read off the real client's inventory panel (#136): Neris (Necromancer 13) 4.82 / 475 / 26,
    // Taren (Monk 14, dual wield, sheet APS 3.00 / 1.72).
    static void Near(string what, float got, float want, float tol)
    { if (Math.Abs(got - want) > tol) throw new Exception($"{what}: {got} instead of {want}"); }
    float neris = DiIiS_NA.GameServer.GSSystem.PlayerSystem.CharacterSheet.Toughness(418, 40, 13, 4.6f, 0, 0, 0, 0, 0);
    Near("Neris toughness", neris, 475f, 0.5f);
    Near("Neris recovery", DiIiS_NA.GameServer.GSSystem.PlayerSystem.CharacterSheet.Recovery(418, neris, 23, 0, 0, 1.1f, 0, 0, 0), 26f, 0.5f);
    Near("Neris damage", DiIiS_NA.GameServer.GSSystem.PlayerSystem.CharacterSheet.Damage(3, 1.1f, 0, 0, 46, 0, 0, 0, 1f, 0), 4.82f, 0.005f);
    float taren = DiIiS_NA.GameServer.GSSystem.PlayerSystem.CharacterSheet.Toughness(652, 101, 14, 2.4f, 0, 0, 0, 0, 0);
    Near("Taren toughness", taren, 772f, 0.5f);
    Near("Taren recovery", DiIiS_NA.GameServer.GSSystem.PlayerSystem.CharacterSheet.Recovery(652, taren, 27, 2, 3, 3f / 1.725f, 0, 0, 0), 37f, 0.5f);
    Near("Taren damage (dual wield)", DiIiS_NA.GameServer.GSSystem.PlayerSystem.CharacterSheet.Damage(7.75f, 3f, 2.5f, 1.725f, 72, 0, 0, 0, 1f, 0), 19.31f, 0.01f);
    if (DiIiS_NA.GameServer.GSSystem.PlayerSystem.CharacterSheet.Toughness(418, 40, 13, 4.6f, 0, 0.2f, 0.3f, 0, 0) <= neris)
        throw new Exception("dodge / melee reduction did not raise toughness");
});
if (args.Contains("--assets"))
{
    LegendaryGemChecks.Run(Check);
    TwisterCubeChecks.RunInstalled(Check);
    EquippedLegendaryChecks.RunInstalled(Check);
}
CombatMeterChecks.Run(Check, args.Contains("--assets"));
return failures == 0 ? 0 : 1;

void Check(string name, Action test)
{
    try { test(); Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failures++; Console.WriteLine("FAIL " + name + ": " + ex); }
}

static byte[] Packet(int counter)
{
    var buffer = new GameBitBuffer(32);
    buffer.WriteInt(32, 0);
    buffer.EncodeMessage(new PingMessage { Id = (int)Opcodes.PingMessage, PingCounter = counter });
    return buffer.GetPacketAndReset();
}

static IEnumerable<byte> Enumerate(byte[] bytes)
{
    foreach (var value in bytes) yield return value;
}

sealed class RecordingClient : GameClient
{
    private readonly ConcurrentQueue<int> _received = new();
    private readonly ManualResetEventSlim _entered, _release;

    public RecordingClient(IConnection connection, ManualResetEventSlim entered = null,
        ManualResetEventSlim release = null) : base(connection)
    {
        _entered = entered;
        _release = release;
    }

    public void Receive(IEnumerable<byte> bytes) => Parse(new ConnectionDataEventArgs(Connection, bytes));

    public override void SendMessage(GameMessage message)
    {
        var counter = ((PongMessage)message).Counter;
        if (counter == 0 && _entered != null)
        {
            _entered.Set();
            if (!_release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Blocked test handler");
        }
        _received.Enqueue(counter);
    }

    public void WaitForCount(int count)
    {
        if (!SpinWait.SpinUntil(() => _received.Count >= count, TimeSpan.FromSeconds(3)))
            throw new Exception($"Expected {count} replies, received {_received.Count}");
    }

    public void Expect(params int[] counters)
    {
        WaitForCount(counters.Length);
        var actual = _received.ToArray();
        if (!actual.SequenceEqual(counters))
            throw new Exception($"Expected replies [{string.Join(", ", counters)}], got [{string.Join(", ", actual)}]");
    }
}

sealed class TestLogTarget : DiIiS_NA.Core.Logging.LogTarget
{
    public TestLogTarget()
    {
        MinimumLevel = DiIiS_NA.Core.Logging.Logger.Level.Warn;
        MaximumLevel = DiIiS_NA.Core.Logging.Logger.Level.Fatal;
    }
    public override void LogMessage(DiIiS_NA.Core.Logging.Logger.Level level, string logger, string message)
        => Console.WriteLine(logger + ": " + message);
    public override void LogException(DiIiS_NA.Core.Logging.Logger.Level level, string logger, string message, Exception exception)
        => Console.WriteLine(logger + ": " + message + exception);
}
