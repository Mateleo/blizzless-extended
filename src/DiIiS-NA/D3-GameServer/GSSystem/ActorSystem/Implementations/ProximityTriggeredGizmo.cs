using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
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

		public override void OnPlayerApproaching(PlayerSystem.Player player)
		{
			try
			{
				if (player.Position.DistanceSquared(ref _position) < ActorData.Sphere.Radius * ActorData.Sphere.Radius * Scale * Scale && !_collapsed)
				{
					_collapsed = true;

					if (SNO == ActorSno._caout_oasis_attack_plant)
					{
						Task.Delay(1000).ContinueWith(delegate
						{
							World.PowerManager.RunPower(this, 102874);
						});
					}

					int duration = 500;
					if (AnimationSet != null)
						World.BroadcastIfRevealed(plr => new PlayAnimationMessage
						{
							ActorID = DynamicID(plr),
							AnimReason = 11,
							UnitAniimStartTime = 0,
							tAnim = new PlayAnimationMessageSpec[]
							{
							new PlayAnimationMessageSpec()
							{
								Duration = duration,
								AnimationSNO = ActorData.TagMap.ContainsKey(ActorKeys.DeathAnimationTag) ? AnimationSet.TagMapAnimDefault[ActorData.TagMap[ActorKeys.DeathAnimationTag]].Int : AnimationSet.TagMapAnimDefault[AnimationSetKeys.DeathDefault],
								PermutationIndex = 0,
								AnimationTag = 0,
								Speed = 1
							}
							}

						}, this);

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

					Attributes[GameAttributes.Deleted_On_Server] = true;
					Attributes.BroadcastChangedIfRevealed();

					RelativeTickTimer destroy = new RelativeTickTimer(World.Game, duration, x => Destroy());
				}
			}
			catch { }
		}
	}
}
