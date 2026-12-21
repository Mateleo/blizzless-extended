using System.IO;
using System.Text.RegularExpressions;
using DiIiS_NA.Core.Config;
using DiIiS_NA.Core.Helpers.IO;

namespace DiIiS_NA.REST
{
	public static class Depot
	{
		public const string Route = "/depot/";

		private static readonly Regex FileName = new(@"^[0-9a-f]{64}\.[0-9a-z]{1,8}$", RegexOptions.Compiled);

		public static string Folder
		{
			get
			{
				var configured = Path.Combine(ConfigurationManager.ConfigDirectory, "depot");
				return Directory.Exists(configured) ? configured : Path.Combine(FileHelpers.AssemblyRoot, "depot");
			}
		}

		public static string ProtoUrl
		{
			get
			{
				var host = RestConfig.Instance.Public ? RestConfig.Instance.PublicIP : RestConfig.Instance.IP;
				return $"http://{host}:{RestConfig.Instance.Port}{Route}${{hash}}.${{usage}}";
			}
		}

		public static string Find(string requestPath)
		{
			var name = requestPath.Substring(Route.Length).ToLowerInvariant();
			var query = name.IndexOf('?');
			if (query >= 0) name = name.Substring(0, query);
			if (!FileName.IsMatch(name)) return null;
			var path = Path.Combine(Folder, name);
			return File.Exists(path) ? path : null;
		}
	}
}
