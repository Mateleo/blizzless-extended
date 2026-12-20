using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.Core.Logging
{
	public class Logger
	{
		public string Name { get; protected set; }
		public string FilePath { get; protected set; }

		public Logger(string name, string filePath = null)
		{
			Name = name;
			FilePath = filePath;
		}

		public enum Level
		{
			RenameAccountLog,
			ChatMessage,
			BotCommand,
			Debug,
			MethodTrace,
			Trace,
			Info,
			Success,
			Warn,
			Error,
			Fatal,

			QuestInfo,
			QuestStep,
			PacketDump,
		}

		#region message loggers

		public void ChatMessage(string message) => Log(Level.ChatMessage, message, null);

		public void ChatMessage(string message, params object[] args) => Log(Level.ChatMessage, message, args);

		public void BotCommand(string message) => Log(Level.BotCommand, message, null);

		public void BotCommand(string message, params object[] args) { Log(Level.BotCommand, message, args); }

		public void RenameAccount(string message) => Log(Level.RenameAccountLog, message, null);

		public void RenameAccount(string message, params object[] args) => Log(Level.RenameAccountLog, message, args);

		public void Trace(string message) => Log(Level.Trace, message, null);

		public void Trace(string message, params object[] args) => Log(Level.Trace, message, args);

		public void MethodTrace(string message, [CallerMemberName] string methodName = "", [CallerFilePath] string filePath = "", [CallerLineNumber] int lineNumber = 0)
		{
			var m = $"$[darkolivegreen3_2]${methodName}()$[/]$";
			#if DEBUG
			var fileName = Path.GetFileName(filePath);
			Log(Level.MethodTrace, $"$[red]${fileName}:{lineNumber}$[/]$ in {m}: " + message, null);
			#else
			Log(Level.MethodTrace, $"{m}: " + message, null);
			#endif
		}

		public void QuestStep(string message, [CallerMemberName] string methodName = "",
			[CallerFilePath] string filePath = "", [CallerLineNumber] int lineNumber = 0)
		{
			var m = $"$[darkolivegreen3_2]${methodName}()$[/]$";
#if DEBUG
			var fileName = Path.GetFileName(filePath);
			Log(Level.MethodTrace, $"$[red]${fileName}:{lineNumber}$[/]$ in {m}: " + message, null);
#else
			Log(Level.MethodTrace, $"{m}: " + message, null);
#endif
		}

		public void QuestInfo(string message, [CallerMemberName] string methodName = "",
			[CallerFilePath] string filePath = "", [CallerLineNumber] int lineNumber = 0)
		{
			var m = $"$[darkolivegreen3_2]${methodName}()$[/]$";
#if DEBUG
			var fileName = Path.GetFileName(filePath);
			Log(Level.MethodTrace, $"$[red]${fileName}:{lineNumber}$[/]$ in {m}: " + message, null);
#else
			Log(Level.MethodTrace, $"{m}: " + message, null);
#endif
		}

		public void Debug(string message) => Log(Level.Debug, message, null);

		public void Debug(string message, params object[] args) => Log(Level.Debug, message, args);

		public void Info(string message) => Log(Level.Info, message, null);

		public void Info(string message, params object[] args) => Log(Level.Info, message, args);

		public void Success(string message) => Log(Level.Success, message, null);

		public void Success(string message, params object[] args) => Log(Level.Success, message, args);

		public void Warn(string message) => Log(Level.Warn, message, null);

		public void Warn(string message, params object[] args) => Log(Level.Warn, message, args);

		public void Error(string message) => Log(Level.Error, message, null);

		public void Error(string message, params object[] args) => Log(Level.Error, message, args);

		public void Fatal(string message) => Log(Level.Fatal, message, null);

		public void Fatal(string message, params object[] args) => Log(Level.Fatal,  message, args);

		#endregion

		#region message loggers with additional exception info included

		public void TraceException(Exception exception, string message) { LogException(Level.Trace, message, null, exception); }

		public void TraceException(Exception exception, string message, params object[] args) { LogException(Level.Trace, message, args, exception); }

		public void DebugException(Exception exception, string message) { LogException(Level.Debug, message, null, exception); }

		public void DebugException(Exception exception, string message, params object[] args) { LogException(Level.Debug, message, args, exception); }

		public void InfoException(Exception exception, string message) { LogException(Level.Info, message, null, exception); }

		public void InfoException(Exception exception, string message, params object[] args) { LogException(Level.Info, message, args, exception); }

		public void WarnException(Exception exception, string message) { LogException(Level.Warn, message, null, exception); }

		public void WarnException(Exception exception, string message, params object[] args) { LogException(Level.Warn, message, args, exception); }

		public void ErrorException(Exception exception, string message) { LogException(Level.Error, message, null, exception); }

		public void ErrorException(Exception exception, string message, params object[] args) { LogException(Level.Error, message, args, exception); }

		public void FatalException(Exception exception, string message) { LogException(Level.Fatal, message, null, exception); }

		public void FatalException(Exception exception, string message, params object[] args) { LogException(Level.Fatal, message, args, exception); }

		#endregion

		#region packet loggers

		public void LogIncomingPacket(Google.ProtocolBuffers.IMessage message, bgs.protocol.Header header)
		{
			if (!LogManager.IsEnabled(Level.PacketDump)) return;
			Log(Level.PacketDump, ShortHeader(header) + "[I(M)] " + message.AsText(), null);
		}
		public void LogIncomingPacket(GameMessage message)
		{
			if (!LogManager.IsEnabled(Level.PacketDump)) return;
			Log(Level.PacketDump, "[I(G)] " + message.AsText(), null);
		}
		public void LogOutgoingPacket(Google.ProtocolBuffers.IMessage message, bgs.protocol.Header header)
		{
			if (!LogManager.IsEnabled(Level.PacketDump)) return;
			Log(Level.PacketDump, ShortHeader(header) + "[O(M)] " + message.AsText(), null);
		}
		public void LogOutgoingPacket(GameMessage message)
		{
			if (!LogManager.IsEnabled(Level.PacketDump)) return;
			Log(Level.PacketDump, "[O(G)] " + message.AsText(), null);
		}
		#endregion

		#region utility functions

		private void Log(Level level, string message, object[] args)
		{
			LogRouter.RouteMessage(level, this.Name, args == null ? message : string.Format(CultureInfo.InvariantCulture, message, args));
		}

		private void LogException(Level level, string message, object[] args, Exception exception)
		{
			LogRouter.RouteException(level, this.Name, args == null ? message : string.Format(CultureInfo.InvariantCulture, message, args), exception);
		}

		private StringBuilder ShortHeader(bgs.protocol.Header header)
		{
			var result = new StringBuilder("service_id: " + header.ServiceId);
			result.Append(header.HasMethodId ? " method_id: " + header.MethodId.ToString() : "");
			result.Append(header.HasToken ? " token: " + header.Token.ToString() : "");
			result.Append(header.HasObjectId ? " object_id: " + header.ObjectId.ToString() : "");
			result.Append(header.HasSize ? " size: " + header.Size.ToString() : "");
			result.Append(header.HasStatus ? " status: " + header.Status.ToString() : "");
			result.AppendLine();
			return result;
		}

		#endregion
	}
}
