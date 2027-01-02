using System.Diagnostics;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using Scene = DiIiS_NA.Core.MPQ.FileFormats.Scene;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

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
        // Her place as the data has it: by now she may already aim at a Risen.
        var (post, facing) = PlaceOf(inn, host.SNO);
        if (post == null) return "No marker places Leah in the inn";
        var crowded = StandBehind(s, leader, host) ?? Shooting(s, leader, host);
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

    static (Vector3D At, float Facing) PlaceOf(World world, ActorSno sno)
    {
        foreach (var scene in world.Scenes.Values)
            foreach (var set in ((Scene)MPQStorage.Data.Assets[SNOGroup.Scene][scene.SceneSNO.Id].Data).MarkerSets.Distinct())
                if (MPQStorage.Data.Assets[SNOGroup.MarkerSet].TryGetValue(set, out var asset))
                    foreach (var marker in ((MarkerSet)asset.Data).Markers)
                        if (marker.SNOHandle.Id == (int)sno)
                        {
                            var at = marker.PRTransform.Vector3D + scene.Position;
                            var turn = marker.PRTransform.Quaternion;
                            return (at, 2f * MathF.Atan2(turn.Vector3D.Z, turn.W));
                        }
        return default;
    }

    // Retail (#437): an arrow a second that hardly hurts, from where she stands while only one Risen is near and not upon
    // her; off at a run, faster than a hero, when two are; and no walk back to her place because a pillar hides the last one.
    static string Shooting(Session s, Bot leader, InteractiveNPC leah)
    {
        var inn = leah.World;
        var risen = inn.GetActorsBySNO(ActorSno._zombieskinny_a_leahinn).Where(z => !z.Dead).ToList();
        if (risen.Count < 3 || !leah.TryGetDynamicID(leader.Player, out var id)) return "Too few Risen left to see how Leah shoots";
        var lives = risen.ToDictionary(z => z, z => z.Attributes[GameAttributes.Hitpoints_Cur]);
        foreach (var z in risen) z.Disable = true;
        try
        {
            int Arrows(GameMessage since) => leader.Client.MessagesAfter(since).OfType<PlayAnimationMessage>()
                .Count(m => m.ActorID == id && m.tAnim[0].AnimationSNO == (int)AnimationSno.leah_bow_attack_01);
            List<ACDTranslateNormalMessage> Walks(GameMessage since) => leader.Client.MessagesAfter(since).OfType<ACDTranslateNormalMessage>().Where(m => m.ActorId == id).ToList();
            bool Free(Vector3D at) => inn.Nav.Walkable(at) && inn.Nav.Clearance(at) > 2f;
            var floor = Enumerable.Range(0, 60 * 60).Select(i => inn.Nav.OnGround(new Vector3D(65f + i % 60 * 1.5f, 30f + i / 60 * 1.5f, 0.1f))).Where(Free).ToList();
            float ToLeah(Vector3D at) => MovementHelpers.GetDistance(at, leah.Position);

            // Where she has room, with the others out of the way and one Risen eight units off.
            string Place(Func<Vector3D, int, bool> near, string what)
            {
                if (!s.WaitUntil(() => !leah.Walking, TimeSpan.FromSeconds(6))) return "Leah never stops running";
                lock (s.Game.UpdateLock)
                    for (var i = 0; i < risen.Count; i++)
                    {
                        var spot = floor.Where(at => near(at, i) && risen.Take(i).All(z => MovementHelpers.GetDistance(z.Position, at) > 2f)).MinBy(ToLeah);
                        if (spot == null) return $"The inn has no spot for {what}";
                        MovementAudit.Stage(risen[i], spot);
                    }
                return null;
            }

            var failure = Place((at, i) => i == 0 ? ToLeah(at) is > 7f and < 9f && inn.HasClearShot(leah.Position, at) : ToLeah(at) > 16f, "one Risen near Leah");
            if (failure != null) return failure;
            var before = risen.Sum(z => z.Attributes[GameAttributes.Hitpoints_Cur]);
            var mark = leader.Client.MarkInbox();
            Thread.Sleep(5000);
            var (arrows, steps) = (Arrows(mark), Walks(mark).Count(m => MovementHelpers.GetDistance(m.Position, leah.Position) > 1f));
            var hurt = before - risen.Sum(z => z.Attributes[GameAttributes.Hitpoints_Cur]);
            Log.Info($"Leah in the inn: {arrows} arrows in 5 s took {hurt:0.00} of {before:0.0} life, {steps} walks");
            if (steps > 0) return "Leah runs from a single Risen eight units off";
            if (arrows is < 4 or > 6) return $"Leah shot {arrows} times in 5 s, not once a second";
            if (hurt > 0.2f) return $"{arrows} of Leah's arrows took {hurt:0.0} life";

            failure = Place((at, i) => i < 2 ? ToLeah(at) is > 6.5f and < 9f : ToLeah(at) > 16f, "two Risen near Leah");
            if (failure != null) return failure;
            mark = leader.Client.MarkInbox();
            if (!s.WaitUntil(() => Walks(mark).Any(m => m.AnimationTag == (int)AnimationTags.Run), TimeSpan.FromSeconds(4))) return "Leah lets two Risen close in";
            var speed = Walks(mark).Max(m => m.MovementSpeed ?? 0f);
            if (speed is < 0.38f or > 0.47f) return $"Leah runs at {speed:0.00} units a tick, retail 0.42";

            // Away from her place, with a pillar between her and all of them.
            bool Hides(Vector3D her, Vector3D at) => MovementHelpers.GetDistance(her, at) is > 8f and < 38f && !inn.HasClearShot(her, at);
            var corner = floor.Where(her => MovementHelpers.GetDistance(her, leah.CheckPointPosition) > 10f).FirstOrDefault(her => floor.Count(at => Hides(her, at)) > 40);
            if (corner == null) return "No pillar hides anything in the inn";
            lock (s.Game.UpdateLock) MovementAudit.Stage(leah, corner);
            failure = Place((at, _) => Hides(leah.Position, at), "Risen behind a pillar");
            if (failure != null) return failure;
            mark = leader.Client.MarkInbox();
            return s.WaitUntil(() => Arrows(mark) >= 2, TimeSpan.FromSeconds(7)) ? null : "Leah finds no shot at Risen behind a pillar";
        }
        finally
        {
            lock (s.Game.UpdateLock)
                foreach (var (z, life) in lives)
                {
                    z.Disable = false;
                    if (!z.Dead) z.Attributes[GameAttributes.Hitpoints_Cur] = life;
                }
        }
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
