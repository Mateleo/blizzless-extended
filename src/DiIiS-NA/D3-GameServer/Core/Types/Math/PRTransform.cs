using System.Text;
using System.IO;
using CrystalMpq;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.Core.Types.Math
{
	public class PRTransform
	{
		[PersistentProperty("Quaternion")]
		public Quaternion Quaternion { get; set; }
		[PersistentProperty("Vector3D")]
		public Vector3D Vector3D { get; set; }

		public PRTransform() { }

		public PRTransform(Quaternion Q, Vector3D V)
		{
			Quaternion = Q;
			Vector3D = V;
		}
		public PRTransform(Stream stream)
		{
			Quaternion = new Quaternion(stream);
			Vector3D = new Vector3D(stream);
		}

		public void Parse(GameBitBuffer buffer)
		{
			Quaternion = new Quaternion();
			Quaternion.Parse(buffer);
			Vector3D = new Vector3D();
			Vector3D.Parse(buffer);
		}

		public void Encode(GameBitBuffer buffer)
		{
			Quaternion.Encode(buffer);
			Vector3D.Encode(buffer);
		}

		public void AsText(StringBuilder b, int pad)
		{
			b.Append(' ', pad);
			b.AppendLine("PRTransform:");
			b.Append(' ', pad++);
			b.AppendLine("{");
			Quaternion.AsText(b, pad);
			Vector3D.AsText(b, pad);
			b.Append(' ', --pad);
			b.AppendLine("}");
		}
	}
}
