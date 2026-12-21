using System;
using System.Linq;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.GameServer.CommandManager;

[CommandGroup("tp", "Transfers your character to another world: !tp <worldSno> [x y].", inGameOnly: true)]
public class TeleportCommand : CommandGroup
{
    [DefaultCommand(inGameOnly: true)]
    public string Portal(string[] @params, BattleClient invokerClient)
    {
        if (@params != null && @params.Any())
        {
            int.TryParse(@params[0], out var worldId);

            if (worldId == 0)
                return "Invalid arguments. Type 'help tp' to get help.";

            if (!MPQStorage.Data.Assets[SNOGroup.Worlds].ContainsKey(worldId))
                return "There exist no world with SNOId: " + worldId;

            var world = invokerClient.InGameClient.Game.GetWorld((WorldSno)worldId);

            if (world == null)
                return "Can't teleport you to world with snoId " + worldId;

            var position = world.StartingPoints.First().Position;
            if (@params.Length >= 3 && float.TryParse(@params[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) &&
                float.TryParse(@params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y))
            {
                position = world.NearestWalkable(x, y, 0f, 40f) ?? new Core.Types.Math.Vector3D(x, y, position.Z);
            }

            invokerClient.InGameClient.Player.ArriveAt(world, position);
            return $"Teleported to: {MPQStorage.Data.Assets[SNOGroup.Worlds][worldId].Name} [id: {worldId}]";
        }

        return "Invalid arguments. Type 'help tp' to get help.";
    }
}
