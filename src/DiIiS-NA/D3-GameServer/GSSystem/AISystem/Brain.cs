using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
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

		// Friendly attackers only: an untargetable or walled-off target never takes the hit and would be shot at forever.
		protected bool CanAttack(Actor target) =>
			!target.Hidden && !target.Attributes[GameAttributes.Untargetable] &&
			Body.World.HasClearShot(Body.Position, target.Position);

		public virtual void Update(int tickCounter)
		{
			if (State == BrainState.Dead || Body?.World == null || State == BrainState.Off)
				return;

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
