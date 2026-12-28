using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem
{
	public abstract class PowerScript : PowerContext
	{
		public Vector3D TargetPosition;
		public TargetMessage TargetMessage;
		public int CastTick;
		public virtual double GetCastIntervalTicks(Actor user) => 0;
		public abstract IEnumerable<TickTimer> Run();

		public static readonly TickTimer StopExecution = null;

		public TargetList GetBestMeleeEnemy(float meleeRangeBasic = 10f)
		{

			float meleeRange = meleeRangeBasic + User.ActorData.Cylinder.Ax2;

			TargetList targets = GetEnemiesInBeamDirection(User.Position, TargetPosition, meleeRange);

			Actor bestEnemy;
			if (targets.Actors.Contains(Target))
				bestEnemy = Target;
			else
				bestEnemy = targets.GetClosestTo(User.Position);

			targets.Actors.RemoveAll(actor => actor != bestEnemy);
			return targets;
		}
	}
}
