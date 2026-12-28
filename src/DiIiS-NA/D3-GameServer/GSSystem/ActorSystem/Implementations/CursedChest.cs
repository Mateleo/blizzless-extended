using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(ActorSno._x1_global_chest_cursedchest, ActorSno._x1_global_chest_cursedchest_b)]
	class CursedChest : Gizmo
	{
		public CursedChest(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.MinimapActive] = true;
		}

		private bool _collapsed = false;
		private bool Randomed = (DiIiS_NA.Core.Helpers.Math.FastRandom.Instance.Next(0, 5) == 0);
		private List<int> eventIds = new List<int>() { 365305, 368306, 369332 };

		// The icy caves have an event of their own, always there, in one place of a level.
		private const int Glacier = 368056;
		private List<Scene> GlacierScenes => World.Scenes.Values.Where(scene => scene.SceneSNO.Id == Events.GlacierScene).OrderBy(scene => scene.Position.X).ToList();
		private bool HoldsGlacier => GlacierScenes.Any(IsIn);
		internal bool IsCursed => HoldsGlacier ? IsIn(GlacierScenes[0]) && !World.Game.QuestManager.SideQuests[Glacier].Completed : Randomed;
		private bool IsIn(Scene scene) => scene.Bounds.Contains(Position.X, Position.Y);

		public override void OnPlayerApproaching(PlayerSystem.Player player)
		{
			try
			{
				if (player.Position.DistanceSquared(ref _position) < 225f && !_collapsed && IsCursed)
				{
					_collapsed = true;

					World.Game.SideQuestGizmo = this;
					World.Game.QuestManager.LaunchSideQuest(HoldsGlacier ? Glacier : eventIds.PickRandom(), true);
				}
			}
			catch { }
		}

		protected override bool OnReveal(PlayerSystem.Player player)
		{
			if (!IsCursed) return false;

			if (!base.OnReveal(player))
				return false;

			return true;
		}

		internal void Rearm() => _collapsed = false;

		internal void OpenForAll()
		{
			foreach (var player in GetPlayersInRange(100f))
			{
				World.SpawnGold(this, player);
				World.SpawnGold(this, player);
				World.SpawnRandomEquip(this, player, LootManager.GetLootQuality(2, World.Game.Difficulty));
			}
			Destroy();
		}

		public void Activate()
		{
			ShowBonusChests();
			Destroy();
		}

		internal void ShowBonusChests()
		{
			var rewardChests = GetActorsInRange<LootContainer>(20f).Where(c => c.rewardChestAvailable == false).ToList();

			foreach (var chest in rewardChests)
			{
				chest.rewardChestAvailable = true;
				foreach (var plr in chest.GetPlayersInRange(100f))
					chest.Reveal(plr);
			}
		}
	}
}
