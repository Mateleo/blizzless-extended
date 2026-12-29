using System.Collections.Frozen;
using System.Collections.Generic;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;

namespace DiIiS_NA.GameServer.GSSystem.MapSystem
{
    // Retail keeps every marker tagged StartsHidden out of sight until a script shows it. The scripts we lack would leave their
    // actors hidden for good (Maghda, 3,485 markers in all), so only these obey the tag. Before adding one,
    // check that a quest step reveals it (QuestProgress.RevealStartsHidden) or that the story does without it.
    public static class StartsHiddenActors
    {
        internal static readonly ActorSno[] ClassSpirits =
        {
            ActorSno._x1_fortress_spiritbarbarian, ActorSno._x1_fortress_spiritcrusadermmaster, ActorSno._x1_fortress_spiritcrusaderfmaster,
            ActorSno._x1_fortress_spiritdemonhunter, ActorSno._x1_fortress_spiritmonkpatriarch, ActorSno._x1_fortress_spiritwitchdoctor,
            ActorSno._x1_fortress_spiritwizard, ActorSno._x1_fortress_spiritnecromancerordan
        };

        private static readonly FrozenDictionary<WorldSno, ActorSno[]> ByWorld = new Dictionary<WorldSno, ActorSno[]>
        {
            // Revealed by the events "Jar of Souls" and "A Stranger in Need".
            [WorldSno.trdun_crypt_falsepassage_01] = new[] { ActorSno._a1dun_crypts_jar_of_souls_02 },
            [WorldSno.trdun_leoric_level02] = new[] { ActorSno._omninpc_tristram_male_leoric_rescueevent },
            // AdriaDummy, on the spot of the Adria who talks.
            [WorldSno.a2dun_swr_adria_level01] = new[] { ActorSno._adria },
            // Revealed at 72738/99 and in 72738/103.
            [WorldSno.trdun_cave_nephalem_03] = new[] { ActorSno._ghostknight1_festering, ActorSno._maghda_a_tempprojection },
            // Leah and Adria follow the hero here: these two are copies. The cultists' footprints are revealed at 80322/91.
            [WorldSno.caout_town] = new[] { ActorSno._adria_uprising, ActorSno._leah_in_caldeum_uprising,
                ActorSno._scryingarrow_a, ActorSno._scryingarrow_b, ActorSno._scryingarrow_c, ActorSno._scryingarrow_d },
            // Cast of the scenes after the fights, which we do not play yet.
            [WorldSno.a2dun_zolt_bossfight_level04] = new[] { ActorSno._adria, ActorSno._leahrefugeecamp, ActorSno._tyrael },
            [WorldSno.a2_belial_room_01] = new[] { ActorSno._leah, ActorSno._leahrefugeecamp, ActorSno._tyrael, ActorSno._adria_azmodan_bss },
            // Revealed at 93697/20.
            [WorldSno.a3dun_hub_keep] = new[] { ActorSno._demontrooper_a },
            // Dragus' escort, revealed when the lift comes up in 93684/18.
            [WorldSno.a3dun_rmpt_level02] = new[] { ActorSno._demontrooper_a },
            // The boss of the arena behind the seal (a3_battlefields_03), in the copy of it at the end of the battlefield.
            [WorldSno.a3_battlefields_02] = new[] { ActorSno._siegebreakerdemon },
            // The cast of the intro in front of the Cathedral. Town has its own Lorath, Tyrael and Myriam, by quest range.
            [WorldSno.x1_westmarch_hub] = new[] { ActorSno._pt_mystic_novendor_nonglobalfollower, ActorSno._x1_npc_lorathnahr, ActorSno._x1_tyrael_hurt },
            // Side events (ActV.Events.cs): the captain's ghosts, revealed there. A trap and a barrier retail did not show in use.
            [WorldSno.x1_westm_int_gen_a_01_captainstokely] = new[] { ActorSno._x1_temp_westm_ghostsoldier_01 },
            [WorldSno.x1_westm_int_rescue_guards_01] = new[] { ActorSno._x1_westm_hoist_trap, ActorSno._x1_westm_hoist_trigger },
            [WorldSno.x1_westm_int_gen_a_04_kingevent03] = new[] { ActorSno._x1_warptoportal_red },
            // Kasadya, revealed in the alley.
            [WorldSno.x1_westm_intro] = new[] { ActorSno._x1_westm_intro_deathangel },
            // The human Adria turns into the boss at 257120/14, by way of the third one. All three share a spot.
            [WorldSno.x1_adria_boss_arena_02] = new[] { ActorSno._x1_catacombs_adria, ActorSno._x1_adria_boss_scriptedsequenceonly },
            // Revealed at 273408/3, once the Soul Grinder is broken.
            [WorldSno.x1_fortress_level_02] = ClassSpirits,
            // Revealed at 273790/51.
            [WorldSno.x1_pand_ext_gateoverlook] = new[] { ActorSno._x1_pandext_siegerune },
            // Each is revealed by the death of its guardian (SiegeRunes).
            [WorldSno.x1_pand_ext_2_battlefields] = new[] { ActorSno._x1_pandext_siegerune },
            // Tyrael is revealed at 273408/21, the others when Malthael takes the soulstone's power.
            [WorldSno.x1_malthael_boss_arena] = new[] { ActorSno._tyrael, ActorSno._event_blacksoulstone, ActorSno._x1_death_orb_little_event_worldstone,
                ActorSno._x1_malthael_boss_arena_glow_red, ActorSno._x1_malthael_boss_bg_stage_2 },
        }.ToFrozenDictionary();

        private static readonly FrozenDictionary<WorldSno, ActorSno[]> CampaignOnlyByWorld = new Dictionary<WorldSno, ActorSno[]>
        {
            // ExitToTristram: hidden until 136656/-1 conversation 120253 ends, but stays visible in Adventure Mode.
            [WorldSno.a1dun_labyrinth_01] = new[] { ActorSno._g_portal_townportal },
        }.ToFrozenDictionary();

        public static bool IsTagged(TagMap tags) =>
            tags != null && tags.ContainsKey(MarkerKeys.StartsHidden) && tags[MarkerKeys.StartsHidden] == 1;

        // The human Adria is the only one listed without the tag.
        public static bool Hides(WorldSno world, ActorSno actor, TagMap tags, bool openWorld = false) =>
            (IsTagged(tags) || actor == ActorSno._x1_catacombs_adria) &&
            ((ByWorld.TryGetValue(world, out var actors) && System.Array.IndexOf(actors, actor) >= 0) ||
             (!openWorld && CampaignOnlyByWorld.TryGetValue(world, out var campaignActors) && System.Array.IndexOf(campaignActors, actor) >= 0));
    }
}
