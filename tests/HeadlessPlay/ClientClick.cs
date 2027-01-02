using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

// Whether the 2.8.0 client lets its player click somebody to talk, from what it was sent: the test its cursor and its clicks
// share (FUN_1407d7840 and FUN_1407d7920). A bot's own TargetMessage skips it, so a talk nobody can click passes unseen (#513).
internal static class ClientClick
{
    // What the client has against it, or null.
    internal static string Refusal(Bot bot, Actor npc)
    {
        if (!npc.TryGetDynamicID(bot.Player, out var id)) return "it was never sent";
        var told = new Dictionary<(int Attribute, int? Key), NetAttributeKeyValue>();
        var known = false;
        foreach (var message in bot.Client.MessagesAfter(null))
            switch (message)
            {
                case ACDEnterKnownMessage enter when enter.ActorID == id:
                    told.Clear();
                    known = true;
                    break;
                case ACDDestroyActorMessage gone when gone.ActorId == id:
                    known = false;
                    break;
                case AttributeSetValueMessage one when one.ActorID == id:
                    Learn(one.Attribute);
                    break;
                case AttributesSetValuesMessage many when many.ActorID == id:
                    foreach (var value in many.atKeyVals) Learn(value);
                    break;
            }
        if (!known) return "it was never sent";

        // Pet_Owner is sent one higher than the player's index, so unset and 0 both mean nobody.
        if (!Is(GameAttributes.Is_NPC)) return "it is no NPC (Is_NPC)";
        if (!told.TryGetValue((GameAttributes.Hitpoints_Cur.Id, null), out var life) || life.Float <= 0) return "it has no life (Hitpoints_Cur)";
        if (!Is(GameAttributes.NPC_Is_Operatable)) return "it can't be used (NPC_Is_Operatable)";
        if (Is(GameAttributes.Pet_Owner)) return "it belongs to a hero (Pet_Owner)";
        if (Is(GameAttributes.NPC_Is_Escorting)) return "it is an escort (NPC_Is_Escorting)";
        return Is(GameAttributes.NPC_Has_Interact_Options, bot.Player.PlayerIndex) ? null : "it has nothing for this hero (NPC_Has_Interact_Options)";

        void Learn(NetAttributeKeyValue value) => told[(value.Attribute.Id, value.KeyParam)] = value;
        bool Is(GameAttribute attribute, int? key = null) => told.TryGetValue((attribute.Id, key), out var value) && value.Int != 0;
    }
}
