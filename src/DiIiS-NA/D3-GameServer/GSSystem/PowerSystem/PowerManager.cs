using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem
{
	public class PowerManager
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		private List<ChanneledSkill> _channeledSkills = new List<ChanneledSkill>();
		private readonly Dictionary<(Actor, int), int> _channelResume = new();
		private readonly Dictionary<(Actor, int), double> _nextCastTick = new();
		private readonly Dictionary<Actor, StateMachines.ChanneledSkillStateMachine> _channelStates = new();

		public bool TryAcquireCastWindow(Actor user, int powerSno, double minTicks)
		{
			if (user?.World?.Game == null || minTicks <= 0) return true;
			int now = user.World.Game.TickCounter;
			var key = (user, powerSno);
			// TickCounter moves TickRate at a time, so an on-time cast can read as early. Windows follow the
			// schedule, not the cast, so the slack never raises the average rate.
			double slack = Math.Min(2 * user.World.Game.TickRate, minTicks / 2);
			double due = _nextCastTick.TryGetValue(key, out var next) ? next : now;
			if (now + slack < due) return false;
			_nextCastTick[key] = Math.Max(now, due) + minTicks;
			return true;
		}

		private StateMachines.ChanneledSkillStateMachine ChannelStateFor(Actor user)
		{
			if (!_channelStates.TryGetValue(user, out var state))
				_channelStates[user] = state = new StateMachines.ChanneledSkillStateMachine();
			return state;
		}

		private class ExecutingScript
		{
			public IEnumerator<TickTimer> PowerEnumerator;
			public PowerScript Script;
		}
		private List<ExecutingScript> _executingScripts = new List<ExecutingScript>();

		private Dictionary<Actor, TickTimer> _deletingActors = new Dictionary<Actor, TickTimer>();

		public PowerManager()
		{
		}

		public void Update()
		{
			_UpdateDeletingActors();
			_UpdateChanneledSkills();
			_UpdateExecutingScripts();
		}

		private void _UpdateChanneledSkills()
		{
			for (int i = _channeledSkills.Count - 1; i >= 0; i--)
			{
				var skill = _channeledSkills[i];
				if (skill.IsChannelOpen && !skill.IsChannelActive) Interrupt(skill);
			}
		}

		// The held button opens the channel again, with its effects, no sooner than its next effect was due.
		internal void InterruptChannels(Actor user)
		{
			foreach (var skill in _channeledSkills.Where(skill => skill.User == user && skill.IsChannelOpen).ToList())
				Interrupt(skill);
		}

		private void Interrupt(ChanneledSkill skill)
		{
			if (skill.NextEffectTick > 0) _channelResume[(skill.User, skill.PowerSNO)] = skill.NextEffectTick;
			ChannelStateFor(skill.User).Interrupt();
			skill.CloseChannel();
			_channeledSkills.Remove(skill);
		}

		private void CheckItemProcs(Player user)
		{
			if (user.SkillSet.HasItemPassiveProc(248776))
			{
				user.PlayEffectGroup(249956);
			}
			if (user.Attributes[GameAttributes.Item_Power_Passive, 246116] == 1 && FastRandom.Instance.NextDouble() < 0.2)
			{
				user.PlayEffectGroup(246117);
			}
		}

		private int cheatCounter = 0;

		public bool RunPower(Actor user, PowerScript power, Actor target = null, Vector3D targetPosition = null, TargetMessage targetMessage = null)
		{
			if (power.PowerSNO == 168344 || power.PowerSNO == 167648)
			{
				if (!user.World.CheckLocationForFlag(PowerMath.TranslateDirection2D(user.Position, targetPosition, user.Position, Math.Min(PowerMath.Distance2D(user.Position, targetPosition), 35f)), DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
					return false;
			}

			if (user.Attributes[GameAttributes.Disabled] == true) return false;

			// A second Town Portal on top of the first would send the hero to town again, and lead the return portal there.
			if (power is Implementations.TownTeleport && _IsRunning(user, power.PowerSNO)) return true;

			// Reject spam before side effects, animations, or script coroutines run; return true so TargetMessage does not fall through to interact.
			double castInterval = power.GetCastIntervalTicks(user);
			if (castInterval > 0 && !TryAcquireCastWindow(user, power.PowerSNO, castInterval)) return true;

			if (user is Player && targetPosition != null)
				CheckItemProcs(user as Player);

			if (PowerTagHelper.FindTagMapWithKey(power.PowerSNO, PowerKeys.BreaksStun) != null)
				if (user.Attributes[GameAttributes.Stunned] == true || user.Attributes[GameAttributes.Frozen] == true)
				{
					float result;
					if (ScriptFormulaEvaluator.Evaluate(power.PowerSNO, PowerKeys.BreaksStun, user.Attributes, PowerContext.Rand, out result) && result > 0)
					{
						user.World.BuffManager.RemoveBuffs(user, 101000);
						user.Attributes[GameAttributes.Frozen] = false;
						user.Attributes.BroadcastChangedIfRevealed();
					}
				}
			if (PowerTagHelper.FindTagMapWithKey(power.PowerSNO, PowerKeys.BreaksFear) != null)
				if (user.Attributes[GameAttributes.Feared] == true)
				{
					float result;
					if (ScriptFormulaEvaluator.Evaluate(power.PowerSNO, PowerKeys.BreaksFear, user.Attributes, PowerContext.Rand, out result) && result > 0)
						user.World.BuffManager.RemoveBuffs(user, 101002);
				}
			if (PowerTagHelper.FindTagMapWithKey(power.PowerSNO, PowerKeys.BreaksRoot) != null)
				if (user.Attributes[GameAttributes.IsRooted] == true)
				{
					float result;
					if (ScriptFormulaEvaluator.Evaluate(power.PowerSNO, PowerKeys.BreaksRoot, user.Attributes, PowerContext.Rand, out result) && result > 0)
						user.World.BuffManager.RemoveBuffs(user, 101003);
				}
			if (power is ChanneledSkill)
			{
				var existingChannel = _FindChannelingSkill(user, power.PowerSNO);
				if (existingChannel != null)
				{
					ChannelStateFor(user).Update();
					power = existingChannel;
				}
				else
				{
					var otherChannel = _channeledSkills.FirstOrDefault(impl => impl.User == user && impl.IsChannelOpen && impl.PowerSNO != power.PowerSNO);
					if (otherChannel != null)
					{
						if (otherChannel.NextEffectTick > 0) _channelResume[(user, otherChannel.PowerSNO)] = otherChannel.NextEffectTick;
						otherChannel.CloseChannel();
						_channeledSkills.Remove(otherChannel);
						ChannelStateFor(user).SwitchSkill(power.PowerSNO);
					}
					else
					{
						ChannelStateFor(user).Open(power.PowerSNO);
					}
					_channeledSkills.Add((ChanneledSkill)power);
					if (_channelResume.TryGetValue((user, power.PowerSNO), out var due))
					{
						_channelResume.Remove((user, power.PowerSNO));
						power.World = user.World;
						((ChanneledSkill)power).HoldFirstEffectUntil(due);
					}
				}
			}
			else if (targetPosition != null)
			{
				user.TranslateFacing(targetPosition, true);
			}

			power.User = user;
			power.Target = target;
			power.World = user.World;
			power.TargetPosition = targetPosition == null ? null : new Vector3D(targetPosition);
			power.TargetMessage = targetMessage;
			power.CastTick = user.World.Game.TickCounter;

			user.LastSecondCasts++;

			if (user is Player && !(power is ChanneledSkill) && power.PowerSNO != 109344 && user.LastSecondCasts > user.Attributes[GameAttributes.Attacks_Per_Second_Total] + 1f)
			{
				user.Attributes[GameAttributes.Attacks_Per_Second] -= 0.00000001f;
				user.Attributes.BroadcastChangedIfRevealed();
				cheatCounter++;
				if (cheatCounter > 5)
				{
					cheatCounter = 0;
				}

			}

			if (power is not ChanneledSkill) Implementations.MagicWeapon.OnCast(power);
			GameSystem.SetDungeonRun.OnCast(user, power.PowerSNO);
			GameSystem.PilotTrace.OnCast(user, power.PowerSNO, target);
			_StartScript(power);
			return true;
		}

		public bool RunPower(Actor user, int powerSNO, uint targetId = uint.MaxValue, Vector3D targetPosition = null, TargetMessage targetMessage = null)
		{
			Actor target;
			if (powerSNO == -1) return false;

			if (targetId == uint.MaxValue)
			{
				target = null;
			}
			else
			{
				target = user.World.GetActorByGlobalId(targetId);
				if (target == null)
					return false;

				targetPosition = target.Position;
			}

			var implementation = PowerLoader.CreateImplementationForPowerSNO(powerSNO);
			if (implementation != null)
			{
				return RunPower(user, implementation, target, targetPosition, targetMessage);
			}
			else
			{
				return false;
			}
		}

		private void _UpdateExecutingScripts()
		{
			try
			{
				_executingScripts.RemoveAll(script =>
				{
					try
					{
						if (script.PowerEnumerator.Current.TimedOut)
						{
							if (script.PowerEnumerator.MoveNext())
								return script.PowerEnumerator.Current == PowerScript.StopExecution;
							else
								return true;
						}
						else
						{
							return false;
						}
					}
					catch
					{
						return true;
					}

				});
			}
			catch
			{ }
		}

		public void CancelChanneledSkill(Actor user, int powerSNO)
		{
			var channeledSkill = _FindChannelingSkill(user, powerSNO);
			if (channeledSkill != null)
			{
				if (channeledSkill.NextEffectTick > 0) _channelResume[(user, powerSNO)] = channeledSkill.NextEffectTick;
				ChannelStateFor(user).Cancel();
				channeledSkill.CloseChannel();
				_channeledSkills.Remove(channeledSkill);
			}
			else
			{
				Logger.Debug("cancel channel for power {0}, but it doesn't have an open channel to cancel", powerSNO);
			}
		}

		private ChanneledSkill _FindChannelingSkill(Actor user, int powerSNO)
		{
			return _channeledSkills.FirstOrDefault(impl => impl.User == user &&
														   impl.PowerSNO == powerSNO &&
														   impl.IsChannelOpen);
		}

		private bool _IsRunning(Actor user, int powerSNO) =>
			_executingScripts.Any(running => running.Script.User == user && running.Script.PowerSNO == powerSNO);

		public bool IsRunning(PowerScript script) => _executingScripts.Any(running => running.Script == script);

		private void _StartScript(PowerScript script)
		{
			var powerEnum = script.Run().GetEnumerator();
			if (powerEnum.MoveNext() && powerEnum.Current != PowerScript.StopExecution)
			{
				_executingScripts.Add(new ExecutingScript
				{
					PowerEnumerator = powerEnum,
					Script = script
				});
			}
		}

		private void _UpdateDeletingActors()
		{
			foreach (var key in _deletingActors.Keys.ToArray())
			{
				if (_deletingActors[key].TimedOut)
				{
					key.Destroy();
					_deletingActors.Remove(key);
				}
			}
		}

		public void AddDeletingActor(Actor actor)
		{
			try
			{
				_deletingActors.Add(actor, new SecondsTickTimer(actor.World.Game, 10f));
			}
			catch (ArgumentException) { }
		}

		public bool IsDeletingActor(Actor actor)
		{
			return _deletingActors.ContainsKey(actor);
		}

		public void CancelAllPowers(Actor user)
		{
			try
			{
				_channeledSkills.RemoveAll(impl =>
				{
					if (impl.User == user && impl.IsChannelOpen)
					{
						impl.CloseChannel();
						return true;
					}
					return false;
				});

				foreach (var key in _channelResume.Keys.Where(k => k.Item1 == user).ToList()) _channelResume.Remove(key);
				foreach (var key in _nextCastTick.Keys.Where(k => k.Item1 == user).ToList()) _nextCastTick.Remove(key);
				_executingScripts.RemoveAll((script) => script.Script.User == user);
			}
			catch { }
		}
	}
}
