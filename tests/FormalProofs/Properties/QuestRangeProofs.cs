using System.Runtime.CompilerServices;
using CsCheck;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.StateMachines;

namespace FormalProofs.Properties;

public static class QuestRangeProofs
{
    private sealed class MemoryAssetFile(byte[] data) : IAssetFile
    {
        public string Name => "memory.qsr";
        public long Size => data.Length;
        public Stream Open() => new MemoryStream(data, writable: false);
    }

    private static QuestRange BuildQuestRange(int snoId, int startQuest, int startStep, int endQuest, int endStep)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        // Header (28 bytes)
        bw.Write(unchecked((int)0xDEADBEEF));
        bw.Write(0);
        bw.Write(0);
        bw.Write(0);
        bw.Write(snoId);
        bw.Write(0);
        bw.Write(0);
        // Pull, I1..I4 (20 bytes)
        bw.Write(0);
        bw.Write(0);
        bw.Write(0);
        bw.Write(0);
        bw.Write(0);
        // One QuestTimeEntity
        bw.Write(startQuest);
        bw.Write(startStep);
        bw.Write(endQuest);
        bw.Write(endStep);
        bw.Flush();
        return new QuestRange(new MemoryAssetFile(ms.ToArray()));
    }

    public static void Run()
    {
        // Exhaustive check of QuestVisibilityEvaluator truth table.
        foreach (bool hasWorld in new[] { false, true })
        foreach (bool hidden in new[] { false, true })
        foreach (bool? scripted in new bool?[] { null, false, true })
        foreach (bool hasRange in new[] { false, true })
        foreach (bool inRange in new[] { false, true })
        foreach (bool adv in new[] { false, true })
        {
            bool visible = QuestVisibilityEvaluator.IsVisible(hasWorld, hidden, scripted, hasRange, inRange, adv);
            if ((!hasWorld || hidden) && visible)
                throw new InvalidOperationException("Hidden or worldless actor reported visible");
            if (hasWorld && !hidden && scripted.HasValue && visible != scripted.Value)
                throw new InvalidOperationException("Script visibility override ignored");
            if (hasWorld && !hidden && !scripted.HasValue && !hasRange && !visible)
                throw new InvalidOperationException("Unconstrained actor reported hidden");
        }

        // Randomized boundary checks on real QuestManager.IsInQuestRange.
        Gen.Select(Gen.Int[0, 3000], Gen.Int[-1, 100], Gen.Int[-1, 100]).Sample((act, qSno, step) =>
        {
            var game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            game.CurrentAct = act;
            game.CurrentQuest = qSno;
            game.CurrentStep = step;
            var qm = new QuestManager(game);

            var always = BuildQuestRange(214766, -1, -1, -1, -1);
            if (!qm.IsInQuestRange(always))
                throw new InvalidOperationException("QuestRange 214766 must always be active");

            var advOnly = BuildQuestRange(312431, -1, -1, -1, -1);
            if (qm.IsInQuestRange(advOnly) != (act == 3000))
                throw new InvalidOperationException($"QuestRange 312431 mismatched for act={act}");

            var openRange = BuildQuestRange(999999, -1, -1, -1, -1);
            if (!qm.IsInQuestRange(openRange))
                throw new InvalidOperationException("Unbounded (-1,-1)->(-1,-1) QuestRange must be active");
        }, iter: 150);

        // Act I ranges in Act II: 144594 ends inside a quest (117779#-3 to 73236#69); a range without an end stays open.
        var actTwo = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
        actTwo.CurrentAct = 100;
        var quests = new QuestManager(actTwo);
        if (quests.IsInQuestRange(BuildQuestRange(144594, 117779, -3, 73236, 69)))
            throw new InvalidOperationException("A range that ended inside an Act I quest is active in Act II");
        if (!quests.IsInQuestRange(BuildQuestRange(999999, 72095, -3, -1, -1)))
            throw new InvalidOperationException("An open range that started in Act I is not active in Act II");

        Console.WriteLine("PASS CsCheck QuestRange & QuestVisibilityEvaluator (192 truth-table + 150 samples)");
    }
}
