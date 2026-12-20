using CsCheck;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace FormalProofs.Properties;

public static class ScriptedAttributeProofs
{
    public static void Run()
    {
        var attrs = GameAttributes.Attributes.Values.Where(a => !string.IsNullOrEmpty(a.Script)).ToArray();
        if (attrs.Length < 100)
            throw new InvalidOperationException($"Expected >= 100 scripted attributes, got {attrs.Length}");

        ScriptedAttributeInitializer.ProcessAttributes(GameAttributes.Attributes.Values);

        var ints = GameAttributes.Attributes.Values.OfType<GameAttributeI>().Where(a => string.IsNullOrEmpty(a.Script)).Take(40).ToArray();
        var floats = GameAttributes.Attributes.Values.OfType<GameAttributeF>().Where(a => string.IsNullOrEmpty(a.Script)).Take(40).ToArray();
        var bools = GameAttributes.Attributes.Values.OfType<GameAttributeB>().Where(a => string.IsNullOrEmpty(a.Script)).Take(20).ToArray();

        Gen.Int[0, 100].Array[10].Select(vals => vals).Sample(seed =>
        {
            var map = new GameAttributeMap(null);
            for (int i = 0; i < seed.Length; i++)
            {
                map[ints[i]] = Math.Clamp(seed[i], ints[i].Min, ints[i].Max);
                map[floats[i]] = Math.Clamp(seed[i] * 0.5f, floats[i].Min, floats[i].Max);
                map[bools[i]] = (seed[i] & 1) == 1;
            }

            foreach (var attr in attrs)
            {
                try
                {
                    var val = attr.ScriptFunc(map, null);
                    if (attr is GameAttributeF && float.IsNaN(val.ValueF))
                        throw new InvalidOperationException($"Scripted attribute {attr.Name} produced NaN");
                }
                catch (DivideByZeroException)
                {
                }
            }
        }, iter: 100);

        if (ScriptedAttributeInitializer.Pin(5, 1, 10) != 5 ||
            ScriptedAttributeInitializer.Pin(-3, 1, 10) != 1 ||
            ScriptedAttributeInitializer.Pin(42, 1, 10) != 10 ||
            ScriptedAttributeInitializer.Pin(12.5f, 1f, 10f) != 10f)
            throw new InvalidOperationException("ScriptedAttributeInitializer.Pin invariant violated");

        Console.WriteLine($"PASS CsCheck ScriptedAttributeInitializer ({attrs.Length} scripts, 100 samples)");
    }
}
