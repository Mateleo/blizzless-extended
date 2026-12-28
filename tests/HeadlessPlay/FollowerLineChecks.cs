using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using ConversationData = DiIiS_NA.Core.MPQ.FileFormats.Conversation;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// #398: the hired follower says the lines the data gives them, in talks and in callouts, and nobody speaks for one who isn't hired.
internal static class FollowerLineChecks
{
    internal enum Follower { Nobody, Templar, Scoundrel, Enchantress }

    private const int AbattoirCallout = 294218;

    private static readonly Follower[] Hired = { Follower.Templar, Follower.Scoundrel, Follower.Enchantress };

    // One callout of the map in each act, and those who have a line in it. Act V's is in the Abattoir, which the server doesn't
    // generate: its trigger is put in Westmarch instead.
    private static readonly (int Act, int Quest, int Step, WorldSno World, int Callout, Follower[] Speakers)[] Places =
    {
        (0, 72061, -1, WorldSno.trout_town, 129100, Hired),
        (100, 57337, -1, WorldSno.caout_town, 194659, Hired),
        (200, 93595, -1, WorldSno.a3_battlefields_02, 190647, Hired),
        (300, 112498, -1, WorldSno.a4dun_garden_of_hope_01, 206944, Hired),
        (400, 257120, -1, WorldSno.x1_westmarch_hub, AbattoirCallout, new[] { Follower.Scoundrel, Follower.Enchantress }),
        (3000, -1, -1, WorldSno.trout_town, 129100, Hired),
    };

    public static bool Run(Options o) => EveryLine(o) & Places.Aggregate(true, (ok, place) => ok & OnTheMap(o, place));

    private static bool EveryLine(Options o)
    {
        using var s = Start(o, 0, 87700, -1);
        var player = s.Bot0.Player;
        var talks = MPQStorage.Data.Assets[SNOGroup.Conversation].Values
            .Where(asset => asset.Data is ConversationData talk && Hired.Any(who => Names(talk, talk.RootTreeNodes, who)))
            .OrderBy(asset => asset.SNOId).ToList();
        var ok = Scenarios.Expect(talks.Count > 900, $"{talks.Count} talks have a line for a follower");
        foreach (var who in new[] { Follower.Nobody }.Concat(Hired))
        {
            lock (s.Game.UpdateLock) player.ActiveHireling = null;
            var follower = who == Follower.Nobody ? null : Hire(player, who);
            var mark = s.Bot0.Client.MarkInbox();
            foreach (var asset in talks)
                lock (s.Game.UpdateLock) PlayThrough(player, asset.SNOId);
            Thread.Sleep(3000);
            var spoken = s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                .ToLookup(line => line.PlayLineParams.SNOConversation, line => (Sno: (ActorSno)line.PlayLineParams.SNOSpeakerActor, Id: line.ActorID));
            var strangers = talks.Where(asset => spoken[asset.SNOId].Any(line => FollowerOf(line.Sno) is { } speaker && speaker != who)).ToList();
            ok &= Scenarios.Expect(strangers.Count == 0, $"{who} hired: no other follower speaks ({Names(strangers)})");
            if (follower == null)
            {
                var halves = talks.Where(asset => IsFollowersOwn(asset) && OnlyForFollowers(asset) && spoken[asset.SNOId].Any()).ToList();
                ok &= Scenarios.Expect(halves.Count == 0, $"nobody hired: the followers' own talks stay silent ({Names(halves)})");
                continue;
            }
            var id = follower.DynamicID(player);
            var expected = talks.Where(asset => MustSpeak(Data(asset), Data(asset).RootTreeNodes, who)).ToList();
            foreach (var (kind, own) in new[] { ("callouts and banter", true), ("other talks", false) })
            {
                var due = expected.Where(asset => IsFollowersOwn(asset) == own).ToList();
                var silent = due.Where(asset => spoken[asset.SNOId].All(line => line.Id != id)).ToList();
                ok &= Scenarios.Expect(due.Count > 20 && silent.Count == 0, $"{who} hired: speaks in all {due.Count} {kind} with a line for them ({silent.Count} silent: {Names(silent)})");
            }
        }
        return ok;
    }

