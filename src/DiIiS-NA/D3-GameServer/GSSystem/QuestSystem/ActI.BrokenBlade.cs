using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Hireling;
using Actor = DiIiS_NA.GameServer.GSSystem.ActorSystem.Actor;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using Scene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
    public partial class ActI
    {
        const int BrokenBlade = 72738;

        void InStep(WorldSno world, int quest, int step, Action<World> action) => Game.AddOnLoadWorldAction(world, () =>
        {
            if (Game.CurrentQuest == quest && Game.CurrentStep == step) action(Game.GetWorld(world));
        });

        // A step of a fight ends with the last of its monsters, whatever kind each one is.
        static void WhenAllDie(IEnumerable<Actor> actors, Action won)
        {
            var fighters = actors.OfType<Living>().ToList();
            var left = fighters.Count;
            foreach (var fighter in fighters)
            {
                fighter.Attributes[GameAttributes.Quest_Monster] = true;
                fighter.Attributes.BroadcastChangedIfRevealed();
                fighter.OnKilled += () => { if (--left == 0) won(); };
            }
            if (left == 0) won();
        }

        #region The Old Mill

        const int OldMillScene = 78212;
        const float ScoundrelGateWalkSpeed = 0.30f;
        const float ScoundrelHillRunSpeed = 0.35f;

        // Scene markers: Scoundrel_GateLoc, Scoundrel_AmbPoint, Farm_Entrance_Gate, Wave01Spawner, Wave02SpawnerA, Wave02SpawnerB and NigelSpawner.
        static readonly Vector3D ScoundrelAtGate = new(90.55f, 132.27f, 39.03f), ScoundrelInCamp = new(54.83f, 115.95f, 40.1f),
            EntranceGate = new(86.53f, 137.37f, 40f), FirstWave = new(21.84f, 108.76f, 40f), NigelsPlace = new(36.36f, 24.04f, 40f);
        static readonly Vector3D[] NigelsGang = { new(83.12f, 17.41f, 40f), new(37.97f, 21.09f, 40f) };

        SceneScript _scoundrelWalk;
        Vector3D _scoundrelGoal;

        bool IsBrokenBlade(params int[] steps) => Game.CurrentQuest == BrokenBlade && steps.Contains(Game.CurrentStep);

        static Scene OldMill(World town) => town.Scenes.Values.First(scene => scene.SceneSNO.Id == OldMillScene);

        static Door MillEntranceGate(World town)
        {
            var at = OldMill(town).Position + EntranceGate;
            return town.GetAllDoors(ActorSno._trout_tristramfield_field_gate)
                .FirstOrDefault(door => door.Visible && MovementHelpers.GetDistance(door.Position, at) < 8f);
        }

        static void OpenMillEntrance(World town)
        {
            var gate = MillEntranceGate(town);
            if (gate != null && !gate.isOpened) gate.Open();
        }

        static IEnumerable<Monster> Captors(World town) =>
            town.GetActorsBySNO(ActorSno._graverobber_b, ActorSno._graverobber_c, ActorSno._graverobber_d_npc)
                .OfType<Monster>().Where(brigand => brigand._questRange != null && !brigand.Dead);

        // The three around the girl talk first: nobody fights before that.
        static void CaptorsFight(World town, bool fight)
        {
            foreach (var brigand in Captors(town))
            {
                if (fight) brigand.Brain.Activate();
                else brigand.Brain.DeActivate();
                brigand.Attributes[GameAttributes.Untargetable] = !fight;
                brigand.Attributes[GameAttributes.Invulnerable] = !fight;
                brigand.Attributes.BroadcastChangedIfRevealed();
            }
        }

        void WalkScoundrelTo(World town, Vector3D destination, float speed, Func<bool> goesOn, Func<Vector3D> faceAtEnd, Action onArrived = null)
        {
            if (town.GetActorBySNO(ActorSno._scoundrelnpc, true) is not { } scoundrel) return;
            var target = MovementHelpers.OnGround(town, destination);

            if (_scoundrelWalk is { Finished: false } && _scoundrelGoal != null &&
                MovementHelpers.GetDistance(_scoundrelGoal, target) < 1f)
                return;

            _scoundrelWalk?.Finish();
            _scoundrelGoal = target;

            if (MovementHelpers.GetDistance(scoundrel.Position, target) < 1.5f)
            {
                _scoundrelGoal = null;
                if (faceAtEnd?.Invoke() is { } look) scoundrel.TranslateFacing(look);
                onArrived?.Invoke();
                return;
            }

            SceneScript wait = null;
            wait = new SceneScript(town, () => goesOn() && scoundrel.World == town, () =>
            {
                if (_scoundrelWalk == wait) _scoundrelGoal = null;
            });
            // His position is the end of the stretch he is on. A new one may only start from there once he has arrived.
            wait.WaitUntil(() => !scoundrel.IsWalkingScripted && town.Players.Values.Any(scoundrel.IsRevealedToPlayer))
                .Then(() =>
                {
                    var path = MovementHelpers.WalkablePath(town, scoundrel.Position, target);
                    SceneScript legs = null;
                    legs = new SceneScript(town, () => goesOn() && scoundrel.World == town, () =>
                    {
                        if (_scoundrelWalk == legs) _scoundrelGoal = null;
                    });
                    foreach (var point in path) legs.Walk(scoundrel, point, speed);
                    legs.Then(() =>
                    {
                        if (faceAtEnd?.Invoke() is { } look) scoundrel.TranslateFacing(look);
                        onArrived?.Invoke();
                    });
                    _scoundrelWalk = Game.Play(legs);
                });
            _scoundrelWalk = Game.Play(wait);
        }

        void ScoundrelWalksToGate(World town)
        {
            var mill = OldMill(town).Position;
            WalkScoundrelTo(town, mill + ScoundrelAtGate, ScoundrelGateWalkSpeed,
                () => IsBrokenBlade(88),
                () => mill + EntranceGate,
                () => Game.QuestManager.AutoSetQuestMarker());
        }

        void ScoundrelLeadsToCamp(World town)
        {
            var mill = OldMill(town).Position;
            WalkScoundrelTo(town, mill + ScoundrelInCamp, ScoundrelHillRunSpeed,
                () => IsBrokenBlade(90, 92, 94),
                () => CampFocus(town));
        }

        Vector3D CampFocus(World town)
        {
            if (Game.CurrentStep == 94)
                return town.GetActorBySNO(ActorSno._scoundrel_farmers_daughter, true)?.Position;
            return town.GetActorBySNO(ActorSno._graverobber_d_npc, true)?.Position
                ?? town.GetActorBySNO(ActorSno._scoundrel_farmers_daughter, true)?.Position;
        }

        void ScoundrelWaitsInCamp(World town)
        {
            if (town.GetActorBySNO(ActorSno._scoundrelnpc, true) is not { } scoundrel) return;
            var camp = MovementHelpers.OnGround(town, OldMill(town).Position + ScoundrelInCamp);
            var sasha = town.GetActorBySNO(ActorSno._scoundrel_farmers_daughter, true);

            if (MovementHelpers.GetDistance(scoundrel.Position, camp) < 1.5f)
            {
                _scoundrelWalk?.Finish();
                if (sasha != null) scoundrel.TranslateFacing(sasha.Position);
                return;
            }

            if (!town.Players.Values.Any(scoundrel.IsRevealedToPlayer))
            {
                _scoundrelWalk?.Finish();
                scoundrel.Position = camp;
                scoundrel.CurrentDestination = camp;
                if (sasha != null) scoundrel.SetFacingRotation(MovementHelpers.GetFacingAngle(camp, sasha.Position));
                return;
            }

            ScoundrelLeadsToCamp(town);
        }

        void BrigandsAttack(World town)
        {
            var mill = OldMill(town).Position;
            OpenMillEntrance(town);
            CaptorsFight(town, true);
            WhenAllDie(Captors(town).Concat(Brigands(town, mill + FirstWave, 5)).ToList(), () => NigelAttacks(town));
            ScoundrelLeadsToCamp(town);
        }

        void NigelAttacks(World town)
        {
            var mill = OldMill(town).Position;
            var nigel = town.SpawnMonster(ActorSno._graverobber_c_nigel, mill + NigelsPlace);
            if (nigel is Living leader) leader.OnKilled += () => StartConversation(town, 141765);
            StartConversation(town, 174043);
            WhenAllDie(NigelsGang.SelectMany(place => Brigands(town, mill + place, 2)).Append(nigel).ToList(), () =>
            {
                // "This isn't over. The rest of the Thieves Guild will find you..."
                if (Said(141765)) Game.QuestManager.Advance();
                else ListenConversation(141765, new Advance());
            });
        }

        static List<Actor> Brigands(World town, Vector3D place, int count) => Enumerable.Range(0, count)
            .Select(i => town.SpawnMonster(i % 2 == 0 ? ActorSno._graverobber_b : ActorSno._graverobber_c,
                PowerSystem.Implementations.MonsterAffixHelpers.WalkableNear(town, place, 0f, 6f)))
            .Where(brigand => brigand != null).ToList();

        void ScoundrelComesAlong(World town)
        {
            AddUniqueFollower(town, ActorSno._scoundrelnpc);
            // The one "near the Drowned Temple": the area has more of them.
            var temple = town.GetActorBySNO(ActorSno._ghostknight1_festering).Position;
            var waypoint = town.GetActorsBySNO(ActorSno._waypoint).MinBy(w => MovementHelpers.GetDistance(w.Position, temple));
            ActiveArrow(waypoint);
            ListenConversation(223934, new RunScript(ScoundrelAsksToJoin));
            WhenHeroNears(town, waypoint.Position, 20f, () => StartConversation(town, 223934));
        }

        void ScoundrelAsksToJoin()
        {
            foreach (var player in Game.Players.Values)
            {
                if (player.HirelingScoundrelUnlocked) continue;
                player.HirelingScoundrelUnlocked = true;
                player.InGameClient.SendMessage(new HirelingNewUnlocked { NewClass = 2 });
                player.GrantAchievement(74987243307147);
            }
            Game.QuestManager.Advance();
            var party = Game.Players.Count > 1;
            foreach (var player in Game.Players.Values)
                player.InGameClient.SendMessage(party ? new HirelingNoSwapMessage { NewClass = 2 } : new HirelingSwapMessage { NewClass = 2 });
        }

        #endregion

        #region The Drowned Temple

        const int MaghdaTauntConv = 198925;
        const int MaghdaAmbushConv = 133487;
        const int MaghdaPhaseOutEffect = 168249;

        // Scene markers of trDun_Cave_Middle_RiverA (Pat) (119900): where Ezek waits, and the nine
        // ambush MarkerLocations (007..015, all facing the shard with w=0.82 and no QuestRange;
        // 001 and 002 belong to QuestRange 139807 at step 56).
        // Spawn offsets relative to 133487 onset are taken from retail footage (Pbs-B7Jci9g,
        // 01:55:47.375..01:55:57.500): the first Dark Zealot emerges as 133487 begins and the rest
        // stagger across the line's 9.42s (565 ticks), flushing immediately if the line is skipped.
        static readonly Vector3D EzeksPlace = new(289.43f, 277.37f, -76.47f);
        static readonly (Vector3D Position, float DelaySeconds)[] AmbushSpawns =
        {
            (new(198.84f, 251.00f, -73.82f), 0.0f), // MarkerLocation 011
            (new(200.41f, 257.05f, -73.78f), 1.4f), // MarkerLocation 012
            (new(204.66f, 257.01f, -73.88f), 3.0f), // MarkerLocation 010
            (new(207.17f, 241.34f, -73.87f), 3.5f), // MarkerLocation 008
            (new(209.85f, 249.09f, -73.78f), 4.0f), // MarkerLocation 007
            (new(210.83f, 237.47f, -73.87f), 4.9f), // MarkerLocation 009
            (new(213.44f, 255.83f, -73.88f), 6.8f), // MarkerLocation 013
            (new(215.18f, 243.55f, -73.88f), 8.0f), // MarkerLocation 015
            (new(216.30f, 250.24f, -73.87f), 8.5f), // MarkerLocation 014
        };

        SceneScript _templeAmbush;
        bool _templeClaimed;

        void PrepareTempleShard()
        {
            _templeAmbush?.Finish();
            _templeAmbush = null;
            _templeClaimed = false;
            ListenProximity(ActorSno._trdun_cave_swordofjustice_shard, new RunScript(MaghdaClaimsTheShard));
        }

        static void EzekAppears(World temple)
        {
            foreach (var likeness in temple.GetActorsBySNO(ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton)) likeness.Destroy();
            temple.SpawnMonster(ActorSno._nephalem_ghost_a_drownedtemple, EzeksPlace);
        }

        void EzekCallsHisBrothers(World temple)
        {
            foreach (var ezek in temple.GetActorsBySNO(ActorSno._nephalem_ghost_a_drownedtemple, ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton)) ezek.Destroy();
            var prophets = new List<Actor> { temple.SpawnMonster(ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton, EzeksPlace) };
            StartConversation(temple, 133356);

            var brothers = new[]
            {
                ActorSno._nephalem_ghost_a_drownedtemple_martyr1_skeleton,
                ActorSno._nephalem_ghost_a_drownedtemple_martyr2_skeleton,
                ActorSno._nephalem_ghost_a_drownedtemple_martyr3_skeleton,
            };
            foreach (var (tablet, brother) in temple.GetAllDoors(ActorSno._a1dun_caves_nephalem_altar_tablet_a).Zip(brothers))
            {
                tablet.Open();
                prophets.Add(temple.SpawnMonster(brother, tablet.Position));
            }
            WhenAllDie(prophets, Game.QuestManager.Advance);
        }

        void MaghdaClaimsTheShard()
        {
            if (_templeClaimed || !IsBrokenBlade(103)) return;
            _templeClaimed = true;
            var temple = Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
            QuestTriggers.Remove((int)ActorSno._trdun_cave_swordofjustice_shard);
            RevealStartsHidden(temple, ActorSno._maghda_a_tempprojection);
            foreach (var image in temple.GetActorsBySNO(ActorSno._maghda_a_tempprojection).Where(a => a.Visible && !a.Hidden))
                image.PlayAnimation(5, AnimationSno.maghdaprojection_transition_in_01);

            var ambushStarted = false;
            void StartAmbush()
            {
                if (ambushStarted || !IsBrokenBlade(103)) return;
                ambushStarted = true;
                QuestTriggers.Remove(MaghdaTauntConv);
                // Keep co-op listeners in lockstep when one hero skips 198925.
                foreach (var player in Game.Players.Values)
                    if (player.Conversations.IsOpen(MaghdaTauntConv))
                        player.Conversations.Stop(MaghdaTauntConv);
                CultAttacks(temple);
            }

            ListenConversation(MaghdaTauntConv, new RunScript(StartAmbush));
            StartConversation(temple, MaghdaTauntConv);
            if (temple.Players.IsEmpty) StartAmbush();
        }

        void CultAttacks(World temple)
        {
            var nextSpawn = 0;
            var remaining = AmbushSpawns.Length;
            var tauntEnded = false;
            var advanced = false;

            bool Taunt2Open() => Game.Players.Values.Any(p => p.Conversations.IsOpen(MaghdaAmbushConv));

            void TryAdvance()
            {
                if (advanced || !tauntEnded || remaining > 0 || !IsBrokenBlade(103)) return;
                advanced = true;
                Game.QuestManager.Advance();
            }

            void SpawnOne(int index)
            {
                var cultist = temple.SpawnMonster(ActorSno._triunecultist_a, AmbushSpawns[index].Position);
                if (cultist is Living fighter)
                {
                    fighter.Attributes[GameAttributes.Quest_Monster] = true;
                    fighter.Attributes.BroadcastChangedIfRevealed();
                    fighter.OnKilled += () =>
                    {
                        if (--remaining == 0) TryAdvance();
                    };
                }
                else if (--remaining == 0)
                {
                    TryAdvance();
                }
            }

            void FlushRemaining()
            {
                while (nextSpawn < AmbushSpawns.Length)
                    SpawnOne(nextSpawn++);
            }

            void FinishTaunt2()
            {
                if (tauntEnded || !IsBrokenBlade(103) || Taunt2Open()) return;
                tauntEnded = true;
                QuestTriggers.Remove(MaghdaAmbushConv);
                _templeAmbush?.Finish();
                FlushRemaining();
                MaghdaVanishes(temple);
                TryAdvance();
            }

            ListenConversation(MaghdaAmbushConv, new RunScript(FinishTaunt2));
            StartConversation(temple, MaghdaAmbushConv);
            // First Dark Zealot emerges as 133487 starts (retail 01:55:47.375).
            SpawnOne(nextSpawn++);

            if (!Taunt2Open())
            {
                FinishTaunt2();
                return;
            }

            var lineStartTick = Game.TickCounter;
            var script = new SceneScript(temple, () => IsBrokenBlade(103) && !tauntEnded);
            for (var i = 1; i < AmbushSpawns.Length; i++)
            {
                var spawnTick = lineStartTick + (int)MathF.Round(AmbushSpawns[i].DelaySeconds * 60f);
                script.WaitUntil(() => !Taunt2Open() || Game.TickCounter >= spawnTick)
                    .Then(() =>
                    {
                        if (!Taunt2Open()) FinishTaunt2();
                        else if (nextSpawn < AmbushSpawns.Length) SpawnOne(nextSpawn++);
                    });
            }
            script.WaitUntil(() => !Taunt2Open()).Then(FinishTaunt2);
            _templeAmbush = Game.Play(script);
        }

        static void MaghdaVanishes(World world)
        {
            foreach (var image in world.GetActorsBySNO(ActorSno._maghda_a_tempprojection).Where(image => image.Visible && !image.Hidden))
            {
                image.PlayEffectGroup(MaghdaPhaseOutEffect);
                image.FadeAway();
                image.Destroy();
            }
        }

        #endregion
    }
}
