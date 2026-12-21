using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans
{
    [HandledSNO(ActorSno._p2_hq_zoltunkulle)]
    public class ZoltunNPC : Artisan
    {
        protected override int ConversationIconFor(Player player, int icon) => player?.KanaiUnlocked == true ? 0 : icon;

        public ZoltunNPC(World world, ActorSno sno, TagMap tags)
            : base(world, sno, tags)
        {
            if (world.Game.CurrentAct == 3000)
            {

                Conversations.Add(new ConversationInteraction(430146));
            }
        }

        public override void OnCraft(Player player)
        {
            base.OnCraft(player);
            player.CurrentArtisan = ArtisanType.Cube;
        }

        public override void OnTargeted(Player player, TargetMessage message)
        {
            if (World.Game.CurrentAct == 3000 && player.KanaiUnlocked)
            {
                OnCraft(player);
            } else
            {
                base.OnTargeted(player, message);
            }
        }

        protected override bool OnReveal(Player player)
        {
            if (SNO == ActorSno._kanaicube_stand)
                if (!player.KanaiUnlocked)
                    Interactions.Clear();
                else
                {
                    if (Interactions.Count == 0)
                        Interactions.Add(new CraftInteraction());
                }
            return base.OnReveal(player);
        }
    }
}
