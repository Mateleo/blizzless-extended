using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using System.Text;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Storage;
using Microsoft.Data.Sqlite;

namespace DiIiS_NA.GameServer.GSSystem.GeneratorsSystem
{
	public static class SpawnGenerator
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		public class MonsterLayout
		{
			public bool LazyLoad { get; set; }
			public int AdditionalDensity { get; set; }
			public bool CanSpawnGoblin { get; set; }
			public List<int> Melee { get; set; }

			public List<int> Range { get; set; }
			public List<int> Dangerous { get; set; }
		};

		public static List<int> TotalMonsters(int la)
		{
			List<int> total = new List<int> { };
			total.AddRange(Spawns[la].Melee);
			total.AddRange(Spawns[la].Range);
			total.AddRange(Spawns[la].Dangerous);
			return total;
		}

		public static bool IsMelee(int la, int monsterId) => Spawns[la].Melee.Contains(monsterId);

		public static bool IsRange(int la, int monsterId) => Spawns[la].Range.Contains(monsterId);

		public static bool IsDangerous(int la, int monsterId) => Spawns[la].Dangerous.Contains(monsterId);

		public static List<int> UniquePool(int area, bool adventure)
		{
			if (!Spawns.TryGetValue(area, out var layout)) return [];
			if (adventure) return layout.Dangerous;

			// MainQuest KillMonster targets also present in the random unique tables.
			return layout.Dangerous.FindAll(id => (ActorSno)id is not
				(ActorSno._zombiefemale_a_blacksmitha or ActorSno._x1_deathmaiden_pand_a_fortressunique));
		}

		private static readonly Lazy<Dictionary<int, List<(int Weight, int Champions, int Rares)>>> ElitePopulations = new(LoadElitePopulations);

		// Retail's champion and rare pack counts of a level area. The client's LevelArea files hold no populations; mpqdata.db
		// keeps those of an earlier client for most of Act I. I1_1 counts champion packs, I1_2 rare packs.
		public static (int Champions, int Rares)? ElitePacks(int levelArea)
		{
			if (!ElitePopulations.Value.TryGetValue(levelArea, out var populations)) return null;
			// An area with several populations gets one of them, by weight.
			var total = populations.Sum(p => p.Weight);
			if (total <= 0) return (populations[0].Champions, populations[0].Rares);
			var roll = FastRandom.Instance.Next(total);
			var picked = populations.First(p => (roll -= p.Weight) < 0);
			return (picked.Champions, picked.Rares);
		}

