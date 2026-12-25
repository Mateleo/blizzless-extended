using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	class ProximityTriggeredGizmo : Gizmo
	{
		private bool _collapsed = false;

		public ProximityTriggeredGizmo(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			CollFlags = 0;

		}

		public override void OnPlayerApproaching(Player player)
		{
			if (_collapsed || World == null) return;
			var range = ActorData.Sphere.Radius * Scale;
			if (player.Position.DistanceSquared(ref _position) >= range * range) return;
			_collapsed = true;

			if (SNO == ActorSno._caout_oasis_attack_plant)
			{
				Task.Delay(1000).ContinueWith(delegate
				{
					World?.PowerManager.RunPower(this, 102874);
				});
			}

			Collapse();
		}

		private void Collapse()
		{
			var animation = CollapseAnimation;
			var ticks = animation == AnimationSno._NONE ? 0
				: Anim.TicksOf(animation);
			// Crows that fly off have no dead pose: the client would put them back on the ground, pecking (#367).
			// Fallen masonry has one and lies there.
			var leavesWreck = AnimationSet == null || HasAnimation(AnimationSetKeys.DeadDefault.ID);

			if (ticks > 0) PlayAnimation(11, animation, ticksToPlay: ticks);
			if (AnimationSet != null && leavesWreck)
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

			if (leavesWreck)
			{
				Attributes[GameAttributes.Deleted_On_Server] = true;
				Attributes.BroadcastChangedIfRevealed();
				return;
			}

			World.Game.Play(new SceneScript(World, () => World != null).Wait(ticks / 60f).Then(Destroy));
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
