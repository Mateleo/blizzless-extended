using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	[HandledSNO(
		ActorSno._scoundrelnpc,
		ActorSno._mystic_b,
		ActorSno._zoltunkulletownhead,
		ActorSno._kullevoiceover,
		ActorSno._intro_jeweler,
		ActorSno._hakanprojection,
		ActorSno._caout_raven_perched_a, ActorSno._caout_raven_pecking_a,
		ActorSno._diablo_vo,
		ActorSno._a4_heaven_hellportal_summoner_loc
	)]
	public class Scoundrel : NPC
	{
		public Scoundrel(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.Untargetable] = false;
			Attributes[GameAttributes.Operatable] = true;
			Attributes[GameAttributes.Disabled] = false;
			Attributes[GameAttributes.TeamID] = 0;
			WalkSpeed = 0.5f;
		}

	}
}
