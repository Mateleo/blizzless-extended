namespace DiIiS_NA.Core.MPQ
{
	public static class GameDataFormat
	{
		public static bool IsInstalledGame { get; internal set; }

		public static int RecordSize(int size280) => IsInstalledGame ? size280 : 0;
	}
}
