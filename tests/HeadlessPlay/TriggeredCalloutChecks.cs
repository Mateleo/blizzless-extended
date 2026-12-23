using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;

namespace HeadlessPlay;

internal static class TriggeredCalloutChecks
{
    private const int ArrivalCallout = 100913;
    private const int CathedralEntered = 77312;
    private const int GuardIntro = 79978;
    private const int DefiledFalse1 = 123267;
    private const int DefiledRightOne = 123303;
    private const int FolScoundrelWortham = 135145;
    private const int EliteSighted = 355439;
    private const int InactiveQuestRange = 192863;

    public static bool Run(Options o) => ArrivalBark(o) & ArrivalFall(o) & TriggerVolumes(o) & EliteCallout(o) & AdventureStoryModeOnly(o);

    static bool ArrivalBark(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tca{Guid.NewGuid():N}"), act: 0, quest: 87700, step: -1, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var ok = Scenarios.Expect(s.Game.CurrentQuest == 87700 && s.Game.CurrentStep == -1 && player.World.SNO == WorldSno.trout_town,
            $"hero starts Act I on Overlook Road ({s.Game.CurrentQuest}/{s.Game.CurrentStep}, {player.World.SNO})");
        if (!ok) return false;

        Thread.Sleep(1500);
        ok &= Scenarios.Expect(!bot.Client.MessagesAfter(null).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == ArrivalCallout),
            $"arrival bark {ArrivalCallout} does not fire during the intro before the hero moves");

        var mark = bot.Client.MarkInbox();
        bot.MoveTo(new Vector3D(player.Position.X + 6f, player.Position.Y, player.Position.Z));
        var got = s.WaitUntil(() => Lines(bot, mark, ArrivalCallout).Any(), TimeSpan.FromSeconds(5));
        var line = Lines(bot, mark, ArrivalCallout).FirstOrDefault();
        ok &= Scenarios.Expect(got && line != null && line.ActorID == player.DynamicID(player),
            $"arrival bark {ArrivalCallout} plays for the hero after first step on Overlook Road (got={got}, actor={line?.ActorID}, hero={player.DynamicID(player)})");

        mark = bot.Client.MarkInbox();
        bot.Client.Send(new LoadCompleteMessage { Id = (int)Opcodes.LoadCompleteMessage });
        bot.MoveTo(new Vector3D(player.Position.X + 6f, player.Position.Y, player.Position.Z));
        Thread.Sleep(2000);
        ok &= Scenarios.Expect(!Lines(bot, mark, ArrivalCallout).Any(),
            $"arrival bark {ArrivalCallout} does not replay for the same hero");
        return ok;
    }

    // The jump down into Cathedral Level 1: unseen while loading, then an animation with the data's length. Sent without
    // one, the client never gives the hero back to the player (#329).
    static bool ArrivalFall(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"fall{Guid.NewGuid():N}"), act: 0, quest: 72095, step: 47, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var level = player.World.Game.GetWorld(WorldSno.a1trdun_level01);
        var start = level.StartingPoints.First(point => point.ArrivalAnimationTag > 0);

        var mark = bot.Client.MarkInbox();
        player.ChangeWorld(level, start.Position);
        var ok = Scenarios.Expect(player.Attributes[GameAttributes.Hidden], "the arriving hero is hidden while it loads");
        bot.CompleteLoad();
        PlayAnimationMessage Fall() => bot.Client.MessagesAfter(mark).OfType<PlayAnimationMessage>()
            .FirstOrDefault(m => m.ActorID == player.DynamicID(player));
        ok &= Scenarios.Expect(s.WaitUntil(() => Fall() != null, TimeSpan.FromSeconds(5)), "the hero jumps down into the level");
        ok &= Scenarios.Expect(Fall()?.tAnim[0].Duration is >= 158 and <= 160, $"the jump has its length ({Fall()?.tAnim[0].Duration} ticks)");
        ok &= Scenarios.Expect(!player.Attributes[GameAttributes.Hidden], "the hero is shown once the jump starts");
        return ok;
    }

    static bool TriggerVolumes(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tcv{Guid.NewGuid():N}"), act: 0, quest: 87700, step: -1, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var world = player.World;
        var origin = new Vector3D(player.Position.X, player.Position.Y, player.Position.Z);
        var ok = true;

        var boxOneShot = SpawnTrigger(world, ActorSno._boxtrigger__one_shot_, new Vector3D(origin.X + 80f, origin.Y, origin.Z),
            ConvTags(CathedralEntered));
        ok &= Scenarios.Expect(boxOneShot != null, "BoxTrigger (One Shot) spawned");
        var mark = bot.Client.MarkInbox();
        WalkAcross(s, bot, boxOneShot.Position, 20f, 0f);
        var boxLine = LineAfter(s, bot, mark, CathedralEntered, TimeSpan.FromSeconds(4));
        ok &= Scenarios.Expect(boxLine != null && boxLine.ActorID == player.DynamicID(player),
            $"BoxTrigger (One Shot) plays {CathedralEntered}");
        s.WaitUntil(() => !player.Conversations.IsOpen(CathedralEntered), TimeSpan.FromSeconds(15));
        mark = bot.Client.MarkInbox();
        WalkAcross(s, bot, boxOneShot.Position, 20f, 0f);
        Thread.Sleep(600);
        ok &= Scenarios.Expect(!Lines(bot, mark, CathedralEntered).Any(),
            $"BoxTrigger (One Shot) does not repeat for the same hero");

        var boxRepeatTags = ConvTags(DefiledRightOne);
        AddFloat(boxRepeatTags, MarkerKeys.TriggerBoxX, 8f);
        AddFloat(boxRepeatTags, MarkerKeys.TriggerBoxY, 12f);
        var boxRepeat = SpawnTrigger(world, ActorSno._boxtrigger, new Vector3D(origin.X + 160f, origin.Y, origin.Z), boxRepeatTags);
        ok &= Scenarios.Expect(boxRepeat != null, "BoxTrigger spawned");
        mark = bot.Client.MarkInbox();
        WalkAcross(s, bot, boxRepeat.Position, 16f, 0f);
        ok &= Scenarios.Expect(LineAfter(s, bot, mark, DefiledRightOne, TimeSpan.FromSeconds(4)) != null,
            $"BoxTrigger plays {DefiledRightOne} on entry");

        var sphereTags = ConvTags(DefiledRightOne);
        AddFloat(sphereTags, MarkerKeys.TriggerDistance, 12f);
        var sphere = SpawnTrigger(world, ActorSno._spheretrigger, new Vector3D(origin.X + 240f, origin.Y, origin.Z), sphereTags);
        ok &= Scenarios.Expect(sphere != null, "SphereTrigger spawned");
        player.Conversations.Stop(DefiledRightOne);
        s.WaitUntil(() => !player.Conversations.IsOpen(DefiledRightOne), TimeSpan.FromSeconds(5));
        mark = bot.Client.MarkInbox();
        bot.Player.Teleport(new Vector3D(sphere.Position.X + 25f, sphere.Position.Y, sphere.Position.Z));
        bot.MoveTo(new Vector3D(sphere.Position.X + 20f, sphere.Position.Y, sphere.Position.Z));
        Thread.Sleep(400);
        ok &= Scenarios.Expect(!Lines(bot, mark, DefiledRightOne).Any(),
            "SphereTrigger ignores hero outside TriggerDistance");
        WalkAcross(s, bot, sphere.Position, 18f, 0f);
        ok &= Scenarios.Expect(LineAfter(s, bot, mark, DefiledRightOne, TimeSpan.FromSeconds(4)) != null,
            $"SphereTrigger plays {DefiledRightOne} inside TriggerDistance");

        var proxTags = ConvTags(DefiledFalse1);
        AddFloat(proxTags, MarkerKeys.TriggerBoxX, 19.779f);
        var prox = SpawnTrigger(world, ActorSno._proximitytrigger, new Vector3D(origin.X + 320f, origin.Y, origin.Z), proxTags);
        ok &= Scenarios.Expect(prox != null, "ProximityTrigger spawned");
        mark = bot.Client.MarkInbox();
        WalkAcross(s, bot, prox.Position, 25f, 0f);
        ok &= Scenarios.Expect(LineAfter(s, bot, mark, DefiledFalse1, TimeSpan.FromSeconds(4)) != null,
            $"ProximityTrigger plays player line {DefiledFalse1} without Scoundrel");

        var folTags = ConvTags(FolScoundrelWortham);
        AddFloat(folTags, MarkerKeys.TriggerDistance, 15f);
        var sphereOneShot = SpawnTrigger(world, ActorSno._spheretrigger__one_shot_, new Vector3D(origin.X + 400f, origin.Y, origin.Z), folTags);
        ok &= Scenarios.Expect(sphereOneShot != null, "SphereTrigger (One Shot) spawned");
        mark = bot.Client.MarkInbox();
        WalkAcross(s, bot, sphereOneShot.Position, 22f, 0f);
        Thread.Sleep(600);
        ok &= Scenarios.Expect(!Lines(bot, mark, FolScoundrelWortham).Any(),
            $"Follower callout {FolScoundrelWortham} stays silent without Scoundrel");

        var scoundrel = HireScoundrel(world, player);
        s.WaitUntil(() => scoundrel.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(3));
        mark = bot.Client.MarkInbox();
        WalkAcross(s, bot, sphereOneShot.Position, 22f, 0f);
        var folLine = LineAfter(s, bot, mark, FolScoundrelWortham, TimeSpan.FromSeconds(4));
        ok &= Scenarios.Expect(folLine != null && folLine.ActorID == scoundrel.DynamicID(player),
            $"Follower callout {FolScoundrelWortham} plays once Scoundrel is active");
        player.ActiveHireling = null;
        scoundrel.Destroy();

        var gatedTags = ConvTags(DefiledRightOne);
        gatedTags.Add(MarkerKeys.QuestRange, new TagMapEntry(MarkerKeys.QuestRange.ID, InactiveQuestRange, 2));
        AddFloat(gatedTags, MarkerKeys.TriggerDistance, 15f);
        var gated = SpawnTrigger(world, ActorSno._spheretrigger__one_shot_, new Vector3D(origin.X + 480f, origin.Y, origin.Z), gatedTags);
        ok &= Scenarios.Expect(gated != null, "QuestRange-gated trigger spawns");
        if (gated != null)
        {
            player.Conversations.Stop(DefiledRightOne);
            s.WaitUntil(() => !player.Conversations.IsOpen(DefiledRightOne), TimeSpan.FromSeconds(5));
            mark = bot.Client.MarkInbox();
            WalkAcross(s, bot, gated.Position, 22f, 0f);
            Thread.Sleep(600);
            ok &= Scenarios.Expect(!Lines(bot, mark, DefiledRightOne).Any(),
                $"QuestRange-gated trigger does not fire when range {InactiveQuestRange} is inactive");
        }

        var guard = SpawnTrigger(world, ActorSno._tristramgateguardr_event, new Vector3D(origin.X + 560f, origin.Y, origin.Z), ConvTags(GuardIntro));
        ok &= Scenarios.Expect(guard != null, "Gate guard NPC spawns");
        if (guard != null)
        {
            bot.Player.Teleport(new Vector3D(guard.Position.X + 20f, guard.Position.Y, guard.Position.Z));
            s.WaitUntil(() => guard.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(3));
            mark = bot.Client.MarkInbox();
            WalkAcross(s, bot, guard.Position, 20f, 5f);
            ok &= Scenarios.Expect(LineAfter(s, bot, mark, GuardIntro, TimeSpan.FromSeconds(4)) != null,
                $"NPC with TriggeredConversation plays {GuardIntro}");
        }

        return ok;
    }

    static bool EliteCallout(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tce{Guid.NewGuid():N}"), act: 0, quest: 87700, step: -1, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var world = bot.Player.World;
        var origin = new Vector3D(bot.Player.Position.X, bot.Player.Position.Y, bot.Player.Position.Z);
        var ok = true;

        // Two packs: the first is called out once, the second falls within the pause between two callouts.
        foreach (var (pack, expected) in new[] { (1, 1), (2, 0) })
        {
            var place = new Vector3D(origin.X + 100f * pack, origin.Y, origin.Z);
            for (var n = 0; n < 3; n++)
                new Champion(world, ActorSno._zombie_a, new TagMap()) { GroupId = pack, AdjustPosition = false }
                    .EnterWorld(new Vector3D(place.X, place.Y + 4f * n, place.Z));
            var mark = bot.Client.MarkInbox();
            WalkAcross(s, bot, place, 38f, 20f);
            LineAfter(s, bot, mark, EliteSighted, TimeSpan.FromSeconds(3));
            var lines = Lines(bot, mark, EliteSighted).Count();
            ok &= Scenarios.Expect(lines == expected, $"champion pack {pack} is called out {expected} times ({lines})");
        }
        return ok;
    }

    static bool AdventureStoryModeOnly(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tcm{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var tags = ConvTags(DefiledRightOne);
        tags.Add(MarkerKeys.StoryModeOnly, new TagMapEntry(MarkerKeys.StoryModeOnly.ID, 1, 0));
        AddFloat(tags, MarkerKeys.TriggerDistance, 20f);
        var actor = ActorFactory.Create(s.Bot0.Player.World, ActorSno._spheretrigger__one_shot_, tags);
        return Scenarios.Expect(actor == null, "StoryModeOnly trigger is skipped in Adventure Mode");
    }

    static TagMap ConvTags(int convSno) => new()
    {
        { MarkerKeys.TriggeredConversation, new TagMapEntry(MarkerKeys.TriggeredConversation.ID, convSno, 2) }
    };

    static void AddFloat(TagMap tags, TagKeyFloat key, float value)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(1);
        bw.Write(key.ID);
        bw.Write(value);
        ms.Position = 0;
        tags.Add(key, new TagMapEntry(ms));
    }

    static Actor SpawnTrigger(World world, ActorSno sno, Vector3D pos, TagMap tags)
    {
        var actor = ActorFactory.Create(world, sno, tags);
        if (actor == null) return null;
        actor.AdjustPosition = false;
        actor.EnterWorld(pos);
        return actor;
    }

    static Scoundrel HireScoundrel(World world, DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player player)
    {
        var scoundrel = new Scoundrel(world, ActorSno._hireling_scoundrel, new TagMap());
        scoundrel.SetUpAttributes(player);
        scoundrel.GBHandle.Type = 4;
        scoundrel.GBHandle.GBID = StringHashHelper.HashItemName("Scoundrel");
        scoundrel.Attributes[GameAttributes.Pet_Creator] = player.PlayerIndex + 1;
        scoundrel.Attributes[GameAttributes.Pet_Type] = 1;
        scoundrel.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
        scoundrel.Attributes[GameAttributes.Untargetable] = false;
        scoundrel.Attributes[GameAttributes.NPC_Is_Escorting] = true;
        scoundrel.EnterWorld(player.Position);
        scoundrel.Brain = new HirelingBrain(scoundrel, player);
        player.ActiveHireling = scoundrel;
        return scoundrel;
    }

    static void WalkAcross(Session s, Bot bot, Vector3D center, float fromDist, float toDist)
    {
        bot.Player.Teleport(new Vector3D(center.X + fromDist, center.Y, center.Z));
        for (float d = fromDist - 3f; d >= toDist; d -= 3f)
        {
            bot.MoveTo(new Vector3D(center.X + d, center.Y, center.Z));
            Thread.Sleep(100);
        }
    }

    static IEnumerable<PlayConvLineMessage> Lines(Bot bot, GameMessage mark, int conversation) =>
        bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>().Where(l => l.PlayLineParams.SNOConversation == conversation);

    static PlayConvLineMessage LineAfter(Session s, Bot bot, GameMessage mark, int conversation, TimeSpan wait)
    {
        s.WaitUntil(() => Lines(bot, mark, conversation).Any(), wait);
        return Lines(bot, mark, conversation).FirstOrDefault();
    }
}
