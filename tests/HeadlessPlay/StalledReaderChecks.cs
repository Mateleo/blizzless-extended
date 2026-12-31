using System.Buffers.Binary;
using System.Diagnostics;
using DiIiS_NA.GameServer.ClientSystem.Base;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;

namespace HeadlessPlay;

internal static class StalledReaderChecks
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    const int BlobBytes = 1000;
    // Several times what the shrunken socket buffers hold.
    const int Blobs = 2000;
    // More than Linux lets a send buffer grow to by itself, plus what the slow client reads meanwhile.
    const int SlowBlobs = 7500;

    static bool Expect(bool cond, string what) => Scenarios.Expect(cond, what);

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2));
        s.Join(s.Bot0, Timeout);
        var bot = s.Bots[1];
        var stallTimeout = Connection.StallTimeout;
        try
        {
            FreezeAndSend(s, bot, Blobs);
            var ok = Expect(GameGoesOn(s), "the game goes on for the other player while one client does not read");
            bot.Client.Frozen = false;
            if (!ok) return false;
            ok &= Expect(ArrivedInOrder(s, bot, Blobs), "once it reads again, that client gets everything, in order");
            ok &= Expect(s.Game.Players.Count == 2, "and is still in the game");
            Leave(s, bot);

            var connection = FreezeAndSend(s, bot, Blobs, () => bot.Player.InGameClient.SendMessage(new QuitGameMessage { Reason = QuitGameMessage.RemovedFromGame }));
            connection.Disconnect();
            ok &= Expect(s.WaitUntil(() => s.Game.Players.Count == 1, Timeout), "a kicked client that does not read leaves the game at once");
            bot.Client.Frozen = false;
            ok &= Expect(ArrivedInOrder(s, bot, Blobs) && s.WaitUntil(() => bot.Client.Received.ContainsKey(nameof(QuitGameMessage)), Timeout),
                "it still gets what was sent before the kick, up to the last message");
            ok &= Expect(s.WaitUntil(() => !bot.Client.Connected, Timeout), "then its connection closes");

            Connection.StallTimeout = TimeSpan.FromSeconds(2);
            connection = FreezeAndSend(s, bot, SlowBlobs, shrink: false);
            bot.Client.BytesPerSecond = 300_000;
            bot.Client.Frozen = false;
            var slow = Stopwatch.StartNew();
            s.WaitUntil(() => !connection.IsOpen() || slow.Elapsed > 4 * Connection.StallTimeout, Timeout);
            ok &= Expect(connection.IsOpen() && connection.QueuedBytes > 0, "a client that reads slowly but keeps reading is not dropped, though its socket stays full for longer than the stall timeout");
            bot.Client.BytesPerSecond = 0;
            ok &= Expect(ArrivedInOrder(s, bot, SlowBlobs), "and gets everything, in order");
            Leave(s, bot);

            FreezeAndSend(s, bot, Blobs);
            ok &= Expect(Dropped(s, bot), "a client that reads nothing for the stall timeout is dropped");
            Connection.StallTimeout = stallTimeout;

            FreezeAndSend(s, bot, Connection.MaxQueuedBytes / BlobBytes * 5 / 4);
            ok &= Expect(Dropped(s, bot), "a client that falls too far behind is dropped");

            s.Join(bot, Timeout);
            ok &= Expect(s.Game.Players.Count == 2 && s.Bot0.InWorld && bot.InWorld, "its hero can join again");
            return ok;
        }
        finally
        {
            Connection.StallTimeout = stallTimeout;
            if (bot.Client != null) { bot.Client.Frozen = false; bot.Client.BytesPerSecond = 0; }
        }
    }

    static Connection FreezeAndSend(Session s, Bot bot, int count, Action last = null, bool shrink = true)
    {
        s.Join(bot, Timeout, receiveBuffer: 16 * 1024);
        var client = bot.Player.InGameClient;
        var connection = (Connection)client.Connection;
        if (shrink) connection.Socket.SendBufferSize = 16 * 1024;
        bot.Client.Frozen = true;
        s.Game.EnqueueTickAction(() =>
        {
            for (var i = 0; i < count; i++)
            {
                var data = new byte[BlobBytes];
                BinaryPrimitives.WriteInt32LittleEndian(data, i);
                client.SendMessage(new GenericBlobMessage(Opcodes.CosmeticItemsBlobMessage) { Data = data });
            }
            last?.Invoke();
            sent.Set();
        });
        sent.Wait(TimeSpan.FromSeconds(5));
        sent.Reset();
        return connection;
    }

    static readonly ManualResetEventSlim sent = new();

    static bool GameGoesOn(Session s)
    {
        int Ticks() => s.Bot0.Client.Received.GetValueOrDefault("GameTickMessage");
        var ticks = Ticks();
        var counter = s.Game.TickCounter;
        return s.WaitUntil(() => s.Game.TickCounter > counter + 120 && Ticks() > ticks + 20, TimeSpan.FromSeconds(10));
    }

    static bool ArrivedInOrder(Session s, Bot bot, int count)
    {
        int[] Numbers() => bot.Client.Inbox.OfType<GenericBlobMessage>().Where(m => m.Data.Length == BlobBytes)
            .Select(m => BinaryPrimitives.ReadInt32LittleEndian(m.Data)).ToArray();
        s.WaitUntil(() => Numbers().Length >= count, Timeout);
        return Numbers().SequenceEqual(Enumerable.Range(0, count)) && bot.Client.UndecodedPackets == 0;
    }

    static bool Dropped(Session s, Bot bot)
    {
        var dropped = s.WaitUntil(() => s.Game.Players.Count == 1, TimeSpan.FromSeconds(15)) && GameGoesOn(s);
        bot.Client.Frozen = false;
        return s.WaitUntil(() => !bot.Client.Connected, Timeout) && dropped;
    }

    static void Leave(Session s, Bot bot)
    {
        bot.Leave();
        s.WaitUntil(() => s.Game.Players.Count == 1, Timeout);
    }
}
