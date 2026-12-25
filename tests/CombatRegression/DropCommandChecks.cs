using DiIiS_NA.GameServer.CommandManager;

static class DropCommandChecks
{
    public static void Run(Action<string, Action> check)
    {
        check("DropCommand.ParseCount defaults to 1 and clamps count to [1, 20]", () =>
        {
            if (DropCommand.ParseCount(null, 1) != 1) throw new Exception("null params should default to 1");
            if (DropCommand.ParseCount(new[] { "ember" }, 1) != 1) throw new Exception("missing count should default to 1");
            if (DropCommand.ParseCount(new[] { "ember", "abc" }, 1) != 1) throw new Exception("non-numeric count should default to 1");
            if (DropCommand.ParseCount(new[] { "ember", "0" }, 1) != 1) throw new Exception("0 should clamp to 1");
            if (DropCommand.ParseCount(new[] { "ember", "-5" }, 1) != 1) throw new Exception("-5 should clamp to 1");
            if (DropCommand.ParseCount(new[] { "ember", "7" }, 1) != 7) throw new Exception("7 should stay 7");
            if (DropCommand.ParseCount(new[] { "ember", "999" }, 1) != 20) throw new Exception("999 should clamp to 20");
        });
    }
}