    private static bool OnTheMap(Options o, (int Act, int Quest, int Step, WorldSno World, int Callout, Follower[] Speakers) place)
    {
        using var s = Start(o, place.Act, place.Quest, place.Step);
        var bot = s.Bot0;
        var player = bot.Player;
        var world = s.Game.GetWorld(place.World);
        if (player.World != world)
        {
            player.ChangeWorld(world, world.StartingPoints.First().Position);
            bot.CompleteLoad();
        }
        var where = $"{(place.Act == 3000 ? "Adventure Mode" : $"Act {place.Act / 100 + 1}")}, {place.World}";
        var trigger = world.Actors.Values.FirstOrDefault(a => a.Tags != null && a.Tags.ContainsKey(MarkerKeys.TriggeredConversation) &&
            a.Tags[MarkerKeys.TriggeredConversation].Id == place.Callout);
        if (place.Callout == AbattoirCallout) trigger = Place(world, ActorSno._boxtrigger, player.Position, new TagMap
        {
            { MarkerKeys.TriggeredConversation, new TagMapEntry(MarkerKeys.TriggeredConversation.ID, AbattoirCallout, 2) }
        });
        if (!Scenarios.Expect(trigger != null, $"{where}: the marker of callout {place.Callout} is there")) return false;
        var ok = true;
        foreach (var who in new[] { Follower.Nobody }.Concat(Hired))
        {
            lock (s.Game.UpdateLock) player.ActiveHireling = null;
            trigger = Renew(trigger);
            var spot = trigger.Position;
            player.Teleport(new Vector3D(spot.X + 90f, spot.Y, spot.Z));
            var follower = who == Follower.Nobody ? null : Hire(player, who);
            var mark = bot.Client.MarkInbox();
            for (var yards = 88f; yards >= 0f; yards -= 4f)
            {
                bot.MoveTo(new Vector3D(spot.X + yards, spot.Y, spot.Z));
                Thread.Sleep(40);
            }
            List<PlayConvLineMessage> Lines() => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                .Where(line => line.PlayLineParams.SNOConversation == place.Callout && FollowerOf((ActorSno)line.PlayLineParams.SNOSpeakerActor) != null).ToList();
            if (place.Speakers.Contains(who))
                ok &= Scenarios.Expect(s.WaitUntil(() => Lines().Any(), TimeSpan.FromSeconds(10)) && Lines()[0].ActorID == follower.DynamicID(player),
                    $"{where}: the hired {who} speaks up at callout {place.Callout}");
            else
            {
                s.WaitUntil(() => !player.Conversations.IsOpen(place.Callout), TimeSpan.FromSeconds(10));
                ok &= Scenarios.Expect(Lines().Count == 0, $"{where}: no follower speaks at callout {place.Callout} with {who} hired");
            }
            player.Conversations.Stop(place.Callout);
        }
        return ok;
    }

    private static Session Start(Options o, int act, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"fol{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        player.HirelingTemplarUnlocked = player.HirelingScoundrelUnlocked = player.HirelingEnchantressUnlocked = true;
        return s;
    }

    internal static Hireling Hire(Player player, Follower who)
    {
        var sno = who switch
        {
            Follower.Templar => ActorSno._hireling_templar,
            Follower.Scoundrel => ActorSno._hireling_scoundrel,
            _ => ActorSno._hireling_enchantress
        };
        lock (player.World.Game.UpdateLock)
        {
            Hireling hireling = who switch
            {
                Follower.Templar => new Templar(player.World, sno, new TagMap()),
                Follower.Scoundrel => new Scoundrel(player.World, sno, new TagMap()),
                _ => new Enchantress(player.World, sno, new TagMap())
            };
            hireling.SetUpAttributes(player);
            hireling.GBHandle.Type = 4;
            hireling.GBHandle.GBID = StringHashHelper.HashItemName(who.ToString());
            hireling.Attributes[GameAttributes.Pet_Creator] = player.PlayerIndex + 1;
            hireling.Attributes[GameAttributes.Pet_Type] = 1;
            hireling.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
            hireling.Attributes[GameAttributes.Untargetable] = false;
            hireling.Attributes[GameAttributes.NPC_Is_Escorting] = true;
            hireling.EnterWorld(player.Position);
            hireling.Brain = new HirelingBrain(hireling, player);
            player.ActiveHireling = hireling;
            hireling.Reveal(player);
            return hireling;
        }
    }

    private static void PlayThrough(Player player, int talk)
    {
        player.Conversations.StopAll();
        player.Conversations.StartConversation(talk);
        for (var line = 0; line < 60 && player.Conversations.IsOpen(talk); line++)
            player.Conversations.Consume(player.InGameClient, new AdvanceConvMessage { SNOConversation = talk });
        player.Conversations.StopAll();
    }

