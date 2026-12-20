using System.Diagnostics;
using System.Collections.Concurrent;
using System.Net.Sockets;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;

namespace HeadlessPlay;

/// <summary>
/// A bot that speaks the game-server protocol over a real TCP socket: it frames and encodes its
/// messages with the production GameBitBuffer/GameMessage code and decodes everything the server
/// sends back with the same message classes.
/// </summary>
public sealed class BotClient : IDisposable
{
    readonly TcpClient _tcp;
    readonly NetworkStream _stream;
    readonly Thread _reader;
    readonly object _sendLock = new();
    volatile bool _closed;

    public readonly ConcurrentDictionary<string, int> Received = new();
    public readonly ConcurrentQueue<GameMessage> Inbox = new();
    readonly ConcurrentQueue<(TimeSpan At, GameMessage Message)> _timeline = new();
    public int Packets, UndecodedPackets, BytesIn, DroppedMessages;
    public string CloseReason;
    public bool Connected => !_closed;

    public BotClient(int port)
    {
        _tcp = new TcpClient { NoDelay = true };
        _tcp.Connect("127.0.0.1", port);
        _stream = _tcp.GetStream();
        _reader = new Thread(ReadLoop) { IsBackground = true, Name = "bot-reader" };
        _reader.Start();
    }

    public void Send(GameMessage message)
    {
        var buffer = new GameBitBuffer(512);
        buffer.WriteInt(32, 0);
        buffer.EncodeMessage(message);
        var packet = buffer.GetPacketAndReset();
        lock (_sendLock) _stream.Write(packet);
    }

    public void Join(ulong heroId, int gameId) => Send(new JoinBNetGameMessage
    {
        Id = (int)Opcodes.JoinBNetGameMessage,
        HeroID = heroId,
        SGameId = gameId,
        AuthToken = 0,
        XLocale = 2,
        ProtocolHash = unchecked((int)0x21EEE08D),
        SNOPackHash = 0,
    });

    public T WaitFor<T>(Func<T, bool> match, TimeSpan timeout) where T : GameMessage
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            foreach (var m in Inbox) if (m is T t && match(t)) return t;
            Thread.Sleep(20);
        }
        return null;
    }

    public GameMessage MarkInbox() => Inbox.LastOrDefault();

    public IEnumerable<GameMessage> MessagesAfter(GameMessage mark)
    {
        var snapshot = Inbox.ToArray();
        // If the queue has evicted the mark, every retained message is newer.
        var index = Array.FindIndex(snapshot, message => ReferenceEquals(message, mark));
        return snapshot.Skip(index + 1);
    }

    /// <summary>The time shown by the clock every bot's messages are dated with.</summary>
    public static TimeSpan Now => Stopwatch.GetElapsedTime(0);

    /// <summary>The messages received since then, with their time of arrival.</summary>
    public List<(TimeSpan At, GameMessage Message)> Since(TimeSpan start) =>
        _timeline.ToArray().Where(entry => entry.At >= start).ToList();

    void ReadLoop()
    {
        var pending = new List<byte>();
        var chunk = new byte[1 << 16];
        try
        {
            while (true)
            {
                var n = _stream.Read(chunk, 0, chunk.Length);
                if (n <= 0) { CloseReason = "server closed the connection"; break; }
                BytesIn += n;
                pending.AddRange(chunk.AsSpan(0, n).ToArray());
                while (pending.Count >= 4)
                {
                    var size = ReadSize(pending);
                    if (size < 4) { CloseReason = $"bad packet size {size}"; return; }
                    if (pending.Count < size) break;
                    var packet = pending.GetRange(0, size).ToArray();
                    pending.RemoveRange(0, size);
                    Decode(packet);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException)
        {
            CloseReason ??= ex.GetType().Name + ": " + ex.Message;
        }
        finally { _closed = true; }
    }

    static int ReadSize(List<byte> pending)
    {
        var header = new GameBitBuffer(pending.GetRange(0, 4).ToArray());
        return header.ReadInt(32);
    }

    void Decode(byte[] packet)
    {
        Packets++;
        var buffer = new GameBitBuffer(packet);
        var end = packet.Length * 8;
        buffer.Position = 32;
        try
        {
            while (end - buffer.Position >= 10)
            {
                var message = buffer.ParseMessage();
                if (message == null) { UndecodedPackets++; return; }
                Received.AddOrUpdate(message.GetType().Name, 1, (_, c) => c + 1);
                if (message is not DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Tick.GameTickMessage)
                {
                    Inbox.Enqueue(message);
                    while (Inbox.Count > 20000 && Inbox.TryDequeue(out _)) Interlocked.Increment(ref DroppedMessages);
                    _timeline.Enqueue((Now, message));
                    while (_timeline.Count > 20000 && _timeline.TryDequeue(out _)) { }
                }
            }
        }
        catch (Exception)
        {
            // A message class without a usable Parse; the rest of this packet can't be framed.
            UndecodedPackets++;
        }
    }

    /// <summary>Hangs up like a client quitting; the server sees a disconnect.</summary>
    public void Close() { try { _tcp.Client.Shutdown(SocketShutdown.Both); } catch { } _tcp.Close(); }

    public void Dispose()
    {
        _closed = true;
        try { _tcp.Close(); } catch { }
    }
}
