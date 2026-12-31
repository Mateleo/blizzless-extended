using System.Data.Common;
using NHibernate.Cfg;
using NHibernate.Connection;
using NHibernate.Driver;
using Npgsql;
using Environment = NHibernate.Cfg.Environment;

namespace DiIiS_NA.Core.Storage;

// Gives the connections and commands of the write queue's thread an end. Everything else keeps the configured timeouts:
// command_timeout is 0 there, and a link that hangs without closing would stop all saving for good and in silence.
public static class WriterTimeouts
{
    public static void AddTo(Configuration config)
    {
        if (!config.GetProperty(Environment.ConnectionDriver).Contains(nameof(NpgsqlDriver))) return;
        config.SetProperty(Environment.ConnectionDriver, typeof(Driver).AssemblyQualifiedName);
        config.SetProperty(Environment.ConnectionProvider, typeof(Connections).AssemblyQualifiedName);
    }

    public sealed class Driver : NpgsqlDriver
    {
        protected override void SetCommandTimeout(DbCommand command)
        {
            base.SetCommandTimeout(command);
            if (DbWriteQueue.OnWriter) command.CommandTimeout = DbWriteQueue.CommandTimeout;
        }
    }

    public sealed class Connections : DriverConnectionProvider
    {
        public override DbConnection GetConnection(string connectionString) =>
            base.GetConnection(!DbWriteQueue.OnWriter ? connectionString : new NpgsqlConnectionStringBuilder(connectionString)
            {
                ApplicationName = DbWriteQueue.ConnectionName,
                Timeout = DbWriteQueue.ConnectTimeout,
                // For what Npgsql sends itself: the begin and the commit.
                CommandTimeout = DbWriteQueue.CommandTimeout,
                // Npgsql asks the server to cancel first, on new connections (up to 2x Timeout). Do not wait for the answer too.
                CancellationTimeout = -1
            }.ConnectionString);
    }
}
