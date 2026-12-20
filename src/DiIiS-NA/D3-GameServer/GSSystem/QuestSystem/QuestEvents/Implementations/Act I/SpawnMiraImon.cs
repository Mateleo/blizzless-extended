using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System.Linq;
using System;
using System.Collections.Generic;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System.Threading.Tasks;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
	class SpawnMiraImon : QuestEvent
	{

		public SpawnMiraImon()
			: base(151123)
		{
		}

		List<Vector3D> ActorsVector3D = new List<Vector3D> { };
		List<uint> monstersAlive = new List<uint> { };

		public override void Execute(MapSystem.World world)
		{
			if (world.Game.Empty) return;
			var spawner = world.GetActorBySNO(ActorSno._blacksmithwife);
			if (spawner != null)
			{
				world.SpawnMonster(ActorSno._zombiefemale_a_blacksmitha, spawner.Position);
				spawner.Destroy();
			}
		}

		private bool HoudiniVsZombies(MapSystem.World world, ActorSno sno)
		{
			var actorSourcePosition = world.GetActorBySNO(sno);

			ActorsVector3D.Add(new Vector3D(actorSourcePosition.Position.X, actorSourcePosition.Position.Y, actorSourcePosition.Position.Z));
			actorSourcePosition.Destroy();
			return true;
		}

		private bool StartConversation(MapSystem.World world, Int32 conversationId)
		{
			foreach (var player in world.Players)
			{
				player.Value.Conversations.StartConversation(conversationId);
			}
			return true;
		}

		private bool LaunchWave(List<Vector3D> Coordinates, MapSystem.World world, Int32 SnoId)
		{
			var counter = 0;
			var monsterSNOHandle = new Core.Types.SNO.SNOHandle(SnoId);
			var monsterActor = monsterSNOHandle.Target as DiIiS_NA.Core.MPQ.FileFormats.ActorData;

			foreach (Vector3D coords in Coordinates)
			{
				Parallel.ForEach(world.Players, player =>
				{
					var PRTransform = new PRTransform()
					{
						Quaternion = new Quaternion()
						{
							W = 0.590017f,
							Vector3D = new Vector3D(0, 0, 0)
						},
						Vector3D = Coordinates[counter]
					};

					uint actor = 0;
					actor = world.Game.WorldGenerator.LoadActor(monsterSNOHandle, PRTransform, world, monsterActor.TagMap);

					monstersAlive.Add(actor);
					counter++;
				});
			}
			return true;
		}
	}
}
