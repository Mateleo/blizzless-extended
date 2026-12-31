using System;

namespace DiIiS_NA.LoginServer.Toons
{
	public readonly record struct LeaderboardPlace(ulong AccountId, ulong HeroId, int Tier, int TimeMs, int Date)
	{
		// As the 2.8.0 client packs it (0x140841f90) and reads it back: tier, then the time and the date, both inverted
		// so that a faster and then an earlier clear scores higher.
		public ulong Score => (ulong)Math.Clamp(Tier, 0, 0xff) << 56 | (ulong)(0xffffff - Math.Clamp(TimeMs, 0, 0xffffff)) << 32 | ~(uint)Date;
	}
}
