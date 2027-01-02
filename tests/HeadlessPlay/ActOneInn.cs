using System.Diagnostics;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace HeadlessPlay;

internal static class ActOneInn
{
    const int LeahIntro = 151123;

    public static string ReachLeah(Session s)
    {
        if (s.Game.CurrentQuest != 87700 || s.Game.CurrentStep != 42)
            return $"Unexpected start: {s.Game.CurrentQuest}/{s.Game.CurrentStep}";
        var travelFailure = VisitInn(s);
        if (travelFailure != null) return travelFailure;

        var leader = s.Bot0;
        var leah = leader.Player.World.GetActorBySNO(ActorSno._leah);
        if (leah == null) return "Leah is missing from the inn";
        if (!CampaignNavigation.Approach(s, leader, leah.Position, 5f) || !leah.TryGetDynamicID(leader.Player, out var actorId))
            return "Leah is not reachable in the inn";

        var seen = leader.Client.MarkInbox();
        leader.Use(-1, leah);
        var offered = false;
        var answered = false;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(25) && leader.Client.Connected)
        {
            foreach (var message in leader.Client.MessagesAfter(seen))
            {
                seen = message;
                if (!offered && message is NPCInteractOptionsMessage menu && menu.ActorID == actorId &&
                    menu.tNPCInteraction.Any(i => i.ConversationSNO == LeahIntro))
                {
                    leader.Client.Send(new NPCSelectConversationMessage { Id = (int)Opcodes.NPCSelectConversationMessage, ConversationSNO = LeahIntro });
                    offered = true;
                }
                if (message is not PlayConvLineMessage line || line.PlayLineParams.SNOConversation != LeahIntro) continue;
                answered = true;
                Advance(leader, line);
            }
            if (answered && s.Game.CurrentQuest == 87700 && s.Game.CurrentStep == 75) return null;
            Thread.Sleep(50);
        }
        return answered ? "Leah replied, but the inn conversation did not advance the quest" : "Leah did not start the inn conversation";
    }

    public static string ClearZombies(Session s, bool fromCheckpoint = false)
    {
        if (s.Game.CurrentQuest != 87700 || s.Game.CurrentStep != 75)
            return $"Unexpected start: {s.Game.CurrentQuest}/{s.Game.CurrentStep}";
        var leader = s.Bot0;
        var seen = leader.Client.MarkInbox();
        var travelFailure = VisitInn(s);
        if (travelFailure != null) return travelFailure;
        var answered = false;
        if (fromCheckpoint || s.Options.ActOneStep == 75)
        {
            var leah = leader.Player.World.GetActorBySNO(ActorSno._leah);
            if (leah == null || !CampaignNavigation.Approach(s, leader, leah.Position, 5f))
                return "Could not walk to Leah from the inn checkpoint";
        }
        var inn = leader.Player.World;
        var talkative = inn.Actors.Values.OfType<InteractiveNPC>()
            .Where(n => n.Visible && n.Attributes[GameAttributes.NPC_Has_Interact_Options, leader.Player.PlayerIndex]).ToArray();
        if (talkative.Length > 0) return $"During the fight the hero can still talk to {string.Join(", ", talkative.Select(n => n.SNO))}";
        var barkeep = inn.GetActorBySNO(ActorSno._trout_barkeep);
        var clicked = leader.Client.MarkInbox();
        leader.Use(-1, barkeep);
        Thread.Sleep(500);
        if (leader.Client.MessagesAfter(clicked).Any(m => m is OpenTradeWindowMessage or NPCInteractOptionsMessage))
            return "The barkeep trades during the fight";

        void Hear()
        {
            foreach (var message in leader.Client.MessagesAfter(seen))
            {
                seen = message;
                if (message is not PlayConvLineMessage line || line.PlayLineParams.SNOConversation != 151156) continue;
                answered = true;
                Advance(leader, line);
            }
        }
        var host = (InteractiveNPC)inn.GetActorBySNO(ActorSno._leah);
        var post = new Vector3D(host.Position.X, host.Position.Y, host.Position.Z);
        var facing = host.FacingAngle;
        var crowded = StandBehind(s, leader, host);
        if (crowded != null) return crowded;

        var failure = ActOne.Fight(s, 46, Hear, false, TimeSpan.FromSeconds(40), false, ActorSno._zombieskinny_a_leahinn);
        if (failure != null) return failure;
        if (!s.WaitUntil(() => { Hear(); return answered; }, TimeSpan.FromSeconds(5))) return "The barkeep says nothing after the fight";
        if (!s.WaitUntil(() => MovementHelpers.GetDistance(host.Position, post) < 2f, TimeSpan.FromSeconds(10)))
            return $"Leah did not go back to her place after the fight: {MovementHelpers.GetDistance(host.Position, post):0.0} off";
        if (!s.WaitUntil(() => MathF.Abs(MathF.IEEERemainder(host.FacingAngle - facing, MathF.PI * 2f)) < 0.3f, TimeSpan.FromSeconds(5)))
            return $"Leah is back at her place but faces {host.FacingAngle:0.00} instead of {facing:0.00}";
        return s.WaitUntil(() => host.Attributes[GameAttributes.Conversation_Icon, leader.Player.PlayerIndex] == 2, TimeSpan.FromSeconds(5))
            ? null : "Leah has no quest icon after the fight";
    }

    // The hero backs off behind Leah, so the Risen walk up through her place. She has to give ground, and none of them
    // may stay standing in her (#331).
    static string StandBehind(Session s, Bot leader, InteractiveNPC leah)
    {
        List<Actor> Risen() => leah.World.GetActorsBySNO(ActorSno._zombieskinny_a_leahinn)
            .Where(z => z.Attributes[GameAttributes.Hitpoints_Cur] > 0).ToList();
        var risen = Risen();
        if (risen.Count == 0) return "No Risen in the inn";
        var from = new Vector2F(risen.Average(z => z.Position.X), risen.Average(z => z.Position.Y));
        var post = new Vector3D(leah.Position.X, leah.Position.Y, leah.Position.Z);
        var away = MathF.Atan2(post.Y - from.Y, post.X - from.X);
        var behind = (from distance in new[] { 12f, 10f, 8f }
                      from turn in new[] { 0f, 0.5f, -0.5f, 1f, -1f, 1.5f, -1.5f }
                      let spot = new Vector3D(post.X + MathF.Cos(away + turn) * distance, post.Y + MathF.Sin(away + turn) * distance, post.Z)
                      where MovementHelpers.IsWalkableLine(leah.World, post, spot)
                      select spot).FirstOrDefault();
        if (behind == null || !CampaignNavigation.Approach(s, leader, behind, 2f)) return "The hero could not back off behind Leah";
        Log.Info($"Leah in the inn: Leah {post.X:0},{post.Y:0}, Risen {from.X:0},{from.Y:0}, hero {leader.Player.Position.X:0},{leader.Player.Position.Y:0}");

        // None may fall to her bow before she has to run.
        var lives = risen.ToDictionary(z => z, z => (Max: z.Attributes[GameAttributes.Hitpoints_Max], Cur: z.Attributes[GameAttributes.Hitpoints_Cur]));
        lock (s.Game.UpdateLock)
            foreach (var z in risen) z.Attributes[GameAttributes.Hitpoints_Cur] = z.Attributes[GameAttributes.Hitpoints_Max] = 1e6f;

        var closest = float.MaxValue;
        var stepped = 0f;
        var mark = leader.Client.MarkInbox();
        var pressed = 0;
        var longest = 0;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(8) && Risen().Count > 0)
        {
            var gap = Risen().Select(z => MovementHelpers.GetDistance(z.Position, leah.Position)).DefaultIfEmpty(float.MaxValue).Min();
            closest = MathF.Min(closest, gap);
            stepped = MathF.Max(stepped, MovementHelpers.GetDistance(leah.Position, post));
            pressed = gap < 4f ? pressed + 1 : 0;
            longest = Math.Max(longest, pressed);
            Thread.Sleep(100);
        }
        lock (s.Game.UpdateLock)
            foreach (var (z, life) in lives)
                if (!z.Dead) (z.Attributes[GameAttributes.Hitpoints_Max], z.Attributes[GameAttributes.Hitpoints_Cur]) = life;
        Log.Info($"Leah in the inn: closest Risen {closest:0.0}, under 4 units for {longest / 10f:0.0} s, she stepped {stepped:0.0}");
        // Retail (#437): she runs clear across the room, she doesn't back off a step at a time.
        leah.TryGetDynamicID(leader.Player, out var id);
        var runs = leader.Client.MessagesAfter(mark).OfType<ACDTranslateNormalMessage>()
            .Where(m => m.ActorId == id && m.AnimationTag == (int)AnimationTags.Run && m.MovementSpeed > 0.3f).ToList();
        if (closest < 9f && runs.Count == 0) return "Leah never ran from the Risen";
        if (closest < 9f && stepped < 15f) return $"Leah never got farther than {stepped:0.0} units from her place";
        if (longest > 15) return $"A Risen stood {closest:0.0} units from Leah for {longest / 10f:0.0} s";
        return closest < 9f && stepped < 3f ? $"A Risen came within {closest:0.0} units and Leah never stepped back" : null;
    }

    static string VisitInn(Session s)
    {
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            if (player.World.SNO == WorldSno.trout_tristram_inn) continue;
            var portal = player.World.Actors.Values.OfType<Portal>()
                .Where(p => p.Destination?.WorldSNO == (int)WorldSno.trout_tristram_inn && p.Visible && !p.Hidden)
                .OrderBy(p => MovementHelpers.GetDistance(player.Position, p.Position)).FirstOrDefault();
            if (portal == null) return "No visible portal leads to the Tristram Inn";
            if (!CampaignNavigation.Approach(s, bot, portal.Position, 5f) || !portal.TryGetDynamicID(player, out _))
                return $"{bot.Name} could not walk to the inn door";
            var before = bot.Client.MarkInbox();
            bot.Use(-1, portal);
            if (!s.WaitUntil(() => bot.InWorld && player.World.SNO == WorldSno.trout_tristram_inn &&
                    bot.Client.MessagesAfter(before).OfType<EnterWorldMessage>().Any(m => m.WorldSNO == (int)WorldSno.trout_tristram_inn),
                    TimeSpan.FromSeconds(10)))
                return $"{bot.Name} used {portal.SNO} but did not enter the inn";
            if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        }
        return null;
    }

    static void Advance(Bot bot, PlayConvLineMessage line) => bot.Client.Send(new AdvanceConvMessage
    {
        Id = (int)Opcodes.AdvanceConvMessage,
        SNOConversation = line.PlayLineParams.SNOConversation,
        PlayLineParamsId = line.PlayLineParams.LineID,
    });
}
