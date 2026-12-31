using System;
using Microsoft.Data.Sqlite;
using NHibernate;
using System.Linq;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.Core.Logging;
using System.Collections.Generic;
using NHibernate.Linq;

namespace DiIiS_NA.Core.Storage
{
	public static class DBSessions
	{
		private static Object _sessionLock = new object();
		private static IStatelessSession _worldSession = null;

		private static readonly Logger Logger = LogManager.CreateLogger("DB");

		public static IStatelessSession WorldSession
		{
			get
			{
				lock (_sessionLock)
				{
					if (_worldSession == null || !_worldSession.IsOpen)
					{
						_worldSession = WorldSceneBase.Provider.SessionFactory.OpenStatelessSession();
					}
				}
				return _worldSession;
			}
		}

		public static void SessionSave(Object obj)
		{
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				session.Insert(obj);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}

		// Games queue writes of these two rows, so every other write of them has to stand in the same queue: written past it,
		// a queued older copy would overwrite it.
		public static void SessionUpdate(Object obj)
		{
			if (obj is DBToon or DBGameAccount)
			{
				DbWriteQueue.Update(obj).Wait();
				return;
			}
			DbWriteQueue.Flush(obj.GetType());
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				session.Update(obj);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}

		public static void InTransaction(Action<IStatelessSession> write)
		{
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				using var transaction = session.BeginTransaction();
				write(session);
				transaction.Commit();
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}

		public static void SessionDelete(Object obj)
		{
			DbWriteQueue.Flush(obj.GetType());
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				session.Delete(obj);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}

		public static List<T> SessionQueryWhereContains<T>(System.Linq.Expressions.Expression<Func<T, object>> expression, List<ulong> list) where T : class
		{
			DbWriteQueue.Flush(typeof(T));
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				return session.QueryOver<T>().WhereRestrictionOn(expression).IsIn(list).List().ToList();
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}

		public static List<T> SessionQuery<T>()
		{
			DbWriteQueue.Flush(typeof(T));
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				return session.Query<T>().ToList();
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}

		public static List<T> SessionQueryWhere<T>(System.Linq.Expressions.Expression<System.Func<T, bool>> predicate) where T : class
		{
			DbWriteQueue.Flush(typeof(T));
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				return session.QueryOver<T>().Where(predicate).List().ToList();
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}

		public static T SessionQuerySingle<T>(System.Linq.Expressions.Expression<System.Func<T, bool>> predicate) where T : class
		{
			DbWriteQueue.Flush(typeof(T));
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				return session.Query<T>().Single(predicate);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}

		public static T SessionGet<T>(Object obj)
		{
			DbWriteQueue.Flush(typeof(T));
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				return (T)session.Get<T>(obj);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}

		public static bool SessionAny<T>()
		{
			try
			{
				using IStatelessSession session = AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				return session.Query<T>().Any();
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "Unhandled DB exception caught:");
				throw;
			}
		}
	}
}
