using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DiIiS_NA.Core.Config;
using DiIiS_NA.Core.Helpers.IO;
using DiIiS_NA.Core.Storage.AccountDataBase.Mapper;
using FluentNHibernate;
using FluentNHibernate.Cfg;
using NHibernate;
using NHibernate.Cfg;
using NHibernate.Tool.hbm2ddl;

namespace DiIiS_NA.Core.Storage.AccountDataBase
{
	public class SessionProvider
	{
		private static ISessionFactory _sessionFactory;
		private static Configuration _config;
		private static readonly object Lockobj = new();

		public static ISessionFactory SessionFactory
		{
			get
			{
				lock (Lockobj)
					return _sessionFactory ??= CreateSessionFactory();
			}
		}

		public static Configuration Config
		{
			get
			{
				if (_config == null)
				{
					_config = new Configuration();
					var configPath = ResolveConfigPath("database.Account.config", "database.Account.Debug.config");
					_config = _config.Configure(configPath);

					var replacedProperties = new Dictionary<string, string>();
					foreach (var prop in _config.Properties)
					{
						var newvalue = prop.Value.Replace("{$ASSETBASE}", DBManager.AssetDirectory);
						newvalue = DBManager.FromEnvironment(prop.Key, newvalue, isWorldsDb: false);
						replacedProperties.Add(prop.Key, newvalue);
					}

					_config = _config.SetProperties(replacedProperties);
					WriterTimeouts.AddTo(_config);
					// Both Account and Worlds mappings live in the Blizzless assembly.
					_config = _config.AddMappingsFromAssembly(Assembly.GetAssembly(typeof(DBAccountMapper)));
				}

				return _config;
			}
		}

		internal static string ResolveConfigPath(string fileName, string debugFileName)
		{
			var dir = ConfigurationManager.ConfigDirectory;
#if DEBUG
			var debugPath = Path.Combine(dir, debugFileName);
			if (File.Exists(debugPath)) return debugPath;
#endif
			var path = Path.Combine(dir, fileName);
			if (File.Exists(path)) return path;
#if DEBUG
			var fallbackDebug = Path.Combine(FileHelpers.AssemblyRoot, debugFileName);
			if (File.Exists(fallbackDebug)) return fallbackDebug;
#endif
			return Path.Combine(FileHelpers.AssemblyRoot, fileName);
		}

		private static ISessionFactory CreateSessionFactory() =>
			Fluently.Configure(Config)
				.ExposeConfiguration(cfg =>
				{
					new SchemaUpdate(cfg).Execute(true, true);
					AccountDatabaseIndexes.Ensure(cfg);
				})
				.BuildSessionFactory();

		public static void RebuildSchema()
		{
			new SchemaUpdate(Config).Execute(true, true);
			AccountDatabaseIndexes.Ensure(Config);
		}
	}
}
