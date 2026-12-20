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
					}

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
			int expBonus = 0;

			switch (bonusType)
			{
				case 0:
					{
						if ((_killstreakPlayer > 10) && (_lastMonsterKillTick + _killstreakTickTime * AltarStreak <= _player.InGameClient.Game.TickCounter))
						{
							defeated = _killstreakPlayer;
							expBonus = (_killstreakPlayer - 10) * 10 * AltarStreak;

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
				expBonus = (int)(expBonus * _player.World.Game.XpModifier);

				_player.InGameClient.SendMessage(new KillCounterUpdateMessage()
				{
					BonusType = bonusType,
					KilledCount = defeated,
					XPMultiplier = 1.00f + (0.01f * defeated),
					TotalTime = expBonus,
					Expired = true,
				});

				_player.UpdateExp(expBonus);
				_player.Conversations.StartConversation(0x0002A73F);
			}
		}

		public void MonsterAttacked(int monsterAttackTick)
		{
			_lastMonsterAttackTick = monsterAttackTick;
			if (_killstreakPlayer > 10)
				_player.InGameClient.SendMessage(new KillCounterUpdateMessage()
				{
					BonusType = 0,
					KilledCount = _killstreakPlayer,
					XPMultiplier = 1.00f + (0.01f * _killstreakPlayer),
					Expired = false,
				});
		}
	}
}
