using System;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions
{
	// Runs after a hero as far as a shelter, and into it. A crowd of them follows: they have no portrait and are not the hero's pets.
	public sealed class Refugee : Minion
	{
		const float SeesShelter = 30f, InShelter = 10f, ArmsLength = 4f;

		// A brain that fights stops near its master while enemies are around.
		private sealed class FollowOnlyBrain : MinionBrain
		{
			public FollowOnlyBrain(Actor body) : base(body) { }

			protected override bool Fights => false;
		}

		private readonly Actor _shelter;
		private readonly Action<Refugee> _saved;

		public Refugee(World world, ActorSno sno, Player rescuer, Actor shelter, Action<Refugee> saved)
			: base(world, sno, rescuer, null, true)
		{
			rescuer.Followers.Remove(GlobalID);
			rescuer.FreeFollowerIndex(sno);
			_shelter = shelter;
			_saved = saved;
			SetBrain(new FollowOnlyBrain(this));
			WalkSpeed *= 4;
			Attributes[GameAttributes.Untargetable] = true;
			Attributes[GameAttributes.No_Damage] = true;
			Attributes[GameAttributes.Invulnerable] = true;
			Attributes[GameAttributes.TeamID] = 2;
			Attributes[GameAttributes.NPC_Is_Escorting] = true;
		}

		protected override bool ListedAsPet => false;

		public override void Update(int tickCounter)
		{
			if (World == null) return;
			var distance = PowerMath.Distance2D(Position, _shelter.Position);
			if (distance < InShelter)
			{
				_saved(this);
				FadeAway();
				Destroy();
				return;
			}
			if (distance < SeesShelter) Master = _shelter;
			else if (Master.World != World && World.Players.Values.MinBy(hero => PowerMath.Distance2D(hero.Position, Position)) is { } other) Master = other;
			if (Master.World != World) return;
			if (Master is Player && Brain.CurrentAction is MoveToPointAction walk && PowerMath.Distance2D(Position, Master.Position) < ArmsLength)
			{
				walk.Cancel(tickCounter);
				Brain.CurrentAction = null;
			}
			base.Update(tickCounter);
		}
	}
}
