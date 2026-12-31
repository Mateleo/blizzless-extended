using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Combat;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem
{
	public class ExpBonusData
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		private Player _player;

		private int _killstreakTickTime;

		private int _killstreakPlayer;

		// What the monsters of the streak earned the hero, and what the one just killed did.
		private long _streakExperience, _killExperience;

		private int _killstreakEnvironment;

		private int _lastMonsterKillTick;

		private int _lastMonsterAttackTick;

		private int _lastMonsterAttackKills;

		private int _lastEnvironmentDestroyTick;

		private int _lastEnvironmentDestroyMonsterKills;

		private int _lastEnvironmentDestroyMonsterKillTick;

		public ExpBonusData(Player player)
		{
			_player = player;
			_killstreakTickTime = 240;
			_killstreakPlayer = 0;
			_killstreakEnvironment = 0;
			_lastMonsterKillTick = 0;
			_lastMonsterAttackTick = 0;
			_lastMonsterAttackKills = 0;
			_lastEnvironmentDestroyTick = 0;
			_lastEnvironmentDestroyMonsterKills = 0;
			_lastEnvironmentDestroyMonsterKillTick = 0;
		}

		private int AltarStreak => AltarOfRites.Has(_player, AltarOfRites.LongerKillStreaks) ? 2 : 1;

		// How much more a massacre of so many kills is worth. The video shows 1.5 at 24 and 29 kills and 2.5 at 95; players list
		// the rest. 15 kills are the least that count.
		private static readonly (int Kills, float Multiplier)[] Massacres =
		{
			(400, 4f), (300, 3.5f), (200, 3.25f), (150, 3f), (100, 2.75f), (75, 2.5f), (50, 2.25f), (40, 2f), (30, 1.75f), (LeastMassacre, 1.5f)
		};
		private const int LeastMassacre = 15;

		public static float MassacreMultiplier(int kills) => Massacres.FirstOrDefault(massacre => kills >= massacre.Kills) is { Kills: > 0 } reached ? reached.Multiplier : 1f;

		// Rifts have no massacres.
		private bool CountsMassacres => _player.World?.Game is { } game &&
			_player.World.SNO != game.WorldOfPortalNephalem && _player.World.SNO != game.WorldOfPortalNephalemSec;

		private float StreakMultiplier => 1f + (MassacreMultiplier(_killstreakPlayer) - 1f) * AltarStreak;

		public void Earned(long experience) => _killExperience = experience;

		public void Update(int attackerActorType, int defeatedActorType)
		{
			if (attackerActorType == 7)
			{
				if (defeatedActorType == 1)
				{
					if (_lastMonsterKillTick + _killstreakTickTime * AltarStreak > _player.InGameClient.Game.TickCounter)
					{
						_killstreakPlayer++;

					}
					else
					{
						_killstreakPlayer = 1;
						_streakExperience = 0;
					}
					_streakExperience += _killExperience;
					_killExperience = 0;

					if (Math.Abs(_lastMonsterAttackTick - _player.InGameClient.Game.TickCounter) <= 20)
					{
						_lastMonsterAttackKills++;

					}
					else
					{
						_lastMonsterAttackKills = 1;
					}

					_lastMonsterKillTick = _player.InGameClient.Game.TickCounter;
				}
				else if (defeatedActorType == 5)
				{
					if (_lastEnvironmentDestroyTick + _killstreakTickTime * AltarStreak > _player.InGameClient.Game.TickCounter)
					{
						_killstreakEnvironment++;
					}
					else
					{
						_killstreakEnvironment = 1;
					}

					_lastEnvironmentDestroyTick = _player.InGameClient.Game.TickCounter;
				}
			}
			else if (attackerActorType == 5)
			{
				if (Math.Abs(_lastEnvironmentDestroyMonsterKillTick - _player.InGameClient.Game.TickCounter) <= 20)
				{
					_lastEnvironmentDestroyMonsterKills++;
				}
				else
				{
					_lastEnvironmentDestroyMonsterKills = 1;
				}

				_lastEnvironmentDestroyMonsterKillTick = _player.InGameClient.Game.TickCounter;
			}
		}

		public void Check(byte bonusType)
		{
			int defeated = 0;
			long expBonus = 0;
			var multiplier = 1f;

			switch (bonusType)
			{
				case 0:
					{
						if ((_killstreakPlayer >= LeastMassacre) && (_lastMonsterKillTick + _killstreakTickTime * AltarStreak <= _player.InGameClient.Game.TickCounter))
						{
							if (CountsMassacres)
							{
								defeated = _killstreakPlayer;
								multiplier = StreakMultiplier;
								expBonus = (long)(_streakExperience * (multiplier - 1f));
							}

							_killstreakPlayer = 0;
						}
						break;
					}
				case 1:
					{
						if ((_killstreakEnvironment > 5) && (_lastEnvironmentDestroyTick + _killstreakTickTime * AltarStreak <= _player.InGameClient.Game.TickCounter))
						{
							defeated = _killstreakEnvironment;
							expBonus = (_killstreakEnvironment - 5) * 5 * AltarStreak;

							_killstreakEnvironment = 0;
						}
						break;
					}
				case 2:
					{
						if (_lastMonsterAttackKills > 10)
						{
							defeated = _lastMonsterAttackKills;
							expBonus = (_lastMonsterAttackKills - 10) * 5;
						}
						_lastMonsterAttackKills = 0;
						break;
					}
				case 3:
					{
						if (_lastEnvironmentDestroyMonsterKills > 9)
						{
							defeated = _lastEnvironmentDestroyMonsterKills;
							expBonus = (_lastEnvironmentDestroyMonsterKills - 9) * 10;
						}
						_lastEnvironmentDestroyMonsterKills = 0;
						break;
					}
				default:
					{
						Logger.Warn("Invalid Exp-Bonus-Type was checked.");
						return;
					}
			}

			if (expBonus > 0)
			{
				// The monsters' own experience has the difficulty in it already.
				if (bonusType != 0)
				{
					expBonus = (int)(expBonus * _player.World.Game.XpModifier);
					multiplier = 1.00f + 0.01f * defeated;
				}

				_player.InGameClient.SendMessage(new KillCounterUpdateMessage()
				{
					BonusType = bonusType,
					KilledCount = defeated,
					XPMultiplier = multiplier,
					TotalTime = (int)Math.Min(expBonus, int.MaxValue),
					Expired = true,
				});

				_player.UpdateExp(expBonus);
				_player.Conversations.StartConversation(0x0002A73F);
			}
		}

		public void MonsterAttacked(int monsterAttackTick)
		{
			_lastMonsterAttackTick = monsterAttackTick;
			if (_killstreakPlayer >= LeastMassacre && CountsMassacres)
				_player.InGameClient.SendMessage(new KillCounterUpdateMessage()
				{
					BonusType = 0,
					KilledCount = _killstreakPlayer,
					XPMultiplier = StreakMultiplier,
					Expired = false,
				});
		}
	}
}
