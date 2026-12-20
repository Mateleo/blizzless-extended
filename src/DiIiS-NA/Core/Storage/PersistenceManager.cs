using System;
using System.Reflection;
using Microsoft.Data.Sqlite;
using System.Collections.Generic;
using System.Collections;
using System.Linq;

namespace DiIiS_NA.Core.Storage
{
	public class PersistentPropertyAttribute : Attribute
	{
		public string Name { get; private set; }
		public int Count { get; private set; }

		public PersistentPropertyAttribute(string name) { Name = name; Count = 1; }
		public PersistentPropertyAttribute() { }
		public PersistentPropertyAttribute(string name, int count) { Name = name; Count = count; }
	}

	public class PersistenceManager
	{
		private class PersistentProperty
		{
			public static IEnumerable<PersistentProperty> GetPersistentProperties(Type t, string hierarchy, Type parent)
			{
				foreach (var property in t.GetProperties(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public))
				{
					if (property.GetCustomAttributes(typeof(PersistentPropertyAttribute), false).Length > 0)
					{
						yield return new PersistentProperty(property, hierarchy, parent);
					}
				}
			}

			private string hierarchy;
			private Type parent;

			public PropertyInfo Property { get; private set; }
			public string ColumnName { get; private set; }
			public int ArrayCount { get; private set; }
			public bool IsGenericList
			{
				get
				{
					return (Property.PropertyType.IsGenericType && Property.PropertyType.GetGenericTypeDefinition() == typeof(List<>));
				}
			}

			public bool IsGenericDictionary
			{
				get
				{
					return (Property.PropertyType.IsGenericType && Property.PropertyType.GetGenericTypeDefinition() == typeof(Dictionary<,>));
				}
			}

			public bool IsSimpleType
			{
				get
				{
					return Property.PropertyType.Namespace == "System" || Property.PropertyType.IsEnum;
				}
			}

			public bool IsInlinedType
			{
				get
				{
					return !(IsSimpleType || IsGenericDictionary || IsGenericList);
				}
			}

			public Type Type
			{
				get
				{
					return Property.PropertyType;
				}
			}
			public String RelationTableName
			{
				get
				{
					return (parent == null ? Property.DeclaringType.Name : parent.Name) + "_" + ListType.Name + "_" + ColumnName;
				}
			}

			public Type ListType
			{
				get
				{
					if (IsGenericList) return Type.GetGenericArguments()[0];
					if (IsGenericDictionary) return Type.GetGenericArguments()[1];
					throw new Exception("Not a list");
				}
			}

			public PersistentProperty(PropertyInfo p, string hierarchy, Type parent)
			{
				Property = p;
				this.parent = parent;
				PersistentPropertyAttribute pa = (PersistentPropertyAttribute)p.GetCustomAttributes(typeof(PersistentPropertyAttribute), false)[0];
				ColumnName = hierarchy + (pa.Name == null ? pa.Name : pa.Name);
				ArrayCount = pa.Count;
				this.hierarchy = hierarchy;

				if (Type.IsArray && ArrayCount == -1 && Type != typeof(byte[]))
					throw new Exception(String.Format("Field {0} is a dynamic array. Dynamic Arrays are only supported for bytes. Use a generic list instead.", p.Name));
			}
		}

		private static byte[] StringToByteArray(String hex)
		{
			int NumberChars = hex.Length;
			byte[] bytes = new byte[NumberChars / 2];
			for (int i = 0; i < NumberChars; i += 2)
				bytes[i / 2] = Convert.ToByte(hex.Substring(i, 2), 16);
			return bytes;
		}

		private static readonly object _dbLock = new();
		private static HashSet<string> _existingTables;

