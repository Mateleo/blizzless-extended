using DiIiS_NA.GameServer.ClientSystem;
using System;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player
{
    [Message(Opcodes.LoadCompleteMessage)]
    public class LoadCompleteMessage : GameMessage, ISelfHandler
    {

        private const int ArrivalBuffTicks = 0x7C9 - 0xC1;

        public void Handle(GameClient client)
        {
            var player = client.Player;
            var start = player.World?.Game?.TickCounter ?? 0;
            client.Player.Attributes[GameAttributes.Banter_Cooldown, 0xFFFFF] = 0x000007C9;
            client.Player.Attributes[GameAttributes.Buff_Visual_Effect, 0x20CBE] = true;
            client.Player.Attributes[GameAttributes.Buff_Visual_Effect, 0x33C40] = false;
            client.Player.Attributes[GameAttributes.Immobolize] = false;
            client.Player.Attributes[GameAttributes.Untargetable] = false;
            client.Player.Attributes[GameAttributes.CantStartDisplayedPowers] = false;
            client.Player.Attributes[GameAttributes.Buff_Icon_Start_Tick0, 0x20CBE] = start;
            client.Player.Attributes[GameAttributes.Disabled] = false;
            client.Player.Attributes[GameAttributes.Hidden] = false;
            client.Player.Attributes[GameAttributes.Buff_Icon_Count0, 0x33C40] = 0;
            client.Player.Attributes[GameAttributes.Buff_Icon_End_Tick0, 0x20CBE] = start + ArrivalBuffTicks;
            client.Player.Attributes[GameAttributes.Loading] = false;
            client.Player.Attributes[GameAttributes.Buff_Icon_End_Tick0, 0x33C40] = 0;
            client.Player.Attributes[GameAttributes.Invulnerable] = false;
            client.Player.Attributes[GameAttributes.Buff_Icon_Count0, 0x20CBE] = 1;
            client.Player.Attributes[GameAttributes.Buff_Icon_Start_Tick0, 0x33C40] = 0;

            client.Player.Attributes.BroadcastChangedIfRevealed();
            player.PlayArrivalAnimation();
            // A joining or resuming hero has missed the markers sent with the step, and the client drops those sent while it loads.
            player.World?.Game?.QuestManager.SetQuestMarkers(player);
            GSSystem.GameSystem.PilotTrace.OnLoaded(player);

            Task.Delay(TimeSpan.FromSeconds(ArrivalBuffTicks / 60.0)).ContinueWith(_ =>
            {
                if (player.Attributes[GameAttributes.Buff_Icon_Start_Tick0, 0x20CBE] != start) return;
                player.Attributes[GameAttributes.Buff_Visual_Effect, 0x20CBE] = false;
                player.Attributes[GameAttributes.Buff_Icon_Count0, 0x20CBE] = 0;
                player.Attributes[GameAttributes.Buff_Icon_Start_Tick0, 0x20CBE] = 0;
                player.Attributes[GameAttributes.Buff_Icon_End_Tick0, 0x20CBE] = 0;
                if (player.World != null) player.Attributes.BroadcastChangedIfRevealed();
            });
        }

        public override void Parse(GameBitBuffer buffer)
        {
        }

        public override void Encode(GameBitBuffer buffer)
        {
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("LoadCompleteMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
