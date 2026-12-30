using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage.AccountDataBase;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using NHibernate;
using NHibernate.Engine;
using NHibernate.Persister.Entity;
using Npgsql;

namespace DiIiS_NA.Core.Storage;

// Every row a running game changes is written here, off the game thread, by one thread and in the order it was queued.
// - A row is copied when it is queued. Queuing it again before it is written replaces the copy, so a database that falls
//   behind leaves one entry per changed row, not one per change.
// - What waits is written in one transaction, together with the number of the batch. After a lost connection that number
//   tells whether the transaction was committed: it is repeated only when it was not, so nothing is applied twice.
// - Reads through DBSessions and GameDBSession wait for the queued writes of their table.
// - The writer takes no lock but Gate, so a caller may wait for it while holding any other lock.
public static class DbWriteQueue
{
    internal enum Kind { Insert, Update, Delete, Work }

    public sealed class Write
    {
        internal Kind Kind;
        internal object Row;
        internal IEntityPersister Persister;
        internal object[] State;
        internal object NewId;
        internal Action<IStatelessSession> Work;
        internal Action Saved;
        internal long Sequence;
        internal Exception Error;

        // Waits until it is in the database and throws when it could not be written.
        public void Wait()
        {
            WaitFor(() => Sequence, ReadPatience, whileAway: false);
            if (Error != null) throw new HibernateException("The database refused a queued write.", Error);
        }
    }

    private static readonly TimeSpan ReadPatience = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AwayAfter = TimeSpan.FromSeconds(5);
    internal static TimeSpan GiveUpAfter = TimeSpan.FromMinutes(10);

    private static readonly Logger Logger = LogManager.CreateLogger("DB");
    private static readonly object Gate = new();
    private static readonly LinkedList<Write> Pending = new();
    private static readonly Dictionary<object, LinkedListNode<Write>> PendingRows = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<Type, long> LastOfType = new();
    private static readonly string RunId = Guid.NewGuid().ToString("N");
    private static long _last, _lastOfAnyType, _done, _batch;
    private static long _failingSince;
    private static bool _marked;
    private static Thread _writer;

    public static int Depth { get { lock (Gate) return Pending.Count; } }

    #region Queue

    public static void Insert(object row, Action saved = null)
    {
        var persister = PersisterOf(row);
        lock (Gate) Add(new Write { Kind = Kind.Insert, Row = row, Persister = persister, State = Copy(persister, row), Saved = saved });
    }

    public static Write Update(object row)
    {
        var persister = PersisterOf(row);
        lock (Gate)
        {
            // Copied inside Gate: of two threads that change a row, the one that queues last also copies last.
            var state = Copy(persister, row);
            if (!PendingRows.TryGetValue(row, out var node))
                return Add(new Write { Kind = Kind.Update, Row = row, Persister = persister, State = state });
            var write = node.Value;
            if (write.Kind is Kind.Delete) return write;
            write.State = state;
            if (write.Kind is Kind.Update)
            {
                Pending.Remove(node);
                Pending.AddLast(node);
            }
            Stamp(write);
            return write;
        }
    }

    public static void Delete(object row)
    {
        var persister = PersisterOf(row);
        lock (Gate)
        {
            if (PendingRows.Remove(row, out var node))
            {
                Pending.Remove(node);
                if (node.Value.Kind is Kind.Insert) return;
            }
            Add(new Write { Kind = Kind.Delete, Row = row, Persister = persister });
        }
    }

    // For writes that have to read first. The work may run again after a lost connection, so it may only touch its session,
    // and it runs on the writer: it must not take a lock. Name the tables it writes, or every read waits for it.
    public static void Enqueue(Action<IStatelessSession> work, Action saved = null, params Type[] writes)
    {
        lock (Gate)
        {
            var write = Add(new Write { Kind = Kind.Work, Work = work, Saved = saved });
            if (writes.Length == 0) _lastOfAnyType = write.Sequence;
            foreach (var type in writes) LastOfType[type] = write.Sequence;
        }
    }

    private static Write Add(Write write)
    {
        var node = Pending.AddLast(write);
        if (write.Row != null) PendingRows[write.Row] = node;
        Stamp(write);
        if (_writer == null)
        {
            _writer = new Thread(Run) { Name = "DbWriteQueue", IsBackground = true };
            _writer.Start();
        }
        Monitor.PulseAll(Gate);
        return write;
    }