    // The same placement, for a hero who hasn't passed it, at any point of the story.
    private static Actor Renew(Actor trigger)
    {
        var (world, spot) = (trigger.World, trigger.Position);
        var tags = new TagMap();
        foreach (var entry in trigger.Tags.TagMapEntries.Where(entry => entry.TagID != MarkerKeys.QuestRange.ID)) tags.Add(new TagKeyInt(entry.TagID), entry);
        var (axis, w, scale) = (trigger.RotationAxis, trigger.RotationW, trigger.Scale);
        trigger.Destroy();
        return Place(world, trigger.SNO, spot, tags, next => (next.RotationAxis, next.RotationW, next.Scale) = (axis, w, scale));
    }

    private static Actor Place(World world, ActorSno sno, Vector3D spot, TagMap tags, Action<Actor> prepare = null)
    {
        var actor = ActorFactory.Create(world, sno, tags);
        actor.AdjustPosition = false;
        prepare?.Invoke(actor);
        actor.EnterWorld(new Vector3D(spot.X, spot.Y, spot.Z));
        return actor;
    }

    private static ConversationData Data(Asset asset) => (ConversationData)asset.Data;
    private static string Names(List<Asset> talks) => string.Join(", ", talks.Take(6).Select(talk => $"{talk.SNOId} {talk.Name}"));

    private static bool IsFollowersOwn(Asset asset) => Data(asset).ConversationType is ConversationTypes.FollowerCallout
        or ConversationTypes.FollowerBanter or ConversationTypes.FollowerSoundset;

    // Leah's few callouts, to which a follower answers, are hers.
    private static bool OnlyForFollowers(Asset asset)
    {
        var talk = Data(asset);
        return new[] { talk.SNOPrimaryNpc, talk.SNOAltNpc1, talk.SNOAltNpc2, talk.SNOAltNpc3, talk.SNOAltNpc4 }.All(sno => sno <= 0 || FollowerOf((ActorSno)sno) != null);
    }

    private static Follower? FollowerOf(ActorSno sno) => sno switch
    {
        ActorSno._templar or ActorSno._hireling_templar => Follower.Templar,
        ActorSno._scoundrel or ActorSno._hireling_scoundrel => Follower.Scoundrel,
        ActorSno._enchantress or ActorSno._hireling_enchantress => Follower.Enchantress,
        _ => null
    };

    private static Follower? FollowerOf(ConversationData talk, Speaker speaker) => speaker switch
    {
        Speaker.TemplarFollower => Follower.Templar,
        Speaker.ScoundrelFollower => Follower.Scoundrel,
        Speaker.EnchantressFollower => Follower.Enchantress,
        Speaker.PrimaryNPC => FollowerOf((ActorSno)talk.SNOPrimaryNpc),
        Speaker.AltNPC1 => FollowerOf((ActorSno)talk.SNOAltNpc1),
        Speaker.AltNPC2 => FollowerOf((ActorSno)talk.SNOAltNpc2),
        Speaker.AltNPC3 => FollowerOf((ActorSno)talk.SNOAltNpc3),
        Speaker.AltNPC4 => FollowerOf((ActorSno)talk.SNOAltNpc4),
        _ => null
    };

    private static bool Names(ConversationData talk, List<ConversationTreeNode> nodes, Follower who) => (nodes ?? []).Any(node =>
        node.ConvNodeType == 3 && FollowerOf(talk, node.LineSpeaker) == who ||
        Names(talk, node.TrueNodes, who) || Names(talk, node.FalseNodes, who) || Names(talk, node.ChildNodes, who));

    // Whether the follower speaks whatever is picked at random: node types are 1 condition, 3 line, 4 one of its children, 6 is its speaker there.
    private static bool MustSpeak(ConversationData talk, List<ConversationTreeNode> nodes, Follower who) => (nodes ?? []).Any(node => node.ConvNodeType switch
    {
        3 => FollowerOf(talk, node.LineSpeaker) == who,
        4 => node.ChildNodes.Count > 0 && node.ChildNodes.All(child => MustSpeak(talk, [child], who)),
        1 => MustSpeak(talk, node.TrueNodes, who) && MustSpeak(talk, node.FalseNodes, who),
        6 when node.LineSpeaker == Speaker.Player => MustSpeak(talk, node.TrueNodes, who),
        6 when FollowerOf(talk, node.LineSpeaker) is { } asked => MustSpeak(talk, asked == who ? node.TrueNodes : node.FalseNodes, who),
        6 => MustSpeak(talk, node.TrueNodes, who) && MustSpeak(talk, node.FalseNodes, who),
        _ => false
    });
}
