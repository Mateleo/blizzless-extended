using System;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using Anim = DiIiS_NA.Core.MPQ.FileFormats.Anim;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	// The wounded militiaman of Cathedral Level 1. Retail (#268's clip): he crawls towards the hero while he speaks,
	// collapses where he got to as the line ends, and gold falls once he lies still. Retail's script for it (conductor 157892) is not in the client's data.
	[HandledSNO(ActorSno._tristramguard_c_unarmed)]
	class DyingGuard : NPC
	{
		public const int LastWords = 157896;

		private const float WitnessRange = 100f;

		private const float FarthestCrawl = 10f;

		private const int Crawl = 90112;
		private static readonly TagKeyInt CrawlIdle = new(90144), CrawlDead = new(69952);

		private bool _speaking, _dying;

		public DyingGuard(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}

		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player)) return false;
			// Living names its own idle on every reveal, so his pose comes after it.
			SetIdleAnimation(_dying ? CrawlDead : CrawlIdle);
			return true;
		}

		public override void OnPlayerApproaching(Player player)
		{
			if (_dying) return;
			base.OnPlayerApproaching(player);
			if (_speaking || World == null || !player.Conversations.IsOpen(LastWords)) return;

			_speaking = true;
			CrawlTowards(player.Position);
			var ticks = Anim.TicksOf(AnimationSno.omninpc_male_hth_crawl_death_01);
			World.Game.Play(new SceneScript(World, () => World != null)
				.WaitUntil(() => !World.Game.Players.Values.Any(hero => hero.Conversations.IsOpen(LastWords)))
				.Then(() =>
				{
					_dying = true;
					Locomotor.Stop();
					PlayActionAnimation(AnimationSno.omninpc_male_hth_crawl_death_01, ticksToPlay: ticks);
					SetIdleAnimation(CrawlDead);
				})
				.Wait(ticks / 60f)
				.Then(() =>
				{
					foreach (var hero in GetPlayersInRange(WitnessRange)) World.SpawnGold(this, hero);
				}));
		}

		// Straight on over open floor, or as near to that way as there is some, and never into the hero.
		private void CrawlTowards(Vector3D hero)
		{
			var nav = World.Nav;
			var ahead = MovementHelpers.GetFacingAngle(Position, hero);
			var reach = MathF.Min(FarthestCrawl, MovementHelpers.GetDistance(Position, hero) - 3f);
			var spots = from turn in new[] { 0f, 0.4f, -0.4f, 0.8f, -0.8f, 1.2f, -1.2f }
						from length in new[] { reach, reach * 0.6f }
						let angle = ahead + turn
						select nav.OnGround(new Vector3D(Position.X + MathF.Cos(angle) * length, Position.Y + MathF.Sin(angle) * length, Position.Z));
			if (reach > 1f && spots.FirstOrDefault(spot => nav.LineClear(Position, spot, 0f) && nav.Walkable(spot)) is { } goal)
				Locomotor.Go(goal, Anim.PaceOf(AnimationSno.omninpc_male_hth_crawl_loop_01) * Scale, animation: Crawl, scripted: true);
		}
	}
}
