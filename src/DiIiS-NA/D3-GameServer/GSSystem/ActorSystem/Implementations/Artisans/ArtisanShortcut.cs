using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans
{
    [HandledSNO(
        ActorSno._pt_blacksmith_forgeweaponshortcut ,
        ActorSno._pt_blacksmith_forgearmorshortcut ,
        ActorSno._pt_blacksmith_repairshortcut ,
        ActorSno._pt_jeweler_addsocketshortcut ,
        ActorSno._pt_jeweler_combineshortcut ,
        ActorSno._pt_jeweler_removegemshortcut ,
        ActorSno._pt_mystic_enhanceshortcut ,
        ActorSno._pt_mystic_identifyshortcut ,
        ActorSno._kanaicube_stand
    )]
    public class ArtisanShortcut : InteractiveNPC
    {
        private static readonly Logger logger = LogManager.CreateLogger();
        protected override bool? AlwaysInteractive => true;
        protected override int ConversationIconFor(Player player, int icon) => 0;

        public ArtisanShortcut(World world, ActorSno sno, TagMap tags)
            : base(world, sno, tags)
        {
            Attributes[GameAttributes.MinimapActive] = false;
        }

        public override void OnTargeted(Player player, TargetMessage message)
        {
            player.InGameClient.SendMessage(new ANNDataMessage(Opcodes.OpenArtisanWindowMessage) { ActorID = DynamicID(player) });
            player.CurrentArtisan = SNO switch
            {
                ActorSno._pt_blacksmith_repairshortcut or
                ActorSno._pt_blacksmith_forgeweaponshortcut or
                ActorSno._pt_blacksmith_forgearmorshortcut => ArtisanType.Blacksmith,

                ActorSno._pt_jeweler_combineshortcut or
                ActorSno._pt_jeweler_addsocketshortcut or
                ActorSno._pt_jeweler_removegemshortcut => ArtisanType.Jeweler,

                ActorSno._pt_mystic_identifyshortcut or
                ActorSno._pt_mystic_enhanceshortcut => ArtisanType.Mystic,

                ActorSno._kanaicube_stand => ArtisanType.Cube,

                _ => null,
            };
            if (player.CurrentArtisan == null)
                logger.Error("Unhandled SNO {}", SNO);
        }

        protected override void QuestProgress()
        {
            base.QuestProgress();
            RefreshRevealState();
        }

        protected override bool OnReveal(Player player)
        {
            if (World.Game.CurrentAct != 3000)
            {
                switch (SNO)
                {
                    case ActorSno._pt_blacksmith_repairshortcut:
                    case ActorSno._pt_blacksmith_forgeweaponshortcut:
                    case ActorSno._pt_blacksmith_forgearmorshortcut:
                        if (!player.HasBlacksmith)
                            return false;
                        break;
                    case ActorSno._pt_jeweler_combineshortcut:
                    case ActorSno._pt_jeweler_addsocketshortcut:
                    case ActorSno._pt_jeweler_removegemshortcut:
                        if (!player.JewelerUnlocked)
                            return false;
                        break;
                    case ActorSno._pt_mystic_identifyshortcut:
                    case ActorSno._pt_mystic_enhanceshortcut:
                        if (!player.MysticUnlocked)
                            return false;
                        break;
                }
            }
            if (SNO == ActorSno._kanaicube_stand && !player.KanaiUnlocked)
                return false;

            return base.OnReveal(player);
        }
    }
}
