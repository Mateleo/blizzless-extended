using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.AISystem.Brains
{
	public class MinionBrain : Brain
	{
		public Dictionary<int, Cooldown> PresetPowers { get; private set; }

		private TickTimer _powerDelay;
		private bool Feared = false;
		private Actor _target { get; set; }
		private bool _warnedNoPowers;
		private TickTimer _noWayRetry;
		private TickTimer _leftBehind;

		public struct Cooldown
		{
			public TickTimer CooldownTimer;
			public float CooldownTime;
		}

		protected virtual bool Fights => true;

		public MinionBrain(Actor body)
			: base(body)
		{
			PresetPowers = new Dictionary<int, Cooldown>();

			if (body.ActorData.MonsterSNO > 0)
			{
				var monsterData = (DiIiS_NA.Core.MPQ.FileFormats.Monster)MPQStorage.Data.Assets[SNOGroup.Monster][body.ActorData.MonsterSNO].Data;
				foreach (var monsterSkill in monsterData.SkillDeclarations)
				{
					if (monsterSkill.SNOPower > 0)
					{
						PresetPowers.Add(monsterSkill.SNOPower, new Cooldown { CooldownTimer = null, CooldownTime = 1f });
					}
				}
			}
		}

		public override void Think(int tickCounter)
		{
			if ((Body as Minion).Master == null) return;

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

			if (!Body.Visible || Body.Hidden) return;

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

			var leash = (Body as Minion).QuestFollower ? Minion.EscortLeash : 80f;
			if (Body is Minion { QuestFollower: true } escort && escort.Master.World == Body.World)
			{
				var goal = escort.Master.Position;
				var distance = MovementHelpers.GetDistance(Body.Position, goal);
				if (distance <= leash) _leftBehind = null;
				// A hero who outruns the escort, or is behind a closed door. The second's grace lets it run a short gap down.
				else if ((_leftBehind ??= new SecondsTickTimer(Body.World.Game, 1f)).TimedOut)
				{
					_leftBehind = null;
					CurrentAction?.Cancel(tickCounter);
					CurrentAction = null;
					Body.Teleport(BesideMaster());
					Body.RefreshRevealState();
					return;
				}
				if (distance > leash && CurrentAction is PowerAction or MoveToTargetWithPathfindAction)
				{
					CurrentAction.Cancel(tickCounter);
					CurrentAction = null;
				}
				if (CurrentAction is MoveToPointAction move && MovementHelpers.GetDistance(move.Goal, goal) > 16f)
				{
					move.Cancel(tickCounter);
					CurrentAction = null;
				}
				if (CurrentAction == null && distance > 20f && _noWayRetry is not { TimedOut: false })
				{
					if (WalkTo(new Vector3D(goal.X, goal.Y, goal.Z))) return;
					_noWayRetry = new SecondsTickTimer(Body.World.Game, 1f);
				}
			}

			if (CurrentAction == null)
			{
				if (_powerDelay == null)
					_powerDelay = new SecondsTickTimer(Body.World.Game, (float)RandomHelper.NextDouble());

				if (_powerDelay.TimedOut)
				{
					List<Actor> targets = (Body as Minion).Master
						.GetObjectsInRange<Monster>(40f)
						.Where(m => !m.Dead && m.Visible && m.SNO.IsTargetable())
						.OrderBy(m => PowerMath.Distance2D(m.Position, Body.Position))
						.Cast<Actor>()
						.ToList();
					if (Body.World.Game.PvP)
						targets = (Body as Minion).Master.GetObjectsInRange<Player>(30f).Where(p => p.GlobalID != (Body as Minion).Master.GlobalID && p.Attributes[GameAttributes.TeamID] != (Body as Minion).Master.Attributes[GameAttributes.TeamID]).Cast<Actor>().ToList();
					if (Body.World.IsPvP)
						targets = (Body as Minion).Master.GetObjectsInRange<Player>(30f).Where(p => p.GlobalID != (Body as Minion).Master.GlobalID).Cast<Actor>().ToList();

					if (!Fights) targets.Clear();
					int powerToUse = targets.Count != 0 ? PickPowerToUse() : -1;
					float attackRange = powerToUse > 0 ? AttackRange(powerToUse) : 0f;
					targets.RemoveAll(t => !CanAttack(t, attackRange));
					if (targets.Count != 0 && PowerMath.Distance2D(Body.Position, (Body as Minion).Master.Position) < leash)
					{
						var elite = targets.FirstOrDefault(target => target is Champion or Rare or RareMinion);
						_target = elite ?? targets.First();

						if (powerToUse > 0)
						{
							PowerScript power = PowerLoader.CreateImplementationForPowerSNO(powerToUse);
							float targetDistance = PowerMath.Distance2D(_target.Position, Body.Position);
							if (targetDistance < attackRange + _target.ActorData.Cylinder.Ax2)
							{
								if (Body.WalkSpeed != 0)
									Body.TranslateFacing(_target.Position, false);

								float cdReduction = (Body as Minion).CooldownReduction;

								CurrentAction = new PowerAction(Body, powerToUse, _target);

								if (power is SummoningSkill)
									PresetPowers[powerToUse] = new Cooldown { CooldownTimer = null, CooldownTime = (7f * cdReduction) };

								if (PresetPowers[powerToUse].CooldownTime > 0f)
									PresetPowers[powerToUse] = new Cooldown { CooldownTimer = new SecondsTickTimer(Body.World.Game, PresetPowers[powerToUse].CooldownTime), CooldownTime = (PresetPowers[powerToUse].CooldownTime * cdReduction) };
							}
							else
							{
								Logger.Trace("$[underline white]$MoveToTargetWithPathfindAction$[/]$ to target");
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
						var distToMaster = PowerMath.Distance2D(Body.Position, (Body as Minion).Master.Position);
						var escorting = Body is Minion { QuestFollower: true };
						if (distToMaster > 8f || (distToMaster < 3f && !escorting))
						{
							var Rand = FastRandom.Instance;
							var position = (Body as Minion).Master.Position;
							float angle = (float)(Rand.NextDouble() * Math.PI * 2);
							float radius = 3f + (float)Rand.NextDouble() * (8f - 3f);
							var near = new Vector3D(position.X + (float)Math.Cos(angle) * radius, position.Y + (float)Math.Sin(angle) * radius, position.Z);
							if (!escorting) CurrentAction = new MoveToPointAction(Body, near);
							else WalkTo(MovementHelpers.IsWalkableLine(Body.World, Body.Position, near) ? near : position);
						}
					}
				}
			}
		}

		// On the side the escort comes from if there is floor, never inside the hero.
		private Vector3D BesideMaster()
		{
			const float apart = 6f;
			var master = (Body as Minion).Master.Position;
			var from = MovementHelpers.GetFacingAngle(master, Body.Position);
			foreach (var turn in new[] { 0f, 0.25f, -0.25f, 0.5f, -0.5f, 0.75f, -0.75f, 1f })
			{
				var angle = from + turn * MathF.PI;
				var spot = new Vector3D(master.X + MathF.Cos(angle) * apart, master.Y + MathF.Sin(angle) * apart, master.Z);
				if (MovementHelpers.IsWalkableLine(Body.World, master, spot)) return MovementHelpers.OnGround(Body.World, spot);
			}
			return new Vector3D(master);
		}

		private bool WalkTo(Vector3D goal)
		{
			// An escort with no floor under it has none to keep to: it walks straight back.
			var path = MovementHelpers.IsWalkableLine(Body.World, Body.Position, Body.Position)
				? MovementHelpers.FindPath(Body.World, Body.Position, goal)
				: new[] { goal };
			if (path == null) return false;
			CurrentAction = new MoveToPointAction(Body, path[0]) { Goal = goal };
			return true;
		}

		protected virtual int PickPowerToUse()
		{
			if (!_warnedNoPowers && PresetPowers.Count == 0)
			{
				Logger.Debug("Minion \"{0}\" has no usable powers. ", Body.Name);
				_warnedNoPowers = true;
			}

			if (PresetPowers.Count > 0)
			{
				List<int> availablePowers = PresetPowers.Where(p => (p.Value.CooldownTimer == null || p.Value.CooldownTimer.TimedOut) && PowerLoader.HasImplementationForPowerSNO(p.Key)).Select(p => p.Key).ToList();
				if (availablePowers.Where(p => p != 30592).TryPickRandom(out var randomItem))
					return randomItem;
				if (availablePowers.Contains(30592))
					return 30592;
			}

			return -1;
		}

		public void AddPresetPower(int powerSNO)
		{
			if (PresetPowers.ContainsKey(powerSNO))
			{
				return;
			}
			if (PresetPowers.ContainsKey(30592))
				PresetPowers.Add(powerSNO, new Cooldown { CooldownTimer = null, CooldownTime = 5f });
			else
				PresetPowers.Add(powerSNO, new Cooldown { CooldownTimer = null, CooldownTime = 1f + (float)FastRandom.Instance.NextDouble() });
		}

		public void RemovePresetPower(int powerSNO)
		{
			if (PresetPowers.ContainsKey(powerSNO))
			{
				PresetPowers.Remove(powerSNO);
			}
		}
	}
}
