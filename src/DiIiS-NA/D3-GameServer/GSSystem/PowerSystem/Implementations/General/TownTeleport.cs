using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Drawing;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	[ImplementsPowerSNO(TownTeleport.Sno)]
	public class TownTeleport : ActionTimedSkill
	{
		public const int Sno = 191590;
		private const int LateTicks = 60;

		public override IEnumerable<TickTimer> Main()
		{
			User.PlayEffectGroup(202824);
			yield return WaitSeconds(0.2f);
			// A world stands still while no hero is in it: a cast left behind must not go off when its hero comes back.
			if (User.World != World || World.Game.TickCounter - CastTick > LateTicks) yield break;
			var world = World.Game.StartingWorld;
			if (World.Game.CurrentAct == 3000 && !World.Game.IsChallengeRift && User is Player tpPlayer)
			{
				var townSno = tpPlayer.LastTownWorld;
				if (townSno != DiIiS_NA.D3_GameServer.Core.Types.SNO.WorldSno.__NONE &&
				    World.Game.GetWorldIfLoaded(townSno) is { } actTown)
					world = actTown;
			}
			if (World.Game.IsChallengeRift)
			{
				if (world == World) yield break;
				((Player)User).InGameClient.SendMessage(new MessageSystem.Message.Definitions.Base.SimpleMessage(MessageSystem.Opcodes.LoadingWarping));
				User.ChangeWorld(world, World.Game.StartPosition);
				yield break;
			}
			var proximity = new RectangleF(User.Position.X - 1f, User.Position.Y - 1f, 2f, 2f);
			var scenes = World.QuadTree.Query<Scene>(proximity);
			var scene = scenes[0];
			int levelArea = scene.Specification.SNOLevelAreas[0];
			var hearth = world.Actors.Values.OfType<HearthPortal>().FirstOrDefault() ?? (HearthPortal)World.Game.GetHearthPortal();
			hearth.ReturnWorld = World.SNO;
			hearth.ReturnPosition = User.Position;

			if (User is Player player && GameSystem.SetDungeonRun.In(World)?.HomeOf(player) is { } home)
			{
				hearth.ReturnWorld = home.World;
				hearth.ReturnPosition = home.Position;
				GameSystem.SetDungeonEntry.Tell(player, "Sets_Generic_TownPortal");
			}

			Vector3D exCheckpoint = User.CheckPointPosition;

			((Player)User).InGameClient.SendMessage(new MessageSystem.Message.Definitions.Base.SimpleMessage(MessageSystem.Opcodes.LoadingWarping));
			if (world != User.World)
				User.ChangeWorld(world, hearth.Position);
			else
				User.Teleport(hearth.Position);

			User.CheckPointPosition = exCheckpoint;
			hearth.Owner = (User as Player);
			hearth.SetVisible(true);

			((Player)User).InGameClient.SendMessage(new HearthPortalInfoMessage
			{
				snoLevelArea = levelArea,
				snoUnknown = -1,
				Field1 = -1,
			});

			var town_proximity = new RectangleF(User.Position.X - 1f, User.Position.Y - 1f, 2f, 2f);
			var town_scenes = User.World.QuadTree.Query<Scene>(town_proximity);
			var town_scene = town_scenes[0];

			if (town_scenes.Count == 2)
			{
				if (town_scenes[1].ParentChunkID != 0xFFFFFFFF)
					town_scene = town_scenes[1];
			}

			var town_levelArea = town_scene.Specification.SNOLevelAreas[0];
			if (User.World.Game.QuestProgress.QuestTriggers.ContainsKey(town_levelArea))
			{
				var trigger = User.World.Game.QuestProgress.QuestTriggers[town_levelArea];
				if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea)
				{
					try
					{
						trigger.QuestEvent.Execute(User.World);
					}
					catch (Exception e)
					{
						Logger.WarnException(e, "questEvent()");
					}
				}
			}

			yield break;
		}

		public override float GetActionSpeed()
		{
			return base.GetActionSpeed() * 10f;
		}
	}
}
