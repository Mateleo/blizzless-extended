using System.Text.RegularExpressions;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.GameServer.Core.Types.SNO;

namespace HeadlessPlay;

/// <summary>Lists game-data assets for development: ASSET_GROUP (an SNOGroup name, default Scene; Actor adds the gizmo
/// group and treasure class, TreasureClass its entries) and
/// ASSET_MATCH (a case-insensitive regex on the asset name). Worlds also show whether they carry a scene
/// list or DRLG tiles.</summary>
public static class DataDump
{
    public static bool Run(Options o)
    {
        if (Environment.GetEnvironmentVariable("ITEMTYPES") == "1")
        {
            var types = typeof(DiIiS_NA.GameServer.GSSystem.ItemsSystem.ItemGroup)
                .GetField("ItemTypes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .GetValue(null) as System.Collections.IDictionary;
            foreach (System.Collections.DictionaryEntry e in types!)
            {
                var t = (DiIiS_NA.Core.MPQ.FileFormats.GameBalance.ItemTypeTable)e.Value!;
                Console.WriteLine($"TYPE {t.Name} hash={t.Hash} parent={t.ParentType} slots={t.BodySlot1},{t.BodySlot2},{t.BodySlot3},{t.BodySlot4}");
            }
            return true;
        }
        var group = Enum.Parse<SNOGroup>(Environment.GetEnvironmentVariable("ASSET_GROUP") ?? "Scene", true);
        var match = new Regex(Environment.GetEnvironmentVariable("ASSET_MATCH") ?? ".", RegexOptions.IgnoreCase);
        foreach (var (id, asset) in MPQStorage.Data.Assets[group].OrderBy(kv => kv.Value.Name))
        {
            if (!match.IsMatch(asset.Name)) continue;
            var extra = asset.Data is DiIiS_NA.Core.MPQ.FileFormats.World w
                ? $" dynamic={w.DynamicWorld} chunks={w.SceneParams?.SceneChunks?.Count.ToString() ?? "null"} drlg={w.DRLGParams?.Count.ToString() ?? "null"}"
                : "";
            if (asset.Data is DiIiS_NA.Core.MPQ.FileFormats.ActorData actor)
            {
                var tags = actor.TagMap;
                string Tag(DiIiS_NA.GameServer.Core.Types.TagMap.TagKey k) => tags.ContainsKey(k.ID) ? tags[k.ID].Int.ToString() : "-";
                var tc = tags.ContainsKey(DiIiS_NA.GameServer.Core.Types.TagMap.ActorKeys.LootTreasureClass.ID)
                    ? tags[DiIiS_NA.GameServer.Core.Types.TagMap.ActorKeys.LootTreasureClass.ID].Int : -1;
                var tcName = tc > 0 && MPQStorage.Data.Assets[SNOGroup.TreasureClass].TryGetValue(tc, out var tca) ? tca.Name : "-";
                extra += $" type={actor.Type} gizmo={Tag(DiIiS_NA.GameServer.Core.Types.TagMap.ActorKeys.GizmoGroup)} treasure={tc} {tcName} lore={Tag(DiIiS_NA.GameServer.Core.Types.TagMap.ActorKeys.Lore)}";
            }
            if (asset.Data is DiIiS_NA.Core.MPQ.FileFormats.TreasureClass tcl)
            {
                extra += $" pct={tcl.Percentage} i0={tcl.I0} mods={tcl.LootDropModifiersCount}";
                foreach (var m in tcl.LootDropModifiers ?? new())
                    extra += $"\n    mod sub={m.SNOSubTreasureClass} pct={m.Percentage} quality={m.GBIdQualityClass} cond={m.SNOCondition} item={m.ItemSpecifier?.ItemGBId} i0={m.I0} i1={m.I1} i2={m.I2} i3={m.I3} i5={m.I5} i6={m.I6}";
            }
            Console.WriteLine($"ASSET {id} {asset.Name}{extra}");
            if (asset.Data is not DiIiS_NA.Core.MPQ.FileFormats.World world) continue;
            static string Scene(int sno) => MPQStorage.Data.Assets[SNOGroup.Scene].TryGetValue(sno, out var a) ? a.Name : $"{sno} (missing)";
            foreach (var c in world.SceneParams?.SceneChunks ?? new())
                Console.WriteLine($"  chunk {Scene(c.SNOHandle.Id)} at {c.PRTransform.Vector3D} areas {string.Join(",", c.SceneSpecification?.SNOLevelAreas ?? Array.Empty<int>())}");
            foreach (var d in world.DRLGParams ?? new())
                foreach (var t in d.Tiles ?? new())
                    Console.WriteLine($"  tile type {t.TileType} {Scene(t.SNOScene)}");
        }
        return true;
    }
}
