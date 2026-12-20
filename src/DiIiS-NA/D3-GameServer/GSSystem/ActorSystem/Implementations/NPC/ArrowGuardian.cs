using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using MonsterFF = DiIiS_NA.Core.MPQ.FileFormats.Monster;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
    [HandledSNO(ActorSno._tristramgateguardr)]
    class ArrowGuardian : NPC, IUpdateable
    {
        public ArrowGuardian(MapSystem.World world, ActorSno sno, TagMap tags)
            : base(world, sno, tags)
        {
            Brain = new AggressiveNPCBrain(this);

            var monsterLevels = (GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][19760].Data;
            var monsterData = (Monster.Target as MonsterFF);

            Attributes[GameAttributes.Hitpoints_Max] = 99999;
            Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];
            Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;
            Attributes[GameAttributes.Damage_Weapon_Min, 0] = 5f;
            Attributes[GameAttributes.Damage_Weapon_Delta, 0] = 5f;
            WalkSpeed = 0f;

        }

        protected override bool OnReveal(Player player)
        {
            if (!base.OnReveal(player))
                return false;

            Attributes[GameAttributes.TeamID] = 2;
            return true;
        }

        public void Update(int tickCounter)
        {
            if (Brain == null)
                return;
        }
    }
}
