using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.Core.Types.Math;

namespace HeadlessPlay;

// Life per Second (#511): where it comes from, that it heals, and that nothing is left of a buff that ended.
internal static class LifeRegenChecks
{
    const float Gear = 5000f;
    const int MantraOfHealing = 373154, Brooding = 210801, Vigilant = 310626, InspiringPresence = 205546, WarCry = 375483;
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);

    public static bool Run(Options o)
    {
        var prefix = $"reg{Guid.NewGuid():N}";
        var classes = new[] { "Monk", "DemonHunter", "Crusader", "Barbarian" };
        using var s = new Session(o, classes.Select((c, i) => HostSetup.EnsureToon(o, i, c, prefix)).ToList(), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (monk, hunter, crusader, barbarian) = (s.Bots[0].Player, s.Bots[1].Player, s.Bots[2].Player, s.Bots[3].Player);
        var gate = s.Game.UpdateLock;
        var ok = Scenarios.Expect(s.Bots.All(b => Rate(b.Player) == 0), "no class regenerates life by itself at level 1");
        lock (gate) foreach (var b in s.Bots) EndgameChecks.LevelTo(b.Player, 70);
        ok &= Scenarios.Expect(s.Bots.All(b => Rate(b.Player) == 0), "nor at level 70");

        // Gear, on its own, heals what the character sheet says and shows no numbers.
        var item = Wear(s, s.Bots[3]);
        if (item == null) return false;
        ok &= Scenarios.Expect(Near(Rate(barbarian), Gear), $"an item with {Gear} Life per Second gives {Rate(barbarian):0}");
        ok &= Heals(s, barbarian, Gear) & Heals(s, crusader, 0) & PaidOnALateServer(s, barbarian);

        // A shout while the hero's stats are worked out anew, as paragon points do: it stays, and leaves nothing behind.
        float life;
        lock (gate)
        {
            barbarian.SkillSet.PassiveSkills[0] = InspiringPresence;
            life = barbarian.Attributes[GameAttributes.Hitpoints_Max_Total];
            barbarian.World.PowerManager.RunPower(barbarian, WarCry);
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => Near(Rate(barbarian), Gear + 0.03f * life), Wait), $"Inspiring Presence adds 3% of {life:0} life: {Rate(barbarian):0}");
        ok &= Scenarios.Expect(Rate(crusader) > 0, $"and reaches the heroes around ({Rate(crusader):0})");
        lock (gate) barbarian.SetAttributesByItems();
        ok &= Scenarios.Expect(Near(Rate(barbarian), Gear + 0.03f * life), $"it stays when the stats are worked out again: {Rate(barbarian):0}");
        lock (gate) foreach (var b in s.Bots) b.Player.World.BuffManager.RemoveBuffs(b.Player, InspiringPresence);
        ok &= Scenarios.Expect(Near(Rate(barbarian), Gear), $"when it ends the item's is left: {Rate(barbarian):0}");
        ok &= Scenarios.Expect(Move(s, s.Bots[3], item, EquipmentSlotId.Inventory), "the item comes off");
        ok &= Scenarios.Expect(s.Bots.All(b => Near(Rate(b.Player), 0)), $"nothing is left after it: {string.Join(" ", s.Bots.Select(b => $"{Rate(b.Player):0}"))}");

        // Mantra of Healing: once for the monk, once for an ally, and gone when the ally leaves.
        var healing = ScriptFormulaEvaluator.BalanceTable("Healing", 70);
        Vector3D home;
        lock (gate)
        {
            home = new Vector3D(monk.Position);
            crusader.Teleport(home);
            monk.World.PowerManager.RunPower(monk, MantraOfHealing);
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => Near(Rate(monk), 0.02f * healing) && Near(Rate(crusader), 0.02f * healing), Wait),
            $"Mantra of Healing gives {0.02f * healing:0}: monk {Rate(monk):0}, ally {Rate(crusader):0}");
        Thread.Sleep(2500);
        ok &= Scenarios.Expect(Near(Rate(monk), 0.02f * healing), $"and not twice to the monk ({Rate(monk):0})");
        lock (gate) monk.World.BuffManager.RemoveBuffs(monk, MantraOfHealing);
        ok &= Scenarios.Expect(s.WaitUntil(() => Near(Rate(crusader), 0) && Near(Rate(monk), 0), Wait) &&
            Near(crusader.Attributes[GameAttributes.Hitpoints_Regen_Bonus_Percent], 0), $"it ends cleanly: monk {Rate(monk):0}, ally {Rate(crusader):0}");

        // Passives and paragon points, as their tooltips say.
        lock (gate)
        {
            crusader.SkillSet.PassiveSkills[0] = Vigilant;
            crusader.SetAttributesByItems();
            crusader.SetAttributesByPassives();
        }
        ok &= Scenarios.Expect(Near(Rate(crusader), 2682, 1), $"Vigilant gives 2682 at level 70: {Rate(crusader):0}");
        ok &= Scenarios.Expect(Spend(s, s.Bots[0], "Hitpoints_Regen_Per_Second", 2) && Near(Rate(monk), 50 * 214.57f, 5), $"50 paragon points give 10728 Life per Second: {Rate(monk):0}");
        ok &= Scenarios.Expect(Spend(s, s.Bots[0], "Hitpoints_On_Hit", 3) && Near(monk.Attributes[GameAttributes.Hitpoints_On_Hit], 50 * 160.93f, 5),
            $"and 8046 Life on Hit: {monk.Attributes[GameAttributes.Hitpoints_On_Hit]:0}");

        lock (gate)
        {
            hunter.SkillSet.PassiveSkills[0] = Brooding;
            life = hunter.Attributes[GameAttributes.Hitpoints_Max_Total];
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => Near(Rate(hunter), 0.09f * life), Wait), $"Brooding reaches 9% of {life:0} life standing still: {Rate(hunter):0}");
        Thread.Sleep(2000);
        ok &= Scenarios.Expect(Near(Rate(hunter), 0.09f * life), $"and no more ({Rate(hunter):0})");
        var ended = s.Game.TickCounter + 60 * 7;
        var steps = 0;
        while (s.Game.TickCounter < ended && Rate(hunter) > 0)
        {
            lock (gate) hunter.Teleport(new Vector3D(home.X + ++steps * 0.3f, home.Y, home.Z));
            Thread.Sleep(100);
        }
        return ok & Scenarios.Expect(Near(Rate(hunter), 0), $"it is gone 5 seconds after the hero starts to move ({Rate(hunter):0})");
    }

    static float Rate(Player p) => p.Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Total];
    static bool Near(float a, float b, float by = 0.5f) => Math.Abs(a - b) <= by;

    static bool Heals(Session s, Player p, float rate)
    {
        var bot = s.Bots.Single(b => b.Player == p);
        // The seconds the setup held the game up are paid first.
        var ready = s.Game.TickCounter + 60;
        s.WaitUntil(() => s.Game.TickCounter >= ready, Wait);
        int from; float hurt;
        lock (s.Game.UpdateLock)
        {
            p.Attributes[GameAttributes.Hitpoints_Max_Bonus] += 100000;
            p.Attributes[GameAttributes.Hitpoints_Cur] = hurt = 1000;
            from = s.Game.TickCounter;
        }
        var numbers = bot.Client.Inbox.OfType<FloatingNumberMessage>().Count();
        s.WaitUntil(() => s.Game.TickCounter >= from + 300, Wait);
        float healed, seconds;
        lock (s.Game.UpdateLock)
        {
            healed = p.Attributes[GameAttributes.Hitpoints_Cur] - hurt;
            seconds = (s.Game.TickCounter - from) / 60f;
            p.Attributes[GameAttributes.Hitpoints_Max_Bonus] -= 100000;
            p.Attributes[GameAttributes.Hitpoints_Cur] = p.Attributes[GameAttributes.Hitpoints_Max_Total];
        }
        // It is paid every half second.
        return Scenarios.Expect(Math.Abs(healed - rate * seconds) <= rate * 0.5f + 1, $"a hurt {p.Toon.Class} gets {healed:0} life in {seconds:0.0} s at {rate:0} per second") &
            Scenarios.Expect(bot.Client.Inbox.OfType<FloatingNumberMessage>().Count() == numbers, "without numbers over the hero");
    }

    // Late updates add several steps to the clock at once: it then passes the half seconds without stopping on them.
    static bool PaidOnALateServer(Session s, Player p)
    {
        int longest = 0, last;
        float life;
        lock (s.Game.UpdateLock)
        {
            p.Attributes[GameAttributes.Hitpoints_Max_Bonus] += 1000000;
            life = p.Attributes[GameAttributes.Hitpoints_Cur] = 1000;
            last = s.Game.TickCounter;
        }
        var end = last + 600;
        for (var now = last; now < end;)
        {
            lock (s.Game.UpdateLock)
            {
                now = s.Game.TickCounter;
                var current = p.Attributes[GameAttributes.Hitpoints_Cur];
                longest = Math.Max(longest, now - last);
                if (current != life) (life, last) = (current, now);
                Thread.Sleep(600);
            }
            Thread.Sleep(5);
        }
        lock (s.Game.UpdateLock)
        {
            p.Attributes[GameAttributes.Hitpoints_Max_Bonus] -= 1000000;
            p.Attributes[GameAttributes.Hitpoints_Cur] = p.Attributes[GameAttributes.Hitpoints_Max_Total];
        }
        return Scenarios.Expect(longest <= 90, $"updates 600 ms late still pay every half second: {longest / 60f:0.00} s at most between two looks");
    }

    static Item Wear(Session s, Bot bot)
    {
        var player = bot.Player;
        Item helm = null;
        lock (s.Game.UpdateLock)
        {
            for (var n = 0; n < 2000 && helm == null; n++)
            {
                var item = ItemGenerator.GenerateRandomEquip(player, player.Level, 1, 1, ownerClass: player.Toon.Class, canBeUnidentified: false);
                if (item != null && player.Inventory.CheckItemSlots(item, (int)EquipmentSlotId.Helm) && item.Attributes[GameAttributes.Requirement, 67] <= player.Level)
                    helm = item;
            }
            if (helm == null) return null;
            helm.Attributes[GameAttributes.Hitpoints_Regen_Per_Second] = Gear;
            player.Inventory.PickUp(helm);
        }
        return Scenarios.Expect(s.WaitUntil(() => helm.TryGetDynamicID(player, out _), Wait) && Move(s, bot, helm, EquipmentSlotId.Helm), "the barbarian wears a helm") ? helm : null;
    }

    static bool Move(Session s, Bot bot, Item item, EquipmentSlotId slot)
    {
        var player = bot.Player;
        bot.Client.Send(new InventoryRequestMoveMessage
        {
            Id = (int)Opcodes.InventoryRequestMoveMessage,
            ItemID = item.DynamicID(player),
            Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = (int)slot, Column = 0, Row = 0 },
        });
        var gear = slot == EquipmentSlotId.Inventory ? 0 : Gear;
        return s.WaitUntil(() => Near(player.Attributes[GameAttributes.Hitpoints_Regen_Per_Second], gear), Wait);
    }

    static bool Spend(Session s, Bot bot, string name, int category)
    {
        var player = bot.Player;
        var bonus = ItemGenerator.GetParagonBonusTable(player.Toon.Class).Single(b => b.Name == name);
        lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Paragon_Bonus_Points_Available, category] = 50;
        bot.Client.Send(new SpendParagonPointsMessage { Id = (int)Opcodes.SpendParagonPointsMessage, BonusGBID = bonus.Hash, Amount = 50 });
        return s.WaitUntil(() => player.Attributes[GameAttributes.Paragon_Bonus, bonus.Hash] == 50, Wait);
    }
}
