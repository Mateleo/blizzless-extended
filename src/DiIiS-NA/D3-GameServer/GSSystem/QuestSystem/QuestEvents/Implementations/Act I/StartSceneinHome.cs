using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem;
using System;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
	class StartSceneinHome : QuestEvent
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public StartSceneinHome()
			: base(0)
		{

		}

		public override void Execute(MapSystem.World world)
		{
			var encWorld = world.Game.GetWorld(WorldSno.trout_tristram_cainshouse_event);

			var Maghda = encWorld.GetActorBySNO(ActorSno._maghda_nolaugh);
			Maghda.Attributes[GameAttributes.Hitpoints_Max] = 9000000f;
			Maghda.Attributes[GameAttributes.Hitpoints_Cur] = Maghda.Attributes[GameAttributes.Hitpoints_Max_Total];

			var Cultists = encWorld.GetActorsBySNO(ActorSno._triunesummoner_a_cainevent);
			foreach (var Cult in Cultists)
				(Cult as ActorSystem.Monster).Brain.DeActivate();

			foreach (var plr in world.Game.Players.Values)
				plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraCriptedSequenceStartMessage() { Activate = true });
			foreach (var plr in world.Game.Players.Values)
				plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraFocusMessage() { ActorID = (int)encWorld.GetActorBySNO(ActorSno._emitter_camera).DynamicID(plr), Duration = 1f, Snap = false });
			StartConversation(world, 165125);
		}

		private bool StartConversation(MapSystem.World world, Int32 conversationId)
		{
			foreach (var player in world.Players)
			{
				player.Value.Conversations.StartConversation(conversationId);
			}
			return true;
		}
	}
}

