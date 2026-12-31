using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System;
using System.Collections.Generic;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	[HandledSNO(ActorSno._trdun_crypt_deathoftheking_sword_clickable)]
	public class SwordOfLeoric : Gizmo
	{
		public SwordOfLeoric(World world, ActorSno sno, TagMap tags) :
			base(world, sno, tags)
		{

		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			var GhostLeoricPoint = player.World.GetActorBySNO(ActorSno._spawner_leoric_dokevent).Position;
			var GhostKingtsSpawners = player.World.GetActorsBySNO(ActorSno._spawner_ghostknight_dokevent);
			List<Actor> GhostKnights = new List<Actor>() { };
			for (int i = 0; i < 4; i++)
				GhostKnights.Add(player.World.SpawnMonster(ActorSno._ghostknight2, GhostKingtsSpawners[i].Position));

			var LeoricGhost = player.World.SpawnMonster(ActorSno._skeletonking_leoricghost, GhostLeoricPoint);
			var LachdananGhost = player.World.SpawnMonster(ActorSno._ghostknight3, GhostKingtsSpawners[4].Position);

			LachdananGhost.Move(Position, MovementHelpers.GetFacingAngle(LeoricGhost, LachdananGhost));
			LachdananGhost.Move(Position, MovementHelpers.GetFacingAngle(LachdananGhost, Position));
			LachdananGhost.Attributes[GameAttributes.TeamID] = 2;
			LachdananGhost.Attributes.BroadcastChangedIfRevealed();
			(LachdananGhost as Monster).Brain.DeActivate();
			foreach (var GKnight in GhostKnights)
			{
				GKnight.Attributes[GameAttributes.TeamID] = 2;
				GKnight.Attributes.BroadcastChangedIfRevealed();
				(GKnight as Monster).Brain.DeActivate();
				GKnight.Move(Position, MovementHelpers.GetFacingAngle(GKnight, Position));
			}
			StartConversation(player.World, 139823);

			World.BroadcastIfRevealed(plr => new PlayAnimationMessage
			{
				ActorID = DynamicID(plr),
				AnimReason = 5,
				UnitAniimStartTime = 0,
				tAnim = new PlayAnimationMessageSpec[]
				{
					new PlayAnimationMessageSpec()
					{
						Duration = OpeningTicks,
						AnimationSNO = AnimationSet.TagMapAnimDefault[AnimationSetKeys.Opening],
						PermutationIndex = 0,
						AnimationTag = 0,
						Speed = 1
					}
				}

			}, this);
			World.BroadcastIfRevealed(plr => new SetIdleAnimationMessage
			{
				ActorID = DynamicID(plr),
				AnimationSNO = AnimationSetKeys.Open.ID
			}, this);

			bool status = false;
			Attributes[GameAttributes.Team_Override] = (status ? -1 : 2);
			Attributes[GameAttributes.Untargetable] = !status;
			Attributes[GameAttributes.NPC_Is_Operatable] = status;
			Attributes[GameAttributes.Operatable] = status;
			Attributes[GameAttributes.Operatable_Story_Gizmo] = status;
			Attributes[GameAttributes.Disabled] = !status;
			Attributes[GameAttributes.Immunity] = !status;
			Attributes.BroadcastChangedIfRevealed();
		}
		private bool StartConversation(World world, Int32 conversationId)
		{
			foreach (var player in world.Players)
				player.Value.Conversations.StartConversation(conversationId);
			return true;
		}
	}
}
