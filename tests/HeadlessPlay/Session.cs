using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

public sealed class Bot
{
    const int HealthPotion = 30211;
    long? lastPotion;
    public readonly int Index;
    public readonly Toon Toon;
    public readonly Game Game;
    public BotClient Client { get; private set; }
    public OfflineBattleClient.RecordingBattleClient Bnet { get; private set; }
    public Bot(int index, Toon toon, Game game) { Index = index; Toon = toon; Game = game; }

    public Player Player => Game.Players.Values.FirstOrDefault(p => p.Toon.PersistentID == Toon.PersistentID ||
                                                                    p.ChallengeEnteredAs == Toon.PersistentID);
    public string Name => Toon.Name;
    public bool InWorld => Player is { World: not null, BetweenWorlds: false, InGameClient.TickingEnabled: true } p &&
                           (p.Position.X != 0 || p.Position.Y != 0);

    public void Join(int port, int receiveBuffer = 0)
    {
        Bnet = OfflineBattleClient.LogIn(Toon);
        Client = new BotClient(port, receiveBuffer) { Observer = MovementAudit.Enabled ? MovementAudit.For(this) : null };
        Client.Join(Toon.D3EntityId.IdLow, Game.GameId);
    }

    public void Leave() => Client?.Close();

    public void CompleteLoad() => Client.Send(new LoadCompleteMessage { Id = (int)Opcodes.LoadCompleteMessage });

    // For the whole session: each new place takes the plain attribute away as it finishes loading.
    public void Protect()
    {
        var fixedMap = Player.Attributes.FixedMap;
        lock (Player.World.Game.UpdateLock)
        {
            if (!fixedMap.Contains(FixedAttribute.Invulnerable)) fixedMap.Add(FixedAttribute.Invulnerable, a => a[GameAttributes.Invulnerable] = true);
            Player.Attributes.BroadcastChangedIfRevealed();
        }
    }

    public void DrinkPotionIfLow()
    {
        var player = Player;
        if (player == null || player.Dead || player.Attributes[GameAttributes.Hitpoints_Cur] >=
            player.Attributes[GameAttributes.Hitpoints_Max_Total] / 2f) return;
        if (lastPotion is long previous && System.Diagnostics.Stopwatch.GetElapsedTime(previous).TotalSeconds <
            GameModsConfig.Instance.Health.PotionCooldown) return;

        Use(HealthPotion, null);
        lastPotion = System.Diagnostics.Stopwatch.GetTimestamp();
        Log.Info($"{Name} requested a health potion at {Game.CurrentQuest}/{Game.CurrentStep}");
    }

    public void Use(int powerSno, Actor target) => Client.Send(new TargetMessage
    {
        Id = (int)Opcodes.TargetMessage,
        Type = 0,
        TargetID = target == null ? 0xFFFFFFFF : target.DynamicID(Player),
        Place = new WorldPlace { Position = target?.Position ?? Player.Position, WorldID = Player.World.GlobalID },
        PowerSNO = powerSno,
        annItemBeingUsed = -1,
        ComboLevel = 0,
        AnimPreplayData = null,
    });

    public void MoveTo(Vector3D pos) => Client.Send(new ACDClientTranslateMessage
    {
        Id = (int)Opcodes.ACDClientTranslateMessage,
        TickBase = Game.TickCounter,
        TicksAhead = 0,
        Position = pos,
        Angle = 0f,
        MovementSpeed = 0f,
        MoveFlags = 0,
        AnimationTag = -1,
        SnoPower = null,
    });
}

public sealed class Session : IDisposable
{
    static int _nextGameId = 900000;
    public readonly Options Options;
    public readonly Game Game;
    public readonly List<Bot> Bots = new();
    internal bool FastTravelSteps { get; set; }
    public Bot Bot0 => Bots[0];

    readonly CancellationTokenSource stopTrace = new();
    Task trace;

    internal void StartCampaignTrace()
    {
        if (Runner.CampaignTrace != null) trace ??= SampleCampaign();
    }

    async Task SampleCampaign()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        try
        {
            while (await timer.WaitForNextTickAsync(stopTrace.Token))
                foreach (var bot in Bots)
                    if (bot.Player is { } player && DiIiS_NA.REST.CampaignSnapshot.Capture(player) is { } frame)
                        Runner.CampaignTrace.WriteLine(frame);
        }
        catch (OperationCanceledException) when (stopTrace.IsCancellationRequested) { }
    }

    public Session(Options o, IReadOnlyList<Toon> toons, int? act = null, int? quest = null, int? step = null, int? level = null, int? difficulty = null, bool hardcore = false,
        Game.Mode mode = Game.Mode.Campaign, bool deferCampaignTrace = false)
    {
        Options = o;
        var id = Interlocked.Increment(ref _nextGameId);
        HostSetup.Backend.CreateGame(id, level ?? Math.Max(1, (int)toons[0].Level), act ?? o.Act, difficulty ?? o.Difficulty,
            quest ?? -1, step ?? -1, hardcore, (int)mode);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        Game game;
        while ((game = GameManager.GetGameById(id)) == null || game.QuestProgress == null || game.CurrentAct == -1)
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"game {id} was not created");
            Thread.Sleep(50);
        }
        lock (game.Players) { }
        Game = game;
        for (var i = 0; i < toons.Count; i++) Bots.Add(new Bot(i, toons[i], game));
        if (!deferCampaignTrace) StartCampaignTrace();
    }

    public void JoinAll(TimeSpan perBot)
    {
        foreach (var bot in Bots.Where(b => b.Client == null || !b.Client.Connected)) Join(bot, perBot);
    }

    public void Join(Bot bot, TimeSpan timeout, int receiveBuffer = 0)
    {
        bot.Join(Options.Port, receiveBuffer);
        if (!WaitUntil(() => bot.InWorld, timeout))
            throw new TimeoutException($"{bot.Name} never entered a world (bot: {bot.Client.CloseReason ?? "connected"}, packets {bot.Client.Packets})");
        if (!Monitor.TryEnter(Game.Players, timeout))
            throw new TimeoutException($"{bot.Name}'s server-side join never finished");
        Monitor.Exit(Game.Players);
        bot.CompleteLoad();
        if (!WaitUntil(() => bot.Player is { } player && !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5)))
            throw new TimeoutException($"{bot.Name} never completed loading");
    }

    public bool WaitUntil(Func<bool> cond, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            try { if (cond()) return true; } catch { }
            Thread.Sleep(50);
        }
        return false;
    }

    public static int[] LevelAreasAt(World world, Vector3D pos)
    {
        var scenes = world.QuadTree.Query<Scene>(new System.Drawing.RectangleF(pos.X - 1f, pos.Y - 1f, 2f, 2f));
        return scenes.Where(s => s.Specification != null).SelectMany(s => s.Specification.SNOLevelAreas).Where(a => a != -1).Distinct().ToArray();
    }

    public void Dispose()
    {
        stopTrace.Cancel();
        foreach (var b in Bots) b.Leave();
        trace?.GetAwaiter().GetResult();
        stopTrace.Dispose();
        foreach (var finding in PlaythroughWatch.Findings(Game)) Log.Info($"FINDING {finding}");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!Game.Players.IsEmpty && DateTime.UtcNow < deadline) Thread.Sleep(50);
    }
}
