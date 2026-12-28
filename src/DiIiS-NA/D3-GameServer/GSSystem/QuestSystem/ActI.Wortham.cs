using DiIiS_NA.D3_GameServer.Core.Types.SNO;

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
    }
}