		private static HashSet<string> GetExistingTables()
		{
			var tables = System.Threading.Volatile.Read(ref _existingTables);
			if (tables != null) return tables;
			lock (_dbLock)
			{
				if (_existingTables == null)
				{
					var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
					using (var cmd = new SqliteCommand("SELECT name FROM sqlite_master WHERE type='table'", DBManager.MPQMirror))
					using (var reader = cmd.ExecuteReader())
					{
						while (reader.Read())
							set.Add(reader.GetString(0));
					}
					System.Threading.Volatile.Write(ref _existingTables, set);
				}
				return _existingTables;
			}
		}

		private static bool tableExists(string name)
		{
			return GetExistingTables().Contains(name);
		}

		#region Loading

		public static object Load(Type type, string id)
		{
			var instance = Activator.CreateInstance(type);
			LoadPartial(instance, id);
			return instance;
		}

		public static void LoadPartial(object o, string id)
		{
			if (tableExists(o.GetType().Name))
			{
				lock (_dbLock)
				{
					using (var cmd = new SqliteCommand(String.Format("SELECT * FROM {0} WHERE Id={1}", o.GetType().Name, id), DBManager.MPQMirror))
					using (var reader = cmd.ExecuteReader())
					{
						if (reader.Read() && reader.HasRows)
						{
							Load(o, null, reader);
						}
					}
				}
			}
		}

		private static string genericListsql = "SELECT * FROM {0} JOIN {1} ON {0}.{1}Id = {1}.Id WHERE {2}Id = {3}";

		private static void Load(object o, Type parent, SqliteDataReader reader, string embeddedPrefix = "")
		{
			foreach (var property in PersistentProperty.GetPersistentProperties(o.GetType(), embeddedPrefix, parent))
			{
				string entryId = reader["Id"].ToString();

				if (property.IsGenericList)
				{
					using (var cmd = new SqliteCommand(String.Format(genericListsql, property.RelationTableName, property.ListType.Name, parent == null ? o.GetType().Name : parent.Name, entryId), DBManager.MPQMirror))
					{
						var itemReader = cmd.ExecuteReader();
						var list = Activator.CreateInstance(property.Type);

						if (itemReader.HasRows)
						{
							while (itemReader.Read())
							{
								var item = Activator.CreateInstance(property.ListType);
								Load(item, null, itemReader);
								(list as IList).Add(item);
							}
						}
						property.Property.SetValue(o, list, null);

					}
					continue;
				}

				if (property.IsGenericDictionary)
				{
					using (var cmd = new SqliteCommand(String.Format(genericListsql, property.RelationTableName, property.ListType.Name, parent == null ? o.GetType().Name : parent.Name, entryId), DBManager.MPQMirror))
					{
						var itemReader = cmd.ExecuteReader();
						var dictionary = Activator.CreateInstance(property.Type);

						if (itemReader.HasRows)
						{
							while (itemReader.Read())
							{
								var item = Activator.CreateInstance(property.ListType);
								Load(item, null, itemReader);
								(dictionary as IDictionary).Add(Convert.ChangeType(itemReader["Key"], property.Type.GetGenericArguments()[0]), item);
							}
						}
						property.Property.SetValue(o, dictionary, null);

					}
					continue;
				}

				if (property.Type.Namespace == "System")
				{
					if (property.Type.IsArray)
					{
						if (property.ArrayCount == -1)
						{
							byte[] blob = StringToByteArray(reader[property.ColumnName].ToString().Replace("-", ""));
							property.Property.SetValue(o, blob, null);
						}
						else
						{
							Array vals = (Array)Activator.CreateInstance(property.Type, property.ArrayCount);
							for (int i = 0; i < vals.Length; i++)
							{
								vals.SetValue(Convert.ChangeType(reader[property.ColumnName + "_" + i.ToString()], property.Type.GetElementType()), i);
							}

							property.Property.SetValue(o, vals, null);
						}
					}
					else
					{
						property.Property.SetValue(o, Convert.ChangeType(reader[property.ColumnName], property.Type), null);
					}
					continue;
				}

				if (property.Type.IsEnum)
				{
					property.Property.SetValue(o, Enum.Parse(property.Type, reader[property.ColumnName].ToString(), true), null);
					continue;
				}

				if (Convert.ToBoolean(reader[property.ColumnName + "_"]))
				{
					var embedded = Activator.CreateInstance(property.Type);
					Load(embedded, o.GetType(), reader, property.ColumnName + "_");
					property.Property.SetValue(o, embedded, null);
				}
			}
		}

