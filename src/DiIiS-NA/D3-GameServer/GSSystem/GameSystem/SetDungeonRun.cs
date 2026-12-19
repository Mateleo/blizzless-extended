using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Dungeon;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using Scene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	/// <summary>
	/// One visit to a Set Dungeon (#185). The basic tier wants a number of kills and one of the two objectives, mastery
	/// every monster and both objectives within the time limit. The objectives belong to the player whose set opened the
	/// dungeon; kills count whoever makes them. Nobody dies here: fatal damage ends the visit. What the player reads on
	/// the way are the dungeon's own quests, whose counts and steps come from the game data.
	/// </summary>
	public sealed class SetDungeonRun
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		/// <summary>The time limit of the client's "Time Limit" line; its length is not in the installed data.</summary>
		public static int LimitSeconds = 5 * 60;
		/// <summary>How long the dungeon stays open once it is over.</summary>
		public static int ClosingSeconds = 60;

		/// <summary>Not a power of the game: the meteor Firebird's two pieces revive a wizard with.</summary>
		internal const int RevivingMeteor = -2;
		private const int MeteorCooldownSeconds = 60;
		private const float MeteorRadius = 20f;

		private const float Cell = 2.5f;
		/// <summary>Monsters keep this far from where the players arrive.</summary>
		private const float QuietRadius = 60f;

		// The dungeon's own messages there are for an objective met once more, and for one that is out of reach.
		private static readonly HashSet<string> SuccessTexts = new((
			"Barb_Kings1 Barb_Might1 Barb_Raekor1 Barb_Wastes1 Cru_Akkhan1 Cru_Roland1 Cru_Seeker1 DH_Ess1 DH_Shadow1 Monk_Innas1 Monk_Sunwuko1 Monk_Uliana1 " +
			"WD_Jade1 WD_Spider1 WD_Tooth1 Wiz_Firebird1 Wiz_Opus1 Wiz_Vyr1 Barb_Raekor2 Cru_Roland2 Cru_Thorns2 WD_Spider2").Split(' '));
		private static readonly HashSet<string> FailedTexts = new((
			"Barb_Kings1 Barb_Might1 Barb_Wastes2 Cru_Seeker2 Cru_Thorns2 DH_Ess2 DH_Mar2 DH_Nat1 Monk_Innas2 Monk_Storms1 Monk_Storms2 Monk_Sunwuko2 " +
			"Monk_Uliana2 WD_Haunt2 WD_Spider2 WD_Tooth2 Wiz_Rasha2").Split(' '));

		private sealed record Visitor(Player Player, WorldSno HomeWorld, Vector3D HomePosition);

		public SetDungeonInfo Dungeon { get; }
		public World World { get; }
		public Player Owner { get; }
		public Vector3D Entrance { get; private set; }
		public IReadOnlyList<SetDungeonGoal> Goals { get; }

		public int StartTick { get; private set; }
		public int Kills { get; private set; }
		/// <summary>The basic tier is met.</summary>
		public bool Completed { get; private set; }
		public bool Mastered { get; private set; }
		public bool TimedOut { get; private set; }
		/// <summary>It is over; whoever is still inside is sent back at <see cref="ClosingTick"/>.</summary>
		public bool Over { get; private set; }
		public int ClosingTick { get; private set; }
		public bool Empty => _begun && _visitors.Count == 0;

		private Game Game => World.Game;
		internal int Now => Game.TickCounter;
		private int DeadlineTick => StartTick + LimitSeconds * 60;

		private readonly List<Monster> _monsters = new();
		private readonly HashSet<Monster> _killed = new();
		private readonly List<Visitor> _visitors = new();
		private readonly Dictionary<(uint Monster, int Power), int> _reached = new();
		private readonly int _timedEvent, _masteryTask;
		private bool _begun;
		private int _nextCheck, _meteorReady;

		/// <summary>When the owner last hit with each element.</summary>
		internal Dictionary<DamageType.HitEffectType, int> LastElements { get; } = new();

		public IReadOnlyCollection<Monster> Monsters => _monsters;
		internal IEnumerable<Monster> Alive => _monsters.Where(m => !m.Dead && m.World == World);
		internal int ElitesAlive => Alive.Count(IsElite);
		internal static bool IsElite(Monster monster) => monster is Rare;

		/// <summary>The run going on in this world, if any.</summary>
		public static SetDungeonRun In(World world) => world?.Game?.SetDungeon?.Run is { } run && run.World == world ? run : null;

		private static SetDungeonRun Going(World world) => In(world) is { _begun: true, Over: false } run ? run : null;

		/// <summary>Fills a newly built world. It has no players yet, so this may run outside the game's tick.</summary>
		public SetDungeonRun(World world, SetDungeonInfo dungeon, Player owner)
		{
			World = world;
			Dungeon = dungeon;
			Owner = owner;
			Goals = new[] { dungeon.First(), dungeon.Second() };
			for (var i = 0; i < Goals.Count; i++)
			{
				Goals[i].Run = this;
				Goals[i].Number = i + 1;
				Goals[i].Needed = Math.Max(1, SetDungeons.Step(dungeon.BonusQuest(i + 1), 1)[0].StepObjectives[0].CounterTarget);
			}
			_timedEvent = SetDungeons.Step(dungeon.TimerQuest, 1).SelectMany(s => s.StepObjectives)
				.First(o => o.ObjectiveType == QuestStepObjectiveType.TimedEventExpired).SNOName1.Id;
			_masteryTask = SetDungeons.Step(dungeon.MasteryQuest, 1).SelectMany(s => s.StepObjectives).ToList()
				.FindIndex(o => o.ObjectiveType == QuestStepObjectiveType.MonsterFromGroup);
			Populate();
		}

		#region Monsters

		private void Populate()
		{
			// The scenes were made for other places too: their ways out, waypoints and treasure do not belong here.
			foreach (var actor in World.Actors.Values.Where(a => a is Monster or Portal or DungeonStonePortal or Waypoint or LootContainer).ToArray())
				actor.Destroy();

			Entrance = FindEntrance() ?? throw new InvalidOperationException($"no way into {Dungeon.World}");
			var floor = Floor(Entrance);
			// Room for a body: no wall within a step.
			var open = floor.Where(c => Around(c.Key).All(floor.ContainsKey)).Select(c => c.Key).ToArray();

			var packs = Math.Max(Dungeon.Elites, (int)Math.Ceiling(Dungeon.TotalKills / (double)Dungeon.Pack));
			var centres = Spread(open.Where(c => PowerMath.Distance2D(Position(c, floor), Entrance) >= QuietRadius).ToArray(), packs);
			var taken = new HashSet<(int X, int Y)>();
			var isOpen = open.ToHashSet();
			for (var i = 0; i < centres.Count; i++)
			{
				var size = Dungeon.TotalKills / centres.Count + (i < Dungeon.TotalKills % centres.Count ? 1 : 0);
				// The elites stand in packs all over the dungeon.
				var led = i * Dungeon.Elites / centres.Count != (i + 1) * Dungeon.Elites / centres.Count;
				var spots = Spots(centres[i], size, isOpen, taken);
				for (var n = 0; n < spots.Count; n++)
					Spawn(led && n == 0, Dungeon.Monsters[(i + n) % Dungeon.Monsters.Length], Position(spots[n], floor));
			}
			// What a corner had no room for joins the other packs.
			for (var i = 0; i < centres.Count && _monsters.Count < Dungeon.TotalKills; i++)
				foreach (var spot in Spots(centres[i], Math.Min(Dungeon.TotalKills - _monsters.Count, Dungeon.Pack / 2), isOpen, taken))
					Spawn(false, Dungeon.Monsters[i % Dungeon.Monsters.Length], Position(spot, floor));
			if (_monsters.Count != Dungeon.TotalKills || Alive.Count(IsElite) != Dungeon.Elites)
				Logger.Warn("{0}: {1} of {2} monsters, {3} of {4} elites.", Dungeon.World, _monsters.Count, Dungeon.TotalKills, ElitesAlive, Dungeon.Elites);

			if (Goals.Any(g => g is ReachChest))
			{
				var end = open.MaxBy(c => floor[c].Steps);
				ActorFactory.Create(World, ActorSno._p4_setdung_monk_storms_swr_chest_rare, new TagMap())?.EnterWorld(Position(end, floor));
			}
		}

		private Vector3D FindEntrance()
		{
			var id = SetDungeonLayouts.EntranceScene(Dungeon.Key);
			if (World.Scenes.Values.FirstOrDefault(s => s.SceneSNO.Id == id) is not { } scene) return null;
			var bounds = scene.Bounds;
			foreach (var point in World.StartingPoints.Where(p => bounds.Contains(p.Position.X, p.Position.Y)))
				if (World.NearestWalkable(point.Position.X, point.Position.Y, 0f, 10f) is { } at) return at;
			return World.NearestWalkable(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2, 0f, (float)bounds.Width / 2);
		}

		private static (int X, int Y) CellOf(Vector3D at) => ((int)Math.Floor(at.X / Cell), (int)Math.Floor(at.Y / Cell));

		private static Vector3D Position((int X, int Y) cell, Dictionary<(int X, int Y), (float Z, int Steps)> floor) =>
			new((cell.X + 0.5f) * Cell, (cell.Y + 0.5f) * Cell, floor[cell].Z);

		private static IEnumerable<(int X, int Y)> Around((int X, int Y) c)
		{
			for (var x = -1; x <= 1; x++)
			for (var y = -1; y <= 1; y++)
				if (x != 0 || y != 0) yield return (c.X + x, c.Y + y);
		}

		private static IEnumerable<(int X, int Y)> Beside((int X, int Y) c) => new[] { (c.X + 1, c.Y), (c.X - 1, c.Y), (c.X, c.Y + 1), (c.X, c.Y - 1) };

		/// <summary>Everywhere one can walk to from a place: the ground's height there, and how many steps away it is.</summary>
		private Dictionary<(int X, int Y), (float Z, int Steps)> Floor(Vector3D from)
		{
			var floor = new Dictionary<(int X, int Y), (float Z, int Steps)> { [CellOf(from)] = (from.Z, 0) };
			var next = new Queue<(int X, int Y)>(floor.Keys);
			while (next.TryDequeue(out var cell))
				foreach (var beside in Beside(cell))
				{
					if (floor.ContainsKey(beside)) continue;
					var z = World.GetZForLocation(new Vector3D((beside.X + 0.5f) * Cell, (beside.Y + 0.5f) * Cell, 0), float.NaN);
					if (float.IsNaN(z)) continue;
					floor[beside] = (z, floor[cell].Steps + 1);
					next.Enqueue(beside);
				}
			return floor;
		}

		/// <summary>So many of the cells, each as far as can be from the others.</summary>
		private List<(int X, int Y)> Spread((int X, int Y)[] cells, int count)
		{
			var chosen = new List<(int X, int Y)>();
			if (cells.Length == 0) return chosen;
			var entrance = CellOf(Entrance);
			long Apart((int X, int Y) a, (int X, int Y) b) => (long)(a.X - b.X) * (a.X - b.X) + (long)(a.Y - b.Y) * (a.Y - b.Y);
			var nearest = cells.Select(c => Apart(c, entrance)).ToArray();
			while (chosen.Count < Math.Min(count, cells.Length))
			{
				var best = 0;
				for (var i = 1; i < cells.Length; i++)
					if (nearest[i] > nearest[best]) best = i;
				chosen.Add(cells[best]);
				for (var i = 0; i < cells.Length; i++) nearest[i] = Math.Min(nearest[i], Apart(cells[i], cells[best]));
			}
			return chosen;
		}

		/// <summary>Places for a pack around its centre, no two side by side.</summary>
		private static List<(int X, int Y)> Spots((int X, int Y) centre, int count, HashSet<(int X, int Y)> open, HashSet<(int X, int Y)> taken)
		{
			var spots = new List<(int X, int Y)>();
			var seen = new HashSet<(int X, int Y)> { centre };
			var next = new Queue<(int X, int Y)>(seen);
			while (spots.Count < count && next.TryDequeue(out var cell))
			{
				if (!taken.Contains(cell) && !Beside(cell).Any(taken.Contains))
				{
					taken.Add(cell);
					spots.Add(cell);
				}
				foreach (var beside in Beside(cell))
					if (open.Contains(beside) && seen.Add(beside)) next.Enqueue(beside);
			}
			return spots;
		}

		private void Spawn(bool elite, ActorSno sno, Vector3D at)
		{
			var monster = elite ? new Rare(World, Dungeon.Elite, new TagMap()) : ActorFactory.Create(World, sno, new TagMap()) as Monster;
			if (monster == null)
			{
				Logger.Warn("{0}: {1} is not a monster.", Dungeon.World, elite ? Dungeon.Elite : sno);
				return;
			}
			monster.HasLoot = false; // nor experience: the dungeon is a test of skill
			monster.EnterWorld(at);
			if (elite) MonsterAffixGenerator.Generate(monster, MonsterAffixGenerator.AffixCount(monster), Dungeon.Affix);
			_monsters.Add(monster);
		}

		#endregion

		#region Coming and going

		/// <summary>The players enter and the clock starts.</summary>
		internal void Begin(IReadOnlyCollection<Player> players)
		{
			_begun = true;
			StartTick = Now;
			foreach (var player in players) _visitors.Add(new Visitor(player, player.World.SNO, new Vector3D(player.Position)));
			foreach (var player in players)
			{
				player.InGameClient.SendMessage(new SimpleMessage(Opcodes.LoadingWarping));
				player.ChangeWorld(World, new Vector3D(Entrance));
				Mark(player, true);
				foreach (var quest in Quests) SendStep(player, quest, 1);
				player.InGameClient.SendMessage(new TimedEventStartedMessage
				{
					Event = new ActiveEvent { snoTimedEvent = _timedEvent, StartTime = StartTick, ExpirationTime = DeadlineTick, ArtificiallyElapsedTime = 0 }
				});
				SetDungeonEntry.Tell(player, $"Sets_{Dungeon.Key}_Discover");
			}
			Logger.Info("{0} opens Set Dungeon {1} with {2} players.", Owner.Toon?.Name, Dungeon.Key, players.Count);
		}

		private static void Mark(Player player, bool inside)
		{
			player.Attributes[GameAttributes.Participating_In_Set_Dungeon] = inside;
			player.Attributes[GameAttributes.In_Set_Dungeon_World] = inside;
			player.Attributes.BroadcastChangedIfRevealed();
		}

		public bool Has(Player player) => _visitors.Any(v => v.Player == player);

		/// <summary>Where the player came from, for a way out of the dungeon.</summary>
		public (WorldSno World, Vector3D Position)? HomeOf(Player player) =>
			_visitors.FirstOrDefault(v => v.Player == player) is { } visitor ? (visitor.HomeWorld, new Vector3D(visitor.HomePosition)) : null;

		/// <summary>Takes a player back to where they came from.</summary>
		public void SendHome(Player player)
		{
			if (_visitors.FirstOrDefault(v => v.Player == player) is not { } visitor) return;
			Leave(player);
			if (player.World != World) return;
			player.InGameClient?.SendMessage(new SimpleMessage(Opcodes.LoadingWarping));
			if (Game.GetWorldIfLoaded(visitor.HomeWorld) is { } home) player.ChangeWorld(home, new Vector3D(visitor.HomePosition));
			else player.ChangeWorld(Game.StartingWorld, Game.StartingWorld.StartingPoints.FirstOrDefault());
		}

		/// <summary>A player is out of it. Without its owner the dungeon is over.</summary>
		internal void Leave(Player player)
		{
			if (_visitors.RemoveAll(v => v.Player == player) == 0) return;
			Mark(player, false);
			if (!Over) player.InGameClient?.SendMessage(new SNODataMessage(Opcodes.TimedEventFinishedMessage) { Field0 = _timedEvent });
			if (player == Owner) End(false);
		}

		internal void Update()
		{
			if (!_begun) return;
			foreach (var visitor in _visitors.Where(v => v.Player.World != World && !v.Player.BetweenWorlds).ToArray()) Leave(visitor.Player);
			if (Over)
			{
				if (Now >= ClosingTick)
					foreach (var visitor in _visitors.ToArray()) SendHome(visitor.Player);
				return;
			}
			if (Now < _nextCheck) return;
			_nextCheck = Now + 6;

			if (!SetDungeons.Wears(Owner, Dungeon))
			{
				Say("Sets_Generic_Armor_Breaks", "Sets_Generic_Armor_Breaks_Buddy");
				End(true);
				return;
			}
			foreach (var goal in Goals.Where(g => g.Open).ToArray()) goal.OnTick();
			if (!TimedOut && Now >= DeadlineTick)
			{
				TimedOut = true;
				Say("Sets_Generic_TimeOut", "Sets_Generic_TimeOut");
				Follow(Dungeon.TimerQuest, 0);
				Fail(Dungeon.MasteryQuest);
			}
			if (!Alive.Any() || TimedOut && Kills >= Dungeon.BasicKills && Goals.Any(g => g.Complete || g.Open && g.UntilTheEnd)) End(false);
		}

		#endregion

		#region What happens in the dungeon

		internal static void OnCast(Actor user, int power)
		{
			if (user is Player player && Going(user.World) is { } run && run.Owner == player) run.Tell(g => g.OnCast(power));
		}

		/// <summary>A hit has taken its toll.</summary>
		internal static void OnHit(HitPayload hit)
		{
			if (Going(hit.Target?.World) is not { } run) return;
			var user = hit.Context?.User;
			if (hit.Target == run.Owner)
			{
				if (hit.TotalDamage > 0) run.Tell(g => g.OnHurt(user, hit));
			}
			else if (hit.Target is Monster monster && run.Acts(user) && run._monsters.Contains(monster))
			{
				if (user is Minion) run.Tell(g => g.OnMinionHit());
				else run.LastElements[hit.DominantDamageType.HitEffect] = run.Now;
				run.Reach(monster, hit.Context.PowerSNO, hit);
			}
		}

		internal static void OnEffect(Actor user, Actor target, int power)
		{
			if (power > 0 && target is Monster monster && Going(target.World) is { } run && run.Acts(user) && run._monsters.Contains(monster))
				run.Reach(monster, power, null);
		}

		internal static void OnDeath(Actor target, PowerContext context)
		{
			if (target is not Monster monster || Going(target.World) is not { } run || !run._monsters.Contains(monster) || !run._killed.Add(monster)) return;
			var byOwner = run.Acts(context?.User);
			run.Kills++;
			if (byOwner) run.Tell(g => g.OnKill(monster, context));
			if (IsElite(monster)) run.Tell(g => g.OnEliteDeath(monster, byOwner));
			run.Count(run.Dungeon.KillQuest, 0, Math.Min(run.Kills, run.Dungeon.BasicKills), run.Dungeon.BasicKills);
			run.Count(run.Dungeon.TrackQuest, 0, run.Kills, run.Dungeon.TotalKills);
			if (!run.TimedOut) run.Count(run.Dungeon.MasteryQuest, run._masteryTask, run.Kills, run.Dungeon.TotalKills);
			if (run.Kills == run.Dungeon.BasicKills && !run.Completed) run.Follow(run.Dungeon.KillQuest, 0);
			run.CheckCompleted();
		}

		internal static void OnSpend(Player player, float resource) => For(player, g => g.OnSpend(resource));
		internal static void OnLife(Player player, float change) => For(player, g => g.OnLife(change));
		internal static void OnReflect(Actor user) => For(user, g => g.OnReflect());
		internal static void OnRevive(Actor user) => For(user, g => g.OnRevive());

		/// <summary>A chest was opened; true when it is the dungeon's own, which holds nothing.</summary>
		internal static bool OnChest(Player player)
		{
			if (In(player.World) == null) return false;
			For(player, g => g.OnChest());
			return true;
		}

		/// <summary>A player would die. True when the dungeon ends for them instead.</summary>
		internal static bool OnFatal(Player player)
		{
			if (In(player.World) is not { } run || !run.Has(player)) return false;
			player.Attributes[GameAttributes.Hitpoints_Cur] = player.Attributes[GameAttributes.Hitpoints_Max_Total];
			player.Attributes.BroadcastChangedIfRevealed();
			if (run.Over) return true;
			if (player == run.Owner && run.Dungeon.Key == "Wiz_Firebird" && run.Now >= run._meteorReady)
			{
				run._meteorReady = run.Now + MeteorCooldownSeconds * 60;
				foreach (var monster in run.Goals[1].EnemiesWithin(MeteorRadius).ToArray()) run.Reach(monster, RevivingMeteor, null);
				return true;
			}
			foreach (var visitor in run._visitors)
				SetDungeonEntry.Tell(visitor.Player, visitor.Player == player ? "Sets_Generic_Player_Dies" :
					player == run.Owner ? "Sets_Generic_Player_Dies_Owner" : "Sets_Generic_Player_Dies_Buddy");
			run.End(true);
			return true;
		}

		private static void For(Actor actor, Action<SetDungeonGoal> tell)
		{
			if (actor is Player player && Going(player.World) is { } run && run.Owner == player) run.Tell(tell);
		}

		/// <summary>The owner, or something that fights for them.</summary>
		private bool Acts(Actor user) => user == Owner || user is Minion minion && minion.Master == Owner;

		private void Reach(Monster monster, int power, HitPayload hit)
		{
			_reached[(monster.GlobalID, power)] = Now;
			Tell(g => g.OnReach(monster, power, hit));
		}

		internal int? LastReached(Monster monster, int power) => _reached.TryGetValue((monster.GlobalID, power), out var tick) ? tick : null;

		private void Tell(Action<SetDungeonGoal> what)
		{
			foreach (var goal in Goals)
				if (goal.Open && !Over) what(goal);
		}

		#endregion

		#region Quests, texts and results

		private IEnumerable<int> Quests => new[] { Dungeon.KillQuest, Dungeon.MasteryQuest, Dungeon.TimerQuest, Dungeon.TrackQuest, Dungeon.BonusQuest(1), Dungeon.BonusQuest(2) };

		private void SendStep(Player player, int quest, int step) =>
			player.InGameClient?.SendMessage(new QuestUpdateMessage { snoQuest = quest, snoLevelArea = Dungeon.LevelArea, StepID = step, DisplayButton = true, Failed = false });

		private void SetStep(int quest, int step)
		{
			foreach (var visitor in _visitors) SendStep(visitor.Player, quest, step);
		}

		private void Count(int quest, int task, int counter, int needed)
		{
			foreach (var visitor in _visitors)
				visitor.Player.InGameClient?.SendMessage(new QuestCounterMessage
				{
					snoQuest = quest, snoLevelArea = Dungeon.LevelArea, StepID = 1, TaskIndex = task, Counter = counter, Checked = counter >= needed ? 1 : 0
				});
		}

		/// <summary>The quest goes where this set of its first step leads.</summary>
		private void Follow(int quest, Index set) => SetStep(quest, SetDungeons.Step(quest, 1)[set].FollowUpStepID);

		private void Fail(int quest)
		{
			// Every way to fail leads to the same step, and the other one is where the counted monsters lead.
			SetStep(quest, SetDungeons.Step(quest, 1).First(s => s.StepObjectives.All(o => o.ObjectiveType != QuestStepObjectiveType.MonsterFromGroup)).FollowUpStepID);
		}

		private void Say(string owner, string others)
		{
			foreach (var visitor in _visitors) SetDungeonEntry.Tell(visitor.Player, visitor.Player == Owner ? owner : others);
		}

		internal void GoalAdvanced(SetDungeonGoal goal, int? shown)
		{
			Count(Dungeon.BonusQuest(goal.Number), 0, goal.Done, goal.Needed);
			if (shown != null && SuccessTexts.Contains(Dungeon.Key + goal.Number)) SetDungeonEntry.Tell(Owner, $"Sets_{Dungeon.Key}_BnsObj{goal.Number}_Success", shown);
		}

		internal void GoalClosed(SetDungeonGoal goal, int? shown)
		{
			// The first way on is success, unless the counter itself is the limit (Pestilence's damage taken).
			Follow(Dungeon.BonusQuest(goal.Number), goal.Complete == goal.CountsToFailure ? ^1 : 0);
			if (goal.Complete) Say($"Sets_Generic_BnsObj{goal.Number}_Complete", $"Sets_Generic_BnsObj{goal.Number}_Complete");
			else
			{
				if (!Over && FailedTexts.Contains(Dungeon.Key + goal.Number)) SetDungeonEntry.Tell(Owner, $"Sets_{Dungeon.Key}_BnsObj{goal.Number}_Failed", shown);
				if (!TimedOut && !_masteryLost) Fail(Dungeon.MasteryQuest);
				_masteryLost = true;
			}
			if (!Over) CheckCompleted();
		}

		private bool _masteryLost;

		private void CheckCompleted()
		{
			if (Completed || Kills < Dungeon.BasicKills || !Goals.Any(g => g.Complete)) return;
			Completed = true;
			var quest = Dungeon.KillQuest;
			SetStep(quest, SetDungeons.Step(quest, SetDungeons.Step(quest, 1)[0].FollowUpStepID)[0].FollowUpStepID);
			Reward(Dungeon.Completed);
		}

		/// <summary>The owner's achievement, and the season's journey and conquest that count any of these.</summary>
		private void Reward(ulong achievement)
		{
			Owner.GrantAchievement(achievement);
			if (!Owner.Toon.IsSeasoned) return;
			foreach (var criteria in AchievementSystem.AchievementManager.SameDeedCriteria(achievement, CompleteAnyInSeason, MasterAnyInSeason,
				         Owner.Toon.IsHardcore ? HardcoreConquest : SoftcoreConquest))
				Owner.GrantCriteria(criteria);
		}

		private const ulong CompleteAnyInSeason = 74987254668370, MasterAnyInSeason = 74987244311686;
		private const ulong SoftcoreConquest = 74987248527082, HardcoreConquest = 74987250346969;

		/// <summary>The dungeon is over, the objectives about never doing something are settled, and everyone sees how it went.</summary>
		private void End(bool failed)
		{
			if (Over) return;
			var took = Now - StartTick;
			if (!failed && Kills >= Dungeon.BasicKills)
				foreach (var goal in Goals.Where(g => g.Open && g.UntilTheEnd).ToArray()) goal.Finish();
			CheckCompleted();
			Mastered = !failed && !TimedOut && Kills >= Dungeon.TotalKills && Goals.All(g => g.Complete);
			Over = true;
			ClosingTick = Now + ClosingSeconds * 60;

			foreach (var goal in Goals) goal.Fail();
			if (Mastered)
			{
				var quest = Dungeon.MasteryQuest;
				var waiting = SetDungeons.Step(quest, 1).SelectMany(s => s.StepObjectives, (s, o) => (s.FollowUpStepID, o.ObjectiveType))
					.First(s => s.ObjectiveType == QuestStepObjectiveType.MonsterFromGroup).FollowUpStepID;
				SetStep(quest, SetDungeons.Step(quest, waiting)[0].FollowUpStepID);
				Reward(Dungeon.Mastered);
			}
			else if (!TimedOut && !_masteryLost) Fail(Dungeon.MasteryQuest);
			if (Completed) Say("Sets_Generic_Player_Wins", "Sets_Generic_Player_Wins");
			else
			{
				Fail(Dungeon.KillQuest);
				if (!failed && !Alive.Any()) Say("Sets_Generic_BasicFailed", "Sets_Generic_BasicFailed");
			}
			Follow(Dungeon.TrackQuest, 0);

			foreach (var monster in Alive.ToArray()) monster.Destroy();
			foreach (var visitor in _visitors)
			{
				visitor.Player.InGameClient?.SendMessage(new SNODataMessage(Opcodes.TimedEventFinishedMessage) { Field0 = _timedEvent });
				visitor.Player.InGameClient?.SendMessage(Results(took));
				visitor.Player.InGameClient?.SendMessage(new IntDataMessage(Opcodes.SetDungeonClosingMessage) { Field0 = ClosingTick });
			}
			if ((_visitors.FirstOrDefault(v => v.Player == Owner) ?? _visitors.FirstOrDefault()) is { } beside)
				World.SpawnMonster(ActorSno._p4_setdung_portal_dynamicreturn, World.NearestWalkable(beside.Player.Position.X, beside.Player.Position.Y, 8f, 25f) ?? new Vector3D(Entrance));
			Logger.Info("Set Dungeon {0} is over for {1}: {2}, {3} of {4} kills, objectives {5}, {6} s.", Dungeon.Key, Owner.Toon?.Name,
				Mastered ? "mastered" : Completed ? "completed" : "failed", Kills, Dungeon.TotalKills, string.Join("/", Goals.Select(g => g.Complete)), took / 60);
		}

		private SetDungeonResultsMessage Results(int took) => new()
		{
			SNOQuestKill = Dungeon.KillQuest,
			QuestKillMonsterCounter = Dungeon.BasicKills, // the client writes it in "complete one objective and kill N monsters"
			SNOQuestBonus1 = Dungeon.BonusQuest(1),
			QuestBonus1Success = Goals[0].Complete,
			SNOQuestBonus2 = Dungeon.BonusQuest(2),
			QuestBonus2Success = Goals[1].Complete,
			SNOQuestMastery = Dungeon.MasteryQuest,
			QuestMasterySuccess = Mastered,
			QuestKillSuccess = Kills >= Dungeon.BasicKills,
			ShowTotalTime = true,
			TimeTaken = took / 60,
			TargetTime = LimitSeconds
		};

		#endregion
	}
}
