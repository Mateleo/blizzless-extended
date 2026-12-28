using DiIiS_NA.GameServer.CommandManager;

static class DropCommandChecks
{
    public static void Run(Action<string, Action> check)
    {
        check("Item name hashes do not depend on the server's language", () =>
        {
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
                var hash = DiIiS_NA.Core.Helpers.Hash.StringHashHelper.HashItemName("P74_Consumable_Sanctify_Legendary_Item");
                if (hash != -1884571029) throw new Exception($"Expected -1884571029, got {hash}");
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
        });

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
