using System;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Discord;
using Discord.Commands;
using Discord.WebSocket;
using DiIiS_NA.Core.Logging;

namespace DiIiS_NA.Core.Discord.Services
{
	public class CommandHandlingService
	{
		private static readonly Logger Logger = LogManager.CreateLogger();
		private readonly CommandService _commands;
		private readonly DiscordSocketClient _discord;
		private readonly IServiceProvider _services;

		public CommandHandlingService(IServiceProvider services)
		{
			_commands = services.GetService<CommandService>();
			_discord = services.GetService<DiscordSocketClient>();
			_services = services;

			_commands.CommandExecuted += CommandExecutedAsync;
			_discord.MessageReceived += MessageReceivedAsync;
		}

		public async Task InitializeAsync()
		{
			await _commands.AddModulesAsync(Assembly.GetEntryAssembly(), _services);
		}

		public async Task MessageReceivedAsync(SocketMessage rawMessage)
		{
			try
			{
				if (!(rawMessage is SocketUserMessage message)) return;
				if (message.Source != MessageSource.User) return;

				var argPos = 0;
				if (!message.HasCharPrefix('!', ref argPos)) return;

				var context = new SocketCommandContext(_discord, message);
				Logger.BotCommand("[{0}]: {1}", message.Author.Username, message.Content);
				await _commands.ExecuteAsync(context, argPos, _services);
			}
			catch (Exception e)
			{
				Logger.DebugException(e, "Discord exception: ");
			}
		}

		public async Task CommandExecutedAsync(Optional<CommandInfo> command, ICommandContext context, IResult result)
		{
			if (!command.IsSpecified)
				return;

			if (result.IsSuccess)
				return;

			await context.Channel.SendMessageAsync($"error: {result}");
		}
	}
}
