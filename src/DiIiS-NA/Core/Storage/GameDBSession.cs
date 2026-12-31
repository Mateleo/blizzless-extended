using System;
using System.Collections.Generic;
using NHibernate;

namespace DiIiS_NA.Core.Storage
{
	// A game's way to the database: reads run at once, writes are queued and return without waiting (DbWriteQueue).
	public class GameDBSession
	{
		public void Enqueue(Action<IStatelessSession> work, Action saved = null, params Type[] writes) =>
			DbWriteQueue.Enqueue(work, saved, writes);

		public void SessionSave(object row)
		{
			if (row != null) DbWriteQueue.Insert(row);
		}

		// An item that was used up has no row any more (its DBInventory is null).
		public void SessionUpdate(object row)
		{
			if (row != null) DbWriteQueue.Update(row);
		}

		public void SessionDelete(object row)
		{
			if (row != null) DbWriteQueue.Delete(row);
		}

		public List<T> SessionQueryWhere<T>(System.Linq.Expressions.Expression<Func<T, bool>> predicate) where T : class =>
			DBSessions.SessionQueryWhere(predicate);

		public T SessionGet<T>(object id) => DBSessions.SessionGet<T>(id);
	}
}
