using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DiIiS_NA.Core.Extensions;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class Portal : Actor
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		public override ActorType ActorType { get { return ActorType.Gizmo; } }

		public ResolvedPortalDestination Destination { get; set; }
		private int MinimapIcon;

		public bool randomed = true;
		bool Smart = false;

		public Portal(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			if (World != null)
            {
				int count = World.GetActorsBySNO(SNO).Count;
				if (count > 0)
					NumberInWorld = count;
            }

			if (tags.ContainsKey(MarkerKeys.DestinationWorld) &&
				tags.ContainsKey(MarkerKeys.DestinationLevelArea) &&
				tags.ContainsKey(MarkerKeys.DestinationActorTag))
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = tags[MarkerKeys.DestinationWorld].Id,
					DestLevelAreaSNO = tags[MarkerKeys.DestinationLevelArea].Id,
					StartingPointActorTag = tags[MarkerKeys.DestinationActorTag]
				};

				if (tags.ContainsKey(MarkerKeys.MinimapTexture))
				{
					MinimapIcon = tags[MarkerKeys.MinimapTexture].Id;
				}
				else if (ActorData.TagMap.ContainsKey(ActorKeys.MinimapMarker))
				{
					MinimapIcon = ActorData.TagMap[ActorKeys.MinimapMarker].Id;
				}
				else
				{
					Logger.Trace("Portal {0} has no minimap marker", SNO);
				}
			}
			else
			{
				Logger.Trace("Portal {0} has incomplete definition", SNO);
			}

			if (World.SNO == WorldSno.trdun_crypt_falsepassage_01 || World.SNO == WorldSno.trdun_crypt_falsepassage_02)
			{
				Destination = SmartExitGenerate();
			}

			else if (World.SNO == WorldSno.trout_adriascellar)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.trout_town,
					DestLevelAreaSNO = 101351,
					StartingPointActorTag = 8
				};

			else if (World.SNO == WorldSno.x1_westm_deathorb_kerwinsrow)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.x1_westm_graveyard_deathorb,
					DestLevelAreaSNO = 338946,
					StartingPointActorTag = 171
				};

			else if(SNO == ActorSno._g_portal_arch_orange && World.SNO == WorldSno.trdun_jail_level01)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.trdun_leoric_level03,
					DestLevelAreaSNO = 19776,
					StartingPointActorTag = 172
				};

			else if(SNO == ActorSno._g_portal_archtall_blue && World.SNO == WorldSno.trdun_crypt_skeletonkingcrown_02)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.trdun_crypt_skeletonkingcrown_01,
					DestLevelAreaSNO = 60601,
					StartingPointActorTag = 171
				};

			else if(World.SNO == WorldSno.caout_interior_d)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.caout_town,
					DestLevelAreaSNO = 19839,
					StartingPointActorTag = 201
				};

			else if(World.SNO == WorldSno.caout_interior_f)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.caout_town,
					DestLevelAreaSNO = 19839,
					StartingPointActorTag = 194
				};

			else if(World.SNO == WorldSno.caout_khamsin_mine)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.caout_town,
					DestLevelAreaSNO = 63666,
					StartingPointActorTag = 70
				};

			else if(World.SNO == WorldSno.a2dun_aqd_special_01 && Destination == null)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a2dun_aqd_special_01,
					DestLevelAreaSNO = 62752,
					StartingPointActorTag = 86
				};

			else if(World.SNO == WorldSno.a2dun_zolt_shadowrealm_level01)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a2dun_zolt_lobby,
					DestLevelAreaSNO = 19800,
					StartingPointActorTag = 145
				};

			#region Defiled Crypt Level 2 descent
			else if (World.SNO == WorldSno.trdun_crypt_skeletonkingcrown_00 && SNO == ActorSno._g_portal_archtall_blue)
			{
				var Portal = world.GetActorBySNO(ActorSno._g_portal_archtall_blue);
				if (Portal == null)
				{
					Destination = SmartExitGenerate();
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.trdun_crypt_skeletonkingcrown_01,
						DestLevelAreaSNO = 60601,
						StartingPointActorTag = 15
					};
				}
			}
			else if (World.SNO == WorldSno.trdun_crypt_skeletonkingcrown_01)
			{
				var Portal = world.GetActorBySNO(ActorSno._g_portal_archtall_blue);
				if (Portal == null)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.trdun_crypt_skeletonkingcrown_00,
						DestLevelAreaSNO = 145182,
						StartingPointActorTag = 171
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.trdun_crypt_skeletonkingcrown_02,
						DestLevelAreaSNO = 102362,
						StartingPointActorTag = 172
					};
				}

			}
			#endregion

			#region Cathedral Level 2
			if (world.SNO == WorldSno.a1trdun_level04 && SNO == ActorSno._g_portal_archtall_orange)
			{
				var Portal = world.GetActorBySNO(ActorSno._g_portal_archtall_orange);
				if (Portal == null)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a1trdun_level05_templar,
						DestLevelAreaSNO = 87907,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.trdun_cain_intro,
						DestLevelAreaSNO = 60714,
						StartingPointActorTag = 15
					};
				}
			}
			#endregion
			#region Cathedral Level 3
			if (world.SNO == WorldSno.a1trdun_level05_templar && SNO == ActorSno._g_portal_archtall_orange)
			{
				var Portal = world.GetActorBySNO(ActorSno._g_portal_archtall_orange);
				if (Portal == null)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a1trdun_level04,
						DestLevelAreaSNO = 19783,
						StartingPointActorTag = 171
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a1trdun_level06,
						DestLevelAreaSNO = 19785,
						StartingPointActorTag = 172
					};
				}

			}
			#endregion
			#region Cathedral Level 4
			if (world.SNO == WorldSno.a1trdun_level06 && SNO == ActorSno._g_portal_archtall_orange)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a1trdun_level05_templar,
					DestLevelAreaSNO = 87907,
					StartingPointActorTag = 171
				};
			}
			if (world.SNO == WorldSno.a1trdun_level06 && SNO == ActorSno._g_portal_rectangle_blue)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a1trdun_level07,
					DestLevelAreaSNO = 19787,
					StartingPointActorTag = 172
				};
			}
			#endregion

			#region Halls of Agony Level 1
			else if (world.SNO == WorldSno.trdun_leoric_level01 && SNO == ActorSno._g_portal_arch_orange)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a1dun_leor_manor,
					DestLevelAreaSNO = 100854,
					StartingPointActorTag = 171
				};

				if (tags.ContainsKey(MarkerKeys.MinimapTexture))
				{
					MinimapIcon = tags[MarkerKeys.MinimapTexture].Id;
				}
				else
				{
					MinimapIcon = ActorData.TagMap[ActorKeys.MinimapMarker].Id;
				}
			}
			else if (world.SNO == WorldSno.trdun_leoric_level01 && SNO == ActorSno._g_portal_rectangle_orange)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.trdun_leoric_level02,
					DestLevelAreaSNO = 19775,
					StartingPointActorTag = 172,
				};

				if (tags.ContainsKey(MarkerKeys.MinimapTexture))
				{
					MinimapIcon = tags[MarkerKeys.MinimapTexture].Id;
				}
				else
				{
					MinimapIcon = ActorData.TagMap[ActorKeys.MinimapMarker].Id;
				}
			}
			#endregion
			#region Halls of Agony Level 2
			else if (world.SNO == WorldSno.trdun_leoric_level02 && SNO == ActorSno._g_portal_arch_orange)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.trdun_leoric_level01,
					DestLevelAreaSNO = 19774,
					StartingPointActorTag = 171
				};

				if (tags.ContainsKey(MarkerKeys.MinimapTexture))
				{
					MinimapIcon = tags[MarkerKeys.MinimapTexture].Id;
				}
				else
				{
					MinimapIcon = ActorData.TagMap[ActorKeys.MinimapMarker].Id;
				}
			}
			#endregion
			#region Highlands Passage
			else if (world.SNO == WorldSno.trout_highlands_dunexteriora && SNO == ActorSno._g_portal_archtall_orange && NumberInWorld == 1)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.trdun_leoric_level02,
					DestLevelAreaSNO = 19775,
					StartingPointActorTag = 171
				};

				if (tags.ContainsKey(MarkerKeys.MinimapTexture))
				{
					MinimapIcon = tags[MarkerKeys.MinimapTexture].Id;
				}
				else
				{
					MinimapIcon = ActorData.TagMap[ActorKeys.MinimapMarker].Id;
				}
			}
			#endregion
			#region Cursed Hold
			else if (world.SNO == WorldSno.trdun_jail_level01 && SNO == ActorSno._g_portal_arch_orange)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.trdun_leoric_level03,
					DestLevelAreaSNO = 19776,
					StartingPointActorTag = 172
				};

				if (tags.ContainsKey(MarkerKeys.MinimapTexture))
				{
					MinimapIcon = tags[MarkerKeys.MinimapTexture].Id;
				}
				else
				{
					MinimapIcon = ActorData.TagMap[ActorKeys.MinimapMarker].Id;
				}
			}
			#endregion
			#region Halls of Agony Level 3
			else if (world.SNO == WorldSno.trdun_leoric_level03 && SNO == ActorSno._g_portal_arch_orange)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.trdun_jail_level01,
					DestLevelAreaSNO = 94672,
					StartingPointActorTag = 171
				};

				if (tags.ContainsKey(MarkerKeys.MinimapTexture))
				{
					MinimapIcon = tags[MarkerKeys.MinimapTexture].Id;
				}
				else
				{
					MinimapIcon = ActorData.TagMap[ActorKeys.MinimapMarker].Id;
				}
			}

			#endregion

			#region Eastern Channel
			if (world.SNO == WorldSno.a2dun_aqd_special_b && SNO == ActorSno._g_portal_square_blue)
			{
				var Portal = world.GetActorBySNO(ActorSno._g_portal_square_blue);
				if (Portal == null)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a2dun_aqd_special_01,
						DestLevelAreaSNO = 62752,
						StartingPointActorTag = 93
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a2dun_aqd_special_01,
						DestLevelAreaSNO = 62752,
						StartingPointActorTag = 87
					};
				}

			}
			#endregion

			else if (world.SNO == WorldSno.a2dun_aqd_special_a && SNO == ActorSno._g_portal_square_blue)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a2dun_aqd_special_01,
					DestLevelAreaSNO = 62752,
					StartingPointActorTag = world.GetActorBySNO(ActorSno._g_portal_square_blue) == null ? 90 : 92
				};
			}

			#region The Keep Depths Level 2
			if (world.SNO == WorldSno.a3dun_keep_level04)
			{
				if (SNO == ActorSno._g_portal_archtall_orange)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_keep_level03,
						DestLevelAreaSNO = 75436,
						StartingPointActorTag = 171
					};
				}
				else if (SNO == ActorSno._g_portal_rectangle_orange)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_keep_level05,
						DestLevelAreaSNO = 136448,
						StartingPointActorTag = 172
					};
				}
			}
			#endregion
			#region The Keep Depths Level 3
			else if (world.SNO == WorldSno.a3dun_keep_level05)
			{
				if (SNO == ActorSno._g_portal_archtall_orange)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_keep_level04,
						DestLevelAreaSNO = 93103,
						StartingPointActorTag = 171
					};
				}
				else if (SNO == ActorSno._g_portal_rectangle_orange)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.gluttony_boss,
						DestLevelAreaSNO = 111232,
						StartingPointActorTag = 172
					};
				}
			}
			#endregion

			#region Arreat Crater Level 1
			else if (world.SNO == WorldSno.a3dun_crater_level_01)
			{
				if (World.GetActorsBySNO(ActorSno._g_portal_archtall_orange).Count > 0)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_keep_level04,
						DestLevelAreaSNO = 112580,
						StartingPointActorTag = 171
					};
				else
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_crater_st_level01,
						DestLevelAreaSNO = 80791,
						StartingPointActorTag = 172
					};
			}
			#endregion

			#region Tower of the Damned Level 1
			else if (world.SNO == WorldSno.a3dun_crater_st_level01)
			{
				if (SNO == ActorSno._g_portal_archtall_orange_largeradius)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_crater_level_01,
						DestLevelAreaSNO = 86080,
						StartingPointActorTag = 171
					};
			}
			#endregion

			#region Tower of the Damned Level 2
			else if (world.SNO == WorldSno.a3dun_crater_st_level02)
			{
				if (World.GetActorsBySNO(ActorSno._g_portal_archtall_orange).Count > 0)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_crater_st_level01,
						DestLevelAreaSNO = 80791,
						StartingPointActorTag = 171
					};
				else
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_crater_st_level04,
						DestLevelAreaSNO = 85202,
						StartingPointActorTag = 172
					};
			}
			#endregion

			#region Arreat Crater Level 2

			#endregion
			#region Tower of the Cursed Level 1
			else if (world.SNO == WorldSno.a3dun_crater_st_level01b)
			{
				if (SNO == ActorSno._g_portal_archtall_orange_largeradius)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_crater_level_02,
						DestLevelAreaSNO = 119305,
						StartingPointActorTag = 171
					};
			}
			#endregion

			#region Gardens of Hope 1st Tier entrance
			else if (world.SNO == WorldSno.a4dun_heaven_1000_monsters_fight)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a4dun_garden_of_hope_01,
					DestLevelAreaSNO = 109514,
					StartingPointActorTag = 172
				};
			}
			#endregion

			#region Cavern under the Well
			else if (world.SNO == WorldSno.a1trdun_cave_qa_well)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.trout_town,
					DestLevelAreaSNO = 91133,
					StartingPointActorTag = 148
				};
			}
			#endregion

			#region Hell Rift in Gardens of Hope 1st Tier
			else if (world.SNO == WorldSno.a4dun_garden_of_hope_01 && SNO == ActorSno._a4_heaven_gardens_hellportal)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a4dun_hell_portal_01,
					DestLevelAreaSNO = 109526,
					StartingPointActorTag = 172
				};
			}
			#endregion
			#region Hell Rift in Gardens of Hope 2nd Tier
			else if (world.SNO == WorldSno.a4dun_garden_of_hope_random && SNO == ActorSno._a4_heaven_gardens_hellportal)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a4dun_hell_portal_02,
					DestLevelAreaSNO = 109526,
					StartingPointActorTag = 172
				};
			}
			#endregion
			#region Exit to Gardens of Hope 1st Tier
			else if (world.SNO == WorldSno.a4dun_hell_portal_01)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a4dun_garden_of_hope_01,
					DestLevelAreaSNO = 109514,
					StartingPointActorTag = 172
				};
			}
			#endregion
			#region Exit to Gardens of Hope 2nd Tier
			else if (world.SNO == WorldSno.a4dun_hell_portal_02)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a4dun_garden_of_hope_random,
					DestLevelAreaSNO = 109516,
					StartingPointActorTag = 172
				};
			}
			#endregion

			#region Silver Spire
			else if (world.SNO == WorldSno.a4dun_spire_level_01)
			{
				if (SNO == ActorSno._a4dun_spire_elevator_portal_down)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a4dun_spire_level_00,
						DestLevelAreaSNO = 198564,
						StartingPointActorTag = 171
					};
				else
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a4dun_spire_exterior,
						DestLevelAreaSNO = 215396,
						StartingPointActorTag = 172
					};
			}
			else if (world.SNO == WorldSno.a4dun_spire_exterior)
			{
				if (world.Portals.Count == 0)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a4dun_spire_level_01,
						DestLevelAreaSNO = 109538,
						StartingPointActorTag = 171
					};
				else
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a4dun_spire_level_02,
						DestLevelAreaSNO = 109540,
						StartingPointActorTag = 172
					};
			}
			else if (world.SNO == WorldSno.a4dun_spire_level_02)
			{
				if (world.Portals.Count == 0)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a4dun_spire_diabloentrance,
						DestLevelAreaSNO = 205434,
						StartingPointActorTag = 172
					};
				else
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a4dun_spire_exterior,
						DestLevelAreaSNO = 215396,
						StartingPointActorTag = 171
					};
			}

			#endregion

			#region The Vault
			else if (SNO == ActorSno._p1_greed_portal)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.p1_tgoblin_realm,
					DestLevelAreaSNO = 378681,
					StartingPointActorTag = 172
				};
			}
			#endregion
			#region Darkening of Tristram event

			#region Labyrinth Level 1 - Cathedral
			else if (world.SNO == WorldSno.p43_ad_cathedral_level_01 && SNO == ActorSno._g_portal_archtall_orange)
			{
				if (NumberInWorld == 1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_cathedral_level_02,
						DestLevelAreaSNO = 452988,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_oldtristram,
						DestLevelAreaSNO = 455466,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#region Labyrinth Level 2 - Cathedral
			else if (world.SNO == WorldSno.p43_ad_cathedral_level_02 && SNO == ActorSno._g_portal_archtall_orange)
			{
				if (NumberInWorld == 1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_cathedral_level_03,
						DestLevelAreaSNO = 452989,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_cathedral_level_01,
						DestLevelAreaSNO = 452986,
						StartingPointActorTag = 171
					};
				}

			}
			#endregion
			#region Labyrinth Level 3 - Cathedral
			else if (world.SNO == WorldSno.p43_ad_cathedral_level_03 && SNO == ActorSno._g_portal_archtall_orange)
			{
				if (NumberInWorld == 1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_cathedral_level_04,
						DestLevelAreaSNO = 452990,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_cathedral_level_02,
						DestLevelAreaSNO = 452988,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#region Labyrinth Level 4 - Cathedral
			else if (world.SNO == WorldSno.p43_ad_cathedral_level_04 && SNO == ActorSno._g_portal_archtall_orange)
			{
				if (NumberInWorld == 1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_catacombs_level_05,
						DestLevelAreaSNO = 452992,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_cathedral_level_03,
						DestLevelAreaSNO = 452989,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#region Labyrinth Level 5 - Catacombs
			else if (world.SNO == WorldSno.p43_ad_catacombs_level_05 && SNO == ActorSno._g_portal_ladder_veryshort_blue)
			{
				if (NumberInWorld == 1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_catacombs_level_06,
						DestLevelAreaSNO = 452993,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_cathedral_level_04,
						DestLevelAreaSNO = 452990,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#region Labyrinth Level 6 - Catacombs
			else if (world.SNO == WorldSno.p43_ad_catacombs_level_06 && SNO == ActorSno._g_portal_ladder_veryshort_blue)
			{
				if (NumberInWorld == 1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_catacombs_level_07,
						DestLevelAreaSNO = 452994,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_catacombs_level_05,
						DestLevelAreaSNO = 452992,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#region Labyrinth Level 7 - Catacombs
			else if (world.SNO == WorldSno.p43_ad_catacombs_level_07 && SNO == ActorSno._g_portal_ladder_veryshort_blue)
			{
				if (NumberInWorld == 1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_catacombs_level_08,
						DestLevelAreaSNO = 452995,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_catacombs_level_06,
						DestLevelAreaSNO = 452993,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#region Labyrinth Level 8 - Catacombs
			else if (world.SNO == WorldSno.p43_ad_catacombs_level_08 && SNO == ActorSno._g_portal_ladder_veryshort_blue)
			{
				if (NumberInWorld == 1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_caves_level_09,
						DestLevelAreaSNO = 453001,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.p43_ad_catacombs_level_07,
						DestLevelAreaSNO = 452994,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#endregion

			#region Greyhollow / Old Monastery
			else if (world.SNO == WorldSno.a3dun_ruins_frost_city_a_02)
			{
				if (SNO == ActorSno._g_portal_rectangle_blue && World.GetActorsBySNO(ActorSno._g_portal_rectangle_blue).Count == 0)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_ruins_frost_city_a_01,
						DestLevelAreaSNO = 428494,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#region Ruins of Sescheron
			else if (world.SNO == WorldSno.a3dun_ruins_frost_city_a_01)
			{
				if (SNO == ActorSno._g_portal_rectangle_blue && World.GetActorsBySNO(ActorSno._g_portal_rectangle_blue).Count == 1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_ruins_frost_city_a_02,
						DestLevelAreaSNO = 430336,
						StartingPointActorTag = 172
					};
				}
			}
			#endregion
			#region Eternal Woods
			else if (world.SNO == WorldSno.p4_forest_snow_01)
			{
				if (SNO == ActorSno._g_portal_archtall_blue && World.GetActorsBySNO(ActorSno._g_portal_archtall_blue).Count == 0)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_ruins_frost_city_a_01,
						DestLevelAreaSNO = 428494,
						StartingPointActorTag = 615
					};
				}
			}
			#endregion

			#region Act V
			#region Westmarch Commons
			else if (world.SNO == WorldSno.x1_westm_zone_01 && SNO == ActorSno._g_portal_archtall_blue)
			{
				if (NumberInWorld == 0)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_westmarch_hub,
						DestLevelAreaSNO = 270011,
						StartingPointActorTag = 466
					};
				}
			}
			#endregion
			#region Briarthorn Cemetery
			else if (world.SNO == WorldSno.x1_westm_graveyard_deathorb && SNO == ActorSno._g_portal_archtall_blue)
			{
				if (NumberInWorld == 0)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_westm_deathorb_gideonscourt,
						DestLevelAreaSNO = 338956,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#region Westmarch Heights
			else if (world.SNO == WorldSno.x1_westm_zone_03 && SNO == ActorSno._g_portal_archtall_orange)
			{
				if (NumberInWorld == 0)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_westmarch_hub,
						DestLevelAreaSNO = 270011,
						StartingPointActorTag = 442
					};
				}
			}
			#endregion
			#region Passage to Corvus

			else if (world.SNO == WorldSno.x1_catacombs_level01 && SNO == ActorSno._g_portal_ladder_veryshort_blue)
			{
				if (NumberInWorld == 0)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_catacombs_level02,
						DestLevelAreaSNO = 283567,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_bog_01,
						DestLevelAreaSNO = 258142,
						StartingPointActorTag = 171
					};
				}
			}
			else if (world.SNO is WorldSno.x1_catacombs_fakeentrance_02 or WorldSno.x1_catacombs_fakeentrance_03 or WorldSno.x1_catacombs_fakeentrance_04
			         && SNO == ActorSno._g_portal_ladder_veryshort_blue && NumberInWorld != 0)
			{
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.x1_bog_01,
					DestLevelAreaSNO = 258142,
					StartingPointActorTag = 171
				};
			}
			else if (world.SNO == WorldSno.x1_catacombs_level02 && SNO == ActorSno._g_portal_ladder_veryshort_blue)
			{
				if (NumberInWorld == 0)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_catacombs_level01,
						DestLevelAreaSNO = 283553,
						StartingPointActorTag = 171
					};
				}
			}
			#endregion
			#region Pandemonium Fortress Level 1
			else if (world.SNO == WorldSno.x1_fortress_level_01 && SNO == ActorSno._g_portal_square_blue)
			{
				if (NumberInWorld == 0)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_fortress_level_02,
						DestLevelAreaSNO = 360494,
						StartingPointActorTag = 172
					};
				}
				else
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_pand_batteringram,
						DestLevelAreaSNO = 295228,
						StartingPointActorTag = 171
					};
				}
			}
			else if (world.SNO == WorldSno.x1_fortress_level_02 && SNO == ActorSno._g_portal_archtall_blue_iconblue)
			{
				if (NumberInWorld == 0)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_fortress_level_01,
						DestLevelAreaSNO = 271234,
						StartingPointActorTag = 171
					};
				}

			}
			#endregion
			#endregion
			#region Fallback exit resolution
			if (Destination == null)
			{
				Logger.Warn("Portal {0} is not fully defined; falling back to automatic exit resolution.", SNO);
				Smart = true;

				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.__NONE,
					DestLevelAreaSNO = -1,
					StartingPointActorTag = -1
				};

			}
			#endregion
			Field2 = 0x9;
		}
		public ResolvedPortalDestination SmartExitGenerate()
		{
			Logger.Debug("Portal - {0} Smart Generation.", SNO);
			int LevelArea = 0;
			int BackPoint = -1;
			if (World.SNO.IsDungeon())
			{
				if (World.SNO == World.Game.WorldOfPortalNephalem)
				{
					if(CurrentScene.SceneSNO.Name.ToLower().Contains("entr"))
						return new ResolvedPortalDestination
						{
							WorldSNO = (int)WorldSno.x1_tristram_adventure_mode_hub,
							DestLevelAreaSNO = 332339,
							StartingPointActorTag = 24
						};
					else
						return new ResolvedPortalDestination
						{
							WorldSNO = (int)World.Game.WorldOfPortalNephalemSec,
							DestLevelAreaSNO = 288684,
							StartingPointActorTag = 172
						};
				}

				return new ResolvedPortalDestination
				{
					WorldSNO = (int)World.Game.WorldOfPortalNephalem,
					DestLevelAreaSNO = 288482,
					StartingPointActorTag = 171
				};

			}
			else
			{
				if (!World.Game.Players.IsEmpty)
				{
                    var player = World.Game.Players.First().Value;
                    LevelArea = player.CurrentScene.Specification.SNOLevelAreas.LastOrDefault(x => x != -1);

					if (player.GetActorsInRange<StartingPoint>(20f).Count > 0)
						BackPoint = (player.GetActorsInRange<StartingPoint>(20f).First() as StartingPoint).TargetId;

					return new ResolvedPortalDestination
                    {
						WorldSNO = (int)player.World.SNO,
						DestLevelAreaSNO = LevelArea,
						StartingPointActorTag = BackPoint
					};
				}
				else
				{
					return new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.__NONE,
						DestLevelAreaSNO = LevelArea,
						StartingPointActorTag = -1
					};
				}
			}
		}
		public override void EnterWorld(Vector3D position)
		{
			base.EnterWorld(position);
			if (World.SNO == WorldSno.caout_town || World.SNO == WorldSno.a3_battlefields_02)
			{
				var portals = GetActorsInRange<Portal>(5f).Where(p => p.Destination != null && p.Destination.DestLevelAreaSNO != -1).ToList();
				if (portals.Count >= 2)
				{
					var randomPortal = portals.PickRandom();
					var bounty_portals = World.Game.QuestManager.Bounties.Where(b => !b.PortalSpawned).SelectMany(b => b.LevelAreaChecks).Intersect(portals.Select(p => p.Destination.DestLevelAreaSNO));
					if (bounty_portals.Any())
					{
						randomPortal = portals.First(p => World.Game.QuestManager.Bounties.SelectMany(b => b.LevelAreaChecks).Where(w => w != -1).Contains(p.Destination.DestLevelAreaSNO));
						World.Game.QuestManager.Bounties.First(b => b.LevelAreaChecks.Contains(randomPortal.Destination.DestLevelAreaSNO)).PortalSpawned = true;
					}
					foreach (var portal in portals)
						portal.randomed = false;
					randomPortal.randomed = true;
				}
			}

			if (Destination == null || Destination.WorldSNO == (int)WorldSno.__NONE)
			{
				var proximity = new RectangleF(Position.X - 1f, Position.Y - 1f, 2f, 2f);
				var scenes = World.QuadTree.Query<Scene>(proximity);
				if (scenes.Count == 0) return;

				var scene = scenes[0];

				if (scene.Specification == null) return;

				if (scene.Specification.SNONextWorld != -1)
				{
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = scene.Specification.SNONextWorld,
						DestLevelAreaSNO = scene.Specification.SNONextLevelArea,
						StartingPointActorTag = scene.Specification.NextEntranceGUID
					};
				}

				if (scene.SceneSNO.Id == 129430)
					if (Position.Y < 100.0f)
						Destination = new ResolvedPortalDestination
						{
							WorldSNO = (int)WorldSno.a3dun_crater_level_01,
							DestLevelAreaSNO = 86080,
							StartingPointActorTag = 171
						};

				if (scene.SceneSNO.Id == 335727)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_westm_zone_01,
						DestLevelAreaSNO = 261758,
						StartingPointActorTag = 171
					};
				if (scene.SceneSNO.Id == 335742)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.x1_westm_graveyard_deathorb,
						DestLevelAreaSNO = 338946,
						StartingPointActorTag = 172
					};

				if (World.PortalOverrides.ContainsKey(scene.SceneSNO.Id))
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)World.PortalOverrides[scene.SceneSNO.Id],
						DestLevelAreaSNO = GeneratorsSystem.WorldGenerator.CatacombsDeadEnds.GetValueOrDefault(World.PortalOverrides[scene.SceneSNO.Id], 283553),
						StartingPointActorTag = 172
					};
			}
			if (World.IsPvP && Destination != null && Destination.DestLevelAreaSNO == 19947)
			{
				var zone_actor = new PVPSafeZone(World, ActorSno._pvp_murderball_highscoringzone, new TagMap());
				zone_actor.AdjustPosition = false;
				zone_actor.EnterWorld(Position);
				World.BuffManager.AddBuff(zone_actor, zone_actor, new PVPSafeZoneBuff());
			}
		}

		protected override bool OnReveal(Player player)
		{

			if (SNO == ActorSno._g_portal_archtall_blue && World.SNO == WorldSno.trdun_crypt_skeletonkingcrown_00)
			{
			}
			if (!randomed && Destination.DestLevelAreaSNO != 19794) return false;
			if (SNO == ActorSno._g_portal_rectangle_orange && World.SNO == WorldSno.a4dun_heaven_hub_keep) return false;
			if (World.IsPvP && Destination != null && Destination.DestLevelAreaSNO != 19947) return false;
			if (Destination != null)
			{
				if (Destination.DestLevelAreaSNO == 168200 && World.SNO == WorldSno.caout_town) return false;
				if (Destination.DestLevelAreaSNO == 154588) return false;
				if (Destination.DestLevelAreaSNO == 83264) return false;
				if (Destination.DestLevelAreaSNO == 83265) return false;
				if (Destination.DestLevelAreaSNO == 161964) return false;
				if (Destination.DestLevelAreaSNO == 81178) return false;
				if (Destination.DestLevelAreaSNO == 210451 && !(World.Game.CurrentQuest == 121792 || World.Game.CurrentQuest == 57339)) return false;
				if (Destination.DestLevelAreaSNO == 19789 && World.SNO == WorldSno.a1trdun_level07) return false;
			}

			if (World.SNO == WorldSno.a3dun_crater_st_level04)
				if (Position.X < 100.0f)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_crater_level_02,
						DestLevelAreaSNO = 119305,
						StartingPointActorTag = 172
					};
				else
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_crater_st_level02,
						DestLevelAreaSNO = 80792,
						StartingPointActorTag = 171
					};

			if (World.SNO == WorldSno.a3dun_crater_st_level01b)
				if (Position.X > 300.0f)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a3dun_crater_st_level02b,
						DestLevelAreaSNO = 139274,
						StartingPointActorTag = 172
					};

			if (World.SNO == WorldSno.a3dun_crater_st_level02b)
				Destination = new ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.a3dun_crater_st_level01b,
					DestLevelAreaSNO = 119653,
					StartingPointActorTag = 171
				};

			if (World.SNO == WorldSno.a2dun_aqd_oasis_level00)
				if (Position.Y > 200.0f)
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a2dun_aqd_special_01,
						DestLevelAreaSNO = 62752,
						StartingPointActorTag = 95
					};
				else
					Destination = new ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.a2dun_aqd_oasis_level01,
						DestLevelAreaSNO = 192689,
						StartingPointActorTag = 96
					};
			if (Destination == null || Destination.WorldSNO == (int)WorldSno.__NONE || Destination.StartingPointActorTag > 500)
			{
				if (Smart == true)
					Destination = SmartExitGenerate();
				{
					var proximity = new RectangleF(Position.X - 1f, Position.Y - 1f, 2f, 2f);
					var scenes = World.QuadTree.Query<Scene>(proximity);
					if (scenes.Count == 0) return false;

					var scene = scenes[0];

					if (scenes.Count == 2)
					{
						if (scenes[1].ParentChunkID != 0xFFFFFFFF)
							scene = scenes[1];
					}

					if (World.worldData.DynamicWorld)
						if (scene.TileType == 300)
						{
							if (World.NextLocation.WorldSNO != (int)WorldSno.__NONE)
								Destination = World.NextLocation;
							else if (World.PrevLocation.WorldSNO != (int)WorldSno.__NONE)
								Destination = World.PrevLocation;
						}
						else if (scene.TileType is 200 or 201 && World.PrevLocation.WorldSNO != (int)WorldSno.__NONE)
							Destination = World.PrevLocation;
				}
			}

			// A side dungeon built from its tileset (#99): every portal leads back through the one taken in, and the
			// client is told so. Left alone, the way out named the dungeon itself on its tooltip.
			if (GeneratorsSystem.SyntheticTilesets.Covers(World.SNO) && World.PrevLocation is { } back && back.WorldSNO != (int)WorldSno.__NONE)
				Destination = back;

			if (Destination.WorldSNO == (int)WorldSno.a3dun_hub_adria_tower_intro && World.Game.CurrentQuest == 101758) return false;

			if (!base.OnReveal(player))
				return false;

			player.InGameClient.SendMessage(new PortalSpecifierMessage()
			{
				ActorID = DynamicID(player),
				Destination = World.Game.ClientDestination(Destination)
			});

			player.InGameClient.SendMessage(new MapMarkerInfoMessage
			{
				HashedName = StringHashHelper.HashItemName(string.Format("{0}-{1}", Name, GlobalID)),
				Place = new WorldPlace { Position = Position, WorldID = World.GlobalID },
				ImageInfo = MinimapIcon,
				Label = -1,
				snoStringList = -1,
				snoKnownActorOverride = (int)SNO,
				snoQuestSource = -1,
				Image = -1,
				Active = true,
				CanBecomeArrow = false,
				RespectsFoW = false,
				IsPing = false,
				PlayerUseFlags = 0
			});

			return true;
		}
		public World GetSmartWorld(int world)
		{
			return null;
		}
		public StartingPoint GetSmartStartingPoint(World world)
		{
			if (Destination.StartingPointActorTag != 0)
			{
				StartingPoint NeededStartingPoint = world.GetStartingPointById(Destination.StartingPointActorTag);
				var DestWorld = world.Game.GetWorld((WorldSno)Destination.WorldSNO);
				var StartingPoints = DestWorld.GetActorsBySNO(ActorSno._start_location_0);

				foreach (var ST in StartingPoints) if (ST.CurrentScene.SceneSNO.Id == Destination.StartingPointActorTag)
						NeededStartingPoint = (ST as StartingPoint);

				if (NeededStartingPoint != null)
					return NeededStartingPoint;
				else
					return null;
			}
			else
				return null;
		}
		public override void OnTargeted(Player player, TargetMessage message)
		{
			if (GeneratorsSystem.SyntheticTilesets.Covers(World.SNO) && World.PrevLocation is { } back && back.WorldSNO != (int)WorldSno.__NONE)
				Destination = back;
			if (Destination.WorldSNO == (int)World.Game.WorldOfPortalNephalem && World.Game.Votes.AskRiftPayment(player, this)) return;
			var doors = GetActorsInRange<Door>(10f).Where(d => d.Visible);
			if (SNO == ActorSno._p2_totallynotacowlevel_portal && Destination.WorldSNO != (int)WorldSno.p2_totallynotacowlevel)
			{
				Destination.WorldSNO = (int)WorldSno.p1_tgoblin_realm;
				Destination.StartingPointActorTag = 171;
			}
			Logger.Debug("(OnTargeted) Portal has been activated, Id: {0}, LevelArea: {1}, World: {2}", SNO, Destination.DestLevelAreaSNO, Destination.WorldSNO);
			if (Destination.WorldSNO != (int)WorldSno.trout_town && Destination.WorldSNO != (int)WorldSno.x1_tristram_adventure_mode_hub)
				foreach (var door in doors)
					if (!door.isOpened)
						return;
			if (Destination.WorldSNO != (int)WorldSno.__NONE)
				player.InGameClient.SendMessage(new SimpleMessage(Opcodes.LoadingWarping));
			if (World.IsPvP)
				Destination.WorldSNO = (int)WorldSno.x1_tristram_adventure_mode_hub;

			var sourceWorld = World;
			var game = sourceWorld.Game;
			var destination = new ResolvedPortalDestination
			{
				WorldSNO = Destination.WorldSNO,
				DestLevelAreaSNO = Destination.DestLevelAreaSNO,
				StartingPointActorTag = Destination.StartingPointActorTag
			};
			var travel = player.BeginTravel();
			game.RunWithWorld((WorldSno)destination.WorldSNO, world =>
			{
				if (!player.IsTravelling(travel)) return;
				EnterDestination(player, sourceWorld, world, destination);
			});
		}

		private void EnterDestination(Player player, World sourceWorld, World world, ResolvedPortalDestination destination)
		{
			var game = sourceWorld.Game;
			if (world != null && world != sourceWorld && GeneratorsSystem.SyntheticTilesets.Covers(world.SNO) &&
			    GeneratorsSystem.SyntheticTilesets.Through(this, world) is { } wayBack)
				world.PrevLocation = wayBack;

			if (destination.DestLevelAreaSNO == 288482 && game.IsChallengeRift)
			{
			}
			else if (destination.DestLevelAreaSNO == 288482 && game.ActiveNephalemTimer == false && game.NephalemGreater == false)
			{
				foreach (var plr in game.Players.Values)
					plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Misc.TimedEventStartedMessage()
					{
						Event = new ActiveEvent()
						{
							snoTimedEvent = 0x0005D6EA,
							StartTime = game.TickCounter,
							ExpirationTime = game.TickCounter + 54000,
							ArtificiallyElapsedTime = 0
						}
					});
				game.ActiveNephalemTimer = true;
				player.StartConversation(world, 330142);
			}
			else if (destination.DestLevelAreaSNO == 288482 && game.ActiveNephalemTimer == false && game.NephalemGreater == true)
			{
				game.TiredRiftTimer = new TickerSystem.SecondsTickTimer(game, 900.0f);
				foreach (var plr in game.Players.Values)
				{
					plr.InGameClient.SendMessage(new SimpleMessage(Opcodes.SimpleMessage92) { });

					plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Misc.TimedEventStartedMessage()
					{
						Event = new ActiveEvent()
						{
							snoTimedEvent = 0x0005D6EA,
							StartTime = game.TickCounter,
							ExpirationTime = game.TiredRiftTimer.TimeoutTick,
							ArtificiallyElapsedTime = 0
						}
					});

					plr.InGameClient.SendMessage(new SNODataMessage(Opcodes.DungeonFinderSetTimedEvent)
					{
						Field0 = 0x0005D6EA
					});
				}
				game.ActiveNephalemTimer = true;
				player.StartConversation(world, 0x0005099E);
			}

			if (world == null)
			{
				world = GetSmartWorld(destination.WorldSNO);
			}

			if (world == null)
			{
				Logger.Warn("Portal's destination world does not exist (WorldSNO = {0})", destination.WorldSNO);
				return;
			}
			Logger.Info("World - {0} - {1}", world.SNO, world.WorldSNO.Name);

			var startingPoint = world.GetStartingPointById(destination.StartingPointActorTag);
			Vector3D landing = null;
			if (GeneratorsSystem.SyntheticTilesets.Covers(sourceWorld.SNO) && GeneratorsSystem.SyntheticTilesets.ReturnTo(sourceWorld) is { } returnSpot &&
			    returnSpot.World == world)
			{
				startingPoint = returnSpot.Point;
				if (startingPoint == null) landing = returnSpot.Position;
			}
			if (startingPoint == null && landing == null)
				startingPoint = GetSmartStartingPoint(world);
			if (startingPoint == null && landing == null && destination.StartingPointActorTag == -1)
				startingPoint = world.Actors.Values.OfType<StartingPoint>().OrderBy(sp => sp.SNO != ActorSno._start_location_0).FirstOrDefault();
			// trOut_Tristram_E09_S15 places tag 485 at y=0, which is on the scene seam of the hub with no tile to its north;
			// step inside the open Northwest Gate so the hero can walk immediately.
			if (landing == null && world.SNO == WorldSno.x1_tristram_adventure_mode_hub && startingPoint?.TargetId == 485 && startingPoint.Position.Y <= 1f)
				landing = new Vector3D(startingPoint.Position.X, startingPoint.Position.Y + 20f, startingPoint.Position.Z);
			if (landing != null)
			{
				if (world == sourceWorld) player.Teleport(landing);
				else player.ChangeWorld(world, landing);
				foreach (var bounty in game.QuestManager.Bounties)
					bounty.CheckLevelArea(destination.DestLevelAreaSNO);
			}
			else if (startingPoint != null)
			{
				if (SNO == ActorSno._a2dun_zolt_portal_timedevent)
				{
					if (!game.QuestManager.SideQuests[120396].Completed)
						player.ShowConfirmation(DynamicID(player), (() => {
							player.ChangeWorld(world, startingPoint);
						}));
				}
				else
				{
					if (world == sourceWorld)
						player.Teleport(startingPoint.Position);
					else
						player.ChangeWorld(world, startingPoint);
				}

				if (game.QuestProgress.QuestTriggers.ContainsKey(destination.DestLevelAreaSNO))
				{
					var trigger = game.QuestProgress.QuestTriggers[destination.DestLevelAreaSNO];
					if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea)
					{
						try
						{
							trigger.QuestEvent.Execute(sourceWorld);
						}
						catch (Exception e)
						{
							Logger.WarnException(e, "questEvent()");
						}
					}
				}
				if (game.SideQuestProgress.QuestTriggers.ContainsKey(destination.DestLevelAreaSNO))
				{
					var trigger = game.SideQuestProgress.QuestTriggers[destination.DestLevelAreaSNO];
					if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea)
					{
						try
						{
							trigger.QuestEvent.Execute(sourceWorld);
						}
						catch (Exception e)
						{
							Logger.WarnException(e, "questEvent()");
						}
					}
				}
				if (game.SideQuestProgress.GlobalQuestTriggers.ContainsKey(destination.DestLevelAreaSNO))
				{
					var trigger = game.SideQuestProgress.GlobalQuestTriggers[destination.DestLevelAreaSNO];
					if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea)
					{
						try
						{
							trigger.QuestEvent.Execute(sourceWorld);
							game.SideQuestProgress.GlobalQuestTriggers.Remove(destination.DestLevelAreaSNO);
						}
						catch (Exception e)
						{
							Logger.WarnException(e, "questEvent()");
						}
					}
				}
				foreach (var bounty in game.QuestManager.Bounties)
					bounty.CheckLevelArea(destination.DestLevelAreaSNO);
			}
			else
				Logger.Warn("Portal's tagged starting point does not exist (Tag = {0})", destination.StartingPointActorTag);
		}
	}
}
