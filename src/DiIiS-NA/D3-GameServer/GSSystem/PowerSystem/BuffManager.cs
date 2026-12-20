using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem
{
	public class BuffManager
	{
		private Dictionary<Actor, List<Buff>> _buffs = new Dictionary<Actor, List<Buff>>();

		public void Update()
		{
			Actor[] keys = _buffs.Keys.ToArray();

			foreach (Actor target in keys)
			{
				if (target.World == null && target is not PlayerSystem.Player)
				{
					_buffs.Remove(target);
					continue;
				}
				_RemoveBuffsIf(target, buff => buff.Update());
			}

			foreach (Actor target in keys)
			{
				if (target == null || !_buffs.ContainsKey(target)) continue;
				_buffs[target].RemoveAll(buff => buff == null);
				if (_buffs[target].Count == 0)
					_buffs.Remove(target);
			}
		}

		public bool AddBuff(Actor user, Actor target, Buff buff)
		{
			if (user.World == null || target.World == null) return false;
			if (target.Dead) return false;

			buff.User = user;
			buff.Target = target;
			buff.World = target.World;

			Type buffType = buff.GetType();
			int powerSNO = ImplementsPowerSNO.GetPowerSNOForClass(buffType);
			if (powerSNO != -1)
			{
				buff.PowerSNO = powerSNO;
			}
			else if (buffType.IsNested)
			{
				powerSNO = ImplementsPowerSNO.GetPowerSNOForClass(buffType.DeclaringType);
				if (powerSNO != -1)
					buff.PowerSNO = powerSNO;
			}

			buff.Init();

			if (!_AddBuff(buff)) return false;
			GameSystem.SetDungeonRun.OnEffect(user, target, buff.PowerSNO);
			return true;
		}
		public void RemoveStackFromBuff(Actor target, PowerBuff buff)
		{
			if (target.World == null) return;
			if (target.Dead) return;
			if (!buff.IsCountingStacks) return;

			if (buff.StackCount <= 1)
			{
				_RemoveBuffsIf(target, Buff => Buff == buff);
				return;
			}
			buff.DeStack(buff);
		}

		public void CopyBuff(Actor user, Actor target, Buff buff, int Stacks)
		{
			if (user.World == null || target.World == null) return;

			buff.User = user;
			buff.Target = target;
			buff.World = target.World;
			buff.Removed = false;

			for (int i = 0; i < Stacks; i++)
				_AddBuff(buff);
		}

		public void RemoveBuffs(Actor target, Type buffClass)
		{
			if (!_buffs.ContainsKey(target)) return;

			_RemoveBuffsIf(target, buff => buff.GetType() == buffClass);
		}

		public void RemoveBuffs(Actor target, int powerSNO)
		{
			if (!_buffs.ContainsKey(target)) return;

			_RemoveBuffsIf(target, buff => buff.PowerSNO == powerSNO);
		}

		public void RemoveBuff(Actor target, Buff buff)
		{
			if (!_buffs.ContainsKey(target)) return;

			_RemoveBuffsIf(target, Buff => Buff == buff);
		}

		public void RemoveAllBuffs(Actor target, bool removeCooldowns = true)
		{
			if (!_buffs.ContainsKey(target)) return;

			_RemoveBuffsIf(target, buff => (removeCooldowns ? true : buff.PowerSNO != 30176));
		}

		public T GetFirstBuff<T>(Actor target) where T : Buff
		{
			if (!_buffs.ContainsKey(target)) return null;

			Buff buff = _buffs[target].FirstOrDefault(b => b != null && b.GetType() == typeof(T));
			if (buff != null)
				return (T)buff;
			else
				return null;
		}

		public List<T> GetBuffs<T>(Actor target) where T : Buff
		{
			if (!_buffs.ContainsKey(target)) return new List<T>();

			List<Buff> buffs = _buffs[target].Where(b => b != null && b.GetType() == typeof(T)).ToList();
			if (buffs != null)
				return buffs.Cast<T>().ToList();
			else
				return new List<T>();
		}

		public Dictionary<Buff, int> GetAllBuffs(Actor target)
		{
			var buffs = new Dictionary<Buff, int>();
			if (!_buffs.ContainsKey(target)) return buffs;
			foreach (var buff in _buffs[target].Where(b => b != null))
			{
				buffs.Add(buff, (buff is PowerBuff ? (buff as PowerBuff).StackCount : 1));
			}
			return buffs;
		}

		public bool HasBuff<T>(Actor target) where T : Buff
		{
			return GetFirstBuff<T>(target) != null;
		}

		public void SendTargetPayload(Actor target, Payloads.Payload payload)
		{
			if (_buffs.ContainsKey(target))
			{
				List<Buff> buffs = _buffs[target];
				int buffCount = buffs.Count;
				for (int i = 0; i < buffCount; ++i)
				{
					if (buffs[i] != null)
						try
						{
							var buff = buffs[i];
							var hit = payload as Payloads.HitPayload;
							var firstStep = hit?.BeginBuffTrace() ?? -1;
							buff.OnPayload(payload);
							hit?.EndBuffTrace(buff, firstStep);
						}
						catch { }
				}
			}
		}

		private bool _AddBuff(Buff buff)
		{

			if (_buffs.ContainsKey(buff.Target))
			{
				Type buffType = buff.GetType();
				Buff existingBuff = _buffs[buff.Target].FirstOrDefault(b => b != null && b.GetType() == buffType);
				if (existingBuff != null)
				{
					if (existingBuff.Stack(buff))
						return true;
				}

				_buffs[buff.Target].Add(buff);
				if (buff.Apply())
				{
					return true;
				}
				else
				{
					_buffs[buff.Target].Remove(buff);
					return false;
				}
			}
			else
			{
				var keyBuffs = new List<Buff>();
				keyBuffs.Add(buff);
				_buffs[buff.Target] = keyBuffs;
				if (buff.Apply())
				{
					return true;
				}
				else
				{
					_buffs.Remove(buff.Target);
					return false;
				}
			}
		}

		private void _RemoveBuffsIf(Actor target, Func<Buff, bool> pred)
		{
			if (target == null) return;
			List<Buff> buffs = _buffs[target];
			int buffCount = buffs.Count;
			for (int i = 0; i < buffCount; ++i)
			{
				if (buffs[i] != null)
				{
					if (pred(buffs[i]))
					{
						if (buffs[i] != null)
						{
							buffs[i].Remove();
							buffs[i] = null;
						}
					}
				}
			}
		}
	}
}
