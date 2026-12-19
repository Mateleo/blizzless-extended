using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	/// <summary>
	/// A Set Dungeon's primary objective, followed for the player whose dungeon it is (#185). The run passes on what
	/// happens in the dungeon; how often it must happen (Needed) is the objective's quest counter. Where the server does
	/// not give a set its six-piece power, the objective asks for the casts and hits that power rewards.
	/// </summary>
	public abstract class SetDungeonGoal
	{
		internal SetDungeonRun Run;
		internal int Number;
		internal int Needed = 1;

		public int Done { get; private set; }
		public bool Failed { get; private set; }
		public bool Complete { get; private set; }
		public bool Open => !Failed && !Complete;

		/// <summary>Something that must not happen: it stands until the dungeon is over, and is met if it never did.</summary>
		public virtual bool UntilTheEnd => false;

		/// <summary>The quest's counter is what must not be reached.</summary>
		public virtual bool CountsToFailure => false;

		public Player Owner => Run.Owner;
		protected int Now => Run.Now;
		protected static int Ticks(float seconds) => (int)(seconds * 60);

		/// <summary>One more towards the objective; <paramref name="shown"/> fills in the dungeon's own message about it.</summary>
		protected void Add(int amount = 1, int? shown = null)
		{
			if (!Open || amount <= 0) return;
			Done = Math.Min(Done + amount, Needed);
			Run.GoalAdvanced(this, shown);
			if (Done >= Needed && !UntilTheEnd) Finish();
		}

		internal void Finish()
		{
			if (!Open) return;
			Complete = true;
			Run.GoalClosed(this, null);
		}

		internal void Fail(int? shown = null)
		{
			if (!Open) return;
			Failed = true;
			Run.GoalClosed(this, shown);
		}

		// What the owner does, or their minions do for them
		public virtual void OnCast(int power) { }
		/// <summary>A power of theirs reached an enemy, by hitting it (<paramref name="hit"/>) or with an effect.</summary>
		public virtual void OnReach(Monster target, int power, HitPayload hit) { }
		public virtual void OnKill(Monster target, PowerContext context) { }
		public virtual void OnSpend(float resource) { }
		public virtual void OnLife(float change) { }
		public virtual void OnMinionHit() { }
		public virtual void OnReflect() { }
		public virtual void OnRevive() { }
		public virtual void OnChest() { }
		/// <summary>They are hit themselves.</summary>
		public virtual void OnHurt(Actor source, HitPayload hit) { }
		/// <summary>Any elite died, whoever killed it.</summary>
		public virtual void OnEliteDeath(Monster elite, bool byOwner) { }
		/// <summary>Ten times a second.</summary>
		public virtual void OnTick() { }

		// Conditions

		/// <summary>The owner has the effect of one of their skills on them (not just its cooldown).</summary>
		public bool Has(int power) => Afflicts(Owner, power);

		public bool Afflicts(Actor actor, int power) =>
			actor.World != null && actor.World.BuffManager.GetAllBuffs(actor).Keys.Any(b => b.PowerSNO == power && b is not (CooldownBuff or CooldownChargesBuff));

		/// <summary>The power reached the enemy in the last <paramref name="seconds"/>.</summary>
		public bool Affected(Monster target, int power, float seconds) => Run.LastReached(target, power) is { } tick && Now - tick <= Ticks(seconds);

		/// <summary>How many of Tal Rasha's elements (arcane, cold, fire, lightning) the owner hit with in the last <paramref name="seconds"/>.</summary>
		public int Elements(float seconds) => Run.LastElements.Count(e => Now - e.Value <= Ticks(seconds) &&
			e.Key is DamageType.HitEffectType.Arcane or DamageType.HitEffectType.Cold or DamageType.HitEffectType.Fire or DamageType.HitEffectType.Lightning);

		public IEnumerable<Monster> EnemiesWithin(float radius) =>
			Run.Alive.Where(m => m.World == Owner.World && PowerMath.Distance2D(m.Position, Owner.Position) <= radius + m.ActorData.Cylinder.Ax2);
	}

	/// <summary>Kill a number of enemies under a condition.</summary>
	internal sealed class KillsWhile : SetDungeonGoal
	{
		private readonly Func<SetDungeonGoal, Monster, bool> _when;
		public KillsWhile(Func<SetDungeonGoal, Monster, bool> when) => _when = when;
		public override void OnKill(Monster target, PowerContext context)
		{
			if (_when(this, target)) Add();
		}
	}

	/// <summary>Kill the elites under a condition; out of reach once too many have died another way.</summary>
	internal sealed class EliteKills : SetDungeonGoal
	{
		private readonly Func<SetDungeonGoal, Monster, bool> _when;
		public EliteKills(Func<SetDungeonGoal, Monster, bool> when) => _when = when;
		public override void OnEliteDeath(Monster elite, bool byOwner)
		{
			if (byOwner && _when(this, elite)) Add();
			if (Done + Run.ElitesAlive < Needed) Fail();
		}
	}

	/// <summary>Reach (or kill) a number of different enemies with one cast, within a time of it.</summary>
	internal sealed class Catch : SetDungeonGoal
	{
		private readonly int _enemies, _window;
		private readonly bool _kills;
		private readonly int[] _powers;

		private sealed class Haul
		{
			public int Since;
			public bool Counted;
			public readonly Dictionary<uint, int> Enemies = new();
		}

		/// <summary>One for each cast; what a hit belongs to is its context, an effect belongs to the casts still at work.</summary>
		private readonly Dictionary<object, Haul> _hauls = new();

		/// <summary>Any such enemies within the time count, not only those of one cast.</summary>
		public bool Rolling;

		public Catch(int enemies, float seconds, bool kills, params int[] powers)
		{
			_enemies = enemies;
			_window = Ticks(seconds);
			_kills = kills;
			_powers = powers;
		}

		public override void OnCast(int power)
		{
			if (!Rolling && _powers.Contains(power)) HaulOf(new object());
		}

		public override void OnReach(Monster target, int power, HitPayload hit)
		{
			if (!_kills && _powers.Contains(power)) Caught(target, hit?.Context);
		}

		public override void OnKill(Monster target, PowerContext context)
		{
			if (_kills && (_powers.Contains(context?.PowerSNO ?? -1) || _powers.Any(p => Afflicts(target, p) || Affected(target, p, 1)))) Caught(target, null);
		}

		private Haul HaulOf(object cast)
		{
			foreach (var old in _hauls.Where(h => h.Key != (object)this && Now - h.Value.Since > _window).Select(h => h.Key).ToArray()) _hauls.Remove(old);
			return _hauls.TryGetValue(cast, out var haul) ? haul : _hauls[cast] = new Haul { Since = Now };
		}

		private void Caught(Monster target, PowerContext cast)
		{
			if (Rolling)
			{
				var all = HaulOf(this);
				foreach (var old in all.Enemies.Where(c => Now - c.Value > _window).Select(c => c.Key).ToArray()) all.Enemies.Remove(old);
				if (Into(all, target)) _hauls.Clear();
			}
			else if (cast != null) Into(HaulOf(cast), target);
			else
				foreach (var haul in _hauls.Values.Where(h => Now - h.Since <= _window).ToArray()) Into(haul, target);
		}

		private bool Into(Haul haul, Monster target)
		{
			if (haul.Counted) return false;
			haul.Enemies[target.GlobalID] = Now;
			if (haul.Enemies.Count < _enemies) return false;
			haul.Counted = true;
			Add(shown: _enemies);
			return true;
		}
	}

	/// <summary>Use a skill with a number of enemies around.</summary>
	internal sealed class CastAmong : SetDungeonGoal
	{
		private readonly int _enemies, _power;
		private readonly float _radius;
		public CastAmong(int enemies, float radius, int power) => (_enemies, _radius, _power) = (enemies, radius, power);
		public override void OnCast(int power)
		{
			if (power != _power) return;
			var around = EnemiesWithin(_radius).Count();
			if (around >= _enemies) Add(shown: around);
		}
	}

	/// <summary>Use a skill a number of times in a short time.</summary>
	internal sealed class CastFast : SetDungeonGoal
	{
		private readonly int _times, _window, _power;
		private readonly Queue<int> _casts = new();
		public CastFast(int times, float seconds, int power) => (_times, _window, _power) = (times, Ticks(seconds), power);
		public override void OnCast(int power)
		{
			if (power != _power) return;
			_casts.Enqueue(Now);
			while (Now - _casts.Peek() > _window) _casts.Dequeue();
			if (_casts.Count < _times) return;
			_casts.Clear();
			Add(shown: _times);
		}
	}

	/// <summary>Reach enemies with a skill: every hit, or every different enemy.</summary>
	internal sealed class Hits : SetDungeonGoal
	{
		private readonly bool _different;
		private readonly int[] _powers;
		private readonly HashSet<uint> _reached = new();
		public Hits(bool different, params int[] powers) => (_different, _powers) = (different, powers);
		public override void OnReach(Monster target, int power, HitPayload hit)
		{
			if (!_powers.Contains(power)) return;
			if (_different ? _reached.Add(target.GlobalID) : hit != null) Add();
		}
	}

	/// <summary>Hit a different enemy with each shot, a number of times in a row.</summary>
	internal sealed class HitChain : SetDungeonGoal
	{
		private readonly int _length, _power;
		private readonly HashSet<uint> _chain = new();
		private bool _shot;
		public HitChain(int length, int power) => (_length, _power) = (length, power);
		public override void OnCast(int power)
		{
			if (power == _power) _shot = true;
		}
		public override void OnReach(Monster target, int power, HitPayload hit)
		{
			// Only the first enemy of a shot takes the bonus damage.
			if (hit == null || power != _power || !_shot) return;
			_shot = false;
			if (!_chain.Add(target.GlobalID))
			{
				_chain.Clear();
				_chain.Add(target.GlobalID);
			}
			if (_chain.Count < _length) return;
			_chain.Clear();
			Add(shown: _length);
		}
	}

	/// <summary>Use the skills in this order on every elite, within a time.</summary>
	internal sealed class PowerCombo : SetDungeonGoal
	{
		private readonly int _window;
		private readonly int[] _powers;
		private readonly HashSet<uint> _done = new();
		public PowerCombo(float seconds, params int[] powers) => (_window, _powers) = (Ticks(seconds), powers);
		public override void OnReach(Monster target, int power, HitPayload hit)
		{
			if (power != _powers[^1] || !SetDungeonRun.IsElite(target) || _done.Contains(target.GlobalID)) return;
			var ticks = _powers.Select(p => Run.LastReached(target, p) ?? -1).ToArray();
			if (ticks.Any(t => t < 0) || ticks[^1] - ticks[0] >= _window || ticks.Zip(ticks.Skip(1)).Any(t => t.First > t.Second)) return;
			_done.Add(target.GlobalID);
			Add();
		}
		public override void OnEliteDeath(Monster elite, bool byOwner)
		{
			if (!_done.Contains(elite.GlobalID)) Fail();
		}
	}

	/// <summary>Freeze and kill an enemy every 10 seconds for a minute; a gap starts the minute again.</summary>
	internal sealed class FreezeChain : SetDungeonGoal
	{
		/// <summary>The minute, in seconds.</summary>
		internal static int Length = 60;
		private int _first = -1, _last;
		public override void OnKill(Monster target, PowerContext context)
		{
			if (!target.Attributes[GameAttributes.Frozen] && !target.Attributes[GameAttributes.Stunned]) return;
			if (_first < 0) _first = Now;
			_last = Now;
			if (Now - _first >= Ticks(Length)) Add(Needed);
		}
		public override void OnTick()
		{
			if (_first < 0) return;
			if (Now - _last > Ticks(10)) _first = -1;
			else if (Now - _first >= Ticks(Length)) Add(Needed);
		}
	}

	/// <summary>Gather charges by hitting with one skill, and hit with another when they are full (Raekor's six pieces).</summary>
	internal sealed class ChargedSpender : SetDungeonGoal
	{
		private readonly int _full, _charger;
		private readonly int[] _spenders;
		private int _charges, _loaded = -1;
		public ChargedSpender(int full, int charger, int[] spenders) => (_full, _charger, _spenders) = (full, charger, spenders);
		public override void OnCast(int power)
		{
			if (!_spenders.Contains(power)) return;
			_loaded = _charges >= _full ? power : -1;
			_charges = 0;
		}
		public override void OnReach(Monster target, int power, HitPayload hit)
		{
			if (hit == null) return;
			if (power == _charger) _charges++;
			else if (power == _loaded)
			{
				_loaded = -1;
				Add();
			}
		}
	}

	/// <summary>Consuming corpses empowers the next Bone Spear, whose hits count (Pestilence's six pieces).</summary>
	internal sealed class EmpoweredSpears : SetDungeonGoal
	{
		private readonly int _spear;
		private readonly int[] _corpseSkills;
		private bool _charged, _flying;
		public EmpoweredSpears(int spear, params int[] corpseSkills) => (_spear, _corpseSkills) = (spear, corpseSkills);
		public override void OnCast(int power)
		{
			if (_corpseSkills.Contains(power)) _charged = true;
			else if (power == _spear) (_flying, _charged) = (_charged, false);
		}
		public override void OnReach(Monster target, int power, HitPayload hit)
		{
			if (hit != null && _flying && power == _spear) Add();
		}
	}

	/// <summary>Spend an amount of the primary resource in a short time.</summary>
	internal sealed class SpendFast : SetDungeonGoal
	{
		private readonly float _amount;
		private readonly int _window;
		private readonly List<(int Tick, float Amount)> _spent = new();
		public SpendFast(float amount, float seconds) => (_amount, _window) = (amount, Ticks(seconds));
		public override void OnSpend(float resource)
		{
			_spent.Add((Now, resource));
			_spent.RemoveAll(s => Now - s.Tick > _window);
			var total = _spent.Sum(s => s.Amount);
			if (total < _amount) return;
			_spent.Clear();
			Add(shown: (int)total);
		}
	}

	/// <summary>Set enemies alight, or kill them, within a time.</summary>
	internal sealed class Ignite : SetDungeonGoal
	{
		private readonly int _enemies, _window;
		private readonly Dictionary<uint, int> _burning = new();
		public Ignite(int enemies, float seconds) => (_enemies, _window) = (enemies, Ticks(seconds));
		public override void OnReach(Monster target, int power, HitPayload hit)
		{
			if (hit?.DominantDamageType == DamageType.Fire) Burn(target);
		}
		public override void OnKill(Monster target, PowerContext context) => Burn(target);
		private void Burn(Monster target)
		{
			foreach (var old in _burning.Where(b => Now - b.Value > _window).Select(b => b.Key).ToArray()) _burning.Remove(old);
			_burning.TryAdd(target.GlobalID, Now);
			if (_burning.Count < _enemies) return;
			_burning.Clear();
			Add(shown: _enemies);
		}
	}

	/// <summary>Gather stacks in one Archon form: one for each hit.</summary>
	internal sealed class ArchonStacks : SetDungeonGoal
	{
		private readonly int _stacks, _archon;
		private int _hits;
		private bool _counted;
		public ArchonStacks(int stacks, int archon) => (_stacks, _archon) = (stacks, archon);
		public override void OnReach(Monster target, int power, HitPayload hit)
		{
			if (hit == null || _counted || !Has(_archon) || ++_hits < _stacks) return;
			_counted = true;
			Add(shown: _stacks);
		}
		public override void OnTick()
		{
			if (Has(_archon)) return;
			_hits = 0;
			_counted = false;
		}
	}

	/// <summary>Spend or regain life, counted in percent of it.</summary>
	internal sealed class LifeMoved : SetDungeonGoal
	{
		private readonly bool _healed;
		private float _percent;
		public LifeMoved(bool healed) => _healed = healed;
		public override void OnLife(float change)
		{
			if (change > 0 != _healed) return;
			_percent += Math.Abs(change) * 100f / Math.Max(1f, Owner.Attributes[GameAttributes.Hitpoints_Max_Total]);
			var whole = (int)_percent;
			_percent -= whole;
			Add(whole);
		}
	}

	internal sealed class MinionHits : SetDungeonGoal
	{
		public override void OnMinionHit() => Add();
	}

	internal sealed class Reflected : SetDungeonGoal
	{
		public override void OnReflect() => Add();
	}

	internal sealed class Revived : SetDungeonGoal
	{
		public override void OnRevive() => Add();
	}

	/// <summary>Take hits from these monsters.</summary>
	internal sealed class HurtBy : SetDungeonGoal
	{
		private readonly ActorSno[] _monsters;
		public HurtBy(params ActorSno[] monsters) => _monsters = monsters;
		public override void OnHurt(Actor source, HitPayload hit)
		{
			if (source != null && _monsters.Contains(source.SNO)) Add();
		}
	}

	/// <summary>Open the chest at the end of the dungeon in time.</summary>
	internal sealed class ReachChest : SetDungeonGoal
	{
		private readonly int _limit;
		public ReachChest(float seconds) => _limit = Ticks(seconds);
		public override void OnChest() => Add(Needed);
		public override void OnTick()
		{
			if (Now - Run.StartTick > _limit) Fail();
		}
	}

	/// <summary>Never be hit in some way.</summary>
	internal sealed class Unhurt : SetDungeonGoal
	{
		private readonly Func<Actor, HitPayload, bool> _bad;
		public Unhurt(Func<Actor, HitPayload, bool> bad) => _bad = bad;
		public override bool UntilTheEnd => true;
		public override void OnHurt(Actor source, HitPayload hit)
		{
			if (_bad(source, hit)) Fail();
		}
	}

	/// <summary>Take less damage than the quest's counter, in portions of <see cref="_unit"/>.</summary>
	internal sealed class DamageCap : SetDungeonGoal
	{
		private readonly int _unit;
		private float _taken;
		public DamageCap(int unit) => _unit = unit;
		public override bool UntilTheEnd => true;
		public override bool CountsToFailure => true;
		public override void OnHurt(Actor source, HitPayload hit)
		{
			_taken += hit.TotalDamage;
			var portions = (int)(_taken / _unit);
			_taken -= portions * _unit;
			Add(portions);
			if (Done >= Needed) Fail();
		}
	}

	/// <summary>Keep a condition for the whole dungeon.</summary>
	internal sealed class Unbroken : SetDungeonGoal
	{
		private readonly Func<SetDungeonGoal, bool> _holds;
		/// <summary>Seconds after the start before it must hold.</summary>
		public float Grace;
		public Unbroken(Func<SetDungeonGoal, bool> holds) => _holds = holds;
		public override bool UntilTheEnd => true;
		public override void OnTick()
		{
			if (Now - Run.StartTick > Ticks(Grace) && !_holds(this))
				Fail((int)(100 * Owner.Attributes[GameAttributes.Resource_Cur, Owner.SecondaryResourceID] /
				           Math.Max(1f, Owner.Attributes[GameAttributes.Resource_Max_Total, Owner.SecondaryResourceID])));
		}
	}
}
