using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActII
	{
		#region The evacuation

		const int EvacuationEvent = 115494, EvacuationSeconds = 180, SavedCounter = 2;

		static readonly ActorSno[] UnderACart =
		{
			ActorSno._caldeumpoor_male_a_evacuation1, ActorSno._caldeumpoor_male_a_evacuation2, ActorSno._caldeumpoor_male_a_evacuation3
		};

		readonly List<Refugee> _refugees = new();
		int _cartsLeft, _refugeesSaved;

		void EvacuateTheBazaar(World town)
		{
			_refugees.Clear();
			_refugeesSaved = 0;
			_cartsLeft = town.GetActorsBySNO(ActorSno._evacuation_refugee_cart).Count(cart => cart.Visible);
			StartTimedEvent(town, EvacuationEvent, EvacuationSeconds, () => ToTheGates(town), 121792);
			ListenInteract(ActorSno._evacuation_refugee_cart, _cartsLeft, new RunScript(() => ActiveArrow(Sewer(town))), WorldSno.caout_town);
			StartConversation(town, 178852);
			Game.Play(new SceneScript(town, () => IsAt(121792, 21), closing: () =>
				{
					foreach (var refugee in _refugees.ToList()) refugee.Destroy();
					_refugees.Clear();
				})
				// "I saw people hiding under the carts. Bring them to the sewers!"
				.Wait(4f).Then(() => StartConversation(town, 214226))
				.Wait(6f).Then(() => StartConversation(town, 147089))
				.Wait(18f).Then(() => StartConversation(town, 214053))
				.WaitUntil(() => false));
		}

		static Actor Sewer(World town) => town.GetActorBySNO(ActorSno._g_portal_circle_blue_evacuation);

		internal bool OpenCart(Actor cart, Player rescuer)
		{
			if (!IsAt(121792, 21) || _cartsLeft == 0) return false;
			_cartsLeft--;
			foreach (var who in UnderACart)
			{
				var refugee = new Refugee(cart.World, who, rescuer, Sewer(cart.World), Saved);
				_refugees.Add(refugee);
				refugee.EnterWorld(OutOfTheCart(cart, rescuer));
			}
			return true;
		}

		// On the hero's side: there can be free ground behind a cart that no way leads out of.
		static Vector3D OutOfTheCart(Actor cart, Player rescuer) =>
			Enumerable.Range(0, 32).Select(i => MonsterAffixHelpers.WalkableNear(cart.World, i < 16 ? cart.Position : rescuer.Position, 3f, 7f))
				.FirstOrDefault(spot => MovementHelpers.IsWalkableLine(cart.World, rescuer.Position, spot)) ?? rescuer.Position;

		void Saved(Refugee refugee)
		{
			if (!_refugees.Remove(refugee)) return;
			Game.QuestManager.NotifyQuest(++_refugeesSaved, false, SavedCounter);
			if (_cartsLeft == 0 && _refugees.Count == 0) ToTheGates(refugee.World);
		}

		void ToTheGates(World town)
		{
			EndTimedEvent();
			_cartsLeft = 0;
			QuestTriggers.Remove((int)ActorSno._evacuation_refugee_cart);
			RevealStartsHidden(town, ActorSno._adria_uprising);
			RevealStartsHidden(town, ActorSno._leah_in_caldeum_uprising);
			// "Now, to the gates! We have no time to lose."
			PlayScene(town, 155908, () =>
			{
				LeaveScene(town, ActorSno._adria_uprising, ActorSno._leah_in_caldeum_uprising);
				Game.QuestManager.Advance();
			}, town.GetActorBySNO(ActorSno._adria_uprising));
		}

		#endregion
		#region The siege

		const int PalaceSquare = 86586;

		readonly List<Actor> _leftAtTheGate = new();

		void StormThePalace(World city)
		{
			void LowerTheBarrier() => Open(city, ActorSno._a2dun_cald_belial_magic_blocker);

			if (city.GetActorBySNO(ActorSno._kamyr) is Monster { Dead: false } kamyr)
			{
				kamyr.OnKilled = LowerTheBarrier;
				// "That sorcerer's illusion blocks our path. Kill him."
				WhenHeroNears(city, kamyr.Position, 40f, () => StartConversation(city, 154322));
			}
			else LowerTheBarrier();

			WhenHeroNears(city, PlaceIn(city, PalaceSquare, new Vector3D(47.31f, 75.47f, 0f)), 35f, () =>
				PlayScene(city, 141550, () =>
				{
					Open(city, ActorSno._a2dun_cald_gate_belial_destroyable);
					var adria = FollowerWaits(ActorSno._adria, ActorSno._adria);
					_leftAtTheGate.Add(adria);
					_leftAtTheGate.Add(FollowerWaits(ActorSno._leah, ActorSno._leah));
					// "Hurry! I must stay here and tend to Leah."
					foreach (var hero in city.Players.Values)
						hero.Conversations.StartConversation(210605, adria, requirePresentSpeakers: true);
				}));
		}

		void BelialsSoulIsTaken()
		{
			var hall = Game.GetWorld(WorldSno.a2_belial_room_01);
			hall.GetActorBySNO(ActorSno._belial_bss_soul)?.Destroy();
			RevealStartsHidden(hall, ActorSno._adria_azmodan_bss);
			RevealStartsHidden(hall, ActorSno._tyrael);
			PlayScene(hall, 80312, () =>
			{
				LeaveScene(hall, ActorSno._adria_azmodan_bss, ActorSno._tyrael);
				Game.QuestManager.Advance();
			}, hall.GetActorBySNO(ActorSno._adria_azmodan_bss));
		}

		#endregion
	}
}
