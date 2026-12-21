using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.Serialization.Json;
using System.Text;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.REST.Extensions;

namespace DiIiS_NA.REST.JSON
{
	public class Json
	{
		private static readonly Logger Logger = LogManager.CreateLogger(nameof(Json));

		public static string CreateString<T>(T dataObject) => Encoding.UTF8.GetString(CreateArray(dataObject));

		public static byte[] CreateArray<T>(T dataObject)
		{
			var serializer = new DataContractJsonSerializer(typeof(T));
			using var stream = new MemoryStream();
			serializer.WriteObject(stream, dataObject);
			return stream.ToArray();
		}

		public static T CreateObject<T>(Stream jsonData)
		{
			try
			{
				var serializer = new DataContractJsonSerializer(typeof(T));
				return (T)serializer.ReadObject(jsonData);
			}
			catch (Exception ex)
			{
				Logger.FatalException(ex, "Could not deserialize JSON data");
				return default;
			}
		}

		public static T CreateObject<T>(string jsonData, bool split = false)
		{
			try
			{
				return CreateObject<T>(Encoding.UTF8.GetBytes(split ? jsonData.Split(new[] { ':' }, 2)[1] : jsonData));
			}
			catch (Exception ex)
			{
				Logger.FatalException(ex, "Could not deserialize JSON data");
				return default;
			}
		}

		public static T CreateObject<T>(byte[] jsonData) => CreateObject<T>(new MemoryStream(jsonData));

		public static object CreateObject(Stream jsonData, Type type) =>
			new DataContractJsonSerializer(type).ReadObject(jsonData);

		public static object CreateObject(string jsonData, Type type, bool split = false) =>
			CreateObject(Encoding.UTF8.GetBytes(split ? jsonData.Split(new[] { ':' }, 2)[1] : jsonData), type);

		public static object CreateObject(byte[] jsonData, Type type) => CreateObject(new MemoryStream(jsonData), type);

		public static byte[] Deflate<T>(string name, T data)
		{
			var jsonData = Encoding.UTF8.GetBytes(name + ":" + CreateString(data) + "\0");
			using var output = new MemoryStream();
			using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
				zlib.Write(jsonData, 0, jsonData.Length);
			return BitConverter.GetBytes(jsonData.Length).Combine(output.ToArray());
		}
	}
}
