using System;
using System.Linq;

namespace DiIiS_NA.Core.Logging
{
	internal static class LogRouter
	{
		public static void RouteMessage(Logger.Level level, string logger, string message)
		{
			if (!LogManager.Enabled)
			{ }

			if (LogManager.Targets.Count == 0)
			{
				var t = new FileTarget(@"log.txt", Logger.Level.PacketDump,
													Logger.Level.PacketDump, false, "dd/MM/yyyy HH:mm:ss", true);
				LogManager.Targets.Add(t);
			}

			foreach (var target in LogManager.Targets.Where(target => level >= target.MinimumLevel && level <= target.MaximumLevel))
			{
				target.LogMessage(level, logger, message);
			}

		}

		public static void RouteException(Logger.Level level, string logger, string message, Exception exception)
		{
			if (!LogManager.Enabled)
				return;

			if (LogManager.Targets.Count == 0)
				return;

			foreach (var target in LogManager.Targets.Where(target => level >= target.MinimumLevel && level <= target.MaximumLevel))
			{
				target.LogException(level, logger, message, exception);
			}
		}
	}
}
