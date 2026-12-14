using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.Core.Helpers.Math;
using GameBalance = DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DiIiS_NA.GameServer.CommandManager;

[CommandGroup("spawn", "Spawns a mob.\nUsage: spawn [actorSNO] [amount]", Account.UserLevels.GM)]
public class SpawnCommand : CommandGroup
{
    [DefaultCommand(inGameOnly: true)]
    public string Spawn(string[] @params, BattleClient invokerClient)
    {
        if (invokerClient == null)
            return "You cannot invoke this command from console.";

        if (invokerClient.InGameClient == null)
            return "You can only invoke this command while in-game.";

        var player = invokerClient.InGameClient.Player;
        var actorSNO = 6652; /* zombie */
        var amount = 1;

        /*
        if (@params != null)
        {
            if (!Int32.TryParse(@params[0], out amount))
                amount = 1;

            if (amount > 100) amount = 100;

            if (@params.Count() > 1)
                if (!Int32.TryParse(@params[1], out actorSNO))
                    actorSNO = 6652;
        }
        */
        if (@params != null)
        {
            if (!int.TryParse(@params[0], out actorSNO))
                actorSNO = 6652;


            if (@params.Length > 1)
                if (!int.TryParse(@params[1], out amount))
                    amount = 1;
            if (amount > 100) amount = 100;
        }

        for (var i = 0; i < amount; i++)
        {
            var position = new Vector3D(player.Position.X + (float)RandomHelper.NextDouble() * 20f,
                player.Position.Y + (float)RandomHelper.NextDouble() * 20f,
                player.Position.Z);

            var monster = player.World.SpawnMonster((ActorSno)actorSNO, position);
        }

        return $"Spawned {amount} mobs with ActorSNO: {(ActorSno)actorSNO}";
    }

    [Command("elite", "Spawns an elite pack with the given affix (a Rare and two minions, or three Champions for a\n" +
                      "champion-only affix), 15 yards from you.\nUsage: spawn elite <affix name> [actorSNO]", Account.UserLevels.GM, inGameOnly: true)]
    public string Elite(string[] @params, BattleClient invokerClient)
    {
        var player = invokerClient?.InGameClient?.Player;
        if (player?.World == null)
            return "You can only invoke this command while in-game.";
        if (@params == null || @params.Length == 0)
            return "Usage: spawn elite <affix name> [actorSNO]";

        var words = @params.ToList();
        var actorSno = ActorSno._zombie_a;
        if (words.Count > 1 && int.TryParse(words[^1], out var sno))
        {
            actorSno = (ActorSno)sno;
            words.RemoveAt(words.Count - 1);
        }
        var name = string.Join(" ", words);
        var def = MonsterAffixGenerator.AllRandomAffixes.Concat(new[] { MonsterAffixGenerator.FindAffix(name) })
            .FirstOrDefault(a => a != null && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
        if (def == null)
            return $"No affix '{name}'. Affixes: {string.Join(", ", MonsterAffixGenerator.AllRandomAffixes.Select(a => a.Name))}";

        var world = player.World;
        var champions = def.MonsterAffix == GameBalance.MonsterAffix.Champions;
        var groupId = FastRandom.Instance.Next();
        List<Affix> packAffixes = null;
        lock (world.Game.UpdateLock)
        {
            var angle = (float)(FastRandom.Instance.NextDouble() * Math.PI * 2);
            for (var n = 0; n < 3; n++)
            {
                var a = angle + n * 0.35f;
                var position = new Vector3D(player.Position.X + 15f * (float)Math.Cos(a), player.Position.Y + 15f * (float)Math.Sin(a), player.Position.Z);
                var z = world.GetZForLocation(position, float.NaN);
                if (!float.IsNaN(z)) position.Z = z;

                GSSystem.ActorSystem.Monster monster = champions ? new Champion(world, actorSno, new TagMap())
                    : n == 0 ? new Rare(world, actorSno, new TagMap()) : new RareMinion(world, actorSno, new TagMap());
                monster.GroupId = groupId;
                monster.EnterWorld(position);
                if (n == 0)
                    packAffixes = MonsterAffixGenerator.Generate(monster, MonsterAffixGenerator.AffixCount(monster), def.Name);
                else
                    MonsterAffixGenerator.CopyAffixes(monster, packAffixes);
            }
        }
        return $"Spawned a {(champions ? "champion" : "rare")} {actorSno} pack: {string.Join(", ", packAffixes.Select(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)?.Name).Where(x => x != null && !MonsterAffixGenerator.IsMarkerAffix(MonsterAffixGenerator.FindAffix(x).Hash)))}";
    }
}