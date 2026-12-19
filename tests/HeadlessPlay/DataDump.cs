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
        if (Environment.GetEnvironmentVariable("ITEMS") is { Length: > 0 } itemMatch)
        {
            var re = new Regex(itemMatch, RegexOptions.IgnoreCase);
            foreach (var (gbid, def) in DiIiS_NA.GameServer.GSSystem.ItemsSystem.ItemGenerator.Items)
                if (re.IsMatch(def.Name))
                    Console.WriteLine($"ITEM {def.Name} gbid={gbid} type={def.ItemTypesGBID} quality={def.Quality} level={def.ItemLevel} set={def.SNOSet} actor={def.SNOActor}");
            return true;
        }
        if (Environment.GetEnvironmentVariable("COSMETICS") == "1")
        {
            static string ActorName(int sno) => sno > 0 && MPQStorage.Data.Assets[SNOGroup.Actor].TryGetValue(sno, out var a) ? $"{sno}:{a.Name}" : sno.ToString();
            foreach (var (gbid, def) in DiIiS_NA.GameServer.GSSystem.ItemsSystem.ItemGenerator.Items)
            {
                var slot = DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player.CosmeticSlot(gbid);
                if (slot == 0) continue;
                var attrs = string.Join(", ", def.Attribute.Where(x => x.AttributeId > 0).Select(x => $"{x.AttributeId}({x.SNOParam})=[{string.Join(",", x.Formula)}]"));
                Console.WriteLine($"COSMETIC slot={slot} {def.Name} gbid={gbid} actor={ActorName(def.SNOActor)} frame={def.PortraitFrame} banner={def.PortraitBanner} bk={def.PortraitBkgrnd} hp={def.PortraitHPBar} start={def.StartEffect} end={def.EndEffect} skill0={def.SNOSkill0} attrs=[{attrs}]");
            }
            return true;
        }
        if (Environment.GetEnvironmentVariable("MONSTERAFFIXES") == "1")
        {
            static string PowerName(int sno) => sno > 0 && MPQStorage.Data.Assets[SNOGroup.Power].TryGetValue(sno, out var a) ? $"{sno}:{a.Name}" : sno.ToString();
            foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
            {
                if (asset.Data is not DiIiS_NA.Core.MPQ.FileFormats.GameBalance gb || gb.MonsterAffixes == null || gb.MonsterAffixes.Count == 0) continue;
                foreach (var a in gb.MonsterAffixes)
                {
                    var attrs = string.Join(", ", a.Attributes.Where(x => x.AttributeId > 0).Select(x => $"{x.AttributeId}({x.SNOParam})=[{string.Join(",", x.Formula)}]"));
                    var minAttrs = string.Join(", ", a.MinionAttributes.Where(x => x.AttributeId > 0).Select(x => $"{x.AttributeId}({x.SNOParam})=[{string.Join(",", x.Formula)}]"));
                    Console.WriteLine($"MAFFIX {a.Name} hash={a.Hash} type={(int)a.AffixType}({a.AffixType}) maffix={(int)a.MonsterAffix}({a.MonsterAffix}) res={a.Resistance} " +
                                      $"champ={PowerName(a.SNOOnSpawnPowerChampion)} rare={PowerName(a.SNOOnSpawnPowerRare)} min={PowerName(a.SNOOnSpawnPowerMinion)} " +
                                      $"i0..8=[{a.I0},{a.I1},{a.I2},{a.I3},{a.I4},{a.I5},{a.I6},{a.I7},{a.I8}] attrs=[{attrs}] minAttrs=[{minAttrs}]");
                }
            }
            return true;
        }
        if (Environment.GetEnvironmentVariable("POWERS") is { Length: > 0 } powerMatch)
        {
            // POWERS=<regex on the name or SNO>: each power's script formulas (index, source text, comment).
            var re = new Regex(powerMatch, RegexOptions.IgnoreCase);
            foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Power].OrderBy(kv => kv.Key))
            {
                if (!re.IsMatch(asset.Name) && !re.IsMatch(id.ToString())) continue;
                if (asset.Data is not DiIiS_NA.Core.MPQ.FileFormats.Power p) continue;
                Console.WriteLine($"POWER {id} {asset.Name} lua={p.LuaName}");
                for (int i = 0; i < p.ScriptFormulaDetails.Count; i++)
                {
                    var f = p.ScriptFormulaDetails[i];
                    if (string.IsNullOrEmpty(f.CharArray1) && string.IsNullOrEmpty(f.CharArray2)) continue;
                    var tag = DiIiS_NA.GameServer.GSSystem.PowerSystem.PowerTagHelper.GenerateTagForScriptFormula(i);
                    var map = DiIiS_NA.GameServer.GSSystem.PowerSystem.PowerTagHelper.FindTagMapWithKey(id, tag);
                    var text = map != null ? map[tag]?.OpCodeName : null;
                    DiIiS_NA.GameServer.GSSystem.PowerSystem.ScriptFormulaEvaluator.Evaluate(id, tag,
                        new DiIiS_NA.GameServer.GSSystem.ObjectsSystem.GameAttributeMap(null), new Random(1), out var value);
                    Console.WriteLine($"  SF_{i}: {f.CharArray1} = {text ?? "(none)"} -> {value} ops=[{(map != null ? string.Join(",", Enumerable.Range(0, map[tag].OpCodeArray.Length / 4).Select(k => BitConverter.ToInt32(map[tag].OpCodeArray, k * 4))) : "")}]");
                }
            }
            return true;
        }
        if (Environment.GetEnvironmentVariable("ITEMSETS") == "1")
        {
            // Every item set, with its pieces: what a set's SNO (ItemTable.SNOSet) stands for.
            foreach (var set in DiIiS_NA.GameServer.GSSystem.ItemsSystem.ItemGenerator.Items.Values
                         .Where(i => i.SNOSet != -1).GroupBy(i => i.SNOSet).OrderBy(g => g.Key))
                Console.WriteLine($"ITEMSET {set.Key} pieces={set.Count()} {string.Join(" ", set.Select(i => i.Name))}");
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
            if (Environment.GetEnvironmentVariable("ASSET_FULL") == "1") { Dump("", asset.Data, 1); continue; }
            if (asset.Data is DiIiS_NA.Core.MPQ.FileFormats.Quest quest)
            {
                Console.WriteLine($"  type {quest.QuestType} world {quest.WorldSNO} mode {quest.QuestMode}");
                foreach (var step in quest.QuestSteps ?? new())
                    foreach (var set in step.StepObjectiveSets ?? new())
                        foreach (var obj in set.StepObjectives ?? new())
                            Console.WriteLine($"  step {step.ID} -> {set.FollowUpStepID}: {obj.ObjectiveType} target {obj.CounterTarget} sno {obj.SNOName1?.Id} {obj.SNOName2?.Id} {obj.Group1Name}");
            }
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

    /// <summary>ASSET_FULL=1: every field of the parsed file, defaults (0, -1, empty) left out.</summary>
    static void Dump(string name, object? value, int depth)
    {
        var pad = new string(' ', depth * 2);
        switch (value)
        {
            case null or "" or 0 or -1 or 0f or false: return;
            case DiIiS_NA.GameServer.Core.Types.SNO.SNOHandle h:
                if (h.Id > 0) Console.WriteLine($"{pad}{name}={h.Group}:{h.Id}:{(h.IsValid ? h.Name : "?")}");
                return;
            case string or ValueType:
                Console.WriteLine($"{pad}{name}={value}");
                return;
            case System.Collections.IEnumerable list when depth < 12:
                var i = 0;
                foreach (var e in list) Dump($"{name}[{i++}]", e, depth);
                return;
        }
        if (depth >= 12) return;
        Console.WriteLine($"{pad}{name}:");
        foreach (var p in value.GetType().GetProperties())
            if (p.GetIndexParameters().Length == 0 && p.Name != "Header") try { Dump(p.Name, p.GetValue(value), depth + 1); } catch { }
        foreach (var f in value.GetType().GetFields()) if (!f.IsStatic) Dump(f.Name, f.GetValue(value), depth + 1);
    }
}
