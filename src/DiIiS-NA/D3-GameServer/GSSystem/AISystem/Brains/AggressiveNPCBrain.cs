using DiIiS_NA.Core.MPQ;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;

namespace DiIiS_NA.GameServer.GSSystem.AISystem.Brains
{
	public class AggressiveNPCBrain : Brain
	{
		public List<int> PresetPowers { get; private set; }
		private Actor _target { get; set; }
		private TickTimer _powerDelay;

		public AggressiveNPCBrain(Actor body)
			: base(body)
		{
			PresetPowers = new List<int>();

			if (body.ActorData.MonsterSNO > 0)
			{
				var monsterData = (DiIiS_NA.Core.MPQ.FileFormats.Monster)MPQStorage.Data.Assets[SNOGroup.Monster][body.ActorData.MonsterSNO].Data;
				foreach (var monsterSkill in monsterData.SkillDeclarations)
				{
					if (monsterSkill.SNOPower > 0)
					{
						PresetPowers.Add(monsterSkill.SNOPower);
					}
				}
			}
		}

		private float? _postFacing;
		private bool _atPost;

		// A ranged ally doesn't let monsters surround it: with two this close, or one upon it, it runs off, shoots a few times,
		// and only then runs again. A single one that is busy with a hero is shot from where it stands. Zero stands and fights.
		public float KeepDistance { get; set; }
		private const float UponIt = 5f;
		private const int ShotsBetweenRuns = 2;
		private const float RunSpeed = 0.42f; // retail's Leah in the inn (#437), a little faster than a hero on foot
		private const float FarthestRun = 45f;
		private const int DetoursTried = 4; // a way around the furniture takes a search, one straight across does not
		private int _shotsOwed;

		// Where to run when a threat is closer than keep: the farthest from all of them that the floor leads to, past them
		// where it must be. Null when nothing is that close or nowhere is clearly better.
		public static Vector3D[] PickRetreat(Vector3D here, IReadOnlyCollection<Vector3D> threats, float keep,
			Func<Vector3D, Vector3D[]> pathTo)
		{
			float Gap(Vector3D at) => threats.Select(threat => PowerSystem.PowerMath.Distance2D(threat, at)).Append(float.MaxValue).Min();
			var current = Gap(here);
			if (current >= keep) return null;

			// Room beyond twice the distance kept is worth no more; the shorter run to it is.
			var spots = from radius in new[] { 10f, 18f, 27f, 36f }
						from turn in Enumerable.Range(0, 16)
						let angle = turn * MathF.PI / 8f
						let spot = new Vector3D(here.X + MathF.Cos(angle) * radius, here.Y + MathF.Sin(angle) * radius, here.Z)
						let gap = MathF.Min(Gap(spot), keep * 2f)
						where gap >= current + 3f
						orderby MathF.Floor(gap / 3f) descending, Crowding(threats, here, spot), radius
						select spot;
			foreach (var spot in spots)
				if (pathTo(spot) is { } path && Length(here, path) <= FarthestRun) return path;
			return null;
		}

		// How many threats stand within reach of the straight way there.
		private static int Crowding(IReadOnlyCollection<Vector3D> threats, Vector3D from, Vector3D to) => threats.Count(threat =>
		{
			float dx = to.X - from.X, dy = to.Y - from.Y;
			var along = Math.Clamp(((threat.X - from.X) * dx + (threat.Y - from.Y) * dy) / (dx * dx + dy * dy), 0.2f, 1f);
			return PowerSystem.PowerMath.Distance2D(threat, new Vector3D(from.X + dx * along, from.Y + dy * along, from.Z)) < 5f;
		});

		private static float Length(Vector3D from, Vector3D[] path) =>
			path.Aggregate((At: from, Sum: 0f), (walked, corner) => (corner, walked.Sum + PowerSystem.PowerMath.Distance2D(walked.At, corner))).Sum;

		private bool RunOff()
		{
			if (KeepDistance <= 0f || Body.WalkSpeed <= 0f || Body.Hidden || _shotsOwed > 0) return false;
			var threats = Body.GetObjectsInRange<Monster>(60f)
				.Where(m => m.Visible && !m.Dead && !m.Hidden && !m.Attributes[GameAttributes.Untargetable])
				.Select(m => m.Position).ToList();
			var gaps = threats.Select(threat => PowerSystem.PowerMath.Distance2D(threat, Body.Position)).ToList();
			if (gaps.Count(gap => gap < KeepDistance) < 2 && !gaps.Any(gap => gap < UponIt)) return false;
			var detours = 0;
			var nav = Body.World.Nav;
			var radius = Body.ActorData.Cylinder.Ax2;
			var tick = Body.World.Game.TickCounter;
			var path = PickRetreat(Body.Position, threats, KeepDistance, to =>
				nav.LineClear(Body.Position, to, Math.Min(radius, nav.Clearance(Body.Position))) && nav.Walkable(to) ? new[] { to } :
				nav.Walkable(to) && detours++ < DetoursTried && nav.Plan(Body.Position, to, radius, tick, partial: false) is { Complete: true } way ? way.Corners : null);
			if (path == null) return false;
			_shotsOwed = ShotsBetweenRuns;
			_atPost = false;
			CurrentAction = new MoveAction(Body, path[^1], RunSpeed);
			return true;
		}