    private static void Stamp(Write write)
    {
        write.Sequence = ++_last;
        if (write.Row != null) LastOfType[write.Row.GetType()] = write.Sequence;
    }

    private static IEntityPersister PersisterOf(object row) =>
        ((ISessionFactoryImplementor)SessionProvider.SessionFactory).GetEntityPersister(row.GetType().FullName);

    internal static object[] Copy(object row) => Copy(PersisterOf(row), row);

    internal static void Restore(object row, object[] state) => PersisterOf(row).SetPropertyValues(row, state);

    private static object[] Copy(IEntityPersister persister, object row)
    {
        var state = persister.GetPropertyValues(row);
        // The columns are signed. Refusing the change here keeps one bad balance from blocking every later save of the row.
        foreach (var value in state)
            if (value is ulong and > long.MaxValue) throw new OverflowException($"{row.GetType().Name} holds a value below zero.");
        return state;
    }

    #endregion

    #region Wait

    // Waits for the queued writes of one table, or of all of them. Throws rather than let a caller read an old value.
    public static void Flush(Type table = null) => WaitFor(() => LastWrite(table), ReadPatience, whileAway: false);

    // False when the time ran out: what was queued stays queued.
    public static bool TryFlush(TimeSpan patience)
    {
        try
        {
            WaitFor(() => _last, patience, whileAway: true);
            return true;
        }
        catch (TimeoutException) { return false; }
    }

    private static long LastWrite(Type table) =>
        table == null ? _last : Math.Max(_lastOfAnyType, LastOfType.GetValueOrDefault(table));

