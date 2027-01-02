using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.AISystem
{
	public class Brain
	{
		protected static readonly Logger Logger = LogManager.CreateLogger();

		public Actor Body { get; private set; }

		public BrainState State { get; protected set; }

		public ActorAction CurrentAction { get; set; }

		public Queue<ActorAction> Actions { get; protected set; }

		protected Brain(Actor body)
		{
			Body = body;
			State = BrainState.Idle;
			Actions = new Queue<ActorAction>();
		}

		protected void QueueAction(ActorAction action)
		{
			Actions.Enqueue(action);
		}

		private const float MeleeReach = 15f;

		protected float AttackRange(int powerSno)
		{
			var power = PowerLoader.CreateImplementationForPowerSNO(powerSno);
			power.User = Body;
			return AttackRange(Body, power, powerSno);
		}

		// From the body's middle to the edge of its target. Monsters' blows reach as far as the data says; those of guards,
		// followers and pets reach further, so that they find room around a crowded foe.
		internal static float AttackRange(Actor body, PowerScript power, int powerSno)
		{
			var radius = power.EvalTag(PowerKeys.AttackRadius);
			return body.ActorData.Cylinder.Ax2 + (radius <= 0f ? 35f : powerSno == 30592 && body is not Monster ? 10f : radius);
		}

		// A wall stops shots, not blows: what is that close is walked up to.
		internal static bool IsBlocked(Actor body, Actor target, float attackRange) =>
			attackRange - body.ActorData.Cylinder.Ax2 > MeleeReach && !body.World.HasClearShot(body.Position, target.Position);

		// Friendly attackers only: a target that never takes the hit would be shot at forever. A wall only stops a ranged
		// attack on a target already in range; one farther off, or a melee attack's, is walked to around the wall.
		protected bool CanAttack(Actor target, float attackRange) =>
			!target.Hidden && !target.Attributes[GameAttributes.Untargetable] &&
			(attackRange - Body.ActorData.Cylinder.Ax2 <= MeleeReach ||
				PowerMath.Distance2D(target.Position, Body.Position) >= attackRange + target.ActorData.Cylinder.Ax2 ||
				Body.World.HasClearShot(Body.Position, target.Position));

		public virtual void Update(int tickCounter)
		{
			if (State == BrainState.Dead || Body?.World == null || State == BrainState.Off)
				return;

			// A scene walks it: the brain takes over again when the walk ends.
			if (Body.IsWalkingScripted) return;
			Think(tickCounter);
			Perform(tickCounter);
		}

		public virtual void Think(int tickCounter)
		{ }

		public virtual void Kill()
		{
			if (CurrentAction != null)
			{
				CurrentAction.Cancel(0);
				CurrentAction = null;
			}
			State = BrainState.Dead;
		}

		public void Activate()
		{
			if (State == BrainState.Off)
				State = BrainState.Idle;
		}

		public void DeActivate()
		{
			CurrentAction = null;
			State = BrainState.Off;
		}

		private void Perform(int tickCounter)
		{
			if (CurrentAction == null)
				return;

			if (!CurrentAction.Started)
				CurrentAction.Start(tickCounter);
			else
				CurrentAction.Update(tickCounter);

			if (CurrentAction.Done)
				CurrentAction = null;
		}
	}
}
