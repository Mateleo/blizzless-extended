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

        // Scene markers of trDun_Cave_Middle_RiverA: where Ezek waits, and the ground around the shard.
        static readonly Vector3D EzeksPlace = new(289.43f, 277.37f, -76.47f);
        static readonly Vector3D[] AmbushPlaces =
        {
            new(209.85f, 249.09f, -73.78f), new(207.17f, 241.34f, -73.87f), new(202.38f, 238.83f, -73.8f), new(205.27f, 250.34f, -73.8f),
            new(204.66f, 257.01f, -73.8f), new(198.84f, 251f, -73.8f), new(213.44f, 255.83f, -73.8f), new(210.83f, 237.47f, -73.8f),
        };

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
            var temple = Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
            QuestTriggers.Remove((int)ActorSno._trdun_cave_swordofjustice_shard);
            RevealStartsHidden(temple, ActorSno._maghda_a_tempprojection);
            ListenConversation(198925, new LaunchConversation(133487));
            // "Fill this temple with their blood!"
            ListenConversation(133487, new RunScript(() => CultAttacks(temple)));
            StartConversation(temple, 198925);
        }

        void CultAttacks(World temple)
        {
            QuestTriggers.Clear();
            MaghdaVanishes(temple);
            WhenAllDie(AmbushPlaces.Select((place, i) => temple.SpawnMonster(i % 3 == 2 ? ActorSno._triunesummoner_a : ActorSno._triunecultist_a, place)).ToList(),
                Game.QuestManager.Advance);
        }

        static void MaghdaVanishes(World world)
        {
            foreach (var image in world.GetActorsBySNO(ActorSno._maghda_a_tempprojection).Where(image => image.Visible && !image.Hidden))
            {
                image.FadeAway();
                image.Destroy();
            }
        }

        #endregion
    }
}
