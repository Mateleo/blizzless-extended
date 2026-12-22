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

			if (World.Game.QuestProgress.QuestTriggers.TryGetValue((int)SNO, out var questTrigger))
			{
				if (questTrigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor &&
					(questTrigger.World is not { } triggerWorld || triggerWorld == World.SNO) &&
					(questTrigger.TargetIds == null || questTrigger.TargetIds.TryRemove(GlobalID, out _)))
				{
					World.Game.QuestProgress.UpdateCounter((int)SNO);
					if (questTrigger.Count == World.Game.QuestProgress.QuestTriggers[(int)SNO].Counter)
						try
						{
							questTrigger.QuestEvent.Execute(World);
						}
						catch (Exception e)
						{
							Logger.WarnException(e, "questEvent()");
						}
				}
			}
			else if (World.Game.SideQuestProgress.QuestTriggers.ContainsKey((int)SNO))
			{
				var trigger = World.Game.SideQuestProgress.QuestTriggers[(int)SNO];
				if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor)
				{
					World.Game.SideQuestProgress.UpdateSideCounter((int)SNO);
					if (trigger.Count == World.Game.SideQuestProgress.QuestTriggers[(int)SNO].Counter)
						trigger.QuestEvent.Execute(World);
				}
			}
			if (World.Game.SideQuestProgress.GlobalQuestTriggers.ContainsKey((int)SNO))
			{
				var trigger = World.Game.SideQuestProgress.GlobalQuestTriggers[(int)SNO];
				if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor)
				{
					World.Game.SideQuestProgress.UpdateGlobalCounter((int)SNO);
					if (trigger.Count == World.Game.SideQuestProgress.GlobalQuestTriggers[(int)SNO].Counter)
						try
						{
							trigger.QuestEvent.Execute(World);
							World.Game.SideQuestProgress.GlobalQuestTriggers.Remove((int)SNO);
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
