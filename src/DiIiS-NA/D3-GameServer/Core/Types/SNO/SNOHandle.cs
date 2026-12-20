using CrystalMpq;
using System.IO;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.GameServer.MessageSystem;
using Gibbed.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.Core.Types.SNO
{
	public class InvalidSnoException : Exception { public InvalidSnoException(string message) : base(message) { } }

	public class SNOHandle
	{
		private const int NO_ID = -1;

		public SNOGroup? Group
		{
			get
			{
				if (!_isInitialized) Initialize();
				return _group.Value;
			}
		}

		[PersistentProperty("Id")]
		public int Id { get; private set; }

		public FileFormat Target
		{
			get
			{
				if (!_isInitialized) Initialize();
				return _target;
			}
		}

		public bool IsValid
		{
			get
			{
				if (!_isInitialized) Initialize();
				return _isValid;
			}
		}

		public string Name
		{
			get
			{
				if (!_isInitialized) Initialize();
				return _name;
			}
		}

		private string _name = "";
		private FileFormat _target = null;
		private SNOGroup? _group = null;
		private bool _isValid = false;
		private bool _isInitialized = false;

		public SNOHandle() { }

		public SNOHandle(SNOGroup group, int id)
		{
			_group = group;
			Id = id;
		}

		public SNOHandle(int snoId)
		{
			Id = snoId;
			if (snoId == NO_ID)
				_group = SNOGroup.None;
		}

		private void Initialize()
		{
			_isInitialized = true;
			if (!_group.HasValue)
			{
				foreach (var pair in MPQStorage.Data.Assets)
					if (pair.Value.ContainsKey(Id))
					{
						_group = pair.Key;
						break;
					}
			}

			if (_group.HasValue)
				if (MPQStorage.Data != null && MPQStorage.Data.Assets.ContainsKey(_group.Value))
					if (MPQStorage.Data.Assets[_group.Value].ContainsKey(Id))
					{
						_isValid = true;
						_target = MPQStorage.Data.Assets[_group.Value][Id].Data;
						_name = MPQStorage.Data.Assets[_group.Value][Id].Name;
					}
		}

		public SNOHandle(Stream stream)
		{
			_group = (SNOGroup)stream.ReadValueS32();
			Id = stream.ReadValueS32();
		}

		public void Parse(GameBitBuffer buffer)
		{
			_group = (SNOGroup)buffer.ReadInt(32);
			Id = buffer.ReadInt(32);
		}

		public void Encode(GameBitBuffer buffer)
		{
			buffer.WriteInt(32, (int)Group);
			buffer.WriteInt(32, Id);
		}

		public void AsText(StringBuilder b, int pad)
		{
			b.Append(' ', pad);
			b.AppendLine("SNOHandle:");
			b.Append(' ', pad++);
			b.AppendLine("{");
			b.Append(' ', pad);
			b.AppendLine("Group: 0x" + ((int)Group).ToString("X8"));
			b.Append(' ', pad);
			b.AppendLine("Id: 0x" + Id.ToString("X8"));
			b.Append(' ', --pad);
			b.AppendLine("}");
		}

		public override string ToString()
		{
			if (IsValid)
				return string.Format("[{0}] {1} - {2}", Group, Id, Name);
			else
				return string.Format("[{0}] {1} - Invalid handle", _group, Id);
		}
	}
}
