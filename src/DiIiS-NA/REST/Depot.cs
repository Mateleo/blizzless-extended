using System.IO;
using System.Text.RegularExpressions;
using DiIiS_NA.Core.Helpers.IO;

namespace DiIiS_NA.REST
{
	/// <summary>
	/// Serves Battle.net depot files (the static data behind content handles, such as the
	/// achievements table) from the <c>depot</c> folder next to the server, over the REST listener.
	///
	/// The client's Battle.net SDK builds a depot file's URL only from the content handle's
	/// <c>proto_url</c> template, filling in <c>${region}</c>, <c>${hash}</c> and <c>${usage}</c>
	/// (bgs-sdk 6.5.1, statically linked into Diablo III64.exe 2.8.0). A handle without one gets an
	/// empty URL and the download fails with error 14004. Pointing the template here keeps the
	/// client off Blizzard's depot.
	/// </summary>
	public static class Depot
	{
		public const string Route = "/depot/";

		private static readonly Regex FileName = new(@"^[0-9a-f]{64}\.[0-9a-z]{1,8}$", RegexOptions.Compiled);

		public static string Folder => Path.Combine(FileHelpers.AssemblyRoot, "depot");

		/// <summary>The URL template to put in a content handle's proto_url.</summary>
		public static string ProtoUrl
		{
			get
			{
				// The address the battle server gives the client for the login page (AuthenticationService).
				var host = RestConfig.Instance.Public ? RestConfig.Instance.PublicIP : RestConfig.Instance.IP;
				return $"http://{host}:{RestConfig.Instance.Port}{Route}${{hash}}.${{usage}}";
			}
		}

		/// <summary>
		/// The file for a request path such as <c>/depot/&lt;sha256&gt;.achu</c>, or null. Names are
		/// matched case-insensitively and must be a sha256 and an extension, so nothing outside the
		/// folder can be read.
		/// </summary>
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
