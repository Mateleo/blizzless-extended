using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	[HandledSNO(ActorSno._scoundrelnpc, ActorSno._mystic_b, ActorSno._intro_jeweler)]
	public class QuestSpeaker : InteractiveNPC
	{
		public QuestSpeaker(World world, ActorSno sno, TagMap tags) : base(world, sno, tags)
		{
			Scoundrel.Configure(this);
		}
	}

	[HandledSNO(
		ActorSno._zoltunkulletownhead,
		ActorSno._kullevoiceover,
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
			Configure(this);
		}

		internal static void Configure(NPC actor)
		{
			actor.Attributes[GameAttributes.Untargetable] = false;
			actor.Attributes[GameAttributes.Operatable] = true;
			actor.Attributes[GameAttributes.Disabled] = false;
			actor.Attributes[GameAttributes.TeamID] = 0;
			actor.WalkSpeed = 0.5f;
		}

	}
}
