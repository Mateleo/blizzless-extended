using System.Reflection;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations.MonsterSkills;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;

namespace HeadlessPlay;

internal static class FollowerChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"fol{Guid.NewGuid():N}"));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var world = player.World;
        var followers = new (string Name, Func<World, Hireling> Create)[]
        {
            ("Templar", w => new Templar(w, ActorSno._hireling_templar, new TagMap())),
            ("Scoundrel", w => new Scoundrel(w, ActorSno._hireling_scoundrel, new TagMap())),
            ("Enchantress", w => new Enchantress(w, ActorSno._hireling_enchantress, new TagMap())),
        };
        var ok = true;
        foreach (var (name, create) in followers)
        {
            var hireling = create(world);
            hireling.SetUpAttributes(player);
            hireling.GBHandle.Type = 4;
            hireling.GBHandle.GBID = StringHashHelper.HashItemName(name);
            hireling.Attributes[GameAttributes.Pet_Creator] = player.PlayerIndex + 1;
            hireling.Attributes[GameAttributes.Pet_Type] = 1;
            hireling.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
            hireling.Attributes[GameAttributes.Untargetable] = false;
            hireling.Attributes[GameAttributes.NPC_Is_Escorting] = true;
            hireling.EnterWorld(player.Position);
            var brain = new HirelingBrain(hireling, player);
            hireling.Brain = brain;
            player.ActiveHireling = hireling;

            var spot = new Vector3D(player.Position.X + 12f, player.Position.Y, player.Position.Z);
            var monster = world.SpawnMonster(ActorSno._zombieskinny_a, spot);
            var start = monster.Attributes[GameAttributes.Hitpoints_Cur];
            var hit = s.WaitUntil(() => monster.Dead || monster.Attributes[GameAttributes.Hitpoints_Cur] < start, TimeSpan.FromSeconds(15));
            ok &= Scenarios.Expect(hit,
                $"the {name} attacks a monster next to its player (attack powers [{string.Join(", ", brain.PresetPowers)}], " +
                $"monster HP {monster.Attributes[GameAttributes.Hitpoints_Cur]:0.#}/{start:0.#}, dead={monster.Dead})");

            if (!monster.Dead) monster.Destroy();
            player.ActiveHireling = null;
            hireling.Destroy();
            s.WaitUntil(() => player.Attributes[GameAttributes.Hitpoints_Cur] > 0, TimeSpan.FromSeconds(1));
        }
        ok = LeahCarriesHerBow(s) && ok;
        ok = FollowerShootsAtOnce(s) && ok;
        ok = ShotsLeaveAtWeaponHeight(s) && ok;
        return NoShotsThroughWalls(s) && ok;
    }

    // #307: the client draws only the weapon the server names, and Leah drew an invisible bow in the open and in the cellar.
    static bool LeahCarriesHerBow(Session s)
    {
        var player = s.Bot0.Player;
        var ok = true;
        // Retail shows no bow on the Leah kneeling beside Cain in his house.
        foreach (var (sno, armed) in new[]
                 {
                     (ActorSno._leah, true), (ActorSno._leah_adriacellar, true), (ActorSno._leahrefugeecamp, true),
                     (ActorSno._leahsewer, true), (ActorSno._leah_in_caldeum_uprising, true), (ActorSno._leah_event47, true),
                     (ActorSno._leahritual, false),
                 })
        {
            var mark = s.Bot0.Client.MarkInbox();
            var leah = player.World.SpawnMonster(sno, player.Position);
            var known = s.WaitUntil(() => player.RevealedObjects.ContainsKey(leah.GlobalID), TimeSpan.FromSeconds(5));
            var id = known ? player.RevealedObjects[leah.GlobalID] : 0;
            // Once with the reveal and again later: the client takes a new actor's items off when it has created it.
            bool Bow() => s.Bot0.Client.MessagesAfter(mark).OfType<VisualInventoryMessage>().Count(m =>
                m.ActorID == id && m.EquipmentList.Equipment[4].GbId == StringHashHelper.HashItemName("Bow_001")) > 1;
            var bow = known && s.WaitUntil(Bow, TimeSpan.FromSeconds(armed ? 5 : 1));
            ok &= Scenarios.Expect(known && bow == armed, $"{sno} {(armed ? "carries her bow" : "has no bow")} (revealed {known}, bow {bow})");
            leah.Destroy();
        }

        // The client drops the bow of an actor it was not told can carry items (flag 1 of its ACDEnterKnownMessage).
        foreach (var sno in new[] { ActorSno._leah, ActorSno._leah_adriacellar })
        {
            var mark = s.Bot0.Client.MarkInbox();
            player.AddFollower(player.World.SpawnMonster(sno, player.Position));
            var follower = player.World.Actors.Values.OfType<Minion>().First(minion => minion.SNO == sno);
            s.WaitUntil(() => player.RevealedObjects.ContainsKey(follower.GlobalID), TimeSpan.FromSeconds(5));
            var id = player.RevealedObjects.GetValueOrDefault(follower.GlobalID);
            // The server notes the reveal before its message is in the bot's inbox.
            int? Flags() => s.Bot0.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>().LastOrDefault(m => m.ActorID == id)?.Flags;
            s.WaitUntil(() => Flags() != null, TimeSpan.FromSeconds(5));
            var flags = Flags() ?? 0;
            ok &= Scenarios.Expect((flags & 1) != 0, $"{sno}, following, can carry her bow (flags {flags})");
            player.DestroyFollower(sno);
        }
        return ok;
    }

    // #307: Leah's follower copy had no attack speed, so each arrow left 50 s late, at whatever she had aimed at.
    static bool FollowerShootsAtOnce(Session s)
    {
        var player = s.Bot0.Player;
        var world = player.World;
        player.AddFollower(world.SpawnMonster(ActorSno._leah, player.Position));
        var leah = world.Actors.Values.OfType<Minion>().First(minion => minion.SNO == ActorSno._leah);
        var monster = world.SpawnMonster(ActorSno._zombieskinny_a,
            new Vector3D(player.Position.X + 10f, player.Position.Y, player.Position.Z));
        ((Monster)monster).Brain.DeActivate();

        var shot = s.WaitUntil(() => world.Actors.Values.OfType<Projectile>().Any(p => p.Context.User == leah), TimeSpan.FromSeconds(8));
        var ok = Scenarios.Expect(shot, $"Leah, following, looses an arrow at a monster next to the hero " +
            $"(attacks per second {leah.Attributes[GameAttributes.Attacks_Per_Second_Total]})");
        var arrow = world.Actors.Values.OfType<Projectile>().FirstOrDefault(p => p.Context.User == leah);
        return Scenarios.Expect(arrow != null && arrow.Position.Z - leah.Position.Z >= 4f,
            $"it leaves at bow height ({arrow?.Position.Z - leah.Position.Z:0.0} above her feet)") && ok;
    }

    // #366, #334: every NPC, follower, minion and monster shot, from its power's own script.
    static bool ShotsLeaveAtWeaponHeight(Session s)
    {
        var player = s.Bot0.Player;
        var low = new List<string>();
        var count = 0;
        lock (s.Game.UpdateLock)
        {
            var target = player.World.SpawnMonster(ActorSno._zombieskinny_a, player.Position);
            var user = player.World.SpawnMonster(ActorSno._zombieskinny_a,
                new Vector3D(player.Position.X + 15f, player.Position.Y, player.Position.Z));
            var field = typeof(SingleProjectileSkill).GetField("projectile", BindingFlags.Instance | BindingFlags.NonPublic)!;
            foreach (var type in typeof(SingleProjectileSkill).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(SingleProjectileSkill)) && !t.IsAbstract))
            {
                var power = (SingleProjectileSkill)Activator.CreateInstance(type)!;
                power.PowerSNO = type.GetCustomAttribute<ImplementsPowerSNO>()!.PowerSNO;
                (power.World, power.User, power.Target, power.TargetPosition) = (player.World, user, target, target.Position);
                power.Main();
                if (field.GetValue(power) is not Projectile shot) continue; // a melee blow
                count++;
                var height = shot.Position.Z - user.Position.Z;
                // The quills leave from all over a quill demon's back.
                if (height < (type == typeof(QuillDemonProjectile) ? 2f : 4f)) low.Add($"{type.Name} {height:0.0}");
            }
            target.Destroy();
            user.Destroy();
        }
        return Scenarios.Expect(count > 25 && low.Count == 0,
            $"all {count} single-shot powers launch from the weapon, not the feet (too low: {string.Join(", ", low)})");
    }

    // #307: the path to Adria's hut; the hut wall stands between these two spots, within a follower's reach.
    static bool NoShotsThroughWalls(Session s)
    {
        var player = s.Bot0.Player;
        var world = player.World;
        player.Teleport(new Vector3D(1800f, 2895f, 20f));
        // The area's own monsters may stand in plain sight: a shot at one of those is no fault.
        lock (s.Game.UpdateLock)
            foreach (var other in world.Actors.Values.OfType<Monster>()
                         .Where(m => MovementHelpers.GetDistance(m.Position, player.Position) < 150f).ToList())
                other.Destroy();
        var monster = world.SpawnMonster(ActorSno._zombieskinny_a, new Vector3D(1771.6f, 2916.9f, 20f));
        ((Monster)monster).Brain.DeActivate();
        var start = monster.Attributes[GameAttributes.Hitpoints_Cur];

        var scoundrel = new Scoundrel(world, ActorSno._hireling_scoundrel, new TagMap());
        scoundrel.SetUpAttributes(player);
        scoundrel.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
        scoundrel.EnterWorld(player.Position);
        scoundrel.Brain = new HirelingBrain(scoundrel, player);
        player.ActiveHireling = scoundrel;
        player.AddFollower(world.SpawnMonster(ActorSno._leah, player.Position));
        var guard = world.SpawnMonster(ActorSno._leah, player.Position);

        // Near the hero only: the check above leaves an arrow in flight in town.
        var shot = s.WaitUntil(() => world.Actors.Values.OfType<Projectile>().Any(p =>
            Math.Abs(p.Position.X - player.Position.X) < 100f && Math.Abs(p.Position.Y - player.Position.Y) < 100f), TimeSpan.FromSeconds(8));
        var ok = Scenarios.Expect(!shot && monster.Attributes[GameAttributes.Hitpoints_Cur] >= start,
            "a hireling, a follower and an armed NPC hold their fire at a monster behind a wall");

        var templar = new Templar(world, ActorSno._hireling_templar, new TagMap());
        templar.SetUpAttributes(player);
        templar.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
        templar.EnterWorld(player.Position);
        templar.Brain = new HirelingBrain(templar, player);
        player.ActiveHireling = templar;
        var apart = PowerMath.Distance2D(templar.Position, monster.Position);
        var nearest = apart;
        s.WaitUntil(() => (nearest = Math.Min(nearest, PowerMath.Distance2D(templar.Position, monster.Position))) < 15f, TimeSpan.FromSeconds(15));
        return Scenarios.Expect(nearest < 15f, $"the Templar, who fights up close, walks around the wall to it ({apart:0} to {nearest:0} yards)") && ok;
    }
}
