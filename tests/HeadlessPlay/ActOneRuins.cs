using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;

namespace HeadlessPlay;

// The Fallen Star's hunt (#223, #222): few Wretched Mothers, a bonus that ends at three, the ring of the Wretched Queen and
// the hero's line in The Old Ruins.
internal static class ActOneRuins
{
    const int OldRuins = 101351, OldTristramCallout = 174619;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"ruins{Guid.NewGuid():N}"), act: 0, quest: 87700, step: 27, level: 7);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (bot, player) = (s.Bot0, s.Bot0.Player);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        const ActorSno motherSno = ActorSno._zombiefemale_a_tristramquest_unique;

        lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Invulnerable] = true;
        List<Actor> Mothers() => town.GetActorsBySNO(motherSno).Where(m => !m.Dead).ToList();
        s.WaitUntil(() => Mothers().Count >= 3, TimeSpan.FromSeconds(10));
        var mothers = Mothers();
        var perScene = mothers.GroupBy(m => m.CurrentScene?.GlobalID).Select(g => g.Count()).DefaultIfEmpty().Max();
        var ok = Scenarios.Expect(mothers.Count >= 3, $"enough Wretched Mothers for the bonus ({mothers.Count})");
        // A pack may scatter over the border of its scene.
        ok &= Scenarios.Expect(perScene <= 2, $"no crowd of Wretched Mothers in one scene (at most {perScene}, {mothers.Count} in all)");

        // The client draws a red minimap dot for a Quest_Monster it has on its minimap list, and it lists an actor only on
        // ACDCreateActorMessage.
        var near = mothers[0];
        lock (s.Game.UpdateLock) player.ArriveAt(town, new Vector3D(near.Position.X + 25f, near.Position.Y, near.Position.Z));
        ok &= Scenarios.Expect(s.WaitUntil(() => near.IsRevealedToPlayer(player) &&
                bot.Client.Inbox.OfType<ACDCreateActorMessage>().Any(m => m.ActorId == near.DynamicID(player)), TimeSpan.FromSeconds(10)),
            "a Wretched Mother in sight goes on the client's minimap list");
        ok &= Scenarios.Expect(mothers.All(m => m.Attributes[GameAttributes.Quest_Monster]), "87700/27 makes the Wretched Mothers quest targets");

        var queen = town.GetActorsBySNO(ActorSno._zombiefemale_unique_wretchedqueen).FirstOrDefault();
        if (!Scenarios.Expect(queen != null, "the Wretched Queen is in trout_town")) return false;
        ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.Inbox.OfType<MapMarkerInfoMessage>().Any(m => m.Active &&
                m.snoStringList == 52021 && m.Label == StringHashHelper.HashNormal("Unique_WretchedQueen") && MovementHelpers.GetDistance(m.Place.Position, queen.Position) < 1f), TimeSpan.FromSeconds(10)),
            "87700/27 marks the Wretched Queen by name");

        var seen = bot.Client.MarkInbox();
        lock (s.Game.UpdateLock) player.ArriveAt(town, new Vector3D(queen.Position.X + 30f, queen.Position.Y, queen.Position.Z));
        CampaignNavigation.Approach(s, bot, queen.Position, 20f, out _);
        ok &= Scenarios.Expect(Session.LevelAreasAt(town, player.Position).Contains(OldRuins), $"the hero is in The Old Ruins at {player.Position}");
        int Lines() => bot.Client.MessagesAfter(seen).OfType<PlayConvLineMessage>().Count(l => l.PlayLineParams.SNOConversation == OldTristramCallout);
        ok &= Scenarios.Expect(s.WaitUntil(() => Lines() > 0, TimeSpan.FromSeconds(12)), "the hero remarks on Old Tristram");

        lock (s.Game.UpdateLock)
        {
            foreach (var mother in Mothers().Take(3))
                new DeathPayload(new PowerContext { User = player, World = town }, DamageType.Physical, mother).Apply();
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => Mothers().All(m => !m.Attributes[GameAttributes.Quest_Monster]), TimeSpan.FromSeconds(5)),
            "after 3/3 the other mothers are no quest targets");
        return ok;
    }

    public static bool RumfordInTown(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"rumford{Guid.NewGuid():N}"), act: 0, quest: 72095, step: -1, level: 7);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var rumford = town.GetActorsBySNO(ActorSno._captainrumfoord).OfType<InteractiveNPC>().SingleOrDefault(r => r.Visible);
        if (!Scenarios.Expect(rumford != null, "one Captain Rumford is in town")) return false;
        var post = new Vector3D(rumford.Position);
        lock (s.Game.UpdateLock) s.Bot0.Player.ArriveAt(town, new Vector3D(post.X + 12f, post.Y, post.Z));
        // The scripts left for the world run at the first step of a hero.
        s.Bot0.MoveTo(new Vector3D(post.X + 10f, post.Y, post.Z));
        var walked = s.WaitUntil(() => MovementHelpers.GetDistance(rumford.Position, post) > 2f, TimeSpan.FromSeconds(6));
        var ok = Scenarios.Expect(!walked && rumford.Visible, $"Captain Rumford stays at {post} (now at {rumford.Position})");
        rumford.UpdateConversationList();
        var topics = rumford.Topics.Select(c => ConversationMetadata.Get(c.ConversationSNO)).ToList();
        return ok & Scenarios.Expect(topics.Count == 2 && topics.All(t => t.ConversationType == ConversationTypes.TalkMenuGossip),
            $"he offers Captain Daltyn and Tell Me About Yourself ({string.Join(" ", rumford.Topics.Select(c => c.ConversationSNO))})");
    }
}
