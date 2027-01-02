using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.MessageSystem;
using Actor = DiIiS_NA.GameServer.GSSystem.ActorSystem.Actor;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations.Act_I
{
	// "Guards! Bring me his bones.": the skeletons King Leoric raises against Cain in Leoric's Passage. The scene's markers
	// (trDun_Cath_Cain_Intro_01, QuestRange 152014) place them in three groups.
	internal static class LeoricsGuards
	{
		public const int AroundCain = -1736695405, SecondWave = 1457834401, Headcleaver = -771325184;

		const int SummonedBySkeletonKing = 409664;
		const float NoticesHeroes = 30f, AtCain = 15f;
		const int TicksToRise = 100, TicksBetweenBlows = 90;

		// The order in which they rise around Cain.
		static readonly ActorSno[] SpawnerOrder =
		{
			ActorSno._trdun_rescuecainskelspawner_01, ActorSno._trdun_rescuecainskelspawner_02,
			ActorSno._trdun_rescuecainskelspawner_03, ActorSno._trdun_rescuecainskelspawner
		};

		public static List<Actor> Spawners(World passage, int group) => passage.GetActorsBySNO(SpawnerOrder.Append(ActorSno._trdun_rescuecainskelspawner_unique).ToArray())
			.Where(spawner => spawner.Tags?.ContainsKey(MarkerKeys.Group1Hash) == true && spawner.Tags[MarkerKeys.Group1Hash] == group)
			.OrderBy(spawner => System.Array.IndexOf(SpawnerOrder, spawner.SNO)).ToList();

		public static Monster Raise(Actor spawner)
		{
			var sno = spawner.SNO == ActorSno._trdun_rescuecainskelspawner_unique ? ActorSno._skeleton_a_cain_unique : ActorSno._skeleton_a_cain;
			if (spawner.World.SpawnMonster(sno, spawner.Position) is not Monster guard) return null;
			// Leoric's wisps fly in and the skeleton rises where they land; the animation brings the effects and the sound.
			if (guard.AnimationSet?.TagMapAnimDefault.ContainsKey(SummonedBySkeletonKing) == true)
				guard.PlayAnimation(5, (AnimationSno)guard.AnimationSet.TagMapAnimDefault[SummonedBySkeletonKing].Int);
			return guard;
		}

		public static List<Monster> RaiseAll(World passage, int group) => Spawners(passage, group).Select(Raise).Where(guard => guard != null).ToList();

		// The skeletons around Cain hack at him until a hero comes close or hurts them. He cowers, turns to parry their blows and
		// now and then swings his staff round at them; once none is left beside him he stands up and turns back to the stairs
		// the heroes come from, as his marker has him.
		public class Siege
		{
			const int TicksToSwing = 120, SwingLands = 30, PhysicalHit = 0;
			const float SwingReach = 9f;

			readonly Dictionary<Monster, int> _nextBlow = new();
			int _nextAnswer, _answers;
			int? _swingLands;
			bool _cowers;
			float? _facing;

			public void Update(Actor cain)
			{
				if (cain?.World == null) return;
				var tick = cain.World.Game.TickCounter;
				var guards = cain.World.GetActorsBySNO(ActorSno._skeleton_a_cain).OfType<Monster>().Where(g => !g.Dead).ToList();
				var besieged = guards.Any(guard => MovementHelpers.GetDistance(guard.Position, cain.Position) <= AtCain);
				_facing ??= cain.FacingAngle;
				if (besieged && !_cowers) cain.SetIdleAnimation(AnimationSno.cain_emote_cower_01);
				if (!besieged) Lift(cain);
				_cowers = besieged;
				if (tick >= _swingLands) LandSwing(cain, guards, tick);
				foreach (var guard in guards)
				{
					if (!_nextBlow.TryGetValue(guard, out var blow))
					{
						if (MovementHelpers.GetDistance(guard.Position, cain.Position) > AtCain) continue;
						guard.Brain?.DeActivate();
						guard.TranslateFacing(cain.Position, true);
						_nextBlow[guard] = tick + TicksToRise;
					}
					else if (guard.Brain?.State == BrainState.Off)
					{
						if (guard.Attributes[GameAttributes.Hitpoints_Cur] < guard.Attributes[GameAttributes.Hitpoints_Max_Total] ||
							guard.World.Players.Values.Any(hero => MovementHelpers.GetDistance(hero.Position, guard.Position) < NoticesHeroes))
							guard.Brain.Activate();
						else if (tick >= blow)
						{
							_nextBlow[guard] = tick + TicksBetweenBlows;
							guard.PlayActionAnimation(AnimationSno.skeleton_attacknew);
							if (tick >= _nextAnswer) Answer(cain, guard, tick);
						}
					}
				}
			}

			public void Lift(Actor cain)
			{
				if (_cowers && cain?.World != null)
				{
					cain.ResetIdleAnimation();
					if (_facing is { } facing) cain.TranslateFacing(facing);
				}
				_cowers = false;
				_swingLands = null;
			}

			void Answer(Actor cain, Monster guard, int tick)
			{
				cain.TranslateFacing(guard.Position);
				if (++_answers % 3 == 0)
				{
					_nextAnswer = tick + TicksToSwing;
					_swingLands = tick + SwingLands;
					cain.PlayActionAnimation(AnimationSno.cain_swing_01, ticksToPlay: TicksToSwing);
					return;
				}
				var take = _answers % 3 - 1;
				_nextAnswer = tick + Actor.AnimationTicks(AnimationSno.cain_emote_cower_parry_01, permutation: take);
				cain.PlayAnimation(3, AnimationSno.cain_emote_cower_parry_01, permutation: take);
			}

			void LandSwing(Actor cain, List<Monster> guards, int tick)
			{
				_swingLands = null;
				foreach (var guard in guards.Where(g => g.Brain?.State == BrainState.Off && MovementHelpers.GetDistance(g.Position, cain.Position) <= SwingReach))
				{
					guard.PlayHitEffect(PhysicalHit, cain);
					guard.PlayActionAnimation(AnimationSno.skeleton_gethit);
					_nextBlow[guard] = tick + TicksBetweenBlows;
				}
			}
		}
	}
}
