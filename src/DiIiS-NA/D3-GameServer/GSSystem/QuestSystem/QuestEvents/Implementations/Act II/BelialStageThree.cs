using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
	class BelialStageThree : QuestEvent
	{

		private bool _played;

		public BelialStageThree()
			: base(0)
		{
		}

		public override void Execute(MapSystem.World world)
		{
			// The scene ends for each hero of the party in turn.
			if (_played) return;
			_played = true;
			foreach (var plr in world.Players.Values)
			{
				plr.InGameClient.SendMessage(new BoolDataMessage(Opcodes.CameraTriggerFadeToBlackMessage) { Field0 = true });
				plr.InGameClient.SendMessage(new SimpleMessage(Opcodes.CameraSriptedSequenceStopMessage) { });
			}
			foreach (var m in world.GetActorsBySNO(ActorSno._belial_trueform))
				m.Destroy();

			(world.GetActorBySNO(ActorSno._a2dun_cald_belial_room_a_breakable_main) as BelialRoom).Break();
			world.SpawnMonster(ActorSno._belial, new Vector3D { X = 780.8f, Y = 786.68f, Z = 5.1f });
		}

	}
}
