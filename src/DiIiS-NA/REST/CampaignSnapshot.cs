using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using System.Collections.Generic;
using System.Text.Json;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace DiIiS_NA.REST;

public static class CampaignSnapshot
{
    public static string Capture(Player player)
    {
        var world = player.World;
        if (world == null || player.BetweenWorlds) return null;
        var game = world.Game;
        var quest = game.CurrentQuest;
        var step = game.CurrentStep;
        var tick = game.TickCounter;
        var atGate = false;
        var origin = player.Position;
        if (origin == null || (origin.X == 0 && origin.Y == 0)) return null;
        var actors = new List<object>();
        foreach (var pair in world.Actors)
        {
            var a = pair.Value;
            // In sight of it: Leah may say the line that ends the step from 70 units away.
            if (a.SNO == ActorSno._trout_oldtristram_exit_gate && a.Position != null &&
                MovementHelpers.GetDistance(origin, a.Position) <= 100) atGate = true;
            // The people from the carts of Caldeum share their looks: two alike are no duplicate companion.
            var escort = a is Minion { QuestFollower: true } and not Refugee;
            if (!escort && a is not NPC && a is not Monster) continue;
            var pos = a.Position;
            if (pos == null || a.World != world) continue;
            var known = a.TryGetDynamicID(player, out var dynamicId);
            if (!known && !escort && MovementHelpers.GetDistance(origin, pos) > 100) continue;
            var goal = a.CurrentDestination;
            actors.Add(new {
                id = pair.Key, sno = a.SNO.ToString(), known, dynamicId, range = a._questRange?.Header.SNOId,
                visible = a.Visible && !a.Hidden, dead = a.Dead,
                npc = a is NPC, escort, owner = (a as Minion)?.Master?.GlobalID,
                attack = (a as Minion)?.LastAttackTick,
                scripted = a.IsWalkingScripted,
                action = (a as Living)?.Brain?.CurrentAction?.GetType().Name,
                goal = goal == null ? null : new[] { goal.X, goal.Y, goal.Z },
                x = pos.X, y = pos.Y, z = pos.Z
            });
        }
        if (player.World != world || player.BetweenWorlds || game.CurrentQuest != quest || game.CurrentStep != step)
            return null;
        return JsonSerializer.Serialize(new {
            time = System.Environment.TickCount64, tick, game = game.GameId, act = game.CurrentAct,
            quest, step, atGate, skipped = game.LastCinematicSkipTick, world = world.SNO.ToString(),
            hero = player.Toon.Name, player = player.GlobalID, x = origin.X, y = origin.Y, z = origin.Z, actors
        });
    }
}
