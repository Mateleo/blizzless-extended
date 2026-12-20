
using System;
using System.Linq;
using MonsterFF = DiIiS_NA.Core.MPQ.FileFormats.Monster;
using GameBalance = DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.LoginServer.Toons;
using static DiIiS_NA.Core.MPQ.FileFormats.Monster;
using D3.Store;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using static DiIiS_NA.Core.Logging.Logger;
using System.IO;
using System.Net.NetworkInformation;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class Monster : Living, IUpdateable
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public override ActorType ActorType => ActorType.Monster;
		public TickTimer DestroyTimer { get; }

		public bool IsIllusion { get; set; }

		private int _adjustedPlayers = 1;
		private object _adjustLock = new object();
		private float _baseHitpointsMax;
		private float _hitpointsRoll;
		private bool _hitpointsRolled;
		public override int Quality
		{
			get => SNO == ActorSno._x1_lr_boss_mistressofpain ? 7 : (int)SpawnType.Normal;
			set => Logger.Warn("Quality of monster cannot be changed");
		}

		public int LoreSnoId => Monster.IsValid ? ((MonsterFF)Monster.Target).SNOLore : -1;

		public int MonsterTypeValue => Monster.IsValid ? (int)((MonsterFF)Monster.Target).Type : -1;
		public MonsterType MonsterType => (MonsterType)(((MonsterFF)Monster.Target)?.Type ?? MonsterType.Unknown);
        public float HpMultiplier => Monster.IsValid ? (1f + ((MonsterFF)Monster.Target).AttributeModifiers[4]) : 1f;

		public float DmgMultiplier => Monster.IsValid ? (1f + ((MonsterFF)Monster.Target).AttributeModifiers[55]) : 1f;
		protected virtual float WeaponDamageMultiplier => 1f;
		public Vector3D BasePoint { get; set; }

		public ActorSno[] SnoSummons => (Monster.Target as MonsterFF)?.SNOSummonActor?.Select(x => (ActorSno)x).ToArray() ?? Array.Empty<ActorSno>();

		public ActorSno FirstSummon => SnoSummons.Length > 0 ? SnoSummons[0] : ActorSno.__NONE;

		public Monster(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			#if DEBUG
			if (this is Boss boss)
			{
				Logger.Info($"Boss $[underline]${boss.SNO}$[/]$ created");
			}
			#endif

			Field2 = 0x8;
			GBHandle.Type = (int)ActorType.Monster; GBHandle.GBID = 1;
			Attributes[GameAttributes.TeamID] = 9;
			if (Monster.Id != -1)
				WalkSpeed = ((MonsterFF)Monster.Target).AttributeModifiers[129];

			Brain = new MonsterBrain(this);
			Attributes[GameAttributes.Attacks_Per_Second] = GameModsConfig.Instance.Monster.AttacksPerSecond;

			UpdateStats();
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			#if DEBUG
			string monster = "monster";
			if (this is Boss) monster = "boss";
			Logger.MethodTrace($"Player {player.Name} targeted $[underline]${monster}$[/]$ {GetType().Name}.");
			#endif
		}

		public void UpdateStats()
		{

            var monsterLevels = (GameBalance)DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[SNOGroup.GameBalance][19760].Data;
			Attributes[GameAttributes.Level] = World.Game.MonsterLevel;
			int monsterLevel = HealthLevel();

            var connectedPlayers = World.Game.ConnectedPlayers.ToArray();
			double maxUsersHealth = 1f;
			double deltaDamageUsers = 1f;
			int userLevelAverage = 1;

			if (connectedPlayers.Any())
			{
				maxUsersHealth = connectedPlayers.Average(x => x.Attributes[GameAttributes.Hitpoints_Max]);
				deltaDamageUsers = connectedPlayers.Average(x => x.Attributes[GameAttributes.Damage_Delta]);
				userLevelAverage = (int)connectedPlayers.Average(x => x.Level);
			}

            var difficulty = World.Game.Difficulty;
			var bonus = CalculateLevelAdjustment(LevelAdjustmentEnum.LinearScaling, difficulty, connectedPlayers);

			lock (_adjustLock)
			{
				var firstRoll = !_hitpointsRolled;
				if (firstRoll)
				{
					_hitpointsRoll = RandomHelper.NextFloat(0f, 1f);
					_hitpointsRolled = true;
				}
				_baseHitpointsMax = SoloHitpointsMax(monsterLevels, monsterLevel);
				var healthFraction = firstRoll
					? 1f
					: Attributes[GameAttributes.Hitpoints_Max_Total] > 0f
						? Attributes[GameAttributes.Hitpoints_Cur] / Attributes[GameAttributes.Hitpoints_Max_Total]
						: 1f;
				Attributes[GameAttributes.Hitpoints_Max] = _baseHitpointsMax * PartyHealthMultiplier(_adjustedPlayers);
				Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] = bonus;
				Attributes[GameAttributes.Hitpoints_Cur] = healthFraction * Attributes[GameAttributes.Hitpoints_Max_Total];

				var damage = monsterLevels.MonsterLevel[World.Game.MonsterLevel];
				var damageModifier = World.Game.InGreaterRift(World)
					? World.Game.GreaterRiftRow.DmgMod * GameModsConfig.Instance.Monster.DamageMultiplier
					: World.Game.DmgModifier;
				var scale = DmgMultiplier * damageModifier * WeaponDamageMultiplier *
					bonus * PartyDamageMultiplier(_adjustedPlayers);
				Attributes[GameAttributes.Damage_Weapon_Min, 0] = damage.Dmg * scale;
				Attributes[GameAttributes.Damage_Weapon_Delta, 0] = damage.DmgDelta * scale;
			}
			Attributes.BroadcastChangedIfRevealed();
		}

		enum LevelAdjustmentEnum { LinearScaling, DiminishedReturns, CurveScaling, LinearScalingAndDiminishedReturnsAfterThreshold }

		private float CalculateLevelAdjustment(LevelAdjustmentEnum levelAdjustment, int difficulty = 0, params Player[] players)
		{
			var playersStats = players.Select(s =>
				new
				{
					s.Attributes,
					TotalLevel = s.Level + s.ParagonLevel * 1.05f,
					Health = s.Attributes[GameAttributes.Hitpoints_Max],
					Damage = s.Attributes[GameAttributes.Damage_Weapon_Min, 0],
					Toughness = s.Attributes[GameAttributes.Armor_Total],
					DPS = s.Attributes[GameAttributes.DPS]
				}
			).ToArray();
			var monstersNearbyStats = players.WhereNearbyOf(World.Monsters.ToArray(), s => s.Visible && s.Alive && s.Attributes[GameAttributes.Hitpoints_Max] * 0.8 > Attributes[GameAttributes.Hitpoints_Cur], 120f, 1f).ToArray();
			var monsterStats = monstersNearbyStats.Select(s =>
					new
					{
						s.Attributes,
						Health = s.Attributes[GameAttributes.Hitpoints_Max],
						Damage = s.Attributes[GameAttributes.Damage_Weapon_Min, 0],
						Toughness = s.Attributes[GameAttributes.Armor_Total],
						DPS = s.Attributes[GameAttributes.DPS]
					}
			).ToArray();

			const float diminishedMultiplierConfig = 0.1f;

			const float diminishedBaseConfig = 1.0f;

			const float curveMultiplierConfig = 0.1f;

			const float curveBaseConfig = 30.0f;

			const float curveExponentConfig = 0.1f;

			// This is the multiplier for linear scaling after a certain threshold. It determines how much the monster's level increases for each player level
			// after the player level has reached a certain threshold. If you increase this value, monsters will become stronger faster after player levels reach the threshold.
			const float linearMultiplierThresholdConfig = 0.005f;

			const float logMultiplierConfig = 0.1f;

			const float thresholdConfig = 40.0f;

			float avgUserLevel = 1f, avgUserDPS = 1f, avgUserToughness = 1f, avgMonsterDPS = 1f, avgMonsterToughness = 1f, tierMultiplier = 1f;

			if (playersStats.Any())
			{
				avgUserLevel = playersStats.Average(s => s.TotalLevel);
				avgUserDPS = playersStats.Average(s => s.DPS);
				avgUserToughness = playersStats.Average(s => s.Toughness);
			}
			if (monsterStats.Any())
			{
                avgMonsterDPS = playersStats.Average(s => s.DPS);
                avgMonsterToughness = monsterStats.Average(s => s.Toughness);
                tierMultiplier = GetMonsterTierMultiplier();
            }
            float LevelScaling() => 1.0f + 0.1f * MathF.Log10(avgUserLevel + 1) * tierMultiplier;
            float DiminishedReturns() => diminishedBaseConfig + diminishedMultiplierConfig * avgUserLevel;
            float CurveScaling() => curveBaseConfig * MathF.Pow(avgUserLevel, curveExponentConfig) * curveMultiplierConfig;
            float LinearScalingAndDiminishedReturnsAfterThreshold() => MathF.Max(1.0f, MathF.Min(1.5f, logMultiplierConfig * MathF.Log10(avgUserLevel + 1) + (avgUserLevel - thresholdConfig) * linearMultiplierThresholdConfig) * tierMultiplier);

            return levelAdjustment switch
            {
                LevelAdjustmentEnum.LinearScaling => LevelScaling(),
                LevelAdjustmentEnum.DiminishedReturns => DiminishedReturns(),
                LevelAdjustmentEnum.CurveScaling => CurveScaling(),
                LevelAdjustmentEnum.LinearScalingAndDiminishedReturnsAfterThreshold => LinearScalingAndDiminishedReturnsAfterThreshold(),
                _ => LinearScalingAndDiminishedReturnsAfterThreshold()
            };
        }

        private float GetMonsterTierMultiplier()
		{
            return MonsterType switch
            {
                MonsterType.Beast => 1.1f,
                MonsterType.Demon => 1.15f,
                MonsterType.Human => 1.25f,
                MonsterType.Undead => 1.4f,
                _ => 1.0f,
            };
        }

        int _bleedFirstTick = 0;
		int _caltropsFirstTick = 0;

		public void Update(int tickCounter)
		{
			if (DestroyTimer != null)
			{
				Logger.Trace("Killed monster destroy timer update");
				DestroyTimer.Update(tickCounter);
			}

			if (Brain == null)
				return;
			if (World == null)
				return;
			Brain.Update(tickCounter);

			if (World.SNO == WorldSno.a4dun_diablo_arena)
				if (SNO == ActorSno._diablo)
					if (Attributes[GameAttributes.Hitpoints_Cur] < (Attributes[GameAttributes.Hitpoints_Max_Total] / 2))
					{
						Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];
						World.Game.QuestManager.Advance();
						var nextWorld = World.Game.GetWorld(WorldSno.a4dun_diablo_shadowrealm_01);
						foreach (var plr in World.Players.Values)
							plr.ChangeWorld(nextWorld, nextWorld.GetStartingPointById(172).Position);
					}

			if (this is Boss)
			{
				if (!World.BuffManager.HasBuff<PowerSystem.Implementations.Caltrops.ActiveCalTrops>(this))
					_caltropsFirstTick = tickCounter;

				if ((tickCounter - _caltropsFirstTick) >= 2400)
				{
					var buffOwner = World.BuffManager.GetFirstBuff<PowerSystem.Implementations.Caltrops.ActiveCalTrops>(this).User;
					if (buffOwner is Player player)
						player.GrantAchievement(74987243307067);
				}

			}
			if (!World.BuffManager.HasBuff<PowerSystem.Implementations.Rend.RendDebuff>(this))
				_bleedFirstTick = tickCounter;

			if ((tickCounter - _bleedFirstTick) >= 1200)
			{
				var buffOwner = World.BuffManager.GetFirstBuff<PowerSystem.Implementations.Rend.RendDebuff>(this).User;
				if (buffOwner is Player player)
					player.GrantAchievement(74987243307052);
			}
		}

		private float PartyDamageMultiplier(int count) => 1f + 0.05f * (count - 1) * (World.Game.InGreaterRift(World) ? 0 : World.Game.Difficulty);
		private float PartyHealthMultiplier(int count) => 1f + (0.75f + 0.1f * (World.Game.InGreaterRift(World) ? 0 : World.Game.Difficulty)) * (count - 1);

		internal int HealthLevel()
		{
			var players = World.Game.ConnectedPlayers;
			return players.Length > 1 ? players[0].Level : World.Game.InitialMonsterLevel;
		}

		private float SoloHitpointsMax(GameBalance monsterLevels, int level)
		{
			var row = monsterLevels.MonsterLevel[level];
			var healthModifier = World.Game.InGreaterRift(World)
				? World.Game.GreaterRiftRow.HPMod * GameModsConfig.Instance.Monster.HealthMultiplier
				: World.Game.HpModifier;
			return (row.HPMin + _hitpointsRoll * row.HPDelta) * HpMultiplier * healthModifier;
		}

		internal void UpdatePartyScaling(int count)
		{
			lock (_adjustLock)
			{
				if (count <= 0 || _adjustedPlayers == count) return;
				var damageScale = PartyDamageMultiplier(count) / PartyDamageMultiplier(_adjustedPlayers);
				Attributes[GameAttributes.Damage_Weapon_Min, 0] *= damageScale;
				Attributes[GameAttributes.Damage_Weapon_Delta, 0] *= damageScale;

				if (_hitpointsRolled)
					_baseHitpointsMax = SoloHitpointsMax((GameBalance)DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[SNOGroup.GameBalance][19760].Data, HealthLevel());
				else if (_baseHitpointsMax <= 0f) _baseHitpointsMax = Attributes[GameAttributes.Hitpoints_Max];
				var healthFraction = Attributes[GameAttributes.Hitpoints_Max_Total] > 0f
					? Attributes[GameAttributes.Hitpoints_Cur] / Attributes[GameAttributes.Hitpoints_Max_Total]
					: 1f;
				Attributes[GameAttributes.Hitpoints_Max] = _baseHitpointsMax * PartyHealthMultiplier(count);
				Attributes[GameAttributes.Hitpoints_Cur] = healthFraction * Attributes[GameAttributes.Hitpoints_Max_Total];

				_adjustedPlayers = count;
				Attributes.BroadcastChangedIfRevealed();
			}
		}

		internal virtual MessageSystem.Message.Definitions.Misc.RareMonsterNamesMessage CreateRareNamesMessage(Player player) => null;

		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player))
				return false;

			UpdatePartyScaling(player.World.Game.Players.Count);
			var rareNames = CreateRareNamesMessage(player);
			if (rareNames != null)
				player.InGameClient.SendMessage(rareNames);
			return true;
		}

		public override void EnterWorld(Vector3D position)
		{
			base.EnterWorld(position);
			if (!Spawner)
				if (BasePoint == null)
					BasePoint = position;

			if (SNO == ActorSno._a3_battlefield_demonic_ballista)
			{
				var ballistas = GetActorsInRange<Monster>(5f).Where(monster => monster.SNO == ActorSno._a3_battlefield_demonic_ballista);
				if (ballistas.Count() >= 2)
				{
					Destroy();
				}
			}
		}

		public void PlayLore()
		{
			if (LoreSnoId != -1)
			{
				var players = GetPlayersInRange();
				if (players != null)
				{
					foreach (var player in players.Where(player => !player.HasLore(LoreSnoId)))
					{
						player.PlayLore(LoreSnoId, false);
					}
				}
			}
		}
	}
}
