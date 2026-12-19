using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(ActorSno._caout_stingingwinds_khamsin_gate)]
	public class Door : Gizmo
	{
		public bool isOpened = false;
		public Portal NearestPortal = null;
		/// <summary>Every portal this door stands in front of. Two can share a spot (Belial's palace gate: the intro room and
		/// the throne room); keeping only the first, in hash order, left the throne room hidden after the gate opened (#101).</summary>
		public List<Portal> HiddenPortals = new();
		public bool Hides(Portal portal) => HiddenPortals.Contains(portal);

		public Door(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			if (StartsOpen())
			{
				isOpened = true;
				CollFlags = 0;
				Attributes[GameAttributes.Gizmo_Has_Been_Operated] = true;
				Attributes[GameAttributes.Gizmo_State] = 1;
				Attributes[GameAttributes.Disabled] = true;
			}
			HidePortalsBehind();
		}

		/// <summary>
		/// A door the client can't target (actor tag 66317 = 0) is opened by a script or not at all, and the server's
		/// navmesh walks through it either way. Revealed shut with no script to open it, it stopped the hero for good.
		/// Such a door starts open when its marker says it starts operated (the crypt's Udder Chaos gates, Zoltun's sand
		/// bridges... #188), and so do the ones only an encounter the server doesn't run would open: Westmarch's iron gates
		/// (#160), the Fortress prison shields and the Darkening of Tristram's lowering door, which every crypt scene
		/// carries (#188). A marker naming the quest range that opens it (Gideon's Court) is left to that quest.
		/// </summary>
		bool StartsOpen()
		{
			// Old Tristram's exit gate: only the campaign's quest opens it. In Adventure Mode it cut the Old Ruins waypoint
			// off from two Set Dungeon totems (#185).
			if (SNO == ActorSno._trout_oldtristram_exit_gate && World.Game.CurrentAct == 3000) return true;
			if (Tags?.ContainsKey(MarkerKeys.OpenQuestRange) == true) return false;
			if (SNO is ActorSno._x1_westm_door_gate or ActorSno._x1_westm_door_gate_soul
			    or ActorSno._x1_fortress_crystal_prison_shield or ActorSno._p43_ad_westm_door_giant_lowering) return true;
			return ActorData.TagMap.ContainsKey(ActorKeys.ClientTargetable) && ActorData.TagMap[ActorKeys.ClientTargetable] == 0 &&
			       Tags?.ContainsKey(MarkerKeys.StartsOperated) == true && Tags[MarkerKeys.StartsOperated] == 1;
		}

		void HidePortalsBehind()
		{
			// Always shown open (see OnReveal): what stands in it must stay usable. It hid the second-floor portal of a
			// rift whose first floor is the Zoltun ruins tileset.
			if (isOpened || SNO == ActorSno._a2dun_zolt_random_portal_timed) return;
			HiddenPortals = GetObjectsInRange<Portal>(10f).ToList();
			NearestPortal = HiddenPortals.FirstOrDefault();
			foreach (var portal in HiddenPortals)
			{
				portal.SetVisible(false);
				foreach (var plr in World.Players.Values)
					portal.Unreveal(plr);
			}
		}

		protected override bool OnReveal(Player player)
		{
			if (SNO == ActorSno._trout_cultists_summoning_portal_b) return false;
			if (SNO == ActorSno._a2dun_aqd_godhead_door_largepuzzle && World.SNO != WorldSno.a2dun_aqd_oasis_randomfacepuzzle_large) return false; //dakab door
			if (SNO == ActorSno._a2dun_aqd_godhead_door && World.SNO == WorldSno.a2dun_aqd_oasis_randomfacepuzzle_large) return false; //not dakab door

			if (SNO == ActorSno._a2dun_zolt_random_portal_timed) //Treasure Room door
				isOpened = true;

			if (SNO == ActorSno._caout_oasis_mine_entrance_a && (float)DiIiS_NA.Core.Helpers.Math.FastRandom.Instance.NextDouble() < 0.3f) //Mysterious Cave door
				isOpened = true;

			if (!base.OnReveal(player))
				return false;

			if (isOpened == true)
			{
				player.InGameClient.SendMessage(new SetIdleAnimationMessage
				{
					ActorID = DynamicID(player),
					AnimationSNO = AnimationSetKeys.Open.ID
				});
			}

			if (NearestPortal == null)
				HidePortalsBehind();
			return true;
		}

		public void Open()
		{
			// A script may still "open" a door that started open: replaying the animation would shut it first.
			if (StartsOpen()) return;

			Logger.MethodTrace($"Opening door $[underline green]${SNO}$[/]$ in world $[underline green]${World.SNO}$[/]$");
			World.BroadcastIfRevealed(plr => new PlayAnimationMessage
			{
				ActorID = DynamicID(plr),
				AnimReason = 5,
				UnitAniimStartTime = 0,
				tAnim = new[]
				{
					new PlayAnimationMessageSpec()
					{
						Duration = 500,
						AnimationSNO = AnimationSet.TagMapAnimDefault[AnimationSetKeys.Opening],
						PermutationIndex = 0,
						AnimationTag = 0,
						Speed = 1
					}
				}

			}, this);

			World.BroadcastIfRevealed(plr => new ACDCollFlagsMessage
			{
				ActorID = DynamicID(plr),
				CollFlags = 0
			}, this);

			World.BroadcastIfRevealed(plr => new SetIdleAnimationMessage
			{
				ActorID = DynamicID(plr),
				AnimationSNO = AnimationSetKeys.Open.ID
			}, this);

			Attributes[GameAttributes.Gizmo_Has_Been_Operated] = true;
			//this.Attributes[GameAttribute.Gizmo_Operator_ACDID] = unchecked((int)player.DynamicID);
			Attributes[GameAttributes.Gizmo_State] = 1;
			CollFlags = 0;
			isOpened = true;

			TickerSystem.TickTimer Timeout = new TickerSystem.SecondsTickTimer(World.Game, 1.8f);
			if (HiddenPortals.Count > 0)
			{
				var world = World;
				var portals = HiddenPortals.ToList();
				var nearestPortalOpen = Task<bool>.Factory.StartNew(() => WaitToSpawn(Timeout));
				nearestPortalOpen.ContinueWith(delegate
				{
					lock (world.Game.RevealSync)
					{
						if (!world.Game.Working || World != world) return;
						foreach (var portal in portals.Where(p => p.World == world))
						{
							portal.SetVisible(true);
							// Publish the portal immediately, even for players standing still while the door opens.
							foreach (var plr in world.Players.Values)
								if (plr.World == world && plr.GetActorsInRange(200f).Contains(portal))
									portal.Reveal(plr);
						}
					}
				});
			}

			Attributes.BroadcastChangedIfRevealed();
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			if (Attributes[GameAttributes.Disabled]) return;
			if (LockedByQuest()) return;
			Open();
            
			base.OnTargeted(player, message);
			Attributes[GameAttributes.Disabled] = true;
		}

		/// <summary>
		/// New Tristram's north-west gate stays shut until The Shattered Crown asks for it (step 35): opened
		/// earlier, it is disabled for good and that step could never complete.
		/// </summary>
		bool LockedByQuest()
		{
			if (SNO != ActorSno._trout_newtristram_gate_town_nw || World.SNO != WorldSno.trout_town) return false;
			var game = World.Game;
			if (game.CurrentAct != 0) return false;
			if (game.CurrentQuest == 87700 || game.CurrentQuest == 72095) return true; // The Fallen Star, The Legacy of Cain
			return game.CurrentQuest == 72221 && game.CurrentStep is -1 or 41 or 43 or 51 or 45; // the steps before 35
		}

		private bool WaitToSpawn(TickerSystem.TickTimer timer)
		{
			while (timer.TimedOut != true)
			{

			}
			return true;
		}
	}

	//175810

}
