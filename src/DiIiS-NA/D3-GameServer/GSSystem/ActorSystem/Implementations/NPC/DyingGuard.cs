using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using Anim = DiIiS_NA.Core.MPQ.FileFormats.Anim;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	// The wounded militiaman of Cathedral Level 1. Retail (#268's clip): he crawls while he speaks, collapses as the line
	// ends, and gold falls once he lies still. Retail's script for it (conductor 157892) is not in the client's data.
	[HandledSNO(ActorSno._tristramguard_c_unarmed)]
	class DyingGuard : NPC
	{
		public const int LastWords = 157896;

		private const float WitnessRange = 100f;

		private static readonly TagKeyInt CrawlLoop = new(90112), CrawlDead = new(69952);

		private bool _speaking, _dying;

		public DyingGuard(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}

		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player)) return false;
			// Living names its own idle on every reveal, so his pose comes after it.
			SetIdleAnimation(_dying ? CrawlDead : CrawlLoop);
			return true;
		}

		public override void OnPlayerApproaching(Player player)
		{
			if (_dying) return;
			base.OnPlayerApproaching(player);
			if (_speaking || World == null || !player.Conversations.IsOpen(LastWords)) return;

			_speaking = true;
			var ticks = Anim.TicksOf(AnimationSno.omninpc_male_hth_crawl_death_01);
			World.Game.Play(new SceneScript(World, () => World != null)
				.WaitUntil(() => !World.Game.Players.Values.Any(hero => hero.Conversations.IsOpen(LastWords)))
				.Then(() =>
				{
					_dying = true;
					PlayActionAnimation(AnimationSno.omninpc_male_hth_crawl_death_01, ticksToPlay: ticks);
					SetIdleAnimation(CrawlDead);
				})
				.Wait(ticks / 60f)
				.Then(() =>
				{
					foreach (var hero in GetPlayersInRange(WitnessRange)) World.SpawnGold(this, hero);
				}));
		}
	}
}
