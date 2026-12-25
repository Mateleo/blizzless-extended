using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	class ProximityTriggeredGizmo : Gizmo
	{
		private bool _collapsed = false;
		private int _cooldownTicks;
		private int _readyAtTick;

		public ProximityTriggeredGizmo(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			CollFlags = 0;

		}

		protected override float UntaggedTriggerRadius => ActorData.Sphere.Radius * Scale;

		protected override void ReadTags()
		{
			base.ReadTags();
			if (Tags == null) return;
			ReadTriggerVolume();
			// Seconds. Every other type of the kind goes off once.
			var tags = ActorData.TagMap;
			if (tags.ContainsKey(ActorKeys.TriggerOneShot) && tags[ActorKeys.TriggerOneShot] == 0 && tags.ContainsKey(ActorKeys.TriggerCooldown))
				_cooldownTicks = tags[ActorKeys.TriggerCooldown] * 60;
		}

		public override void OnPlayerApproaching(Player player)
		{
			if (_collapsed || World == null) return;
			if (!IsRevealedToPlayer(player) || !IsInTriggerVolume(player.Position)) return;

			if (_cooldownTicks > 0)
			{
				if (World.Game.TickCounter < _readyAtTick) return;
				_readyAtTick = World.Game.TickCounter + _cooldownTicks;
				PlayCollapse();
				return;
			}
			_collapsed = true;

			World.PowerManager.RunPower(this, DeathPower);
			// It hums for a moment first; its power sets it off.
			if (DeathPower != OrdnanceMine.Sno) Collapse();
		}

		private int DeathPower => ActorData.TagMap.ContainsKey(ActorKeys.DeathPower) ? ActorData.TagMap[ActorKeys.DeathPower].Id : -1;

		// Rocks without a collapse of their own fall in their idle.
		public int StrikeTicks
		{
			get
			{
				var animation = CollapseAnimation;
				if (animation == AnimationSno._NONE && AnimationSet != null && HasAnimation(AnimationSetKeys.IdleDefault.ID))
					animation = AnimationSet.Animations[AnimationSetKeys.IdleDefault.ID];
				return animation == AnimationSno._NONE ? 0 : Anim.StrikeTicksOf(animation);
			}
		}

		public void Collapse()
		{
			var ticks = PlayCollapse();

			if (AnimationSet != null && LeavesWreck)
				World.BroadcastIfRevealed(plr => new SetIdleAnimationMessage
				{
					ActorID = DynamicID(plr),
					AnimationSNO = AnimationSetKeys.DeadDefault.ID
				}, this);

			World.BroadcastIfRevealed(plr => new ACDCollFlagsMessage
			{
				ActorID = DynamicID(plr),
				CollFlags = 0
			}, this);

			if (LeavesWreck)
			{
				Attributes[GameAttributes.Deleted_On_Server] = true;
				Attributes.BroadcastChangedIfRevealed();
				return;
			}

			if (DeathPower > 0) ticks = System.Math.Max(ticks, StrikeTicks + 30);
			World.Game.Play(new SceneScript(World, () => World != null).Wait(ticks / 60f).Then(Destroy));
		}

		private int PlayCollapse()
		{
			var animation = CollapseAnimation;
			var ticks = animation == AnimationSno._NONE ? 0 : Anim.TicksOf(animation);
			if (ticks > 0) PlayAnimation(11, animation, ticksToPlay: _collapsed && LeavesWreck ? UntilReplaced : ticks);
			return ticks;
		}

		// Crows that fly off have no dead pose: the client would put them back on the ground, pecking (#367).
		// Fallen masonry has one and lies there.
		private bool LeavesWreck => AnimationSet == null || HasAnimation(AnimationSetKeys.DeadDefault.ID);

		// The wreckage is there only while the client holds the end of the collapse: the dead pose itself often stands whole.
		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player)) return false;
			var animation = _collapsed ? CollapseAnimation : AnimationSno._NONE;
			if (animation != AnimationSno._NONE)
				player.InGameClient.SendMessage(new PlayAnimationMessage
				{
					ActorID = DynamicID(player),
					AnimReason = 11,
					UnitAniimStartTime = 0,
					tAnim = new[] { new PlayAnimationMessageSpec { Duration = UntilReplaced, AnimationSNO = (int)animation, PermutationIndex = 0, AnimationTag = 0, Speed = 1f } }
				});
			return true;
		}

		private AnimationSno CollapseAnimation
		{
			get
			{
				if (AnimationSet == null) return AnimationSno._NONE;
				if (ActorData.TagMap.ContainsKey(ActorKeys.DeathAnimationTag) && HasAnimation(ActorData.TagMap[ActorKeys.DeathAnimationTag]))
					return AnimationSet.Animations[ActorData.TagMap[ActorKeys.DeathAnimationTag]];
				return HasAnimation(AnimationSetKeys.DeathDefault.ID) ? AnimationSet.Animations[AnimationSetKeys.DeathDefault.ID] : AnimationSno._NONE;
			}
		}

		private bool HasAnimation(int tag) =>
			AnimationSet.Animations.TryGetValue(tag, out var animation) && MPQStorage.Data.Assets[SNOGroup.Anim].ContainsKey((int)animation);
	}
}
