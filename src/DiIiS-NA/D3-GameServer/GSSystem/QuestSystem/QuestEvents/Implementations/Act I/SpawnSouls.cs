using System.Collections.Concurrent;
using System.Collections.Generic;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
	class SpawnSouls : QuestEvent
	{
		private readonly ConcurrentDictionary<uint, byte> _targetIds;

		public SpawnSouls(ConcurrentDictionary<uint, byte> targetIds = null)
			: base(151125)
		{
			_targetIds = targetIds;
		}

		public override void Execute(MapSystem.World world)
		{
			var existing = world.GetActorsBySNO(ActorSno._ghost_jail_prisoner);
			if (existing.Count > 0)
			{
				if (_targetIds != null)
					foreach (var prisoner in existing)
						if (!prisoner.Attributes[GameAttributes.Disabled] && !prisoner.Attributes[GameAttributes.Gizmo_Has_Been_Operated])
							_targetIds.TryAdd(prisoner.GlobalID, 0);
				return;
			}

			var spots = new List<Actor>();
			spots.AddRange(world.GetActorsBySNO(ActorSno._trdun_skeleton_d_3));
			spots.AddRange(world.GetActorsBySNO(ActorSno._trdun_skeleton_b_2));
			spots.AddRange(world.GetActorsBySNO(ActorSno._trdun_skeleton_c_4));

			for (int i = 0; i < 6 && spots.Count > 0; i++)
			{
				var chosen = spots.PickRandom();
				spots.Remove(chosen);
				var pos = chosen.Position;
				chosen.Destroy();
				var prisoner = world.SpawnMonster(ActorSno._ghost_jail_prisoner, pos);
				if (prisoner != null)
					_targetIds?.TryAdd(prisoner.GlobalID, 0);
			}
		}
	}
}