		// Where the NPC goes back to, and which way it looks there, once nothing is left to fight.
		public void TakePost(Vector3D position, Vector3D lookAt)
		{
			Body.CheckPointPosition = position;
			_postFacing = MovementHelpers.GetFacingAngle(position, lookAt);
			_atPost = false;
			_postUnreachable = false;
		}

		private MoveAction _returning;
		private bool _postUnreachable;

		public override void Think(int tickCounter)
		{
			_postFacing ??= Body.FacingAngle;
			if (_returning is { Done: true })
			{
				_postUnreachable = _returning.End == WalkEnd.Blocked;
				_atPost = _returning.End == WalkEnd.Arrived;
				_returning = null;
			}
			// Out of its quest range an ally is in nobody's world, and must not fight there: the gate's tower guards did.
			if (!Body.Visible || Body.Hidden ||
				Body.Attributes[GameAttributes.Frozen] ||
				Body.Attributes[GameAttributes.Stunned] ||
				Body.Attributes[GameAttributes.Blind] ||
				Body.Attributes[GameAttributes.Webbed] ||
				Body.Disable ||
				Body.World.BuffManager.GetFirstBuff<PowerSystem.Implementations.KnockbackBuff>(Body) != null)
			{
				if (CurrentAction != null)
				{
					CurrentAction.Cancel(tickCounter);
					CurrentAction = null;
				}
				_powerDelay = null;

				return;
			}

			if (CurrentAction == null && !RunOff())
			{
				// An archer's next arrow follows the last one; its attack speed is the pace.
				_powerDelay ??= new SecondsTickTimer(Body.World.Game, KeepDistance > 0f ? 0f : 1f);

				if (_powerDelay.TimedOut)
				{
					var monsters = Body.GetObjectsInRange<Monster>(40f).Where(m => m.Visible && !m.Dead)
						.OrderBy(m => PowerSystem.PowerMath.Distance2D(m.Position, Body.Position)).ToList();
					int powerToUse = monsters.Count != 0 ? PickPowerToUse() : -1;
					float attackRange = powerToUse > 0 ? AttackRange(powerToUse) : 0f;
					var hiding = monsters.Find(m => !m.Hidden && !m.Attributes[GameAttributes.Untargetable]);
					monsters.RemoveAll(m => !CanAttack(m, attackRange));
					if (monsters.Count != 0)
					{
						_target = monsters[0];
						if (powerToUse > 0)
						{
							float targetDistance = PowerSystem.PowerMath.Distance2D(_target.Position, Body.Position);
							if (targetDistance < attackRange + _target.ActorData.Cylinder.Ax2)
							{
								if (_powerDelay.TimedOut)
								{
									_powerDelay = null;
									_atPost = false;
									_shotsOwed--;
									Body.TranslateFacing(_target.Position, false);

									CurrentAction = new PowerAction(Body, powerToUse, _target);
								}
							}
							else if (Body.WalkSpeed > 0)
							{
								_atPost = false;
								var reach = attackRange + _target.ActorData.Cylinder.Ax2;
								var target = _target;
								CurrentAction = new MoveAction(Body, target, reach, goalOf: () => MonsterBrain.ContactSpot(Body, target, reach));
							}
						}
					}
					else if (KeepDistance > 0f && Body.WalkSpeed > 0 && hiding != null)
					{
						// The fight isn't over because a pillar stands in the way: it looks for a clear shot, not for its post.
						_atPost = false;
						CurrentAction = new MoveAction(Body, hiding, KeepDistance, RunSpeed) { Until = () => hiding.Dead || CanAttack(hiding, attackRange) };
					}
					else if (Body.WalkSpeed > 0 && MovementHelpers.GetDistance(Body.Position, Body.CheckPointPosition) > 1f && !_postUnreachable)
					{
						_shotsOwed = 0;
						CurrentAction = _returning = new MoveAction(Body, Body.CheckPointPosition) { EndFacing = _postFacing };
					}
					else if (!_atPost)
					{
						_shotsOwed = 0;
						_atPost = true;
						Body.TranslateFacing(_postFacing.Value);
					}
				}
			}
		}

		protected virtual int PickPowerToUse()
		{
			var implementedPowers = PresetPowers.Where(PowerSystem.PowerLoader.HasImplementationForPowerSNO);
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