		private static Dictionary<int, List<(int, int, int)>> LoadElitePopulations()
		{
			var result = new Dictionary<int, List<(int, int, int)>>();
			// Its own connection: the shared one belongs to the asset loader.
			using var connection = new SqliteConnection($"Data Source={DBManager.AssetDirectory}/mpqdata.db;Mode=ReadOnly");
			connection.Open();
			using var command = connection.CreateCommand();
			command.CommandText = "SELECT j.LevelAreaId, p.I0, p.I1_1, p.I1_2 FROM LevelArea_LevelAreaSpawnPopulation_SpawnPopulation j " +
				"JOIN LevelAreaSpawnPopulation p ON p.Id = j.LevelAreaSpawnPopulationId WHERE p.SpawnGroupsCount > 0";
			using var reader = command.ExecuteReader();
			while (reader.Read())
			{
				var area = reader.GetInt32(0);
				if (!result.TryGetValue(area, out var populations)) result[area] = populations = new();
				populations.Add((reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3)));
			}
			return result;
		}

		public static void RegenerateDensity()
		{
			Logger.Info("Regenerating spawn density map...");
			foreach (var spawn in Spawns)
			{
				Spawns[spawn.Key].AdditionalDensity = FastRandom.Instance.Next(0, 6);
			}
		}

		public static readonly Dictionary<int, MonsterLayout> Spawns = new()
		{
			#region Act I
			{91324,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6652,  203121, 6644 }, Range = new List<int>{ 219725 }, Dangerous = new List<int>{ 218339 }}},
			{101351,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6652,  203121, 6644, 4982 }, Range = new List<int>{ 219725 }, Dangerous = new List<int>{ 218345, 218431 }}},
			{19933,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6652, 5393 }, Range = new List<int>{ 5346 }, Dangerous = new List<int>{ 218666, 218321 }}},
			{19954,     new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6652,  203121, 6632,  5393, 6653 }, Range = new List<int>{ 219725, 3847, 6639 }, Dangerous = new List<int>{ 218332, 85900 }}},
			{72712,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5393, 6653 }, Range = new List<int>{ 5387 }, Dangerous = new List<int>{ 220683 }}},
			{83264,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5393, 3848,  5395, 5411, 6653, 4156 }, Range = new List<int>{ 5346, 3847, 6639 }, Dangerous = new List<int>{ 225502 }}},
			{83265,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5393, 3848,  5395, 5411, 6653, 4156 }, Range = new List<int>{ 5346, 3847, 6639 }, Dangerous = new List<int>{ 225502 }}},
			{154588,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5393, 3848,  5395, 5411, 6653 }, Range = new List<int>{ 5346, 3847, 6639 }, Dangerous = new List<int>{ 218348, 218351 }}},
			{102362,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5393 }, Range = new List<int>{ 5387 }, Dangerous = new List<int>{}}},
			{19952,     new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4282, 4285, 3337, 5236, 5235 }, Range = new List<int>{ 4290, 4286 }, Dangerous = new List<int>{ 218422, 218424, 218428 }}},
			{19953,     new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5395, 4153, 4201, 5275 }, Range = new List<int>{ 5347 }, Dangerous = new List<int>{ 209553, 218444, 218441 }}},
			{60397,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5395 }, Range = new List<int>{ 5388 }, Dangerous = new List<int>{}}},
			{60396,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5395 }, Range = new List<int>{ 179343, 5347 }, Dangerous = new List<int>{}}},
			{60398,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5276, 6025 }, Range = new List<int>{ 5347, 5388 }, Dangerous = new List<int>{}}},
			{19780,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5275, 6652,4156, 6646, 6644 }, Range = new List<int>{ 5346 }, Dangerous = new List<int>{ 218307, 218308 }}},
			{19783,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5393, 5275, 6356, 4156 }, Range = new List<int>{ 5346, 5387 }, Dangerous = new List<int>{ 218656, 218356, 218362, 218364 }}},
			{87907,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5393, 6024, 5275 }, Range = new List<int>{ 5387 }, Dangerous = new List<int>{}}},
			{19785,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5393, 3848, 5395, 5275, 4156, 3893 }, Range = new List<int>{ 5346, 5387, 3847 }, Dangerous = new List<int>{ 218396, 218405,  }}},
			{19787,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5393, 5275 }, Range = new List<int>{ 5346 }, Dangerous = new List<int>{}}},
			{78572,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5467, 5474, 4157, 4153 }, Range = new List<int>{ 166726, 122367 }, Dangerous = new List<int>{ 129439, 218462, 218458, 218456, 218448 }}},
			{93632,     new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4283, 5236 }, Range = new List<int>{ 6500, 4287, 4290 }, Dangerous = new List<int>{ 218469 }}},
			{19940,     new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4282, 4283, 4285, 3337, 3338, 5236 }, Range = new List<int>{ 4287, 6500, 375, 4290, 4286, 6024 }, Dangerous = new List<int>{ 218508, 218536, 218473, 111580, 76676 }}},
			{19941,     new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4282, 4283, 3338, 4154, 195747 }, Range = new List<int>{ 4287, 375, 4290, 6500 }, Dangerous = new List<int>{}}},
			{19774,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6042, 6052, 6024, 6359, 6654, 90453, 6647, 104424, 178300 }, Range = new List<int>{ 6046 }, Dangerous = new List<int>{ 218674, 218672, 218676, 105959 }}},
			{19775,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6042, 6052, 6024, 6359, 6654, 90453, 6647, 104424, 178300 }, Range = new List<int>{ 6046 }, Dangerous = new List<int>{}}},
			{94672,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4203, 3849, 434 }, Range = new List<int>{ 5389 }, Dangerous = new List<int>{}}},
			{19776,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6042, 6052, 6024, 6654, 90453, 6647, 104424, 178300 }, Range = new List<int>{ 6046 }, Dangerous = new List<int>{ 105620, 220034, 218678 }}},
			{80116,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6052, 6024, 5395, 5275, 178300 }, Range = new List<int>{ 5346, 5387 }, Dangerous = new List<int>{}}},
			{82326,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6024, 4201, 5395, 434, 5276, 5393 }, Range = new List<int>{ 5346 }, Dangerous = new List<int>{}}},
			{82327,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6024, 4201, 5395, 434, 5276, 5393 }, Range = new List<int>{ 5346 }, Dangerous = new List<int>{}}},

			{135952,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6042,6052, 6024, 6359, 178300 }, Range = new List<int>{ 6046 }, Dangerous = new List<int>{}}},
			{100854,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6042, 6024 }, Range = new List<int>{ 6046 }, Dangerous = new List<int>{ 218656, 218662, 218664 }}},
			{19935,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6052, 6025, 178300 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{87832,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6052, 6024, 6027, 4283, 178300 }, Range = new List<int>{ 4287, 4290 }, Dangerous = new List<int>{}}},
			{1199,          new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6024, 4283, 3338 }, Range = new List<int>{ 4287, 4290, 4286 }, Dangerous = new List<int>{}}},
			{119893,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6024, 178213, 4285 }, Range = new List<int>{ 4286 }, Dangerous = new List<int>{}}},
			{148551,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 51281 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{19553,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4157, 5393, 136943, 370, 5395 }, Range = new List<int>{ 4153, 5347 }, Dangerous = new List<int>{ 209553, 218444, 218441 }}},
			{82566,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4282, 4283, 5467 }, Range = new List<int>{ 4287, 4290 }, Dangerous = new List<int>{}}},
			{82567,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4282, 4283, 5467 }, Range = new List<int>{ 4287, 4290 }, Dangerous = new List<int>{}}},
			{179212,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4285, 5235 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{82372,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5236, 6360, 4157, 4983 }, Range = new List<int>{ 4153 }, Dangerous = new List<int>{}}},
			{82373,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5236, 6360, 4157, 4983 }, Range = new List<int>{ 4153 }, Dangerous = new List<int>{}}},
			{81165,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5236, 4157, 4983 }, Range = new List<int>{ 4153 }, Dangerous = new List<int>{}}},
			{81175,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5236, 4157, 4983 }, Range = new List<int>{ 4153 }, Dangerous = new List<int>{}}},
			{135237,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5235, 4156, 6646, 4156, 4152, 4157 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{194232,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5235, 4156, 6646, 4156, 4152, 4157 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{102300,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6359, 6652, 4157, 5393 }, Range = new List<int>{ 6638, 6359, 6356 }, Dangerous = new List<int>{}}},
			{165798,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6652 }, Range = new List<int>{ 6638 }, Dangerous = new List<int>{}}},
			{161964,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6644, 6652 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{106756,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6644, 6652 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{106757,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6644, 6652 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{103202,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6644, 6652 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{62968,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6644, 6652 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{107051,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6644, 6652, 128781 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{211479,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 209087, 210502, 207378,207559, 207560, 192965 }, Range = new List<int>{  }, Dangerous = new List<int>{ 218804, 218807, 212667, 218802, 209506, 218806, 201679, 214948, 218808, 212664 }}},

			#endregion
			#region Act II
			{19839,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4080, 6053, 6028, 5199, 5209, 5396, 4541, 4550, 5208, 4551, 4542 }, Range = new List<int>{ 4070 }, Dangerous = new List<int>{ 59970, 5203 }}},
			{19835,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6060, 6027, 6061, 6044, 6053, 5209, 5208 }, Range = new List<int>{ 6038 }, Dangerous = new List<int>{ 221442, 221810 }}},
			{19825,     new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6060, 6027, 6061, 6044, 6054 }, Range = new List<int>{ 6038 }, Dangerous = new List<int>{ 222003, 222001, 221981, 221999 }}},
			{144117,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6043, 6028, 5208, 5512  }, Range = new List<int>{ 6047 }, Dangerous = new List<int>{ 147155, 144400 }}},
			{141067,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6053, 6025 }, Range = new List<int>{ }, Dangerous = new List<int>{ 140947 }}},
			{148905,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6053, 6054 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{102936,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6053, 6054 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{148904,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6054, 6028, 6027 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{102932,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6054, 6028, 6027 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{195998,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6028 }, Range = new List<int>{ }, Dangerous = new List<int>{ 195639 }}},
			{148903,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6027, 4089 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{19836,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 6060, 5396, 4541, 4550, 5208, 4551, 4542, 4089 }, Range = new List<int>{ 6027 }, Dangerous = new List<int>{}}},
			{170118,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5199, 5208, 4541, 4551, 4542, 4550 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{19838,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5199, 4080, 5208, 5396 }, Range = new List<int>{ 4070 }, Dangerous = new List<int>{ 221406, 221402 }}},
			{19837,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5199,4080, 5208, 4089, 5396, 4541, 4550, 4551 }, Range = new List<int>{ 6028, 4070 }, Dangerous = new List<int>{ 221377, 221379, 221367, 221372 }}},
			{19794,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4080, 5208, 5512, 4550, 4541, 4551, 4542, 5432 }, Range = new List<int>{ 4098, 5428 }, Dangerous = new List<int>{}}},
			{57425,     new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4080, 4083, 4093, 5434, 4094, 4083, 4542, 5432, 3384 }, Range = new List<int>{ 4099, 4098, 3981, 4071, 5429, 5428 }, Dangerous = new List<int>{ 222180, 215445, 208543, 140424, 113994, 115132, 140424 }}},
			{166127,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4080 }, Range = new List<int>{ 4098 }, Dangerous = new List<int>{ 166133 }}},
			{175367,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4080, 5432 }, Range = new List<int>{ 4098, 5428 }, Dangerous = new List<int>{}}},
			{159897,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4080 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{159899,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4080 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{19798,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 231349, 4083, 231356, 5278, 5397, 4090, 137995, 137996, 208962, 204944, 208963, 5188, 5187, 5192, 368, 4196, 5468, 231355 }, Range = new List<int>{ 231351, 5349, 5376, 5368, 5372, 5382 }, Dangerous = new List<int>{ 222502, 222510, 222511, 222512 }}},
			{19797,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 231349, 4083, 231356, 5278, 5397, 4090, 137994, 137992, 208832, 204944, 208963, 5188, 5187, 5192, 4196, 368, 5191, 231355 }, Range = new List<int>{ 231351, 5349, 5368, 5372, 5382, 5376 }, Dangerous = new List<int>{ 222427, 222413, 165602 }}},
			{175330,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4093, 4090, 5512, 4071 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{53834,     new MonsterLayout{ LazyLoad = true, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6655, 218795, 5210, 4105, 4104, 5396, 5188, 3385, 4542, 5191, 5513, 5512, 4093, 204256 }, Range = new List<int>{ 5376 }, Dangerous = new List<int>{ 222352, 222385, 219832, 217744, 111868, 222400, 222339, 218947 }}},
			{62780,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4202, 5210, 4105, 56784, 4080, 5513, 4071, 4090, 4204 }, Range = new List<int>{ 4155, 5381, 5429, 5428, 5430, 5277 }, Dangerous = new List<int>{ 222236, 222238 }}},
			{159588,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4204, 217308, 437, 5090 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{220805,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4204, 217308, 437 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{111667,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4202, 4158, 5088, 5238 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{218969,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4202, 4158, 5238 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{19791,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5396, 5277, 4104, 56784, 5513, 5432, 5512, 5381 }, Range = new List<int>{ 5428 }, Dangerous = new List<int>{ 219583, 222008, 222005, 156738, 156763, }}},
			{19795,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5396, 5412 }, Range = new List<int>{ 5348, 5381, 5367 }, Dangerous = new List<int>{}}},
			{62778,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4104, 4105, 56784, 4080, 5381, 5513, 5432 }, Range = new List<int>{ 5430, 5428, 5277 }, Dangerous = new List<int>{ 222186, 222189 }}},
			{169494,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5396, 4197 }, Range = new List<int>{ 5375 }, Dangerous = new List<int>{}}},
			{194239,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5396, 4197 }, Range = new List<int>{ 5375 }, Dangerous = new List<int>{}}},
			{146838,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5396, 5277, 4104, 56784, 5512, 5432 }, Range = new List<int>{ 5381, 5428 }, Dangerous = new List<int>{}}},
			{196225,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5209, 4080 }, Range = new List<int>{ 4070 }, Dangerous = new List<int>{}}},
			{204629,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5396, 4158 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{204675,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5396, 4158 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{19801,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5396, 5432, 208962, 208963, 204944, 5512 }, Range = new List<int>{ 5428 }, Dangerous = new List<int>{}}},
			{222577,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5396, 5432, 208962, 208963, 204944, 5512 }, Range = new List<int>{}, Dangerous = new List<int>{}}},
			{111671,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5468, 4158, 4202, 5513, 5475, 5088 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{218968,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5468, 4158, 4202 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{123182,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 208962, 208832, 5375, 204944, 208963 }, Range = new List<int>{ 3982 }, Dangerous = new List<int>{}}},
			{153714,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 208962, 208832, 5375, 204944, 208963 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{61632,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5396, 5188, 208962, 208832, 204944, 208963, 5193 }, Range = new List<int>{ 5371, 5375 }, Dangerous = new List<int>{}}},
			{19799,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5278, 5397, 4198 }, Range = new List<int>{}, Dangerous = new List<int>{}}},
			{80592,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 208962, 208832, 204944, 208963, 199478, 4198 }, Range = new List<int>{ 5372, 5382 }, Dangerous = new List<int>{ 222523 }}},
			{192689,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4105, 5433, 56784, 4080, 5513, 5432 }, Range = new List<int>{ 5429, 5428 }, Dangerous = new List<int>{}}},
			{158594,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4104, 56784, 5513, 5432 }, Range = new List<int>{ 5428 }, Dangerous = new List<int>{}}},
			{158384,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5513, 5432 }, Range = new List<int>{ 5428 }, Dangerous = new List<int>{}}},
			{62575,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 56784, 5513, 368 }, Range = new List<int>{ 5368 }, Dangerous = new List<int>{}}},
			{194242,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 56784, 5513, 368 }, Range = new List<int>{ 5368 }, Dangerous = new List<int>{}}},
			{62574,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5468, 5475, 5088 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{161105,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5468, 5475, 5088 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			#endregion
			#region Act III
			{75436,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6055, 169456, 170763, 5397, 182285, 204232, 77796, 4985, 62736 }, Range = new List<int>{ 170781 }, Dangerous = new List<int>{ 220468, 220710, 220444, 220455 }}},
			{93103,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6055,4095, 169456, 170763, 5397, 182285, 204232, 77796, 4985, 62736, 130794 }, Range = new List<int>{ 170781 }, Dangerous = new List<int>{ 220481, 220479, 220476 }}},
			{136448,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 6055,4095, 169456, 170763, 5397, 182285, 204232, 77796, 62736 }, Range = new List<int>{ 170781 }, Dangerous = new List<int>{ 220499, 220491, 220485 }}},
			{182258,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4084,4095, 4091, 4746, 130794 }, Range = new List<int>{ 4100, 4072 }, Dangerous = new List<int>{}}},
			{221753,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4084,4095, 4091, 4746, 130794 }, Range = new List<int>{ 4100, 4072 }, Dangerous = new List<int>{}}},
			{92960,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4084,4085, 4091, 4092, 77796, 62736, 221770, 130794 }, Range = new List<int>{ 5581, 365, 4073 }, Dangerous = new List<int>{ 220232 }}},
			{69504,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4085, 4295, 141194, 4085, 221770, 130794 }, Range = new List<int>{ 365, 4303, 4300, 5581, 4073 }, Dangerous = new List<int>{ 220377, 220775, 220773, 220727 }}},
			{119653,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4296, 4746 }, Range = new List<int>{ 4300, 4304, 5508 }, Dangerous = new List<int>{ 220857, 220853 }}},
			{139274,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4296, 4746 }, Range = new List<int>{ 4300, 4304, 5508 }, Dangerous = new List<int>{ 220868 }}},
			{191078,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 191592, 3342, 5239, 3850 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{221703,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 3342, 5239, 3850 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{189345,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5239, 4548, 4552, 4985 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{221702,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5239, 4548, 4552, 4985 }, Range = new List<int>{  }, Dangerous = new List<int>{ 212750 }}},
			{182274,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 170763, 182281, 182285, 62736, 221770, 130794 }, Range = new List<int>{ 170781, 182279 }, Dangerous = new List<int>{}}},
			{221754,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 170763, 182281, 182285, 62736, 221770, 130794 }, Range = new List<int>{ 170781, 182279 }, Dangerous = new List<int>{}}},
			{93173,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4085, 4091, 77796, 62736 }, Range = new List<int>{ 5581 }, Dangerous = new List<int>{ 220395, 220397 }}},
			{112565,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4295, 4085, 221770, 4738, 130794 }, Range = new List<int>{ 4303, 4300, 5581, 60722 }, Dangerous = new List<int>{ 218566, 220705, 220708 }}},
			{155048,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 4295, 4738 }, Range = new List<int>{ 60722 }, Dangerous = new List<int>{ 220699 }}},
			{112548,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4295, 60722, 141194, 4738, 4106, 221770 }, Range = new List<int>{ 4300, 5581 }, Dangerous = new List<int>{ 220509, 220688, 220691 }}},
			{86080,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4296, 4085, 4738, 4747, 4746,  144315 }, Range = new List<int>{ 189852, 4300, 5581, 365 }, Dangerous = new List<int>{ 220777, 220381, 220795 }}},
			{119305,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 4296, 4085, 4738, 169615, 4747, 4746,  144315 }, Range = new List<int>{ 4300, 5581, 365, 205767, 5508 }, Dangerous = new List<int>{ 220853, 220850, 220851 }}},
			{80791,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 144315, 4085, 169615, 4747, 4746 }, Range = new List<int>{ 365, 4073, 5508 }, Dangerous = new List<int>{ 220810, 220783, 220435, 220806 }}},
			{80792,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 144315, 4085, 169615, 4747, 4746 }, Range = new List<int>{ 365, 4073, 5508 }, Dangerous = new List<int>{ 220817, 220814 }}},
			{119306,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 121353, 4747, 4746 }, Range = new List<int>{ 5581, 5508 }, Dangerous = new List<int>{ 220884, 220881, 220889 }}},
			{174666,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 141194, 62736, 5514, 221770, 4985, 4984, 4746, 130794 }, Range = new List<int>{ 60722 }, Dangerous = new List<int>{}}},
			{221752,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 141194, 62736, 221770, 4985, 4984, 4746, 130794 }, Range = new List<int>{ 60722 }, Dangerous = new List<int>{}}},
			{182502,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 141194, 60049, 5436, 62736, 130794, 106707 }, Range = new List<int>{ 60722, 5508 }, Dangerous = new List<int>{}}},
			{221761,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 141194, 60049, 5436, 62736, 130794 }, Range = new List<int>{ 60722, 5508 }, Dangerous = new List<int>{}}},
			{428494,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 433132, 411017, 411020, 409552 }, Range = new List<int>{ 433136, 433080, 432818 }, Dangerous = new List<int>{}}},
			{444307,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 444376, 444377, 411017, 411020 }, Range = new List<int>{ 444380, 432818 }, Dangerous = new List<int>{ 445346, 450232, 445347, 450219 }}},
			#endregion
			#region Act IV
			{109526,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 3361, 82764, 106712, 121353 }, Range = new List<int>{ 106713 }, Dangerous = new List<int>{}}},
			{109531,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 82764, 106708, 3362, 106712, 121353 }, Range = new List<int>{ 205767, 152679 }, Dangerous = new List<int>{}}},
			{109514,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 3361, 82764, 106708, 106712, 106711 }, Range = new List<int>{ 106713, 136864, 152679 }, Dangerous = new List<int>{ 219651, 219727, 219668 }}},
			{409512,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 3361, 82764, 106708, 106712, 106711 }, Range = new List<int>{ 106713, 136864, 152679 }, Dangerous = new List<int>{ 219651, 219727, 219668 }}},
			{109516,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 106711, 134416, 82764, 4755, 106708, 60049, 3362, 106712, 106714 }, Range = new List<int>{ 106713, 152679 }, Dangerous = new List<int>{ 219925 }}},
			{409517,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 106711, 134416, 82764, 4755, 106708, 60049, 3362, 106712, 106714 }, Range = new List<int>{ 106713, 152679 }, Dangerous = new List<int>{ 219925 }}},
			{201668,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 141196, 60049 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{201671,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 141196 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{201670,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 106711, 106708 }, Range = new List<int>{  }, Dangerous = new List<int>{ 223691 }}},
			{175738,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 136864 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{109538,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 106713, 136864, 106711, 82764, 4760, 4757, 137856, 106708, 199478, 106712, 106714 }, Range = new List<int>{ 219673, 106709 }, Dangerous = new List<int>{ 219847, 219893, 219916 }}},
			{109540,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 136864, 3361, 106711, 106710, 82764, 4760, 4757, 106708, 199478, 106714 }, Range = new List<int>{ 106709 }, Dangerous = new List<int>{ 219949, 219960, 219985, 218873 }}},
			{109542,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 106711, 82764, 199478, 106710, 82764, 199478, 134416 }, Range = new List<int>{ 152679, 219673, 5508 }, Dangerous = new List<int>{}}},
			{210728,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 106713, 136864, 106711, 82764, 4760, 4757, 137856, 106708, 199478, 106712, 106714, 3361, 106710, 175614 }, Range = new List<int>{ 219673, 106709 }, Dangerous = new List<int>{}}},
			#endregion

			#region Act V
			{261758,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 273417, 272330, 282027, 276309, 309114, 277203, 276495, 310894, 310893 }, Range = new List<int>{ 282789, 310888 }, Dangerous = new List<int>{ 360853, 360861, 369424, 309462 }}},
			{338946,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 341711, 297708, 262442, 342218, 342237, 309114, 342244, 334796, 334792, 334798 }, Range = new List<int>{ }, Dangerous = new List<int>{ 351183, 373821, 373819, 361417 }}},
			{263493,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 273417, 272330, 262442, 330603, 282027, 276309, 277203, 288691, 310893, 298827, 299231 }, Range = new List<int>{ 282789, 310888 }, Dangerous = new List<int>{ 373830, 363986, 355667, 355672, 355680, 353443 }}},
			{282487,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 237333, 361665 }, Range = new List<int>{ }, Dangerous = new List<int>{}}},
			{245964,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 239014, 237333, 239516, 361665 }, Range = new List<int>{ }, Dangerous = new List<int>{ 361755, 361771 }}},
			{258142,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 239014, 237333, 363639, 289387, 254175, 246343, 005276, 239516, 237876 }, Range = new List<int>{ 289388 }, Dangerous = new List<int>{ 290453, 361991, 351179 }}},
			{283553,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 276492, 343183, 347255, 345949, 283269, 351023 }, Range = new List<int>{ }, Dangerous = new List<int>{ 373881, 362303, 362299 }}},
			{341036,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 276492, 343183, 347255, 345949, 283269, 351023 }, Range = new List<int>{ }, Dangerous = new List<int>{ 373881, 362303, 362299 }}},
			{341039,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 276492, 343183, 347255, 345949, 283269, 351023 }, Range = new List<int>{ }, Dangerous = new List<int>{ 373881, 362303, 362299 }}},
			{341041,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 276492, 343183, 347255, 345949, 283269, 351023 }, Range = new List<int>{ }, Dangerous = new List<int>{ 373881, 362303, 362299 }}},
			{283567,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 276492, 343183, 347255, 345949, 283269, 351023 }, Range = new List<int>{ }, Dangerous = new List<int>{ 342355, 362309, 362305, 373842 }}},
			{338602,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 296283, 271579, 271806 }, Range = new List<int>{ }, Dangerous = new List<int>{ 363108, 363060, 373883, 362895, 362891, 341760, 363051, 363073 }}},
			{271234,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 241288, 305579 }, Range = new List<int>{ }, Dangerous = new List<int>{ 363374, 363378, 363228, 363232, 363367 }}},
			{360494,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 241288, 305579, 340920, 299231 }, Range = new List<int>{ }, Dangerous = new List<int>{ 360243, 360244, 360241, 363230 }}},
			#endregion
			{331263,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 341711, 297708, 262442, 342218, 342237, 309114, 342244, 334796, 334792, 334798 }, Range = new List<int>{ }, Dangerous = new List<int>{ 351183, 373821, 373819, 361417 }}},
			{360797,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 241288, 305579, 340920, 299231 }, Range = new List<int>{ }, Dangerous = new List<int>{ 363374, 363378, 363228, 363232, 363367, 360243, 360244, 360241, 363230 }}},
			{288823,     new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 5396, 5432, 208962, 208963, 204944, 5512 }, Range = new List<int>{ 5428 }, Dangerous = new List<int>{}}},
			{331389,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 241288, 305579, 340920, 299231 }, Range = new List<int>{ }, Dangerous = new List<int>{ 363374, 363378, 363228, 363232, 363367, 360243, 360244, 360241, 363230 }}},

			{275960, new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 191592, 3342, 5239, 3850 }, Range = new List<int>{  }, Dangerous = new List<int>{}}},
			{275946,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = false, Melee = new List<int>{ 5393, 3848,  5395, 5411, 6653 }, Range = new List<int>{ 5346, 3847, 6639 }, Dangerous = new List<int>{ 218348, 218351 }}},
			{275926,        new MonsterLayout{ LazyLoad = false, AdditionalDensity = 0, CanSpawnGoblin = true, Melee = new List<int>{ 106711, 82764, 199478, 106710, 82764, 199478, 134416 }, Range = new List<int>{ 152679, 219673, 5508 }, Dangerous = new List<int>{}}},

		};
	}
}
