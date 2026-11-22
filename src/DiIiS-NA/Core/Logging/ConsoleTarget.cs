using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spectre.Console;

namespace DiIiS_NA.Core.Logging
{
	public class ConsoleTarget : LogTarget
	{
		/// <param name="minLevel">Minimum level of messages to emit</param>
		/// <param name="maxLevel">Maximum level of messages to emit</param>
		/// <param name="includeTimeStamps">Include timestamps in log?</param>
		public ConsoleTarget(Logger.Level minLevel, Logger.Level maxLevel, bool includeTimeStamps, string timeStampFormat)
		{
			MinimumLevel = minLevel;
			MaximumLevel = maxLevel;
			IncludeTimeStamps = includeTimeStamps;
			TimeStampFormat = timeStampFormat;
		}
		
		
		/// <param name="level">Log level.</param>
		/// <param name="logger">Source of the log message.</param>
		/// <param name="message">Log message.</param>
		public override void LogMessage(Logger.Level level, string logger, string message)
		{
			var timeStamp = IncludeTimeStamps ? "[[" + DateTime.Now.ToString(TimeStampFormat) + "]] " : "";
			AnsiConsole.Markup($"{timeStamp}{SetColor(level, true)}[[{level.ToString(),8}]][/] {SetColor(level)}[[{Markup.Escape(logger),20}]]: [/]");
			AnsiConsole.Write(AnsiTarget.RenderMessage(message));
			AnsiConsole.WriteLine();
		}

		/// <param name="level">Log level.</param>
		/// <param name="logger">Source of the log message.</param>
		/// <param name="message">Log message.</param>
		/// <param name="exception">Exception to be included with log message.</param>
		public override void LogException(Logger.Level level, string logger, string message, Exception exception)
		{
			LogMessage(level, logger, message);
			AnsiConsole.WriteException(exception);
		}

		/// <param name="level"></param>
		private static string SetColor(Logger.Level level, bool withBackground = false)
		{
			string postfix = withBackground ? " on grey19" : "";
			switch (level)
			{
				case Logger.Level.PacketDump:
					return $"[grey30{postfix}]";
				case Logger.Level.Debug:
					return $"[grey39{postfix}]";
				case Logger.Level.Trace:
					return $"[purple{postfix}]";
				case Logger.Level.Info:
					return $"[white{postfix}]";
				case Logger.Level.Success:
					return $"[green3_1{postfix}]";
				case Logger.Level.Warn:
					return $"[darkorange3_1{postfix}]";
				case Logger.Level.Error:
					return $"[indianred1{postfix}]";
				case Logger.Level.Fatal:
					return $"[red3{postfix}]";
				default:
					return $"[navajowhite3{postfix}]";
			}
		}
	}
}
