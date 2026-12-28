using System.Collections.Concurrent;
using System.Drawing;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	class Savepoint : Gizmo
	{
		private readonly ConcurrentDictionary<ulong, bool> _reached = new();

		public int SavepointId { get; private set; }

		public int SNOLevelArea = -1;

		public Savepoint(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags, false)
		{
			SavepointId = tags[MarkerKeys.SavepointId];
			var proximity = new RectangleF(Position.X - 1f, Position.Y - 1f, 2f, 2f);
			var scenes = World.QuadTree.Query<Scene>(proximity);
			if (scenes.Count == 0) return;
			var scene = scenes[0];
			SNOLevelArea = scene.Specification.SNOLevelAreas[0];
		}

		protected override void ReadTags()
		{
			base.ReadTags();
			if (Tags != null) ReadTriggerVolume();
		}

		public override void OnPlayerApproaching(PlayerSystem.Player player)
		{
			if (IsInTriggerVolume(player.Position) && _reached.TryAdd(player.HeroKey, true))
			{
				player.InGameClient.SendMessage(new SavePointInfoMessage
				{
					snoLevelArea = SNOLevelArea,
				});

				player.SavePointData = new SavePointData() { snoWorld = (int)World.ClientSNO, SavepointId = SavepointId };
				player.UpdateHeroState();
				player.CheckPointPosition = _position;
			}
		}

		protected override bool OnReveal(PlayerSystem.Player player)
		{
			return false;
		}
	}
}
