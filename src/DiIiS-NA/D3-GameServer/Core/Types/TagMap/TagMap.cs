using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using CrystalMpq;
using Gibbed.IO;
using System.Reflection;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.MPQ.FileFormats.Types;
using DiIiS_NA.GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.Core.Types.TagMap
{
	public class TagMap : ISerializableData, IEnumerable<TagMapEntry>
	{
		private struct RawEntry
		{
			public int TagID;
			public int Type;
			public int IntBits;
			public ScriptFormula ScriptFormula;
		}

		// Compact flat array instead of Dictionary<int, TagMapEntry>: ~40% of TagMaps are empty and non-empty
		// ones average <3 entries, so avoiding per-TagMap Dictionary + buckets + Entry[] + TagMapEntry objects
		// saves ~35 MB on the live heap while keeping small lookups faster via contiguous scan.
		private RawEntry[] _entries = Array.Empty<RawEntry>();

		public int TagMapSize { get; private set; }

		[PersistentProperty("TagMapEntries")]
		private Dictionary<int, TagMapEntry> _tagMapEntries
		{
			get
			{
				var dict = new Dictionary<int, TagMapEntry>(_entries.Length);
				for (int i = 0; i < _entries.Length; i++)
					dict[_entries[i].TagID] = ToTagMapEntry(_entries[i]);
				return dict;
			}
			set
			{
				if (value == null || value.Count == 0)
				{
					_entries = Array.Empty<RawEntry>();
					return;
				}
				var arr = new RawEntry[value.Count];
				int idx = 0;
				foreach (var kv in value)
					arr[idx++] = FromEntry(kv.Key, kv.Value);
				_entries = arr;
			}
		}

		//[Obsolete("Use TagKeys instead. If it is missing create it.")]
		public List<TagMapEntry> TagMapEntries
		{
			get
			{
				var list = new List<TagMapEntry>(_entries.Length);
				for (int i = 0; i < _entries.Length; i++)
					list.Add(ToTagMapEntry(_entries[i]));
				return list;
			}
		}

		private static RawEntry FromEntry(int key, TagMapEntry entry) => new RawEntry
		{
			TagID = key,
			Type = entry.Type,
			IntBits = entry.Type == 1 ? BitConverter.SingleToInt32Bits(entry.Float) : entry.Int,
			ScriptFormula = entry.ScriptFormula
		};

		private static TagMapEntry ToTagMapEntry(in RawEntry e) =>
			new TagMapEntry(e.Type, e.TagID, e.IntBits, e.ScriptFormula);

		private int FindIndex(int key)
		{
			var entries = _entries;
			for (int i = 0; i < entries.Length; i++)
				if (entries[i].TagID == key)
					return i;
			return -1;
		}

		private int GetIndexOrThrow(int key)
		{
			int idx = FindIndex(key);
			if (idx < 0)
				throw new KeyNotFoundException($"The given key '{key}' was not present in the TagMap.");
			return idx;
		}

		#region compile a dictionary to access keys from ids. If you need a readable name for a TagID, look up its key and get its name.
		// This is a combination of all dictionaries, so it HAS COLLISIONS
		// This is mainly for debugging purposes, if you have a tagID and want to know what key it is / might be
		private static Dictionary<int, List<TagKey>> tags = new Dictionary<int, List<TagKey>>();

		public static List<TagKey> GetKeys(int index)
		{
			return tags.ContainsKey(index) ? tags[index] : new List<TagKey>();
		}

		static TagMap()
		{
			foreach (Type t in new Type[] { typeof(MarkerKeys), typeof(ActorKeys), typeof(PowerKeys), typeof(AnimationSetKeys) })
				foreach (FieldInfo field in t.GetFields())
				{
					TagKey key = field.GetValue(null) as TagKey;
					if (!tags.ContainsKey(key.ID))
						tags.Add(key.ID, new List<TagKey>());

					tags[key.ID].Add(key);
				}
		}
		#endregion

		public TagMap()
		{
		}


		//[Obsolete("Use TagKeys instead. If it is missing create it")]
		public bool ContainsKey(int key) { return FindIndex(key) >= 0; }
		public bool ContainsKey(TagKey key) { return FindIndex(key.ID) >= 0; }

		public void Add(TagKey key, TagMapEntry entry)
		{
			if (FindIndex(key.ID) >= 0)
				throw new ArgumentException($"An item with the same key has already been added. Key: {key.ID}");
			var old = _entries;
			var next = new RawEntry[old.Length + 1];
			Array.Copy(old, next, old.Length);
			next[old.Length] = FromEntry(key.ID, entry);
			_entries = next;
		}

		public void Remove(TagKey key)
		{
			int idx = FindIndex(key.ID);
			if (idx < 0) return;
			var old = _entries;
			if (old.Length == 1)
			{
				_entries = Array.Empty<RawEntry>();
				return;
			}
			var next = new RawEntry[old.Length - 1];
			if (idx > 0) Array.Copy(old, 0, next, 0, idx);
			if (idx < old.Length - 1) Array.Copy(old, idx + 1, next, idx, old.Length - idx - 1);
			_entries = next;
		}

		/// <summary>A copy of this map without one key; the original is untouched.</summary>
		public TagMap Without(TagKey key)
		{
			var copy = new TagMap { _entries = (RawEntry[])_entries.Clone() };
			copy.Remove(key);
			return copy;
		}

		public void Replace(TagKey key, TagMapEntry entry) // erekose
		{
			int idx = FindIndex(key.ID);
			if (idx >= 0)
				_entries[idx] = FromEntry(key.ID, entry);
		}


		public void Read(Stream stream)
		{
			TagMapSize = stream.ReadValueS32();
			if (TagMapSize <= 0)
			{
				_entries = Array.Empty<RawEntry>();
				return;
			}

			var entries = new RawEntry[TagMapSize];
			for (int i = 0; i < TagMapSize; i++)
			{
				int type = stream.ReadValueS32();
				int tagId = stream.ReadValueS32();
				int intBits = 0;
				ScriptFormula formula = null;

				switch (type)
				{
					case 0:
					case 2: // SNO
					case 3:
					case 5:
					case 6:
					case 7:
						intBits = stream.ReadValueS32();
						break;
					case 1:
						intBits = BitConverter.SingleToInt32Bits(stream.ReadValueF32());
						break;
					case 4:
						formula = new ScriptFormula(stream);
						break;
					default:
						System.Diagnostics.Debugger.Break();
						intBits = stream.ReadValueS32();
						break;
				}

				entries[i] = new RawEntry
				{
					TagID = tagId,
					Type = type,
					IntBits = intBits,
					ScriptFormula = formula
				};
			}
			_entries = entries;
		}

		#region accessors

		// An entry holds one 4-byte value; as with the separate Int and Float fields of TagMapEntry, an int read of a
		// float entry is 0 and a float read of a non-float entry is 0f, rather than the other type's bits.
		private static int IntOf(in RawEntry e) => e.Type == 1 ? 0 : e.IntBits;

		public int this[TagKeyInt key]
		{
			get
			{
				return IntOf(_entries[GetIndexOrThrow(key.ID)]);
			}
			set
			{
				_entries[GetIndexOrThrow(key.ID)].IntBits = value;
			}
		}

		public float this[TagKeyFloat key]
		{
			get
			{
				var e = _entries[GetIndexOrThrow(key.ID)];
				return e.Type == 1 ? BitConverter.Int32BitsToSingle(e.IntBits) : 0f;
			}
		}

		public ScriptFormula this[TagKeyScript key]
		{
			get
			{
				return _entries[GetIndexOrThrow(key.ID)].ScriptFormula;
			}
		}

		public SNOHandle this[TagKeySNO key]
		{
			get
			{
				return new SNOHandle(IntOf(_entries[GetIndexOrThrow(key.ID)]));
			}
		}

		public GizmoGroup this[TagKeyGizmoGroup key]
		{
			get
			{
				return (GizmoGroup)IntOf(_entries[GetIndexOrThrow(key.ID)]);
			}
		}


		//[Obsolete("Use TagKeys instead. If it is missing create it")]
		public TagMapEntry this[int key]
		{
			get
			{
				return ToTagMapEntry(_entries[GetIndexOrThrow(key)]);
			}
		}

		#endregion

		internal int StructuralHashCode()
		{
			var entries = _entries;
			int xor = entries.Length;
			for (int i = 0; i < entries.Length; i++)
			{
				ref readonly var e = ref entries[i];
				int eh = e.Type == 4
					? HashCode.Combine(e.TagID, e.Type, e.ScriptFormula?.OpCodeName)
					: HashCode.Combine(e.TagID, e.Type, e.IntBits);
				xor ^= eh;
			}
			return xor;
		}

		internal bool StructuralEquals(TagMap other)
		{
			if (ReferenceEquals(this, other)) return true;
			if (other == null) return false;
			var a = _entries;
			var b = other._entries;
			if (a.Length != b.Length) return false;
			for (int i = 0; i < a.Length; i++)
			{
				ref readonly var e = ref a[i];
				int idx = other.FindIndex(e.TagID);
				if (idx < 0) return false;
				ref readonly var oe = ref b[idx];
				if (e.Type != oe.Type) return false;
				if (e.Type == 4)
				{
					if (e.ScriptFormula?.OpCodeName != oe.ScriptFormula?.OpCodeName) return false;
				}
				else if (e.Type == 1)
				{
					if (BitConverter.Int32BitsToSingle(e.IntBits) != BitConverter.Int32BitsToSingle(oe.IntBits)) return false;
				}
				else
				{
					if (e.IntBits != oe.IntBits) return false;
				}
			}
			return true;
		}

		#region enumurators

		public IEnumerator<TagMapEntry> GetEnumerator()
		{
			var entries = _entries;
			for (int i = 0; i < entries.Length; i++)
				yield return ToTagMapEntry(entries[i]);
		}

		System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}

		#endregion
	}


	public abstract class TagKey
	{
		public int ID { get; private set; }
		public string Name { get; set; }

		public TagKey(int id) { ID = id; }
	}

	public class TagKeyInt : TagKey { public TagKeyInt(int id) : base(id) { } public int GetValue(TagMapEntry entry) { return entry.Int; } }
	public class TagKeyFloat : TagKey { public TagKeyFloat(int id) : base(id) { } public float GetValue(TagMapEntry entry) { return entry.Float; } }
	public class TagKeyScript : TagKey { public TagKeyScript(int id) : base(id) { } public ScriptFormula GetValue(TagMapEntry entry) { return entry.ScriptFormula; } }
	public class TagKeySNO : TagKey { public TagKeySNO(int id) : base(id) { } public SNOHandle GetValue(TagMapEntry entry) { return new SNOHandle(entry.Int); } }


	public class TagMapEntry
	{
		[PersistentProperty("Type")]
		public int Type { get; private set; }

		[PersistentProperty("TagID")]
		public int TagID { get; private set; }

		[PersistentProperty("ScriptFormula")]
		public ScriptFormula ScriptFormula { get; private set; }

		[PersistentProperty("Int")]
		public int Int { get; set; }

		[PersistentProperty("Float")]
		public float Float { get; private set; }

		public TagMapEntry() { }

		public TagMapEntry(int tag, int value, int type)
		{
			Type = type;
			TagID = tag;
			Int = value;
		}

		internal TagMapEntry(int type, int tagId, int intBits, ScriptFormula formula)
		{
			Type = type;
			TagID = tagId;
			if (type == 1)
				Float = BitConverter.Int32BitsToSingle(intBits);
			else if (type == 4)
				ScriptFormula = formula;
			else
				Int = intBits;
		}

		public override string ToString()
		{
			List<TagKey> keys = TagMap.GetKeys(TagID);

			if (keys.Count == 0)
				switch (Type)
				{
					case 1: return String.Format("{0} = {1}", TagID.ToString(), Float);
					case 4: return String.Format("{0} = {1}", TagID.ToString(), ScriptFormula);
					default: return String.Format("{0} = {1}", TagID.ToString(), Int);
				}

			if (keys.Count == 1)
			{
				var value = keys.First().GetType().GetMethod("GetValue").Invoke(keys.First(), new object[] { this });
				return String.Format("{0} = {1}", keys.First().Name, value == null ? "null" : value.ToString());
			}

			return String.Format("Ambigious key: Depending of the context it one of {0}", String.Join(",", keys.Select(x => x.Name).ToArray()));

		}

		public TagMapEntry(Stream stream)
		{
			Type = stream.ReadValueS32();
			TagID = stream.ReadValueS32();

			switch (Type)
			{
				case 0:
					Int = stream.ReadValueS32();
					break;
				case 1:
					Float = stream.ReadValueF32();
					break;
				case 2: // SNO
					Int = stream.ReadValueS32();
					break;

				// TODO: Create strong type for gbid (at least i think they are)
				case 3:
					Int = stream.ReadValueS32();
					break;

				case 4:
					ScriptFormula = new ScriptFormula(stream);
					break;

				// TODO: Strong type for group hashes
				case 5:
					Int = stream.ReadValueS32();
					break;

				// Todo: Strong type for ... hmmm.. is that a gameattributeindex?
				case 6:
					Int = stream.ReadValueS32();
					break;

				// Todo: Strong type fo StartingLocationID
				case 7:
					Int = stream.ReadValueS32();
					break;

				default:
					// if this break hits, blizz introduced a new key type and most likey we should have to react to it
					System.Diagnostics.Debugger.Break();
					Int = stream.ReadValueS32();
					break;
			}
		}
	}
}
