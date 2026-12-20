using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace DiIiS_NA.Core.MPQ
{
	public static class StreamBinaryExtensions
	{
		public static byte ReadValueU8(this Stream stream)
		{
			var b = stream.ReadByte();
			return b < 0 ? (byte)0 : (byte)b;
		}

		public static short ReadValueS16(this Stream stream)
		{
			Span<byte> buf = stackalloc byte[2];
			buf.Clear();
			stream.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
			return BinaryPrimitives.ReadInt16LittleEndian(buf);
		}

		public static int ReadValueS32(this Stream stream)
		{
			Span<byte> buf = stackalloc byte[4];
			buf.Clear();
			stream.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
			return BinaryPrimitives.ReadInt32LittleEndian(buf);
		}

		public static long ReadValueS64(this Stream stream)
		{
			Span<byte> buf = stackalloc byte[8];
			buf.Clear();
			stream.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
			return BinaryPrimitives.ReadInt64LittleEndian(buf);
		}

		public static float ReadValueF32(this Stream stream) =>
			BitConverter.Int32BitsToSingle(stream.ReadValueS32());

		public static string ReadString(this Stream stream, uint size, bool trailingNull = false)
		{
			if (size == 0) return string.Empty;
			var buf = size <= 512 ? stackalloc byte[(int)size] : new byte[size];
			buf.Clear();
			stream.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
			if (trailingNull)
			{
				var nul = buf.IndexOf((byte)0);
				if (nul >= 0) buf = buf[..nul];
			}
			return Encoding.ASCII.GetString(buf);
		}

		public static string ReadStringZ(this Stream stream, Encoding encoding)
		{
			using var ms = new MemoryStream();
			while (true)
			{
				var b = stream.ReadByte();
				if (b <= 0) break;
				ms.WriteByte((byte)b);
			}
			return encoding.GetString(ms.GetBuffer(), 0, (int)ms.Length);
		}
	}
}
