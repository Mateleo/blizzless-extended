using System;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class Gizmo : Actor
	{
		public override ActorType ActorType { get { return ActorType.Gizmo; } }
		protected Logger Logger = new Logger("Gizmo");

		// One pass of its opening animation: under a second for a lid, a minute for the Jar of Souls, whose souls rise out of it.
		protected int OpeningTicks => AnimationTicks((AnimationSno)AnimationSet.TagMapAnimDefault[AnimationSetKeys.Opening]);

		public Gizmo(World world, ActorSno sno, TagMap tags, bool is_marker = false)
			: base(world, sno, tags, is_marker)
		{
			Field2 = 0x9;
			Field7 = 0x00000001;
			if (Attributes[GameAttributes.TeamID] == 10) Attributes[GameAttributes.TeamID] = 1;
			Attributes[GameAttributes.Hitpoints_Cur] = 1;
		}

		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player))
				return false;
			return true;
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			if (Attributes[GameAttributes.Disabled] == true) return;
			Logger.Trace("(OnTargeted) Gizmo has been activated! Id: {0}, Type: {1}", SNO, ActorData.TagMap[ActorKeys.GizmoGroup]);

			// The event of one trigger can remove this gizmo, as Belial's soul once it is taken.
			var world = World;
			var game = world.Game;
			if (game.QuestProgress.QuestTriggers.TryGetValue((int)SNO, out var questTrigger))
			{
				if (questTrigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor &&
					(questTrigger.World is not { } triggerWorld || triggerWorld == world.SNO) &&
					(questTrigger.TargetIds == null || questTrigger.TargetIds.TryRemove(GlobalID, out _)))
				{
					game.QuestProgress.UpdateCounter((int)SNO);
					if (questTrigger.Count == game.QuestProgress.QuestTriggers[(int)SNO].Counter)
						try
						{
							questTrigger.QuestEvent.Execute(world);
						}
						catch (Exception e)
						{
							Logger.WarnException(e, "questEvent()");
						}
				}
			}
			else if (game.SideQuestProgress.QuestTriggers.ContainsKey((int)SNO))
			{
				var trigger = game.SideQuestProgress.QuestTriggers[(int)SNO];
				if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor)
				{
					game.SideQuestProgress.UpdateSideCounter((int)SNO);
					if (trigger.Count == game.SideQuestProgress.QuestTriggers[(int)SNO].Counter)
						trigger.QuestEvent.Execute(world);
				}
			}
			if (game.SideQuestProgress.GlobalQuestTriggers.ContainsKey((int)SNO))
			{
				var trigger = game.SideQuestProgress.GlobalQuestTriggers[(int)SNO];
				if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor)
				{
					game.SideQuestProgress.UpdateGlobalCounter((int)SNO);
					if (trigger.Count == game.SideQuestProgress.GlobalQuestTriggers[(int)SNO].Counter)
						try
						{
							trigger.QuestEvent.Execute(world);
							game.SideQuestProgress.GlobalQuestTriggers.Remove((int)SNO);
						}
						catch (Exception e)
						{
							Logger.WarnException(e, "questEvent()");
						}
				}
			}
		}

	}
}
