using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	// The burning head Azmodan speaks from. The scenes hold one wherever he has something to say, hidden until he says it.
	[HandledSNO(ActorSno._mouthofazmodan)]
	public class VisionOfAzmodan : ServerProp
	{
		private const float Reach = 40f;

		private static readonly (WorldSno World, int Scene, int Quest, int[] Steps, int Line)[] Lines =
		{
			(WorldSno.a3dun_hub_keep, 172888, 93595, new[] { 8 }, 202714),
			(WorldSno.a3dun_rmpt_level01, 109296, 93595, new[] { 26 }, 202570),
			(WorldSno.a3dun_hub_keep, 172876, 93697, new[] { -1 }, 202785),
			(WorldSno.a3dun_hub_keep, 172876, 203595, new[] { -1 }, 215318),
			(WorldSno.a3_battlefields_02, 86456, 101750, new[] { -1 }, 203707),
			(WorldSno.a3dun_crater_level_01, 148089, 101758, new[] { 10, 41 }, 204070),
			(WorldSno.a3dun_crater_level_02, 148089, 101758, new[] { 14, 29 }, 204074),
		};

		public VisionOfAzmodan(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			if (StartsHiddenActors.IsTagged(tags)) HideFromPlayers();
		}

		private int LineNow() => Lines.FirstOrDefault(l => l.World == World.SNO && l.Scene == CurrentScene?.SceneSNO.Id &&
			World.Game.CurrentAct == 200 && l.Quest == World.Game.CurrentQuest && l.Steps.Contains(World.Game.CurrentStep)).Line;

		public static void Appear(World world, int line) =>
			world.GetActorsBySNO(ActorSno._mouthofazmodan).OfType<VisionOfAzmodan>()
				.FirstOrDefault(vision => Lines.Any(l => l.Line == line && l.World == world.SNO && l.Scene == vision.CurrentScene?.SceneSNO.Id))?.Appear();

		private void Appear()
		{
			Hidden = false;
			UpdateQuestRangeVisibility();
		}

		public override void OnPlayerApproaching(Player player)
		{
			if (!Hidden || PowerMath.Distance2D(player.Position, Position) > Reach) return;
			var line = LineNow();
			// An opening is played by its quest step.
			if (line == 0 || World.Game.QuestProgress.QuestTriggers.ContainsKey(line) ||
				World.Players.Values.Any(hero => hero.Conversations.Plays(line) > 0)) return;
			Appear();
			Speak(line);
		}

		public void Speak(int line)
		{
			foreach (var hero in World.Players.Values)
			{
				if (!IsRevealedToPlayer(hero)) Reveal(hero);
				hero.Conversations.StartConversation(line, this, requirePresentSpeakers: true, source: "vision");
			}
		}

		public void Fade(Player listener)
		{
			if (World == null || Hidden || World.Players.Values.Any(hero => hero != listener && hero.Conversations.IsInDialog(this))) return;
			FadeAway();
		}
	}
}
