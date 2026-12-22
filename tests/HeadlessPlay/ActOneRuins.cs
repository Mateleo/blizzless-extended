using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;

namespace HeadlessPlay;

// The Fallen Star's hunt (#223, #222): minimap dots for the Wretched Mothers, the named ring of the Wretched Queen and the
// hero's line in The Old Ruins.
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
        ok &= Scenarios.Expect(mothers.All(m => m.Attributes[GameAttributes.MinimapActive]), "every living Wretched Mother has a minimap dot");

        var queen = town.GetActorsBySNO(ActorSno._zombiefemale_unique_wretchedqueen).FirstOrDefault();
        if (!Scenarios.Expect(queen != null, "the Wretched Queen is in trout_town")) return false;
        ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.Inbox.OfType<MapMarkerInfoMessage>().Any(m => m.Active &&
                m.snoKnownActorOverride == (int)queen.SNO && MovementHelpers.GetDistance(m.Place.Position, queen.Position) < 1f), TimeSpan.FromSeconds(10)),
            "87700/27 marks the Wretched Queen by name");

        var seen = bot.Client.MarkInbox();
        lock (s.Game.UpdateLock) player.ArriveAt(town, new Vector3D(queen.Position.X + 30f, queen.Position.Y, queen.Position.Z));
        CampaignNavigation.Approach(s, bot, queen.Position, 20f, out _);
        ok &= Scenarios.Expect(Session.LevelAreasAt(town, player.Position).Contains(OldRuins), $"the hero is in The Old Ruins at {player.Position}");
        int Lines() => bot.Client.MessagesAfter(seen).OfType<PlayConvLineMessage>().Count(l => l.PlayLineParams.SNOConversation == OldTristramCallout);
        ok &= Scenarios.Expect(s.WaitUntil(() => Lines() > 0, TimeSpan.FromSeconds(12)), "the hero remarks on Old Tristram");

        for (var i = 0; i < 3; i++)
        {
            var mother = Mothers().FirstOrDefault();
            if (mother == null) break;
            lock (s.Game.UpdateLock)
            {
                new DeathPayload(new PowerContext { User = player, World = town }, DamageType.Physical, mother).Apply();
                ok &= Scenarios.Expect(!mother.Attributes[GameAttributes.MinimapActive], "a dead Wretched Mother loses her dot");
            }
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => Mothers().All(m => !m.Attributes[GameAttributes.MinimapActive]), TimeSpan.FromSeconds(5)),
            "after 3/3 the other mothers lose their dots");
        return ok;
    }
}
