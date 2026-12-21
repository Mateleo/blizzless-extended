using DiIiS_NA.Core.MPQ.FileFormats;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	[ImplementsPowerSNO(30540)]
	public class SummonedBuff : TimedBuff
	{
		public override void Init()
		{
			base.Init();
			Timeout = WaitSeconds(3f);
		}

		public override bool Apply()
		{
			base.Apply();

			Target.HasLoot = false;
			if (Target.AnimationSet != null && Target.AnimationSet.TagExists(AnimationTags.Spawn))
			{
				Target.PlayActionAnimation(Target.AnimationSet.GetAniSNO(AnimationTags.Spawn));
				return true;
			}
			else
			{
				return false;
			}
		}
	}
}
