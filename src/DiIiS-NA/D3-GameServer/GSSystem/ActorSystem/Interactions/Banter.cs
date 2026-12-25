using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.MPQ.FileFormats;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions
{
	// What the followers at a camp fire, or Tyrael and Lorath in a town hub, say to each other as a hero comes near (#389).
	internal static class Banter
	{
		// One of those the hero has heard least whose speakers are all there. A talk that another one unlocks waits for it, and
		// one speaker's lines ("Solo") are for a speaker left alone. The choice among them is ours: retail's order is not known.
		public static int Pick(IEnumerable<int> list, IReadOnlySet<int> present, Func<int, int> plays)
		{
			var talks = list.Distinct().Select(sno => (Sno: sno, Data: ConversationMetadata.Get(sno))).Where(talk => talk.Data != null).ToArray();
			var playable = talks.Where(talk => Speakers(talk.Data).All(present.Contains) && IsUnlocked(talk.Sno)).ToArray();
			if (playable.Any(IsShared)) playable = playable.Where(IsShared).ToArray();
			if (playable.Length == 0) return -1;
			var fewest = playable.Min(talk => plays(talk.Sno));
			return playable.Where(talk => plays(talk.Sno) == fewest).PickRandom().Sno;

			bool IsShared((int Sno, Conversation Data) talk) => Speakers(talk.Data).Count() > 1;

			bool IsUnlocked(int sno)
			{
				var before = talks.Where(talk => talk.Sno != sno && talk.Data.snoConvUnlocks.Contains(sno)).ToArray();
				return before.Length == 0 || before.Any(talk => plays(talk.Sno) > 0);
			}
		}

		private static IEnumerable<int> Speakers(Conversation talk) =>
			new[] { talk.SNOPrimaryNpc, talk.SNOAltNpc1, talk.SNOAltNpc2, talk.SNOAltNpc3, talk.SNOAltNpc4 }.Where(sno => sno > 0);
	}
}
