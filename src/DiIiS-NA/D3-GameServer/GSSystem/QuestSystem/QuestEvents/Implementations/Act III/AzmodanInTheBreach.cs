using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
	// 93697/18: Azmodan appears before the hero who enters the Breach. This level has no marker for him.
	class AzmodanInTheBreach : QuestEvent
	{
		private const int Line = 149010;
		private bool _waiting, _appeared;

		public AzmodanInTheBreach()
			: base(0)
		{
		}

		public override void Execute(MapSystem.World world)
		{
			if (_waiting || _appeared) return;
			var heroes = world.Game.Players.Values.Where(hero => hero.World?.SNO == WorldSno.a3dun_keep_level05).ToList();
			if (heroes.Count == 0) return;
			var hero = heroes.FirstOrDefault(IsThere);
			if (hero == null)
			{
				_waiting = true;
				heroes[0].AddTimedAction(0.1f, _ =>
				{
					_waiting = false;
					if (world.Game.QuestProgress.QuestTriggers.ContainsKey(Line)) Execute(world);
				});
				return;
			}
			_appeared = true;
			var spot = MonsterAffixHelpers.WalkableNear(hero.World, hero.Position, 12f, 18f);
			(hero.World.SpawnMonster(ActorSno._mouthofazmodan, spot) as VisionOfAzmodan)?.Speak(Line);
		}

		private static bool IsThere(Player hero) => !hero.BetweenWorlds && !hero.Attributes[GameAttributes.Loading];
	}
}
