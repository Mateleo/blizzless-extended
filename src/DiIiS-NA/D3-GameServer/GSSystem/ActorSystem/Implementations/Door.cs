using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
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
		private int _solid = 1;
		public Portal NearestPortal = null;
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
			else if (OpenQuestRange > 0) World.Game.QuestManager.OnQuestProgress += Follow;
			HidePortalsBehind();
		}

		// The quest steps during which the marker has the door open, whoever opened it, or nobody in this game.
		int? OpenQuestRange => Tags?.ContainsKey(MarkerKeys.OpenQuestRange) == true ? Tags[MarkerKeys.OpenQuestRange].Id : null;

		// Cain opens the Cathedral bookshelf and Leah the gate of Old Tristram, each in a scene of the step the range begins with.
		bool SceneOpensIt() => World.Game.CurrentQuest == 72095 && (SNO, World.Game.CurrentStep) is
			(ActorSno._trdun_cath_bookcaseshelf_door_reverse, 19) or (ActorSno._trout_oldtristram_exit_gate, 49);

		void Follow()
		{
			if (World != null && !isOpened && StartsOpen()) Open();
		}

		public override void Destroy()
		{
			if (World != null && OpenQuestRange > 0) World.Game.QuestManager.OnQuestProgress -= Follow;
			base.Destroy();
		}

		bool StartsOpen()
		{
			if (SNO == ActorSno._trout_oldtristram_exit_gate && World.Game.CurrentAct == 3000) return true;
			if (OpenQuestRange is { } range)
				return World.Game.QuestManager.IsInQuestRange(range) && !SceneOpensIt();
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
			// In Adventure Mode this gate stays closed while the OpenWorld_Trist_E_* portals beside it connect the hub and trout_town.
			if (SNO == ActorSno._trout_newtristram_gate_town && World.Game.CurrentAct == 3000) return;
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
			if (SNO == ActorSno._a2dun_aqd_godhead_door_largepuzzle && World.SNO != WorldSno.a2dun_aqd_oasis_randomfacepuzzle_large) return false;
			if (SNO == ActorSno._a2dun_aqd_godhead_door && World.SNO == WorldSno.a2dun_aqd_oasis_randomfacepuzzle_large) return false;

			if (SNO == ActorSno._a2dun_zolt_random_portal_timed)
				isOpened = true;

			if (SNO == ActorSno._caout_oasis_mine_entrance_a && (float)DiIiS_NA.Core.Helpers.Math.FastRandom.Instance.NextDouble() < 0.3f)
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
			if (isOpened && StartsOpen()) return;

			if (CollFlags != 0) _solid = CollFlags;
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
							foreach (var plr in world.Players.Values)
								if (plr.World == world && plr.GetActorsInRange(200f).Contains(portal))
									portal.Reveal(plr);
						}
					}
				});
			}

			Attributes.BroadcastChangedIfRevealed();
		}

		// For a gate that shuts the heroes in: it opens again only by Open().
		public void Close()
		{
			if (!isOpened) return;
			isOpened = false;
			CollFlags = _solid;
			if (AnimationSet?.Animations.TryGetValue(AnimationSetKeys.Closing.ID, out var closing) == true)
				PlayAnimation(5, closing);
			World.BroadcastIfRevealed(plr => new ACDCollFlagsMessage { ActorID = DynamicID(plr), CollFlags = CollFlags }, this);
			World.BroadcastIfRevealed(plr => new SetIdleAnimationMessage { ActorID = DynamicID(plr), AnimationSNO = AnimationSetKeys.IdleDefault.ID }, this);
			Attributes[GameAttributes.Gizmo_Has_Been_Operated] = false;
			Attributes[GameAttributes.Gizmo_State] = 0;
			Attributes[GameAttributes.Disabled] = true;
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

		bool LockedByQuest()
		{
			if (SNO != ActorSno._trout_newtristram_gate_town_nw || World.SNO != WorldSno.trout_town) return false;
			var game = World.Game;
			if (game.CurrentAct != 0) return false;
			if (game.CurrentQuest == 87700 || game.CurrentQuest == 72095) return true;
			return game.CurrentQuest == 72221 && game.CurrentStep is -1 or 41 or 43 or 51 or 45;
		}

		private bool WaitToSpawn(TickerSystem.TickTimer timer)
		{
			while (!timer.TimedOut) System.Threading.Thread.Sleep(5);
			return true;
		}
	}

}
