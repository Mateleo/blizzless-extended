using System;
using DiIiS_NA.GameServer.GSSystem.MapSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents
{
	class RunScript : QuestEvent
	{
		private Action _script;
		public override bool IsConsumed => _script == null;

		public RunScript(Action script) : base(0)
		{
			_script = script;
		}

		public override void Execute(World world)
		{
			var script = _script;
			_script = null;
			script?.Invoke();
		}
	}
}
