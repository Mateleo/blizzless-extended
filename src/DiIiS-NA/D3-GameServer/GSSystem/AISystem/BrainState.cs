using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.AISystem
{
	public enum BrainState
	{
		Idle,

		Wander,

		Combat,

		Follow,

		Guard,

		Dead,
		Off,
		End
	}
}
