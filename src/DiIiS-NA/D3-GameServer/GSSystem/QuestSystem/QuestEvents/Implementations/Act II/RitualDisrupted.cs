using System;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
	class RitualDisrupted(int objective, Func<MapSystem.World, Actor> cultist) : CompleteObjective(objective)
	{
		public override void Execute(MapSystem.World world)
		{
			if (IsConsumed) return;
			// "The ritual is disrupted!" The cultist the data names (6028) is in neither lair.
			if (cultist(world) is { } speaker)
				foreach (var hero in world.Players.Values)
					hero.Conversations.StartConversation(155765, speaker, requirePresentSpeakers: true);
			base.Execute(world);
		}
	}
}
