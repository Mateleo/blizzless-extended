using System.Collections.Concurrent;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	class Checkpoint : Gizmo
	{
		private readonly ConcurrentDictionary<ulong, bool> _reached = new();

		public Checkpoint(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags, false)
		{

		}

		protected override void ReadTags()
		{
			base.ReadTags();
			if (Tags != null) ReadTriggerVolume();
		}

		public override void OnPlayerApproaching(PlayerSystem.Player player)
		{
			if (World.Game.PvP) return;
			if (IsInTriggerVolume(player.Position) && _reached.TryAdd(player.HeroKey, true))
			{
				player.InGameClient.SendMessage(new PlayEffectMessage
				{
					ActorId = player.DynamicID(player),
					Effect = Effect.Checkpoint
				});

				player.CheckPointPosition = Position;
				player.Attributes[GameAttributes.Corpse_Resurrection_Charges] = 3;
			}
		}

		protected override bool OnReveal(PlayerSystem.Player player)
		{
			return false;
		}
	}
}
