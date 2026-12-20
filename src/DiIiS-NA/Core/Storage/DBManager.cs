using System;
using System.IO;
using DiIiS_NA.Core.Helpers.IO;
using DiIiS_NA.Core.Logging;
using Microsoft.Data.Sqlite;
using Npgsql;

namespace DiIiS_NA.Core.Storage
{
	public static class DBManager
	{
		public static SqliteConnection MPQMirror { get; private set; }

		public static readonly Logger Logger = LogManager.CreateLogger("DB");

		public static string AssetDirectory
		{
			get
			{
				var dataDirectory = Path.Combine(FileHelpers.AssemblyRoot, Config.Instance.Root);
				if (Path.IsPathRooted(Config.Instance.Root))
					dataDirectory = Config.Instance.Root;
				return dataDirectory;
			}
		}

		public static string FromEnvironment(string property, string value, bool isWorldsDb = false)
		{
			if (property != "connection.connection_string")
				return value;

			var host = Environment.GetEnvironmentVariable("DIIIS_DB_HOST");
			var port = Environment.GetEnvironmentVariable("DIIIS_DB_PORT");
			var user = Environment.GetEnvironmentVariable("DIIIS_DB_USER");
			var password = Environment.GetEnvironmentVariable("DIIIS_DB_PASSWORD");
			var database = Environment.GetEnvironmentVariable(isWorldsDb ? "DIIIS_WORLDS_DB" : "DIIIS_ACCOUNT_DB");

			if (string.IsNullOrWhiteSpace(host) &&
			    string.IsNullOrWhiteSpace(port) &&
			    string.IsNullOrWhiteSpace(user) &&
			    string.IsNullOrWhiteSpace(password) &&
			    string.IsNullOrWhiteSpace(database))
				return value;

			var builder = new NpgsqlConnectionStringBuilder(value.Trim());
			if (!string.IsNullOrWhiteSpace(host)) builder.Host = host;
			if (!string.IsNullOrWhiteSpace(port)) builder.Port = int.Parse(port);
			if (!string.IsNullOrWhiteSpace(user)) builder.Username = user;
			if (!string.IsNullOrWhiteSpace(password)) builder.Password = password;
			if (!string.IsNullOrWhiteSpace(database)) builder.Database = database;
			return builder.ConnectionString;
		}

		static DBManager()
		{
			Connect();
		}

		private static void Connect()
		{
			try
			{
				MPQMirror = new SqliteConnection($"Data Source={AssetDirectory}/mpqdata.db");
				MPQMirror.Open();
			}
			catch (Exception e)
			{
				Logger.FatalException(e, "Connect()");
			}
		}
	}
}
