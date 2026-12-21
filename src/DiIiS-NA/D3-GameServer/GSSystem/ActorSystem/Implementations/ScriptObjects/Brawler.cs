using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	[HandledSNO(ActorSno._pvp_dueling_npc)]
	public class Brawler : InteractiveNPC
	{
		protected override bool? AlwaysInteractive => true;

		public Brawler(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.Invulnerable] = true;
		}

		// The Pandemonium hub has him twice on one spot, for Act III and for Act IV; Adventure Mode is past both.
		protected override bool OnReveal(Player player) =>
			!World.GetActorsBySNO(SNO).Any(nek => nek.GlobalID < GlobalID && nek.Visible &&
				PowerMath.Distance2D(nek.Position, Position) < 1f) && base.OnReveal(player);
	}
}
