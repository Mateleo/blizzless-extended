using System;
using System.Collections.Generic;
using System.Linq;
using D3.Items;
using D3.Quests;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	/// <summary>
	/// What a campaign quest step pays when it completes, with the client's Quest Complete box. The data names a reward
	/// tier per step, not per quest: many quests pay in the middle, and some pay nothing at their end (#366).
	/// </summary>
	public static class QuestRewards
	{
		/// <summary>XP and gold are tiers of the Experience table, 0 for none.</summary>
		public readonly record struct StepReward(int XpTier, int GoldTier, bool Item)
		{
			public bool Any => XpTier > 0 || GoldTier > 0 || Item;
		}

		private const int ExperienceTable = 19741;
		private const int TreasureClassReward = 3;

		public static StepReward Of(int quest, int step, bool replay)
		{
			if (!MPQStorage.Data.Assets[SNOGroup.Quest].TryGetValue(quest, out var asset)) return default;
			var data = ((DiIiS_NA.Core.MPQ.FileFormats.Quest)asset.Data).QuestSteps.FirstOrDefault(s => s.ID == step);
			if (data == null) return default;
			return replay
				? new StepReward(data.I5, data.I6, (int)data.Enum2 == TreasureClassReward)
				: new StepReward(data.I3, data.I4, (int)data.Enum1 == TreasureClassReward);
		}

		public static (int Xp, int Gold) Amounts(StepReward reward, int level)
		{
			var rows = ((GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][ExperienceTable].Data).Experience;
			var row = rows[Math.Clamp(level, 1, Program.MAX_LEVEL) - 1];
			var xp = reward.XpTier switch
			{
				1 => row.QuestRewardTier1, 2 => row.QuestRewardTier2, 3 => row.QuestRewardTier3, 4 => row.QuestRewardTier4,
				5 => row.QuestRewardTier5, 6 => row.QuestRewardTier6, 7 => row.QuestRewardTier7, _ => 0
			};
			var gold = reward.GoldTier switch
			{
				1 => row.QuestRewardGoldTier1, 2 => row.QuestRewardGoldTier2, 3 => row.QuestRewardGoldTier3,
				4 => row.QuestRewardGoldTier4, 5 => row.QuestRewardGoldTier5, 6 => row.QuestRewardGoldTier6, _ => 0
			};
			return (xp, gold);
		}

		public static void Grant(Player player, int quest, int step, bool questComplete)
		{
			var game = player.InGameClient.Game;
			var reward = Of(quest, step, player.HasBeenRewarded(quest, step));
			if (!reward.Any) return;

			var amounts = Amounts(reward, player.Level);
			var xp = (long)Math.Floor(amounts.Xp * (double)game.XpModifier);
			var gold = (int)Math.Min(int.MaxValue, Math.Floor(amounts.Gold * (double)game.GoldModifier));
			var message = QuestReward.CreateBuilder().SetSnoQuest(quest);
			if (xp > 0) message.SetXpGranted((ulong)xp);
			if (gold > 0) message.SetGoldGranted(gold);
			if (reward.Item && GiveItem(player) is { } item) message.SetItemGranted(item);

			player.InGameClient.SendMessage(new QuestStepCompleteMessage
			{
				QuestStepComplete = QuestStepComplete.CreateBuilder().SetReward(message).SetIsQuestComplete(questComplete).Build()
			});
			if (xp > 0) Float(player, (int)Math.Min(int.MaxValue, xp), FloatingAmountMessage.FloatType.Experience);
			if (gold > 0)
			{
				Float(player, gold, FloatingAmountMessage.FloatType.Gold);
				player.Inventory.AddGoldAmount(gold);
				player.AddAchievementCounter(74987243307173, (uint)gold);
			}
			player.UpdateExp(xp);
		}

		private static void Float(Player player, int amount, FloatingAmountMessage.FloatType type) =>
			player.InGameClient.SendMessage(new FloatingAmountMessage
			{
				Place = new WorldPlace { Position = player.Position, WorldID = player.World.DynamicID(player) },
				Amount = amount,
				Type = type
			});

		// A magic item for the hero, as retail's boxes show; on the ground when the backpack is full.
		private static Generator GiveItem(Player player)
		{
			var item = ItemGenerator.GenerateRandomEquip(player, player.Level, 3, 6, ownerClass: player.Toon.Class, canBeUnidentified: false);
			if (item == null) return null;
			var shown = Generator.CreateBuilder()
				.SetGbHandle(D3.GameBalance.Handle.CreateBuilder().SetGbid(item.GBHandle.GBID).SetGameBalanceType(2))
				.SetStackSize(1)
				.SetItemQualityLevel(item.Attributes[GameAttributes.Item_Quality_Level])
				.SetFlags(2147483647)
				.SetSeed((uint)item.Attributes[GameAttributes.Seed])
				.SetDurability((uint)item.Attributes[GameAttributes.Durability_Cur])
				.AddRangeBaseAffixes(item.AffixList.Select(a => a.AffixGbid));
			if (item.RareItemName != null) shown.SetRareItemName(item.RareItemName);
			if (player.Inventory.HasInventorySpace(item)) player.Inventory.PickUp(item);
			else
			{
				player.GroundItems[item.GlobalID] = item;
				player.World.DropItem(player, null, item);
			}
			return shown.Build();
		}
	}
}
