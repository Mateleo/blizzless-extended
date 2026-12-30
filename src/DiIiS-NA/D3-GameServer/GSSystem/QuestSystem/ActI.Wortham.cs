using System.Collections.Concurrent;
using System.Linq;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
    public partial class ActI
    {
        const int DoomInWortham = 73236;

        // Leah comes along from New Tristram until the village is saved. Wortham has a Leah of its own, who takes over at the ferry.
        void LeahEscortsToWortham()
        {
            bool Escorts() => Game.CurrentQuest == DoomInWortham && Game.CurrentStep is 34 or 20 or 59 or 11 or 16 or 63;
            Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
            {
                if (Escorts() && !HasFollower(ActorSno._leah_in_wortham)) AddUniqueFollower(Game.GetWorld(WorldSno.trout_town), ActorSno._leah);
            });
            Game.AddOnLoadWorldAction(WorldSno.trout_townattack, () =>
            {
                if (Escorts()) FollowerBecomes(Game.GetWorld(WorldSno.trout_townattack), ActorSno._leah, ActorSno._leah_in_wortham);
            });
        }

        bool IsBerserkerFight() => Game.CurrentQuest == DoomInWortham && Game.CurrentStep == 16;

        // Urzel is dead and Leah hears something coming. On retail the three berserkers rise side by side 4.5 seconds after his
        // death, a champion pack: the marker there is TownAttack_Berserker_ChampSpawner.
        void BerserkersArrive(World wortham, ConcurrentDictionary<uint, byte> counted) =>
            Game.Play(new SceneScript(wortham, IsBerserkerFight).Wait(4.5f).Then(() =>
            {
                var spot = wortham.GetActorBySNO(ActorSno._spawner_triune_berserker_a_immediately_champion, true)?.Position
                    ?? new Vector3D(579.8f, 571.1f, 70.1f);
                var pack = FastRandom.Instance.Next();
                Champion leader = null;
                foreach (var (x, y) in new[] { (-3f, -3f), (4f, -1f), (-1f, 4f) })
                {
                    var berserker = new Champion(wortham, ActorSno._townattack_berserker, new TagMap()) { GroupId = pack };
                    berserker.Attributes[GameAttributes.Quest_Monster] = true;
                    counted.TryAdd(berserker.GlobalID, 0);
                    wortham.SpawnMonster(berserker, new Vector3D(spot.X + x, spot.Y + y, spot.Z));
                    if (leader == null) MonsterAffixGenerator.Generate(leader = berserker, MonsterAffixGenerator.AffixCount(berserker));
                    else MonsterAffixGenerator.CopyAffixes(berserker, leader.AffixList);
                    berserker.Attributes.BroadcastChangedIfRevealed();
                }
            }));
    }
}