		#endregion

		#region Table creation

		private static void CreateTableForType(Type type, Type parent, Dictionary<string, Type> values, string embeddedPrefix = "")
		{
			foreach (var property in PersistentProperty.GetPersistentProperties(type, embeddedPrefix, parent))
			{
				if (property.IsSimpleType)
				{
					if (property.Type.IsArray && property.ArrayCount != -1)
					{
						for (int i = 0; i < property.ArrayCount; i++)
						{
							values.Add(property.ColumnName + "_" + i, property.Property.PropertyType);
						}
					}
					else
					{
						values.Add(property.ColumnName, property.Type);
					}
					continue;
				}

				if (property.IsGenericList || property.IsGenericDictionary)
				{
					string query = "";

					if (property.IsGenericList)
					{
						query = "CREATE TABLE {0} ({1}Id NUMERIC, {2}Id NUMERIC)";
					}

					if (property.IsGenericDictionary)
					{
						query = "CREATE TABLE {0} ({1}Id NUMERIC, {2}Id NUMERIC, Key TEXT)";
					}

					query = String.Format(query, property.RelationTableName, parent == null ? type.Name : parent.Name, property.ListType.Name);

					using (var cmd = new SqliteCommand(query, DBManager.MPQMirror))
					{
						cmd.ExecuteNonQuery();
					}

					CreateTableForType(property.ListType, null, new Dictionary<string, Type>());
					continue;
				}

				values.Add(property.ColumnName + "_", typeof(string));
				CreateTableForType(property.Type, parent == null ? type : parent, values, property.ColumnName + "_");
			}

			if (parent == null && !tableExists(type.Name))
			{
				if (type.Namespace == "System")
				{
					values.Add("Value", typeof(string));
				}

				var columnDefinitions = values.Select(v => v.Key + " " + ((v.Value == typeof(String) || v.Value == typeof(byte[])) ? "TEXT" : "NUMERIC")).ToList<string>();
				columnDefinitions.Add("Id INTEGER PRIMARY KEY");
				var tableDefinition = String.Join(",", columnDefinitions.ToArray<string>());

				using (var cmd = new SqliteCommand(String.Format("CREATE TABLE {0} ({1})", type.Name, tableDefinition), DBManager.MPQMirror))
				{
					cmd.ExecuteNonQuery();
				}
				lock (_dbLock)
				{
					_existingTables?.Add(type.Name);
				}
			}
		}

		#endregion

		#region Saving

		public static void SavePartial(object o, string id)
		{
			if (!tableExists(o.GetType().Name))
			{
				CreateTableForType(o.GetType(), null, new Dictionary<string, Type>());
			}

			Save(o, id, new Dictionary<string, string>());
		}

		public static void Save(object o, string name, string id = null)
		{
			if (!tableExists(o.GetType().Name))
			{
				CreateTableForType(o.GetType(), null, new Dictionary<string, Type>());
			}

			id = Save(o, id, new Dictionary<string, string>());

			using (var cmd = new SqliteCommand(String.Format("INSERT INTO TOC (SNOGroup, SNOId, Name) VALUES ('{0}', '{1}', '{2}')", o.GetType().Name, id, name), DBManager.MPQMirror))
			{
				cmd.ExecuteNonQuery();
			}
		}

		private static string Save(object o, string id, Dictionary<string, string> values, string embeddedPrefix = "")
		{
			id = SaveBasic(o, null, id, values, embeddedPrefix);
			SaveEnumerations(o, null, id, embeddedPrefix);
			return id;
		}