    private static void WaitFor(Func<long> target, TimeSpan patience, bool whileAway)
    {
        if (Thread.CurrentThread == _writer) return;
        lock (Gate)
        {
            var until = target();
            var started = Stopwatch.GetTimestamp();
            while (_done < until)
            {
                var left = patience - Stopwatch.GetElapsedTime(started);
                if (left <= TimeSpan.Zero || !whileAway && _failingSince != 0 && Stopwatch.GetElapsedTime(_failingSince) > AwayAfter)
                    throw new TimeoutException("The database has not taken the queued writes yet; they stay queued.");
                Monitor.Wait(Gate, left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1));
            }
        }
    }

    #endregion

    #region Writer

    private static void Run()
    {
        while (true)
        {
            List<Write> batch;
            long upTo;
            lock (Gate)
            {
                while (Pending.Count == 0) Monitor.Wait(Gate);
                batch = Pending.ToList();
                Pending.Clear();
                PendingRows.Clear();
                upTo = _last;
            }

            try { Save(batch); }
            catch (Exception e)
            {
                Logger.ErrorException(e, $"{batch.Count} queued database write(s) lost:");
                foreach (var write in batch) write.Error ??= e;
            }

            lock (Gate)
            {
                _done = upTo;
                Monitor.PulseAll(Gate);
            }

            foreach (var write in batch.Where(w => w.Saved != null && w.Error == null))
                try { write.Saved(); }
                catch (Exception e) { Logger.WarnException(e, "After a queued database write:"); }
        }
    }

    private static void Save(List<Write> batch)
    {
        var error = SaveTogether(batch, out var refused);
        if (error == null) return;
        // One row the database refuses must not take the others with it.
        if (refused && batch.Count > 1)
        {
            foreach (var write in batch) Save(new List<Write> { write });
            return;
        }
        foreach (var write in batch) write.Error = error;
        if (error is StaleStateException)
            Logger.Warn($"Queued {batch[0].Kind} of a {batch[0].Row?.GetType().Name} that is no longer in the database.");
        else
            Logger.ErrorException(error, $"Gave up {batch.Count} queued database write(s), first {batch[0].Kind} {batch[0].Row?.GetType().Name}:");
    }

    private static Exception SaveTogether(List<Write> batch, out bool refused)
    {
        refused = false;
        var started = Stopwatch.GetTimestamp();
        var number = ++_batch;
        for (var attempt = 1; ; attempt++)
        {
            var committing = false;
            var serverProcess = 0;
            Exception error = null;
            IStatelessSession session = null;
            ITransaction transaction = null;
            try
            {
                session = SessionProvider.SessionFactory.OpenStatelessSession();
                serverProcess = (session.Connection as NpgsqlConnection)?.ProcessID ?? 0;
                EnsureMark(session);
                transaction = session.BeginTransaction();
                if (Mark(session, number))
                    foreach (var write in batch) Apply(session, write);
                committing = true;
                transaction.Commit();
            }
            catch (Exception e) { error = e; }
            // Closing a broken connection throws too, and must not hide the first error.
            try { transaction?.Dispose(); } catch (Exception e) { Logger.Debug("Closing a transaction: {0}", e.Message); }
            try { session?.Dispose(); } catch (Exception e) { Logger.Debug("Closing a session: {0}", e.Message); }

            if (error == null)
            {
                lock (Gate) _failingSince = 0;
                foreach (var write in batch.Where(w => w.Kind is Kind.Insert)) write.Persister.SetIdentifier(write.Row, write.NewId);
                if (attempt > 1) Logger.Info($"{batch.Count} queued row(s) saved after {attempt} attempts.");
                return null;
            }
            // An error while committing leaves open whether it happened: only the next attempt's Mark can tell.
            if (!committing && !IsConnectionTrouble(error))
            {
                refused = true;
                return error;
            }
            lock (Gate) if (_failingSince == 0) _failingSince = Stopwatch.GetTimestamp();
            Logger.Warn($"Saving {batch.Count} row(s) failed, attempt {attempt}: {error.GetBaseException().Message}");
            if (Stopwatch.GetElapsedTime(started) > GiveUpAfter) return error;
            // The pool still holds connections to the server that went away.
            NpgsqlConnection.ClearAllPools();
            Thread.Sleep(Math.Min(5000, 50 << Math.Min(attempt, 7)));
            if (serverProcess != 0) EndAbandoned(serverProcess);
        }
    }

    // False when this batch is in the database already. Takes the row's lock first, so an earlier attempt whose commit is
    // still on its way is over, one way or the other, before the answer.
    private static bool Mark(IStatelessSession session, long number)
    {
        var moved = session.CreateQuery("update DBWriteQueueMark set Batch = :number where Id = :run and Batch <> :number")
            .SetInt64("number", number).SetString("run", RunId).ExecuteUpdate();
        if (moved == 1) return true;
        if (session.Get<DBWriteQueueMark>(RunId) != null) return false;
        _marked = false;
        throw new IOException("The write queue's own row is gone.");
    }

    // Before the first batch and on its own: made inside that batch, a lost commit could not be told from a refused row.
    private static void EnsureMark(IStatelessSession session)
    {
        if (_marked) return;
        if (session.Get<DBWriteQueueMark>(RunId) == null)
            session.Insert(new DBWriteQueueMark { Id = RunId, Batch = 0 });
        _marked = true;
    }

    // The server may not have noticed that the connection is gone, and its transaction would keep the rows locked.
    private static void EndAbandoned(int serverProcess)
    {
        try
        {
            using var session = SessionProvider.SessionFactory.OpenStatelessSession();
            session.CreateSQLQuery("select count(pg_terminate_backend(pid)) from pg_stat_activity where pid = :pid and state like 'idle in transaction%'")
                .SetInt32("pid", serverProcess).UniqueResult();
        }
        catch (Exception e) { Logger.Debug("Ending an abandoned transaction: {0}", e.Message); }
    }

    private static void Apply(IStatelessSession session, Write write)
    {
        var implementor = session.GetSessionImplementation();
        // Its insert was refused. Writing it now could bring back an item that is gone.
        if (write.Kind is Kind.Update or Kind.Delete && write.Persister.GetIdentifier(write.Row) is null or 0UL)
            throw new StaleStateException("The row was never saved.");
        switch (write.Kind)
        {
            case Kind.Work:
                write.Work(session);
                break;
            case Kind.Insert:
                write.NewId ??= write.Persister.IdentifierGenerator.Generate(implementor, write.Row);
                write.Persister.Insert(write.NewId, write.State, write.Row, implementor);
                break;
            case Kind.Update:
                write.Persister.Update(write.Persister.GetIdentifier(write.Row), write.State, null, false, null, null, write.Row, null, implementor);
                break;
            case Kind.Delete:
                write.Persister.Delete(write.Persister.GetIdentifier(write.Row), null, write.Row, implementor);
                break;
        }
    }

    private static bool IsConnectionTrouble(Exception error)
    {
        for (var e = error; e != null; e = e.InnerException)
            switch (e)
            {
                case PostgresException refused:
                    return refused.IsTransient || refused.SqlState.StartsWith("08") || refused.SqlState.StartsWith("57P");
                case NpgsqlException or IOException or SocketException or TimeoutException or ObjectDisposedException:
                    return true;
            }
        return false;
    }

    #endregion
}
