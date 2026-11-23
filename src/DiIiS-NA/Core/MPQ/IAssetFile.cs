using System.IO;

namespace DiIiS_NA.Core.MPQ
{
	/// <summary>
	/// A game data file the asset parsers read from, read from the installed game's CASC storage.
	/// </summary>
	public interface IAssetFile
	{
		string Name { get; }
		long Size { get; }
		Stream Open();
	}
}
