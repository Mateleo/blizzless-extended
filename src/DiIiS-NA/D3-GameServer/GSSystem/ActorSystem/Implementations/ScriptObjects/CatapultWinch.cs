using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	// The winch of "Manual Override". Every turn lifts the catapult a little and fills the event's "Catapult Level" bar.
	[HandledSNO(ActorSno._a3dun_rmpt_ropeswitch_a_multiuse)]
	public class CatapultWinch : Gizmo
	{
		public const int ManualOverride = 168859, TurnsToRaise = 5;
		private const int TicksPerTurn = 180;

		private int _turningUntil;

		public int Turns { get; private set; }

		public CatapultWinch(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}

		public void Reset()
		{
			Turns = 0;
			ShowLevel();
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			var tick = World.Game.TickCounter;
			if (World.Game.CurrentSideQuest != ManualOverride || Turns >= TurnsToRaise || tick < _turningUntil) return;
			_turningUntil = tick + TicksPerTurn;
			Turns++;
			PlayAnimation(5, AnimationSno.a3dun_keep_rope_switch_opening, ticksToPlay: TicksPerTurn);
			ShowLevel();
			base.OnTargeted(player, message);
		}

		private void ShowLevel()
		{
			foreach (var hero in World.Game.Players.Values)
				hero.InGameClient.SendMessage(new QuestMeterMessage { snoQuest = ManualOverride, annMeter = 0, flMeter = (float)Turns / TurnsToRaise });
		}
	}
}
