using System.Collections.Concurrent;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
    public partial class ActI
    {
        const int SkeletonKing = 72061;

        // Scene markers: TemplarIntro_TyraelHoleVantage and TemplarIntro_CrossroadLoc, TemplarIntro_ApproachingEndFight.
        const int StashHall = 91612, JondarsHall = 32993;
        static readonly Vector3D AboveThePit = new(105.65f, 162.41f, 0f), Crossroad = new(168.2f, 98.35f, 0f), BeforeTheWall = new(140.63f, 105.42f, 0f);

        bool _jondarFell;

        static Vector3D PlaceIn(World world, int scene, Vector3D marker) =>
            world.Scenes.Values.First(s => s.SceneSNO.Id == scene).Position + marker;

        void CultistsHoldTheWarrior(World level, Actor warrior)
        {
            var captors = new ConcurrentDictionary<uint, byte>(Prisoners.Select(cultist => cultist.GlobalID).Distinct().ToDictionary(id => id, _ => (byte)0));
            var killed = 0;
            foreach (var cultist in Prisoners.Distinct())
                // "Your magic is weakening..."
                cultist.OnKilled = () => { if (++killed == captors.Count / 2) StartConversation(level, 104782); };
            WhenHeroNears(level, warrior.Position, 45f, () => StartConversation(level, 104695));
            ListenKill(ActorSno._triunecultist_a_templar, captors.Count, new RunScript(() =>
            {
                ListenConversation(103964, new LaunchConversation(104033));
                StartConversation(level, 103964);
                OfferQuestTalk(ActorSno._templarnpc_imprisoned, new Advance(), 104408);
                RefreshTalk(level);
            }), WorldSno.a1trdun_level05_templar, targetIds: captors);
        }

        void WarriorLeadsToHisGear(World level)
        {
            AddUniqueFollower(level, ActorSno._templarnpc_imprisoned);
            StartConversation(level, 144816);
            WhenHeroNears(level, PlaceIn(level, StashHall, AboveThePit), 30f, () => StartConversation(level, 104474));
            WhenHeroNears(level, PlaceIn(level, StashHall, Crossroad), 25f, () => StartConversation(level, 104627));
        }

        void TemplarHuntsJondar(World level)
        {
            FollowerBecomes(level, ActorSno._templarnpc_imprisoned, ActorSno._templarnpc);
            StartConversation(level, 168278);
            ListenConversation(104877, new LaunchConversation(105561));
            // "But the will of a templar is stronger."
            ListenConversation(105561, new RunScript(() =>
            {
                foreach (var wall in level.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door).Where(wall => wall.Position.Z > -23f)) BreakBoneWall(wall);
            }));
            WhenHeroNears(level, PlaceIn(level, JondarsHall, BeforeTheWall), 25f, () => StartConversation(level, 104877));
            if (level.GetActorBySNO(ActorSno._adventurer_d_templarintrounique) is { } jondar)
                WhenHeroNears(level, jondar.Position, 50f, () => StartConversation(level, 168282));
        }

        static void BreakBoneWall(Actor wall)
        {
            wall.PlayAnimation(11, AnimationSno.trdun_cath_bonewall_a_death);
            wall.Attributes[GameAttributes.Deleted_On_Server] = true;
            wall.Attributes[GameAttributes.Could_Have_Ragdolled] = true;
            wall.Attributes.BroadcastChangedIfRevealed();
            wall.Destroy();
        }
    }
}
