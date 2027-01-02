using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.AISystem.Brains
{
	public class HirelingBrain : Brain
	{
		public Player Owner { get; private set; }

		public List<int> PresetPowers { get; private set; }
		private Actor _target { get; set; }
		private TickTimer _powerDelay;
		private bool Feared = false;
		private TickTimer _noWayRetry;
		private TickTimer _leftBehind;

		public HirelingBrain(Actor body, Player master)
			: base(body)
		{
			Owner = master;

			PresetPowers = new List<int>();

			if (body is Templar || body is MalthaelHireling)
				PresetPowers.Add(30592);
			if (body is Scoundrel)
				PresetPowers.Add(99902);
			if (body is Enchantress)
				PresetPowers.Add(30273);
			if (body is Leah)
				PresetPowers.Add(99902);

		}

		public override void Think(int tickCounter)
		{
			if (Owner == null || Body?.World == null || Owner.World != Body.World) return;

			if (Body.World.Game.Paused) return;

			if (Body.World.Game.HasActiveCinematic(Body.World))
			{
				if (CurrentAction != null)
				{
					CurrentAction.Cancel(tickCounter);
					CurrentAction = null;
				}
				_powerDelay = null;
				return;
			}

			if (Body.Attributes[GameAttributes.Frozen] ||
				Body.Attributes[GameAttributes.Stunned] ||
				Body.Attributes[GameAttributes.Blind] ||
				Body.Attributes[GameAttributes.Webbed] ||
				Body.Disable ||
				Body.World.BuffManager.GetFirstBuff<KnockbackBuff>(Body) != null)
			{
				if (CurrentAction != null)
				{
					CurrentAction.Cancel(tickCounter);
					CurrentAction = null;
				}
				_powerDelay = null;

				return;
			}

			if (Body.Attributes[GameAttributes.Feared])
			{
				if (!Feared || CurrentAction == null)
				{
					if (CurrentAction != null)
					{
						CurrentAction.Cancel(tickCounter);
						CurrentAction = null;
					}
					Feared = true;
					CurrentAction = new MoveToPointWithPathfindAction(
						Body,
						PowerContext.RandomDirection(Body.Position, 3f, 8f)
					);
					return;
				}
				else return;
			}
			else
				Feared = false;

			var leash = Minion.EscortLeash;
			var ownerPos = Owner.Position;
			var distToOwner = MovementHelpers.GetDistance(Body.Position, ownerPos);
			if (distToOwner <= leash) _leftBehind = null;
			// Match quest escorts: if outrun or behind a closed door for a second, catch up beside the hero.
			else if ((_leftBehind ??= new SecondsTickTimer(Body.World.Game, 1f)).TimedOut)
			{
				_leftBehind = null;
				CurrentAction?.Cancel(tickCounter);
				CurrentAction = null;
				Body.Teleport(BesideOwner(), MoveCause.CatchUp);
				Body.RefreshRevealState();
				return;
			}
			if (distToOwner > leash && CurrentAction is PowerAction or MoveToTargetWithPathfindAction)
			{
				CurrentAction.Cancel(tickCounter);
				CurrentAction = null;
			}
			if (CurrentAction is MoveToPointAction move && MovementHelpers.GetDistance(move.Goal, ownerPos) > 16f)
			{
				move.Cancel(tickCounter);
				CurrentAction = null;
			}
			if (CurrentAction == null && distToOwner > 20f && _noWayRetry is not { TimedOut: false })
			{
				if (WalkTo(BesideOwner())) return;
				_noWayRetry = new SecondsTickTimer(Body.World.Game, 1f);
			}

			if (CurrentAction == null)
			{
				if (_powerDelay == null)
					_powerDelay = new SecondsTickTimer(Body.World.Game, 1f);

				var targets = Owner.GetObjectsInRange<Monster>(40f).Where(p => !p.Dead && p.Visible).OrderBy(m => PowerMath.Distance2D(m.Position, Body.Position)).ToList();
				int powerToUse = targets.Count != 0 ? PickPowerToUse() : -1;
				float attackRange = powerToUse > 0 ? AttackRange(powerToUse) : 0f;
				targets.RemoveAll(t => !CanAttack(t, attackRange));
				if (targets.Count != 0 && PowerMath.Distance2D(Body.Position, Owner.Position) < leash)
				{
					if (powerToUse > 0)
					{
						var elite = targets.FirstOrDefault(t => t is Champion or Rare or RareMinion);
						_target = elite ?? targets.First();

						float targetDistance = PowerMath.Distance2D(_target.Position, Body.Position);
						if (targetDistance < attackRange + _target.ActorData.Cylinder.Ax2)
						{
							if (_powerDelay.TimedOut)
							{
								_powerDelay = null;
								Body.TranslateFacing(_target.Position, false);

								CurrentAction = new PowerAction(Body, powerToUse, _target);
							}
						}
						else
						{
							CurrentAction = new MoveToTargetWithPathfindAction(
								Body,
								_target,
								attackRange + _target.ActorData.Cylinder.Ax2
							);
						}
					}
				}
				else
				{
					var distToMaster = PowerMath.Distance2D(Body.Position, Owner.Position);
					if (distToMaster > 8f || distToMaster < 1.5f)
					{
						if (distToMaster < 1.5f)
						{
							var aside = BesideOwner();
							if (MovementHelpers.GetDistance(aside, ownerPos) >= 1.5f) WalkTo(aside);
						}
						else
						{
							var Rand = FastRandom.Instance;
							float angle = (float)(Rand.NextDouble() * Math.PI * 2);
							float radius = 3.5f + (float)Rand.NextDouble() * (7.5f - 3.5f);
							var near = new Vector3D(ownerPos.X + (float)Math.Cos(angle) * radius, ownerPos.Y + (float)Math.Sin(angle) * radius, ownerPos.Z);
							var dest = MovementHelpers.IsWalkableLine(Body.World, ownerPos, near)
								? MovementHelpers.OnGround(Body.World, near)
								: BesideOwner();
							WalkTo(dest);
						}
					}
				}
			}
		}

		private Vector3D BesideOwner() =>
			MovementHelpers.Beside(Body.World, Owner.Position, Body.Position);

		private bool WalkTo(Vector3D goal)
		{
			var path = MovementHelpers.IsWalkableLine(Body.World, Body.Position, Body.Position)
				? MovementHelpers.FindPath(Body.World, Body.Position, goal)
				: new[] { goal };
			if (path == null) return false;
			CurrentAction = new MoveToPointAction(Body, path[0]) { Goal = goal };
			return true;
		}

		protected virtual int PickPowerToUse()
		{
			var implementedPowers = PresetPowers.Where(PowerLoader.HasImplementationForPowerSNO);
			return implementedPowers.TryPickRandom(out var randomPower)
				? randomPower
				: -1;
		}

		public void AddPresetPower(int powerSNO)
		{
			PresetPowers.Add(powerSNO);
		}
	}
}