		private static string SaveBasic(object o, Type parent, string id, Dictionary<string, string> values, string embeddedPrefix = "")
		{
			if (o == null) return "";

			if (o.GetType().Namespace != "System" && !o.GetType().IsEnum)
			{

				foreach (var property in PersistentProperty.GetPersistentProperties(o.GetType(), embeddedPrefix, parent))
				{
					if (property.IsSimpleType)
					{
						if (property.Type.IsArray)
						{
							if (property.ArrayCount == -1)
							{
								values.Add(property.ColumnName, "'" + BitConverter.ToString((byte[])property.Property.GetValue(o, null)) + "'");
							}
							else
							{
								for (int i = 0; i < property.ArrayCount; i++)
								{
									values.Add(property.ColumnName + "_" + i, "'" + (property.Property.GetValue(o, null) as Array).GetValue(i).ToString() + "'");
								}
							}
						}
						else
						{
							values.Add(property.ColumnName, "'" + property.Property.GetValue(o, null).ToString() + "'");
						}
					}

					if (property.IsInlinedType)
					{
						values.Add(property.ColumnName + "_", "'" + (property.Property.GetValue(o, null) != null).ToString() + "'");
						SaveBasic(property.Property.GetValue(o, null), parent == null ? o.GetType() : parent, id, values, property.ColumnName + "_");
					}
				}

			}
			else
			{
				values.Add("Value", o.ToString());
			}

			if (parent == null)
			{

				if (id != null)
				{
					values.Add("Id", id);
				}

				string cnames = String.Join(",", (new List<string>(values.Keys).ToArray()));
				string cvalues = String.Join(",", (new List<string>(values.Values).ToArray()));

				using (var cmd = new SqliteCommand(String.Format("INSERT INTO {0} ({1}) VALUES ({2})", o.GetType().Name, cnames, cvalues), DBManager.MPQMirror))
				{
					cmd.ExecuteNonQuery();

					using (var last = new SqliteCommand("SELECT last_insert_rowid()", DBManager.MPQMirror))
					{
						id = last.ExecuteScalar().ToString();
					}
				}
			}

			return id;
		}

		private static void SaveEnumerations(object o, Type parent, string id, string embeddedPrefix = "")
		{
			if (o == null) return;

			foreach (var property in PersistentProperty.GetPersistentProperties(o.GetType(), embeddedPrefix, parent))
			{
				if (property.IsInlinedType)
				{
					SaveEnumerations(property.Property.GetValue(o, null), parent == null ? o.GetType() : parent, id, property.ColumnName + "_");
				}

				if (property.IsGenericList)
				{
					IList list = (IList)property.Property.GetValue(o, null);

					foreach (var item in list)
					{
						string newId = Save(item, null, new Dictionary<string, string>(), "");

						using (var cmd = new SqliteCommand(String.Format(
							"INSERT INTO {4} ({0}Id, {1}Id) VALUES ({2}, {3})",
							parent == null ? o.GetType().Name : parent.Name,
							property.ListType.Name,
							id,
							newId,
							property.RelationTableName
							), DBManager.MPQMirror))
						{
							cmd.ExecuteNonQuery();
						}
					}
				}

				if (property.IsGenericDictionary)
				{
					IDictionary dictionary = (IDictionary)property.Property.GetValue(o, null);

					foreach (var item in dictionary.Keys)
					{
						string newId = Save(dictionary[item], null, new Dictionary<string, string>(), "");

						using (var cmd = new SqliteCommand(String.Format(
							"INSERT INTO {4} ({0}Id, {1}Id, Key) VALUES ({2}, {3}, {5})",
							parent == null ? o.GetType().Name : parent.Name,
							property.ListType.Name,
							id,
							newId,
							property.RelationTableName,
							item
							), DBManager.MPQMirror))
						{
							cmd.ExecuteNonQuery();
						}
					}
				}

			}
		}

		#endregion
	}
}
