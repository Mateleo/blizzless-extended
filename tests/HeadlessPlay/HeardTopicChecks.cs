using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

// #516: a topic the hero has heard stays heard in their later games. Nek the Brawler's "Brawling" in the Hidden Camp at
// 80322/82: the blue asterisk goes once it is heard, and does not come back in a new game, while a hero who never heard it keeps it.
internal static class HeardTopicChecks
{
    const int Topic = 4, Brawling = 275450, Quest = 80322, Step = 82;
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    public static bool Run(Options o)
    {
        var heroes = HostSetup.EnsureToons(o, 2, $"heard{Guid.NewGuid():N}");
        var (listener, other) = (heroes[0], heroes[1]);
        var ok = true;
        Vector3D at;
        using (var s = new Session(o, new[] { listener }, act: 100, quest: Quest, step: Step, level: 60))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var nek = Nek(bot);
            if (!Scenarios.Expect(nek != null && Icon(nek, bot) == Topic, $"{Quest}/{Step}: Nek has the blue asterisk (icon {(nek == null ? "no Nek" : Icon(nek, bot))})"))
                return false;
            at = nek.Position;
            foreach (var topic in Unheard(nek, bot))
            {
                Approach(s, bot, nek);
                bot.Use(-1, nek);
                s.WaitUntil(() => false, TimeSpan.FromMilliseconds(300));
                bot.Client.Send(new NPCSelectConversationMessage { Id = (int)Opcodes.NPCSelectConversationMessage, ConversationSNO = topic });
                s.WaitUntil(() => bot.Player.Conversations.IsOpen(topic), Wait);
                lock (s.Game.UpdateLock) bot.Player.Conversations.Stop(topic);
            }
            ok &= Scenarios.Expect(s.WaitUntil(() => Icon(nek, bot) != Topic, Wait), $"once heard, the asterisk goes (icon {Icon(nek, bot)})");
            ok &= Scenarios.Expect(s.WaitUntil(() => Saved(listener.PersistentID).Contains(Brawling), TimeSpan.FromSeconds(10)),
                $"the hero's row keeps Brawling ({string.Join(",", Saved(listener.PersistentID))})");
        }

        using (var s = new Session(o, new[] { listener, other }, act: 100, quest: Quest, step: Step, level: 60))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var (again, fresh) = (s.Bots[0], s.Bots[1]);
            var nek = Nek(again);
            if (!Scenarios.Expect(nek != null, "Nek is in the new game's Hidden Camp")) return false;
            s.WaitUntil(() => Icon(nek, again) != Topic && Icon(nek, fresh) == Topic, Wait);
            ok &= Scenarios.Expect(Icon(nek, again) != Topic, $"in a new game he has no asterisk for the hero who heard him (icon {Icon(nek, again)})");
            ok &= Scenarios.Expect(Icon(nek, fresh) == Topic, $"but keeps it for a hero who didn't (icon {Icon(nek, fresh)})");
            var menu = Menu(s, again, nek);
            ok &= Scenarios.Expect(menu?.tNPCInteraction.FirstOrDefault(i => i.ConversationSNO == Brawling) is { State: NPCInteractionState.Used },
                $"and Brawling is grey in his menu ({Describe(menu)})");
            menu = Menu(s, fresh, nek);
            ok &= Scenarios.Expect(menu?.tNPCInteraction.FirstOrDefault(i => i.ConversationSNO == Brawling) is { State: NPCInteractionState.New },
                $"new to the other hero ({Describe(menu)})");
        }
        return ok;
    }

    static InteractiveNPC Nek(Bot bot) => bot.Player.World.Actors.Values.OfType<InteractiveNPC>()
        .FirstOrDefault(n => n is not Hireling { IsHireling: true } && n.Visible && !n.Hidden && n.OffersConversation(Brawling));

    static IEnumerable<int> Unheard(InteractiveNPC npc, Bot bot) => npc.Conversations
        .Where(c => c.Conversation?.ConversationType == ConversationTypes.TalkMenuGossip && !c.IsReadBy(bot.Player))
        .Select(c => c.ConversationSNO).ToList();

    static int Icon(InteractiveNPC npc, Bot bot) => npc.Attributes[GameAttributes.Conversation_Icon, bot.Player.PlayerIndex];

    static List<int> Saved(ulong hero)
    {
        var bytes = DBSessions.SessionGet<DBToon>(hero)?.HeardTopics ?? Array.Empty<byte>();
        return Enumerable.Range(0, bytes.Length / 4).Select(i => BitConverter.ToInt32(bytes, i * 4)).ToList();
    }

    static void Approach(Session s, Bot bot, Actor npc)
    {
        bot.Player.Teleport(new Vector3D(npc.Position.X + 6f, npc.Position.Y, npc.Position.Z));
        s.WaitUntil(() => npc.TryGetDynamicID(bot.Player, out _), Wait);
    }

    static NPCInteractOptionsMessage Menu(Session s, Bot bot, InteractiveNPC npc)
    {
        Approach(s, bot, npc);
        npc.TryGetDynamicID(bot.Player, out var id);
        var mark = bot.Client.MarkInbox();
        NPCInteractOptionsMessage Found() => bot.Client.MessagesAfter(mark).OfType<NPCInteractOptionsMessage>().FirstOrDefault(m => m.ActorID == id);
        bot.Use(-1, npc);
        s.WaitUntil(() => Found() != null, Wait);
        return Found();
    }

    static string Describe(NPCInteractOptionsMessage menu) =>
        menu == null ? "no menu" : $"menu {string.Join(", ", menu.tNPCInteraction.Select(i => $"{i.Type} {i.ConversationSNO} {i.State}"))}";
}
