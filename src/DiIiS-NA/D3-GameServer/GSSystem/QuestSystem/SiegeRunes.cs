using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	// The Battlefields of Eternity place every siege rune beside a named demon, hidden (M15) until that demon is dead.
	internal static class SiegeRunes
	{
		private const float Reach = 45f;

		private static readonly ActorSno[] Guardians =
		{
			ActorSno._x1_bigred_chronodemon_timetrapped_a, // Korchoroth, in a Timeless Prison
			ActorSno._x1_bigred_chronodemon_event_forgottenwar, // Volux, in The War that Time Forgot
			ActorSno._x1_mastablasta_rider_boss_event_chronotrigger, // Rekkar
			ActorSno._x1_bigred_chronodemon_event_prison, // Emikdeva
		};

		internal static Monster GuardianOf(Actor rune) => rune.World.GetActorsBySNO(Guardians).OfType<Monster>()
			.Where(guardian => !guardian.Dead && PowerMath.Distance2D(guardian.CheckPointPosition, rune.Position) <= Reach)
			.MinBy(guardian => PowerMath.Distance2D(guardian.CheckPointPosition, rune.Position));

		internal static void Guard(World battlefields)
		{
			foreach (var rune in battlefields.GetActorsBySNO(ActorSno._x1_pandext_siegerune))
			{
				if (GuardianOf(rune) is { } guardian) guardian.OnKilled += () => Release(rune, guardian);
				else Reveal(rune);
			}
		}

		private static void Release(Actor rune, Monster guardian)
		{
			if (rune.World is not { } battlefields) return;
			Reveal(rune);
			battlefields.Game.QuestProgress?.DisableArrow(battlefields, guardian);
			battlefields.Game.QuestManager?.AutoSetQuestMarker();
		}

		private static void Reveal(Actor rune)
		{
			rune.Hidden = false;
			rune.UpdateQuestRangeVisibility();
		}
	}
}
