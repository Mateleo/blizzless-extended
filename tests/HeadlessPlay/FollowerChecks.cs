using System.Reflection;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations.MonsterSkills;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Hireling;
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
        // The client is not shown one the hero has yet to meet, and without that they have no weapon either.
        player.HirelingTemplarUnlocked = player.HirelingScoundrelUnlocked = player.HirelingEnchantressUnlocked = true;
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

    static Hireling Hire(Session s, Func<World, Hireling> create)
    {
        var player = s.Bot0.Player;
        Hireling hired;
        lock (s.Game.UpdateLock)
        {
            hired = create(player.World);
            hired.SetUpAttributes(player);
            hired.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
            hired.EnterWorld(player.Position);
            hired.Brain = new HirelingBrain(hired, player);
            player.ActiveHireling = hired;
        }
        s.WaitUntil(() => player.RevealedObjects.ContainsKey(hired.GlobalID), TimeSpan.FromSeconds(5));
        return hired;
    }

    // The follower panels of a full retail playthrough: attributes, damage and toughness at each level it was opened, with what
    // the follower came with. Toughness holds the item's armor, which rolls within a point or two.
    public static bool Sheet(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"fsh{Guid.NewGuid():N}"), act: 0, quest: 72061, step: 0, level: 13);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        player.HirelingTemplarUnlocked = player.HirelingScoundrelUnlocked = player.HirelingEnchantressUnlocked = true;
        var ok = true;

        void Panel(Hireling follower, int level, int strength, int dexterity, int intelligence, int vitality, float damage, float toughness)
        {
            var a = follower.Attributes;
            while (player.Level < level) lock (s.Game.UpdateLock) player.UpdateExp(player.ExperienceNext);
            var item = follower.GetEquippedItems(player).Sum(i => i.Attributes[GameAttributes.Intelligence_Item]);
            var stats = (a[GameAttributes.Level], a[GameAttributes.Strength_Total], a[GameAttributes.Dexterity_Total],
                a[GameAttributes.Intelligence_Total] - item, a[GameAttributes.Vitality_Total]);
            var dealt = CharacterSheet.Damage(a[GameAttributes.Damage_Weapon_Min_Total_All] + a[GameAttributes.Damage_Weapon_Delta_Total_All] / 2f,
                a[GameAttributes.Attacks_Per_Second_Total], 0, 0, follower.PrimaryAttribute, 0, 0, a[GameAttributes.Crit_Percent_Bonus_Capped], 0.5f, 0);
            var tough = CharacterSheet.Toughness(a[GameAttributes.Hitpoints_Max_Total], a[GameAttributes.Armor_Total], level,
                a[GameAttributes.Resistance_Total, 0], 0, 0, 0, 0, 0);
            ok &= Scenarios.Expect(stats == (level, strength, dexterity, intelligence, vitality),
                $"{follower.GetType().Name} at {level}: {strength}/{dexterity}/{intelligence}/{vitality} (level and attributes {stats})");
            ok &= Scenarios.Expect(Math.Abs(tough / toughness - 1f) < 0.015f, $"  toughness {toughness} ({tough:0})");
            ok &= Scenarios.Expect(Math.Abs(dealt / damage - 1f) < 0.02f, $"  damage {damage} ({dealt:0.00})");
        }

        string Gear(Hireling follower) => string.Join("+", follower.GetEquippedItems(player).Select(i => i.ItemDefinition.Name));
        Hireling Templar() => Hire(s, w => new Templar(w, ActorSno._hireling_templar, new TagMap()));

        var templar = Templar();
        ok &= Scenarios.Expect(Gear(templar) == "Spear_001+Shield_001", $"the Templar joins with a spear and a shield ({Gear(templar)})");
        ok &= Scenarios.Expect(templar.Attributes[GameAttributes.Skill, 30592] == 1 && templar.Attributes[GameAttributes.Primary_Damage_Attribute] == 1
            && templar.Attributes[GameAttributes.Damage_Min, 0] == 0 && templar.Attributes[GameAttributes.Damage_Delta, 0] == 0,
            "the client is told the basic attack and the attribute it computes the damage from, and nothing on top of the weapon");
        Panel(templar, 13, 46, 21, 23, 35, 10.51f, 656);
        Panel(templar, 15, 52, 23, 25, 39, 10.94f, 786);
        Panel(templar, 20, 67, 28, 30, 49, 12.02f, 1197);
        Panel(templar, 27, 88, 35, 37, 63, 13.54f, 1928);

        // The hero takes the spear. The follower who comes back has the shield only, and no second spear.
        lock (s.Game.UpdateLock) templar.UnequipItemFromSlot(player, 21);
        ok &= Scenarios.Expect(player.Inventory.GetBackPackItems().Any(i => i.ItemDefinition.Name == "Spear_001"), "the hero can take the spear");
        s.WaitUntil(() => false, TimeSpan.FromSeconds(1)); // the database writes run in the background
        templar = Templar();
        ok &= Scenarios.Expect(Gear(templar) == "Shield_001", $"a follower gets their gear once ({Gear(templar)})");

        var scoundrel = Hire(s, w => new Scoundrel(w, ActorSno._hireling_scoundrel, new TagMap()));
        ok &= Scenarios.Expect(Gear(scoundrel) == "Crossbow_001", $"the Scoundrel joins with a crossbow ({Gear(scoundrel)})");

        var enchantress = Hire(s, w => new Enchantress(w, ActorSno._hireling_enchantress, new TagMap()));
        var staff = enchantress.GetEquippedItems(player).FirstOrDefault();
        ok &= Scenarios.Expect(staff?.ItemDefinition.Name == "Staff_002" && staff.Attributes[GameAttributes.Item_Quality_Level] == 3
            && staff.AffixList.Count == 1 && staff.Attributes[GameAttributes.Intelligence_Item] is >= 1 and <= 26,
            $"the Enchantress joins with a magic staff that gives Intelligence ({Gear(enchantress)}, {staff?.Attributes[GameAttributes.Intelligence_Item]})");
        staff.Attributes[GameAttributes.Intelligence_Item] = 20; // as in the footage
        lock (s.Game.UpdateLock) enchantress.UpdateAttributes();
        Panel(enchantress, 28, 37, 37, 89, 63, 78.48f, 1761);
        return ok;
    }

    // Each follower comes along when the hero says yes to their offer, and the hero finds the last one again in the next game,
    // until they send them away.
    public static bool Return(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"frt{Guid.NewGuid():N}");
        foreach (var unlocked in new ulong[] { 74987243307073, 74987243307147, 74987243307145 })
            DBSessions.SessionSave(new DBAchievements
            {
                DBGameAccount = toons[0].GameAccount.DBGameAccount, AchievementId = unlocked, CompleteTime = 1, Quantity = 1, Criteria = Array.Empty<byte>(),
            });
        var ok = true;
        bool Has(Session s, Type follower) => s.WaitUntil(() => s.Bot0.Player.ActiveHireling is { } hired && hired.GetType() == follower
            && hired.World == s.Bot0.Player.World && s.Bot0.Player.RevealedObjects.ContainsKey(hired.GlobalID), TimeSpan.FromSeconds(5));
        Session Play()
        {
            var s = new Session(o, toons, act: 0, quest: 72061, step: 0, level: 28);
            s.JoinAll(TimeSpan.FromSeconds(90));
            return s;
        }

        using (var s = Play())
            foreach (var (hirelingClass, follower) in new[] { (2, typeof(Scoundrel)), (3, typeof(Enchantress)), (1, typeof(Templar)) })
            {
                lock (s.Game.UpdateLock) s.Bot0.Player.OfferFollower(hirelingClass);
                s.Bot0.Client.Send(new HirelingSwapAgreeMessage { Id = (int)Opcodes.HirelingSwapAgreeMessage });
                ok &= Scenarios.Expect(Has(s, follower), $"the {follower.Name} joins when the hero accepts ({s.Bot0.Player.ActiveHireling?.GetType().Name ?? "nobody"})");
            }

        using (var s = Play())
        {
            ok &= Scenarios.Expect(Has(s, typeof(Templar)), $"the Templar is there in the next game ({s.Bot0.Player.ActiveHireling?.GetType().Name ?? "nobody"})");
            if (s.Bot0.Player.ActiveHireling is { } back)
            {
                var at = s.Bot0.Player.Position;
                var gap = back.Position.DistanceSquared(ref at);
                ok &= Scenarios.Expect(back.Brain is HirelingBrain && gap < 15f * 15f && back.GetEquippedItems(s.Bot0.Player).Any(),
                    $"  beside the hero, with a brain and the spear ({Math.Sqrt(gap):0.0} away)");
                var camp = s.Bot0.Player.World.GetActorBySNO(ActorSno._templar);
                ok &= Scenarios.Expect(camp != null && !s.Bot0.Player.RevealedObjects.ContainsKey(camp.GlobalID), "  and not at the camp fire as well");
                lock (s.Game.UpdateLock) s.Bot0.Player.ActiveHireling = null;
            }
        }

        using (var s = Play())
            ok &= Scenarios.Expect(!Has(s, typeof(Templar)) && s.Bot0.Player.ActiveHireling == null, "a follower sent away stays away");
        return ok;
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

        // Kept from the moment it is seen: it hits, and is gone, right after.
        Projectile arrow = null;
        var shot = s.WaitUntil(() => (arrow = world.Actors.Values.OfType<Projectile>().FirstOrDefault(p => p.Context.User == leah)) != null, TimeSpan.FromSeconds(8));
        var ok = Scenarios.Expect(shot, $"Leah, following, looses an arrow at a monster next to the hero " +
            $"(attacks per second {leah.Attributes[GameAttributes.Attacks_Per_Second_Total]})");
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

        var scoundrel = new Scoundrel(world, ActorSno._hireling_scoundrel, new TagMap());
        scoundrel.SetUpAttributes(player);
        scoundrel.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
        scoundrel.EnterWorld(player.Position);
        scoundrel.Brain = new HirelingBrain(scoundrel, player);
        player.ActiveHireling = scoundrel;
        player.AddFollower(world.SpawnMonster(ActorSno._leah, player.Position));
        var guard = world.SpawnMonster(ActorSno._leah, player.Position);

        // Near the hero only: the check above leaves an arrow in flight in town.
        // The armed NPC may walk round the wall for a clear shot; the hero's companions stay beside the hero.
        var shot = s.WaitUntil(() => world.Actors.Values.OfType<Projectile>().Any(p =>
            Math.Abs(p.Position.X - player.Position.X) < 100f && Math.Abs(p.Position.Y - player.Position.Y) < 100f &&
            (p.Context?.User != guard || !world.HasClearShot(guard.Position, monster.Position))), TimeSpan.FromSeconds(8));
        var ok = Scenarios.Expect(!shot, "a hireling, a follower and an armed NPC hold their fire at a monster behind a wall");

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
