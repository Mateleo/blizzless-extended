using System.IO;

namespace DiIiS_NA.Core.MPQ
{
	public interface IAssetFile
	{
		string Name { get; }
		long Size { get; }
		Stream Open();
	}
}
