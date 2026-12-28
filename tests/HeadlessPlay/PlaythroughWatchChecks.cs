using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;

namespace HeadlessPlay;

// The detectors' feed from a running game: what the rules judge is unit tested in CombatRegression.
internal static class PlaythroughWatchChecks
{
    public static bool Run(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            var toons = HostSetup.EnsureToons(o, 1, $"watch{Guid.NewGuid():N}"[..20]);
            using var s = new Session(o, toons, act: 0);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            var npc = player.World.Actors.Values.OfType<InteractiveNPC>().Where(a => a.Visible && !a.Hidden)
                .MinBy(a => PowerMath.Distance2D(a.Position, player.Position));
            if (npc == null) return Fail($"no NPC in {player.World.SNO}");
            // Stand a few steps away, as a player walking up to it would.
            player.ArriveAt(player.World, player.World.NearestWalkable(npc.Position.X + 8f, npc.Position.Y, 0f, 15f) ?? npc.Position);
            player.RunWorldArrivalActions();
            if (!s.WaitUntil(() => npc.IsRevealedToPlayer(player), TimeSpan.FromSeconds(10)) && !npc.Reveal(player))
                return Fail($"{npc.SNO} was not revealed to a hero next to it");
            bool Found() => PlaythroughWatch.Findings(s.Game).Any(f => f.Rule == "never-revealed" && f.Actor == npc.GlobalID);
            Thread.Sleep(5000);
            if (Found()) return Fail($"a revealed {npc.SNO} was flagged");
            player.RevealedObjects.TryRemove(npc.GlobalID, out _);
            if (!s.WaitUntil(Found, TimeSpan.FromSeconds(10))) return Fail($"the unrevealed {npc.SNO} was not flagged");
            var events = PilotTrace.Query(0, "someone else", new HashSet<string> { "finding" }, null, 0).Events;
            if (!events.Any(e => (uint)e.Data["actor"] == npc.GlobalID)) return Fail("the finding is not in the event trace");

            // Actors deliberately withheld by Reveal/OnReveal must not trigger never-revealed.
            var withheld = new List<Actor>();
            lock (s.Game.UpdateLock)
            {
                var at = player.Position;
                var startClean = ActorFactory.Create(player.World, ActorSno._x1_global_chest_startsclean, new TagMap());
                startClean.EnterWorld(at);
                withheld.Add(startClean);
                for (var i = 0; i < 50; i++)
                {
                    if (ActorFactory.Create(player.World, ActorSno._x1_global_chest_cursedchest_b, new TagMap()) is CursedChest chest)
                    {
                        if (!chest.IsCursed)
                        {
                            chest.EnterWorld(at);
                            withheld.Add(chest);
                            break;
                        }
                    }
                }
                var advOnly = ActorFactory.Create(player.World, ActorSno._p4_setdung_totem_cru_thorns, new TagMap());
                advOnly.EnterWorld(at);
                withheld.Add(advOnly);
            }
            if (withheld.Count < 3) return Fail("could not construct an unrolled cursed chest");
            Thread.Sleep(5000);
            var falsePositives = PlaythroughWatch.Findings(s.Game)
                .Where(f => f.Rule == "never-revealed" && withheld.Any(w => w.GlobalID == f.Actor)).ToList();
            if (falsePositives.Count > 0) return Fail($"deliberately unrevealed actor flagged: {string.Join("; ", falsePositives)}");

            Log.Info($"the detectors flagged {npc.SNO} once it was unrevealed, and ignored deliberately withheld actors");
            return true;
        }
        finally { PilotTrace.Enabled = was; }

        static bool Fail(string why)
        {
            Log.Fail(why);
            return false;
        }
    }
}
