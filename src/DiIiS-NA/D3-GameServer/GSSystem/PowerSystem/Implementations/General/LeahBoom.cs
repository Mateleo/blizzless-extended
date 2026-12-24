using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using System.Collections.Generic;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
    [ImplementsPowerSNO(190230)]
    public class LeahBoom : ActionTimedSkill
    {
        public override IEnumerable<TickTimer> Main()
        {
            TargetList targets = new TargetList();
            var Summoners = World.GetActorsBySNO(ActorSno._triunesummoner_a_cainevent);
            foreach (var Summoner in Summoners)
                targets.Actors.Add(Summoner);
            WeaponDamage(targets, 100.00f, DamageType.Physical);
            User.PlayAnimation(5, AnimationSno.leah_hulkout_spellcast, ticksToPlay: 60);
            User.SetIdleAnimation(AnimationSno.leah_hulkout_post);
            yield break;
        }

        public override float GetActionSpeed()
        {
            return base.GetActionSpeed() * 1.2f;
        }
    }
}
