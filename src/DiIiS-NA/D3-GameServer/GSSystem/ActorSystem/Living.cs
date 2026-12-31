using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using System;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class Living : Actor
	{
		public override ActorType ActorType { get { return ActorType.Monster; } }

		public SNOHandle Monster { get; private set; }

		public AISystem.Brain Brain { get; set; }

		protected override bool IsBusy => base.IsBusy || Brain?.CurrentAction != null;

		public Action OnKilled;

		public Living(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Monster = new SNOHandle(SNOGroup.Monster, (ActorData.MonsterSNO));
			Field2 = 0x9;

			SetFacingRotation((float)(RandomHelper.NextDouble() * 2.0f * Math.PI));
			GBHandle.Type = -1; GBHandle.GBID = -1;
			Field7 = 0x00000001;
			Field10 = 0x0;

			Attributes[GameAttributes.Hitpoints_Max] = 4.546875f;
			Attributes[GameAttributes.Hitpoints_Cur] = 4.546875f;

			Attributes[GameAttributes.Level] = 1;
			// Unset, the total bottoms out at 0.01 and a power's contact frame comes 50 s after the decision (#307).
			Attributes[GameAttributes.Attacks_Per_Second] = 1f;
		}

		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player))
				return false;
			if (AnimationSet != null && !HasScriptedIdle)
			{
				if (AnimationSet.GetAnimationTag(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Idle) != -1)
				{
					player.InGameClient.SendMessage(new SetIdleAnimationMessage
					{
						ActorID = DynamicID(player),
						AnimationSNO = AnimationSet.GetAnimationTag(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Idle)
					});
				}
			}
			return true;
		}

		public void Kill(PowerContext context = null, bool lootAndExp = false)
		{
			var deathload = new DeathPayload(context, DamageType.Physical, this, lootAndExp);
			if (!deathload.Successful) return;
			Attributes[GameAttributes.Hitpoints_Cur] = 0f;
			Attributes.BroadcastChangedIfRevealed();
			Dead = true;
			deathload.Apply();
		}
	}
}
