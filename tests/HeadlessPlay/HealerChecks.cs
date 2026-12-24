using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;

namespace HeadlessPlay;

// #336: every town's healer heals, lights the hero up, sounds and says a blessing, on every click.
internal static class HealerChecks
{
    // g_actor_gainedHealth and SoundGroup_priest_heal; Priest_Heal and X1_WestmHub_Healer1.
    const int HealedGlow = 108349, HealerSound = 268129, Blessing = 181330, WestmarchBlessing = 309877;

    // The quest of each act whose hero stands in that act's town; Adventure Mode needs none.
    static readonly (int Act, int? Quest)[] Towns = { (0, 87700), (100, null), (200, 93684), (300, 113910), (400, 284683), (3000, null) };

    public static bool Run(Options o) => Towns.Aggregate(true, (ok, town) => Town(o, town.Act, town.Quest) & ok);

    static bool Town(Options o, int act, int? quest)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"heal{Guid.NewGuid():N}"), act: act, quest: quest, step: quest == null ? null : act == 0 ? 42 : -1, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var healer = bot.Player.World.Actors.Values.OfType<Healer>().FirstOrDefault(h => h.Visible && !h.Hidden);
        if (!Scenarios.Expect(healer != null, $"act {act}: the town has a healer ({bot.Player.World.SNO})")) return false;
        var blessing = healer.SNO == ActorSno._x1_a5_westmhub_healer ? WestmarchBlessing : Blessing;

        bot.Player.Teleport(new Vector3D(healer.Position.X + 8f, healer.Position.Y, healer.Position.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => healer.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(5)), $"act {act}: the hero sees {healer.SNO}"))
            return false;

        var ok = true;
        foreach (var click in new[] { "first", "second" })
        {
            s.WaitUntil(() => !bot.Player.Conversations.IsOpen(blessing), TimeSpan.FromSeconds(20));
            var max = bot.Player.Attributes[GameAttributes.Hitpoints_Max_Total];
            // The second click finds the hero unhurt: retail's clip heals a full health globe, with the same glow.
            if (click == "first") bot.Player.Attributes[GameAttributes.Hitpoints_Cur] = 1f;
            var mark = bot.Client.MarkInbox();
            bot.Use(-1, healer);

            healer.TryGetDynamicID(bot.Player, out var healerId);
            bot.Player.TryGetDynamicID(bot.Player, out var heroId);
            bool Said() => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                .Any(l => l.ActorID == healerId && l.PlayLineParams.SNOConversation == blessing);
            bool Played(int group) => bot.Client.MessagesAfter(mark).OfType<PlayEffectMessage>()
                .Any(m => m.ActorId == heroId && m.Effect == Effect.PlayEffectGroup && m.OptionalParameter == group);
            s.WaitUntil(() => Said() && Played(HealedGlow) && Played(HealerSound), TimeSpan.FromSeconds(3));

            ok &= Scenarios.Expect(bot.Player.Attributes[GameAttributes.Hitpoints_Cur] >= max, $"act {act}, {click} click: the hero is at full health");
            ok &= Scenarios.Expect(Played(HealedGlow), $"act {act}, {click} click: the healing glow {HealedGlow} plays on the hero");
            ok &= Scenarios.Expect(Played(HealerSound), $"act {act}, {click} click: the healing sound {HealerSound} plays on the hero");
            ok &= Scenarios.Expect(Said(), $"act {act}, {click} click: {healer.SNO} says conversation {blessing}");
            ok &= Scenarios.Expect(!bot.Client.MessagesAfter(mark).OfType<NPCInteractOptionsMessage>().Any(m => m.ActorID == healerId),
                $"act {act}, {click} click: no menu");
        }
        return ok;
    }
}
