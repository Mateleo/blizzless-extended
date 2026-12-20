using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.ObjectsSystem
{
	public abstract class DynamicObject
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public uint GlobalID
		{
			get => GlobalIDOverride > 0 ? GlobalIDOverride : _globalID;
			private set
			{ }
		}

		private uint _globalID;
		public uint GlobalIDOverride;

		public uint DynamicID(Player plr)
		{
			if (this is Player && (!(this as Player).IsInPvPWorld || this == plr))
				return (uint)(this as Player).PlayerIndex;
			if (plr.RevealedObjects.TryGetValue(GlobalID, out var dynamicId))
				return dynamicId;
			Logger.Warn("{0} (GlobalID {1}) is not revealed to {2}; sending its global id instead",
				GetType().Name, GlobalID, plr.Toon?.Name ?? "a player");
			return GlobalID;
		}

		public bool TryGetDynamicID(Player plr, out uint dynamicId)
		{
			if (!plr.RevealedObjects.TryGetValue(GlobalID, out dynamicId)) return false;
			if (this is Player player && (!player.IsInPvPWorld || this == plr))
				dynamicId = (uint)player.PlayerIndex;
			return true;
		}

		protected DynamicObject(uint globalID)
		{
			_globalID = globalID;
			GlobalIDOverride = 0;
		}

		public abstract void Destroy();
	}
}
