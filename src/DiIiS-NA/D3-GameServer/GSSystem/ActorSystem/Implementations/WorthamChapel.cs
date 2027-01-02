using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	// The whole chapel is one gizmo, its side door over the cellar included. Retail's server breaks it from a script on its
	// marker, by the quest range Town_Attack_Chapel_DamageStateCheck, which no marker names: the client draws it whole until told.
	[HandledSNO(ActorSno._trout_town_attack_church_switch)]
	public sealed class WorthamChapel : Gizmo
	{
		const int DamageStateCheck = 181342;

		public bool IsBroken => Attributes[GameAttributes.Gizmo_State] == 1;

		public WorthamChapel(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			if (ShouldBeBroken()) Ruin();
			else World.Game.QuestManager.OnQuestProgress += Follow;
		}

		bool ShouldBeBroken() => World.Game.QuestManager.IsInQuestRange(DamageStateCheck);

		void Follow()
		{
			if (IsBroken || World == null || !ShouldBeBroken()) return;
			World.Game.QuestManager.OnQuestProgress -= Follow;

			// Retail: the steeple falls and the side door bursts as the last berserker dies, and when that has played out the
			// rest of the roof and the windows go.
			var falls = (AnimationSno)AnimationSet.TagMapAnimDefault[AnimationSetKeys.GizmoState1];
			var collapses = (AnimationSno)AnimationSet.TagMapAnimDefault[AnimationSetKeys.Opening];
			PlayAnimation(5, falls, ticksToPlay: AnimationTicks(falls));
			Ruin();
			World.Game.Play(new SceneScript(World, () => World != null)
				.Wait(AnimationTicks(falls) / 60f)
				.Then(() => PlayAnimation(5, collapses, ticksToPlay: AnimationTicks(collapses))));
		}

		void Ruin()
		{
			Attributes[GameAttributes.Gizmo_State] = 1;
			Attributes.BroadcastChangedIfRevealed();
			SetIdleAnimation(AnimationSetKeys.Open);
		}

		public override void Destroy()
		{
			if (World != null) World.Game.QuestManager.OnQuestProgress -= Follow;
			base.Destroy();
		}
	}
}
