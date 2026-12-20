using DiIiS_NA.Core.Storage;
using System.IO;
using System.Text;
using CrystalMpq;
using Gibbed.IO;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.Core.Types.Math;

namespace DiIiS_NA.GameServer.Core.Types.Collision
{
	public class AABB
	{
		[PersistentProperty("Min")]
		public Vector3D Min { get; set; }
		[PersistentProperty("Max")]
		public Vector3D Max { get; set; }

		public AABB()
		{
		}

		public AABB(Vector3D Mi, Vector3D Ma)
		{
			Min = Mi;
			Max = Ma;
		}

		public AABB(Stream stream)
		{
			Min = new Vector3D(stream.ReadValueF32(), stream.ReadValueF32(), stream.ReadValueF32());
			Max = new Vector3D(stream.ReadValueF32(), stream.ReadValueF32(), stream.ReadValueF32());
		}

		public void Parse(GameBitBuffer buffer)
		{
			Min = new Vector3D();
			Min.Parse(buffer);
			Max = new Vector3D();
			Max.Parse(buffer);
		}

		public void Encode(GameBitBuffer buffer)
		{
			Min.Encode(buffer);
			Max.Encode(buffer);
		}

		public bool IsWithin(Vector3D v)
		{
			if (v >= Min &&
				v <= Max)
			{
				return true;
			}
			return false;
		}

		public bool Intersects(AABB other)
		{
			if (
				Max.X < other.Min.X ||
				Max.Y < other.Min.Y ||
				Max.Z < other.Min.Z ||
				Min.X > other.Max.X ||
				Min.Y > other.Max.Y ||
				Min.Z > other.Max.Z)
			{
				return false;
			}
			return true;
		}

		public void AsText(StringBuilder b, int pad)
		{
			b.Append(' ', pad);
			b.AppendLine("AABB:");
			b.Append(' ', pad++);
			b.AppendLine("{");
			Min.AsText(b, pad);
			Max.AsText(b, pad);
			b.Append(' ', --pad);
			b.AppendLine("}");
		}

		public override string ToString()
		{
			return string.Format("AABB: min:{0} max:{1}", Min, Max);
		}
	}
}
