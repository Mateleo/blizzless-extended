using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActI
	{
		const int ShatteredCrown = 72221;
		// Retail 1668.3-1675.5 s of Pbs-B7Jci9g: some 160 units in a little over seven seconds.
		const float HaedrigRunSpeed = 0.37f;

		// "Thank you. Follow me.": he runs down the street ahead of the hero, opens the cellar and climbs down.
		void HaedrigRunsToTheCellar() => Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
		{
			bool IsLeading() => Game.CurrentQuest == ShatteredCrown && Game.CurrentStep == 43;
			if (!IsLeading()) return;
			var town = Game.GetWorld(WorldSno.trout_town);
			var haedrig = town.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor, true);
			var cellar = town.Portals.FirstOrDefault(p => p.Destination?.WorldSNO == (int)WorldSno.trout_oldtristram_cellar_f);
			if (haedrig == null || cellar == null) return;

			Game.Play(new SceneScript(town, IsLeading)
				.WaitUntil(() => town.Players.Values.Any(haedrig.IsRevealedToPlayer))
				.Then(() =>
				{
					var run = new SceneScript(town, IsLeading, () => haedrig.SetScriptVisibility(null));
					foreach (var point in MovementHelpers.WalkablePath(town, haedrig.Position, cellar.Position)) run.Walk(haedrig, point, HaedrigRunSpeed);
					Game.Play(run
						.Then(() =>
						{
							foreach (var door in cellar.GetActorsInRange<Door>(10f).Where(door => door.Visible && !door.isOpened)) door.Open();
						})
						.Wait(0.4f)
						.Then(() => haedrig.SetScriptVisibility(false))
						.WaitUntil(() => false));
				}));
		});
	}
}
