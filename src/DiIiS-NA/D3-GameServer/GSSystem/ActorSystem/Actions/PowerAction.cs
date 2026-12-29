using DiIiS_NA.GameServer.Core.Types.TagMap;
using System;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using System.Linq;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions
{
	public class PowerAction : ActorAction
	{
		const float MaxTargetRange = 30f;

		private Actor _target;
		private PowerScript _power;
		private bool _powerRan;
		private TickTimer _powerFinishTimer;
		private float _baseAttackRadius;
		private ActorMover _ownerMover;

		public PowerAction(Actor owner, int powerSNO, Actor target = null)
			: base(owner)
		{
			_power = PowerLoader.CreateImplementationForPowerSNO(powerSNO);
			_power.World = owner.World;
			_power.User = owner;
			_powerRan = false;
			_baseAttackRadius = Owner.ActorData.Cylinder.Ax2 + (_power.EvalTag(PowerKeys.AttackRadius) > 0f ? (powerSNO == 30592 ? 10f : _power.EvalTag(PowerKeys.AttackRadius)) : 35f);
			_ownerMover = new ActorMover(owner);
			_target = target;
		}

		public override void Start(int tickCounter)
		{
			Started = true;
			Update(tickCounter);
		}

		public override void Update(int tickCounter)
		{
			if (Owner == null || Owner.World == null || Owner.Dead)
			{
				Done = true;
				return;
			}

			if (_powerRan)
			{
				if (_powerFinishTimer.TimedOut && !(_power is BossSkill { Casting: true } && Owner.World.PowerManager.IsRunning(_power)))
					Done = true;

				return;
			}

			if (_target != null && (_target.Dead || _target.World != Owner.World))
			{
				Done = true;
				return;
			}

			if (_target == null)
			{
				if (Owner is Minion || Owner is Hireling)
				{
					if ((Owner.World.Game.PvP || Owner.World.IsPvP) && Owner is Minion { Master: not null } minion)
						_target = Owner.GetPlayersInRange(MaxTargetRange)
						   .Where(
						   p => p.GlobalID != minion.Master.GlobalID)
						   .OrderBy(
						   (player) => PowerMath.Distance2D(player.Position, Owner.Position))
						   .FirstOrDefault();
					else
						_target = Owner.GetMonstersInRange(MaxTargetRange).OrderBy(
							(monster) => PowerMath.Distance2D(monster.Position, Owner.Position))
							.FirstOrDefault();
				}
				else if (Owner is not NPC)
				{
					_target = Owner.GetPlayersInRange(MaxTargetRange).OrderBy(
						(player) => PowerMath.Distance2D(player.Position, Owner.Position))
						.FirstOrDefault();
				}
			}

			if (_target != null)
			{
				float targetDistance = PowerMath.Distance2D(_target.Position, Owner.Position);
				float attackRange = _baseAttackRadius + _target.ActorData.Cylinder.Ax2;

				// Every brain chooses targets within the power's reach; dropping non-boss monsters at 30 u froze ranged and out-of-range attackers.
				if (targetDistance < attackRange)
				{
					_ownerMover.Move(Owner.Position, Owner.WalkSpeed);
					var accepted = Owner.World.PowerManager.RunPower(Owner, _power, _target, _target.Position);
					_powerFinishTimer = new SecondsTickTimer(Owner.World.Game,
						_power.EvalTag(PowerKeys.AttackSpeed));
					if (accepted && Owner is Minion { QuestFollower: true } escort) escort.LastAttackTick = tickCounter;
					_powerRan = true;
				}
				else
				{
					Done = true;
				}
			}
			else
			{
				Done = true;
			}
		}

		public override void Cancel(int tickCounter)
		{
			if (_powerRan)
				Owner.World.PowerManager.CancelAllPowers(Owner);

			Done = true;
		}
	}
}
