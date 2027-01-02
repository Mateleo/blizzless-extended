using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DiIiS_NA.Core.MPQ;
using SkillKit = DiIiS_NA.Core.MPQ.FileFormats.SkillKit;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using GameBalance = DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using HitEffect = DiIiS_NA.GameServer.GSSystem.PowerSystem.DamageType.HitEffectType;
using Resource = DiIiS_NA.Core.MPQ.FileFormats.GameBalance.HeroTable.Resource;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.REST
{
	// The pilot API's actions (test stacks only, [REST] PilotDebug): agents act through the server and read the
	// outcome from PilotTrace, while the real client only shows it. Game state changes run as tick actions, inside the
	// game's update lock; what the client would send (skills, clicks, casts) goes through Game.Route like a packet.
	public static class PilotActions
	{
		public const string Verbs = "state actors tp spawn attr gear skill interact waypoint cast anim events";
		const int TickTimeoutMs = 5000;
		const float InteractRange = 15f;
		static readonly ConcurrentDictionary<int, CastJob> Jobs = new();
		static int _jobIds;

		public sealed class Failure(string error, string hint) : Exception(error)
		{
			public string Hint { get; } = hint;
		}

		public static string Handle(string verb, IReadOnlyDictionary<string, string> q)
		{
			try
			{
				if (verb == "events") return Json(Events(q));
				var (player, game) = Hero(q);
				return Json(verb switch
				{
					"actors" => OnTick(game, () => Actors(player, q)),
					"tp" => Teleport(player, game, q),
					"spawn" => Spawn(player, game, q),
					"attr" => Attr(player, game, q),
					"gear" => Gear(player, game, q),
					"skill" => Skill(player, game, q),
					"interact" => Interact(player, game, q),
					"waypoint" => Waypoint(player, game, q),
					"cast" => Cast(player, game, q),
					"anim" => Anim(player, game, q),
					_ => throw new Failure($"unknown verb '{verb}'", "verbs: " + Verbs),
				});
			}
			catch (Failure f)
			{
				return Json(new Dictionary<string, object> { ["ok"] = false, ["error"] = f.Message, ["hint"] = f.Hint });
			}
			catch (Exception e)
			{
				return Json(new Dictionary<string, object> { ["ok"] = false, ["error"] = $"{e.GetType().Name}: {e.Message}", ["hint"] = "server-side bug: see the server log" });
			}
		}

		public static string Json(object value) => JsonSerializer.Serialize(value);

		static Dictionary<string, object> Ok(Dictionary<string, object> d = null)
		{
			d ??= new();
			d["ok"] = true;
			return d;
		}

		// ---------------------------------------------------------------- lookups

		public static (Player, Game) Hero(IReadOnlyDictionary<string, string> q)
		{
			q.TryGetValue("name", out var name);
			var heroes = GameManager.Games.Values.ToArray().SelectMany(g => g.Players.Values.ToArray().Select(p => (p, g))).ToArray();
			foreach (var (p, g) in heroes)
				if (string.Equals(p.Toon?.Name, name, StringComparison.OrdinalIgnoreCase) && p.World != null)
					return (p, g);
			throw new Failure($"no hero '{name}' in a game",
				heroes.Length == 0 ? "no hero is in a game: log a client in and press Start Game" : "heroes in game: " + string.Join(", ", heroes.Select(h => h.p.Toon?.Name)));
		}

		static string Get(IReadOnlyDictionary<string, string> q, string key, string fallback = null) =>
			q.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : fallback;

		static float Num(IReadOnlyDictionary<string, string> q, string key, float fallback)
		{
			var v = Get(q, key);
			if (v == null) return fallback;
			return float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)
				? f : throw new Failure($"{key}={v} is not a number", $"give {key} as a number, e.g. {key}={fallback.ToString(CultureInfo.InvariantCulture)}");
		}

		static string Suggest(IEnumerable<string> names, string wanted)
		{
			var w = wanted.Trim('_').ToLowerInvariant();
			var hits = names.Where(n => n.ToLowerInvariant().Contains(w)).Take(8).ToList();
			if (hits.Count == 0 && w.Length >= 3) hits = names.Where(n => n.ToLowerInvariant().Contains(w[..3])).Take(8).ToList();
			return hits.Count > 0 ? "did you mean: " + string.Join(", ", hits) : "no similar names";
		}

		static TEnum EnumArg<TEnum>(string value, string what) where TEnum : struct, Enum
		{
			if (int.TryParse(value, out var n) && Enum.IsDefined(typeof(TEnum), n)) return (TEnum)(object)n;
			if (Enum.TryParse<TEnum>(value, true, out var e) || Enum.TryParse("_" + value, true, out e)) return e;
			throw new Failure($"unknown {what} '{value}'", Suggest(Enum.GetNames<TEnum>(), value));
		}

		public static int PowerArg(string value)
		{
			if (int.TryParse(value, out var n)) return n;
			var found = PowerLoader.ByName[value].ToList();
			if (found.Count > 0) return found.Min();
			throw new Failure($"unknown power '{value}'", Suggest(PowerLoader.ByName.Select(g => g.Key).OrderBy(k => k), value));
		}

		static Actor ActorArg(Player player, IReadOnlyDictionary<string, string> q, string key = "actor")
		{
			var v = Get(q, key) ?? throw new Failure($"missing {key}=<id>", "find ids with actors (find=<sno part>)");
			if (!uint.TryParse(v, out var id)) throw new Failure($"{key}={v} is not an actor id", "ids are the numbers actors returns");
			if (player.World.GetActorByGlobalId(id) is { } a) return a;
			var elsewhere = player.World.Game.Worlds.FirstOrDefault(w => w.GetActorByGlobalId(id) != null);
			throw new Failure($"actor {id} is not in {player.World.SNO}",
				elsewhere != null ? $"it is in {elsewhere.SNO}: tp world={elsewhere.SNO} first" : "it is gone (dead or despawned): list actors again");
		}

		// Runs f inside the game loop (under its update lock) and returns its result.
		static T OnTick<T>(Game game, Func<T> f)
		{
			var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
			game.EnqueueTickAction(() =>
			{
				try { done.SetResult(f()); }
				catch (Exception e) { done.SetException(e); }
			});
			try
			{
				if (!done.Task.Wait(TickTimeoutMs))
					throw new Failure("the game did not run the action within 5 s", "is the game paused (menu open) or still loading? check state");
			}
			catch (AggregateException e) when (e.InnerException != null)
			{
				throw e.InnerException;
			}
			return done.Task.Result;
		}

		static double R(float v) => float.IsFinite(v) ? Math.Round(v, 2) : 0;
		static Dictionary<string, object> Pos(Vector3D p) => new() { ["x"] = R(p.X), ["y"] = R(p.Y), ["z"] = R(p.Z) };

		// ---------------------------------------------------------------- actors

		public static List<string> Immunities(Actor a)
		{
			var list = new List<string>();
			if (a.Attributes[GameAttributes.Invulnerable]) list.Add("Invulnerable");
			if (a.Attributes[GameAttributes.Immunity]) list.Add("All");
			foreach (var e in Enum.GetValues<HitEffect>())
				if (a.Attributes[GameAttributes.Immunity, (int)e]) list.Add(e.ToString());
			return list;
		}

		static Door BlockingDoor(Actor a) => a is Portal portal
			? a.World.Actors.Values.OfType<Door>().FirstOrDefault(d => !d.isOpened && d.Hides(portal))
			: null;

		static Dictionary<string, object> Describe(Actor a, Player player)
		{
			var d = new Dictionary<string, object>
			{
				["id"] = a.GlobalID, ["sno"] = a.SNO.ToString(), ["type"] = a.GetType().Name,
				["x"] = R(a.Position.X), ["y"] = R(a.Position.Y), ["z"] = R(a.Position.Z),
				["d"] = R(PowerMath.Distance2D(a.Position, player.Position)),
				["visible"] = a.Visible, ["hidden"] = a.Hidden, ["revealed"] = a.IsRevealedToPlayer(player),
			};
			if (a is Monster)
			{
				d["hp"] = R(a.Attributes[GameAttributes.Hitpoints_Cur]);
				d["hp_max"] = R(a.Attributes[GameAttributes.Hitpoints_Max_Total]);
				d["dead"] = a.Dead;
				d["immune"] = Immunities(a);
			}
			if (a is Portal { Destination: { } to })
			{
				d["to"] = ((WorldSno)to.WorldSNO).ToString();
				d["la"] = to.DestLevelAreaSNO;
				d["tag"] = to.StartingPointActorTag;
				d["blocked_by"] = BlockingDoor(a)?.GlobalID;
			}
			if (a is Door door) d["open"] = door.isOpened;
			if (a is Gizmo) d["state"] = a.Attributes[GameAttributes.Gizmo_State];
			if (a is InteractiveNPC)
			{
				d["icon"] = a.Attributes[GameAttributes.Conversation_Icon, player.PlayerIndex];
				d["interactive"] = a.Attributes[GameAttributes.NPC_Has_Interact_Options, player.PlayerIndex];
				d["topics"] = string.Join(" ", ((InteractiveNPC)a).Topics.Select(t => t.ConversationSNO).Order());
			}
			return d;
		}

		static Dictionary<string, object> Actors(Player player, IReadOnlyDictionary<string, string> q)
		{
			var find = Get(q, "find")?.Split(',', StringSplitOptions.RemoveEmptyEntries);
			var radius = Num(q, "r", 60f);
			var list = player.World.Actors.Values.ToArray()
				.Where(a => a != player && (find != null
					? find.Any(f => a.SNO.ToString().Contains(f, StringComparison.OrdinalIgnoreCase))
					: PowerMath.Distance2D(a.Position, player.Position) <= radius && a is not Projectile))
				.OrderBy(a => PowerMath.Distance2D(a.Position, player.Position)).Take(100)
				.Select(a => Describe(a, player)).ToList();
			return Ok(new() { ["world"] = player.World.SNO.ToString(), ["hero"] = Pos(player.Position), ["actors"] = list });
		}

		// ---------------------------------------------------------------- tp

		static Dictionary<string, object> Teleport(Player player, Game game, IReadOnlyDictionary<string, string> q)
		{
			if (Get(q, "actor") != null)
			{
				var dist = Num(q, "dist", 6f);
				return OnTick(game, () =>
				{
					var a = ActorArg(player, q);
					var away = PowerMath.Distance2D(a.Position, player.Position) < 0.5f ? new Vector3D(a.Position.X + 1, a.Position.Y, a.Position.Z) : player.Position;
					var spot = PowerMath.TranslateDirection2D(a.Position, away, a.Position, dist);
					spot.Z = a.Position.Z;
					player.ArriveAt(player.World, player.World.NearestWalkable(spot.X, spot.Y, 0f, 15f) ?? spot);
					Arrive(player);
					return Ok(new() { ["world"] = player.World.SNO.ToString(), ["at"] = Pos(player.Position), ["d"] = R(PowerMath.Distance2D(a.Position, player.Position)) });
				});
			}
			WorldSno? named = Get(q, "world") is { } w ? EnumArg<WorldSno>(w, "world") : null;
			float? x = Get(q, "x") != null ? Num(q, "x", 0) : null, y = Get(q, "y") != null ? Num(q, "y", 0) : null;
			return OnTick(game, () =>
			{
				var sno = named ?? player.World.SNO;
				if (sno == player.World.SNO && (x == null || y == null))
					throw new Failure("tp needs world=<name>, x= and y=, or actor=<id>", "e.g. tp world=x1_westmarch_overlook_d, or tp x=100 y=200");
				Dictionary<string, object> result = null;
				var from = player.World;
				game.RunWithWorld(sno, world =>
				{
					if (world == null || !game.Players.Values.Contains(player)) return;
					var start = world.StartingPoints.FirstOrDefault()?.Position ?? player.Position;
					var spot = x != null && y != null ? world.NearestWalkable(x.Value, y.Value, 0f, 40f) ?? new Vector3D(x.Value, y.Value, start.Z) : start;
					player.ArriveAt(world, spot);
					result = Ok(new() { ["world"] = world.SNO.ToString(), ["at"] = Pos(player.Position) });
				});
				// Another world, generated now or later: the client loads it before the hero can act.
				if (result != null && player.World == from)
				{
					Arrive(player);
					return result;
				}
				return Ok(new() { ["pending"] = true, ["world"] = sno.ToString(),
					["hint"] = "the client is loading the world: the hero can act after its loaded event (events kind=loaded wait=10)" });
			});
		}

		// What a walk to that spot would have triggered.
		static void Arrive(Player player)
		{
			player.RunWorldArrivalActions();
			foreach (var actor in player.GetActorsInRange())
				actor.OnPlayerApproaching(player);
		}

		// ---------------------------------------------------------------- spawn

		static Dictionary<string, object> Spawn(Player player, Game game, IReadOnlyDictionary<string, string> q)
		{
			var sno = EnumArg<ActorSno>(Get(q, "sno") ?? throw new Failure("missing sno=<actor name or number>", "e.g. spawn sno=_zombie_a dist=8"), "actor sno");
			var count = (int)Math.Clamp(Num(q, "count", 1), 1, 20);
			var dist = Num(q, "dist", 10f);
			var angle = Num(q, "angle", 0f);
			var hp = Num(q, "hp", 0f);
			var level = (int)Num(q, "level", 0f);
			var immune = Get(q, "immune") == "1";
			return OnTick(game, () =>
			{
				var spawned = new List<Dictionary<string, object>>();
				for (var i = 0; i < count; i++)
				{
					var rad = (angle + 25f * i) * MathF.PI / 180f;
					var x = player.Position.X + dist * MathF.Cos(rad);
					var y = player.Position.Y + dist * MathF.Sin(rad);
					var spot = player.World.NearestWalkable(x, y, 0f, 15f) ?? new Vector3D(x, y, player.Position.Z);
					var actor = player.World.SpawnMonster(sno, spot);
					if (actor == null) throw new Failure($"{sno} could not be spawned", "pick a monster actor (spawn sno=_zombie_a)");
					if (!immune)
					{
						actor.Attributes[GameAttributes.Invulnerable] = false;
						actor.Attributes[GameAttributes.Immunity] = false;
						foreach (var e in Enum.GetValues<HitEffect>()) actor.Attributes[GameAttributes.Immunity, (int)e] = false;
					}
					if (level > 0) actor.Attributes[GameAttributes.Level] = level;
					if (hp > 0)
					{
						actor.Attributes[GameAttributes.Hitpoints_Max] = hp;
						actor.Attributes[GameAttributes.Hitpoints_Cur] = actor.Attributes[GameAttributes.Hitpoints_Max_Total];
					}
					actor.Attributes.BroadcastChangedIfRevealed();
					spawned.Add(Describe(actor, player));
				}
				return Ok(new() { ["spawned"] = spawned });
			});
		}

		// ---------------------------------------------------------------- animations

		// Lists an actor's animation set, or plays one of its animations so a screenshot can name it.
		static Dictionary<string, object> Anim(Player player, Game game, IReadOnlyDictionary<string, string> q)
		{
			var id = (int)Num(q, "sno", 0f);
			var permutation = (int)Num(q, "perm", 0f);
			return OnTick(game, () =>
			{
				var actor = ActorArg(player, q);
				if (id != 0) actor.PlayAnimation(5, (AnimationSno)id, permutation: permutation);
				return Ok(new() { ["animations"] = actor.AnimationSet?.Animations
					.ToDictionary(a => $"0x{a.Key:x}", a => $"{(int)a.Value} {a.Value}: {Permutations((int)a.Value)}") });
			});
		}

		static string Permutations(int anim) =>
			MPQStorage.Data.Assets[DiIiS_NA.GameServer.Core.Types.SNO.SNOGroup.Anim].TryGetValue(anim, out var asset) && asset.Data is DiIiS_NA.Core.MPQ.FileFormats.Anim data
				? string.Join(", ", data.Permutations.Select(p => p.PermutationName)) : "";

		// ---------------------------------------------------------------- attributes

		static (GameAttribute Attr, int? Key) AttrSpec(string spec)
		{
			var parts = spec.Split(':', 2);
			var field = typeof(GameAttributes).GetField(parts[0].Trim(), System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.IgnoreCase);
			if (field?.GetValue(null) is not GameAttribute attr)
				throw new Failure($"unknown attribute '{parts[0]}'", Suggest(typeof(GameAttributes).GetFields().Select(f => f.Name), parts[0]));
			if (parts.Length == 1) return (attr, null);
			var k = parts[1].Trim();
			if (int.TryParse(k, out var n)) return (attr, n);
			if (Enum.TryParse<Resource>(k, true, out var r)) return (attr, (int)r);
			if (Enum.TryParse<HitEffect>(k, true, out var h)) return (attr, (int)h);
			if (PowerLoader.ByName[k].Any()) return (attr, PowerLoader.ByName[k].Min());
			throw new Failure($"unknown attribute key '{k}'", "keys are numbers, resources (Discipline), elements (Fire) or power names");
		}

		static object ReadAttr(Actor a, GameAttribute attr, int? key) => attr switch
		{
			GameAttributeF f => R(a.Attributes[f, key]),
			GameAttributeI i => a.Attributes[i, key],
			GameAttributeB b => a.Attributes[b, key],
			_ => null,
		};

		static void WriteAttr(Actor a, GameAttribute attr, int? key, string value)
		{
			var v = value.Trim();
			switch (attr)
			{
				case GameAttributeB b: a.Attributes[b, key] = v is "1" or "true" or "True"; break;
				case GameAttributeI i: a.Attributes[i, key] = (int)float.Parse(v, CultureInfo.InvariantCulture); break;
				case GameAttributeF f: a.Attributes[f, key] = float.Parse(v, CultureInfo.InvariantCulture); break;
			}
		}

		public static Dictionary<string, object> HeroSnapshot(Player p)
		{
			var res = new Dictionary<string, object>();
			foreach (var r in new[] { p.PrimaryResourceID, p.SecondaryResourceID }.Where(r => r >= 0).Distinct())
				res[((Resource)r).ToString()] = new Dictionary<string, object>
				{
					["cur"] = R(p.Attributes[GameAttributes.Resource_Cur, r]), ["max"] = R(p.Attributes[GameAttributes.Resource_Max_Total, r]),
				};
			return new()
			{
				["level"] = p.Level, ["aps"] = R(p.Attributes[GameAttributes.Attacks_Per_Second_Total]),
				["hp"] = R(p.Attributes[GameAttributes.Hitpoints_Cur]), ["invulnerable"] = p.Attributes[GameAttributes.Invulnerable], ["dead"] = p.Dead,
				["resources"] = res,
				["skills"] = p.SkillSet.ActiveSkills.Select((s, i) => new Dictionary<string, object>
					{ ["slot"] = i, ["power"] = s.snoSkill, ["name"] = PowerLoader.NameOf(s.snoSkill), ["rune"] = s.snoRune }).ToList(),
			};
		}

		static Dictionary<string, object> Attr(Player player, Game game, IReadOnlyDictionary<string, string> q)
		{
			var gets = (Get(q, "get") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => (s, AttrSpec(s))).ToList();
			var sets = (Get(q, "set") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s =>
			{
				var kv = s.Split('=', 2);
				if (kv.Length != 2) throw new Failure($"set item '{s}' has no value", "set=Name[:key]=value, e.g. set=Invulnerable=1");
				return (Spec: AttrSpec(kv[0]), Value: kv[1]);
			}).ToList();
			var resources = (Get(q, "resource") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s =>
			{
				var kv = s.Split(new[] { '=', ':' }, 2);
				if (kv.Length != 2 || !Enum.TryParse<Resource>(kv[0], true, out var r))
					throw new Failure($"resource item '{s}' is not Name=value", "resource=Discipline=30 or resource=Hatred=max; names: " + string.Join(", ", Enum.GetNames<Resource>()));
				return (Res: (int)r, Value: kv[1]);
			}).ToList();
			var level = (int)Num(q, "level", 0f);
			var invulnerable = Get(q, "invulnerable");
			var revive = Get(q, "revive") is "1" or "true";
			return OnTick(game, () =>
			{
				Actor target = Get(q, "actor") != null ? ActorArg(player, q) : player;
				if (revive && player.Dead) player.Revive(player.Position);
				if (level > 0)
				{
					if (target is not Player hero) throw new Failure("level applies to heroes", "drop actor= to level the hero");
					LevelUp(hero, level);
				}
				foreach (var (spec, value) in sets) WriteAttr(target, spec.Attr, spec.Key, value);
				foreach (var (res, value) in resources)
					target.Attributes[GameAttributes.Resource_Cur, res] = value is "max" or "full"
						? target.Attributes[GameAttributes.Resource_Max_Total, res]
						: float.Parse(value, CultureInfo.InvariantCulture);
				if (invulnerable != null) SetInvulnerable(target, invulnerable is "1" or "true");
				target.Attributes.BroadcastChangedIfRevealed();
				var result = Ok(target is Player p ? HeroSnapshot(p) : Describe(target, player));
				if (gets.Count > 0) result["get"] = gets.ToDictionary(g => g.s, g => ReadAttr(target, g.Item2.Attr, g.Item2.Key));
				return result;
			});
		}

		// Runs under the game lock: every way out of the loop must be certain (UpdateExp ignores a dead hero).
		public static void LevelUp(Player hero, int level)
		{
			if (level > Program.MAX_LEVEL) throw new Failure($"level {level} is above {Program.MAX_LEVEL}", $"level={Program.MAX_LEVEL}");
			if (hero.Dead) throw new Failure("the hero is dead and gains no experience", "add revive=1");
			if (level < hero.Level) throw new Failure($"{hero.Toon.Name} is level {hero.Level} already", "levels only go up; pick another hero for a lower level");
			while (hero.Level < level)
			{
				var was = hero.Level;
				hero.UpdateExp(Math.Max(1, hero.ExperienceNext));
				if (hero.Level == was) throw new Failure($"the server stopped the level up at {was}", "see the server log");
			}
			hero.Toon.GameAccount.NotifyUpdate();
		}

		// Fixed, like !invulnerable: loading screens and resurrection reset the plain attribute.
		public static void SetInvulnerable(Actor actor, bool on)
		{
			if (on)
			{
				if (!actor.Attributes.FixedMap.Contains(FixedAttribute.Invulnerable))
					actor.Attributes.FixedMap.Add(FixedAttribute.Invulnerable, a => a[GameAttributes.Invulnerable] = true);
			}
			else
			{
				actor.Attributes.FixedMap.Remove(FixedAttribute.Invulnerable);
				actor.Attributes[GameAttributes.Invulnerable] = false;
			}
			actor.Attributes.BroadcastChangedIfRevealed();
		}

		// ---------------------------------------------------------------- gear

		// Main hand first: the off hand depends on it.
		static readonly EquipmentSlotId[] GearSlots =
		{
			EquipmentSlotId.Main_Hand, EquipmentSlotId.Off_Hand, EquipmentSlotId.Helm, EquipmentSlotId.Chest,
			EquipmentSlotId.Hands, EquipmentSlotId.Belt, EquipmentSlotId.Feet, EquipmentSlotId.Shoulders, EquipmentSlotId.Legs,
			EquipmentSlotId.Bracers, EquipmentSlotId.Ring_right, EquipmentSlotId.Ring_left, EquipmentSlotId.Neck,
		};

		static bool FitsSlot(GameBalance.ItemTypeTable type, EquipmentSlotId slot)
		{
			if (slot == EquipmentSlotId.Main_Hand && (!Item.IsWeapon(type) || Item.Is2H(type))) return false;
			if (slot == EquipmentSlotId.Off_Hand && Item.IsWeapon(type)) return false;
			return new[] { type.BodySlot1, type.BodySlot2, type.BodySlot3, type.BodySlot4 }.Any(s => (int)s == (int)slot);
		}

		// A class-appropriate item of the hero's level on every slot, as a player who loots on the way would wear. The
		// moves are the client's own; what a slot held before is destroyed, or the bag would fill up after a few calls.
		static Dictionary<string, object> Gear(Player player, Game game, IReadOnlyDictionary<string, string> q)
		{
			var quality = (int)Num(q, "quality", 6);
			if (quality is < 1 or > 8) throw new Failure("quality must be 1..8", "3..5 = magic, 6..8 = rare (default 6)");
			return OnTick(game, () =>
			{
				Busy(player);
				var worn = new Dictionary<string, object>();
				var missing = new List<string>();
				foreach (var slot in GearSlots)
				{
					if (GearFor(player, slot, quality) is not { } item)
					{
						missing.Add(slot.ToString());
						continue;
					}
					if (!MakeRoom(player, item) || !player.Inventory.PickUp(item))
					{
						item.Destroy();
						throw new Failure($"no room in the bag for {item.ItemDefinition.Name}", "only quest items are left in it");
					}
					var old = player.Inventory.GetEquippedItems().FirstOrDefault(i => i.EquipmentSlot == (int)slot);
					var move = GameMessage.Allocate<InventoryRequestMoveMessage>(Opcodes.InventoryRequestMoveMessage);
					move.ItemID = item.DynamicID(player);
					move.Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = (int)slot, Column = 0, Row = 0 };
					game.Route(player.InGameClient, move);
					if (!player.Inventory.GetEquippedItems().Contains(item))
					{
						player.Inventory.DestroyInventoryItem(item);
						missing.Add(slot.ToString());
						continue;
					}
					if (old != null) player.Inventory.DestroyInventoryItem(old);
					worn[slot.ToString()] = $"{item.ItemDefinition.Name} (item level {item.ItemDefinition.ItemLevel})";
				}
				var result = Ok(HeroSnapshot(player));
				result["worn"] = worn;
				result["missing"] = missing;
				result["damage"] = new[] { R(player.Attributes[GameAttributes.Damage_Weapon_Min_Total, 0]), R(player.Attributes[GameAttributes.Damage_Weapon_Max_Total, 0]) };
				return result;
			});
		}

		// Loot of a long run fills the bag. Gear goes first, the cheapest before the rest, and quest items never.
		static bool MakeRoom(Player player, Item item)
		{
			var loot = new Queue<Item>(player.Inventory.GetBackPackItems()
				.Where(i => !ItemGroup.IsSubType(i.ItemType, "Quest") && !ItemGroup.IsSubType(i.ItemType, "QuestUsable"))
				.OrderBy(i => Item.IsWeapon(i.ItemType) || Item.IsArmor(i.ItemType) || Item.IsAccessory(i.ItemType) ? 0 : 1)
				.ThenBy(i => i.Attributes[GameAttributes.Item_Quality_Level]).ThenBy(i => i.ItemDefinition.ItemLevel));
			while (!player.Inventory.HasInventorySpace(item))
			{
				if (!loot.TryDequeue(out var spare)) return false;
				player.Inventory.DestroyInventoryItem(spare);
			}
			return true;
		}

		static Item GearFor(Player player, EquipmentSlotId slot, int quality)
		{
			var types = ItemGenerator.AllowedItems.Values.Select(d => d.ItemTypesGBID).Distinct().Select(ItemGroup.FromHash)
				.Where(t => t != null && FitsSlot(t, slot) && ItemGenerator.IsUsableBy(t, player.Toon.Class)).ToList();
			// The generator picks up to three levels above the hero, so some rolls cannot be worn yet.
			for (var i = 0; i < 40 && types.Count > 0; i++)
			{
				var item = ItemGenerator.GenerateRandomEquip(player, player.Level, quality, type: types[Random.Shared.Next(types.Count)],
					ownerClass: player.Toon.Class, canBeUnidentified: false);
				if (item == null) continue;
				if (item.Attributes[GameAttributes.Requirement, 67] <= player.Level && player.Inventory.CheckItemSlots(item, (int)slot)) return item;
				item.Destroy();
			}
			return null;
		}

		// ---------------------------------------------------------------- client messages

		static Dictionary<string, object> Skill(Player player, Game game, IReadOnlyDictionary<string, string> q)
		{
			var slot = (int)Num(q, "slot", -1);
			if (slot == -1 && Get(q, "power") == null)
				return OnTick(game, () => { var d = Ok(HeroSnapshot(player)); d["kit"] = Kit(player); return d; });
			if (slot < 0 || slot >= player.SkillSet.ActiveSkills.Length) throw new Failure("slot must be 0..5", "0 = left click, 1 = right click, 2..5 = keys 1..4; no slot and no power reads the bar and the class skill kit");
			var power = PowerArg(Get(q, "power") ?? throw new Failure("missing power=<name or sno>", "e.g. skill slot=0 power=EvasiveFire rune=-1"));
			var rune = (int)Num(q, "rune", -1);
			if (rune is < -1 or > 4) throw new Failure("rune must be -1..4", "-1 = no rune, 0..4 = runes a..e");
			return OnTick(game, () =>
			{
				game.Route(player.InGameClient, AssignSkill(power, rune, slot));
				var now = player.SkillSet.ActiveSkills[slot];
				if (now.snoSkill != power)
					throw new Failure($"the server kept {PowerLoader.NameOf(now.snoSkill) ?? now.snoSkill.ToString()} on slot {slot}",
						$"is {PowerLoader.NameOf(power) ?? power.ToString()} a {player.Toon.Class} skill unlocked at level {player.Level}? try attr level=70 first");
				return Ok(HeroSnapshot(player));
			});
		}

		// The class skill kit in unlock order: what the skill window offers at each level (no slot = read only).
		static List<Dictionary<string, object>> Kit(Player player)
		{
			var kitSno = player.Toon.HeroTable.SNOSKillKit0;
			if (!MPQStorage.Data.Assets[DiIiS_NA.GameServer.Core.Types.SNO.SNOGroup.SkillKit].TryGetValue(kitSno, out var asset) || asset.Data is not SkillKit kit)
				return new();
			return kit.ActiveSkillEntries.OrderBy(e => e.ReqLevel).Select(e => new Dictionary<string, object>
			{
				["power"] = e.SNOPower, ["name"] = PowerLoader.NameOf(e.SNOPower), ["category"] = e.Category.ToString(),
				["group"] = e.SkillGroup, ["level"] = e.ReqLevel, ["unlocked"] = e.ReqLevel <= player.Level,
			}).ToList();
		}

		// Allocate sets the message's consumer, as for a parsed packet: Game.Route drops messages without one.
		public static AssignSkillMessage AssignSkill(int power, int rune, int slot)
		{
			var m = GameMessage.Allocate<AssignSkillMessage>(Opcodes.AssignSkillMessage);
			(m.SNOSkill, m.RuneIndex, m.SkillIndex) = (power, rune, slot);
			return m;
		}

		public static TargetMessage Click(Player player, Actor target, int power, Vector3D at = null)
		{
			var m = GameMessage.Allocate<TargetMessage>(Opcodes.TargetMessage);
			m.Type = 0;
			m.TargetID = target == null ? 0xFFFFFFFF : target.DynamicID(player);
			m.Place = new WorldPlace { Position = target?.Position ?? at ?? player.Position, WorldID = player.World.GlobalID };
			m.PowerSNO = power;
			m.annItemBeingUsed = -1;
			return m;
		}

		// The server ignores every click of a dead, loading or paused hero.
		static void Busy(Player player)
		{
			if (player.Dead) throw new Failure("the hero is dead", "attr revive=1; set attr invulnerable=1 first, it stays on through loading screens");
			if (player.Attributes[GameAttributes.Disabled] || player.Attributes[GameAttributes.Loading])
				throw new Failure("the hero is disabled (loading a world, or the game is paused)", "events kind=world,loaded wait=10, or d3 shot to see a menu");
		}

		// Why the real client could not click the actor, or null when it could.
		public static string WhyNotClickable(Player player, Actor a, float range)
		{
			if (BlockingDoor(a) is { } door) return $"hidden behind closed door {door.GlobalID} ({door.SNO})";
			if (!a.Visible) return "hidden by the server (Visible = false)";
			if (a.Hidden) return "hidden (Hidden = true)";
			if (!a.IsRevealedToPlayer(player)) return "never revealed to this hero: the client does not know it exists";
			var d = PowerMath.Distance2D(a.Position, player.Position);
			return d > range ? $"{d:0} units away (max {range:0}): tp actor={a.GlobalID} first" : null;
		}

		static Dictionary<string, object> Interact(Player player, Game game, IReadOnlyDictionary<string, string> q)
		{
			var range = Num(q, "range", InteractRange);
			return OnTick(game, () =>
			{
				var a = ActorArg(player, q);
				Busy(player);
				if (WhyNotClickable(player, a, range) is { } why)
					throw new Failure($"cannot interact with {a.SNO} {a.GlobalID}: {why}", "actors shows visible/revealed/blocked_by for every actor");
				var (from, at) = (player.World, new Vector3D(player.Position));
				game.Route(player.InGameClient, Click(player, a, -1));
				// conv: the row the player picks in the NPC's menu. An urgent quest conversation starts on the click itself.
				if ((int)Num(q, "conv", 0) is var conv and not 0 && !player.Conversations.IsOpen(conv))
				{
					if (a is not InteractiveNPC npc || npc.Conversations.All(c => c.ConversationSNO != conv))
						throw new Failure($"{a.SNO} does not offer conversation {conv}", a is InteractiveNPC n
							? "it offers " + string.Join(", ", n.Conversations.Select(c => c.ConversationSNO)) : "not an NPC");
					var pick = GameMessage.Allocate<NPCSelectConversationMessage>(Opcodes.NPCSelectConversationMessage);
					pick.ConversationSNO = conv;
					game.Route(player.InGameClient, pick);
				}
				// The real client closes its menu when a row is clicked; a pick made here (or an urgent conversation the
				// click started, which still opens the menu of the other topics) would leave it open.
				if (Get(q, "conv") != null) player.InGameClient.SendMessage(new SimpleMessage(Opcodes.ForceNPCInteractClose));
				var result = Ok(new() { ["actor"] = Describe(a, player), ["world"] = player.World.SNO.ToString() });
				// The client loads the new world (or the trip starts on a later tick) before the hero can act again.
				if (a is Portal or BossPortal && (player.World != from || PowerMath.Distance2D(player.Position, at) < 1f))
				{
					result["pending"] = true;
					result["hint"] = "the hero is on the way: events kind=world,loaded wait=10";
				}
				return result;
			});
		}

		// ---------------------------------------------------------------- waypoints

		// Waypoint travel as the waypoint window sends it (TryWaypointMessage); the Adventure Mode map's teleport (477)
		// carries the same index to the same Player.TeleportToWaypoint.
		static Dictionary<string, object> Waypoint(Player player, Game game, IReadOnlyDictionary<string, string> q)
		{
			var to = Get(q, "to");
			return OnTick(game, () =>
			{
				var rows = game.MapWaypoints().Select((w, i) => new Dictionary<string, object>
				{
					["index"] = i, ["world"] = ((WorldSno)w.SNOWorld).ToString(), ["la"] = w.SNOLevelArea,
				}).ToList();
				if (to == null) return Ok(new() { ["act"] = game.CurrentAct, ["waypoints"] = rows });
				var index = WaypointIndex(rows, to);
				Busy(player);
				var from = player.World;
				game.Route(player.InGameClient, WaypointTrip(index));
				var result = Ok(new(rows[index]));
				if ((string)rows[index]["world"] != from.SNO.ToString())
				{
					result["pending"] = true;
					result["hint"] = "the hero is on the way: events kind=world,loaded wait=10";
				}
				return result;
			});
		}

		// to= is a map index, a level area SNO or a world name (the first of its waypoints). A campaign map keeps its unused
		// slots (world __NONE) so later indices match the client's; travel to one would do nothing, so it is refused.
		public static int WaypointIndex(IReadOnlyList<Dictionary<string, object>> rows, string to)
		{
			var none = WorldSno.__NONE.ToString();
			bool Usable(int i) => (string)rows[i]["world"] != none;
			for (var i = 0; i < rows.Count; i++)
				if (Usable(i) && rows[i]["la"].ToString() == to) return i;
			if (int.TryParse(to, out var n) && n >= 0 && n < rows.Count)
				return Usable(n) ? n : throw new Failure($"waypoint {n} is an unused slot of this act's map", "waypoint with no to= lists them");
			for (var i = 0; i < rows.Count; i++)
				if (Usable(i) && string.Equals((string)rows[i]["world"], to, StringComparison.OrdinalIgnoreCase)) return i;
			throw new Failure($"no waypoint '{to}' on this game's map", rows.Count == 0 ? "this game's map has no waypoints"
				: Suggest(rows.Select(r => (string)r["world"]).Where(w => w != none).Distinct(), to) + "; waypoint with no to= lists them");
		}

		public static TryWaypointMessage WaypointTrip(int index)
		{
			var m = GameMessage.Allocate<TryWaypointMessage>(Opcodes.TryWaypointMessage);
			(m.ActorDyID, m.nWaypoint) = (0, index);
			return m;
		}

		// ---------------------------------------------------------------- casts

		sealed class CastJob
		{
			public int Id;
			public Player Player;
			public int Power;
			public uint? Target;
			public Vector3D At;
			public volatile int Sent;
			public volatile string Ended;
		}

		static Dictionary<string, object> Cast(Player player, Game game, IReadOnlyDictionary<string, string> q)
		{
			if (Get(q, "stop") != null)
			{
				var stopped = Jobs.Values.Where(j => j.Player == player).ToList();
				foreach (var j in stopped) End(j, "stopped");
				return Ok(new() { ["stopped"] = stopped.Select(j => j.Id).ToList() });
			}
			var secs = Math.Clamp(Num(q, "secs", 3f), 0.1f, 30f);
			var rate = Math.Clamp(Num(q, "rate", 10f), 1f, 60f);
			var named = Get(q, "slot") == null ? PowerArg(Get(q, "power") ?? throw new Failure("missing slot= or power=", "e.g. cast slot=0 actor=<id> secs=5 rate=10")) : -1;
			var (job, world) = OnTick(game, () =>
			{
				Busy(player);
				var power = named;
				if (Get(q, "slot") is { } s)
				{
					var slot = (int)Num(q, "slot", 0);
					if (slot < 0 || slot >= player.SkillSet.ActiveSkills.Length) throw new Failure("slot must be 0..5", "or give power=<name>");
					power = player.SkillSet.ActiveSkills[slot].snoSkill;
					if (power < 0) throw new Failure($"slot {s} is empty", "assign one first: skill slot=0 power=<name>");
				}
				var j = new CastJob { Id = Interlocked.Increment(ref _jobIds), Player = player, Power = power };
				if (Get(q, "actor") != null)
				{
					var a = ActorArg(player, q);
					if (WhyNotClickable(player, a, 200f) is { } why) throw new Failure($"cannot target {a.SNO} {a.GlobalID}: {why}", "spawn a target or tp closer");
					j.Target = a.GlobalID;
				}
				else j.At = new Vector3D(Num(q, "x", player.Position.X), Num(q, "y", player.Position.Y), player.Position.Z);
				return (j, player.World);
			});
			var power = job.Power;
			Jobs[job.Id] = job;
			_ = Task.Run(() => RunCast(job, game, world, secs, rate));
			return Ok(new() { ["job"] = job.Id, ["power"] = power, ["name"] = PowerLoader.NameOf(power), ["secs"] = R(secs), ["rate"] = R(rate),
				["since"] = PilotTrace.Last, ["hint"] = "the job ends with a 'job' event: events kind=job wait=10" });
		}

		// The first reason a job ends wins, whichever thread sees it.
		static void End(CastJob job, string reason) => Interlocked.CompareExchange(ref job.Ended, reason, null);

		static async Task RunCast(CastJob job, Game game, World world, float secs, float rate)
		{
			var clock = Stopwatch.StartNew();
			var period = TimeSpan.FromMilliseconds(1000f / rate);
			while (job.Ended == null && clock.Elapsed.TotalSeconds < secs)
			{
				game.EnqueueTickAction(() =>
				{
					if (job.Ended != null) return;
					if (!game.Players.Values.Contains(job.Player)) { End(job, "hero left the game"); return; }
					if (job.Player.World != world) { End(job, "hero changed world"); return; }
					if (job.Player.Dead) { End(job, "hero died"); return; }
					Actor target = null;
					if (job.Target is { } id)
					{
						target = world.GetActorByGlobalId(id);
						if (target == null || target.Dead) { End(job, "target gone or dead"); return; }
					}
					game.Route(job.Player.InGameClient, Click(job.Player, target, job.Power, job.At));
					job.Sent++;
				});
				await Task.Delay(period);
			}
			End(job, "done");
			Jobs.TryRemove(job.Id, out _);
			PilotTrace.Add(job.Player, "job", new() { ["job"] = job.Id, ["power"] = job.Power, ["sent"] = job.Sent, ["ended"] = job.Ended,
				["secs"] = Math.Round(clock.Elapsed.TotalSeconds, 2) });
		}

		// ---------------------------------------------------------------- events

		static Dictionary<string, object> Events(IReadOnlyDictionary<string, string> q)
		{
			var since = long.TryParse(Get(q, "since", "0"), out var s) ? s : 0;
			var kinds = Get(q, "kind")?.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
			int? power = Get(q, "power") is { } p ? PowerArg(p) : null;
			var wait = (int)(Num(q, "wait", 0f) * 1000);
			var (events, next, dropped) = PilotTrace.Query(since, Get(q, "name"), kinds, power, wait);
			return Ok(new()
			{
				["next"] = next, ["dropped"] = dropped, ["now_ms"] = PilotTrace.Now, ["count"] = events.Count,
				["events"] = events.Select(PilotTrace.ToDict).ToList(),
			});
		}
	}
}
