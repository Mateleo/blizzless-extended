using System.Collections.Generic;
using System.Reflection;
using DiIiS_NA.Core.Storage.AccountDataBase;
using DiIiS_NA.Core.Storage.WorldSceneBase.Mapper;
using FluentNHibernate;
using FluentNHibernate.Cfg;
using NHibernate;
using NHibernate.Cfg;
using NHibernate.Tool.hbm2ddl;

namespace DiIiS_NA.Core.Storage.WorldSceneBase
{
	public class Provider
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
					var configPath = SessionProvider.ResolveConfigPath("database.Worlds.config", "database.Worlds.Debug.config");
					_config = _config.Configure(configPath);

					var replacedProperties = new Dictionary<string, string>();
					foreach (var prop in _config.Properties)
					{
						var newvalue = prop.Value.Replace("{$ASSETBASE}", DBManager.AssetDirectory);
						newvalue = DBManager.FromEnvironment(prop.Key, newvalue, isWorldsDb: true);
						replacedProperties.Add(prop.Key, newvalue);
					}

					_config = _config.SetProperties(replacedProperties);
					// Both Worlds and Account mappings live in the Blizzless assembly.
					_config = _config.AddMappingsFromAssembly(Assembly.GetAssembly(typeof(DRLG_ContainerMapper)));
				}

				return _config;
			}
		}

		private static ISessionFactory CreateSessionFactory() =>
			Fluently.Configure(Config)
				.ExposeConfiguration(cfg => new SchemaUpdate(cfg).Execute(true, true))
				.BuildSessionFactory();

		public static void RebuildSchema() => new SchemaUpdate(Config).Execute(true, true);
	}
}
