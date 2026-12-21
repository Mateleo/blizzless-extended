using Grid = FormalProofs.Models.InventoryGridTlaModel;
using DiIiS_NA.Core.Diagnostics;
using DiIiS_NA.GameServer.GSSystem.StateMachines;
using DiIiS_NA.LoginServer.ChannelSystem;
using TlaCs;

namespace FormalProofs;

public static class TraceReplayProofs
{
    // Exhaustive exploration uses a 3x2 grid. Live replay checks aggregate
    // counts for arbitrary dimensions. Cell placement is tested separately.
    internal static readonly TraceOptions LiveOptions = new()
    {
        AdditionalInitialState = state => state is Grid
            { Rows: >= 0, Columns: >= 0, ItemCount: 0, OccupiedCells: 0 },
        RuntimeTransition = (action, before, after, input) =>
        {
            if (action != "Resize" || before is not Grid old || after is not Grid next) return false;
            var removed = old.ItemCount - next.ItemCount;
            var cells = old.OccupiedCells - next.OccupiedCells;
            return input.GetProperty("rows").GetInt32() == next.Rows && next.Rows >= 0 &&
                   input.GetProperty("columns").GetInt32() == next.Columns && next.Columns >= 0 &&
                   removed >= 0 && cells >= removed && cells <= 2L * removed &&
                   (removed == 0 || next.Rows < old.Rows || next.Columns < old.Columns);
        }
    };

    public static void Run()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"tla-trace-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            ServerTrace.SetDirectory(dir);

            // 1. RiftLifecycle
            var rift = new RiftLifecycleStateMachine("r1");
            Assert(rift.BeginOpen(greater: true, challenge: false), "Rift.BeginOpen");
            Assert(rift.FinishOpen(heroCount: 0), "Rift.FinishOpen");
            Assert(rift.JoinGreater(), "Rift.JoinGreater 1");
            Assert(rift.JoinGreater(), "Rift.JoinGreater 2");
            Assert(rift.MarkProgressFull(), "Rift.MarkProgressFull");
            Assert(rift.SummonGuardian(), "Rift.SummonGuardian");
            Assert(rift.KillGuardian(), "Rift.KillGuardian");
            Assert(rift.BeginClose(), "Rift.BeginClose");
            Assert(rift.Abandon(), "Rift.Abandon");

            // 2. PartyVote
            var vote = new PartyVoteStateMachine("v1");
            vote.StartRiftVote(0, new[] { 1, 2 });
            vote.AcceptRift(1);
            vote.DeclineRift(2);
            vote.ContinueRift(0);
            vote.StartKickVote(0, 2, new[] { 0, 1, 2 }, 3);
            vote.CastKickVote(1, true);

            // 3. PlayerSlot
            var slots = new PlayerSlotStateMachine("s1");
            int s0 = slots.ReserveSlot();
            int s1 = slots.ReserveSlot();
            Assert(s0 == 0 && s1 == 1, "PlayerSlot reserve order");
            Assert(slots.CompleteJoin(s0), "PlayerSlot complete 0");
            Assert(slots.CancelJoin(s1), "PlayerSlot cancel 1");
            Assert(slots.Leave(s0), "PlayerSlot leave 0");

            // 4. QuestVisibilityAndLock
            var locks = new EncounterNpcLock("q1");
            Assert(locks.BeginEncounter("inn", new[] { 4580, 3739 }), "Lock begin inn");
            Assert(locks.IsLocked(4580) && locks.IsLocked(3739), "Lock active");
            Assert(locks.BeginEncounter("side", new[] { 9999 }), "Lock begin side");
            Assert(locks.EndEncounter("side"), "Lock end side");
            Assert(locks.EndEncounter("inn"), "Lock end inn");
            Assert(!locks.IsLocked(4580), "Lock released");

            // 5. ChanneledSkill
            var ch = new ChanneledSkillStateMachine("c1");
            Assert(ch.Open(91549), "Channel open Ray of Frost");
            Assert(ch.RevealBeam(), "Channel reveal beam");
            Assert(ch.Update(), "Channel update");
            Assert(ch.SwitchSkill(30725), "Channel switch");
            Assert(ch.RevealBeam(), "Channel re-reveal");
            Assert(ch.Cancel(), "Channel cancel");
            Assert(!ch.Cancel(), "Channel cancel idempotent");

            // 6. ChannelMembership
            var chan = new ChannelMembershipStateMachine<object>(isChatChannel: false, maxMembers: 4, instance: "ch1");
            var m1 = new object();
            var m2 = new object();
            Assert(chan.TryAddMember(m1), "Channel add m1");
            Assert(chan.SetOwner(m1), "Channel set owner");
            Assert(chan.TryAddMember(m2), "Channel add m2");
            Assert(chan.TryRemoveMember(m2, _ => true, out _, out _), "Channel remove m2");
            Assert(chan.Dissolve(), "Channel dissolve");

            // 7. InventoryGrid (3x2 matching InventoryGridTlaModel)
            var grid = new InventoryGridModel(3, 2, "inv1");
            Assert(grid.TryPlace(1, 0, 0, 1, 2), "Grid place 1x2");
            Assert(grid.TryPlace(2, 0, 1, 1, 1), "Grid place 1x1");
            Assert(!grid.TryPlace(3, 2, 0, 1, 2), "Grid reject out-of-bounds 1x2");
            Assert(grid.Remove(1), "Grid remove 1");
            grid.Clear();

            ServerTrace.SetDirectory(null);

            foreach (var model in new[] { "RiftLifecycle", "PartyVote", "PlayerSlot", "QuestVisibilityAndLock", "ChanneledSkill", "ChannelMembership", "InventoryGrid" })
            {
                var path = Path.Combine(dir, $"{model}.jsonl");
                if (!File.Exists(path))
                    throw new InvalidOperationException($"Missing trace file {path}");
                var result = TraceValidator.ValidateFile(path, new TraceOptions { Model = model });
                if (!result.Passed)
                    throw new InvalidOperationException(result.Format(path));
                Console.WriteLine($"PASS trace replay {model} ({result.Records} transitions)");
            }

            // Interleaving two unnamed production grids must retain distinct histories.
            ServerTrace.SetDirectory(dir);
            var pack = new InventoryGridModel(6, 10);
            var stash = new InventoryGridModel(0, 7);
            Assert(pack.TryPlace(1, 4, 0, 1, 2), "place before shrink");
            stash.Resize(10, 7);
            pack.Resize(5, 10);
            ServerTrace.SetDirectory(null);
            var lines = File.ReadAllLines(Path.Combine(dir, "InventoryGrid.jsonl"));
            Assert(TraceValidator.Validate(lines, LiveOptions).Passed, "live grid replay");
            Assert(!TraceValidator.Validate(lines.SkipLast(1).Append(lines[^1].Replace(
                "\"rows\":5", "\"rows\":6")), LiveOptions).Passed, "invalid resize rejected");
        }
        finally
        {
            ServerTrace.SetDirectory(null);
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void Assert(bool cond, string label)
    {
        if (!cond) throw new InvalidOperationException($"Trace scenario assertion failed: {label}");
    }
}
