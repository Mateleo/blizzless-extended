using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions
{
    public class BaseGolem : Minion
    {
        public BaseGolem(World world, Actor master)
            : base(world, ActorSno._p6_necro_revive_golem, master, null)
        {
            Scale = 1.35f;
            WalkSpeed *= 3;
            SetBrain(new MinionBrain(this));
            Attributes[GameAttributes.Hitpoints_Max] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Hitpoints_Cur] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;

            DamageCoefficient = new PowerContext { User = master, World = world, PowerSNO = 451537 }.ScriptFormula(11);
        }
    }
    public class ConsumeFleshGolem : Minion
    {
        public ConsumeFleshGolem(World world, Actor master)
            : base(world, ActorSno._p6_consumefleshgolem, master, null)
        {
            Scale = 1.35f;
            WalkSpeed *= 3;
            SetBrain(new MinionBrain(this));
            Attributes[GameAttributes.Hitpoints_Max] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Hitpoints_Cur] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;

            DamageCoefficient = new PowerContext { User = master, World = world, PowerSNO = 451537 }.ScriptFormula(11);
        }
    }
    public class IceGolem : Minion
    {
        public IceGolem(World world, Actor master)
            : base(world, ActorSno._p6_icegolem, master, null)
        {
            Scale = 1.35f;
            WalkSpeed *= 3;
            SetBrain(new MinionBrain(this));
            Attributes[GameAttributes.Hitpoints_Max] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Hitpoints_Cur] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;

            DamageCoefficient = new PowerContext { User = master, World = world, PowerSNO = 451537 }.ScriptFormula(11);
        }
    }
    public class BoneGolem : Minion
    {
        public BoneGolem(World world, Actor master)
            : base(world, ActorSno._p6_bonegolem, master, null)
        {
            Scale = 1.35f;
            WalkSpeed *= 3;
            SetBrain(new MinionBrain(this));
            Attributes[GameAttributes.Hitpoints_Max] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Hitpoints_Cur] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;

            DamageCoefficient = new PowerContext { User = master, World = world, PowerSNO = 451537 }.ScriptFormula(11);
        }
    }
    public class DecayGolem : Minion
    {
        public DecayGolem(World world, Actor master)
            : base(world, ActorSno._p6_decaygolem, master, null)
        {
            Scale = 1.35f;
            WalkSpeed *= 3;
            SetBrain(new MinionBrain(this));
            Attributes[GameAttributes.Hitpoints_Max] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Hitpoints_Cur] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;

            DamageCoefficient = new PowerContext { User = master, World = world, PowerSNO = 451537 }.ScriptFormula(11);
        }
    }
    public class BloodGolem : Minion
    {
        public BloodGolem(World world, Actor master)
            : base(world, ActorSno._p6_bloodgolem, master, null)
        {
            Scale = 1.35f;
            WalkSpeed *= 3;
            SetBrain(new MinionBrain(this));
            Attributes[GameAttributes.Hitpoints_Max] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Hitpoints_Cur] = 3000f * (master as Player).Attributes[GameAttributes.Hitpoints_Max];
            Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;

            DamageCoefficient = new PowerContext { User = master, World = world, PowerSNO = 451537 }.ScriptFormula(11);
        }
    }
}
