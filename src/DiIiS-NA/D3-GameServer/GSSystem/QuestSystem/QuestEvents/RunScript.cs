using System;
using DiIiS_NA.GameServer.GSSystem.MapSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents
{
	/// <summary>
	/// Runs a quest script's own action, the first time only: triggers stay until the next quest step, and fire once
	/// for each hero who enters an area or hears a conversation.
	/// </summary>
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
