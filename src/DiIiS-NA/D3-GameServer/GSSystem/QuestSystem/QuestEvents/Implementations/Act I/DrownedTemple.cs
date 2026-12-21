using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using System;
using System.Collections.Generic;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
    class DrownedTemple1 : QuestEvent
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public DrownedTemple1()
			: base(0)
		{

		}

		public override void Execute(MapSystem.World world)
		{
			var DrownedTempleWorld = world.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);

            List<uint> SkeletonsList = new List<uint> { };
            List<uint> Skeletons2List = new List<uint> { };

            var AllSkeletons1 = DrownedTempleWorld.GetActorsBySNO(ActorSno._skeletonarcher_b, ActorSno._shield_skeleton_b, ActorSno._skeletonsummoner_b);
			var AllSkeletons3 = DrownedTempleWorld.GetActorsBySNO(ActorSno._skeleton_b);
			var AllSkeletons5 = DrownedTempleWorld.GetActorsBySNO(ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton);
            Vector3D PositionBoss = null;

            #region Spawn encounter wave
            foreach (var Skelet in AllSkeletons1)
            {
                DrownedTempleWorld.SpawnMonster(ActorSno._skeleton_b, Skelet.Position);
                Skelet.Destroy();
            }
            foreach (var Skelet in AllSkeletons3)
            {

            }
            foreach (var Skelet in AllSkeletons5)
            {
                Skelet.Destroy();
            }

            #endregion

            PositionBoss = new Vector3D(292f, 275f, -76f);

		}

        private bool OnKillListener(List<uint> monstersAlive, MapSystem.World world)
        {
            int monstersKilled = 0;
            var monsterCount = monstersAlive.Count;

            while (monstersKilled != monsterCount)
            {
                for (int i = monstersAlive.Count - 1; i >= 0; i--)
                {
                    if (world.HasMonster(monstersAlive[i]))
                    {

                    }
                    else
                    {
                        Logger.Debug(monstersAlive[i] + " killed");
                        monstersAlive.RemoveAt(i);
                        monstersKilled++;
                    }
                }
            }
            return true;
        }

        private bool StartConversation(MapSystem.World world, Int32 conversationId)
		{
			foreach (var player in world.Players)
			{
				player.Value.Conversations.StartConversation(conversationId);
			}
			return true;
		}
	}

    class DrownedTemple2 : QuestEvent
    {
        private static readonly Logger Logger = LogManager.CreateLogger();

        public DrownedTemple2()
            : base(0)
        {

        }

        public override void Execute(MapSystem.World world)
        {
            var DrownedTempleWorld = world.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);

            List<uint> SkeletonsList = new List<uint> { };
            List<uint> Skeletons2List = new List<uint> { };

            var PositionBoss = new Vector3D(292f, 275f, -76f);

            var AllTablets = DrownedTempleWorld.GetActorsBySNO(ActorSno._a1dun_caves_nephalem_altar_tablet_a);
            foreach (var Tablet in AllTablets)
            {
                Tablet.PlayAnimation(5, (AnimationSno)Tablet.AnimationSet.TagMapAnimDefault[AnimationSetKeys.Opening]);
                DrownedTempleWorld.BroadcastIfRevealed(plr => new SetIdleAnimationMessage
                {
                    ActorID = Tablet.DynamicID(plr),
                    AnimationSNO = AnimationSetKeys.Open.ID,
                }, Tablet);
            }

            var actorSnos = new ActorSno[]
            {
                ActorSno._nephalem_ghost_a_drownedtemple_martyr1_skeleton,
                ActorSno._nephalem_ghost_a_drownedtemple_martyr2_skeleton,
                ActorSno._nephalem_ghost_a_drownedtemple_martyr3_skeleton
            };

            for (var i = 0; i < actorSnos.Length; i++)
            {
                var sno = actorSnos[i];
                DrownedTempleWorld.SpawnMonster(sno, AllTablets[i].Position);
                var actor = DrownedTempleWorld.GetActorBySNO(sno);
                actor.Attributes[GameAttributes.Quest_Monster] = true;
                Skeletons2List.Add(actor.GlobalID);
            }

            StartConversation(DrownedTempleWorld, 133356);

            world.Game.QuestManager.Advance();
        }

        private bool StartConversation(MapSystem.World world, Int32 conversationId)
        {
            foreach (var player in world.Players)
            {
                player.Value.Conversations.StartConversation(conversationId);
            }
            return true;
        }
    }
}
