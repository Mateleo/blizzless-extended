using System.Collections.Generic;

namespace DiIiS_NA.GameServer.GSSystem.ItemsSystem
{
	/// <summary>
	/// Maps all 130 PC 2.8.0.99920 class-passive item wrapper Power SNOs (affix family 896110661,
	/// shared by Season 24 Ethereal weapons and Hellfire Amulets) to their real class passive Power SNOs.
	/// </summary>
	public static class EtherealPassiveWrappers
	{
		public static readonly IReadOnlyDictionary<int, int> Map = new Dictionary<int, int>
		{
			// Barbarian (19)
			[397820] = 205228, // Animosity
			[397818] = 205187, // Berserker Rage
			[397819] = 205217, // Bloodthirst
			[397838] = 204603, // Boon of Bul-Kathos
			[397834] = 205133, // Brawler
			[397839] = 361661, // Earthen Might
			[397817] = 205546, // Inspiring Presence
			[397835] = 205707, // Juggernaut
			[397815] = 217819, // Nerves of Steel
			[397832] = 204725, // No Escape
			[397813] = 205205, // Pound of Flesh
			[397841] = 296572, // Rampage
			[397833] = 205398, // Relentless
			[397814] = 205175, // Ruthless
			[397822] = 205491, // Superstition
			[397842] = 340877, // Sword and Board
			[397831] = 205848, // Tough as Nails
			[397836] = 205300, // Unforgiving
			[397816] = 206147, // Weapons Master

			// Crusader (17)
			[397854] = 348773, // Blunt
			[401369] = 356176, // Divine Fortress
			[401370] = 357218, // Fervor
			[397851] = 311629, // Finery
			[397844] = 302500, // Hold Your Ground
			[397852] = 310804, // Holy Cause
			[397845] = 309830, // Indestructible
			[397847] = 310640, // Insurmountable
			[397850] = 310783, // Iron Maiden
			[397848] = 310678, // Long Arm of the Law
			[397853] = 348741, // Lord Commander
			[401371] = 357269, // Nephalem Majesty (Heavenly Strength/Lord Commander family)
			[401368] = 356173, // Renewal
			[401367] = 356147, // Righteousness
			[401366] = 356052, // Towering Shield
			[397846] = 310626, // Vigilant
			[397849] = 310775, // Wrathful

			// Demon Hunter (19)
			[401393] = 352920, // Ambush
			[401386] = 209734, // Archery
			[401394] = 324770, // Awareness
			[401392] = 155723, // Ballistics
			[401384] = 210801, // Brooding
			[401382] = 155721, // Cull the Weak
			[401389] = 208610, // Custom Engineering
			[401390] = 208779, // Grenadier
			[401385] = 155725, // Hot Pursuit
			[439528] = 439525, // Leech
			[401383] = 218350, // Night Stalker
			[401387] = 218398, // Numbing Traps
			[401388] = 155722, // Perfectionist
			[401391] = 155715, // Sharpshooter
			[401395] = 338859, // Single Out
			[401381] = 164363, // Steady Aim
			[401379] = 218385, // Tactical Advantage
			[401378] = 211225, // Thrill of the Hunt
			[401380] = 155714, // Blood Vengeance

			// Monk (18)
			[401423] = 209104, // Beacon of Ytar
			[401418] = 156467, // Chant of Resonance
			[401426] = 218415, // Combination Strike
			[401416] = 209027, // Exalted Soul
			[401415] = 209029, // Fleet Footed
			[401424] = 156492, // Guiding Light
			[401429] = 341559, // Momentum
			[401428] = 315271, // Mythic Rhythm
			[401427] = 156484, // Near Death Experience
			[401425] = 209656, // One With Everything (Harmony)
			[401422] = 209813, // Pacifism (Relentless Assault)
			[409335] = 402633, // Determination (Provocation)
			[401414] = 211581, // Resolve
			[401419] = 209628, // Seize the Initiative
			[401421] = 209622, // Sixth Sense
			[401420] = 209812, // The Guardian's Path
			[401417] = 209250, // Transcendence
			[401430] = 368899, // Unity

			// Necromancer (20)
			[472698] = 472949, // Aberrant Animator
			[472699] = 465821, // Blood for Blood
			[472700] = 465037, // Blood is Power
			[472671] = 472965, // Bone Prison
			[472672] = 472962, // Commander of the Risen Dead
			[472695] = 465264, // Draw Life
			[472679] = 472795, // Eternal Torment
			[472678] = 472220, // Spreading Malediction (ExploitWeakness)
			[472674] = 464994, // Extended Servitude
			[472693] = 465952, // Final Service
			[472668] = 465917, // Fueled by Death
			[472694] = 473019, // Grisly Tribute
			[472669] = 465703, // Life from Death
			[472676] = 470764, // Overwhelming Essence
			[472701] = 472910, // Rathma's Shield
			[472677] = 470812, // Dark Reaping
			[472675] = 466415, // Rigor Mortis
			[472697] = 472905, // Serration
			[472670] = 470725, // Stand Alone
			[472673] = 470805, // Swift Harvesting

			// Witch Doctor (19)
			[401463] = 217826, // Bad Medicine
			[401462] = 208568, // Blood Ritual
			[401459] = 208571, // Circle of Life
			[442744] = 442741, // Confidence Ritual
			[401473] = 340908, // Creeping Death
			[401467] = 218588, // Fetish Sycophants
			[401470] = 208639, // Fierce Loyalty
			[401471] = 218191, // Grave Injustice
			[401461] = 208594, // Gruesome Feast
			[401458] = 217968, // Jungle Fortitude
			[401475] = 340909, // Midnight Feast
			[401474] = 340910, // Physical Attunement (Swampland Attunement)
			[401465] = 208628, // Pierce the Veil
			[401468] = 208565, // Rush of Essence
			[401460] = 208569, // Spiritual Attunement
			[401466] = 218501, // Spirit Vessel
			[401472] = 208601, // Tribal Rites
			[401469] = 209041, // Vision Quest
			[401464] = 208563, // Zombie Handler

			// Wizard (18)
			[401504] = 208823, // Arcane Dynamo
			[401497] = 208472, // Astral Presence
			[401509] = 341540, // Audacity
			[401502] = 208468, // Blur
			[401499] = 226301, // Cold Blooded
			[401508] = 218044, // Conflagration
			[401476] = 341344, // Dominance (Arcane Aegis)
			[401511] = 342326, // Elemental Exposure
			[401503] = 208473, // Evocation
			[401500] = 208541, // Galvanizing Ward
			[401495] = 208471, // Glass Cannon
			[401498] = 208547, // Illusionist
			[401506] = 226348, // Paralysis
			[401501] = 208478, // Power Hungry
			[401496] = 208493, // Prodigy
			[401510] = 208477, // Temporal Flux
			[401505] = 208474, // Unstable Anomaly
			[401507] = 298038, // Unwavering Will
		};

		public static bool TryResolve(int wrapperPowerSno, out int passiveSno) =>
			Map.TryGetValue(wrapperPowerSno, out passiveSno);
	}
}
