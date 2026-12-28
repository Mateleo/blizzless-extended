using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	// Where each line comes from is in docs/retail-parity.md ("Story lines on the way").
	public sealed partial class StoryLines
	{
		private const int ZombieTree = 90295, MassGrave = 32958, SunkenShip = 117865;

		private void ActOne()
		{
			var town = In(WorldSno.trout_town);

			#region The Fallen Star, The Legacy of Cain
			// "They're attacking the barricades!"
			Say(110948, 87700, At(60, 27), town, Near(ActorSno._tristramgateguardr, 60f));
			// "The task is done. These unholy creatures can rest now."
			Say(96958, 87700, At(27, 55), town).Killing(ActorSno._zombiefemale_a_tristramquest_unique, 3);
			// "Another poor soul..."
			Say(134987, AnyQuest, null, town, NearSpot(ZombieTree, 76.15f, 228.11f, 25f));
			#endregion

			#region A Shattered Crown
			// "Thank you. Follow me."
			Say(198307, 72221, At(43), town, AfterTalk(198292));
			// "You'll find his tomb in a cemetery in the Weeping Hollow."
			Say(198327, 72221, At(35), In(WorldSno.trout_oldtristram_cellar_f), AfterTalk(198312));
			// "This must be the blacksmith's apprentice. Haedrig should be told of his fate."
			Say(174019, 72221, At(35, 25, 37, 59, 61, 54), town, Near(ActorSno._blacksmith_apprentice_corpse, 20f));
			// "No! I will not allow you to bring that monster Leoric back to this world!"
			Say(175405, 72221, At(59), In(WorldSno.trdun_crypt_skeletonkingcrown_02), Near(ActorSno._ghost_a_unique_chancellor, 50f));
			#endregion

			#region Reign of the Black King
			// "What is this?"
			Say(138995, AnyQuest, null, In(WorldSno.a1trdun_level01, WorldSno.a1trdun_level06), NearSpot(MassGrave, 99.48f, 99.81f, 30f));
			// "Ah... the crater..."
			Say(117367, 72061, At(50), In());
			#endregion

			#region Sword of the Stranger
			var den = In(WorldSno.fields_cave_swordofjustice_level01);
			// "Kill him!"
			Say(132494, 117779, At(18), den, Near(ActorSno._triunecultist_e, 40f)).By(ActorSno._triunecultist_e);
			// "We must hurry with the ritual: Maghda will be here soon."
			Say(131113, 117779, At(3, 18), den, Near(ActorSno._triunesummoner_a_unique_swordofjustice, 60f));
			// "Well fought, but you will never possess the next piece."
			Say(131165, 117779, At(13), den, Both(AfterTalk(141778), hero =>
				!Present(hero, ActorSno._triunesummoner_a_unique_swordofjustice).Any())).After(2f);
			#endregion

			#region The Broken Blade
			// "The nephalem were ancient humans with fantastic powers."
			Say(198715, 72738, At(86), town).After(8f);
			// "You and I aren't so different."
			Say(200097, 72738, At(86, 88), town, AfterTalk(198715)).After(4f);
			// "What the tomes say of Alaric and this temple is not encouraging."
			Say(194286, 72738, At(8), town, Near(ActorSno._ghostknight1_festering, 90f));
			// "Follow me. I will raise the bridge, that you may pass."
			Say(136633, 72738, At(28), town, AfterTalk(81576));
			// "Seek two tombs in the woods beyond—the Warrior's Rest and the Crypt of the Ancients."
			Say(81590, 72738, At(28, 12), town, AfterTalk(136633)).After(2f);
			// "Uncle Deckard called these flying creatures 'death with wings.'"
			Say(140691, 72738, At(12, 14), town, Near(ActorSno._fleshpitflyer_b, 40f));
			var tombs = In(WorldSno.trdun_cave_nephalem_01, WorldSno.trdun_cave_nephalem_02);
			// "This is amazing! It reminds me of being a child and searching for lost artifacts with Uncle Deckard."
			Say(129554, 72738, At(12), tombs).After(3f);
			// "I used to love traveling, seeing the world."
			Say(119497, 72738, At(12), tombs).After(40f);
			// "I've spent years exploring places like this with Uncle Deckard."
			Say(129624, 72738, At(12), town, _ => IsDone(72738, 12, 0) || IsDone(72738, 12, 1)).After(5f);
			// "I miss Caldeum."
			Say(119511, 72738, At(14), town).After(10f);
			// "The temple is open. Enter and defeat the guardians within."
			Say(81601, 72738, At(30), town, Near(ActorSno._ghostknight1_festering, 80f));
			// "Look at this architecture! This predates the Sin War!"
			Say(129632, 72738, At(38), In(WorldSno.trdun_cave_nephalem_03)).After(2f);
			#endregion

			#region The Doom in Wortham
			var wortham = In(WorldSno.trout_townattack);
			// "They're destroying the town! Get out while you can!"
			Say(102187, 73236, At(11), wortham, Near(ActorSno._omninpc_tristram_male_b, 30f));
			// "Please! My family is hiding in the chapel with the rest of the townsfolk!"
			Say(91032, 73236, At(11), wortham, Both(AfterTalk(102187), Near(ActorSno._omninpc_tristram_male_b, 30f))).After(5f);
			// "I hear something coming..."
			Say(102352, 73236, At(16), wortham);
			#endregion

			#region Trailing the Coven
			var lair = In(WorldSno.a1dun_spidercave_02);
			// "Spider queen?"
			Say(148646, 72546, At(19), lair, AfterTalk(191494));
			// "You'll need her venom to dissolve these webs."
			Say(191500, 72546, At(21), lair, Near(ActorSno._a2dun_spider_queen_web_door, 100f)).After(2f);
			// "Thank you, thank you... Can we please leave this horrible place?"
			Say(191507, 72546, At(26), lair, Near(ActorSno._mystic_b, 60f));
			// The goatmen keep the way through the Highlands, then lose it.
			Say(129247, 72546, At(36), town, Near(ActorSno._goatman_shaman_highlands_barricade, 60f));
			Say(129259, 72546, At(10), town, Near(ActorSno._goatman_shaman_highlands_barricade, 90f));
			// "By the sword of the ancients!"
			Say(131925, AnyQuest, null, town, Near(ActorSno._trout_highlands_goatmen_summoningmachine_a_node, 45f));
			// "These goatmen will summon their brethren no more."
			Say(131927, AnyQuest, null, town, hero => hero.World.GetActorsBySNO(ActorSno._temp_goatportal_center).Any(machine =>
					PowerMath.Distance2D(machine.Position, hero.Position) <= 60f &&
					!hero.World.GetActorsBySNO(ActorSno._trout_highlands_goatmen_summoningmachine_a_node).Any(node =>
						!node.Dead && PowerMath.Distance2D(node.Position, machine.Position) <= 60f)))
				.Killing(ActorSno._trout_highlands_goatmen_summoningmachine_a_node, 3);
			var manor = In(WorldSno.a1dun_leor_manor);
			// "Then die well! Lord Belial will reward your sacrifice!"
			Say(134366, 72546, At(34), manor, Near(ActorSno._triunecultist_a, 70f)).By(ActorSno._triunecultist_a);
			// "Delay him while I prepare his demise in the depths below."
			Say(134972, 72546, At(43), manor, AfterTalk(134565));
			#endregion

			#region The Imprisoned Angel
			var hold = In(WorldSno.trdun_jail_level01);
			// "I am free..."
			Say(101445, 72801, At(19), hold).Voice();
			// "What? Who dares?" He speaks up as the heroes come closer.
			Say(103239, 72801, At(19), hold, Near(ActorSno._gravedigger_warden, 140f)).Voice();
			// "My guards, there is someone amongst us!"
			Say(103303, 72801, At(19), hold, Near(ActorSno._gravedigger_warden, 100f)).Voice();
			// "Am I alone here? Must I do this myself?"
			Say(103321, 72801, At(19), hold, Near(ActorSno._gravedigger_warden, 60f)).Voice();
			// "Thank you, champion. My servants are now free, but the curse over this place remains."
			Say(109728, 72801, At(19, 36), hold, Near(ActorSno._ghost_queen_leoric, 50f));
			// "Fresh meat!"
			Say(211984, 72801, At(7), In(WorldSno.trdun_butcherslair_02), Near(ActorSno._butcher, 60f)).After(10f);
			#endregion
		}

		private void ActTwo()
		{
			var town = In(WorldSno.caout_town);

			#region Shadows in the Desert
			// "Be careful. Alcarnus sounds like Maghda's trap."
			Say(169954, 80322, At(50, 61), town, Near(ActorSno._tyraelcaldeumnofight, 40f));
			// "Well... I am also looking for someone. But, here, let me clear the way for you."
			Say(198505, 80322, At(102), town, AfterTalk(85832));
			// "Captain! From behind!"
			Say(173255, 80322, At(102), town, Near(ActorSno._caldeumguard_cleaver_a_jarulf, 70f));
			// "Let us head north to the Howling Plateau."
			Say(201367, 80322, At(91), town, AfterTalk(169938));
			// "I will seek out any other traces of their magic."
			Say(169944, 80322, At(91), town, AfterTalk(201367)).After(3f);
			// "Look! More hidden footprints..."
			Say(178375, 80322, At(91), town, hero => (IsDone(80322, 91, 0) || IsDone(80322, 91, 1)) && Present(hero, ActorSno._scryingarrow_a, ActorSno._scryingarrow_b, ActorSno._scryingarrow_c, ActorSno._scryingarrow_d)
					.Any(print => PowerMath.Distance2D(print.Position, hero.Position) <= 25f));
			// "This is one of the cultists' lairs. They are casting part of the illusion inside."
			foreach (var cellar in new[] { WorldSno.caout_interior_d, WorldSno.caout_interior_f })
				Say(86365, 80322, At(91), town, NearPortal(to => to.WorldSNO == (int)cellar, 30f));
			// "Tell me, what shall you do when Maghda is dead?"
			Say(201232, 80322, At(58), town).After(3f);
			#endregion

			#region Road to Alcarnus
			// "Not a moment too soon. They planned to sacrifice us to Belial."
			Say(60608, 93396, At(30, 4), In(WorldSno.caout_khamsin_mine), _ => IsDone(93396, 30, 1));
			// "Be careful... This ship is cursed by demons!"
			Say(165551, AnyQuest, null, town, Both(NearSpot(SunkenShip, 40f, 40f, 60f), Near(ActorSno._gravedigger_c, 25f)));
			#endregion

			#region City of Blood, A Royal Audience
			// "Let them pass." and "Let's go. I'll lead you to the palace."
			Say(185616, 57331, At(38), town, AfterTalk(201285));
			Say(165807, 57331, At(38), town, AfterTalk(185616));
			// "I knew you'd come for me!"
			Say(201393, 57331, At(2), In(WorldSno.a2_belial_room_intro)).After(1f);
			var palace = In(WorldSno.a2dun_cald);
			// "Get out of here. I will cover your escape."
			Say(160477, 57331, At(31), palace).After(1f);
			// "These demons are blocking our way! We must destroy their summoning construct!"
			Say(186486, 57331, At(31), palace, Near(ActorSno._a2dun_cald_belial_summoningmachine_node_monster, 60f));
			// "There has to be a way into the sewers from here."
			Say(160703, 57331, At(34), palace).After(1f);
			// "This leads to the sewers!"
			Say(160695, 57331, At(34), palace, NearPortal(to => to.DestLevelAreaSNO == 19791, 45f));
			#endregion

			#region Unexpected Allies
			// "So Maghda was telling the truth. Somehow, I knew my mother was alive..."
			Say(145873, 78264, At(9), In(WorldSno.a2dun_swr_swr_to_oasis_level01), Both(AfterTalk(57608), Near(ActorSno._leahsewer, 60f)));
			var prison = In(WorldSno.a2dun_swr_adria_level01);
			// "Leave her alone!" and "Seize them!"
			Say(188329, 78264, At(2), prison, AfterTalk(81197));
			Say(201406, 78264, At(2), prison, AfterTalk(188329));
			#endregion

			#region Betrayer of the Horadrim
			// "You never can tell with those types."
			Say(142679, AnyQuest, null, town, Near(ActorSno._hester, 20f));
			// "You must be headed to the oasis. I can open this gate for you."
			Say(201872, 78266, At(31), In(WorldSno.a2_swr_fcauseway_01), AfterTalk(180063));
			// "You will not enter the aqueducts. Lord Belial demands your blood!"
			Say(102653, 78266, At(4), town, Near(ActorSno._snakeman_caster_a, 45f));
			// "This portal will lead me to the head of Zoltun Kulle."
			Say(204930, 78266, At(4), town, NearPortal(to => to.DestLevelAreaSNO == 61632, 25f));
			#endregion

			#region Blood and Sand
			var tunnels = In(WorldSno.a2dun_aqd_oasis_level00);
			// "It's a little dark in here."
			Say(171281, 57335, At(54, 56), tunnels, Near(ActorSno._spawner_leor_iron_maiden_jewelerquest, 45f));
			// "Are you still alive out there? Or is it the monsters?"
			Say(193709, 57335, At(56), tunnels, AfterTalk(171281)).Voice();
			// "How rude of me. I forgot to introduce myself. My name is Covetous Shen!"
			Say(195897, 57335, At(60), tunnels).After(1f);
			// "I can't imagine why my young partner bashed me over the head and sealed me in there."
			Say(168703, 57335, At(60), tunnels, AfterTalk(195897)).After(8f);
			// "What a fascinating place this is."
			Say(195920, 57335, At(60), tunnels, AfterTalk(168703)).After(15f);
			// "I am starving! Do you think we'll find any good food down here?"
			Say(171374, 57335, At(60), tunnels, AfterTalk(195920)).After(20f);
			var crucible = In(WorldSno.a2dun_aqd_oasis_level01);
			// "The crucible! It's mine!"
			Say(171414, 57335, At(62), crucible, Near(ActorSno._zombie_unique_jewelerquest, 40f));
			// "The crucible should be safe now. Pick it up. Pick it up!"
			Say(171557, 57335, At(64), crucible);
			#endregion

			#region The Black Soulstone, The Scouring of Caldeum
			// "Beyond these portals lie two relics that were once powered by my blood."
			Say(166089, 57337, At(35), In(WorldSno.a2dun_zolt_lobby), Both(AfterTalk(61866), Near(ActorSno._leah, 60f)));
			// "Belial has started his attack on the city! Let's go. Asheara is already at the sewers!"
			Say(168566, 121792, At(34, 23), town, Near(ActorSno._leahrefugeecamp, 60f));
			// "Hurry! We'll keep you safe!"
			Say(162314, 121792, At(23, 21), town, Near(ActorSno._leah_in_caldeum_uprising, 35f));
			// "Help me! I can't die like this!"
			Say(161579, 121792, At(21), town, Near(ActorSno._evacuation_refugee_cart, 30f)).After(3f).Voice();
			// "What is happening?"
			Say(156155, 121792, At(21), town, Near(ActorSno._caldeumpoor_male_a_evacuation2, 40f));
			#endregion
		}

		private void ActThree()
		{
			#region The Siege of Bastion's Keep
			var tower = In(WorldSno.a3dun_hub_adria_tower_intro);
			// "Go! You are needed below."
			Say(206734, 93595, At(8), tower, AfterTalk(204915));
			var keep = In(WorldSno.a3dun_hub_keep);
			// "Someone's got to light those signal fires! Just not me."
			Say(200867, 93595, At(8), keep, Near(ActorSno._bastionskeepguard_melee_a_01_bennoc, 25f));
			// "You heard the angel's command!"
			Say(204888, 93595, At(8), keep, Near(ActorSno._bastionskeepguard_melee_a_02_npc_beginningguard, 30f));
			// "Light the signal fire!"
			Say(191615, 93595, At(8), keep, Near(ActorSno._bastionskeepguard_melee_a_01_npc_gate1, 30f));
			var walls = In(WorldSno.a3dun_rmpt_level01);
			// "We saw the signal fire! We must light the rest, but the demons swarm around them!"
			Say(159119, 93595, At(8), walls, Near(ActorSno._bastionskeepguard_melee_a_01_rmpt_atk_warning, 40f));
			// "What unholy beast is this?"
			Say(195284, 93595, At(8), walls, Near(ActorSno._thousandpounder, 40f));
			// "Look out!"
			Say(153442, AnyQuest, null, In(WorldSno.a3_battlefields_02), Near(ActorSno._bastionskeepguard_lieutenant_reinforcement_event, 35f));
			#endregion

			#region The Breached Keep
			// "I bring word from the king of Westmarch."
			Say(160091, AnyQuest, null, keep, Near(ActorSno._a3_hub_messenger_raisethecatapults, 25f));
			// "The demons are in the keep! They're coming up from the depths!"
			Say(202801, 93697, At(20), keep, Near(ActorSno._bastionskeepguard_melee_a_01_krist, 35f));
			// "I would ask if you're all right, but I know better."
			Say(159960, AnyQuest, null, keep, Near(ActorSno._a3_hub_oldcouple_rondal, 20f));
			#endregion

			#region Heart of Sin
			// "Oh, you've met my daughters, I see. Are you enjoying their company?"
			Say(195512, 101758, At(10, 41), In(WorldSno.a3dun_crater_st_level01)).Killing(ActorSno._succubus_a, 1).Voice();
			#endregion
		}
	}
}
