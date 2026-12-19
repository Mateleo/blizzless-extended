using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	/// <summary>The parts of a Nephalem or Greater Rift that more than one place starts: its guardian and its end.</summary>
	public static class Rifts
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		private const int QuestSno = 337492, LevelArea = 288482, TimedEvent = 0x5D6EA;
		private const int GuardianConversation = 366542;
		/// <summary>The progress that brings the guardian.</summary>
		private const float FullProgress = 650f;

		public static bool ProgressFull(Game game) => game.ActiveNephalemProgress > FullProgress;

		/// <summary>The progress bar is full: the party is told, and the guardian comes to <paramref name="spot"/>, once.</summary>
		public static void SummonGuardian(World floor, Vector3D spot)
		{
			var game = floor.Game;
			if (game.ActiveNephalemKilledMobs) return;
			game.ActiveNephalemKilledMobs = true;
			foreach (var player in game.Players.Values)
			{
				if (game.IsChallengeRift) ChallengeRifts.OnProgressFull(game, player);
				else
				{
					player.InGameClient.SendMessage(new QuestCounterMessage
					{
						snoQuest = QuestSno, snoLevelArea = LevelArea, StepID = game.NephalemGreater ? 13 : 1,
						TaskIndex = 0, Checked = 1, Counter = 1
					});
					Quest(player, game.NephalemGreater ? 16 : 3);
				}
				player.InGameClient.SendMessage(new PlayMusicMessage(Opcodes.PlayMusicMessage) { SNO = 0x0005BBD8 });
				player.InGameClient.SendMessage(new DisplayGameTextMessage(Opcodes.DisplayGameChatTextMessage) { Message = "Messages:LR_BossSpawned" });
				player.InGameClient.SendMessage(new DisplayGameTextMessage(Opcodes.DisplayGameTextMessage) { Message = "Messages:LR_BossSpawned" });
			}
			foreach (var player in floor.Players.Values)
				player.Conversations.StartConversation(game.IsChallengeRift ? ChallengeRifts.ConversationBossAlert : GuardianConversation);
			// A Challenge Rift's guardian is the same every attempt.
			using (ChallengeRifts.GuardianSeed(game))
				Player.SpawnNephalemBoss(floor, spot);
		}

		/// <summary>
		/// "Enter Boss Room" on the rift HUD (opcode 486): once the progress bar is full, the player goes to the rift
		/// guardian, which is summoned beside them if nothing has brought it yet. Before that, after the guardian's
		/// death, or for someone who does not take part in this Greater Rift, there is no boss room.
		/// </summary>
		public static void GoToGuardian(Player player)
		{
			var game = player.World?.Game;
			if (game == null || player.Dead || !game.ActiveNephalemPortal || !ProgressFull(game) || game.ActiveNephalemKilledBoss ||
			    game.NephalemGreater && !game.RiftHeroes.Contains((long)player.Toon.PersistentID)) return;
			var floors = new[] { game.WorldOfPortalNephalem, game.WorldOfPortalNephalemSec }
				.Where(sno => sno != WorldSno.__NONE).Select(game.GetWorldIfLoaded).Where(w => w != null).ToArray();
			var inside = floors.Contains(player.World);
			if (game.IsChallengeRift && !inside) return; // leaving the floor ended the run
			var guardian = floors.SelectMany(w => w.Monsters).FirstOrDefault(m => !m.Dead && m.Attributes[GameAttributes.Is_Loot_Run_Boss]);
			if (guardian == null)
			{
				if (inside) SummonGuardian(player.World, player.Position);
				return;
			}
			Logger.Info("{0} goes to the rift guardian.", player.Toon?.Name);
			if (guardian.World == player.World) player.Teleport(guardian.Position);
			else player.ChangeWorld(guardian.World, guardian.Position);
		}

		/// <summary>
		/// Orek's "Close Greater Rift" is for a lone player whose rift's guardian lives; after its death Orek ends the
		/// rift with the rewards instead. The client greys the option out in a party.
		/// </summary>
		public static bool CanClose(Player player) =>
			player.World?.Game is { } game && game.NephalemGreater && game.ActiveNephalemPortal && !game.RiftOpening &&
			!game.ActiveNephalemKilledBoss && !game.IsChallengeRift && game.Players.Count == 1 &&
			player.World.SNO == WorldSno.x1_tristram_adventure_mode_hub;

		/// <summary>"Close Greater Rift" in Orek's menu (opcode 332): the rift ends without rewards and another can be opened.</summary>
		public static void CloseGreaterRift(Player player)
		{
			if (!CanClose(player))
			{
				Logger.Debug("CloseGreaterRift: {0} has no Greater Rift to close.", player.Toon?.Name);
				return;
			}
			Logger.Info("{0} closes Greater Rift {1}.", player.Toon?.Name, player.World.Game.NephalemGreaterLevel + 1);
			Abandon(player.World.Game);
		}

		/// <summary>Ends the open rift, if any, without rewards. Whoever is still on its floors stays there.</summary>
		public static void Abandon(Game game)
		{
			if (!game.ActiveNephalemPortal) return;
			game.TiredRiftTimer?.Stop();
			game.TiredRiftTimer = null;
			game.ActiveNephalemKilledBoss = false;
			foreach (var player in game.Players.Values)
			{
				player.Attributes[GameAttributes.In_Tiered_Loot_Run_Level] = -1;
				player.Attributes[GameAttributes.Participating_In_Tiered_Loot_Run] = false;
				player.Attributes.BroadcastChangedIfRevealed();
				player.InGameClient.SendMessage(new SNODataMessage(Opcodes.TimedEventResetMessage) { Field0 = TimedEvent });
				player.InGameClient.SendMessage(new FloatDataMessage(Opcodes.DungeonFinderProgressMessage) { Field0 = 0 });
				player.InGameClient.SendMessage(new SNODataMessage(Opcodes.DungeonFinderSetTimedEvent) { Field0 = 0 });
				Quest(player, 5);
			}
			Reset(game, game.Players.Values);
		}

		/// <summary>The rift is over: its state is cleared, its portals close and the obelisk can open the next one.</summary>
		public static void Reset(Game game, IEnumerable<Player> participants)
		{
			game.NephalemGreater = false;
			game.NephalemGreaterLevel = -1;
			Array.Clear(game.RiftHeroes);
			foreach (var player in participants) player.SendRiftState();
			game.ActiveNephalemKilledMobs = false;
			game.ActiveNephalemPortal = false;
			game.ActiveNephalemTimer = false;
			game.ActiveNephalemProgress = 0;
			foreach (var player in participants)
			{
				player.Attributes[GameAttributes.Banner_Usable] = true;
				player.Attributes.BroadcastChangedIfRevealed();
			}

			var hub = game.GetWorld(WorldSno.x1_tristram_adventure_mode_hub);
			var obelisk = hub.GetActorBySNO(ActorSno._x1_openworld_lootrunobelisk_b);
			obelisk.SetIdleAnimation((AnimationSno)obelisk.AnimationSet.TagMapAnimDefault[AnimationSetKeys.IdleDefault]);
			obelisk.PlayActionAnimation((AnimationSno)obelisk.AnimationSet.TagMapAnimDefault[AnimationSetKeys.Closing]);
			obelisk.Attributes[GameAttributes.Team_Override] = -1;
			obelisk.Attributes[GameAttributes.Untargetable] = false;
			obelisk.Attributes[GameAttributes.NPC_Is_Operatable] = true;
			obelisk.Attributes[GameAttributes.Operatable] = true;
			obelisk.Attributes[GameAttributes.Operatable_Story_Gizmo] = true;
			obelisk.Attributes[GameAttributes.Disabled] = false;
			obelisk.Attributes[GameAttributes.Immunity] = false;
			obelisk.Attributes.BroadcastChangedIfRevealed();

			foreach (var portal in hub.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal, ActorSno._x1_openworld_tiered_rifts_portal))
				portal.Destroy();
		}

		private static void Quest(Player player, int step) => player.InGameClient.SendMessage(new QuestUpdateMessage
		{
			snoQuest = QuestSno, snoLevelArea = LevelArea, StepID = step, DisplayButton = true, Failed = false
		});
	}
}
