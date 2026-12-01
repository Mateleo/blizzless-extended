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

            // Optional x y: that spot of the world, at its ground height. A spot nothing walks on (a wall, a roof, a
            // cliff) has no height: take the nearest walkable one within 40 units, else the spot at the start point's
            // height. Kept at that height, the hero stood inside the scenery and the client drew nothing around him.
            var position = world.StartingPoints.First().Position;
            if (@params.Length >= 3 && float.TryParse(@params[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) &&
                float.TryParse(@params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y))
            {
                var spot = new Core.Types.Math.Vector3D(x, y, position.Z);
                for (var r = 0f; r <= 40f; r += 2.5f)
                {
                    var found = false;
                    var steps = r == 0f ? 1 : (int)(r * 2.5f);
                    for (var i = 0; i < steps && !found; i++)
                    {
                        var a = i * 2 * System.Math.PI / steps;
                        var at = new Core.Types.Math.Vector3D(x + r * (float)System.Math.Cos(a), y + r * (float)System.Math.Sin(a), 0);
                        var z = world.GetZForLocation(at, float.NaN);
                        if (float.IsNaN(z)) continue;
                        spot = new Core.Types.Math.Vector3D(at.X, at.Y, z);
                        found = true;
                    }
                    if (found) break;
                }
                position = spot;
            }

            // As a portal does: show the loading screen while the client loads the new world.
            if (world != invokerClient.InGameClient.Player.World)
            {
                invokerClient.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Base.SimpleMessage(MessageSystem.Opcodes.LoadingWarping));
                invokerClient.InGameClient.Player.ChangeWorld(world, position);
            }
            else
                invokerClient.InGameClient.Player.Teleport(position);

            var proximity = new System.Drawing.RectangleF(invokerClient.InGameClient.Player.Position.X - 1f,
                invokerClient.InGameClient.Player.Position.Y - 1f, 2f, 2f);
            var scenes =
                invokerClient.InGameClient.Player.World.QuadTree.Query<GSSystem.MapSystem.Scene>(proximity);
            if (scenes.Count == 0) return ""; // cork (is it real?)

            var scene = scenes[0]; // Parent scene /fasbat

            if (scenes.Count == 2) // What if it's a subscene?
                if (scenes[1].ParentChunkID != 0xFFFFFFFF)
                    scene = scenes[1];

            var levelArea = scene.Specification.SNOLevelAreas[0];

            // Entering the level area, as through a portal: main-quest, side-quest and global triggers.
            var game = invokerClient.InGameClient.Player.World.Game;
            foreach (var triggers in new[] { game.QuestProgress.QuestTriggers, game.SideQuestProgress.QuestTriggers,
                         game.SideQuestProgress.GlobalQuestTriggers })
                if (triggers.TryGetValue(levelArea, out var trigger) && trigger.TriggerType == QuestStepObjectiveType.EnterLevelArea)
                    try
                    {
                        trigger.QuestEvent.Execute(invokerClient.InGameClient.Player.World);
                    }
                    catch
                    {
                    }

            foreach (var bounty in invokerClient.InGameClient.Player.World.Game.QuestManager.Bounties)
                bounty.CheckLevelArea(levelArea);
            return $"Teleported to: {MPQStorage.Data.Assets[SNOGroup.Worlds][worldId].Name} [id: {worldId}]";
        }

        return "Invalid arguments. Type 'help tp' to get help.";
    }
}