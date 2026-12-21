using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer
{
	public sealed class GameServerConfig : DiIiS_NA.Core.Config.Config
	{
		public bool Enabled
		{
			get => GetBoolean(nameof(Enabled), true);
			set => Set(nameof(Enabled), value);
		}

		public string BindIP
		{
			get => GetString(nameof(BindIP), "127.0.0.1");
			set => Set(nameof(BindIP), value);
		}

		public int WebPort
		{
			get => GetInt(nameof(WebPort), 9001);
			set => Set(nameof(WebPort), value);
		}

		public int Port
		{
			get => GetInt(nameof(Port), 1345);
			set => Set(nameof(Port), value);
		}

		public string BindIPv6
		{
			get => GetString(nameof(BindIPv6), "::1");
			set => Set(nameof(BindIPv6), value);
		}

		public bool DRLGemu
		{
			get => GetBoolean(nameof(DRLGemu), true);
			set => Set(nameof(DRLGemu), value);
		}

		public bool CoreActive
		{
			get => GetBoolean(nameof(CoreActive), true);
			set => Set(nameof(CoreActive), value);
		}

		public bool IWServer
		{
			get => GetBoolean(nameof(IWServer), true);
			set => Set(nameof(IWServer), value);
		}

		public bool AfkDisconnect
		{
#if DEBUG
			get => GetBoolean(nameof(AfkDisconnect), false);
#else
			get => GetBoolean(nameof(AfkDisconnect), true);
#endif
			set => Set(nameof(AfkDisconnect), value);
		}

		public int AfkTimeoutSeconds
		{
			get => GetInt(nameof(AfkTimeoutSeconds), 900);
			set => Set(nameof(AfkTimeoutSeconds), value);
		}

		#region Game Mods

		[Obsolete("Use GameModsConfig instead.")]
		public float RateExp
		{
			get => GetFloat(nameof(RateExp), 1);
			set => Set(nameof(RateExp), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float RateMoney
		{
			get => GetFloat(nameof(RateMoney), 1);
			set => Set(nameof(RateMoney), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float RateDrop
		{
			get => GetFloat(nameof(RateDrop), 1);
			set => Set(nameof(RateDrop), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float RateChangeDrop
		{
			get => GetFloat(nameof(RateChangeDrop), 1);
			set => Set(nameof(RateChangeDrop), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float RateMonsterHP
		{
			get => GetFloat(nameof(RateMonsterHP), 1);
			set => Set(nameof(RateMonsterHP), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float RateMonsterDMG
		{
			get => GetFloat(nameof(RateMonsterDMG), 1);
			set => Set(nameof(RateMonsterDMG), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float ChanceHighQualityUnidentified
		{
			get => GetFloat(nameof(ChanceHighQualityUnidentified), 30f);
			set => Set(nameof(ChanceHighQualityUnidentified), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float ChanceNormalUnidentified
		{
			get => GetFloat(nameof(ChanceNormalUnidentified), 5f);
			set => Set(nameof(ChanceNormalUnidentified), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public int ResurrectionCharges
		{
			get => GetInt(nameof(ResurrectionCharges), 3);
			set => Set(nameof(ResurrectionCharges), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float BossHealthMultiplier
		{
			get => GetFloat(nameof(BossHealthMultiplier), 6f);
			set => Set(nameof(BossHealthMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float BossDamageMultiplier
		{
			get => GetFloat(nameof(BossDamageMultiplier), 3f);
			set => Set(nameof(BossDamageMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public bool AutoSaveQuests
		{
			get => GetBoolean(nameof(AutoSaveQuests), false);
			set => Set(nameof(AutoSaveQuests), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float NephalemRiftProgressMultiplier
		{
			get => GetFloat(nameof(NephalemRiftProgressMultiplier), 1f);
			set => Set(nameof(NephalemRiftProgressMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float HealthPotionRestorePercentage
		{
			get => GetFloat(nameof(HealthPotionRestorePercentage), 60f);
			set => Set(nameof(HealthPotionRestorePercentage), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float HealthPotionCooldown
		{
			get => GetFloat(nameof(HealthPotionCooldown), 30f);
			set => Set(nameof(HealthPotionCooldown), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public bool UnlockAllWaypoints
		{
			get => GetBoolean(nameof(UnlockAllWaypoints), false);
			set => Set(nameof(UnlockAllWaypoints), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float StrengthMultiplier
		{
			get => GetFloat(nameof(StrengthMultiplier), 1f);
			set => Set(nameof(StrengthMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float StrengthParagonMultiplier
		{
			get => GetFloat(nameof(StrengthParagonMultiplier), 1f);
			set => Set(nameof(StrengthParagonMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float DexterityMultiplier
		{
			get => GetFloat(nameof(DexterityMultiplier), 1f);
			set => Set(nameof(DexterityMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float DexterityParagonMultiplier
		{
			get => GetFloat(nameof(DexterityParagonMultiplier), 1f);
			set => Set(nameof(DexterityParagonMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float IntelligenceMultiplier
		{
			get => GetFloat(nameof(IntelligenceMultiplier), 1f);
			set => Set(nameof(IntelligenceMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float IntelligenceParagonMultiplier
		{
			get => GetFloat(nameof(IntelligenceParagonMultiplier), 1f);
			set => Set(nameof(IntelligenceParagonMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float VitalityMultiplier
		{
			get => GetFloat(nameof(VitalityMultiplier), 1f);
			set => Set(nameof(VitalityMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float VitalityParagonMultiplier
		{
			get => GetFloat(nameof(VitalityParagonMultiplier), 1f);
			set => Set(nameof(VitalityParagonMultiplier), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public bool NephalemRiftAutoFinish
		{
			get => GetBoolean(nameof(NephalemRiftAutoFinish), false);
			set => Set(nameof(NephalemRiftAutoFinish), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public int NephalemRiftAutoFinishThreshold
		{
			get => GetInt(nameof(NephalemRiftAutoFinishThreshold), 2);
			set => Set(nameof(NephalemRiftAutoFinishThreshold), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public float NephalemRiftOrbsChance
		{
			get => GetFloat(nameof(NephalemRiftOrbsChance), 0f);
			set => Set(nameof(NephalemRiftOrbsChance), value);
		}

		[Obsolete("Use GameModsConfig instead.")]
		public bool ForceMinimapVisibility
		{
			get => GetBoolean(nameof(ForceMinimapVisibility), false);
			set => Set(nameof(ForceMinimapVisibility), value);
		}

		#endregion

		public static GameServerConfig Instance { get; } = new();

		private GameServerConfig() : base("Game-Server")
		{
		}
	}
}
